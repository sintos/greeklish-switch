using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using Accessibility;

namespace GreeklishSwitch
{
    /// <summary>
    /// Βρίσκει πού γράφει ο χρήστης στην οθόνη. Κάθε εφαρμογή το δηλώνει με άλλον τρόπο, γι' αυτό δοκιμάζονται
    /// με τη σειρά: ο δρομέας των Windows, η προσβασιμότητα (Chrome, Office), το UI Automation και το ίδιο το πεδίο.
    /// </summary>
    static class Caret
    {
        [DllImport("oleacc.dll")]
        static extern int AccessibleObjectFromWindow(IntPtr window, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o);

        /// <summary>Το σημείο όπου γράφει ο χρήστης, ή κενό. Καλείται έξω από το thread του μενού.</summary>
        public static Rectangle Find()
        {
            Rectangle found = Rectangle.Empty;
            // Με όριο χρόνου: μια εφαρμογή που κόλλησε δεν πρέπει να κρατά την ένδειξη.
            var t = new Thread(() => { found = Search(); }) { IsBackground = true, Name = "Caret" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            return t.Join(1200) ? found : Rectangle.Empty;
        }

        static Rectangle Search()
        {
            IntPtr window = Native.GetForegroundWindow();
            Native.RECT w;
            if (!Native.GetWindowRect(window, out w)) return Rectangle.Empty;
            Rectangle area = Rectangle.FromLTRB(w.left, w.top, w.right, w.bottom);
            // Ο Firefox αρχίζει να δηλώνει τον δρομέα αφού ερωτηθεί μία φορά, γι' αυτό υπάρχει και δεύτερη προσπάθεια.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (attempt > 0) Thread.Sleep(150);
                Rectangle r = Try(window, area, FromWindows, FromAccessibility, FromSelection);
                if (!r.IsEmpty) return r;
            }
            return Try(window, area, FromField);
        }

        static Rectangle Try(IntPtr window, Rectangle area, params Func<IntPtr, Rectangle>[] ways)
        {
            foreach (var way in ways)
            {
                try
                {
                    Rectangle r = way(window);
                    if (r.Height > 0 && r.Height <= 200 && area.Contains(r.Left, r.Top + r.Height / 2)) return r;
                }
                catch (Exception) { }   // η εφαρμογή δεν υποστηρίζει αυτόν τον τρόπο
            }
            return Rectangle.Empty;
        }

        static Native.GUITHREADINFO Info()
        {
            var info = new Native.GUITHREADINFO { size = Marshal.SizeOf(typeof(Native.GUITHREADINFO)) };
            Native.GetGUIThreadInfo(0, ref info);
            return info;
        }

        static Rectangle FromWindows(IntPtr window)
        {
            Native.GUITHREADINFO info = Info();
            // Ένας δρομέας 1-2 pixel είναι ψεύτικος: τον βάζουν εφαρμογές που σχεδιάζουν τον δικό τους.
            if (info.caret == IntPtr.Zero || info.caretRect.bottom - info.caretRect.top < 5) return Rectangle.Empty;
            var p = new Native.POINT { x = info.caretRect.left, y = info.caretRect.top };
            if (!Native.ClientToScreen(info.caret, ref p)) return Rectangle.Empty;
            return new Rectangle(p.x, p.y, 1, info.caretRect.bottom - info.caretRect.top);
        }

        static Rectangle FromAccessibility(IntPtr window)
        {
            IntPtr focus = Info().focus;
            var iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
            object o;
            if (AccessibleObjectFromWindow(focus == IntPtr.Zero ? window : focus, 0xFFFFFFF8, ref iid, out o) != 0) return Rectangle.Empty;   // OBJID_CARET
            int x, y, width, height;
            ((IAccessible)o).accLocation(out x, out y, out width, out height, 0);
            return height < 5 ? Rectangle.Empty : new Rectangle(x, y, 1, height);
        }

        static Rectangle FromSelection(IntPtr window)
        {
            // Στον Firefox αυτή η ερώτηση αργεί και θα καθυστερούσε τον έλεγχο για πεδίο κωδικού.
            if (Native.ClassName(window) == "MozillaWindowClass") return Rectangle.Empty;
            object pattern;
            if (!AutomationElement.FocusedElement.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return Rectangle.Empty;
            TextPatternRange[] ranges = ((TextPattern)pattern).GetSelection();
            if (ranges.Length == 0) return Rectangle.Empty;
            // Ένας δρομέας χωρίς επιλογή δεν έχει μέγεθος, οπότε μετράει το γράμμα πριν από αυτόν.
            TextPatternRange range = ranges[0].Clone();
            range.MoveEndpointByRange(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End);
            range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1);
            var rects = range.GetBoundingRectangles();
            if (rects.Length == 0) return Rectangle.Empty;
            var r = rects[rects.Length - 1];
            return new Rectangle((int)r.Right, (int)r.Top, 1, (int)r.Height);
        }

        /// <summary>
        /// Αν ο δρομέας μένει άγνωστος: κάτω από ένα μικρό πεδίο. Σε μεγάλο, εκεί που είναι το ποντίκι, γιατί ο
        /// χρήστης έκανε πιθανότατα κλικ όπου γράφει. Αν το ποντίκι είναι αλλού, στην αρχή του πεδίου.
        /// </summary>
        static Rectangle FromField(IntPtr window)
        {
            IntPtr focus = Info().focus;
            var iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
            object o;
            if (AccessibleObjectFromWindow(focus == IntPtr.Zero ? window : focus, 0xFFFFFFFC, ref iid, out o) != 0) return Rectangle.Empty;   // OBJID_CLIENT
            var item = (IAccessible)o;
            object child = 0;
            for (int depth = 0; depth < 30; depth++)
            {
                object inner = item.accFocus;
                if (inner is int) child = inner;
                if (!(inner is IAccessible)) break;
                item = (IAccessible)inner;
            }
            int x, y, width, height;
            item.accLocation(out x, out y, out width, out height, child);
            var field = new Rectangle(x, y, width, height);
            if (width <= 0 || height <= 0) return Rectangle.Empty;
            if (field.Height <= 200) return new Rectangle(field.Left, field.Top, 1, field.Height);
            Point mouse = System.Windows.Forms.Cursor.Position;
            return field.Contains(mouse) ? new Rectangle(mouse.X, mouse.Y, 1, 20) : new Rectangle(field.Left, field.Top, 1, 20);
        }
    }
}
