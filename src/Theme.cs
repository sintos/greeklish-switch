using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GreeklishSwitch
{
    /// <summary>Δευτερεύον κείμενο κάτω από μια επιλογή.</summary>
    class Note : Label { public Note() { AutoSize = true; } }
    /// <summary>Κείμενο που εξηγεί γιατί δεν έγινε δεκτό κάτι.</summary>
    class ErrorNote : Note { }
    /// <summary>Τίτλος μιας ομάδας επιλογών.</summary>
    class Heading : Label { public Heading() { AutoSize = true; } }
    /// <summary>Το κουμπί που κάνει την κύρια ενέργεια του παραθύρου.</summary>
    class MainButton : Button { }
    /// <summary>Κουμπί με δικό του χρώμα, που το θέμα δεν αλλάζει.</summary>
    class ColorButton : Button { }

    /// <summary>Τα Windows σχεδιάζουν λευκό το βελάκι της λίστας και στο σκούρο θέμα, οπότε ξαναβάφεται από πάνω.</summary>
    class Combo : ComboBox
    {
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x0F || !Theme.Dark) return;   // WM_PAINT
            using (var g = Graphics.FromHwnd(Handle))
            using (var field = new SolidBrush(Theme.Field))
            using (var line = new Pen(Focused ? Theme.Accent : Theme.Line))
            using (var arrow = new Pen(Theme.Text, 1.5f))
            {
                int wide = SystemInformation.VerticalScrollBarWidth + 2, x = Width - wide / 2 - 1, y = Height / 2;
                g.FillRectangle(field, Width - wide, 1, wide - 1, Height - 2);
                g.DrawRectangle(line, 0, 0, Width - 1, Height - 1);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawLines(arrow, new[] { new Point(x - 4, y - 2), new Point(x, y + 2), new Point(x + 4, y - 2) });
            }
        }
    }

    /// <summary>Τα χρώματα των παραθύρων, φωτεινά ή σκούρα όπως τα έχει διαλέξει ο χρήστης στα Windows.</summary>
    static class Theme
    {
        public static bool Dark { get; private set; }
        public static Color Back, Field, Text, Muted, Line, Accent, OnAccent, Error;

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string id);

        static Theme() { Read(); }

        static bool WantsDark()
        {
#if TESTBUILD
            string forced = Environment.GetEnvironmentVariable("GREEKLISH_DARK");   // για έλεγχο, χωρίς να αλλάξουν τα Windows
            if (forced != null) return forced == "1";
#endif
            if (SystemInformation.HighContrast) return false;
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return key != null && 0.Equals(key.GetValue("AppsUseLightTheme"));
        }

        public static void Read()
        {
            Dark = WantsDark();
            bool contrast = SystemInformation.HighContrast;
            Back = contrast ? SystemColors.Control : Dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(249, 249, 249);
            Field = contrast ? SystemColors.Window : Dark ? Color.FromArgb(45, 45, 45) : Color.White;
            Text = contrast ? SystemColors.WindowText : Dark ? Color.FromArgb(243, 243, 243) : Color.FromArgb(26, 26, 26);
            Muted = contrast ? SystemColors.WindowText : Dark ? Color.FromArgb(170, 170, 170) : Color.FromArgb(96, 96, 96);
            Line = contrast ? SystemColors.WindowText : Dark ? Color.FromArgb(80, 80, 80) : Color.FromArgb(205, 205, 205);
            Accent = contrast ? SystemColors.Highlight : Dark ? Color.FromArgb(96, 180, 255) : Color.FromArgb(0, 95, 184);
            OnAccent = contrast ? SystemColors.HighlightText : Dark ? Color.Black : Color.White;
            Error = contrast ? SystemColors.WindowText : Dark ? Color.FromArgb(255, 140, 130) : Color.Firebrick;
        }

        /// <summary>Βάφει το παράθυρο και το ξαναβάφει αν ο χρήστης αλλάξει θέμα όσο είναι ανοιχτό.</summary>
        public static void Follow(Form form)
        {
            Read();
            Paint(form);
            UserPreferenceChangedEventHandler changed = (s, e) =>
            {
                if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color) return;
                if (form.IsHandleCreated) form.BeginInvoke(new Action(() => { Read(); Paint(form); form.Invalidate(true); }));
            };
            SystemEvents.UserPreferenceChanged += changed;
            form.Disposed += (s, e) => SystemEvents.UserPreferenceChanged -= changed;
        }

        static void TitleBar(IntPtr handle)
        {
            int on = Dark ? 1 : 0;
            DwmSetWindowAttribute(handle, 20, ref on, 4);
        }

        /// <summary>Οι μπάρες κύλισης σχεδιάζονται από τα Windows και αλλάζουν μόνο έτσι.</summary>
        static void WindowsParts(Control c, string dark)
        {
            if (c.IsHandleCreated) SetWindowTheme(c.Handle, Dark ? dark : null, null);
        }

        static void Paint(Control c)
        {
            c.HandleCreated -= OnHandle;
            c.HandleCreated += OnHandle;
            if (c.IsHandleCreated) OnHandle(c, EventArgs.Empty);

            var button = c as Button;
            var grid = c as DataGridView;
            if (c is ColorButton) { }
            else if (button != null)
            {
                bool main = button is MainButton;
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = main ? Accent : Field;
                button.ForeColor = main ? OnAccent : Text;
                button.FlatAppearance.BorderColor = main ? Accent : Line;
                button.FlatAppearance.MouseOverBackColor = Mix(button.BackColor, Text, 0.1);
                button.FlatAppearance.MouseDownBackColor = Mix(button.BackColor, Text, 0.2);
            }
            else if (grid != null) PaintGrid(grid);
            else if (c is TextBox || c is ListBox || c is ComboBox)
            {
                c.BackColor = Field;
                c.ForeColor = Text;
                if (c is ComboBox) ((ComboBox)c).FlatStyle = Dark ? FlatStyle.Flat : FlatStyle.Standard;
                if (c is TextBox) ((TextBox)c).BorderStyle = BorderStyle.FixedSingle;
            }
            else
            {
                c.BackColor = Back;
                c.ForeColor = c is ErrorNote ? Error : c is Note ? Muted : Text;
            }
            foreach (Control child in c.Controls) if (grid == null) Paint(child); else WindowsParts(child, "DarkMode_Explorer");
        }

        static void OnHandle(object sender, EventArgs e)
        {
            var c = (Control)sender;
            if (c is Form) TitleBar(c.Handle);
            else if (c is DataGridView) foreach (Control bar in c.Controls) WindowsParts(bar, "DarkMode_Explorer");
            else if (c is ListBox || (c is ScrollableControl && ((ScrollableControl)c).AutoScroll)) WindowsParts(c, "DarkMode_Explorer");
            else if (c is ComboBox) WindowsParts(c, "DarkMode_CFD");
        }

        static void PaintGrid(DataGridView g)
        {
            g.EnableHeadersVisualStyles = false;
            g.BackgroundColor = Field;
            g.GridColor = Line;
            g.DefaultCellStyle.BackColor = Field;
            g.DefaultCellStyle.ForeColor = Text;
            g.DefaultCellStyle.SelectionBackColor = Accent;
            g.DefaultCellStyle.SelectionForeColor = OnAccent;
            foreach (var style in new[] { g.ColumnHeadersDefaultCellStyle, g.RowHeadersDefaultCellStyle })
            {
                style.BackColor = style.SelectionBackColor = Mix(Field, Text, 0.06);
                style.ForeColor = style.SelectionForeColor = Text;
            }
            g.ColumnHeadersBorderStyle = g.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        }

        public static Color Mix(Color a, Color b, double part)
        {
            Func<int, int, int> m = (x, y) => (int)(x + (y - x) * part);
            return Color.FromArgb(m(a.R, b.R), m(a.G, b.G), m(a.B, b.B));
        }

        /// <summary>Το μενού του εικονιδίου. Καλείται κάθε φορά που ανοίγει.</summary>
        public static void Menu(ToolStripDropDown menu)
        {
            Read();
            menu.Renderer = Dark ? new DarkRenderer() : null;
            if (!Dark) menu.RenderMode = ToolStripRenderMode.ManagerRenderMode;
            foreach (ToolStripItem item in menu.Items)
            {
                item.ForeColor = item is ToolStripLabel ? Muted : Dark ? Text : SystemColors.MenuText;
                var parent = item as ToolStripMenuItem;
                if (parent != null && parent.HasDropDownItems) Menu(parent.DropDown);
            }
        }

        class DarkRenderer : ToolStripProfessionalRenderer
        {
            public DarkRenderer() : base(new DarkMenu()) { RoundedEdges = false; }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.Text; base.OnRenderArrow(e); }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? e.Item.ForeColor : Color.FromArgb(120, 120, 120);
                base.OnRenderItemText(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle r = e.ImageRectangle;
                var old = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var pen = new Pen(Theme.Text, 2))
                    e.Graphics.DrawLines(pen, new[] { new Point(r.Left + r.Width / 5, r.Top + r.Height / 2),
                        new Point(r.Left + 2 * r.Width / 5, r.Top + 7 * r.Height / 10), new Point(r.Left + 4 * r.Width / 5, r.Top + 3 * r.Height / 10) });
                e.Graphics.SmoothingMode = old;
            }
        }

        class DarkMenu : ProfessionalColorTable
        {
            static readonly Color Ground = Color.FromArgb(43, 43, 43), Over = Color.FromArgb(65, 65, 65), Edge = Color.FromArgb(80, 80, 80);
            public override Color ToolStripDropDownBackground { get { return Ground; } }
            public override Color ImageMarginGradientBegin { get { return Ground; } }
            public override Color ImageMarginGradientMiddle { get { return Ground; } }
            public override Color ImageMarginGradientEnd { get { return Ground; } }
            public override Color MenuBorder { get { return Edge; } }
            public override Color MenuItemBorder { get { return Over; } }
            public override Color MenuItemSelected { get { return Over; } }
            public override Color SeparatorDark { get { return Edge; } }
            public override Color SeparatorLight { get { return Ground; } }
        }
    }

    /// <summary>Καρτέλες που ακολουθούν το θέμα. Οι καρτέλες των Windows μένουν πάντα φωτεινές.</summary>
    class Tabs : Panel
    {
        class Tab : RadioButton
        {
            public Tab()
            {
                Appearance = Appearance.Button;
                AutoSize = true;
                Padding = new Padding(8, 4, 8, 6);
                Margin = new Padding(2, 0, 2, 0);
                AccessibleRole = AccessibleRole.PageTab;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                bool over = ClientRectangle.Contains(PointToClient(MousePosition));
                using (var b = new SolidBrush(over && !Checked ? Theme.Mix(Theme.Back, Theme.Text, 0.07) : Theme.Back)) e.Graphics.FillRectangle(b, ClientRectangle);
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Checked ? Theme.Text : Theme.Muted,
                                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (Checked) using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, 6, Height - 3, Width - 12, 3);
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -2, -2), Theme.Text, Theme.Back);
            }
        }

        readonly FlowLayoutPanel strip = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(4, 4, 4, 2) };
        readonly Panel body = new Panel { Dock = DockStyle.Fill };

        public Tabs()
        {
            Dock = DockStyle.Fill;
            Controls.Add(body);
            Controls.Add(strip);
        }

        public void Add(string title, Control page)
        {
            int index = body.Controls.Count;
            page.Dock = DockStyle.Fill;
            page.Visible = index == 0;
            body.Controls.Add(page);
            var tab = new Tab { Text = title, Checked = index == 0, TabStop = index == 0 };
            tab.CheckedChanged += (s, e) => { page.Visible = tab.Checked; tab.Invalidate(); };
            strip.Controls.Add(tab);
        }

        public int Selected
        {
            get { for (int i = 0; i < strip.Controls.Count; i++) if (((RadioButton)strip.Controls[i]).Checked) return i; return 0; }
            set { ((RadioButton)strip.Controls[value]).Checked = true; }
        }
    }
}
