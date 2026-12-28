using System;
using System.Drawing;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>Το παράθυρο με όλες τις ρυθμίσεις: γενικές επιλογές, λέξεις και εφαρμογές. Ισχύουν μόλις αποθηκευτούν.</summary>
    class SettingsForm : Form
    {
        public const int GeneralTab = 0, WordsTab = 1, AppsTab = 2;

        readonly Settings settings;
        readonly Tabs tabs = new Tabs();
        readonly GeneralPage general;
        readonly WordsPage words;
        readonly AppsPage apps;
        bool closing;

        public SettingsForm(Settings settings, Indicator indicator)
        {
            this.settings = settings;
            Text = "GreeklishSwitch";
            Font = new Font("Segoe UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(640, 620);
            MinimumSize = new Size(520, 420);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            general = new GeneralPage(settings.Options, indicator);
            words = new WordsPage(settings);
            apps = new AppsPage(settings);
            tabs.Add("Γενικά", general);
            tabs.Add("Λέξεις", words);
            tabs.Add("Εφαρμογές", apps);

            var save = Button<MainButton>("Αποθήκευση", (s, e) => { if (Save()) Finish(); });
            var cancel = Button("Άκυρο", (s, e) => Finish());
            CancelButton = cancel;
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8, 6, 8, 8), FlowDirection = FlowDirection.RightToLeft };
            bottom.Controls.Add(cancel);
            bottom.Controls.Add(save);
            Controls.Add(tabs);
            Controls.Add(bottom);
            Theme.Follow(this);
        }

        public void Open(int tab) { tabs.Selected = tab; }

        internal static Button Button(string text, EventHandler click) { return Button<Button>(text, click); }

        internal static T Button<T>(string text, EventHandler click) where T : Button, new()
        {
            var b = new T { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2) };
            b.Click += click;
            return b;
        }

        void Finish() { closing = true; Close(); }

        bool Save()
        {
            WordRules greek, english;
            string error = general.Problem();
            if (error != null) tabs.Selected = GeneralTab;
            else if ((error = words.Collect(out greek, out english)) != null) tabs.Selected = WordsTab;
            else
            {
                error = settings.SetAll(general.Value, apps.Collect(), greek, english) ?? general.SaveStartup();
                if (error == null) return true;
                error = "Δεν αποθηκεύτηκε: " + error;
            }
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closing && e.CloseReason == CloseReason.UserClosing && (general.Changed || words.Changed || apps.Changed))
            {
                var answer = MessageBox.Show(this, "Να αποθηκευτούν οι αλλαγές;", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel || (answer == DialogResult.Yes && !Save())) { e.Cancel = true; return; }
            }
            words.RestoreKeyboard();
            base.OnFormClosing(e);
        }
    }
}
