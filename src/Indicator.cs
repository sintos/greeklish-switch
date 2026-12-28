using System;
using System.Drawing;
using System.Runtime.InteropServices;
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

        public void ShowLanguage(Lang lang) { ShowText(lang == Lang.El ? "ΕΛ" : "EN", 900); }

        public void ShowText(string message, int ms)
        {
            text = message;
            Size size = TextRenderer.MeasureText(text, Font);
            size.Width += 2 * Margins;
            size.Height += Margins;
            Bounds = new Rectangle(Place(size), size);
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

        /// <summary>Κάτω από τον δρομέα, ή κάτω στη μέση του παραθύρου όταν η εφαρμογή δεν λέει πού είναι.</summary>
        static Point Place(Size size)
        {
            IntPtr window = Native.GetForegroundWindow();
            Rectangle screen = Screen.FromHandle(window).WorkingArea;
            var info = new Native.GUITHREADINFO { size = Marshal.SizeOf(typeof(Native.GUITHREADINFO)) };
            var p = new Native.POINT();
            bool known = Native.GetGUIThreadInfo(0, ref info) && info.caret != IntPtr.Zero && info.caretRect.bottom > info.caretRect.top;
            if (known)
            {
                p.x = info.caretRect.left;
                p.y = info.caretRect.bottom;
                known = Native.ClientToScreen(info.caret, ref p) && screen.Contains(p.x, p.y);
            }
            if (known) p.y += 6;
            else
            {
                Native.RECT r;
                if (!Native.GetWindowRect(window, out r)) r = new Native.RECT { left = screen.Left, top = screen.Top, right = screen.Right, bottom = screen.Bottom };
                p.x = (r.left + r.right - size.Width) / 2;
                p.y = r.bottom - size.Height - 60;
            }
            return new Point(Math.Max(screen.Left, Math.Min(p.x, screen.Right - size.Width)),
                             Math.Max(screen.Top, Math.Min(p.y, screen.Bottom - size.Height)));
        }
    }
}
