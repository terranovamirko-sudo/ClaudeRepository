# Temporary: the whole chain, as on the user's desk: Windows, the two real apps, and Google's Android 17 emulator as the phone.
Set-Location $env:GITHUB_WORKSPACE; $env:Path = "$env:ANDROID_HOME\platform-tools;$env:Path"
"virtualizzazione: $((Get-CimInstance Win32_ComputerSystem).HypervisorPresent) ; $((Get-WindowsOptionalFeature -Online | Where-Object { $_.FeatureName -match 'Hyper|VirtualMachine' } | ForEach-Object { "$($_.FeatureName)=$($_.State)" }) -join ' ')"
$phoneLog = "$env:RUNNER_TEMP\telefono.log"
Start-Process "$env:ProgramFiles\Git\bin\bash.exe" -ArgumentList '-c', '"tr -d ''\r'' < .github/prova-completa.sh > /tmp/prova.sh; bash /tmp/prova.sh"' -RedirectStandardOutput $phoneLog -RedirectStandardError "$phoneLog.err" -WindowStyle Hidden
$t = [IO.File]::ReadAllText("$env:GITHUB_WORKSPACE\.github\prova-windows.ps1", [Text.Encoding]::UTF8)
. ([scriptblock]::Create($t.Substring(0, $t.IndexOf("Step 'antivirus' {"))))   # installs JW Library, and the functions
function Phone { & python .github/prova-completa.py @args 2>&1 | ForEach-Object { "      tel $_" }; if ($LASTEXITCODE) { Say "FALLITO sul telefono: $args" } else { Say "OK      sul telefono: $args" } }
function Diary { @(Get-Content "$home2\diario.txt" -Encoding UTF8 -ErrorAction SilentlyContinue) }
function Notes { ([JwSync.Archive]::Read($db).Notes.Values | ForEach-Object { "$($_.Title)|$($_.Text)" }) -join ', ' }
function Wait-Sync($before, $seconds) { $t0 = Get-Date; $x = Wait-For { $l = @(Diary | Select-Object -Skip $before | Where-Object { $_ -match 'sincronizzato in|ERRORE|domanda' }); if ($l) { $l } } $seconds; if ($x) { Say "dopo $([int]((Get-Date) - $t0).TotalSeconds) s: $x" } else { Say "FALLITO nessuna sincronizzazione in $seconds s: $(OurTexts)" } }
function PC-Note($words) { Start-JW; Nav 'Personal Study'; Press (Find $null 'Add Note') 'Add Note'; Start-Sleep 4; Keys $words; Start-Sleep 5; Press (Find 'Close') 'Close'; Start-Sleep 4; DbState "scritta nella app del PC" }
$ready = "$env:RUNNER_TEMP\telefono-pronto"
[void](Wait-For { (Test-Path $ready) } 1900); Get-Content $phoneLog -Encoding UTF8 | ForEach-Object { "   $_" }; Get-Content "$phoneLog.err" -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -Last 15 | ForEach-Object { "   err $_" }
if (-not (Test-Path $ready)) { Say 'FALLITO il telefono non e'' pronto'; exit }
Say "telefono pronto: $(Get-Content $ready)"; if ("$(Get-Content $ready)".Trim() -ne '0') { Say 'FALLITO la app del telefono non e'' pronta'; exit }
Step 'antivirus' {
    try { Get-MpPreference | ForEach-Object { $_.ExclusionPath } | Where-Object { $_ } | ForEach-Object { Remove-MpPreference -ExclusionPath $_ -ErrorAction Stop }; Set-MpPreference -DisableRealtimeMonitoring $false -DisableScriptScanning $false -DisableIOAVProtection $false -DisableBehaviorMonitoring $false -MAPSReporting Advanced -ErrorAction Stop } catch { Say "impostazioni: $_" }
    Start-Sleep 5; $m = Get-MpComputerStatus; Say "Defender: servizio=$($m.AMServiceEnabled) tempo reale=$($m.RealTimeProtectionEnabled) comportamento=$($m.BehaviorMonitorEnabled) script=$($m.IoavProtectionEnabled) firme=$($m.AntivirusSignatureLastUpdated)"
}
Add-MpPreference -ExclusionPath $env:ANDROID_HOME, "$env:RUNNER_TEMP\avd" -ErrorAction SilentlyContinue # the pretend phone is not part of the test
Step 'cartella con spazi e accenti, console UTF-8' {
    New-Item HKCU:\Console -ErrorAction SilentlyContinue | Out-Null; Set-ItemProperty HKCU:\Console CodePage 65001 -Type DWord
    New-Item -ItemType Directory 'C:\Prova è così' -Force | Out-Null; $script:repo = 'C:\Prova è così\JW Library sync'; Copy-Item "$env:GITHUB_WORKSPACE\jw-library-sync" $script:repo -Recurse
    Start-Process powershell.exe -WindowStyle Hidden -Wait -ArgumentList '-NoProfile -Command "[Console]::InputEncoding.WebName | Out-File C:\codifica.txt"'; "   console nuove: $(Get-Content C:\codifica.txt)  $script:repo"
}
Step 'le prime due note' { PC-Note 'Scritta sul PC'; Phone scrivi Scritta sul telefono }
Step 'prima sincronizzazione' {
    Start-Process "$repo\avvia.bat"; Wait-Text 'Trovato:' 150; $n = @(Diary).Count; OurButton 'Inizia'; Wait-Sync $n 300; Start-Sleep 3; Say (OurTexts); Check ((Notes) -like '*Scritta sul telefono*' -and (Notes) -like '*Scritta sul PC*') "sul PC: $(Notes)"; Phone mostra Scritta sul PC
    Start-JW; Nav 'Personal Study'; $p = Page; Check ($p -like '*Scritta sul telefono*' -and $p -like '*Scritta sul PC*') "JW Library mostra: $p"; Press (Find 'Close') 'Close'; Start-Sleep 90
}
Step 'file con accenti' {
    $tool = New-Object JwSync.Adb "$home2\adb\adb.exe"; $serial = ($tool.Devices() | Select-Object -First 1).Serial; $f = 'C:\Prova è così\perché no.txt'; [IO.File]::WriteAllText($f, 'perché è così')
    "   $($tool.Run(60, [string[]]('-s', $serial, 'push', $f, '/data/local/tmp/prova.txt')))"; "   $($tool.Run(60, [string[]]('-s', $serial, 'pull', '/data/local/tmp/prova.txt', 'C:\Prova è così\tornato però.txt')))"
    Check ((Get-Content 'C:\Prova è così\tornato però.txt' -Encoding UTF8) -eq 'perché è così') 'file con accenti avanti e indietro'
}
Step 'dal telefono' { $n = @(Diary).Count; Phone scrivi Seconda dal telefono; Wait-Sync $n 240; Check ((Notes) -like '*Seconda dal telefono*') "sul PC: $(Notes)" }
Step 'dal PC' { $n = @(Diary).Count; PC-Note 'Seconda dal PC'; Wait-Sync $n 240; Start-Sleep 4; Phone mostra Seconda dal PC; Start-Sleep 80 }
Step 'dal PC, con il telefono bloccato' { Phone blocca; $n = @(Diary).Count; PC-Note 'Terza dal PC'; Wait-Sync $n 240; Start-Sleep 4; Phone sblocca; Phone mostra Terza dal PC }
Step 'chiudendo la app dalle recenti' { Start-Sleep 80; $n = @(Diary).Count; Phone scrivi Terza dal telefono; Phone togli; Wait-Sync $n 240; Check ((Notes) -like '*Terza dal telefono*') "sul PC: $(Notes)" }
Step 'JW Library del PC le mostra' { Start-JW; Nav 'Personal Study'; $p = Page; Check ($p -like '*Terza dal telefono*' -and $p -like '*Terza dal PC*') "JW Library mostra: $p" }
Step 'antivirus, dopo' { $d = Get-MpThreatDetection; Check (-not $d) 'nessun avviso di Defender'; $d | ForEach-Object { "   $($_.ThreatID) $($_.Resources -join ' ')" } }
Say 'diario:'; Diary | ForEach-Object { "   $_" }; "   copie: $((Get-ChildItem ([Environment]::GetFolderPath('MyDocuments') + '\JW Library - copie di sicurezza') -ErrorAction SilentlyContinue | ForEach-Object Name) -join ' ; ')"
Say 'fine'
