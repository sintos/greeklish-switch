using System;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("GreeklishSwitch")]
[assembly: AssemblyVersion("1.2.2.0")]

namespace GreeklishSwitch
{
    static class Program
    {
#if TESTBUILD
        const string Title = "GreeklishSwitchTest";   // επιτρέπει να δοκιμαστεί η εγκατάσταση δίπλα σε κανονικό αντίγραφο
#else
        const string Title = "GreeklishSwitch";
#endif
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        static readonly Settings settings = new Settings();
        static KeyboardHook hook;
        static NotifyIcon tray;
        static Icon active, paused;
        static WordsForm words;
        static ToolStripMenuItem pauseItem, appItem, startItem;

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--exit") { CloseRunningCopy(); return; }
            bool first;
            using (new Mutex(true, Title + ".SingleInstance", out first))
            using (var exit = new EventWaitHandle(false, EventResetMode.AutoReset, Title + ".Exit"))
            {
                if (!first) { MessageBox.Show("Η εφαρμογή τρέχει ήδη. Δες το εικονίδιο δίπλα στο ρολόι.", Title); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);   // τα καθαρά γράμματα των σημερινών εφαρμογών των Windows
                string error = settings.Load();
                hook = new KeyboardHook(settings);
                CreateTray();
                hook.Failed += message => tray.ShowBalloonTip(5000, Title, message, ToolTipIcon.Warning);
                try { hook.Start(); }
                catch (Exception e)
                {
                    tray.Visible = false;
                    MessageBox.Show(e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                var ui = SynchronizationContext.Current;
                ThreadPool.RegisterWaitForSingleObject(exit, (s, timedOut) => ui.Post(x => Application.Exit(), null), null, -1, true);
                if (error != null) ShowSettingsError(error);
                if (args.Length == 1 && args[0] == "--words") ShowWords();
                Application.Run();
                tray.Visible = false;
            }
        }

        /// <summary>Το χρησιμοποιεί η εγκατάσταση: ζητά από το αντίγραφο που τρέχει να κλείσει και περιμένει έως 5 δευτερόλεπτα.</summary>
        static void CloseRunningCopy()
        {
            EventWaitHandle exit;
            if (!EventWaitHandle.TryOpenExisting(Title + ".Exit", out exit)) return;
            using (exit) exit.Set();
            for (int i = 0; i < 50; i++)
            {
                Mutex m;
                if (!Mutex.TryOpenExisting(Title + ".SingleInstance", out m)) return;
                m.Dispose();
                Thread.Sleep(100);
            }
        }

        static void CreateTray()
        {
            active = MakeIcon(Color.FromArgb(0, 95, 184));
            paused = MakeIcon(Color.Gray);

            pauseItem = new ToolStripMenuItem("Παύση", null, (s, e) => TogglePause());
            appItem = new ToolStripMenuItem("", null, (s, e) => Report(settings.ToggleApp((string)appItem.Tag)));
            startItem = new ToolStripMenuItem("Εκκίνηση με τα Windows", null, (s, e) => ToggleStartup());

            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripLabel(Title + " " + Version) { ForeColor = SystemColors.GrayText });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(pauseItem);
            menu.Items.Add(appItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Οι λέξεις μου…", null, (s, e) => ShowWords());
            menu.Items.Add(startItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Έξοδος", null, (s, e) => Application.Exit());
            menu.Opening += (s, e) =>
            {
                string app = hook.LastApp;
                pauseItem.Checked = hook.Paused;
                appItem.Tag = app;
                appItem.Enabled = app != "";
                appItem.Text = app == "" ? "Εξαίρεση εφαρμογής" : "Εξαίρεση εφαρμογής: " + app;
                appItem.Checked = settings.IsExcluded(app);
                startItem.Checked = StartsWithWindows();
            };

            tray = new NotifyIcon { Icon = active, Text = Title + " " + Version, ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += (s, e) => TogglePause();
        }

        static void ShowWords()
        {
            if (words == null || words.IsDisposed) { words = new WordsForm(settings); words.Show(); }
            if (words.WindowState == FormWindowState.Minimized) words.WindowState = FormWindowState.Normal;
            words.Activate();
        }

        static void TogglePause()
        {
            hook.Paused = !hook.Paused;
            tray.Icon = hook.Paused ? paused : active;
            tray.Text = Title + " " + Version + (hook.Paused ? " (σε παύση)" : "");
        }

        static void Report(string error) { if (error != null) ShowSettingsError(error); }

        static void ShowSettingsError(string error)
        {
            MessageBox.Show("Πρόβλημα με το αρχείο ρυθμίσεων:\n" + Settings.FilePath + "\n\n" + error, Title,
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        static string StartCommand { get { return "\"" + Application.ExecutablePath + "\""; } }

        static bool StartsWithWindows()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && StartCommand.Equals(key.GetValue(Title) as string, StringComparison.OrdinalIgnoreCase);
        }

        static void ToggleStartup()
        {
            bool on = StartsWithWindows();
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) key.DeleteValue(Title, false); else key.SetValue(Title, StartCommand);
        }

        static Icon MakeIcon(Color back)
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var brush = new SolidBrush(back))
                using (var font = new Font("Segoe UI", 17, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    g.FillRectangle(brush, 0, 0, 32, 32);
                    g.DrawString("λA", font, Brushes.White, new RectangleF(-4, 0, 40, 32), format);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }
}
