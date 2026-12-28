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

        /// <summary>Απάντηση σε κάτι που ζήτησε ο χρήστης.</summary>
        public void ShowNotice(string message, Rectangle caret) { Display(message, 2500, 10, 0x3C3C3C, caret); }

        public void ShowText(string message, IndicatorStyle style, int color, Rectangle caret)
        {
            Display(message, (int)(style.Seconds * 1000), style.Size == "Small" ? 8 : style.Size == "Large" ? 16 : 10, color, caret);
        }

        void Display(string message, int ms, int points, int color, Rectangle caret)
        {
            if ((int)Font.SizeInPoints != points) Font = new Font("Segoe UI", points, FontStyle.Bold);
            BackColor = Color.FromArgb(255, Color.FromArgb(color));
            ForeColor = IndicatorStyle.IsLight(color) ? Color.Black : Color.White;
            text = message;
            Size size = TextRenderer.MeasureText(text, Font);
            size.Width += 2 * Margins;
            size.Height += Margins;
            Bounds = new Rectangle(Place(size, caret), size);
            Invalidate();
            if (!Visible) Show();
            // Μπροστά και από παράθυρα που μένουν πάντα μπροστά. Όχι με BringToFront(), που ενεργοποιεί το παράθυρο
            // και διακόπτει για μια στιγμή την εφαρμογή όπου γράφει ο χρήστης.
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);   // TOPMOST, χωρίς ενεργοποίηση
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
