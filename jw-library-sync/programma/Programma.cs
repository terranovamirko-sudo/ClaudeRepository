using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace JwSync
{
    /// <summary>A few facts to remember from one start to the next, one per line: name=value.</summary>
    public sealed class Settings
    {
        readonly string file;
        readonly Dictionary<string, string> values = new Dictionary<string, string>();

        public Settings(string file)
        {
            this.file = file;
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file))
            {
                int at = line.IndexOf('=');
                if (at > 0) values[line.Substring(0, at)] = line.Substring(at + 1);
            }
        }

        public string this[string name]
        {
            get { string v; return values.TryGetValue(name, out v) ? v : ""; }
            set
            {
                if (this[name] == value) return;
                values[name] = value;
                File.WriteAllLines(file, values.Select(v => v.Key + "=" + v.Value).ToArray());
            }
        }
    }

    /// <summary>What happened and when, to understand a problem later. The user's notes are never written here.</summary>
    public sealed class Diary
    {
        public readonly string Location;
        public Diary(string file) { Location = file; }

        public void Write(string text)
        {
            lock (this)
            {
                try
                {
                    FileInfo info = new FileInfo(Location);
                    if (info.Exists && info.Length > 1000000)
                    {
                        string all = File.ReadAllText(Location);
                        File.WriteAllText(Location, all.Substring(all.Length / 2), new UTF8Encoding(true));
                    }
                    File.AppendAllText(Location, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss  ") + text.TrimEnd() + "\r\n", new UTF8Encoding(true));
                }
                catch (IOException) { }
            }
        }
    }

    /// <summary>The JW Library app of this PC.</summary>
    public sealed class PcApp
    {
        delegate bool WindowSeen(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowSeen seen, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);

        string family;
        /// <summary>The file where the app keeps notes and highlights.</summary>
        public string Database { get; private set; }

        /// <summary>Looks for the app's data, which is there once the app has been opened for the first time.</summary>
        public bool Find()
        {
            if (Database != null && File.Exists(Database)) return true;
            Database = null;
            string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
            if (!Directory.Exists(packages)) return false;
            foreach (string folder in Directory.GetDirectories(packages, "WatchtowerBibleandTractSo.45909CDBADF3C_*"))
            {
                string file = Path.Combine(Path.Combine(Path.Combine(folder, "LocalState"), "Userdata"), Package.Database);
                if (!File.Exists(file)) continue;
                family = Path.GetFileName(folder);
                Database = file;
            }
            return Database != null;
        }

        public bool IsOpen
        {
            get
            {
                foreach (Process p in Process.GetProcessesByName("JWLibrary"))
                    using (p)
                    {
                        // Windows can keep an app ready in the background, without a window
                        try { if (Window() != IntPtr.Zero || (DateTime.Now - p.StartTime).TotalSeconds < 30) return true; }
                        catch (InvalidOperationException) { } // it has just ended
                        catch (Win32Exception) { return true; } // Windows does not say when it was started
                    }
                return false;
            }
        }

        static IntPtr Window()
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((window, data) =>
            {
                StringBuilder text = new StringBuilder(200);
                GetClassName(window, text, text.Capacity);
                if (text.ToString() != "ApplicationFrameWindow") return true;
                GetWindowText(window, text, text.Capacity);
                if (text.ToString().Contains("JW Library")) found = window;
                return found == IntPtr.Zero;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>Closes the app as its X does, and waits until it has really ended.</summary>
        public bool Close()
        {
            IntPtr window = Window();
            if (window != IntPtr.Zero) PostMessage(window, 0x10 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
            for (int i = 0; i < 60; i++, Thread.Sleep(250)) if (Process.GetProcessesByName("JWLibrary").Length == 0) return true;
            return false;
        }

        public void Open() { Process.Start("explorer.exe", "shell:AppsFolder\\" + family + "!App"); }

        /// <summary>Is different every time something has been written.</summary>
        public string Stamp
        {
            get
            {
                return string.Join(" ", new[] { Database, Database + "-wal" }.Select(f =>
                {
                    FileInfo info = new FileInfo(f);
                    return info.Exists ? info.Length + "@" + info.LastWriteTimeUtc.Ticks : "-";
                }));
            }
        }
    }

    /// <summary>
    /// Downloads adb, Google's program that talks to phones. It comes from the official release of scrcpy, a well-known
    /// free program that includes it, because that file never changes and can be compared with a known fingerprint.
    /// </summary>
    static class Tool
    {
        const string Address = "https://github.com/Genymobile/scrcpy/releases/download/v5.1/scrcpy-win32-v5.1.zip";
        const string Fingerprint = "cc2a110e7caa93f32aa2c9a0cc2d5e8158fabfb07e30e38a276f04839986b641";

        /// <summary>Returns where adb is, or null if it has not been downloaded yet.</summary>
        public static string Find(string folder)
        {
            string exe = Path.Combine(folder, "adb.exe");
            return File.Exists(exe) ? exe : null;
        }

        public static void Download(string folder)
        {
            string zip = Path.Combine(folder, "scrcpy.zip");
            Directory.CreateDirectory(folder);
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (WebClient web = new WebClient()) web.DownloadFile(Address, zip);
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(zip))
                if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != Fingerprint)
                    throw new WebException("Il file scaricato non è quello ufficiale.");
            using (ZipArchive archive = ZipFile.OpenRead(zip))
                foreach (string name in new[] { "AdbWinApi.dll", "AdbWinUsbApi.dll", "adb.exe" }) // adb.exe last: when it is there, everything is
                    archive.Entries.First(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ExtractToFile(Path.Combine(folder, name), true);
            File.Delete(zip);
        }
    }

    public enum Mood { Working, Good, Attention, Problem }

    /// <summary>A button that the window shows.</summary>
    public sealed class Choice
    {
        public readonly string Label;
        public readonly Action Action;
        public Choice(string label, Action action) { Label = label; Action = action; }
    }

    /// <summary>What the window shows.</summary>
    public sealed class Status
    {
        public Mood Mood;
        public string Title, Text;
        public Choice[] Choices;
        /// <summary>Whether to tell the user even if the window is closed.</summary>
        public bool Announce;

        public bool SameAs(Status other)
        {
            return other != null && Mood == other.Mood && Title == other.Title && Text == other.Text && Choices.Select(c => c.Label).SequenceEqual(other.Choices.Select(c => c.Label));
        }
    }

    /// <summary>Does everything on its own thread: finds the phone, notices when something has changed, synchronizes.</summary>
    public sealed class Worker
    {
        readonly string home, apk;
        readonly Settings settings;
        readonly PcApp pc = new PcApp();
        readonly ConcurrentQueue<Action> orders = new ConcurrentQueue<Action>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread thread;
        public readonly Diary Diary;
        public readonly string Copies;
        public event Action<Status> Changed;

        Adb adb;
        Engine engine;
        Driver driver;
        Report report = new Report();
        Status shown;
        Usb.Sight sight;
        bool wanted; // the user asked for a synchronization
        bool asking; // a question waits for its answer
        bool unlockedOnly; // this phone does not show the app while it is locked
        volatile bool stop;
        int failures;
        DateTime restUntil, nextSearch, lastSync, pcChanged, pcRead;
        string pcStamp;
        bool pcNews;

        public Worker(string home, string copies, string apk)
        {
            this.home = home; this.apk = apk; Copies = copies;
            Directory.CreateDirectory(home);
            settings = new Settings(Path.Combine(home, "impostazioni.txt"));
            Diary = new Diary(Path.Combine(home, "diario.txt"));
            Ready = settings["Telefono"] != "";
            thread = new Thread(Loop) { IsBackground = true, Name = "sync" };
        }

        public void Start() { thread.Start(); }

        /// <summary>Has the worker's thread do something, at the first good moment.</summary>
        public void Do(Action order) { orders.Enqueue(order); wake.Set(); }

        public void SyncNow() { Do(() => { wanted = true; restUntil = DateTime.MinValue; }); }

        /// <summary>Whether the phone has been chosen: from then on it makes sense to start with Windows.</summary>
        public volatile bool Ready;

        public void Stop()
        {
            stop = true;
            wake.Set();
            thread.Join(5000);
        }

        void Loop()
        {
            Diary.Write("--- avvio: " + Environment.OSVersion + ", " + CultureInfo.CurrentUICulture.Name);
            while (!stop)
            {
                try { Step(); }
                catch (Exception e) { Fail(e); }
                wake.WaitOne(2000);
            }
            Drop();
            try { if (adb != null) adb.Run(10, "kill-server"); } catch (Exception) { }
        }

        void Step()
        {
            Action order;
            while (orders.TryDequeue(out order)) order();
            if (asking || DateTime.UtcNow < restUntil) return;
            if (adb == null)
            {
                string folder = Path.Combine(home, "adb");
                if (Tool.Find(folder) == null)
                {
                    Show(Mood.Working, "Preparo il programma", "Scarico lo strumento di Google che collega PC e telefono (circa 12 MB, solo la prima volta).");
                    Tool.Download(folder);
                }
                adb = new Adb(Tool.Find(folder));
            }
            if (!pc.Find())
            {
                Show(Mood.Attention, "Manca JW Library su questo PC", "Installala dal Microsoft Store e aprila una volta. Poi continuo da solo.");
                return;
            }
            if (engine == null) engine = new Engine(Path.Combine(home, "stato"), Copies, pc.Database, Environment.MachineName, () => pc.IsOpen);
            WatchPc();
            bool pcMustClose = !UpdatePc();
            if (!Connect(pcMustClose) || stop) return;
            Decide(pcMustClose);
        }

        // ---- the PC ---------------------------------------------------------------------------------

        void WatchPc()
        {
            string stamp = pc.Stamp;
            DateTime now = DateTime.UtcNow;
            if (stamp == pcStamp && !(pc.IsOpen && now - pcRead > TimeSpan.FromSeconds(30))) return;
            if (stamp != pcStamp) pcChanged = pcStamp == null ? DateTime.MinValue : now;
            pcStamp = stamp;
            pcRead = now;
            try { pcNews = engine.PcHasNews(); }
            catch (SqliteException e) { if (!e.Busy) throw; pcStamp = null; }
        }

        /// <summary>Gives the PC what came from the phone. Returns false if JW Library has to be closed first.</summary>
        bool UpdatePc()
        {
            if (!engine.Waiting) return true;
            int replaced = report.Replaced.Count;
            if (!engine.UpdatePc(report)) return false;
            if (report.Replaced.Count > replaced) engine.WriteReplaced(report);
            pcStamp = null;
            WatchPc();
            if (!pcNews) Finished(); // otherwise the phone still has to receive something
            return true;
        }

        void ReopenPcApp()
        {
            Show(Mood.Working, "Chiudo e riapro JW Library", "Un momento…");
            if (pc.Close())
            {
                UpdatePc();
                try { pc.Open(); } catch (Win32Exception e) { Diary.Write("JW Library non si è riaperta: " + e.Message); }
            }
            else Show(Mood.Attention, "JW Library non si chiude", "Chiudila tu sul PC: poi ricevo le novità da solo.");
        }

        // ---- the phone ------------------------------------------------------------------------------

        bool Connect(bool pcMustClose)
        {
            if (driver != null && driver.Alive) return true;
            Drop();
            bool refused = false, starting = false;
            string otherId = null, otherName = null;
            foreach (Device d in adb.Devices())
            {
                if (d.State == "unauthorized") refused = true;
                if (d.State == "offline" && d.Wireless) adb.Run(20, "disconnect", d.Serial);
                if (d.State != "device") continue;
                string[] info = adb.Run(20, "-s", d.Serial, "shell", "getprop sys.boot_completed; getprop ro.serialno; settings get global device_name 2>&1; getprop ro.product.model").Replace("\r", "").Split('\n');
                if (info.Length < 4 || info[0] != "1" || info[2].StartsWith("cmd:")) { starting = true; continue; } // not everything answers yet
                string id = info[1] != "" ? info[1] : info[3], name = info[2] != "null" && info[2] != "" ? info[2] : info[3];
                if (settings["Telefono"] == "")
                {
                    Show(Mood.Attention, "Trovato: " + name, "La prima volta unisco note, evidenziazioni, etichette e segnalibri dei due dispositivi, senza cancellare niente. "
                        + "Prima salvo una copia di sicurezza di entrambi.\n\nChiudi JW Library sul telefono, poi premi Inizia.", new Choice("Inizia", () => Choose(id, name)));
                    return false;
                }
                if (id != settings["Telefono"]) { otherId = id; otherName = name; continue; }
                settings["Nome"] = name;
                Show(Mood.Working, "Telefono collegato", "Controllo se ci sono novità…");
                driver = new Driver(adb, d.Serial, apk);
                if (!d.Wireless && settings["WiFi"] == "sì" && driver.Shell("settings get global adb_wifi_enabled").Trim() != "1") settings["WiFi"] = ""; // it was turned off on the phone: ask again
                Diary.Write("collegato a " + name + (d.Wireless ? " con il Wi-Fi" : " con il cavo"));
                return true;
            }
            if (refused) Show(Mood.Attention, "Il telefono aspetta una risposta", "Sbloccalo. Alla domanda «Consentire debug USB?» spunta «Consenti sempre da questo computer» e tocca «Consenti».");
            else if (starting) Show(Mood.Working, "Il telefono si sta accendendo", "Un momento…");
            else if (otherId != null) Show(Mood.Attention, "Questo è un altro telefono",
                "Finora ho sincronizzato " + settings["Nome"] + ". Se passi a " + otherName + ", le sue note si uniranno a quelle del PC.",
                new Choice("Passa a questo telefono", () => { engine.Forget(); Choose(otherId, otherName); }));
            else if (pcMustClose) ShowPcMustClose();
            else if (settings["Telefono"] == "")
            {
                if (DateTime.UtcNow > nextSearch)
                {
                    sight = Usb.Look();
                    nextSearch = DateTime.UtcNow.AddSeconds(6);
                }
                ShowFirstSteps();
            }
            else Show(Mood.Attention, "Aspetto il telefono", settings["WiFi"] == "sì"
                ? "Quando è acceso e sulla stessa rete Wi-Fi del PC, sincronizzo da solo. Se non succede, collega il cavo per un momento.\n\n" + LastTime()
                : "Collegalo con il cavo quando vuoi sincronizzare. Se è già collegato, controlla sul telefono che «Debug USB» sia attivo (Impostazioni › Opzioni sviluppatore).\n\n" + LastTime());
            if (settings["WiFi"] == "sì" && DateTime.UtcNow > nextSearch)
            {
                nextSearch = DateTime.UtcNow.AddSeconds(6);
                string address = FindOnWiFi();
                if (address != null) adb.Run(20, "connect", address);
            }
            return false;
        }

        void Choose(string id, string name)
        {
            settings["Telefono"] = id;
            settings["Nome"] = name;
            settings["Usata"] = "";
            Ready = true;
            wanted = true;
        }

        /// <summary>The address that the phone itself announces on the network, or null.</summary>
        string FindOnWiFi() { return Network.Find("_adb-tls-connect._tcp", "adb-" + settings["Telefono"] + "-", 5); }

        /// <summary>Lets the phone be reached without the cable. The phone asks its owner whether that is all right on this network.</summary>
        void TurnOnWiFi()
        {
            if (driver == null) return;
            Show(Mood.Working, "Guarda il telefono", "Alla domanda «Consentire il debug wireless su questa rete?» spunta «Consenti sempre su questa rete» e tocca «Consenti».");
            driver.Shell("settings put global adb_wifi_enabled 1");
            string address = null, answer = "";
            bool connected = false;
            for (DateTime end = DateTime.UtcNow.AddSeconds(90); !connected && DateTime.UtcNow < end && !stop; Thread.Sleep(1000))
            {
                address = FindOnWiFi();
                if (address == null) continue;
                answer = adb.Run(30, "connect", address);
                connected = adb.Run(20, "-s", address, "shell", "echo pronto").Trim() == "pronto";
            }
            bool allowed = driver.Shell("settings get global adb_wifi_enabled").Trim() == "1";
            Diary.Write("Wi-Fi: permesso=" + allowed + " indirizzo=" + (address ?? "nessuno") + " risposta=" + answer + " riuscito=" + connected);
            settings["WiFi"] = connected ? "sì" : "no";
            if (connected) Finished();
            else Show(Mood.Attention, "Per ora serve il cavo", allowed
                ? "Non riesco a raggiungere il telefono con il Wi-Fi. Controlla che telefono e PC siano sulla stessa rete e riprova."
                : "Il collegamento con il Wi-Fi non è stato permesso sul telefono.", new Choice("Riprova", TurnOnWiFi), new Choice("Continua con il cavo", Finished));
        }

        void Drop()
        {
            if (driver != null) driver.Dispose();
            driver = null;
        }

        // ---- when to synchronize --------------------------------------------------------------------

        void Decide(bool pcMustClose)
        {
            if (driver.State.Age > TimeSpan.FromMinutes(5)) driver.Refresh(); // is it still there?
            PhoneState phone = driver.State;
            if (phone.Sealed)
            {
                Show(Mood.Good, "Il telefono si è appena acceso", "Continuo da solo dopo che l'hai sbloccato.");
                return;
            }
            long used;
            long.TryParse(settings["Usata"], out used);
            // A backup that the user has shared by hand is good only if JW Library has not been used after it
            bool shared = phone.Received > 0 && phone.Used < phone.Received + 3000, phoneNews = engine.First || phone.Used > used + 5000; // our own visit ends a little after we think
            if (!wanted && !shared && !phoneNews && !pcNews)
            {
                if (pcMustClose) ShowPcMustClose();
                else if (shown == null || shown.Mood != Mood.Good) Finished();
                return;
            }
            if (phone.InUse)
            {
                Show(Mood.Good, "JW Library è aperta sul telefono", "Sincronizzo dopo che l'hai chiusa.");
                return;
            }
            if (phone.Locked && unlockedOnly)
            {
                Show(Mood.Good, "Ci sono novità", "Il telefono è bloccato: sincronizzo appena lo sblocchi.");
                return;
            }
            if (!wanted)
            {
                // Synchronizing closes the page that was open there: give the user the time to come back to it
                if (phone.Idle < TimeSpan.FromSeconds(phone.Closed || shared ? 5 : 60)) return;
                if (!shared && !phoneNews && (DateTime.UtcNow - pcChanged < TimeSpan.FromSeconds(30) || pc.IsOpen && DateTime.UtcNow - lastSync < TimeSpan.FromMinutes(3)))
                {
                    Show(Mood.Good, "Novità dal PC", "Le mando al telefono fra poco, quando hai finito di scrivere.");
                    return;
                }
            }
            Diary.Write("motivo:" + (wanted ? " richiesta" : "") + (shared ? " backup condiviso a mano" : "") + (phoneNews ? " telefono" : "") + (pcNews ? " PC" : ""));
            Synchronize(shared);
        }

        void Synchronize(bool shared)
        {
            bool first = engine.First;
            Show(Mood.Working, "Sincronizzo…", "Dura circa un minuto. Puoi usare il telefono, ma lascia chiusa JW Library.");
            driver.Refresh();
            DateTime begin = DateTime.UtcNow;
            report = new Report();
            try { engine.SyncPhone(driver, report, shared); }
            catch (QuestionException q) { Ask(q); return; }
            catch (PhoneException e)
            {
                if (e.Code != "in-use" && e.Code != "locked") throw;
                if (e.Code == "locked") unlockedOnly = true;
                Diary.Write("rimandata: " + e.Code);
                return;
            }
            wanted = false;
            failures = 0;
            lastSync = DateTime.UtcNow;
            settings["Usata"] = driver.State.Used.ToString(CultureInfo.InvariantCulture);
            settings["Ultima"] = DateTime.Now.ToString("s", CultureInfo.InvariantCulture);
            Diary.Write("sincronizzato in " + (int)(DateTime.UtcNow - begin).TotalSeconds + " s: " + report.ToPhone + " modifiche al telefono, " + report.Doubled + " note doppie, " + report.Replaced.Count + " testi sostituiti");
            if (report.Replaced.Count > 0) engine.WriteReplaced(report);
            pcStamp = null;
            WatchPc();
            if (!UpdatePc()) ShowPcMustClose();
            else Finished(first);
        }

        // ---- what the user sees ---------------------------------------------------------------------

        void Finished() { Finished(false); }

        void Finished(bool announce)
        {
            string text = LastTime() + "\nLe prossime modifiche passano da sole, poco dopo che chiudi JW Library.";
            if (report.Doubled > 0) text += "\n\n" + (report.Doubled == 1 ? "Una nota era cambiata" : report.Doubled + " note erano cambiate") + " su entrambi: ne trovi le due versioni, una accanto all'altra.";
            if (report.Replaced.Count > 0) text += "\n\n" + (report.Replaced.Count == 1 ? "Un testo era diverso" : report.Replaced.Count + " testi erano diversi") + " sui due dispositivi: è rimasto il più recente, l'altro è in un file fra le copie di sicurezza.";
            if (driver != null && settings["WiFi"] == "" && !engine.First)
                Show(Mood.Good, "Telefono e PC hanno le stesse note", text + "\n\nVuoi fare a meno del cavo? Posso usare il Wi-Fi di casa.", announce, new Choice("Usa il Wi-Fi", TurnOnWiFi), new Choice("No, uso il cavo", () => { settings["WiFi"] = "no"; Finished(); }));
            else Show(Mood.Good, "Telefono e PC hanno le stesse note", text, announce);
        }

        void ShowFirstSteps()
        {
            const string steps = "1.  Impostazioni › Sicurezza e privacy › Blocco automatico: disattivalo.\n"
                + "2.  Impostazioni › Informazioni sul telefono › Informazioni software: tocca 7 volte «Versione build».\n"
                + "3.  Impostazioni › Opzioni sviluppatore: attiva «Debug USB».\n", question = "Alla domanda «Consentire debug USB?» spunta «Consenti sempre da questo computer» e tocca «Consenti».";
            if (sight == Usb.Sight.NoDriver) Show(Mood.Attention, "Windows non conosce ancora il telefono",
                "Il telefono è collegato, ma a Windows manca il suo driver. Aspetta un paio di minuti: spesso Windows lo installa da solo.\n\nSe non cambia niente, installa quello ufficiale di Samsung, poi stacca e riattacca il cavo.",
                new Choice("Apri la pagina di Samsung", () => { Process.Start("https://developer.samsung.com/galaxy/others/android-usb-driver-for-windows"); shown = null; }));
            else if (sight == Usb.Sight.NoDebugging) Show(Mood.Attention, "Il telefono è collegato, manca un permesso",
                "Il PC vede il telefono, ma non può ancora parlare con JW Library. Sul telefono:\n" + steps + "4.  " + question);
            else Show(Mood.Attention, "Collega il telefono con il cavo",
                "La prima volta serve il cavo. Sul telefono:\n" + steps + "4.  Collega il cavo al PC. " + question + "\n\nSe lo hai già collegato e non succede niente, prova un altro cavo: alcuni servono solo a ricaricare.");
        }

        void ShowPcMustClose()
        {
            Show(Mood.Attention, "Ci sono novità dal telefono", "Per farle comparire, JW Library sul PC deve chiudersi e riaprirsi.", true, new Choice("Chiudi e riapri JW Library", ReopenPcApp));
        }

        string LastTime()
        {
            DateTime t;
            if (!DateTime.TryParse(settings["Ultima"], CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return "Non ho ancora sincronizzato.";
            CultureInfo italian = CultureInfo.GetCultureInfo("it-IT");
            string day = t.Date == DateTime.Today ? "oggi" : t.Date == DateTime.Today.AddDays(-1) ? "ieri" : t.ToString("dddd d MMMM", italian);
            return "Ultima sincronizzazione: " + day + " alle " + t.ToString("HH:mm", italian) + ".";
        }

        /// <summary>Many things are missing on one side, or have become older: only the user knows whether it was done on purpose.</summary>
        void Ask(QuestionException q)
        {
            Diary.Write("domanda: " + q.Message + (q.OnPhone ? " sul telefono" : " sul PC"));
            asking = true;
            bool one = q.Missing == 1;
            string here = q.OnPhone ? "Sul telefono" : "Sul PC", other = q.OnPhone ? "PC" : "telefono", what = one ? "manca una nota o evidenziazione" : "mancano " + q.Missing + " note o evidenziazioni";
            if (q.WentBack) Show(Mood.Attention, here + " c'è una copia vecchia delle note",
                "Alcuni testi sono più vecchi di quelli dell'ultima sincronizzazione" + (q.Missing > 0 ? " e " + what : "") + ".\n\nHai ripristinato tu un backup, e lo vuoi su tutti e due i dispositivi?", true,
                new Choice("Sì, usalo anche sul " + other, () => Answer(true)), new Choice("No, rimetti le note più recenti", () => Answer(false)));
            else Show(Mood.Attention, here + " " + what, one ? "L'ultima volta c'era ancora. L'hai cancellata tu?" : "L'ultima volta c'erano ancora. Le hai cancellate tu?", true,
                new Choice((one ? "Sì, toglila anche dal " : "Sì, toglile anche dal ") + other, () => Answer(true)), new Choice(one ? "No, rimettila" : "No, rimettile", () => Answer(false)));
        }

        void Answer(bool onPurpose)
        {
            Diary.Write("risposta: " + (onPurpose ? "fatto apposta" : "da rimettere"));
            engine.Answer(onPurpose);
            asking = false;
            wanted = true;
        }

        void Fail(Exception e)
        {
            failures++;
            Diary.Write("ERRORE " + e + (driver == null ? "" : "\r\n" + driver.Log));
            Drop(); // start again from a clean connection
            PhoneException phone = e as PhoneException;
            SqliteException database = e as SqliteException;
            bool passing = phone != null && (phone.Code == "gone" || phone.Code == "slow" || phone.Code == "moved") || database != null && database.Busy;
            if (passing && failures < 4) { restUntil = DateTime.UtcNow.AddSeconds(5); return; }
            int minutes = Math.Min(failures * failures, 60);
            restUntil = DateTime.UtcNow.AddMinutes(minutes);
            Show(Mood.Problem, "Non ci sono riuscito", Explain(e, phone) + "\n\nLe note sono al sicuro. Riprovo tra " + (minutes == 1 ? "un minuto." : minutes + " minuti."),
                failures == (phone != null && phone.Code == "terms" ? 1 : 3), new Choice("Riprova adesso", SyncNow)); // the terms wait for the user, other problems often pass
        }

        static string Explain(Exception e, PhoneException phone)
        {
            if (e is WebException) return "Non riesco a scaricare lo strumento che serve: controlla la connessione a Internet.";
            if (phone == null) return "Problema: " + e.Message;
            switch (phone.Code)
            {
                case "no-app": return "Su questo telefono non trovo JW Library.";
                case "no-helper": return "Il telefono non ha accettato la piccola app che serve per collegarsi. Se compare una domanda sul telefono, scegli di installarla.";
                case "gone": case "slow": case "copy": return "Il collegamento con il telefono si è interrotto.";
                case "no-share": return "Il telefono non mi ha mostrato «Sincronizza con il PC» fra le app con cui condividere. Fallo tu: in JW Library apri Ricerche, tocca «Backup e ripristino», poi «Crea backup», e scegli «Sincronizza con il PC». Poi lascia chiusa JW Library: al resto penso io.";
                case "terms": return "JW Library sul telefono aspetta che tu accetti le sue condizioni d'uso. Aprila sul telefono, accettale, poi premi «Riprova adesso».";
                case "refused": case "failed": return "JW Library sul telefono non ha accettato le note unite.";
                default: return "JW Library sul telefono non ha risposto come mi aspettavo (" + phone.Code + "). Aprila sul telefono, chiudi eventuali messaggi e riprova. Se succede ancora, il motivo è nel diario.";
            }
        }

        void Show(Mood mood, string title, string text, params Choice[] choices) { Show(mood, title, text, false, choices); }

        void Show(Mood mood, string title, string text, bool announce, params Choice[] choices)
        {
            Status status = new Status { Mood = mood, Title = title, Text = text, Announce = announce, Choices = choices };
            if (status.SameAs(shown)) return;
            shown = status;
            Diary.Write(title);
            Action<Status> changed = Changed;
            if (changed != null) changed(status);
        }
    }
}
