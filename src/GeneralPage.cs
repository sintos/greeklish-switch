using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>Πεδίο που δείχνει τη συντόμευση που πατά ο χρήστης.</summary>
    class ShortcutBox : TextBox
    {
        Shortcut value;
        public Shortcut Value { get { return value; } set { this.value = value; Text = value.ToString(); } }
        /// <summary>Ο λόγος που δεν έγινε δεκτός ο συνδυασμός, ή κενό όταν έγινε.</summary>
        public event Action<string> Tried;

        public ShortcutBox() { ReadOnly = true; ShortcutsEnabled = false; }

        protected override bool ProcessCmdKey(ref Message m, Keys keys)
        {
            int vk = (int)(keys & Keys.KeyCode);
            bool ctrl = (keys & Keys.Control) != 0, alt = (keys & Keys.Alt) != 0, shift = (keys & Keys.Shift) != 0;
            // Το Tab και το Esc κάνουν τη συνηθισμένη τους δουλειά στο παράθυρο.
            if (vk == 9 || vk == 27 || (vk >= 0x10 && vk <= 0x12)) return base.ProcessCmdKey(ref m, keys);
            var s = new Shortcut(ctrl, alt, shift, vk);
            string problem = s.Problem();
            if (problem == null) Value = s;
            if (Tried != null) Tried(problem ?? "");
            return true;
        }
    }

    /// <summary>Καρτέλα «Γενικά»: τόνοι, ένδειξη, συντομεύσεις.</summary>
    class GeneralPage : FlowLayoutPanel
    {
        static readonly double[] Seconds = { 1, 2, 3, 5 };

        readonly Indicator preview;
        readonly CheckBox accents, capitals, startup, show;
        readonly ComboBox size, time;
        readonly ColorButton[] colors = new ColorButton[3];
        readonly int[] rgb;
        readonly ShortcutBox convert = new ShortcutBox { Width = 180 }, accent = new ShortcutBox { Width = 180 };
        readonly ErrorNote refused = new ErrorNote();
        readonly double oddSeconds;
        readonly string opened;

        public GeneralPage(Options o, Indicator indicator)
        {
            preview = indicator;
            FlowDirection = FlowDirection.TopDown;
            WrapContents = false;
            AutoScroll = true;
            Padding = new Padding(12, 4, 12, 4);

            accents = Check("Προσθήκη τόνου και σε όσα γράφω ήδη στα ελληνικά", o.AddAccents);
            capitals = Check("Αφαίρεση τόνου από λέξεις με κεφαλαία", o.PlainCapitals);
            startup = Check("Εκκίνηση με τα Windows", Program.StartsWithWindows());
            show = Check("Μικρή ένδειξη στην οθόνη όταν γίνεται διόρθωση", o.ShowIndicator);
            size = List("Μικρό", "Κανονικό", "Μεγάλο");
            size.SelectedIndex = Array.IndexOf(IndicatorStyle.Sizes, o.Style.Size);
            time = List("1 δευτερόλεπτο", "2 δευτερόλεπτα", "3 δευτερόλεπτα", "5 δευτερόλεπτα");
            int at = Array.IndexOf(Seconds, o.Style.Seconds);
            if (at < 0) { oddSeconds = o.Style.Seconds; at = time.Items.Add(oddSeconds + " δευτ."); }   // το έγραψε ο χρήστης στο αρχείο
            time.SelectedIndex = at;
            rgb = new[] { o.Style.Greek, o.Style.English, o.Style.Accent };
            convert.Value = o.Shortcut;
            accent.Value = o.AccentShortcut;

            Section("Διόρθωση");
            Controls.Add(accents);
            Controls.Add(Hint("Π.χ. «σπιτι» → «σπίτι». Αν η λέξη τονίζεται με δύο τρόπους (πότε/ποτέ), μένει όπως την έγραψες."));
            Controls.Add(capitals);
            Controls.Add(Hint("Π.χ. «ΚΑΛΗΜΈΡΑ» → «ΚΑΛΗΜΕΡΑ», όταν γράφεις στα ελληνικά με Caps Lock."));
            Controls.Add(startup);

            Section("Ένδειξη");
            Controls.Add(show);
            Controls.Add(Hint("Εμφανίζεται λίγο κάτω από εκεί όπου γράφεις. Για αλλαγή χρώματος, κάνε κλικ στην ετικέτα."));
            string[] names = { "ΕΛ", "EN", "ΤΟΝΟΣ" };
            var row = Row();
            for (int i = 0; i < 3; i++)
            {
                int which = i;
                colors[i] = SettingsForm.Button<ColorButton>(names[i], (s, e) => Pick(which));
                colors[i].FlatStyle = FlatStyle.Flat;
                colors[i].FlatAppearance.BorderSize = 0;
                colors[i].Font = new Font("Segoe UI", 10, FontStyle.Bold);
                colors[i].AccessibleName = "Χρώμα για " + names[i];
                row.Controls.Add(colors[i]);
            }
            row.Controls.Add(SettingsForm.Button("Αρχικά χρώματα", (s, e) =>
            {
                rgb[0] = IndicatorStyle.DefaultGreek; rgb[1] = IndicatorStyle.DefaultEnglish; rgb[2] = IndicatorStyle.DefaultAccent;
                ShowColors();
            }));
            Controls.Add(row);
            row = Row();
            row.Controls.Add(Beside("Μέγεθος"));
            row.Controls.Add(size);
            row.Controls.Add(Beside("Διάρκεια"));
            row.Controls.Add(time);
            int shown = 0;
            Button test = null;
            test = SettingsForm.Button("Δοκιμή", (s, e) => { preview.ShowText(names[shown], Value.Style, rgb[shown], test.RectangleToScreen(test.ClientRectangle)); shown = (shown + 1) % 3; });
            row.Controls.Add(test);
            Controls.Add(row);

            Section("Συντομεύσεις");
            Controls.Add(Hint("Κάνε κλικ στο πεδίο και πάτα τα πλήκτρα που θέλεις."));
            var keys = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Margin = new Padding(16, 0, 0, 0) };
            Keys(keys, "Μετατροπή λέξης ή επιλογής", convert, Shortcut.Default);
            Keys(keys, "Αλλαγή τόνου (πότε / ποτέ)", accent, Shortcut.DefaultAccent);
            Controls.Add(keys);
            refused.Margin = new Padding(20, 2, 3, 8);
            Controls.Add(refused);

            ShowColors();
            opened = State();
        }

        static CheckBox Check(string text, bool on) { return new CheckBox { AutoSize = true, Text = text, Checked = on }; }

        static ComboBox List(params string[] items)
        {
            var c = new Combo { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, Margin = new Padding(3, 7, 12, 3) };
            c.Items.AddRange(items);
            return c;
        }

        static FlowLayoutPanel Row() { return new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(16, 0, 0, 4) }; }

        static Label Beside(string text) { return new Label { AutoSize = true, Text = text, Margin = new Padding(3, 8, 3, 3) }; }

        static Note Hint(string text) { return new Note { Text = text, Margin = new Padding(20, 0, 3, 8) }; }

        void Section(string text)
        {
            Controls.Add(new Heading { Text = text, Font = new Font("Segoe UI Semibold", 11), Margin = new Padding(0, Controls.Count == 0 ? 6 : 12, 3, 4) });
        }

        void Keys(TableLayoutPanel table, string text, ShortcutBox box, Shortcut original)
        {
            box.Margin = new Padding(8, 7, 3, 3);
            box.AccessibleName = text;
            box.Tried += problem => refused.Text = problem == "" ? Problem() ?? "" : problem;
            int row = table.RowCount++;
            table.Controls.Add(Beside(text), 0, row);
            table.Controls.Add(box, 1, row);
            table.Controls.Add(SettingsForm.Button("Επαναφορά", (s, e) => { box.Value = original; refused.Text = Problem() ?? ""; }), 2, row);
        }

        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            foreach (Control c in Controls) if (c is Note) c.MaximumSize = new Size(Math.Max(200, ClientSize.Width - 48), 0);
        }

        void Pick(int which)
        {
            using (var d = new ColorDialog { Color = Color.FromArgb(255, Color.FromArgb(rgb[which])), FullOpen = true })
                if (d.ShowDialog(this) == DialogResult.OK) { rgb[which] = d.Color.ToArgb() & 0xFFFFFF; ShowColors(); }
        }

        void ShowColors()
        {
            for (int i = 0; i < 3; i++)
            {
                colors[i].BackColor = Color.FromArgb(255, Color.FromArgb(rgb[i]));
                colors[i].ForeColor = IndicatorStyle.IsLight(rgb[i]) ? Color.Black : Color.White;
            }
        }

        public Options Value
        {
            get
            {
                return new Options
                {
                    AddAccents = accents.Checked, PlainCapitals = capitals.Checked, ShowIndicator = show.Checked, Shortcut = convert.Value, AccentShortcut = accent.Value,
                    Style = new IndicatorStyle
                    {
                        Size = IndicatorStyle.Sizes[size.SelectedIndex],
                        Seconds = time.SelectedIndex < Seconds.Length ? Seconds[time.SelectedIndex] : oddSeconds,
                        Greek = rgb[0], English = rgb[1], Accent = rgb[2]
                    }
                };
            }
        }

        public string Problem()
        {
            return convert.Text == accent.Text ? "Οι δύο συντομεύσεις πρέπει να είναι διαφορετικές." : null;
        }

        string State()
        {
            return string.Join("|", accents.Checked, capitals.Checked, startup.Checked, show.Checked, size.SelectedIndex, time.SelectedIndex, rgb[0], rgb[1], rgb[2], convert.Text, accent.Text);
        }

        public bool Changed { get { return State() != opened; } }

        /// <summary>Γράφεται στα Windows και όχι στο αρχείο ρυθμίσεων.</summary>
        public string SaveStartup()
        {
            try { if (startup.Checked != Program.StartsWithWindows()) Program.ToggleStartup(); return null; }
            catch (Exception e) { return e.Message; }
        }
    }
}
