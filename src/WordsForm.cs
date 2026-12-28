using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>Παράθυρο όπου ο χρήστης προσθέτει, αλλάζει και αφαιρεί τις λέξεις του, με μία καρτέλα ανά κατεύθυνση.</summary>
    class WordsForm : Form
    {
        const string Unchanged = "(δεν αλλάζει)";

        readonly Settings settings;
        readonly TabControl tabs = new TabControl();
        readonly Dictionary<Lang, DataGridView> grids = new Dictionary<Lang, DataGridView>();
        readonly Dictionary<Lang, WordRules> opened = new Dictionary<Lang, WordRules>();
        readonly InputLanguage startLanguage = InputLanguage.CurrentInputLanguage;
        Decider suggester;
        bool dirty, filling;

        public WordsForm(Settings settings)
        {
            this.settings = settings;
            Text = "Οι λέξεις μου";
            Font = new Font("Segoe UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 520);
            MinimumSize = new Size(440, 360);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            tabs.Dock = DockStyle.Fill;
            tabs.TabPages.Add(CreateTab(Lang.El, "Ελληνικά → Αγγλικά"));
            tabs.TabPages.Add(CreateTab(Lang.En, "Αγγλικά → Ελληνικά"));

            var help = new Label
            {
                Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 8, 8, 8),
                MaximumSize = new Size(560, 0),
                Text = "Γράψε στην τελευταία γραμμή για να προσθέσεις λέξη. Η άλλη στήλη συμπληρώνεται μόνη της και μπορείς να τη διορθώσεις.\n" +
                       "Άφησε κενή τη δεξιά στήλη για να μη διορθώνεται ποτέ η λέξη."
            };
            SizeChanged += (s, e) => help.MaximumSize = new Size(ClientSize.Width, 0);

            var save = Button("Αποθήκευση", (s, e) => { if (Save()) Close(); });
            var cancel = Button("Άκυρο", (s, e) => { dirty = false; Close(); });
            var delete = Button("Διαγραφή γραμμής", (s, e) => DeleteRows());
            var right = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false };
            right.Controls.Add(cancel);
            right.Controls.Add(save);
            var left = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
            left.Controls.Add(delete);
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(4, 5, 4, 5) };
            bottom.Controls.Add(right);
            bottom.Controls.Add(left);

            Controls.Add(tabs);     // τοποθετείται τελευταίο, ώστε να πάρει τον χώρο που απομένει
            Controls.Add(help);
            Controls.Add(bottom);
            dirty = false;
        }

        internal static Button Button(string text, EventHandler click)
        {
            var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2) };
            b.Click += click;
            return b;
        }

        TabPage CreateTab(Lang from, string title)
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.None,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToResizeRows = false,
                RowHeadersWidth = 32, EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, Tag = from
            };
            grid.Columns.Add("typed", from == Lang.El ? "Όταν γράφω (ελληνικά)" : "Όταν γράφω (αγγλικά)");
            grid.Columns.Add("result", from == Lang.El ? "Να γίνεται (αγγλικά)" : "Να γίνεται (ελληνικά)");

            opened[from] = settings.Rules(from);
            foreach (var p in opened[from].All) grid.Rows.Add(p.Key, p.Value);

            // Πριν από το πρώτο πλήκτρο, που ανήκει ήδη στο νέο κείμενο.
            Action<int> use = column => UseKeyboard(column == 0 ? from : LayoutMap.Other(from));
            grid.CellEnter += (s, e) => { if (grid.ContainsFocus) use(e.ColumnIndex); };
            grid.Enter += (s, e) => use(grid.CurrentCell == null ? 0 : grid.CurrentCell.ColumnIndex);
            grid.CellValueChanged += (s, e) => { if (e.RowIndex >= 0) { dirty = true; Complete(grid, from, e.RowIndex, e.ColumnIndex); grid.InvalidateRow(e.RowIndex); } };
            grid.UserDeletedRow += (s, e) => dirty = true;
            grid.CellPainting += PaintUnchanged;
            grids[from] = grid;

            var page = new TabPage(title) { UseVisualStyleBackColor = true };
            page.Controls.Add(grid);
            return page;
        }

        static string Value(DataGridView grid, int row, int column) { return ((grid[column, row].Value as string) ?? "").Trim(); }

        /// <summary>Κάθε στήλη έχει τη δική της γλώσσα πληκτρολογίου, ώστε να μην την αλλάζει ο χρήστης.</summary>
        static void UseKeyboard(Lang lang)
        {
            foreach (InputLanguage l in InputLanguage.InstalledInputLanguages)
                if (l.Culture.TwoLetterISOLanguageName == (lang == Lang.El ? "el" : "en")) { InputLanguage.CurrentInputLanguage = l; return; }
        }

        /// <summary>Όταν γράφεται η μία πλευρά ενός νέου ζευγαριού, συμπληρώνει τι δίνουν τα ίδια πλήκτρα στην άλλη διάταξη.</summary>
        void Complete(DataGridView grid, Lang from, int row, int column)
        {
            if (filling) return;
            string text = Value(grid, row, column);
            // Αν η δεξιά πλευρά αδειάσει επίτηδες, πρέπει να μείνει άδεια. Συμπληρώνονται μόνο κελιά που δεν γέμισαν ποτέ.
            if (text == "" || grid[1 - column, row].Value != null) return;
            Lang lang = column == 0 ? from : LayoutMap.Other(from);
            string keys = LayoutMap.KeysFor(text.ToLowerInvariant(), lang);
            if (keys == null) return;
            filling = true;
            try { grid[1 - column, row].Value = column == 0 ? Suggest(keys, lang) : LayoutMap.Show(keys, from); }
            finally { filling = false; }
        }

        string Suggest(string keys, Lang from)
        {
            if (suggester == null) suggester = new Decider(new SpellChecker(), (k, l) => null);
            var t = new Token { Lang = from };
            foreach (char c in keys) t.Keys.Add(new Key(c, c == ':'));
            Correction c2 = suggester.Force(t);
            return c2 == null ? null : c2.Replacement;
        }

        void PaintUnchanged(object sender, DataGridViewCellPaintingEventArgs e)
        {
            var grid = (DataGridView)sender;
            if (e.ColumnIndex != 1 || e.RowIndex < 0 || grid.Rows[e.RowIndex].IsNewRow) return;
            if (Value(grid, e.RowIndex, 1) != "" || Value(grid, e.RowIndex, 0) == "") return;
            e.Paint(e.CellBounds, DataGridViewPaintParts.All);
            bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
            TextRenderer.DrawText(e.Graphics, Unchanged, e.CellStyle.Font, e.CellBounds,
                selected ? e.CellStyle.SelectionForeColor : SystemColors.GrayText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            e.Handled = true;
        }

        DataGridView Current { get { return grids[tabs.SelectedIndex == 0 ? Lang.El : Lang.En]; } }

        void DeleteRows()
        {
            DataGridView grid = Current;
            grid.CancelEdit();
            var rows = new HashSet<DataGridViewRow>();
            foreach (DataGridViewCell c in grid.SelectedCells) rows.Add(c.OwningRow);
            foreach (DataGridViewRow r in rows) if (!r.IsNewRow) { grid.Rows.Remove(r); dirty = true; }
            grid.Focus();
        }

        /// <summary>Ελέγχει και τις δύο καρτέλες και τις αποθηκεύει. Αν υπάρχει λάθος, δείχνει το πρώτο και επιστρέφει false.</summary>
        public bool Save()
        {
            var made = new Dictionary<Lang, WordRules>();
            foreach (Lang from in new[] { Lang.El, Lang.En })
            {
                DataGridView grid = grids[from];
                grid.EndEdit();
                var rules = new WordRules(from);
                foreach (DataGridViewRow r in grid.Rows)
                {
                    if (r.IsNewRow || (Value(grid, r.Index, 0) == "" && Value(grid, r.Index, 1) == "")) continue;
                    string error = rules.Add(Value(grid, r.Index, 0), Value(grid, r.Index, 1));
                    if (error == null) continue;
                    tabs.SelectedIndex = from == Lang.El ? 0 : 1;
                    grid.CurrentCell = r.Cells[0];
                    Complain(error);
                    return false;
                }
                // Διατηρούνται οι λέξεις που αναιρέθηκαν όσο ήταν ανοιχτό αυτό το παράθυρο.
                foreach (var p in settings.Rules(from).All)
                    if (opened[from].Find(LayoutMap.KeysFor(p.Key, from)) == null) rules.Add(p.Key, p.Value);
                made[from] = rules;
            }
            string failure = settings.SetRules(made[Lang.El], made[Lang.En]);
            if (failure != null) { Complain("Δεν αποθηκεύτηκε: " + failure); return false; }
            dirty = false;
            return true;
        }

        protected virtual void Complain(string message)
        {
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            foreach (DataGridView g in grids.Values) if (g.IsCurrentCellDirty && dirty) g.EndEdit();
            if (dirty && e.CloseReason == CloseReason.UserClosing)
            {
                var answer = MessageBox.Show(this, "Να αποθηκευτούν οι αλλαγές;", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel || (answer == DialogResult.Yes && !Save())) { e.Cancel = true; return; }
            }
            InputLanguage.CurrentInputLanguage = startLanguage;
            base.OnFormClosing(e);
        }
    }
}
