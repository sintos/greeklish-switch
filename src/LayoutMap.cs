using System;
using System.Collections.Generic;
using System.Text;

namespace GreeklishSwitch
{
    public enum Lang { En, El }

    /// <summary>Ένα πάτημα πλήκτρου: ο χαρακτήρας που δίνει η διάταξη ΗΠΑ και αν ήταν πατημένο το Shift.</summary>
    public struct Key
    {
        public char C;
        public bool Shift;
        public Key(char c, bool shift) { C = c; Shift = shift; }
    }

    /// <summary>Αποδίδει τα ίδια πλήκτρα στην αγγλική διάταξη ΗΠΑ και στην τυπική ελληνική.</summary>
    public static class LayoutMap
    {
        const string Latin = "abcdefghijklmnoprstuvwxyz";
        const string Greek = "αβψδεφγηιξκλμνοπρστθωςχυζ";
        const string Plain = "αεηιουωΑΕΗΙΟΥΩ";
        const string Tonos = "άέήίόύώΆΈΉΊΌΎΏ";

        public static Lang Other(Lang l) { return l == Lang.En ? Lang.El : Lang.En; }

        /// <summary>Ο τόνος που ξεκινά ένα πλήκτρο στην ελληνική διάταξη, ή '\0' αν δεν είναι νεκρό πλήκτρο.</summary>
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

        /// <summary>Συνδυάζει έναν τόνο με ένα γράμμα. '\0' αν η διάταξη δεν έχει τέτοιο χαρακτήρα.</summary>
        public static char Combine(char dead, char c)
        {
            if (dead == '΄') { int i = Plain.IndexOf(c); return i < 0 ? '\0' : Tonos[i]; }
            if (dead == '¨')
            {
                int i = "ιυΙΥ".IndexOf(c); return i < 0 ? '\0' : "ϊϋΪΫ"[i];
            }
            int j = "ιυ".IndexOf(c); return j < 0 ? '\0' : "ΐΰ"[j];
        }

        /// <summary>Το κείμενο που βγάζουν αυτά τα πλήκτρα στην οθόνη, ή null αν εκκρεμεί ακόμη ένας τόνος.</summary>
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

        /// <summary>
        /// Τα πλήκτρα (πεζά, διάταξη ΗΠΑ) που δίνουν αυτό το κείμενο, ή null αν η διάταξη δεν μπορεί να το γράψει.
        /// </summary>
        public static string KeysFor(string text, Lang lang)
        {
            var sb = new StringBuilder();
            foreach (char typed in text)
            {
                char c = char.ToLowerInvariant(typed);
                if (lang == Lang.En || (c < 128 && !char.IsLetter(c) && c != ';' && c != ':'))
                {
                    if (c <= ' ' || c > '~') return null;
                    sb.Append(c);
                    continue;
                }
                int i;
                if ((i = Greek.IndexOf(c)) >= 0) sb.Append(Latin[i]);
                else if ((i = Tonos.IndexOf(c)) >= 0) sb.Append(';').Append(Latin[Greek.IndexOf(Plain[i])]);
                else if ((i = "ϊϋ".IndexOf(c)) >= 0) sb.Append(':').Append("iy"[i]);
                else if ((i = "ΐΰ".IndexOf(c)) >= 0) sb.Append('w').Append("iy"[i]);
                else if ((i = "΄¨΅;:".IndexOf(c)) >= 0) sb.Append(";:wqq"[i]);
                else return null;
            }
            return sb.ToString();
        }

        /// <summary>Τα πλήκτρα, μαζί με τα κεφαλαία, που δίνουν αυτό το κείμενο, ή null αν η διάταξη δεν μπορεί να το γράψει.</summary>
        public static List<Key> KeysOf(string text, Lang lang)
        {
            var list = new List<Key>();
            foreach (char typed in text)
            {
                char c = typed == '\u2019' ? '\'' : typed;
                string keys = KeysFor(c.ToString(), lang);
                if (keys == null) return null;
                if (lang == Lang.En) { list.Add(new Key(c, char.IsUpper(c) || c == ':')); continue; }
                foreach (char k in keys)
                {
                    // Το ΅ (Shift+W) και η άνω-κάτω τελεία (Shift+Q) θέλουν Shift, το ς και το «;» όχι.
                    bool shift = k == ':' || c == ':' || (k == 'w' && c != 'ς') || (char.IsUpper(c) && char.IsLetter(k));
                    list.Add(new Key(shift ? char.ToUpperInvariant(k) : k, shift));
                }
            }
            return list;
        }

        /// <summary>Τι δείχνουν σε μια διάταξη τα πλήκτρα (πεζά, διάταξη ΗΠΑ).</summary>
        public static string Show(string keys, Lang lang)
        {
            var list = new List<Key>();
            foreach (char c in keys) list.Add(new Key(c, c == ':'));
            return Render(list, lang);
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
