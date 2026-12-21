# Opens the phone's JW Library in a resizable window on the PC.
#
# Nothing is copied between phone and PC: the window shows the app running on
# the phone, so notes and highlights exist only once and are always up to date.
# The real work is done by scrcpy (https://github.com/Genymobile/scrcpy): its
# official release is downloaded on first run and verified by SHA-256.
#
# Runs on Windows PowerShell 5.1, the one shipped with Windows. Keep this file
# UTF-8 with BOM, otherwise 5.1 garbles accented letters.

$ErrorActionPreference = 'Stop'

$AppId = 'org.jw.jwlibrary.mobile'
$DataDir = Join-Path $env:LOCALAPPDATA 'jw-library-sync'
$ScrcpyVersion = '5.1'
$ScrcpySha256 = @{
    win64    = 'c605b06a5875f54dcceecc499dcee0eca0e3102ecfacf738660c12dbcbdc78d4'
    winarm64 = 'd8ef91552640f896fd79a8d09e0ed7b8dac7fc43263e26e4203b680c7a287ddc'
    win32    = 'cc2a110e7caa93f32aa2c9a0cc2d5e8158fabfb07e30e38a276f04839986b641'
}

# ---------- scrcpy ----------

# Returns the scrcpy folder, downloading it the first time.
function Install-Scrcpy {
    $arch = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
    $build = switch ($arch) { 'AMD64' { 'win64' } 'ARM64' { 'winarm64' } default { 'win32' } }
    $name = "scrcpy-$build-v$ScrcpyVersion"
    $folder = Join-Path $DataDir $name
    if (Test-Path -LiteralPath $folder) { return $folder }

    Write-Host "Primo avvio: scarico scrcpy $ScrcpyVersion (circa 12 MB)..."
    # Work in a temporary folder, so an interrupted setup is simply redone.
    $temp = Join-Path $DataDir 'temp'
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
    New-Item -ItemType Directory -Path $temp | Out-Null
    $zip = Join-Path $temp "$name.zip"
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $ProgressPreference = 'SilentlyContinue'  # the progress bar makes downloads crawl on 5.1
    Invoke-WebRequest -UseBasicParsing -OutFile $zip `
        -Uri "https://github.com/Genymobile/scrcpy/releases/download/v$ScrcpyVersion/$name.zip"
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $ScrcpySha256[$build]) {
        throw 'Il file di scrcpy scaricato non corrisponde a quello ufficiale. Riprova tra poco.'
    }
    Expand-Archive -LiteralPath $zip -DestinationPath $temp
    Move-Item -LiteralPath (Join-Path $temp $name) -Destination $folder
    Remove-Item -LiteralPath $temp -Recurse -Force
    $folder
}

function Get-ScrcpyArguments($phone) {
    "--serial=$($phone.Serial)"
    "--start-app=$AppId"
    '--window-title=JW Library (telefono)'
    '--video-bit-rate=16M'   # sharper text in large windows
    '--keep-active'
    '--mouse-bind=b-b-'      # right and side button: back. Wheel button off, it would hide the app
    if ($phone.Sdk -lt 29) {
        Write-Host 'Android 9 o precedente: sul PC vedrai lo schermo del telefono, non una finestra separata.'
        return
    }
    # Same text size as the other Windows programs (96 dpi = 100%).
    $dpi = (Get-ItemProperty 'HKCU:\Control Panel\Desktop\WindowMetrics' -ErrorAction SilentlyContinue).AppliedDPI
    $scale = if ($dpi) { $dpi / 96 } else { 1 }
    '--new-display={0}x{1}/{2}' -f [int](1280 * $scale), [int](900 * $scale), [int](160 * $scale)
    '--flex-display'
    '--no-vd-system-decorations'
    '--no-vd-destroy-content'     # on close the app goes back to the phone instead of being killed
    '--display-ime-policy=hide'   # the PC keyboard is enough
}

# ---------- Phone ----------

function Invoke-Adb {
    # With 'Stop', 5.1 turns whatever adb writes to stderr into a fatal error.
    $ErrorActionPreference = 'Continue'
    & $Adb @args 2>&1 | ForEach-Object { "$_" }
}

# Phones seen by adb, the ones on USB cable first.
function Get-Phones {
    $phones = foreach ($line in Invoke-Adb devices) {
        $serial, $state = $line -split "`t"
        if ($state -and $serial -notlike 'emulator-*') {
            [pscustomobject]@{ Serial = $serial; State = $state; Wifi = $serial -match ':\d+$|_adb-tls-connect' }
        }
    }
    $phones | Sort-Object Wifi
}

function Get-PhoneInfo($serial) {
    $text = (Invoke-Adb -s $serial shell "echo model=`$(getprop ro.product.model); echo sdk=`$(getprop ro.build.version.sdk); pm path $AppId") -join "`n"
    [pscustomobject]@{
        Serial = $serial
        Model  = [regex]::Match($text, '(?m)^model=(.*?)\r?$').Groups[1].Value
        Sdk    = [int]('0' + [regex]::Match($text, '(?m)^sdk=(\d+)').Groups[1].Value)
        HasApp = $text -match '(?m)^package:'
    }
}

# Address a phone is announcing on the local network, if any.
function Find-PhoneAddress($service) {
    foreach ($attempt in 1..5) {
        foreach ($line in Invoke-Adb mdns services) {
            if ($line -match "$service.*?(\d+\.\d+\.\d+\.\d+:\d+)") { return $Matches[1] }
        }
        Start-Sleep -Seconds 1
    }
}

