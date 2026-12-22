# Temporary: installs the official JW Library on a throw-away test machine and looks at how it stores notes.
$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$w = "$env:RUNNER_TEMP\jw"; $e = "$env:RUNNER_TEMP\esito"; New-Item -ItemType Directory $w, $e -Force | Out-Null
$clock = [Diagnostics.Stopwatch]::StartNew()
function Say($t) { "[{0,4:0}s] {1}" -f $clock.Elapsed.TotalSeconds, $t }

Say "$((Get-CimInstance Win32_OperatingSystem).Caption) $([Environment]::OSVersion.Version) utente $env:USERNAME sessione $((Get-Process -Id $PID).SessionId)"
Say "EnableLUA = $((Get-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System).EnableLUA)"
curl.exe -sS -L -o "$w\jw.zip" https://cfp2.jw-cdn.org/a/a71eeb/16/o/jwlb_E.zip
Say "scaricato: $((Get-FileHash "$w\jw.zip" -Algorithm MD5).Hash)"
New-Item -ItemType Directory "$w\x" -Force | Out-Null; tar.exe -xf "$w\jw.zip" -C "$w\x"
$k = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock'; New-Item $k -Force | Out-Null
Set-ItemProperty $k AllowAllTrustedApps 1 -Type DWord; Set-ItemProperty $k AllowDevelopmentWithoutDevLicense 1 -Type DWord
Import-Certificate (Get-Item "$w\x\*.cer").FullName -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
$deps = @(Get-ChildItem "$w\x\Dependencies\x64\*.appx" | ForEach-Object FullName)
try { Add-AppxPackage -Path (Get-Item "$w\x\*.msixbundle").FullName -DependencyPath $deps -ErrorAction Stop; Say 'installata' } catch { Say "installazione: $_" }
$pkg = Get-AppxPackage *45909CDBADF3C*
Say "pacchetto: $($pkg.PackageFamilyName) $($pkg.Version)"
$data = "$env:LOCALAPPDATA\Packages\$($pkg.PackageFamilyName)"
Get-ChildItem $data -Recurse -Force -ErrorAction SilentlyContinue | Select-Object -First 30 | ForEach-Object { $_.FullName.Substring($data.Length) + '  ' + $_.Length }

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
function Shot($n) { $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $i = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($i); try { $g.CopyFromScreen(0, 0, 0, 0, $i.Size) } catch { Say "foto: $_" }; $i.Save("$e\$n.png"); $g.Dispose(); $i.Dispose() }
function Tree($filter) {
    $root = [Windows.Automation.AutomationElement]::RootElement
    foreach ($win in $root.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) {
        "## $($win.Current.Name) | $($win.Current.ClassName) | pid $($win.Current.ProcessId)"
        if ($win.Current.Name -notlike $filter) { continue }
        foreach ($n in $win.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) {
            $c = $n.Current; $t = "$($c.Name)"; if ($t.Length -gt 70) { $t = $t.Substring(0, 70) }
            if ($t -or $c.AutomationId) { "   $($c.ControlType.ProgrammaticName -replace 'ControlType.') id=$($c.AutomationId) '$t' $($c.BoundingRectangle)" }
        }
    }
}
Say 'avvio la app'
Start-Process "shell:AppsFolder\$($pkg.PackageFamilyName)!App"
foreach ($s in 10, 15, 20) {
    Start-Sleep $s
    Say "processi: $((Get-Process JWLibrary, ApplicationFrameHost, WWAHost, RuntimeBroker -ErrorAction SilentlyContinue | ForEach-Object { "$($_.ProcessName):$($_.Id):$($_.Responding)" }) -join ' ')"
    Shot "avvio$s"
}
Tree 'JW Library*' | Select-Object -First 120
Say 'archivio'
Get-ChildItem $data -Recurse -Force -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 60 | ForEach-Object { $_.FullName.Substring($data.Length) + '  ' + $_.Length }
Get-ChildItem $data -Recurse -Filter userData.db* -Force -ErrorAction SilentlyContinue | ForEach-Object { New-Item -ItemType Directory "$e\db" -Force | Out-Null; Copy-Item $_.FullName "$e\db\" }
Get-WinEvent -LogName Application -MaxEvents 15 -ErrorAction SilentlyContinue | Where-Object LevelDisplayName -in 'Error', 'Warning' | ForEach-Object { "EVENTO $($_.ProviderName): $(($_.Message -split "`n")[0..3] -join ' ')" }
Say 'fine'
