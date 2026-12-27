using System;
using System.Collections.Generic;
using System.Linq;

namespace GreeklishSwitch
{
    /// <summary>Όσα γράφτηκαν ανάμεσα σε δύο κενά.</summary>
    public class Token
    {
        public readonly List<Key> Keys = new List<Key>();
        public Lang Lang;
        /// <summary>Γράφτηκε αμέσως μετά από κλικ ή μετακίνηση του δρομέα, άρα μπορεί να είναι μέρος άλλης λέξης.</summary>
        public bool Uncertain;
        /// <summary>Δεν ξέρουμε πια ακριβώς τι υπάρχει στην οθόνη: δεν την αγγίζουμε ποτέ.</summary>
        public bool Poisoned;
        /// <summary>Το κείμενο στην οθόνη, όταν μια χειροκίνητη μετατροπή το έκανε να διαφέρει από τα πλήκτρα.</summary>
        public string Shown;

        public string Text { get { return Shown ?? LayoutMap.Render(Keys, Lang); } }
    }

    public class Correction
    {
        public string Original;     // τι υπάρχει τώρα στην οθόνη
        public string Replacement;  // τι θα έπρεπε να υπάρχει
        public string Word;         // η λέξη που την προκάλεσε (με αναίρεση μπαίνει στις εξαιρέσεις)
        public Lang To;
        public bool FromRule;       // λέξη του ίδιου του χρήστη, οπότε η αναίρεση δεν πρέπει να την αλλάξει
    }

    /// <summary>Αποφασίζει αν οι λέξεις γράφτηκαν με λάθος διάταξη. Δεν εξαρτάται από τα Windows.</summary>
    public class Decider
    {
        enum Verdict { None, Keep, Switch, Ambiguous }

        const string Before = "([{\"'";
        const string After = ".,!?)]}\"';:";
        const int MaxPending = 4;

        readonly IDictionaryCheck dict;
        readonly Func<string, Lang, string> findRule;

        // Αμφίβολες λέξεις που περιμένουν την επόμενη για να ξεκαθαρίσουν.
        readonly List<KeyValuePair<string, string>> pending = new List<KeyValuePair<string, string>>();
        // True μόλις μια λέξη επιβεβαιώσει ότι η τρέχουσα διάταξη είναι η σωστή.
        bool established;
        Lang lang;

        public Decider(IDictionaryCheck dict, Func<string, Lang, string> findRule)
        {
            this.dict = dict;
            this.findRule = findRule;
        }

        public void Reset() { pending.Clear(); established = false; }
        public void ClearPending() { pending.Clear(); }

        public static string Core(string text)
        {
            if (text == null) return null;
            int a = 0, b = text.Length;
            while (a < b && Before.IndexOf(text[a]) >= 0) a++;
            while (b > a && After.IndexOf(text[b - 1]) >= 0) b--;
            if (a == b) return null;
            string core = text.Substring(a, b - a);
            foreach (char c in core) if (!char.IsLetter(c) && c != '\'') return null;
            return core;
        }

        /// <summary>Καλείται όταν τελειώσει μια λέξη. Επιστρέφει null όταν δεν πρέπει να αλλάξει τίποτα.</summary>
        public Correction Commit(Token t)
        {
            if (t.Lang != lang) { Reset(); lang = t.Lang; }

            string current = t.Text, replacement;
            bool fromRule;
            Verdict v = Judge(t, current, out replacement, out fromRule);
            Correction result = null;

            if (v == Verdict.Switch)
            {
                pending.Add(new KeyValuePair<string, string>(current, replacement));
                result = new Correction
                {
                    Original = string.Join(" ", pending.Select(p => p.Key)),
                    Replacement = string.Join(" ", pending.Select(p => p.Value)),
                    Word = Core(current) ?? current,
                    To = LayoutMap.Other(t.Lang),
                    FromRule = fromRule
                };
                pending.Clear();
                lang = result.To;
                established = true;
            }
            else if (v == Verdict.Ambiguous && !established)
            {
                if (pending.Count == MaxPending) pending.Clear();
                pending.Add(new KeyValuePair<string, string>(current, replacement));
            }
            else
            {
                pending.Clear();
                if (v == Verdict.Keep) established = true;
            }

            // Μια νέα πρόταση μπορεί κάλλιστα να είναι στην άλλη γλώσσα.
            if (current != null && current.Length > 0 && ".!?".IndexOf(current[current.Length - 1]) >= 0)
                established = false;
            return result;
        }

