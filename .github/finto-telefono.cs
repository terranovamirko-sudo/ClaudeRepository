// Temporary: stands in for adb.exe and for a phone with JW Library, whose content is C:\finto\telefono.jwlibrary
using System; using System.IO; using System.Text; using System.Threading;
static class Finto {
    const string Dir = @"C:\finto\";
    static readonly object gate = new object();
    static long Now { get { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; } }
    static void Say(string s) { lock (gate) { Console.Out.Write(s + "\n"); Console.Out.Flush(); } }
    static string Use { get { for (; ; Thread.Sleep(50)) try { return File.ReadAllText(Dir + "uso.txt").Trim(); } catch (IOException) { } } }
    static string State() { string[] u = Use.Split(' '); return "used=" + u[0] + " in-use=" + u[1] + " closed=" + (u[1] == "1" ? "0" : "1") + " screen=1 locked=0 sealed=0 received=0"; }
    static int Main(string[] a) {
        Console.OutputEncoding = new UTF8Encoding(false); string all = string.Join(" ", a);
        lock (gate) try { File.AppendAllText(Dir + "adb.log", DateTime.Now.ToString("HH:mm:ss ") + all + "\r\n"); } catch (IOException) { }
        if (a[0] == "devices") { Say("List of devices attached"); if (File.Exists(Dir + "collegato")) Say("FINTO123\tdevice"); return 0; }
        if (a[0] != "-s") return 0;
        if (a[2] == "pull") { File.Copy(Dir + "telefono.jwlibrary", a[4], true); Say(a[3] + ": 1 file pulled, 0 skipped."); return 0; }
        if (a[2] == "push") { File.Copy(a[3], Dir + "ritorno.jwlibrary", true); Say(a[3] + ": 1 file pushed, 0 skipped."); return 0; }
        string c = a[3];
        if (c.StartsWith("getprop sys.boot_completed; getprop ro.serialno")) Say("1\nFINTO123\nGalaxy Z Fold8 di prova\nSM-F971B");
        else if (c.StartsWith("pm path org.jw")) Say("package:/data/app/jw/base.apk");
        else if (c.StartsWith("pm path jwlsync")) Say("package:/data/app/aiuto/base.apk\n    versionName=1");
        else if (c.StartsWith("CLASSPATH=")) return Driver();
        return 0;
    }
    static int Driver() {
        Say("ready android=37 model=SM-F971B"); bool busy = false; string last = "";
        Thread watch = new Thread(() => { for (; ; Thread.Sleep(1000)) { string s = State(); if (!busy && s != last) { last = s; Say("state now=" + Now + " " + s); } } }); watch.IsBackground = true; watch.Start();
        for (string line; (line = Console.In.ReadLine()) != null;) {
            line = line.Trim(); if (line == "quit") return 0;
            if (line == "state") Say("ok now=" + Now + " " + State());
            else if (line == "export") { busy = true; Say("step create"); Thread.Sleep(3000); File.WriteAllText(Dir + "uso.txt", Now + " 0"); Say("ok /sdcard/x.jwlibrary " + new FileInfo(Dir + "telefono.jwlibrary").Length); }
            else if (line == "restore") { Say("step restore"); Thread.Sleep(3000); File.Copy(Dir + "ritorno.jwlibrary", Dir + "telefono.jwlibrary", true); File.WriteAllText(Dir + "uso.txt", Now + " 0"); Say("ok restored"); }
            else if (line == "close") { busy = false; Say("ok closed"); }
        }
        return 0;
    }
}
