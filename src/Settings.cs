using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace GreeklishSwitch
{
    /// <summary>
    /// Οι λέξεις του χρήστη: τι γράφεται σε μια διάταξη και τι πρέπει να γίνει.
    /// Κενό αποτέλεσμα σημαίνει ότι η λέξη δεν αλλάζει ποτέ.
    /// </summary>
    public class WordRules
    {
        // Η αναζήτηση γίνεται με τα πλήκτρα που πατήθηκαν, οπότε δεν έχει σημασία ποια διάταξη τα δείχνει.
        readonly Dictionary<string, string> results = new Dictionary<string, string>();
        readonly SortedDictionary<string, string> shown = new SortedDictionary<string, string>(StringComparer.CurrentCulture);
        public readonly Lang From;

        public WordRules(Lang from) { From = from; }

        /// <summary>Κείμενο και αποτέλεσμα κάθε κανόνα, αλφαβητικά.</summary>
        public IEnumerable<KeyValuePair<string, string>> All { get { return shown; } }

        /// <summary>Επιστρέφει null, ή τον λόγο που δεν μπορεί να προστεθεί το ζευγάρι.</summary>
        public string Add(string typed, string result)
        {
            typed = (typed ?? "").Trim().ToLowerInvariant();
            result = (result ?? "").Trim();
            string from = From == Lang.En ? "αγγλικά" : "ελληνικά", to = From == Lang.En ? "ελληνικά" : "αγγλικά";
            if (typed == "") return "Λείπει η λέξη στην αριστερή στήλη.";
            if (typed.IndexOf(' ') >= 0) return "Η αριστερή στήλη δέχεται μία λέξη, χωρίς κενά: «" + typed + "».";
            string keys = LayoutMap.KeysFor(typed, From);
            if (keys == null) return "Η λέξη «" + typed + "» πρέπει να είναι γραμμένη στα " + from + ".";
            if (HasLetters(result, From)) return "Το «" + result + "» πρέπει να είναι γραμμένο στα " + to + ".";
            if (results.ContainsKey(keys)) return "Η λέξη «" + typed + "» υπάρχει δύο φορές.";
            results.Add(keys, result);
            shown[typed] = result;
            return null;
        }

        /// <summary>Null όταν δεν υπάρχει κανόνας για αυτά τα πλήκτρα.</summary>
        public string Find(string keys)
        {
            string r;
            return results.TryGetValue(keys, out r) ? r : null;
        }

        public static bool IsGreek(char c) { return (c >= 'Ͱ' && c <= 'Ͽ' && char.IsLetter(c)); }

        static bool HasLetters(string s, Lang l)
        {
            foreach (char c in s)
                if (l == Lang.El ? IsGreek(c) : (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) return true;
            return false;
        }
    }

    /// <summary>Οι εξαιρούμενες εφαρμογές και οι λέξεις του χρήστη, στο settings.json δίπλα στο πρόγραμμα.</summary>
    class Settings
    {
        class Data
        {
            public List<string> ExcludedApps { get; set; }
            public Dictionary<string, string> GreekToEnglish { get; set; }
            public Dictionary<string, string> EnglishToGreek { get; set; }
            public bool? AddAccents { get; set; }
            public bool? ShowIndicator { get; set; }
            public string Shortcut { get; set; }
            public List<string> IgnoredWords { get; set; }   // έως την έκδοση 1.1: λέξεις που δεν αλλάζουν ποτέ
        }

        public static readonly string[] DefaultApps =
        {
            // τερματικά
            "windowsterminal", "openconsole", "conhost", "cmd", "powershell", "pwsh", "mintty", "wezterm-gui", "alacritty", "putty", "kitty",
            // απομακρυσμένες επιφάνειες και εικονικές μηχανές
            "mstsc", "msrdc", "anydesk", "teamviewer", "rustdesk", "vmware", "vmware-view", "vmconnect", "virtualboxvm"
        };

        public static readonly string FilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");

        readonly object gate = new object();
        HashSet<string> apps = new HashSet<string>(DefaultApps);
        volatile bool addAccents, showIndicator = true;
        volatile Shortcut shortcut = Shortcut.Default;
        // Δεν τροποποιείται ποτέ αφού αποθηκευτεί εδώ: κάθε αλλαγή αντικαθιστά όλο το αντικείμενο.
        WordRules greek = new WordRules(Lang.El), english = new WordRules(Lang.En);

        /// <summary>Αν προστίθενται τόνοι και σε όσα γράφονται ήδη στα ελληνικά.</summary>
        public bool AddAccents { get { return addAccents; } }
        /// <summary>Αν φαίνεται για λίγο στην οθόνη η νέα γλώσσα.</summary>
        public bool ShowIndicator { get { return showIndicator; } }
        public Shortcut Shortcut { get { return shortcut; } }

        /// <summary>Διαβάζει το αρχείο. Αν δεν είναι έγκυρο, κρατά τις τρέχουσες τιμές και επιστρέφει το σφάλμα.</summary>
        public string Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return Save();
                var d = new JavaScriptSerializer().Deserialize<Data>(File.ReadAllText(FilePath, Encoding.UTF8));
                if (d == null) return "Το settings.json είναι άδειο.";
                var el = new WordRules(Lang.El);
                var en = new WordRules(Lang.En);
                foreach (var p in d.GreekToEnglish ?? new Dictionary<string, string>()) el.Add(p.Key, p.Value);
                foreach (var p in d.EnglishToGreek ?? new Dictionary<string, string>()) en.Add(p.Key, p.Value);
                foreach (string w in d.IgnoredWords ?? new List<string>()) (LangOf(w) == Lang.El ? el : en).Add(w, "");
                lock (gate)
                {
                    if (d.ExcludedApps != null) apps = Normalize(d.ExcludedApps);
                    greek = el;
                    english = en;
                }
                addAccents = d.AddAccents ?? false;
                showIndicator = d.ShowIndicator ?? true;
                shortcut = Shortcut.Parse(d.Shortcut) ?? Shortcut.Default;
                return d.IgnoredWords != null ? Save() : null;
            }
            catch (Exception e) { return e.Message; }
        }

        static Lang LangOf(string word)
        {
            foreach (char c in word ?? "") if (WordRules.IsGreek(c) || c == '΄' || c == '΅' || c == '¨') return Lang.El;
            return Lang.En;
        }

        static HashSet<string> Normalize(IEnumerable<string> list)
        {
            var set = new HashSet<string>();
            foreach (string s in list)
            {
                string v = AppName(s);
                if (v != "") set.Add(v);
            }
            return set;
        }

        /// <summary>Το όνομα όπως το συγκρίνουμε: πεζά, χωρίς «.exe».</summary>
        public static string AppName(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            return v.EndsWith(".exe") ? v.Substring(0, v.Length - 4) : v;
        }

        string Save()
        {
            var sb = new StringBuilder("{\r\n");
            var js = new JavaScriptSerializer();
            lock (gate)
            {
                var names = new List<string>(apps);
                names.Sort(StringComparer.Ordinal);
                sb.Append("  \"AddAccents\": " + js.Serialize(addAccents) + ",\r\n");
                sb.Append("  \"ShowIndicator\": " + js.Serialize(showIndicator) + ",\r\n");
                sb.Append("  \"Shortcut\": " + js.Serialize(shortcut.ToString()) + ",\r\n");
                Append(sb, "ExcludedApps", '[', ']', names.ConvertAll(a => js.Serialize(a)));
                sb.Append(",\r\n");
                foreach (WordRules r in new[] { greek, english })
                {
                    var lines = new List<string>();
                    foreach (var p in r.All) lines.Add(js.Serialize(p.Key) + ": " + js.Serialize(p.Value));
                    Append(sb, r.From == Lang.El ? "GreekToEnglish" : "EnglishToGreek", '{', '}', lines);
                    sb.Append(r.From == Lang.El ? ",\r\n" : "\r\n}\r\n");
                }
                try { File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false)); return null; }
                catch (Exception e) { return e.Message; }
            }
        }

        static void Append(StringBuilder sb, string name, char open, char close, List<string> lines)
        {
            sb.Append("  \"" + name + "\": " + open);
            for (int i = 0; i < lines.Count; i++) sb.Append(i == 0 ? "\r\n    " : ",\r\n    ").Append(lines[i]);
            sb.Append(lines.Count == 0 ? "" : "\r\n  ").Append(close);
        }

        public bool IsExcluded(string app) { lock (gate) return apps.Contains(app); }

        public WordRules Rules(Lang from) { lock (gate) return from == Lang.El ? greek : english; }

        public string FindRule(string keys, Lang from) { return Rules(from).Find(keys); }

        public string SetRules(WordRules newGreek, WordRules newEnglish)
        {
            lock (gate) { greek = newGreek; english = newEnglish; }
            return Save();
        }

        /// <summary>Να μην αλλάξει ποτέ ξανά αυτή η λέξη (αφού ο χρήστης αναίρεσε τη διόρθωσή της).</summary>
        public string IgnoreWord(string word, Lang from) { return SetWord(word, "", from); }

        /// <summary>Προσθέτει μία λέξη, ή αλλάζει αυτή που υπάρχει. Επιστρέφει null ή το σφάλμα.</summary>
        public string SetWord(string word, string result, Lang from)
        {
            string keys = LayoutMap.KeysFor(word, from), error;
            lock (gate)
            {
                var copy = new WordRules(from);
                foreach (var p in Rules(from).All) if (LayoutMap.KeysFor(p.Key, from) != keys) copy.Add(p.Key, p.Value);
                error = copy.Add(word, result);
                if (error != null) return error;
                if (from == Lang.El) greek = copy; else english = copy;
            }
            return Save();
        }

        public List<string> ExcludedApps
        {
            get { lock (gate) { var l = new List<string>(apps); l.Sort(StringComparer.Ordinal); return l; } }
        }

        public string SetOptions(IEnumerable<string> excluded, bool accents, bool indicator, Shortcut keys)
        {
            lock (gate) apps = Normalize(excluded);
            addAccents = accents;
            showIndicator = indicator;
            shortcut = keys;
            return Save();
        }

        public string ToggleApp(string app)
        {
            lock (gate) if (!apps.Remove(app)) apps.Add(app);
            return Save();
        }
    }
}
