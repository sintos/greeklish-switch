using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace GreeklishSwitch
{
    /// <summary>Πώς φαίνεται η μικρή ένδειξη. Τα χρώματα είναι αριθμοί 0xRRGGBB.</summary>
    public class IndicatorStyle
    {
        public static readonly string[] Sizes = { "Small", "Normal", "Large" };
        public const int DefaultGreek = 0x005FB8, DefaultEnglish = 0xB4430A, DefaultAccent = 0x2E7D32;

        public string Size = "Normal";
        public double Seconds = 2;
        public int Greek = DefaultGreek, English = DefaultEnglish, Accent = DefaultAccent;

        public static string Hex(int color) { return "#" + color.ToString("X6", CultureInfo.InvariantCulture); }

        /// <summary>Το χρώμα από κείμενο όπως «#005FB8», ή το προκαθορισμένο αν το κείμενο δεν είναι έγκυρο.</summary>
        public static int Color(string text, int otherwise)
        {
            int n;
            return text != null && text.Length == 7 && text[0] == '#'
                && int.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n) ? n : otherwise;
        }

        /// <summary>True όταν πάνω σε αυτό το χρώμα διαβάζονται καλύτερα μαύρα γράμματα.</summary>
        public static bool IsLight(int color)
        {
            return 299 * (color >> 16) + 587 * ((color >> 8) & 255) + 114 * (color & 255) > 150000;
        }
    }

    /// <summary>Οι γενικές επιλογές. Δεν τροποποιείται αφού δοθεί στις ρυθμίσεις: κάθε αλλαγή φτιάχνει νέο αντικείμενο.</summary>
    public class Options
    {
        /// <summary>Αν προστίθενται τόνοι και σε όσα γράφονται ήδη στα ελληνικά.</summary>
        public bool AddAccents;
        /// <summary>Αν αφαιρούνται οι τόνοι από ελληνικές λέξεις γραμμένες με κεφαλαία.</summary>
        public bool PlainCapitals = true;
        /// <summary>Αν φαίνεται για λίγο στην οθόνη η νέα γλώσσα.</summary>
        public bool ShowIndicator = true;
        public Shortcut Shortcut = Shortcut.Default, AccentShortcut = Shortcut.DefaultAccent;
        public IndicatorStyle Style = new IndicatorStyle();

        public Options Copy() { return (Options)MemberwiseClone(); }
    }

    /// <summary>Οι λέξεις του χρήστη σε μορφή JSON, για το settings.json και για μεταφορά σε άλλον υπολογιστή.</summary>
    public static class WordFile
    {
        class Data
        {
            public Dictionary<string, string> GreekToEnglish { get; set; }
            public Dictionary<string, string> EnglishToGreek { get; set; }
        }

        public static string Write(WordRules greek, WordRules english)
        {
            var sb = new StringBuilder("{\r\n");
            AppendWords(sb, greek, english);
            return sb.Append("}\r\n").ToString();
        }

        /// <summary>Επιστρέφει null, ή τον λόγο που δεν διαβάζεται. Οι μη έγκυρες λέξεις παραλείπονται και μετριούνται.</summary>
        public static string Read(string text, out WordRules greek, out WordRules english, out int skipped)
        {
            greek = new WordRules(Lang.El);
            english = new WordRules(Lang.En);
            skipped = 0;
            Data d;
            try { d = new JavaScriptSerializer().Deserialize<Data>(text); }
            catch (Exception) { d = null; }
            if (d == null || (d.GreekToEnglish == null && d.EnglishToGreek == null)) return "Το αρχείο δεν έχει λέξεις του GreeklishSwitch.";
            foreach (var p in d.GreekToEnglish ?? new Dictionary<string, string>()) if (greek.Add(p.Key, p.Value) != null) skipped++;
            foreach (var p in d.EnglishToGreek ?? new Dictionary<string, string>()) if (english.Add(p.Key, p.Value) != null) skipped++;
            return null;
        }

        internal static void AppendWords(StringBuilder sb, WordRules greek, WordRules english)
        {
            var js = new JavaScriptSerializer();
            foreach (WordRules r in new[] { greek, english })
            {
                var lines = new List<string>();
                foreach (var p in r.All) lines.Add(js.Serialize(p.Key) + ": " + js.Serialize(p.Value));
                Append(sb, r == greek ? "GreekToEnglish" : "EnglishToGreek", '{', '}', lines);
                sb.Append(r == greek ? ",\r\n" : "\r\n");
            }
        }

        internal static void Append(StringBuilder sb, string name, char open, char close, List<string> lines)
        {
            sb.Append("  \"" + name + "\": " + open);
            for (int i = 0; i < lines.Count; i++) sb.Append(i == 0 ? "\r\n    " : ",\r\n    ").Append(lines[i]);
            sb.Append(lines.Count == 0 ? "" : "\r\n  ").Append(close);
        }
    }
}
