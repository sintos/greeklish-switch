using System;
using System.Collections.Generic;
using System.Text;

namespace GreeklishSwitch
{
    public enum Lang { En, El }

    /// <summary>A physical key press: the character a US layout gives, plus the Shift state.</summary>
    public struct Key
    {
        public char C;
        public bool Shift;
        public Key(char c, bool shift) { C = c; Shift = shift; }
    }

    /// <summary>Renders the same physical keys in the US English and the standard Greek layout.</summary>
    public static class LayoutMap
    {
        const string Latin = "abcdefghijklmnoprstuvwxyz";
        const string Greek = "αβψδεφγηιξκλμνοπρστθωςχυζ";
        const string Plain = "αεηιουωΑΕΗΙΟΥΩ";
        const string Tonos = "άέήίόύώΆΈΉΊΌΎΏ";

        public static Lang Other(Lang l) { return l == Lang.En ? Lang.El : Lang.En; }

        /// <summary>The accent a key starts in the Greek layout, or '\0' if it is not a dead key.</summary>
        public static char DeadKey(Key k)
        {
            if (k.C == ';') return '΄';
            if (k.C == ':') return '¨';
            if ((k.C == 'W' || k.C == 'w') && k.Shift) return '΅';
            return '\0';
        }

        static char GreekChar(Key k)
        {
            if (k.C == 'q') return k.Shift ? ':' : ';';
            if (k.C == 'Q') return k.Shift ? ':' : ';';
            char lower = char.ToLowerInvariant(k.C);
            int i = Latin.IndexOf(lower);
            if (i < 0) return k.C;
            char g = Greek[i];
            return lower == k.C || g == 'ς' ? g : char.ToUpperInvariant(g);
        }

        /// <summary>Combines an accent with a letter; '\0' if the layout has no such character.</summary>
        public static char Combine(char dead, char c)
        {
            if (dead == '΄') { int i = Plain.IndexOf(c); return i < 0 ? '\0' : Tonos[i]; }
            if (dead == '¨')
            {
                int i = "ιυΙΥ".IndexOf(c); return i < 0 ? '\0' : "ϊϋΪΫ"[i];
            }
            int j = "ιυ".IndexOf(c); return j < 0 ? '\0' : "ΐΰ"[j];
        }

        /// <summary>The text these keys put on screen, or null if an accent is still pending.</summary>
        public static string Render(IList<Key> keys, Lang lang)
        {
            var sb = new StringBuilder();
            char dead = '\0';
            foreach (Key k in keys)
            {
                if (lang == Lang.En) { sb.Append(k.C); continue; }
                char d = DeadKey(k);
                if (d != '\0')
                {
                    if (dead != '\0') return null;
                    dead = d;
                    continue;
                }
                char g = GreekChar(k);
                if (dead != '\0')
                {
                    char both = Combine(dead, g);
                    if (both != '\0') sb.Append(both); else sb.Append(dead).Append(g);
                    dead = '\0';
                }
                else sb.Append(g);
            }
            return dead != '\0' ? null : sb.ToString();
        }

        public static string StripAccents(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                int i = Tonos.IndexOf(c);
                if (i >= 0) sb.Append(Plain[i]);
                else if (c == 'ΐ') sb.Append('ϊ');
                else if (c == 'ΰ') sb.Append('ϋ');
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
