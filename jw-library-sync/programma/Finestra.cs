using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace JwSync
{
    public static class Program
    {
        public const string Name = "Sincronizza JW Library";
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        /// <param name="folder">The folder that contains avvia.bat.</param>
        /// <param name="withWindows">Whether Windows is starting the program, and not the user.</param>
        public static void Start(string folder, bool withWindows)
        {
            string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jw-library-sync");
            string copies = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "JW Library - copie di sicurezza");
            bool first;
            using (Mutex only = new Mutex(true, "jw-library-sync", out first))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "jw-library-sync-mostra"))
            {
                if (!first) { show.Set(); return; } // it is already running: bring its window up
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Worker worker = new Worker(home, copies, Path.Combine(Path.Combine(folder, "programma"), "telefono.apk"));
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (sender, e) => worker.Diary.Write("ERRORE nella finestra: " + e.Exception);
                using (Window window = new Window(worker, Path.Combine(folder, "avvia.bat")))
                {
                    ThreadPool.RegisterWaitForSingleObject(show, (state, late) => window.BeginInvoke(new Action(window.Open)), null, -1, false);
                    worker.Start();
                    if (!withWindows || !worker.Ready) window.Open();
                    Application.Run();
                }
            }
        }
    }

    /// <summary>The shortcut that makes Windows start the program.</summary>
    static class Startup
    {
        static string Link { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Program.Name + ".lnk"); } }

        public static bool IsOn { get { return File.Exists(Link); } }

        public static void TurnOff() { File.Delete(Link); }

        public static void TurnOn(string program)
        {
            Type type = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(type);
            object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { Link });
            Set(link, "TargetPath", program);
            Set(link, "Arguments", "-ConWindows");
            Set(link, "WorkingDirectory", Path.GetDirectoryName(program));
            Set(link, "WindowStyle", 7); // minimized: no black window in the way
            link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }

        static void Set(object link, string property, object value) { link.GetType().InvokeMember(property, BindingFlags.SetProperty, null, link, new[] { value }); }
    }

    /// <summary>The window and the icon next to the clock. Closing the window leaves the program at work.</summary>
    public sealed class Window : Form
    {
        readonly Worker worker;
        readonly Dictionary<Mood, Icon> icons = new Dictionary<Mood, Icon>();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly PictureBox sign = new PictureBox();
        readonly Label title = new Label(), text = new Label();
        readonly FlowLayoutPanel choices = new FlowLayoutPanel();
        readonly CheckBox startup = new CheckBox();
        readonly float scale;
        bool ready, told;

        public Window(Worker worker, string program)
        {
            this.worker = worker;
            ready = worker.Ready;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96;
            foreach (Mood mood in Enum.GetValues(typeof(Mood))) using (Bitmap b = Draw(mood, 32)) icons[mood] = Icon.FromHandle(b.GetHicon());

            Text = Program.Name;
            Font = new Font("Segoe UI", 10);
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Px(600), Px(400));

            sign.SetBounds(Px(24), Px(24), Px(48), Px(48));
            title.SetBounds(Px(88), Px(24), Px(490), Px(48));
            title.Font = new Font("Segoe UI", 15);
            title.TextAlign = ContentAlignment.MiddleLeft;
            text.AutoSize = true;
            text.MaximumSize = new Size(Px(480), 0);
            text.Margin = new Padding(0, 0, 0, Px(14));
            choices.AutoSize = true;
            choices.Margin = Padding.Empty;
            FlowLayoutPanel middle = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false };
            middle.SetBounds(Px(90), Px(80), Px(500), Px(262));
            middle.Controls.Add(text);
            middle.Controls.Add(choices);

            Panel bottom = new Panel { BackColor = Color.FromArgb(244, 244, 244) };
            bottom.SetBounds(0, Px(350), Px(600), Px(50));
            startup.Text = "Avvia con Windows";
            startup.AutoSize = true;
            startup.Location = new Point(Px(24), Px(14));
            startup.Checked = Startup.IsOn;
            startup.CheckedChanged += (sender, e) => StartWithWindows(program);
            FlowLayoutPanel links = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            links.SetBounds(Px(200), Px(14), Px(384), Px(30));
            links.Controls.Add(Link("Diario", () => Process.Start("notepad.exe", "\"" + worker.Diary.Location + "\"")));
            links.Controls.Add(Link("Copie di sicurezza", OpenCopies));
            links.Controls.Add(Link("Sincronizza ora", worker.SyncNow));
            bottom.Controls.Add(startup);
            bottom.Controls.Add(links);
            Controls.AddRange(new Control[] { sign, title, middle, bottom });

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Apri", null, (sender, e) => Open());
            menu.Items.Add("Sincronizza ora", null, (sender, e) => worker.SyncNow());
            menu.Items.Add("Esci", null, (sender, e) => Application.Exit());
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (sender, e) => { if (e.Button == MouseButtons.Left) Open(); };
            tray.BalloonTipClicked += (sender, e) => Open();
            if (startup.Checked) StartWithWindows(program); // again, because the folder may have been moved

            IntPtr created = Handle; // from here on other threads can reach this window
            Display(new Status { Mood = Mood.Working, Title = "Un momento…", Text = "", Choices = new Choice[0] });
            tray.Visible = true;
            worker.Changed += status => BeginInvoke(new Action(() => Display(status)));
        }

        int Px(int n) { return (int)Math.Round(n * scale); }

        static LinkLabel Link(string text, Action action)
        {
            LinkLabel link = new LinkLabel { Text = text, AutoSize = true, LinkBehavior = LinkBehavior.HoverUnderline };
            link.LinkClicked += (sender, e) => action();
            return link;
        }

        void StartWithWindows(string program)
        {
            try { if (startup.Checked) Startup.TurnOn(program); else Startup.TurnOff(); }
            catch (Exception e) { worker.Diary.Write("ERRORE avvio con Windows: " + e); }
        }

        void OpenCopies()
        {
            Directory.CreateDirectory(worker.Copies);
            Process.Start("explorer.exe", "\"" + worker.Copies + "\"");
        }

        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);

        public void Open()
        {
            Show();
            ShowWindow(Handle, 5 /* SW_SHOW */); // the first request is ignored in a program that was started hidden, as avvio.ps1 does
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            TopMost = true; // in front of the other windows, which Windows does not always allow by just activating it
            TopMost = false;
            Activate();
        }

        void Display(Status status)
        {
            if (worker.Ready && !ready) startup.Checked = ready = true; // set up: from now on it starts with Windows, unless the user says no
            title.Text = status.Title;
            text.Text = status.Text;
            Image old = sign.Image;
            sign.Image = Draw(status.Mood, sign.Width);
            if (old != null) old.Dispose();
            Icon = tray.Icon = icons[status.Mood];
            string hint = Program.Name + "\n" + status.Title;
            tray.Text = hint.Length > 63 ? hint.Substring(0, 63) : hint; // Windows does not accept more

            foreach (Control c in new List<Control>(Cast(choices.Controls))) c.Dispose();
            foreach (Choice choice in status.Choices)
            {
                Button button = new Button { Text = choice.Label, AutoSize = true, Padding = new Padding(Px(8), Px(3), Px(8), Px(3)), Margin = new Padding(0, 0, Px(10), 0), FlatStyle = FlatStyle.System };
                Action action = choice.Action;
                button.Click += (sender, e) => { choices.Enabled = false; worker.Do(action); };
                choices.Controls.Add(button);
            }
            choices.Enabled = true;
            if (status.Announce && ActiveForm != this) tray.ShowBalloonTip(15000, status.Title, status.Text.Split('\n')[0], ToolTipIcon.Info);
        }

        static IEnumerable<Control> Cast(Control.ControlCollection controls) { foreach (Control c in controls) yield return c; }

        /// <summary>Two arrows on a coloured disc.</summary>
        static Bitmap Draw(Mood mood, int size)
        {
            Color colour = mood == Mood.Good ? Color.FromArgb(46, 125, 50) : mood == Mood.Working ? Color.FromArgb(21, 101, 192) : mood == Mood.Attention ? Color.FromArgb(217, 119, 0) : Color.FromArgb(198, 40, 40);
            Bitmap bitmap = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (Brush disc = new SolidBrush(colour))
            using (Pen line = new Pen(Color.White, size * 0.09f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(disc, 0, 0, size - 1, size - 1);
                Arrow(g, line, size, 0.24f, 0.60f, 0.37f);
                Arrow(g, line, size, 0.76f, 0.40f, 0.63f);
            }
            return bitmap;
        }

        static void Arrow(Graphics g, Pen line, float size, float from, float to, float y)
        {
            float tip = to > from ? 0.16f : -0.16f;
            g.DrawLine(line, from * size, y * size, to * size, y * size);
            g.FillPolygon(Brushes.White, new[] { new PointF(to * size, (y - 0.14f) * size), new PointF((to + tip) * size, y * size), new PointF(to * size, (y + 0.14f) * size) });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && worker.Ready)
            {
                e.Cancel = true;
                Hide();
                if (!told) tray.ShowBalloonTip(10000, "Continuo a lavorare qui", "Un clic su questa icona mi riapre. Per chiudermi del tutto: clic destro, Esci.", ToolTipIcon.Info);
                told = true;
                return;
            }
            tray.Visible = false;
            Hide();
            worker.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            Application.ExitThread();
        }
    }
}
