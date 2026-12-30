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

    /// <summary>Οι επιλογές, οι εξαιρούμενες εφαρμογές και οι λέξεις του χρήστη, στο settings.json δίπλα στο πρόγραμμα.</summary>
    class Settings
    {
        class Data
        {
            public List<string> ExcludedApps { get; set; }
            public Dictionary<string, string> GreekToEnglish { get; set; }
            public Dictionary<string, string> EnglishToGreek { get; set; }
            public bool? AddAccents { get; set; }
            public bool? PlainCapitals { get; set; }
            public bool? ShowIndicator { get; set; }
            public string Shortcut { get; set; }
            public string AccentShortcut { get; set; }
            public string IndicatorSize { get; set; }
            public double? IndicatorSeconds { get; set; }
            public string GreekColor { get; set; }
            public string EnglishColor { get; set; }
            public string AccentColor { get; set; }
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
        volatile Options options = new Options();
        // Δεν τροποποιείται ποτέ αφού αποθηκευτεί εδώ: κάθε αλλαγή αντικαθιστά όλο το αντικείμενο.
        WordRules greek = new WordRules(Lang.El), english = new WordRules(Lang.En);

        public Options Options { get { return options; } }
        /// <summary>True όταν δεν υπήρχε αρχείο ρυθμίσεων, δηλαδή η εφαρμογή ανοίγει για πρώτη φορά.</summary>
        public bool FirstRun { get; private set; }

        /// <summary>Διαβάζει το αρχείο. Αν δεν είναι έγκυρο, κρατά τις τρέχουσες τιμές και επιστρέφει το σφάλμα.</summary>
        public string Load()
        {
            try
            {
                if (!File.Exists(FilePath)) { FirstRun = true; return Save(); }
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
                var normal = new IndicatorStyle();
                options = new Options
                {
                    AddAccents = d.AddAccents ?? false,
                    PlainCapitals = d.PlainCapitals ?? true,
                    ShowIndicator = d.ShowIndicator ?? true,
                    Shortcut = Shortcut.Parse(d.Shortcut) ?? Shortcut.Default,
                    AccentShortcut = Shortcut.Parse(d.AccentShortcut) ?? Shortcut.DefaultAccent,
                    Style = new IndicatorStyle
                    {
                        Size = Array.IndexOf(IndicatorStyle.Sizes, d.IndicatorSize) < 0 ? normal.Size : d.IndicatorSize,
                        Seconds = Math.Max(0.5, Math.Min(10, d.IndicatorSeconds ?? normal.Seconds)),
                        Greek = IndicatorStyle.Color(d.GreekColor, normal.Greek),
                        English = IndicatorStyle.Color(d.EnglishColor, normal.English),
                        Accent = IndicatorStyle.Color(d.AccentColor, normal.Accent)
                    }
                };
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
            Action<string, object> line = (name, value) => sb.Append("  \"" + name + "\": " + js.Serialize(value) + ",\r\n");
            lock (gate)
            {
                Options o = options;
                line("AddAccents", o.AddAccents);
                line("PlainCapitals", o.PlainCapitals);
                line("ShowIndicator", o.ShowIndicator);
                line("IndicatorSize", o.Style.Size);
                line("IndicatorSeconds", o.Style.Seconds);
                line("GreekColor", IndicatorStyle.Hex(o.Style.Greek));
                line("EnglishColor", IndicatorStyle.Hex(o.Style.English));
                line("AccentColor", IndicatorStyle.Hex(o.Style.Accent));
                line("Shortcut", o.Shortcut.ToString());
                line("AccentShortcut", o.AccentShortcut.ToString());
                WordFile.Append(sb, "ExcludedApps", '[', ']', ExcludedApps.ConvertAll(a => js.Serialize(a)));
                sb.Append(",\r\n");
                WordFile.AppendWords(sb, greek, english);
                sb.Append("}\r\n");
                try { File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false)); return null; }
                catch (Exception e) { return e.Message; }
            }
        }

        public bool IsExcluded(string app) { lock (gate) return apps.Contains(app); }

        public WordRules Rules(Lang from) { lock (gate) return from == Lang.El ? greek : english; }

        public string FindRule(string keys, Lang from) { return Rules(from).Find(keys); }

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

        public string SetOptions(Options o) { options = o; return Save(); }

        /// <summary>Όλα όσα δείχνει το παράθυρο ρυθμίσεων, με μία εγγραφή.</summary>
        public string SetAll(Options o, IEnumerable<string> excluded, WordRules newGreek, WordRules newEnglish)
        {
            lock (gate) { apps = Normalize(excluded); greek = newGreek; english = newEnglish; }
            return SetOptions(o);
        }

        public string ToggleApp(string app)
        {
            lock (gate) if (!apps.Remove(app)) apps.Add(app);
            return Save();
        }
    }
}
