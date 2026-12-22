# Temporary: installs the official JW Library on a throw-away test machine and looks at how it stores notes.
$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$w = "$env:RUNNER_TEMP\jw"; $e = "$env:RUNNER_TEMP\esito"; New-Item -ItemType Directory $w, $e -Force | Out-Null
$clock = [Diagnostics.Stopwatch]::StartNew()
function Say($t) { "[{0,4:0}s] {1}" -f $clock.Elapsed.TotalSeconds, $t }

Say "$((Get-CimInstance Win32_OperatingSystem).Caption) $([Environment]::OSVersion.Version) utente $env:USERNAME sessione $((Get-Process -Id $PID).SessionId)"
Set-TimeZone -Id 'W. Europe Standard Time'; Say "ora italiana: $(Get-Date -Format 's') UTC: $([DateTime]::UtcNow.ToString('s'))"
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

$src = Get-ChildItem "$env:GITHUB_WORKSPACE\jw-library-sync\programma\*.cs" | ForEach-Object FullName
Add-Type -Path $src -ReferencedAssemblies System, System.Core, System.Management, System.Drawing, System.Windows.Forms, System.IO.Compression, System.IO.Compression.FileSystem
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

function Wait-For($b, $seconds) { for ($i = 0; $i -lt $seconds * 2; $i++) { $x = & $b; if ($x) { return $x }; Start-Sleep -Milliseconds 500 } }
function Nav($name) { Press (Items | Where-Object { $_.Current.Name -eq $name -and $_.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem' } | Select-Object -First 1) $name; Start-Sleep 4 }
function Page { (Items | ForEach-Object { $_.Current } | Where-Object { $_.ControlType.ProgrammaticName -match 'Text|Edit|Document' -and $_.BoundingRectangle.X -gt 100 -and $_.BoundingRectangle.Y -gt 60 } | ForEach-Object { "'$($_.Name)'" }) -join ' ' }
function Write-Note($title, $text, $tag) {
    $d = New-Object JwSync.Db $db
    try {
        $a = [JwSync.Archive]::Read($d); $n = New-Object JwSync.Note
        $n.Guid = [guid]::NewGuid().ToString(); $n.Title = $title; $n.Text = $text; $n.Modified = $n.Created = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
        $a.Notes[$n.Guid] = $n
        if ($tag) { $k = "1|$tag"; if (-not $a.Tags.ContainsKey($k)) { $t = New-Object JwSync.Tag; $t.Type = 1; $t.Name = $tag; $a.Tags[$k] = $t }; $a.Tags[$k].Members.Add("N:" + $n.Guid) }
        [void][JwSync.Archive]::Update($d, [Func[JwSync.Archive, JwSync.Archive]] { param($x) $a })
    } finally { $d.Dispose() }
}
Step 'condizioni' {
    $v = Wait-For { Find 'WebView' } 40; $r = $v.Current.BoundingRectangle; "   webview $($r.X) $($r.Y) $($r.Width) $($r.Height)"; Start-Sleep 3
    $b = Wait-For { Click ($r.X + $r.Width / 2) ($r.Y + $r.Height / 2); 1..10 | ForEach-Object { [W.U]::mouse_event(0x800, 0, 0, -1200, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }; Keys '^{END}'; Start-Sleep -Milliseconds 700; $x = Find 'PrimaryButton'; if ($x -and $x.Current.IsEnabled) { $x } } 25
    if ($b) { Press $b 'Accept'; Start-Sleep 4; $x = Wait-For { Find $null 'Decline' } 10; if ($x) { Press $x 'Decline'; Start-Sleep 2 } } else { Say 'Accept non si attiva' }
    "   finestre: $((Items | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Window' } | ForEach-Object { $_.Current.Name }) -join ' / ')"
}

# ---- our program ----------------------------------------------------------------------------------
$repo = "$env:GITHUB_WORKSPACE\jw-library-sync"; $home2 = "$env:LOCALAPPDATA\jw-library-sync"
Add-Type -Namespace W -Name T -MemberDefinition 'public delegate bool F(IntPtr h, IntPtr l); [DllImport("user32.dll")] public static extern bool EnumWindows(F f, IntPtr l); [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, System.Text.StringBuilder t, int n); [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder t, int n); [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);'
function Windows { $l = New-Object Collections.ArrayList; [void][W.T]::EnumWindows({ param($h, $x) if ([W.T]::IsWindowVisible($h)) { $t = New-Object Text.StringBuilder 200; $c = New-Object Text.StringBuilder 200; [void][W.T]::GetWindowText($h, $t, 200); [void][W.T]::GetClassName($h, $c, 200); $p = 0; [void][W.T]::GetWindowThreadProcessId($h, [ref]$p); if ("$t") { [void]$l.Add("'$t' [$c] $((Get-Process -Id $p -ErrorAction SilentlyContinue).Name)") } }; $true }, [IntPtr]::Zero); $l }
function Ours { $A::RootElement.FindAll('Children', $all) | Where-Object { $_.Current.Name -eq 'Sincronizza JW Library' -and $_.Current.ClassName -like 'WindowsForms*' } | Select-Object -First 1 }
function OurTexts { $v = Ours; if ($v) { (($v.FindAll('Descendants', $all) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }) -join ' / ') -replace "\s+", ' ' } else { '(nessuna finestra)' } }
function OurButton($name) { Start-Process "$repo\avvia.bat"; Start-Sleep 6 # brings the window up, as the user would do
    $b = (Ours).FindAll('Descendants', $all) | Where-Object { $_.Current.Name -eq $name } | Select-Object -First 1; if (-not $b) { Say "MANCA IL PULSANTE $name : $(OurTexts)"; return }; $o = $null; if ($b.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$o)) { $o.Invoke() } else { $r = $b.Current.BoundingRectangle; Click ($r.X + $r.Width / 2) ($r.Y + $r.Height / 2) }; Say "premuto '$name'" }
function Outside { # what does not fit in our window
    $v = Ours; if (-not $v) { return }; $all1 = @($v.FindAll('Descendants', $all) | ForEach-Object { $_.Current }); $edge = $v.Current.BoundingRectangle; $bar = ($all1 | Where-Object { $_.Name -eq 'Avvia con Windows' } | Select-Object -First 1).BoundingRectangle
    $all1 | Where-Object { $_.Name -and ($_.BoundingRectangle.Right -gt $edge.Right -or ($_.BoundingRectangle.Y -lt $bar.Y - 4 -and $_.BoundingRectangle.Bottom -gt $bar.Y - 12)) } | ForEach-Object { "'$($_.Name.Substring(0, [Math]::Min(30, $_.Name.Length)))' $($_.BoundingRectangle)" }
}
function Wait-Text($like, $seconds) { $t0 = Get-Date; $x = Wait-For { $t = OurTexts; if ($t -like "*$like*") { $t } } $seconds; if ($x) { Say "OK      '$like' dopo $([int]((Get-Date) - $t0).TotalSeconds) s: $x"; $o = @(Outside); if ($o) { Say "FALLITO esce dalla finestra: $($o -join ' ; ')" } } else { Say "FALLITO '$like' non compare: $(OurTexts)" } }
function Check($ok, $what) { Say $(if ($ok) { "OK      $what" } else { "FALLITO $what" }) }
function OurProcesses { Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object { $_.CommandLine -like '*avvio.ps1*' } }
function Titles($file) { $d = New-Object JwSync.Db $file; try { ($d.Query('SELECT Title FROM Note ORDER BY Created') | ForEach-Object { $_[0] }) -join ', ' } finally { $d.Dispose() } }
function PhoneTitles { $x = [JwSync.Package]::Open('C:\finto\telefono.jwlibrary', 'C:\finto\guarda'); Titles $x }
function Set-Use($open) { [IO.File]::WriteAllText('C:\finto\uso.txt', "$([long]([DateTime]::UtcNow - [DateTime]'1970-01-01').TotalMilliseconds) $open") }
function Phone-Note($title) { # the user writes a note on the phone and leaves the app
    Set-Use 1; $x = [JwSync.Package]::Open('C:\finto\telefono.jwlibrary', 'C:\finto\modifica'); $keep = $db; $script:db = $x; Write-Note $title 'scritta sul telefono: perché è così' 'Dal telefono'; $script:db = $keep
    [JwSync.Package]::Close('C:\finto\modifica', 'C:\finto\telefono.jwlibrary'); Set-Use 0
}

Step 'antivirus' {
    try { Get-MpPreference | ForEach-Object { $_.ExclusionPath } | Where-Object { $_ } | ForEach-Object { Remove-MpPreference -ExclusionPath $_ -ErrorAction Stop }; Set-MpPreference -DisableRealtimeMonitoring $false -DisableScriptScanning $false -DisableIOAVProtection $false -DisableBehaviorMonitoring $false -MAPSReporting Advanced -ErrorAction Stop } catch { Say "impostazioni: $_" }
    Start-Sleep 5; $m = Get-MpComputerStatus; Say "Defender: servizio=$($m.AMServiceEnabled) tempo reale=$($m.RealTimeProtectionEnabled) comportamento=$($m.BehaviorMonitorEnabled) script=$($m.IoavProtectionEnabled) firme=$($m.AntivirusSignatureLastUpdated)"
}
Step 'telefono sul cavo' {
    $n = @(Get-WmiObject -Query "SELECT PNPClass, CompatibleID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE DeviceID LIKE 'ROOT\\%'"); Check ($n.Count -gt 0) "domanda a Windows: $($n.Count) dispositivi"; $n | Select-Object -First 4 | ForEach-Object { "   $($_.PNPClass) $($_.CompatibleID -join ',') $($_.ConfigManagerErrorCode)" }
    $t = Get-Date; "   ora: $([JwSync.Usb]::Look()) in $([int]((Get-Date) - $t).TotalMilliseconds) ms"; $S = [JwSync.Usb+Sight]; $adb = [string[]]('USB\Class_FF&SubClass_42&Prot_01', 'USB\Class_FF&SubClass_42', 'USB\Class_FF'); $mtp = [string[]]('USB\MS_COMP_MTP', 'USB\Class_06&SubClass_01&Prot_01')
    Check ([JwSync.Usb]::Judge($S::Nothing, 'WPD', $mtp, 0) -eq 'NoDebugging') 'telefono senza debug'; Check ([JwSync.Usb]::Judge($S::NoDebugging, $null, $adb, 28) -eq 'NoDriver') 'telefono senza driver'; Check ([JwSync.Usb]::Judge($S::NoDebugging, 'USBDevice', $adb, 0) -eq 'Good') 'telefono a posto'
    Check ([JwSync.Usb]::Judge($S::NoDriver, 'WPD', $mtp, 0) -eq 'NoDriver') 'ordine diverso'; Check ([JwSync.Usb]::Judge($S::Nothing, 'HIDClass', $null, 0) -eq 'Nothing') 'mouse'
}
Step 'programma rovinato' { # the message must be visible even though the program was started hidden
    Copy-Item $repo "$w\rovinato" -Recurse; Add-Content "$w\rovinato\programma\Rete.cs" 'questo non e'' C#'; Start-Process "$w\rovinato\avvia.bat"
    $x = Wait-For { $A::RootElement.FindAll('Children', $all) | Where-Object { $_.Current.Name -eq 'Sincronizza JW Library' -and $_.Current.ClassName -eq '#32770' } | Select-Object -First 1 } 60; Check $x 'messaggio di errore visibile'
    if ($x) { "   $((($x.FindAll('Descendants', $all) | ForEach-Object { $_.Current.Name }) -join ' / ') -replace '\s+', ' ')" } else { "   finestre: $((Windows) -join ' ; ')" }
    OurProcesses | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }; Start-Sleep 1
}
Step 'primo avvio senza telefono' {
    DbState 'prima'; "   finestre prima: $((Windows) -join ' ; ')"
    $t = Get-Date; Start-Process "$repo\avvia.bat"; $x = Wait-For { Ours } 60; Check $x "finestra dopo $([int]((Get-Date) - $t).TotalMilliseconds) ms"
    if (-not $x) { "   finestre: $((Windows) -join ' ; ')"; Get-Content "$home2\diario.txt" -Encoding UTF8 -ErrorAction SilentlyContinue; exit 1 }
    Wait-Text 'Collega il telefono con il cavo' 90; "   finestre: $((Windows) -join ' ; ')"
    "   processi: $((OurProcesses | ForEach-Object { "$($_.ProcessId)" }) -join ',')  adb: $((Get-Process adb -ErrorAction SilentlyContinue | ForEach-Object Path) -join ',')"; "   in ascolto sulla rete: $((Get-NetUDPEndpoint -LocalPort 5353 -ErrorAction SilentlyContinue | ForEach-Object { (Get-Process -Id $_.OwningProcess).Name } | Sort-Object -Unique) -join ',') ; adb: $((Get-NetTCPConnection -State Listen | Where-Object { (Get-Process -Id $_.OwningProcess).Name -eq 'adb' } | ForEach-Object { "$($_.LocalAddress):$($_.LocalPort)" }) -join ',')"; Get-ChildItem "$home2\adb" | ForEach-Object { "   $($_.Name) $($_.Length) firma=$((Get-AuthenticodeSignature $_.FullName).Status)" }
    $o = $null; $x = Ours; if ($x) { [void]$x.TryGetCurrentPattern([Windows.Automation.WindowPattern]::Pattern, [ref]$o); $o.Close() }; [void](Wait-For { -not (OurProcesses) } 20); Start-Sleep 2
    Check (-not (OurProcesses)) 'chiudendo la finestra prima della configurazione il programma finisce'; Check (-not (Get-Process adb -ErrorAction SilentlyContinue)) 'adb non resta acceso'
}
Step 'prima sincronizzazione con JW Library aperta' {
    OurProcesses | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }; Get-Process adb -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
    New-Item -ItemType Directory C:\finto -Force | Out-Null; Add-Type -Path "$env:GITHUB_WORKSPACE\.github\finto-telefono.cs" -OutputAssembly C:\finto\adb.exe -OutputType ConsoleApplication; Copy-Item C:\finto\adb.exe "$home2\adb\adb.exe" -Force
    [JwSync.Package]::Make($db, 'C:\finto\lavoro', 'C:\finto\telefono.jwlibrary', 'Samsung_SM-F971B'); Phone-Note 'Nota dal telefono 1'; Write-Note 'Nota del PC 1' 'scritta sul PC' $null; New-Item C:\finto\collegato -Force | Out-Null
    "   PC: $(Titles $db)   telefono: $(PhoneTitles)"; Start-Process "$repo\avvia.bat"
    Wait-Text 'Trovato: Galaxy Z Fold8 di prova' 60; OurButton 'Inizia'; Wait-Text 'Ci sono novità dal telefono' 60; Check ((PhoneTitles) -like '*Nota del PC 1*') "sul telefono: $(PhoneTitles)"
    OurButton 'Chiudi e riapri JW Library'; Wait-Text 'Telefono e PC hanno le stesse note' 60; Check ((Titles $db) -like '*Nota dal telefono 1*') "sul PC: $(Titles $db)"
    [void](Wait-For { Win } 30); Start-Sleep 6; Nav 'Personal Study'; $p = Page; Check ($p -like '*Nota dal telefono 1*' -and $p -like '*Nota del PC 1*') "JW Library mostra: $p"
}
Step 'automatica, dal telefono, con JW Library chiusa' {
    Press (Find 'Close') 'Close'; Start-Sleep 3; Phone-Note 'Nota dal telefono 2'; $t = Get-Date; [void](Wait-For { (Titles $db) -like '*Nota dal telefono 2*' } 70); Check ((Titles $db) -like '*Nota dal telefono 2*') "sul PC dopo $([int]((Get-Date) - $t).TotalSeconds) s: $(Titles $db)"
}
Step 'automatica, dal PC, scrivendo nella app vera' {
    Start-JW; Nav 'Personal Study'; $p = Page; Check ($p -like '*Nota dal telefono 2*') "JW Library mostra: $p"
    Press (Find $null 'Add Note') 'Add Note'; Start-Sleep 4; Keys 'Scritta nella app del PC'; $t = Get-Date; [void](Wait-For { (([JwSync.Archive]::Read([JwSync.Package]::Open('C:\finto\telefono.jwlibrary', 'C:\finto\guarda')).Notes.Values | ForEach-Object { "$($_.Title)$($_.Text)" }) -join ',') -like '*Scritta nella app del PC*' } 240)
    $n = ([JwSync.Archive]::Read([JwSync.Package]::Open('C:\finto\telefono.jwlibrary', 'C:\finto\guarda')).Notes.Values | ForEach-Object { "$($_.Title)|$($_.Text)" }) -join ', '; Check ($n -like '*Scritta nella app del PC*') "sul telefono dopo $([int]((Get-Date) - $t).TotalSeconds) s: $n"; Say (OurTexts)
    $n = [JwSync.Archive]::Read($db).Notes.Values | Where-Object { "$($_.Title)$($_.Text)" -like '*Scritta nella app del PC*' } | Select-Object -First 1; $m = ([DateTime]::UtcNow - $n.ModifiedTime).TotalMinutes; Check ($m -ge 0 -and $m -lt 8) "data della nota scritta nella app: $($n.Modified) creata $($n.Created), $([int]$m) minuti fa"
    Phone-Note 'Nota dal telefono 3'; Wait-Text 'Ci sono novità dal telefono' 60; OurButton 'Chiudi e riapri JW Library'; Wait-Text 'Telefono e PC hanno le stesse note' 60; Check ((Titles $db) -like '*Nota dal telefono 3*') "sul PC: $(Titles $db)"
    [void](Wait-For { Win } 30); Start-Sleep 6; Nav 'Personal Study'; $p = Page; Check ($p -like '*Nota dal telefono 3*' -and $p -like '*Scritta nella app del PC*') "JW Library mostra: $p"
}
Step 'copia vecchia ripristinata sul PC' { # with the app's own command, as the instructions say
    $x = [JwSync.Package]::Open("$([Environment]::GetFolderPath('MyDocuments'))\JW Library - copie di sicurezza\Prima della prima sincronizzazione - PC.jwlibrary", 'C:\finto\vecchia'); $old = Titles $x
    $d = New-Object JwSync.Db $x; $d.Run("UPDATE Note SET LastModified='2026-01-01T00:00:00Z'"); $d.Dispose(); [JwSync.Package]::Make($x, 'C:\finto\lavoro2', 'C:\finto\vecchia.jwlibrary', 'PC')
    Press (Find 'Close') 'Close'; Start-Sleep 4; $first = [JwSync.Archive]::Read($x); $now = [JwSync.Archive]::Read($db); $g = $first.Notes.Keys | Where-Object { $now.Notes.ContainsKey($_) } | Select-Object -First 1; "   prima sul PC: $(Titles $db) ; copia vecchia: $old"
    $d = New-Object JwSync.Db $db; $now.Notes[$g].Text = 'testo nuovo'; $now.Notes[$g].Modified = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ'); [void][JwSync.Archive]::Update($d, [Func[JwSync.Archive, JwSync.Archive]] { param($y) $now }); $d.Dispose()
    [void](Wait-For { ([JwSync.Archive]::Read([JwSync.Package]::Open('C:\finto\telefono.jwlibrary', 'C:\finto\guarda')).Notes.Values | ForEach-Object { $_.Text }) -contains 'testo nuovo' } 120); Start-Sleep 8; Say "testo nuovo sul telefono: $(OurTexts)"
    Start-JW; Nav 'Personal Study'; $q = Items | Where-Object { $_.Current.Name -like '*ackup*' } | Select-Object -First 1; if (-not $q) { Tree 90 }; Press $q 'Backup and restore'; Start-Sleep 3
    $q = Items | Where-Object { $_.Current.Name -like 'Restore*' } | Select-Object -First 1; if (-not $q) { Tree 90 }; Press $q 'Restore a backup'; Start-Sleep 6; "   finestre: $((Windows) -join ' ; ')"
    Keys 'C:\finto\vecchia.jwlibrary{ENTER}'; Start-Sleep 6; "   pagina: $((Items | ForEach-Object { $_.Current.Name } | Where-Object { $_ } | Select-Object -Last 14) -join ' / ')"
    $q = Items | Where-Object { $_.Current.Name -like 'Restore*' -and $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' } | Select-Object -Last 1; if (-not $q) { Tree 90 }; Press $q 'Restore'; Start-Sleep 8; "   pagina: $((Items | ForEach-Object { $_.Current.Name } | Where-Object { $_ } | Select-Object -Last 14) -join ' / ')"
    Check ((Titles $db) -eq $old) "la vera app ha ripristinato la copia: $(Titles $db)"; DbState 'dopo il ripristino'
    if ((Titles $db) -ne $old) { $d = New-Object JwSync.Db $db; [void][JwSync.Archive]::Update($d, [Func[JwSync.Archive, JwSync.Archive]] { param($y) $first }); $d.Dispose() }
    Wait-Text 'Sul PC c''è una copia vecchia delle note' 260; OurButton 'Sì, usalo anche sul telefono'; Wait-Text 'Telefono e PC hanno le stesse note' 60
    Check ((PhoneTitles) -eq $old -and (Titles $db) -eq $old) "come la copia vecchia: telefono $(PhoneTitles) ; PC $(Titles $db)"
}
Step 'avvio con Windows' {
    $l = "$([Environment]::GetFolderPath('Startup'))\Sincronizza JW Library.lnk"; Check (Test-Path $l) 'collegamento in Esecuzione automatica'; if (Test-Path $l) { $k = (New-Object -ComObject WScript.Shell).CreateShortcut($l); "   $($k.TargetPath) $($k.Arguments) $($k.WindowStyle)" }
    OurProcesses | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }; Start-Sleep 2; Start-Process $l; [void](Wait-For { OurProcesses } 30); Start-Sleep 12
    Check ([bool](OurProcesses)) 'il programma e'' partito'; Check (-not (Ours)) 'senza aprire la finestra'; "   finestre: $((Windows) -join ' ; ')"; Start-Process "$repo\avvia.bat"; Wait-Text 'Telefono e PC hanno le stesse note' 40; "   copie in funzione: $(@(OurProcesses).Count)"
}
Step 'antivirus, dopo' {
    & "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" -Scan -ScanType 3 -File $repo -DisableRemediation | Select-Object -Last 4 | ForEach-Object { "   $_" }
    & "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" -Scan -ScanType 3 -File $home2 -DisableRemediation | Select-Object -Last 4 | ForEach-Object { "   $_" }
    $d = Get-MpThreatDetection; Check (-not $d) "nessun avviso di Defender"; $d | ForEach-Object { "   $($_.ThreatID) $($_.Resources -join ' ')" }
}
Say 'diario:'; Get-Content "$home2\diario.txt" -Encoding UTF8 | ForEach-Object { "   $_" }; "   copie: $((Get-ChildItem ([Environment]::GetFolderPath('MyDocuments') + '\JW Library - copie di sicurezza') -ErrorAction SilentlyContinue | ForEach-Object Name) -join ' ; ')"
Say 'fine'