        /// <summary>Χειροκίνητη μετατροπή: δίνει πάντα την άλλη ανάγνωση, με τόνο αν είναι γνωστός.</summary>
        public Correction Force(Token t)
        {
            string current = t.Text;
            Lang to = LayoutMap.Other(t.Lang);
            string other = LayoutMap.Render(t.Keys, to);
            if (current == null || other == null) return null;
            string rule = ApplyRule(t);
            return new Correction
            {
                Original = current,
                Replacement = !string.IsNullOrEmpty(rule) ? rule : FixTarget(other, to) ?? other,
                Word = Core(current) ?? current,
                To = to
            };
        }

        /// <summary>
        /// Όλο το κείμενο αφού εφαρμοστεί η λέξη που όρισε ο χρήστης για αυτά τα πλήκτρα:
        /// null αν δεν υπάρχει, κενό αν η λέξη πρέπει να μείνει όπως είναι.
        /// </summary>
        string ApplyRule(Token t)
        {
            string keys = new string(t.Keys.Select(k => char.ToLowerInvariant(k.C)).ToArray());
            int a = 0, b = keys.Length;
            while (a < b && Before.IndexOf(keys[a]) >= 0) a++;
            while (b > a && After.IndexOf(keys[b - 1]) >= 0) b--;
            string word = keys.Substring(a, b - a), after = keys.Substring(b);
            string found = findRule(word, t.Lang);
            // Στην ελληνική διάταξη το ερωτηματικό είναι στο Q.
            if (found == null && t.Lang == Lang.En && word.Length > 1 && word[word.Length - 1] == 'q')
            {
                found = findRule(word.Substring(0, word.Length - 1), t.Lang);
                after = ";" + after;
            }
            if (string.IsNullOrEmpty(found)) return found;
            if (char.IsUpper(t.Keys[a].C)) found = Capital(found);
            return keys.Substring(0, a) + found + after;
        }

        Verdict Judge(Token t, string current, out string replacement, out bool fromRule)
        {
            replacement = null;
            fromRule = false;
            if (current == null) return Verdict.None;

            // Ακρωνύμια και ονόματα όπως iPhone: κάποιο κεφαλαίο μετά το πρώτο γράμμα.
            var letters = t.Keys.Where(k => char.IsLetter(k.C)).ToList();
            if (letters.Skip(1).Any(k => char.IsUpper(k.C))) return Verdict.None;

            string core = Core(current);
            string rule = ApplyRule(t);
            if (rule == "") return Verdict.None;
            if (rule != null) { replacement = rule; fromRule = true; return Verdict.Switch; }

            Lang to = LayoutMap.Other(t.Lang);
            bool valid = core != null && IsPlausible(core, t.Lang);
            replacement = FixTarget(LayoutMap.Render(t.Keys, to), to);

            if (replacement == null) return valid ? Verdict.Keep : Verdict.None;
            if (valid) return Verdict.Ambiguous;
            if (t.Uncertain && letters.Count < 4) return Verdict.Ambiguous;
            return Verdict.Switch;
        }

        /// <summary>Το κείμενο με τονισμένη τη λέξη του, ή null όταν δεν περιέχει γνωστή λέξη.</summary>
        string FixTarget(string text, Lang l)
        {
            string core = Core(text);
            if (core == null) return null;
            string word = FindWord(core, l);
            if (word == null) return null;
            int at = text.IndexOf(core, StringComparison.Ordinal);
            return text.Substring(0, at) + word + text.Substring(at + core.Length);
        }

