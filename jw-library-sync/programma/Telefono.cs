using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace JwSync
{
    /// <summary>Something went wrong on the phone. The code says what; the message is for the log.</summary>
    public sealed class PhoneException : Exception
    {
        public readonly string Code;
        public PhoneException(string code, string message) : base(message) { Code = code; }
    }

    public sealed class Device
    {
        public string Serial, State;
        public bool Wireless { get { return Serial.Contains(":") || Serial.Contains("._adb"); } }
    }

    /// <summary>Runs adb, Google's program that talks to Android phones.</summary>
    public sealed class Adb
    {
        readonly string exe;
        public Adb(string exe) { this.exe = exe; }

        public Process Start(params string[] arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo(exe, string.Join(" ", arguments.Select(Quote)))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables["ANDROID_ADB_SERVER_PORT"] = "5041"; // its own server, apart from the one of other programs
            info.EnvironmentVariables["ADB_MDNS"] = "0"; // see Network
            return Process.Start(info);
        }

        /// <summary>Runs one command and returns everything it wrote.</summary>
        public string Run(int seconds, params string[] arguments)
        {
            using (Process p = Start(arguments))
            {
                StringBuilder text = new StringBuilder();
                DataReceivedEventHandler collect = (o, e) => { if (e.Data != null) lock (text) text.Append(e.Data).Append('\n'); };
                p.OutputDataReceived += collect;
                p.ErrorDataReceived += collect;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.StandardInput.Close();
                if (!p.WaitForExit(seconds * 1000))
                {
                    try { p.Kill(); } catch (InvalidOperationException) { }
                    throw new PhoneException("slow", "adb " + string.Join(" ", arguments) + ": nessuna risposta");
                }
                p.WaitForExit(500); // lets the last lines arrive, without waiting for a server that adb may have left running
                lock (text) return text.ToString().Trim();
            }
        }

        /// <summary>The phones that are plugged in or connected, the cable first.</summary>
        public List<Device> Devices()
        {
            List<Device> devices = new List<Device>();
            foreach (string line in Run(20, "devices").Split('\n'))
            {
                string[] parts = line.TrimEnd('\r').Split('\t');
                if (parts.Length == 2) devices.Add(new Device { Serial = parts[0], State = parts[1] });
            }
            return devices.OrderBy(d => d.Wireless ? 1 : 0).ToList();
        }

        static string Quote(string s)
        {
            if (s.Length > 0 && s.IndexOfAny(new[] { ' ', '"', '\t' }) < 0) return s;
            return "\"" + Regex.Replace(s, "(\\\\*)(\"|$)", m => m.Groups[1].Value + m.Groups[1].Value + (m.Groups[2].Length > 0 ? "\\\"" : "")) + "\"";
        }
    }

    /// <summary>What Windows sees of a phone that adb does not find, to say what is missing.</summary>
    public static class Usb
    {
        public enum Sight { Nothing, NoDebugging, NoDriver, Good }

        public static Sight Look()
        {
            Sight sight = Sight.Nothing;
            try
            {
                using (ManagementObjectSearcher search = new ManagementObjectSearcher(@"SELECT PNPClass, CompatibleID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE DeviceID LIKE 'USB\\%'"))
                using (ManagementObjectCollection devices = search.Get())
                    foreach (ManagementObject d in devices)
                        using (d) sight = Judge(sight, d["PNPClass"] as string, d["CompatibleID"] as string[], Convert.ToInt32(d["ConfigManagerErrorCode"], CultureInfo.InvariantCulture));
            }
            catch (Exception e) { if (!(e is ManagementException || e is COMException || e is NotImplementedException || e is UnauthorizedAccessException)) throw; } // it was only to help
            return sight;
        }

        /// <summary>Adds one device to what has been seen until now.</summary>
        public static Sight Judge(Sight sight, string kind, string[] ids, int error)
        {
            bool debugging = ids != null && ids.Contains(@"USB\Class_ff&SubClass_42&Prot_01", StringComparer.OrdinalIgnoreCase); // the way adb presents itself
            if (debugging) return error == 0 ? Sight.Good : Sight.NoDriver;
            return sight == Sight.Nothing && kind == "WPD" ? Sight.NoDebugging : sight; // a phone that shows its files
        }
    }

    /// <summary>What the phone says about JW Library. Times are milliseconds of the phone's own clock.</summary>
    public sealed class PhoneState
    {
        /// <summary>Used: when JW Library was last on the screen. Received: when the user shared a backup by hand, or 0.</summary>
        public long Used, Received;
        /// <summary>InUse: it is on the screen. Closed: not even among the recent apps, so there is no open page to go back to.</summary>
        /// <summary>Sealed: it was turned on and has not been unlocked yet, so it does not say anything about its apps.</summary>
        public bool InUse, Closed, Locked, Sealed;
        long now;
        readonly DateTime seen = DateTime.UtcNow;

        /// <summary>How old this news is.</summary>
        public TimeSpan Age { get { return DateTime.UtcNow - seen; } }

        /// <summary>For how long JW Library has not been used on the phone.</summary>
        public TimeSpan Idle { get { return InUse ? TimeSpan.Zero : TimeSpan.FromMilliseconds(now - Used) + Age; } }

        public static PhoneState Parse(string text)
        {
            Dictionary<string, long> v = text.Split(' ').Select(w => w.Split('=')).Where(w => w.Length == 2)
                .ToDictionary(w => w[0], w => long.Parse(w[1], CultureInfo.InvariantCulture));
            return new PhoneState { now = v["now"], Used = v["used"], Received = v["received"], InUse = v["in-use"] == 1, Closed = v["closed"] == 1, Locked = v["locked"] == 1, Sealed = v["sealed"] == 1 };
        }
    }

    /// <summary>What a synchronization needs from the phone.</summary>
    public interface IPhone
    {
        /// <summary>Has JW Library make a backup and copies it to the PC.</summary>
        void Export(string file);
        /// <summary>Copies the backup that the user has shared by hand with our helper.</summary>
        void Take(string file);
        /// <summary>Has JW Library replace its data with a backup.</summary>
        void Restore(string file);
        /// <summary>Frees the phone at the end.</summary>
        void Close();
    }

    /// <summary>A conversation with our helper on the phone (telefono/src/jwlsync/Driver.java).</summary>
    public sealed class Driver : IPhone, IDisposable
    {
        /// <summary>To be raised together with versionName in telefono/AndroidManifest.xml, otherwise phones keep the helper they have.</summary>
        const string Version = "1";
        public const string Package = "jwlsync.helper", JwLibrary = "org.jw.jwlibrary.mobile";
        const string Return = "/sdcard/Android/data/" + JwLibrary + "/files/sincronizza/ritorno.jwlibrary";

        readonly Adb adb;
        readonly Process process;
        readonly BlockingCollection<string> answers = new BlockingCollection<string>();
        readonly StringBuilder log = new StringBuilder();
        public readonly string Serial;
        /// <summary>The latest news about the phone, kept up to date by the phone itself.</summary>
        public volatile PhoneState State;
        /// <summary>For slow test phones: waiting times are multiplied by this.</summary>
        public static int Pace = 1;

        public Driver(Adb adb, string serial, string apk)
        {
            this.adb = adb;
            Serial = serial;
            string path = Prepare(apk);
            process = adb.Start("-s", serial, "shell", "CLASSPATH=" + path + " app_process / jwlsync.Driver " + Pace);
            process.OutputDataReceived += (o, e) => { Receive(e.Data); };
            process.ErrorDataReceived += (o, e) => { if (e.Data != null) Note(e.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            string hello = Next(30);
            if (!hello.StartsWith("ready")) throw new PhoneException("no-driver", hello);
            Refresh();
        }

        /// <summary>Installs our helper if it is missing or old, and returns where the phone keeps it.</summary>
        string Prepare(string apk)
        {
            string app = Shell("pm path " + JwLibrary);
            if (!app.Contains("package:")) throw new PhoneException("no-app", "JW Library non è sul telefono: " + app);
            string info = Shell("pm path " + Package + "; dumpsys package " + Package + " | grep versionName=");
            if (Regex.Match(info, "versionName=(\\S+)").Groups[1].Value != Version)
            {
                string result = adb.Run(120, "-s", Serial, "install", "-r", apk);
                if (result.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE"))
                {
                    adb.Run(60, "-s", Serial, "uninstall", Package);
                    result = adb.Run(120, "-s", Serial, "install", "-r", apk);
                }
                info = Shell("pm path " + Package);
                if (!info.Contains("package:")) throw new PhoneException("no-helper", result);
            }
            return Regex.Match(info, "package:(\\S+)").Groups[1].Value;
        }

        public string Shell(string command) { return adb.Run(30, "-s", Serial, "shell", command); }

        public bool Alive { get { return !process.HasExited; } }

        /// <summary>Everything the phone wrote, to understand a problem.</summary>
        public string Log { get { lock (log) return log.ToString(); } }

        public void Export(string file) { Fetch(Ask("export", 200), file); }

        public void Take(string file) { Fetch(Ask("received", 30), file); }

        void Fetch(string answer, string file)
        {
            Copy("pull", answer.Substring(0, answer.LastIndexOf(' ')), file);
            if (new FileInfo(file).Length != long.Parse(answer.Substring(answer.LastIndexOf(' ') + 1), CultureInfo.InvariantCulture))
                throw new PhoneException("copy", "la copia del backup non è completa");
        }

        public void Restore(string file)
        {
            Shell("mkdir -p " + Return.Substring(0, Return.LastIndexOf('/')));
            Copy("push", file, Return);
            Ask("restore", 250);
        }

        public void Close()
        {
            Ask("close", 30);
            Thread.Sleep(2000); // the phone notes that the app was closed a moment later
            Refresh();
        }

        /// <summary>Asks for the latest news now, which also shows whether the phone is still there.</summary>
        public void Refresh() { State = PhoneState.Parse(Ask("state", 20)); }

        void Copy(string verb, string from, string to)
        {
            string result = adb.Run(300, "-s", Serial, verb, from, to);
            if (!result.Contains("1 file " + (verb == "pull" ? "pulled" : "pushed"))) throw new PhoneException("copy", result);
        }

        /// <summary>Writes plain bytes: where Windows is set to UTF-8, a text writer would put invisible ones before the first command.</summary>
        void Send(string command)
        {
            byte[] line = Encoding.ASCII.GetBytes(command + "\n");
            process.StandardInput.BaseStream.Write(line, 0, line.Length);
            process.StandardInput.BaseStream.Flush();
        }

        public string Ask(string command, int seconds)
        {
            string old;
            while (answers.TryTake(out old)) { }
            Note("> " + command);
            try { Send(command); }
            catch (IOException) { throw new PhoneException("gone", "il telefono si è scollegato"); }
            string answer = Next(seconds * Pace);
            if (answer.StartsWith("ok ")) return answer.Substring(3);
            string[] parts = answer.Split(new[] { ' ' }, 3);
            throw new PhoneException(parts.Length > 1 ? parts[1] : "unexpected", parts.Length > 2 ? parts[2] : answer);
        }

        string Next(int seconds)
        {
            string line;
            if (!answers.TryTake(out line, seconds * 1000)) throw new PhoneException("slow", "il telefono non risponde");
            if (line == null) throw new PhoneException("gone", "il telefono si è scollegato");
            return line;
        }

        void Receive(string line)
        {
            if (line == null) { answers.Add(null); return; } // the connection ended
            line = line.TrimEnd('\r');
            Note(line);
            if (line.StartsWith("state ")) State = PhoneState.Parse(line);
            else if (line.StartsWith("ok ") || line.StartsWith("error ") || line.StartsWith("ready ")) answers.Add(line);
        }

        void Note(string line)
        {
            lock (log)
            {
                log.Append(DateTime.Now.ToString("HH:mm:ss ")).Append(line).Append("\r\n");
                if (log.Length > 200000) log.Remove(0, 100000);
            }
        }

        public void Dispose()
        {
            try { Send("quit"); process.StandardInput.Close(); } catch (Exception) { }
            if (!process.WaitForExit(4000)) try { process.Kill(); } catch (InvalidOperationException) { }
            process.Dispose();
        }
    }
}