function Connect-ByAddress {
    Write-Host "`nSul telefono apri Opzioni sviluppatore > Debug wireless (tocca la scritta, non l'interruttore)."
    $address = (Read-Host 'Scrivi "Indirizzo IP e porta" che vedi lì, per esempio 192.168.1.20:41235').Trim()
    if ($address) { Write-Host (Invoke-Adb connect $address) }
}

function Register-Phone {
    Write-Host @'

Primo collegamento senza cavo (Android 11 o successivo). Sul telefono:
  1. Opzioni sviluppatore: attiva "Debug wireless"
  2. tocca la scritta "Debug wireless" per aprire la sua pagina
  3. tocca "Accoppia dispositivo con codice di accoppiamento"
'@
    $code = (Read-Host 'Scrivi qui il codice di 6 cifre che vedi sul telefono (Invio per annullare)') -replace '\D'
    if (-not $code) { return }
    # The phone announces this address only while the code is on its screen.
    $address = Find-PhoneAddress '_adb-tls-pairing'
    if (-not $address) { $address = (Read-Host 'Scrivi "Indirizzo IP e porta" che vedi sotto il codice').Trim() }
    if (-not $address) { return }
    $answer = Invoke-Adb pair $address $code
    if ("$answer" -notmatch 'Successfully paired') {
        Write-Host "Accoppiamento non riuscito: $answer" -ForegroundColor Yellow
        return
    }
    Write-Host 'Accoppiamento riuscito: non dovrai più rifarlo.'
    # adb connects by itself to paired phones it can discover on the network.
    if (-not (Find-PhoneAddress '_adb-tls-connect')) { Connect-ByAddress }
}

function Read-PendingKey {
    if (-not [Console]::IsInputRedirected -and [Console]::KeyAvailable) { [Console]::ReadKey($true).Key }
}

# Waits for a phone with JW Library. Returns nothing if the user presses Esc.
function Wait-Phone {
    $start = Get-Date
    $shown = ''
    while ($true) {
        $hint = ''
        foreach ($phone in Get-Phones) {
            if ($phone.State -eq 'device') {
                $info = Get-PhoneInfo $phone.Serial
                if ($info.HasApp) { return $info }
                if ($info.Sdk) { $hint = "Su $($info.Model) manca JW Library: installala dal Play Store." }
            }
            elseif ($phone.State -eq 'unauthorized') {
                $hint = 'Sul telefono spunta "Consenti sempre da questo computer" e tocca "Consenti".'
            }
            elseif ($phone.State -eq 'offline') {
                Invoke-Adb reconnect offline | Out-Null
                $hint = 'Il telefono non risponde: sbloccalo o ricollega il cavo.'
            }
        }
        # Phones on Wi-Fi take a few seconds to show up.
        if (-not $hint -and ((Get-Date) - $start).TotalSeconds -gt 8) {
            $hint = @'
Non vedo ancora il telefono. Continuo a cercarlo: collegalo in uno di questi modi.
  Con il cavo: attiva "Debug USB" e collega il telefono al PC.
  Senza cavo:  attiva "Debug wireless", con telefono e PC sulla stessa rete.

Tasti:  A = primo collegamento senza cavo    I = scrivo l'indirizzo a mano    Esc = esci
'@
        }
        if ($hint -and $hint -ne $shown) {
            Write-Host "`n$hint"
            $shown = $hint
        }
        switch (Read-PendingKey) {
            'A' { Register-Phone; $shown = '' }
            'I' { Connect-ByAddress; $shown = '' }
            'Escape' { return }
        }
        Start-Sleep -Seconds 1
    }
}

# ---------- Main ----------

# The app can be in one window only: this copy of the script replaces any other.
function Stop-OtherCopies {
    foreach ($window in Get-Process -Name scrcpy -ErrorAction SilentlyContinue | Where-Object Path -Like "$DataDir*") {
        $window.CloseMainWindow() | Out-Null  # a normal close, so the app goes back to the phone
        $window.WaitForExit(5000) | Out-Null
    }
    foreach ($copy in Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'") {
        if ($copy.ProcessId -ne $PID -and $copy.CommandLine -like '*jw-library-sync.ps1*') {
            Stop-Process -Id $copy.ProcessId -Force -ErrorAction SilentlyContinue
            Wait-Process -Id $copy.ProcessId -ErrorAction SilentlyContinue
        }
    }
}

try {
    Stop-OtherCopies
    $scrcpyDir = Install-Scrcpy
    $Adb = Join-Path $scrcpyDir 'adb.exe'
    $scrcpy = Join-Path $scrcpyDir 'scrcpy.exe'
    $env:ADB = $Adb

    Write-Host 'Cerco il telefono...'
    do {
        $phone = Wait-Phone
        if (-not $phone) { return }
        Write-Host "`nApro JW Library da $($phone.Model). Lascia aperta questa finestra (puoi ridurla a icona)."
        $arguments = Get-ScrcpyArguments $phone
        & $scrcpy @arguments
        $lost = $LASTEXITCODE -eq 2  # scrcpy's code for "device disconnected"
        if ($lost) { Write-Host "`nCollegamento con il telefono interrotto: riapro JW Library appena torna." }
    } while ($lost)
    if ($LASTEXITCODE -ne 0) { throw 'JW Library non si è aperta: il motivo è scritto qui sopra.' }
}
catch {
    Write-Host "`n$($_.Exception.Message)" -ForegroundColor Red
    Read-Host 'Premi Invio per chiudere' | Out-Null
    exit 1
}
