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

Add-Type -TypeDefinition ([IO.File]::ReadAllText("$env:GITHUB_WORKSPACE\jw-library-sync\programma\Sqlite.cs")) -ReferencedAssemblies System.Core
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, int d, UIntPtr e); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);'
$A = [Windows.Automation.AutomationElement]; $all = [Windows.Automation.Condition]::TrueCondition
function Win { $A::RootElement.FindAll('Children', $all) | Where-Object { $_.Current.Name -like '*JW Library*' -and $_.Current.ClassName -eq 'ApplicationFrameWindow' } | Select-Object -First 1 }
function Items { $v = Win; if ($v) { $v.FindAll('Descendants', $all) } }
function Find($id, $name) { Items | Where-Object { ($id -and $_.Current.AutomationId -eq $id) -or ($name -and $_.Current.Name -like $name) } | Select-Object -First 1 }
function Tree($max) { $n = 0; foreach ($x in Items) { $c = $x.Current; $t = "$($c.Name)" -replace "\s+", ' '; if ($t.Length -gt 80) { $t = $t.Substring(0, 80) }; if ($t -or $c.AutomationId) { "   $($c.ControlType.ProgrammaticName -replace 'ControlType.') id=$($c.AutomationId) '$t' $($c.BoundingRectangle)"; if (++$n -ge $max) { break } } } }
function Click($x, $y) { [void][W.U]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 150; [W.U]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [W.U]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero) }
function Press($x, $what) {
    if (-not $x) { Say "NON TROVATO: $what"; return }
    foreach ($p in 'Invoke', 'SelectionItem', 'Toggle') {
        $o = $null; if (-not $x.TryGetCurrentPattern(("Windows.Automation.$($p)Pattern" -as [type])::Pattern, [ref]$o)) { continue }
        try { if ($p -eq 'Invoke') { $o.Invoke() } elseif ($p -eq 'Toggle') { $o.Toggle() } else { $o.Select() }; Say "premuto $what ($p)"; return } catch { Say "premuto $what ($p): $($_.Exception.Message)" }
    }
    $r = $x.Current.BoundingRectangle; Click ($r.X + $r.Width / 2) ($r.Y + $r.Height / 2); Say "premuto $what (mouse)"
}
function Keys($k) { [Windows.Forms.SendKeys]::SendWait($k) }
function Start-JW { Start-Process "shell:AppsFolder\$($pkg.PackageFamilyName)!App"; for ($i = 0; $i -lt 60 -and -not (Win); $i++) { Start-Sleep -Milliseconds 500 }; Start-Sleep 4; [void][W.U]::SetForegroundWindow([IntPtr](Win).Current.NativeWindowHandle) }
function Files { Get-ChildItem "$data\LocalState" -Recurse -Force -File -ErrorAction SilentlyContinue | Where-Object FullName -NotMatch 'EBWebView|\\Tiles\\|\\Images\\' | ForEach-Object { '   ' + $_.FullName.Substring($data.Length) + "  $($_.Length)  $($_.LastWriteTime.ToString('HH:mm:ss'))" } }
function DbState($t) {
    $f = Get-ChildItem "$data\LocalState" -Recurse -Force -Filter userData.db -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $f) { Say "$t : userData.db non esiste"; return }
    $script:db = $f.FullName
    try {
        $d = New-Object JwSync.Db $f.FullName
        Say "$t : $($f.FullName.Substring($data.Length)) $((Get-ChildItem ($f.FullName + '*') | ForEach-Object { "$($_.Name)=$($_.Length)" }) -join ' ') versione=$($d.Value('PRAGMA user_version')) journal=$($d.Value('PRAGMA journal_mode')) sqlite=$($d.Value('SELECT sqlite_version()'))"
        foreach ($r in $d.Query('SELECT NoteId, Guid, Title, Content, LastModified, Created, UserMarkId, LocationId FROM Note')) { '     nota: ' + ($r -join ' | ') }
        $d.Dispose()
    } catch { Say "$t : $_" }
}
function Step($t, $b) { Say "---- $t"; try { & $b } catch { Say "ERRORE in $t : $_ $($_.InvocationInfo.PositionMessage)" } }

Step 'avvio' { Start-JW; Say "finestra: $((Win).Current.Name)" }
Step 'condizioni' {
    Start-Sleep 6
    $v = Find 'WebView'; $r = $v.Current.BoundingRectangle; "   webview $r"
    Click ($r.X + $r.Width / 2) ($r.Y + 60); Start-Sleep 1; Keys '^{END}'; Start-Sleep 2; Keys '{END}'; Start-Sleep 1
    1..15 | ForEach-Object { [W.U]::mouse_event(0x800, 0, 0, -1200, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
    Start-Sleep 1; $b = Find 'PrimaryButton'; "   Accept attivo: $($b.Current.IsEnabled)"; Press $b 'Accept'; Start-Sleep 5; Tree 25
}
Step 'file' { Files; DbState 'dopo le condizioni' }
Step 'studio personale' { Press (Items | Where-Object { $_.Current.Name -eq 'Personal Study' -and $_.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem' } | Select-Object -First 1) 'Personal Study'; Start-Sleep 5; Tree 80 }
Step 'schema' { $d = New-Object JwSync.Db $db; foreach ($r in $d.Query("SELECT type, name, sql FROM sqlite_master WHERE type IN ('table','index') ORDER BY name")) { "   $($r[0]) $($r[1]): $(([string]$r[2]) -replace '\s+', ' ')" }; $d.Dispose() }
Say 'fine'