        static int LetterCount(string s) { return s.Count(char.IsLetter); }

        static string Capital(string s) { return char.ToUpperInvariant(s[0]) + s.Substring(1); }

        /// <summary>Αυστηρός έλεγχος: είναι σίγουρα λέξη; Χρησιμοποιείται πριν αλλάξει όσα έγραψε ο χρήστης.</summary>
        string FindWord(string core, Lang l)
        {
            string lower = core.ToLowerInvariant();
            bool capital = char.IsUpper(core[0]);
            int n = LetterCount(core);
            string found;

            if (n <= 3)
                found = l == Lang.En ? (CommonWords.IsEnglish(lower) ? lower : null) : CommonWords.FindGreek(lower);
            else if (l == Lang.En)
                found = InDictionary(lower, l, n >= 5) ? lower : null;
            else
                found = FindGreek(lower, n >= 5);

            return found == null ? null : (capital ? Capital(found) : found);
        }

        /// <summary>Επιεικής έλεγχος: μπορεί να το εννοούσε ο χρήστης; Χρησιμοποιείται για να μείνει το κείμενο ως έχει.</summary>
        bool IsPlausible(string core, Lang l)
        {
            string lower = core.ToLowerInvariant();
            int n = LetterCount(core);
            bool common = l == Lang.En ? CommonWords.IsEnglish(lower)
                                       : CommonWords.FindGreek(LayoutMap.StripAccents(lower)) != null;
            if (common) return true;
            if (n <= 2) return false;
            if (l == Lang.En) return InDictionary(lower, l, n > 3 || char.IsUpper(core[0]));
            return InDictionary(lower, l, true) || FindGreek(LayoutMap.StripAccents(lower), true) != null;
        }

        bool InDictionary(string lower, Lang l, bool names)
        {
            return dict.IsWord(lower, l) || (names && dict.IsWord(Capital(lower), l));
        }

        string FindGreek(string lower, bool names)
        {
            if (LayoutMap.StripAccents(lower) != lower) return InDictionary(lower, Lang.El, names) ? lower : null;

            string preferred = CommonWords.PreferredAccent(lower);
            if (preferred != null) return preferred;

            // Οι μονοσύλλαβες λέξεις δεν παίρνουν τόνο. Το λεξικό δέχεται και κάποιες μεγαλύτερες
            // χωρίς τόνο («δρομος»), οπότε σε αυτές αναζητείται πρώτα η τονισμένη μορφή.
            bool exact = dict.IsWord(lower, Lang.El);
            if (exact && VowelGroups(lower) < 2) return lower;

            return Accented(lower, false)
                ?? (exact ? lower : null)
                ?? (names ? Accented(lower, true) ?? (dict.IsWord(Capital(lower), Lang.El) ? lower : null) : null);
        }

        static int VowelGroups(string s)
        {
            int groups = 0;
            bool inside = false;
            foreach (char c in s)
            {
                bool vowel = "αεηιουω".IndexOf(c) >= 0;
                if (vowel && !inside) groups++;
                inside = vowel;
            }
            return groups;
        }

        /// <summary>Η μοναδική τονισμένη μορφή στο λεξικό, το κείμενο όπως γράφτηκε αν υπάρχουν πολλές, ή null.</summary>
        string Accented(string lower, bool asName)
        {
            string only = null;
            int count = 0;
            for (int i = 0; i < lower.Length; i++)
            {
                char accented = LayoutMap.Combine('΄', lower[i]);
                if (accented == '\0') continue;
                string candidate = lower.Substring(0, i) + accented + lower.Substring(i + 1);
                if (dict.IsWord(asName ? Capital(candidate) : candidate, Lang.El)) { only = candidate; count++; }
            }
            return count == 0 ? null : count == 1 ? only : lower;
        }
    }
}