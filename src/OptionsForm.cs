using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>Παράθυρο ρυθμίσεων: γενικές επιλογές και οι εφαρμογές όπου δεν γίνονται διορθώσεις.</summary>
    class OptionsForm : Form
    {
        /// <summary>Πεδίο που δείχνει τη συντόμευση που πατά ο χρήστης.</summary>
        class ShortcutBox : TextBox
        {
            Shortcut value;
            public Shortcut Value { get { return value; } set { this.value = value; Text = value.ToString(); } }
            public event Action<string> Refused;

            public ShortcutBox() { ReadOnly = true; BackColor = SystemColors.Window; ShortcutsEnabled = false; }

            protected override bool ProcessCmdKey(ref Message m, Keys keys)
            {
                int vk = (int)(keys & Keys.KeyCode);
                bool ctrl = (keys & Keys.Control) != 0, alt = (keys & Keys.Alt) != 0, shift = (keys & Keys.Shift) != 0;
                // Το Tab και το Esc κάνουν τη συνηθισμένη τους δουλειά στο παράθυρο.
                if (vk == 9 || vk == 27 || (vk >= 0x10 && vk <= 0x12)) return base.ProcessCmdKey(ref m, keys);
                var s = new Shortcut(ctrl, alt, shift, vk);
                string problem = s.Problem();
                if (problem == null) Value = s;
                if (Refused != null) Refused(problem ?? "");
                return true;
            }
        }

        readonly Settings settings;
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        readonly CheckBox accents, indicator;
        readonly ShortcutBox shortcut = new ShortcutBox { Width = 220 };
        readonly ListBox apps = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, Sorted = true, SelectionMode = SelectionMode.MultiExtended };
        readonly ComboBox add = new ComboBox { Dock = DockStyle.Fill, Sorted = true };
        readonly HashSet<string> opened;

        public OptionsForm(Settings settings)
        {
            this.settings = settings;
            Text = "Ρυθμίσεις";
            Font = new Font("Segoe UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 460);
            MinimumSize = new Size(480, 400);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            accents = new CheckBox { AutoSize = true, Checked = settings.AddAccents, Text = "Προσθήκη τόνου και σε όσα γράφω ήδη στα ελληνικά" };
            indicator = new CheckBox { AutoSize = true, Checked = settings.ShowIndicator, Text = "Μικρή ένδειξη στην οθόνη όταν γίνεται διόρθωση" };
            shortcut.Value = settings.Shortcut;
            tabs.TabPages.Add(GeneralTab());
            tabs.TabPages.Add(AppsTab());

            var save = WordsForm.Button("Αποθήκευση", (s, e) => { if (Save()) Close(); });
            var cancel = WordsForm.Button("Άκυρο", (s, e) => Close());
            CancelButton = cancel;
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(4, 5, 4, 5), FlowDirection = FlowDirection.RightToLeft };
            bottom.Controls.Add(cancel);
            bottom.Controls.Add(save);
            Controls.Add(tabs);
            Controls.Add(bottom);

            opened = new HashSet<string>(settings.ExcludedApps);
        }

        static Label Note(string text)
        {
            return new Label { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(500, 0), Margin = new Padding(20, 0, 3, 14), Text = text };
        }

        TabPage GeneralTab()
        {
            var refused = Note("");
            refused.ForeColor = Color.Firebrick;
            shortcut.Refused += problem => refused.Text = problem;
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(16, 0, 0, 4) };
            row.Controls.Add(shortcut);
            row.Controls.Add(WordsForm.Button("Επαναφορά", (s, e) => { shortcut.Value = Shortcut.Default; refused.Text = ""; }));

            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(10) };
            panel.Controls.Add(accents);
            panel.Controls.Add(Note("Π.χ. «σπιτι» → «σπίτι». Αν η λέξη τονίζεται με δύο τρόπους (πότε/ποτέ), μένει όπως την έγραψες."));
            panel.Controls.Add(indicator);
            panel.Controls.Add(Note("Δείχνει για λίγο «ΕΛ» ή «EN» όταν αλλάζει η γλώσσα και «ΤΟΝΟΣ» όταν διορθώνεται μόνο ο τόνος."));
            panel.Controls.Add(new Label { AutoSize = true, Text = "Συντόμευση για μετατροπή με το χέρι:", Margin = new Padding(3, 0, 3, 4) });
            panel.Controls.Add(row);
            panel.Controls.Add(Note("Κάνε κλικ στο πεδίο και πάτα τα πλήκτρα που θέλεις. Μετατρέπει την τελευταία λέξη, ή το κείμενο που έχεις επιλέξει."));
            panel.Controls.Add(refused);

            var page = new TabPage("Γενικά") { UseVisualStyleBackColor = true };
            page.Controls.Add(panel);
            return page;
        }

        TabPage AppsTab()
        {
            foreach (string app in settings.ExcludedApps) apps.Items.Add(app);
            add.DropDown += (s, e) => FillRunning();
            add.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { AddApp(add.Text); e.Handled = e.SuppressKeyPress = true; } };

            var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(4) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle());
            top.ColumnStyles.Add(new ColumnStyle());
            add.Margin = new Padding(3, 6, 3, 3);
            top.Controls.Add(add, 0, 0);
            top.Controls.Add(WordsForm.Button("Προσθήκη", (s, e) => AddApp(add.Text)), 1, 0);
            top.Controls.Add(WordsForm.Button("Αρχείο…", (s, e) => Browse()), 2, 0);

            var help = new Label
            {
                Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 8, 6, 4), MaximumSize = new Size(530, 0),
                Text = "Σε αυτές τις εφαρμογές δεν διορθώνεται τίποτα. Διάλεξε μία από όσες είναι ανοιχτές ή γράψε το όνομά της."
            };
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(4) };
            bottom.Controls.Add(WordsForm.Button("Αφαίρεση", (s, e) => RemoveApps()));
            bottom.Controls.Add(WordsForm.Button("Επαναφορά αρχικών", (s, e) => { foreach (string a in Settings.DefaultApps) AddApp(a); }));
            apps.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoveApps(); };

            var page = new TabPage("Εφαρμογές") { UseVisualStyleBackColor = true };
            page.Controls.Add(apps);
            page.Controls.Add(top);
            page.Controls.Add(help);
            page.Controls.Add(bottom);
            return page;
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

        bool Save()
        {
            AddApp(add.Text);
            var list = new HashSet<string>();
            foreach (object o in apps.Items) list.Add((string)o);
            // Ό,τι άλλαξε από το μενού όσο ήταν ανοιχτό το παράθυρο διατηρείται.
            var now = new HashSet<string>(settings.ExcludedApps);
            foreach (string a in now) if (!opened.Contains(a)) list.Add(a);
            foreach (string a in opened) if (!now.Contains(a)) list.Remove(a);
            string error = settings.SetOptions(list, accents.Checked, indicator.Checked, shortcut.Value);
            if (error == null) return true;
            MessageBox.Show(this, "Δεν αποθηκεύτηκε: " + error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }
}
