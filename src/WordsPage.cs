using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>Καρτέλα «Λέξεις»: ο χρήστης προσθέτει, αλλάζει και αφαιρεί τις λέξεις του, ανά κατεύθυνση.</summary>
    class WordsPage : Panel
    {
        const string Unchanged = "(δεν αλλάζει)";
        const string FileTypes = "Λέξεις GreeklishSwitch (*.json)|*.json";

        /// <summary>Η σειρά των δύο λιστών, με βάση τη γλώσσα στην οποία γράφτηκε η λέξη.</summary>
        static readonly Lang[] Order = { Lang.En, Lang.El };

        readonly Settings settings;
        readonly Tabs tabs = new Tabs();
        readonly Dictionary<Lang, DataGridView> grids = new Dictionary<Lang, DataGridView>();
        readonly Dictionary<Lang, WordRules> opened = new Dictionary<Lang, WordRules>();
        readonly InputLanguage startLanguage = InputLanguage.CurrentInputLanguage;
        Decider suggester;
        bool dirty, filling;

        public WordsPage(Settings settings)
        {
            this.settings = settings;
            foreach (Lang from in Order) tabs.Add(from == Lang.El ? "Ελληνικά → Αγγλικά" : "Αγγλικά → Ελληνικά", CreateGrid(from));

            var help = new Note
            {
                Dock = DockStyle.Top, Padding = new Padding(10, 8, 10, 4),
                Text = "Γράψε στην τελευταία γραμμή για να προσθέσεις λέξη. Η άλλη στήλη συμπληρώνεται μόνη της και μπορείς να τη διορθώσεις.\n" +
                       "Άφησε κενή τη δεξιά στήλη για να μη διορθώνεται ποτέ η λέξη."
            };
            SizeChanged += (s, e) => help.MaximumSize = new Size(ClientSize.Width, 0);

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8, 4, 8, 0) };
            bottom.Controls.Add(SettingsForm.Button("Διαγραφή γραμμής", (s, e) => DeleteRows()));
            bottom.Controls.Add(SettingsForm.Button("Εισαγωγή…", (s, e) => Import()));
            bottom.Controls.Add(SettingsForm.Button("Εξαγωγή…", (s, e) => Export()));

            Controls.Add(tabs);     // τοποθετείται τελευταίο, ώστε να πάρει τον χώρο που απομένει
            Controls.Add(help);
            Controls.Add(bottom);
            dirty = false;
        }

        public bool Changed
        {
            get
            {
                foreach (DataGridView g in grids.Values) if (g.IsCurrentCellDirty) g.EndEdit();
                return dirty;
            }
        }

        Control CreateGrid(Lang from)
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToResizeRows = false,
                RowHeadersWidth = 32, EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells
            };
            grid.Columns.Add("typed", from == Lang.El ? "Όταν γράφω (ελληνικά)" : "Όταν γράφω (αγγλικά)");
            grid.Columns.Add("result", from == Lang.El ? "Να γίνεται (αγγλικά)" : "Να γίνεται (ελληνικά)");

            opened[from] = settings.Rules(from);
            foreach (var p in opened[from].All) grid.Rows.Add(p.Key, p.Value);

            // Πριν από το πρώτο πλήκτρο, που ανήκει ήδη στο νέο κείμενο.
            Action<int> use = column => UseKeyboard(column == 0 ? from : LayoutMap.Other(from));
            grid.CellEnter += (s, e) => { if (grid.ContainsFocus) use(e.ColumnIndex); };
            grid.Enter += (s, e) => use(grid.CurrentCell == null ? 0 : grid.CurrentCell.ColumnIndex);
            grid.Leave += (s, e) => RestoreKeyboard();
            grid.CellValueChanged += (s, e) => { if (e.RowIndex >= 0) { dirty = true; Complete(grid, from, e.RowIndex, e.ColumnIndex); grid.InvalidateRow(e.RowIndex); } };
            grid.UserDeletedRow += (s, e) => dirty = true;
            grid.CellPainting += PaintUnchanged;
            grids[from] = grid;

            var frame = new Panel { Padding = new Padding(11, 4, 11, 0) };
            frame.Controls.Add(grid);
            return frame;
        }

        public void RestoreKeyboard() { InputLanguage.CurrentInputLanguage = startLanguage; }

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
                selected ? e.CellStyle.SelectionForeColor : Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            e.Handled = true;
        }

        void DeleteRows()
        {
            DataGridView grid = grids[Order[tabs.Selected]];
            grid.CancelEdit();
            var rows = new HashSet<DataGridViewRow>();
            foreach (DataGridViewCell c in grid.SelectedCells) rows.Add(c.OwningRow);
            foreach (DataGridViewRow r in rows) if (!r.IsNewRow) { grid.Rows.Remove(r); dirty = true; }
            grid.Focus();
        }

        /// <summary>Οι λέξεις μιας καρτέλας όπως φαίνονται τώρα. Αν υπάρχει λάθος, το δείχνει και επιστρέφει τον λόγο.</summary>
        string Shown(Lang from, out WordRules rules)
        {
            DataGridView grid = grids[from];
            grid.EndEdit();
            rules = new WordRules(from);
            foreach (DataGridViewRow r in grid.Rows)
            {
                if (r.IsNewRow || (Value(grid, r.Index, 0) == "" && Value(grid, r.Index, 1) == "")) continue;
                string error = rules.Add(Value(grid, r.Index, 0), Value(grid, r.Index, 1));
                if (error == null) continue;
                tabs.Selected = Array.IndexOf(Order, from);
                grid.CurrentCell = r.Cells[0];
                return error;
            }
            return null;
        }

        /// <summary>Οι λέξεις για αποθήκευση, ή ο λόγος που δεν γίνεται.</summary>
        public string Collect(out WordRules greek, out WordRules english)
        {
            english = null;
            string error = Shown(Lang.El, out greek) ?? Shown(Lang.En, out english);
            if (error != null) return error;
            // Διατηρούνται οι λέξεις που αναιρέθηκαν όσο ήταν ανοιχτό αυτό το παράθυρο.
            foreach (WordRules rules in new[] { greek, english })
                foreach (var p in settings.Rules(rules.From).All)
                    if (opened[rules.From].Find(LayoutMap.KeysFor(p.Key, rules.From)) == null) rules.Add(p.Key, p.Value);
            return null;
        }

        void Tell(string message, MessageBoxIcon icon) { MessageBox.Show(this, message, "Λέξεις", MessageBoxButtons.OK, icon); }

        void Export()
        {
            WordRules greek, english = null;
            string error = Shown(Lang.El, out greek) ?? Shown(Lang.En, out english);
            if (error != null) { Tell(error, MessageBoxIcon.Warning); return; }
            using (var d = new SaveFileDialog { Filter = FileTypes, FileName = "GreeklishSwitch-λέξεις.json", Title = "Εξαγωγή λέξεων" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(d.FileName, WordFile.Write(greek, english), new UTF8Encoding(false)); }
                catch (Exception e) { Tell("Δεν αποθηκεύτηκε: " + e.Message, MessageBoxIcon.Warning); }
            }
        }

        void Import()
        {
            using (var d = new OpenFileDialog { Filter = FileTypes, Title = "Εισαγωγή λέξεων" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { Import(File.ReadAllText(d.FileName, Encoding.UTF8)); }
                catch (Exception e) { Tell("Δεν διαβάστηκε: " + e.Message, MessageBoxIcon.Warning); }
            }
        }

        /// <summary>Προσθέτει τις λέξεις του αρχείου σε όσες φαίνονται. Ισχύουν όταν πατηθεί «Αποθήκευση».</summary>
        void Import(string text)
        {
            WordRules greek, english;
            int skipped, added = 0;
            string error = WordFile.Read(text, out greek, out english, out skipped);
            if (error != null) { Tell(error, MessageBoxIcon.Warning); return; }

            var different = new List<KeyValuePair<DataGridViewRow, string>>();
            foreach (WordRules rules in new[] { greek, english })
            {
                DataGridView grid = grids[rules.From];
                grid.EndEdit();
                var rows = new Dictionary<string, DataGridViewRow>();
                foreach (DataGridViewRow r in grid.Rows)
                {
                    string keys = r.IsNewRow ? null : LayoutMap.KeysFor(Value(grid, r.Index, 0), rules.From);
                    if (!string.IsNullOrEmpty(keys)) rows[keys] = r;
                }
                foreach (var p in rules.All)
                {
                    DataGridViewRow row;
                    if (!rows.TryGetValue(LayoutMap.KeysFor(p.Key, rules.From), out row)) { grid.Rows.Add(p.Key, p.Value); added++; }
                    else if (Value(grid, row.Index, 1) != p.Value) different.Add(new KeyValuePair<DataGridViewRow, string>(row, p.Value));
                }
            }
            int changed = 0;
            if (different.Count > 0 && MessageBox.Show(this, "Λέξεις που έχεις ήδη, με άλλο αποτέλεσμα: " + different.Count + ".\nΝα αλλάξουν σε αυτό του αρχείου;",
                                                       "Λέξεις", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                foreach (var p in different) p.Key.Cells[1].Value = p.Value;
                changed = different.Count;
            }
            if (added + changed > 0) dirty = true;
            Tell("Νέες λέξεις: " + added + ". Λέξεις που άλλαξαν: " + changed + "." + (skipped > 0 ? "\nΔεν ήταν έγκυρες: " + skipped + "." : "")
                 + (added + changed > 0 ? "\n\nΠάτα «Αποθήκευση» για να ισχύσουν." : ""), MessageBoxIcon.Information);
        }
    }
}
