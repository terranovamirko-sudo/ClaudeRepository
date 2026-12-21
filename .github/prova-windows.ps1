# Temporary: tries jw-library-sync on real Windows PowerShell 5.1, with a fake phone and real key presses.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$source = Join-Path $env:GITHUB_WORKSPACE 'jw-library-sync'
$work = Join-Path $env:RUNNER_TEMP 'prova'
New-Item -ItemType Directory $work -Force | Out-Null
"PowerShell $($PSVersionTable.PSVersion) su $([Environment]::OSVersion.VersionString)"

Add-Type -OutputAssembly "$work\adb.exe" -OutputType ConsoleApplication -TypeDefinition @'
using System; using System.IO; using System.Threading;
static class Adb {
    static string F = Environment.GetEnvironmentVariable("FAKE");
    static string Read(string n) { string p = Path.Combine(F, n); return File.Exists(p) ? File.ReadAllText(p) : ""; }
    static void Log(string s) { for (int i = 0; i < 50; i++) { try { File.AppendAllText(Path.Combine(F, "log.txt"), s + "\n"); return; } catch (IOException) { Thread.Sleep(20); } } }
    static int Main(string[] a) {
        string all = string.Join("|", a); Log("adb|" + all);
        if (a[0] == "devices") {
            if (!File.Exists(Path.Combine(F, "server"))) {
                File.WriteAllText(Path.Combine(F, "server"), "");
                Console.Error.WriteLine("* daemon not running; starting now at tcp:5037"); Console.Error.WriteLine("* daemon started successfully");
            }
            Console.WriteLine("List of devices attached"); Console.Write(Read("devices.txt")); Console.WriteLine();
        } else if (all == "mdns|services") { Console.WriteLine("List of discovered mdns services"); Console.Write(Read("mdns.txt")); }
        else if (a[0] == "pair") {
            if (a[2] != "123456") { Console.Error.WriteLine("Failed: Wrong password or connection was dropped."); return 1; }
            Console.WriteLine("Successfully paired to " + a[1] + " [guid=adb-X]");
            File.WriteAllText(Path.Combine(F, "devices.txt"), "adb-X-AbC (2)._adb-tls-connect._tcp\tdevice\n");
        } else if (a[0] == "connect") { Console.WriteLine("connected to " + a[1]); File.WriteAllText(Path.Combine(F, "devices.txt"), a[1] + "\tdevice\n"); }
        else if (all.Contains("|shell|")) { Console.WriteLine("model=SM-S918B\nsdk=34\npackage:/data/app/x/base.apk"); }
        return 0;
    }
}
'@
Add-Type -OutputAssembly "$work\scrcpy.exe" -OutputType ConsoleApplication -ReferencedAssemblies System.Windows.Forms, System.Core -TypeDefinition @'
using System; using System.IO; using System.Linq; using System.Windows.Forms;
static class Scrcpy {
    [STAThread] static int Main(string[] a) {
        string f = Environment.GetEnvironmentVariable("FAKE"), log = Path.Combine(f, "log.txt"), q = Path.Combine(f, "exits.txt");
        File.AppendAllText(log, "scrcpy|" + string.Join("|", a) + "\n");
        string[] exits = File.Exists(q) ? File.ReadAllLines(q) : new string[0];
        if (exits.Length > 0) { File.WriteAllLines(q, exits.Skip(1).ToArray()); Console.Error.WriteLine("ERROR: finto errore " + exits[0]); return int.Parse(exits[0]); }
        Form w = new Form(); w.Text = a.First(delegate(string s) { return s.StartsWith("--window-title="); }).Substring(15);
        w.FormClosing += delegate(object o, FormClosingEventArgs e) { File.AppendAllText(log, "chiusa|" + e.CloseReason + "\n"); };
        Application.Run(w); return 0;
    }
}
'@
# Reads the text shown in another console window, or presses keys in it.
Add-Type -OutputAssembly "$work\tasti.exe" -OutputType ConsoleApplication -TypeDefinition @'
using System; using System.IO; using System.Runtime.InteropServices; using System.Text;
static class Con {
    [StructLayout(LayoutKind.Sequential)] struct COORD { public short X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct CSBI { public COORD Size, Cursor; public short Attr, L, T, R, B; public COORD Max; }
    [StructLayout(LayoutKind.Explicit, CharSet = CharSet.Unicode)] struct INPUT { [FieldOffset(0)] public ushort Type; [FieldOffset(4)] public int Down; [FieldOffset(8)] public ushort Repeat; [FieldOffset(10)] public ushort Vk; [FieldOffset(12)] public ushort Scan; [FieldOffset(14)] public char C; [FieldOffset(16)] public uint State; }
    [DllImport("kernel32.dll")] static extern bool FreeConsole();
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFileW(string n, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
    [DllImport("kernel32.dll")] static extern bool GetConsoleScreenBufferInfo(IntPtr h, out CSBI i);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool ReadConsoleOutputCharacterW(IntPtr h, [Out] char[] b, uint len, COORD c, out uint n);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool WriteConsoleInputW(IntPtr h, INPUT[] r, uint n, out uint w);
    static int Main(string[] a) {
        FreeConsole(); if (!AttachConsole(uint.Parse(a[1]))) return Marshal.GetLastWin32Error();
        uint n;
        if (a[0] == "read") {
            IntPtr h = CreateFileW("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); CSBI i; GetConsoleScreenBufferInfo(h, out i);
            StringBuilder s = new StringBuilder();
            for (short y = 0; y <= i.Cursor.Y; y++) { char[] b = new char[i.Size.X]; COORD c; c.X = 0; c.Y = y; ReadConsoleOutputCharacterW(h, b, (uint)b.Length, c, out n); s.Append(new string(b, 0, (int)n).TrimEnd()).Append('\n'); }
            File.WriteAllText(a[2], s.ToString());
        } else {
            IntPtr h = CreateFileW("CONIN$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            foreach (char k in a[2].Replace("{ENTER}", "\r").Replace("{ESC}", "\x1b")) {
                INPUT[] r = new INPUT[2]; ushort vk = k == '\r' ? (ushort)13 : k == '\x1b' ? (ushort)27 : (ushort)char.ToUpper(k);
                for (int j = 0; j < 2; j++) { r[j].Type = 1; r[j].Down = 1 - j; r[j].Repeat = 1; r[j].Vk = vk; r[j].C = k; }
                WriteConsoleInputW(h, r, 2, out n);
            }
        }
        return 0;
    }
}
'@

function New-Case($name, [switch]$Real) {
    $dir = "$work\$name"
    New-Item -ItemType Directory $dir | Out-Null
    if (-not $Real) {
        $bin = New-Item -ItemType Directory "$dir\jw-library-sync\scrcpy-win64-v5.1"
        Copy-Item "$work\adb.exe", "$work\scrcpy.exe" $bin.FullName
    }
    $env:FAKE = $dir; $env:LOCALAPPDATA = $dir; $script:case = $dir
}
function Open-Bat($folder = $source) { $p = Start-Process (Join-Path $folder 'avvia.bat') -PassThru; $null = $p.Handle; $p }  # same as a double click
function Get-Screen($p) { & "$work\tasti.exe" read $p.Id "$work\screen.txt"; if ($LASTEXITCODE) { return '' }; [IO.File]::ReadAllText("$work\screen.txt") }
function Send-Keys($p, $keys) { & "$work\tasti.exe" keys $p.Id $keys }
function Get-Log($kind) { $lines = if (Test-Path "$case\log.txt") { [IO.File]::ReadAllLines("$case\log.txt") | Where-Object { $_ -like "$kind|*" } }; , @($lines) }
function Wait-For([scriptblock]$test, $what, $p, $secs = 40) {
    $end = (Get-Date).AddSeconds($secs)
    while ((Get-Date) -lt $end) { if (& $test) { return }; Start-Sleep -Milliseconds 300 }
    throw "non succede: $what. Schermo:`n$(if ($p) { Get-Screen $p })`nRegistro:`n$((Get-Log '*') -join "`n")"
}
function Wait-Screen($p, $text, $secs = 40) { Wait-For { (Get-Screen $p).Contains($text) } "scritta '$text'" $p $secs }
function Assert($ok, $what) { if (-not $ok) { throw "falso: $what`nRegistro:`n$((Get-Log '*') -join "`n")" } }
function Assert-Ended($p, $code) { Assert $p.WaitForExit(15000) 'avvia.bat termina'; Assert ($p.ExitCode -eq $code) "codice di uscita $code (era $($p.ExitCode))" }
function Get-Windows { @(Get-Process scrcpy -ErrorAction SilentlyContinue | Where-Object MainWindowTitle -EQ 'JW Library (telefono)') }
function Close-Window { Get-Windows | ForEach-Object { $null = $_.CloseMainWindow() } }
$cable = "R5CT123`tdevice`n"

$tests = [ordered]@{
    'primo avvio vero: download, adb vero, accenti, tasti I ed Esc' = {
        New-Case reale -Real
        $p = Open-Bat; Wait-Screen $p 'Tasti:' 120
        $s = Get-Screen $p; Write-Host $s
        Assert ($s.Contains('Primo avvio: scarico scrcpy 5.1') -and $s.Contains('Non vedo ancora il telefono')) 'messaggi iniziali'
        Assert (-not $s.Contains('daemon')) 'niente messaggi di adb a video'
        Send-Keys $p 'i'; Wait-Screen $p 'che vedi lì'; Send-Keys $p '{ENTER}'; Start-Sleep 2; Send-Keys $p '{ESC}'; Assert-Ended $p 0
        $script:real = "$case\jw-library-sync\scrcpy-win64-v5.1"
        Write-Host ((& "$real\adb.exe" version) -join "`n")
        & "$real\adb.exe" kill-server
    }
    'cavo, cartella con spazi parentesi e accenti, secondo doppio clic' = {
        New-Case cavo; [IO.File]::WriteAllText("$case\devices.txt", $cable)
        $folder = "$work\Cartella di prova (1) perché\jw-library-sync"; Copy-Item $source $folder -Recurse
        $a = Open-Bat $folder; Wait-For { (Get-Windows).Count -eq 1 } 'finestra aperta' $a
        $script:args1 = (Get-Log scrcpy)[0].Split('|') | Select-Object -Skip 1
        Write-Host ($args1 -join "`n")
        $expected = '--serial=R5CT123|--start-app=org.jw.jwlibrary.mobile|--window-title=JW Library (telefono)|--video-bit-rate=16M|--keep-active|--mouse-bind=b-b-|--new-display=1280x900/160|--flex-display|--no-vd-system-decorations|--no-vd-destroy-content|--display-ime-policy=hide'
        Assert (($args1 -join '|') -eq $expected) 'opzioni passate a scrcpy'
        $b = Open-Bat $folder; Wait-For { (Get-Log scrcpy).Count -eq 2 -and (Get-Windows).Count -eq 1 } 'seconda finestra al posto della prima' $b
        Assert ((Get-Log chiusa) -join ',' -eq 'chiusa|TaskManagerClosing') 'la prima finestra riceve una chiusura normale (WM_CLOSE)'
        Assert $a.WaitForExit(15000) 'la prima copia termina'
        Close-Window; Assert-Ended $b 0
    }
    'scrcpy vero accetta le opzioni' = {
        $ErrorActionPreference = 'Continue'
        $out = (& "$real\scrcpy.exe" @args1 2>&1 | ForEach-Object { "$_" }) -join "`n"; & "$real\adb.exe" kill-server
        Write-Host $out
        Assert ($out -match 'Could not find any ADB device' -and $out -notmatch 'unknown|unrecognized|invalid') 'manca solo il telefono'
        $bad = (& "$real\scrcpy.exe" @args1 --opzione-inventata 2>&1 | ForEach-Object { "$_" }) -join "`n"
        Write-Host $bad; Assert ($bad -match 'unknown|unrecognized|invalid') 'controprova: un''opzione inventata viene rifiutata'
    }
    'due copie in attesa: resta solo l''ultima' = {
        New-Case copie
        $a = Open-Bat; Wait-Screen $a 'Tasti:'; $b = Open-Bat; Assert $a.WaitForExit(20000) 'la prima copia viene sostituita'
        [IO.File]::WriteAllText("$case\devices.txt", $cable); Wait-For { (Get-Windows).Count -ge 1 } 'finestra aperta' $b
        Start-Sleep 3; Assert ((Get-Log scrcpy).Count -eq 1) 'una sola finestra'; Close-Window; Assert-Ended $b 0
    }
    'primo collegamento senza cavo con il tasto A' = {
        New-Case accoppia; [IO.File]::WriteAllText("$case\mdns.txt", "adb-X`t_adb-tls-connect._tcp`t192.168.1.20:41000`nadb-X`t_adb-tls-pairing._tcp`t192.168.1.20:37123`n")
        $p = Open-Bat; Wait-Screen $p 'Tasti:'; Send-Keys $p 'a'; Wait-Screen $p 'per annullare)'; Send-Keys $p '123 456{ENTER}'
        Wait-Screen $p 'non dovrai più rifarlo'; Wait-For { (Get-Windows).Count -eq 1 } 'finestra aperta' $p; Write-Host (Get-Screen $p)
        Assert ((Get-Log adb) -contains 'adb|pair|192.168.1.20:37123|123456') 'codice inviato senza spazio'
        Assert ((Get-Log scrcpy)[0].StartsWith('scrcpy|--serial=adb-X-AbC (2)._adb-tls-connect._tcp|')) 'nome del telefono con spazio e parentesi'
        Close-Window; Assert-Ended $p 0
    }
    'collegamento interrotto e ripreso' = {
        New-Case interrotto; [IO.File]::WriteAllText("$case\devices.txt", $cable); [IO.File]::WriteAllText("$case\exits.txt", "2`n")
        $p = Open-Bat; Wait-Screen $p 'interrotto'; Wait-For { (Get-Windows).Count -eq 1 } 'finestra riaperta' $p; Close-Window; Assert-Ended $p 0
    }
    'errore di scrcpy: messaggio leggibile' = {
        New-Case errore; [IO.File]::WriteAllText("$case\devices.txt", $cable); [IO.File]::WriteAllText("$case\exits.txt", "1`n")
        $p = Open-Bat; Wait-Screen $p 'Premi Invio'; $s = Get-Screen $p; Write-Host $s; Assert $s.Contains('non si è aperta: il motivo') 'messaggio'; Send-Keys $p '{ENTER}'; Assert-Ended $p 1
    }
    'avvia.bat da solo, zip non estratto' = {
        $alone = New-Item -ItemType Directory "$work\solo"; Copy-Item "$source\avvia.bat" $alone.FullName
        $p = Open-Bat $alone.FullName; Wait-Screen $p 'Estrai prima tutta la cartella'; Send-Keys $p '{ENTER}'; Assert-Ended $p 1
    }
}
$good = 0
foreach ($name in $tests.Keys) {
    Write-Host "::group::$name"; $t = Get-Date; $err = $null
    try { & $tests[$name] } catch { $err = "$($_.Exception.Message) ($($_.InvocationInfo.ScriptLineNumber))" }
    Get-Process scrcpy -ErrorAction SilentlyContinue | Stop-Process -Force
    Write-Host '::endgroup::'
    if ($err) { "KO  $name`n$err" } else { $good++; "OK  $name ($([int]((Get-Date) - $t).TotalSeconds) s)" }
}
"RISULTATO $good su $($tests.Count)"
if ($good -ne $tests.Count) { exit 1 }
