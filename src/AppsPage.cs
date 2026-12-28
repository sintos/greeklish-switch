using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>Καρτέλα «Εφαρμογές»: όσες δεν διορθώνονται ποτέ.</summary>
    class AppsPage : Panel
    {
        readonly Settings settings;
        readonly ListBox apps = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, Sorted = true, SelectionMode = SelectionMode.MultiExtended };
        readonly ComboBox add = new Combo { Dock = DockStyle.Fill, Sorted = true, Margin = new Padding(3, 6, 3, 3) };
        readonly HashSet<string> opened;

        public AppsPage(Settings settings)
        {
            this.settings = settings;
            opened = new HashSet<string>(settings.ExcludedApps);
            foreach (string app in opened) apps.Items.Add(app);
            add.DropDown += (s, e) => FillRunning();
            add.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { AddApp(add.Text); e.Handled = e.SuppressKeyPress = true; } };
            apps.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoveApps(); };

            var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(8, 0, 8, 4) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle());
            top.ColumnStyles.Add(new ColumnStyle());
            top.Controls.Add(add, 0, 0);
            top.Controls.Add(SettingsForm.Button("Προσθήκη", (s, e) => AddApp(add.Text)), 1, 0);
            top.Controls.Add(SettingsForm.Button("Αρχείο…", (s, e) => Browse()), 2, 0);

            var help = new Note
            {
                Dock = DockStyle.Top, Padding = new Padding(10, 8, 10, 4),
                Text = "Σε αυτές τις εφαρμογές δεν διορθώνεται τίποτα. Διάλεξε μία από όσες είναι ανοιχτές ή γράψε το όνομά της."
            };
            SizeChanged += (s, e) => help.MaximumSize = new Size(ClientSize.Width, 0);
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8, 4, 8, 0) };
            bottom.Controls.Add(SettingsForm.Button("Αφαίρεση", (s, e) => RemoveApps()));
            bottom.Controls.Add(SettingsForm.Button("Επαναφορά αρχικών", (s, e) => { foreach (string a in Settings.DefaultApps) AddApp(a); }));
            var frame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(11, 0, 11, 0) };
            frame.Controls.Add(apps);

            Controls.Add(frame);
            Controls.Add(top);
            Controls.Add(help);
            Controls.Add(bottom);
        }

        /// <summary>Οι εφαρμογές που έχουν τώρα ανοιχτό παράθυρο.</summary>
        void FillRunning()
        {
            var names = new SortedSet<string>();
            foreach (Process p in Process.GetProcesses())
                using (p)
                {
                    try { if (p.MainWindowHandle != IntPtr.Zero && p.MainWindowTitle != "") names.Add(p.ProcessName.ToLowerInvariant()); }
                    catch (Exception) { }   // η διεργασία έκλεισε στο μεταξύ
                }
            names.Remove(Process.GetCurrentProcess().ProcessName.ToLowerInvariant());
            string typed = add.Text;
            add.Items.Clear();
            foreach (string n in names) if (!apps.Items.Contains(n)) add.Items.Add(n);
            add.Text = typed;
        }

        void Browse()
        {
            using (var d = new OpenFileDialog { Filter = "Προγράμματα (*.exe)|*.exe", Title = "Διάλεξε πρόγραμμα" })
                if (d.ShowDialog(this) == DialogResult.OK) AddApp(Path.GetFileName(d.FileName));
        }

        void AddApp(string name)
        {
            name = Settings.AppName(name);
            if (name == "") return;
            if (!apps.Items.Contains(name)) apps.Items.Add(name);
            apps.ClearSelected();
            apps.SelectedItem = name;
            add.Text = "";
        }

        void RemoveApps()
        {
            var selected = new List<object>();
            foreach (object o in apps.SelectedItems) selected.Add(o);
            foreach (object o in selected) apps.Items.Remove(o);
        }

        HashSet<string> Listed()
        {
            var list = new HashSet<string>();
            foreach (object o in apps.Items) list.Add((string)o);
            return list;
        }

        public bool Changed { get { return Settings.AppName(add.Text) != "" || !Listed().SetEquals(opened); } }

        public HashSet<string> Collect()
        {
            AddApp(add.Text);
            HashSet<string> list = Listed();
            // Ό,τι άλλαξε από το μενού όσο ήταν ανοιχτό το παράθυρο διατηρείται.
            var now = new HashSet<string>(settings.ExcludedApps);
            foreach (string a in now) if (!opened.Contains(a)) list.Add(a);
            foreach (string a in opened) if (!now.Contains(a)) list.Remove(a);
            return list;
        }
    }
}
