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

$src = 'Sqlite', 'Archivio', 'Unione' | ForEach-Object { "$env:GITHUB_WORKSPACE\jw-library-sync\programma\$_.cs" }
Add-Type -Path $src -ReferencedAssemblies System.Core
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
        Say "scritte $([JwSync.Archive]::Write($d, $a)) modifiche"
    } finally { $d.Dispose() }
}
Step 'condizioni' {
    $v = Wait-For { Find 'WebView' } 40; $r = $v.Current.BoundingRectangle; "   webview $($r.X) $($r.Y) $($r.Width) $($r.Height)"; Start-Sleep 3
    Click ($r.X + $r.Width / 2) ($r.Y + $r.Height / 2); Start-Sleep 1
    $b = Wait-For { 1..10 | ForEach-Object { [W.U]::mouse_event(0x800, 0, 0, -1200, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }; $x = Find 'PrimaryButton'; if ($x.Current.IsEnabled) { $x } } 15
    if ($b) { Press $b 'Accept'; Start-Sleep 4 } else { Say 'Accept non si attiva' }
    "   finestre: $((Items | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Window' } | ForEach-Object { $_.Current.Name }) -join ' / ')"
}
Step 'nota scritta da noi con la app aperta' {
    DbState 'prima'; Nav 'Personal Study'; "   pagina: $(Page)"
    Write-Note 'Nota dal telefono 1' 'arrivata con la app aperta' 'Etichetta prova'; Start-Sleep 3; "   subito: $(Page)"
    Nav 'Home'; Nav 'Personal Study'; "   dopo essere uscito e rientrato: $(Page)"
}
Step 'nota scritta con la app' {
    Press (Find $null 'Add Note') 'Add Note'; Start-Sleep 4; Tree 60
    Keys 'Titolo scritto nella app'; Start-Sleep 2; Keys '{TAB}'; Keys 'Testo scritto nella app'; Start-Sleep 3; DbState 'dopo aver scritto'; "   pagina: $(Page)"
}
Step 'chiusura' {
    Press (Find 'Close') 'Close'; foreach ($s in 1, 3, 6, 10) { Start-Sleep $s; Say "processo: $((Get-Process JWLibrary -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Id) thread=$($_.Threads.Count) sospesi=$(@($_.Threads | Where-Object WaitReason -eq 'Suspended').Count)" }) -join ',')" }
    DbState 'app chiusa'
}
Step 'nota scritta da noi con la app chiusa' {
    Write-Note 'Nota dal telefono 2' 'arrivata con la app chiusa' 'Etichetta prova'; DbState 'dopo'; Start-JW; Nav 'Personal Study'; "   pagina: $(Page)"; DbState 'app riaperta'
}
Say 'fine'
