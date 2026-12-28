using System;
using System.Collections.Generic;

namespace GreeklishSwitch
{
    /// <summary>Η συντόμευση για τη μετατροπή με το χέρι, π.χ. «Ctrl+Alt+Space».</summary>
    public class Shortcut
    {
        public static readonly Shortcut Default = new Shortcut(true, true, false, 0x20);
        /// <summary>Για την αλλαγή τόνου: Ctrl+Alt+T.</summary>
        public static readonly Shortcut DefaultAccent = new Shortcut(true, true, false, 'T');

        static readonly Dictionary<string, int> Named = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "Space", 0x20 }, { "Pause", 0x13 }, { "Insert", 0x2D }, { "Home", 0x24 }, { "End", 0x23 },
            { "PageUp", 0x21 }, { "PageDown", 0x22 }
        };

        public readonly bool Ctrl, Alt, Shift;
        public readonly int Vk;

        public Shortcut(bool ctrl, bool alt, bool shift, int vk) { Ctrl = ctrl; Alt = alt; Shift = shift; Vk = vk; }

        public bool Matches(int vk, bool ctrl, bool alt, bool shift)
        {
            return vk == Vk && ctrl == Ctrl && alt == Alt && shift == Shift;
        }

        /// <summary>Επιστρέφει null, ή τον λόγο που η συντόμευση δεν γίνεται δεκτή.</summary>
        public string Problem()
        {
            if (KeyName(Vk) == null) return "Αυτό το πλήκτρο δεν μπορεί να χρησιμοποιηθεί.";
            if (Alt && !Ctrl) return "Το Alt χρειάζεται και Ctrl, γιατί μόνο του ανοίγει μενού.";
            if (Vk == 0x13 || (Vk >= 0x70 && Vk <= 0x87)) return null;   // Pause, F1-F24
            if (Ctrl && (Alt || Shift)) return null;
            return "Χρειάζεται Ctrl+Alt ή Ctrl+Shift μαζί με ένα πλήκτρο, ή σκέτο F1-F12 ή Pause.";
        }

        static string KeyName(int vk)
        {
            if ((vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9')) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            foreach (var p in Named) if (p.Value == vk) return p.Key;
            return null;
        }

        public override string ToString()
        {
            return (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + KeyName(Vk);
        }

        /// <summary>Null αν το κείμενο δεν είναι έγκυρη συντόμευση.</summary>
        public static Shortcut Parse(string text)
        {
            bool ctrl = false, alt = false, shift = false;
            int vk = 0;
            foreach (string part in (text ?? "").Split('+'))
            {
                string p = part.Trim().ToUpperInvariant();
                int n;
                if (p == "CTRL") ctrl = true;
                else if (p == "ALT") alt = true;
                else if (p == "SHIFT") shift = true;
                else if (vk != 0) return null;
                else if (p.Length == 1) vk = p[0];
                else if (Named.TryGetValue(p, out n)) vk = n;
                else if (p.Length > 1 && p[0] == 'F' && int.TryParse(p.Substring(1), out n) && n >= 1 && n <= 24) vk = 0x6F + n;
                else return null;
            }
            var s = new Shortcut(ctrl, alt, shift, vk);
            return s.Problem() == null ? s : null;
        }
    }
}
