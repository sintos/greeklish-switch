using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("GreeklishSwitch")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace GreeklishSwitch
{
    static class Program
    {
        const string Title = "GreeklishSwitch";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static readonly Settings settings = new Settings();
        static KeyboardHook hook;
        static NotifyIcon tray;
        static Icon active, paused;
        static ToolStripMenuItem pauseItem, appItem, startItem;

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "GreeklishSwitch.SingleInstance", out first))
            {
                if (!first) { MessageBox.Show("Η εφαρμογή τρέχει ήδη. Δες το εικονίδιο δίπλα στο ρολόι.", Title); return; }
                Application.EnableVisualStyles();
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
                if (error != null) ShowSettingsError(error);
                Application.Run();
                tray.Visible = false;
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
            menu.Items.Add(pauseItem);
            menu.Items.Add(appItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Επεξεργασία εξαιρέσεων…", null, (s, e) => Process.Start("notepad.exe", "\"" + Settings.FilePath + "\""));
            menu.Items.Add("Φόρτωση αλλαγών εξαιρέσεων", null, (s, e) => Report(settings.Load()));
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

            tray = new NotifyIcon { Icon = active, Text = Title, ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += (s, e) => TogglePause();
        }

        static void TogglePause()
        {
            hook.Paused = !hook.Paused;
            tray.Icon = hook.Paused ? paused : active;
            tray.Text = Title + (hook.Paused ? " (σε παύση)" : "");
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
