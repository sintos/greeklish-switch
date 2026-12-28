using System;
using System.Drawing;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>Σύντομη παρουσίαση: ανοίγει μόνη της την πρώτη φορά και μετά από το μενού.</summary>
    class WelcomeForm : Form
    {
        public WelcomeForm(Settings settings, Action openSettings)
        {
            Text = "GreeklishSwitch";
            Font = new Font("Segoe UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ClientSize = new Size(560, 540);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            Options o = settings.Options;
            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(20, 14, 16, 4) };
            panel.Controls.Add(new Heading { Text = "Γράψε χωρίς να κοιτάς τη γλώσσα", Font = new Font("Segoe UI Semibold", 16), Margin = new Padding(0, 0, 0, 2) });
            Action<string, string> add = (title, text) =>
            {
                panel.Controls.Add(new Heading { Text = title, Font = new Font("Segoe UI Semibold", 11), Margin = new Padding(0, 12, 0, 1) });
                panel.Controls.Add(new Note { Text = text, MaximumSize = new Size(515, 0), Margin = new Padding(0) });
            };
            add("Διορθώνει μόνο του", "Γράψε «kalhmera» και κενό: γίνεται «καλημέρα» και το πληκτρολόγιο γυρίζει στα ελληνικά. Το ίδιο και με το «ηελλο», που γίνεται «hello».");
            add("Δεν ήθελες τη διόρθωση;", "Πάτα αμέσως Backspace για να επιστρέψει ό,τι έγραψες. Αν αναιρέσεις δύο φορές την ίδια λέξη, δεν ξαναδιορθώνεται.");
            add("Όποτε το ζητήσεις", o.Shortcut + ": γυρίζει στην άλλη γλώσσα την τελευταία λέξη ή το κείμενο που έχεις επιλέξει.\n" + o.AccentShortcut + ": αλλάζει τον τόνο της τελευταίας λέξης, π.χ. πότε, ποτέ.");
            add("Δίπλα στο ρολόι", "Στο μπλε εικονίδιο «λA», ίσως κάτω από το βελάκι ^. Διπλό κλικ για ρυθμίσεις, δεξί κλικ για παύση.");
            add("Όσα γράφεις μένουν στον υπολογιστή σου", "Δεν τα καταγράφει και δεν συνδέεται στο διαδίκτυο. Στα πεδία κωδικών δεν επεμβαίνει.");
            var accents = new CheckBox { AutoSize = true, Checked = o.AddAccents, Text = "Πρόσθεσε τόνους και σε όσα γράφω ήδη στα ελληνικά", Margin = new Padding(3, 16, 0, 0) };
            panel.Controls.Add(accents);

            var start = SettingsForm.Button<MainButton>("Ξεκίνα", (s, e) => Close());
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8, 6, 12, 10), FlowDirection = FlowDirection.RightToLeft };
            bottom.Controls.Add(start);
            bottom.Controls.Add(SettingsForm.Button("Ρυθμίσεις…", (s, e) => { Close(); openSettings(); }));
            AcceptButton = CancelButton = start;
            Controls.Add(panel);
            Controls.Add(bottom);
            Theme.Follow(this);

            FormClosing += (s, e) =>
            {
                Options now = settings.Options;
                if (accents.Checked == o.AddAccents) return;
                now = now.Copy();
                now.AddAccents = accents.Checked;
                string error = settings.SetOptions(now);
                if (error != null) MessageBox.Show(this, "Δεν αποθηκεύτηκε: " + error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
        }
    }
}
