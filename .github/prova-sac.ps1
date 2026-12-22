# Temporary: tries the program with the rules of Smart App Control.
$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$clock = [Diagnostics.Stopwatch]::StartNew(); function Say($t) { "[{0,4:0}s] {1}" -f $clock.Elapsed.TotalSeconds, $t }
$w = "$env:RUNNER_TEMP\sac"; New-Item -ItemType Directory $w -Force | Out-Null; $repo = "$env:GITHUB_WORKSPACE\jw-library-sync"; $our = "$env:LOCALAPPDATA\jw-library-sync"
Say "$((Get-CimInstance Win32_OperatingSystem).Caption) $([Environment]::OSVersion.Version) $env:PROCESSOR_ARCHITECTURE"
$ci = 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy'; Say "Smart App Control adesso: $((Get-ItemProperty $ci -ErrorAction SilentlyContinue).VerifiedAndReputablePolicyState)"
Get-ChildItem C:\Windows\System32\CodeIntegrity\CIPolicies\Active -ErrorAction SilentlyContinue | ForEach-Object { "   attiva: $($_.Name) $($_.Length)" }
$x = 'C:\Windows\schemas\CodeIntegrity\ExamplePolicies'; "   esempi: $((Get-ChildItem $x -ErrorAction SilentlyContinue | ForEach-Object Name) -join ', ')"
if (Test-Path "$x\SmartAppControl.xml") { [xml]$p = Get-Content "$x\SmartAppControl.xml"; Say 'opzioni ufficiali:'; $p.SiPolicy.Rules.Rule | ForEach-Object { "   $($_.Option)" } }

curl.exe -sS -L -o "$w\s.zip" https://github.com/Genymobile/scrcpy/releases/download/v5.1/scrcpy-win32-v5.1.zip; New-Item -ItemType Directory "$w\s" -Force | Out-Null; tar.exe -xf "$w\s.zip" -C "$w\s"
$adb = (Get-ChildItem "$w\s" -Recurse -Filter adb.exe | Select-Object -First 1).FullName
Get-ChildItem (Split-Path $adb) -Include adb.exe, Adb*.dll -Recurse | ForEach-Object { $s = Get-AuthenticodeSignature $_.FullName; "   firma $($_.Name): $($s.Status) $($s.SignerCertificate.Subject)" }
Set-Content "$w\modo.ps1" "`"modo dello script: `$(`$ExecutionContext.SessionState.LanguageMode)`"; try { Add-Type -TypeDefinition 'public static class Prova$(Get-Random) { public static int Due() { return 2; } }'; 'compilazione: riuscita' } catch { `"compilazione: `$_`" }"
function Try-All($t) {
    Say "==== $t"
    "   comando: $(powershell.exe -NoProfile -Command '$ExecutionContext.SessionState.LanguageMode' 2>&1)"
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$w\modo.ps1" 2>&1 | ForEach-Object { "   $_" }
    "   adb: $((& $adb version 2>&1 | Select-Object -First 2) -join ' | ')"
    Remove-Item "$our\diario.txt" -ErrorAction SilentlyContinue
    Start-Process cmd.exe -ArgumentList "/c `"`"$repo\avvia.bat`"`""
    for ($i = 0; $i -lt 40; $i++) { Start-Sleep 1; $n = @(Get-Process powershell -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle }); if ((Test-Path "$our\diario.txt") -and $i -gt 8) { break } }
    Say "finestre: $((Get-Process | Where-Object MainWindowTitle | ForEach-Object { "$($_.ProcessName): $($_.MainWindowTitle)" }) -join ' ; ')"
    Get-Content "$our\diario.txt" -Encoding UTF8 -ErrorAction SilentlyContinue | ForEach-Object { "   diario: $_" }
    Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object { $_.CommandLine -like '*avvio.ps1*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
}
function Events($since) {
    foreach ($log in 'Microsoft-Windows-CodeIntegrity/Operational', 'Microsoft-Windows-AppLocker/MSI and Script') {
        Get-WinEvent -FilterHashtable @{ LogName = $log; StartTime = $since } -ErrorAction SilentlyContinue | Where-Object { $_.Id -in 3077, 3076, 3033, 3034, 8029, 8028, 8037, 8038, 8039, 8040 } | Select-Object -First 14 | ForEach-Object { "   evento $($_.Id): $(($_.Message -replace '\s+', ' ').Substring(0, [Math]::Min(260, ($_.Message -replace '\s+', ' ').Length)))" }
    }
}
Try-All 'senza protezione'
$t = Get-Date
# 1. the real one, where Windows has it
if (Get-ChildItem C:\Windows\System32\CodeIntegrity\CIPolicies\Active -Filter '{0283AC0F*' -ErrorAction SilentlyContinue) {
    Set-ItemProperty $ci VerifiedAndReputablePolicyState 1 -Type DWord; "   $(CiTool.exe -r 2>&1 | Select-Object -First 3)"; Start-Sleep 5
    CiTool.exe -lp -json 2>&1 | Out-String | ConvertFrom-Json | ForEach-Object Policies | Where-Object IsEnforced | ForEach-Object { "   in vigore: $($_.FriendlyName) $($_.PolicyID)" }
    Try-All 'Smart App Control vero'; Events $t
}
# 2. the official example of its rules
if ($p) {
    $t = Get-Date; $f = "$w\regole.xml"; Copy-Item "$x\SmartAppControl.xml" $f
    try {
        [xml]$q = Get-Content $f; $q.SiPolicy.Rules.Rule | Where-Object { $_.Option -like '*Conditional Windows Lockdown*' } | ForEach-Object { [void]$q.SiPolicy.Rules.RemoveChild($_) }; $q.Save($f)
        $id = Set-CIPolicyIdInfo -FilePath $f -PolicyName 'Prova' -ResetPolicyID; $id = "$id" -replace '.*(\{[^}]+\}).*', '$1'; "   id: $id"
        ConvertFrom-CIPolicy -XmlFilePath $f -BinaryFilePath "$w\$id.cip" | Out-Null; "   $(CiTool.exe -up "$w\$id.cip" -json 2>&1 | Out-String)"; Start-Sleep 5
        CiTool.exe -lp -json 2>&1 | Out-String | ConvertFrom-Json | ForEach-Object Policies | Where-Object IsEnforced | ForEach-Object { "   in vigore: $($_.FriendlyName) $($_.PolicyID)" }
        Try-All 'regole ufficiali di esempio'; Events $t
    } catch { Say "regole di esempio: $_" }
}
Say 'fine'
