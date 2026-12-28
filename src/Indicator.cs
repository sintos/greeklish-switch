using System;
using System.Drawing;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>Μικρή ετικέτα δίπλα στον δρομέα, που φαίνεται για λίγο. Δεν παίρνει ποτέ την εστίαση ούτε τα κλικ.</summary>
    class Indicator : Form
    {
        const int Margins = 6;
        readonly Timer timer = new Timer();
        string text = "";

        public Indicator()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(0, 95, 184);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10, FontStyle.Bold);
            Opacity = 0.92;
            timer.Tick += (s, e) => { timer.Stop(); Hide(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8;   // NOACTIVATE, TOOLWINDOW, TRANSPARENT, TOPMOST
                return p;
            }
        }

        public void ShowLanguage(Lang lang, Rectangle caret) { ShowText(lang == Lang.El ? "ΕΛ" : "EN", 1800, caret); }

        public void ShowAccent(Rectangle caret) { ShowText("ΤΟΝΟΣ", 1800, caret); }

        public void ShowText(string message, int ms, Rectangle caret)
        {
            text = message;
            Size size = TextRenderer.MeasureText(text, Font);
            size.Width += 2 * Margins;
            size.Height += Margins;
            Bounds = new Rectangle(Place(size, caret), size);
            Invalidate();
            if (!Visible) Show();
            timer.Stop();
            timer.Interval = ms;
            timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, text, Font, ClientRectangle, ForeColor,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        /// <summary>Λίγο κάτω από εκεί όπου γράφει ο χρήστης, ή από πάνω αν δεν χωρά. Αλλιώς στη μέση του παραθύρου.</summary>
        static Point Place(Size size, Rectangle caret)
        {
            IntPtr window = Native.GetForegroundWindow();
            Rectangle screen = caret.IsEmpty ? Screen.FromHandle(window).WorkingArea : Screen.FromRectangle(caret).WorkingArea;
            Point p;
            if (!caret.IsEmpty)
            {
                p = new Point(caret.Left, caret.Bottom + 6);
                if (p.Y + size.Height > screen.Bottom) p.Y = caret.Top - size.Height - 6;
            }
            else
            {
                Native.RECT r;
                if (!Native.GetWindowRect(window, out r)) r = new Native.RECT { left = screen.Left, top = screen.Top, right = screen.Right, bottom = screen.Bottom };
                p = new Point((r.left + r.right - size.Width) / 2, (r.top + r.bottom - size.Height) / 2);
            }
            return new Point(Math.Max(screen.Left, Math.Min(p.X, screen.Right - size.Width)),
                             Math.Max(screen.Top, Math.Min(p.Y, screen.Bottom - size.Height)));
        }
    }
}
