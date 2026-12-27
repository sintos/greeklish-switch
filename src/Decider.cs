using System;
using System.Collections.Generic;
using System.Linq;

namespace GreeklishSwitch
{
    /// <summary>Everything typed between two blanks.</summary>
    public class Token
    {
        public readonly List<Key> Keys = new List<Key>();
        public Lang Lang;
        /// <summary>Typed right after a click or cursor move, so it may be part of an existing word.</summary>
        public bool Uncertain;
        /// <summary>We no longer know exactly what is on screen: never touch it.</summary>
        public bool Poisoned;
        /// <summary>On-screen text, when a manual conversion made it differ from the keys.</summary>
        public string Shown;

        public string Text { get { return Shown ?? LayoutMap.Render(Keys, Lang); } }
    }

    public class Correction
    {
        public string Original;     // what is on screen now
        public string Replacement;  // what should be there
        public string Word;         // the word that triggered it (goes to the ignore list on undo)
        public Lang To;
        public bool FromRule;       // the user's own word, so undoing it must not overwrite it
    }

    /// <summary>Decides whether finished words were typed in the wrong layout. No Windows dependencies.</summary>
    public class Decider
    {
        enum Verdict { None, Keep, Switch, Ambiguous }

        const string Before = "([{\"'";
        const string After = ".,!?)]}\"';:";
        const int MaxPending = 4;

        readonly IDictionaryCheck dict;
        readonly Func<string, Lang, string> findRule;

        // Ambiguous words waiting for the next word to settle them.
        readonly List<KeyValuePair<string, string>> pending = new List<KeyValuePair<string, string>>();
        // True once a word has confirmed that the current layout is the intended one.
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

        /// <summary>Call when a word is finished. Returns null when nothing should change.</summary>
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

            // A new sentence may well be in the other language.
            if (current != null && current.Length > 0 && ".!?".IndexOf(current[current.Length - 1]) >= 0)
                established = false;
            return result;
        }

        /// <summary>Manual conversion: always gives the other reading, with an accent if it is known.</summary>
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
        /// The whole text after applying the user's own word for these keys:
        /// null if there is none, empty if the word must stay as it is.
        /// </summary>
        string ApplyRule(Token t)
        {
            string keys = new string(t.Keys.Select(k => char.ToLowerInvariant(k.C)).ToArray());
            int a = 0, b = keys.Length;
            while (a < b && Before.IndexOf(keys[a]) >= 0) a++;
            while (b > a && After.IndexOf(keys[b - 1]) >= 0) b--;
            string word = keys.Substring(a, b - a), after = keys.Substring(b);
            string found = findRule(word, t.Lang);
            // On the Greek layout the question mark is on Q.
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

            // Acronyms and names like iPhone: any capital after the first letter.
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

        /// <summary>The text with its word accented, or null when it holds no known word.</summary>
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

        /// <summary>Strict: is this surely a word? Used before changing what the user typed.</summary>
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

        /// <summary>Lenient: could this be what the user meant? Used to leave text alone.</summary>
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

            // Words of one syllable carry no accent. The dictionary also accepts some longer
            // words without one ("δρομος"), so for those an accented form is looked up first.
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

        /// <summary>The only accented form in the dictionary, the text as typed if there are several, or null.</summary>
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