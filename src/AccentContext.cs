using System;
using System.Collections.Generic;

namespace GreeklishSwitch
{
    /// <summary>
    /// Διαλέγει τον τόνο σε λέξεις που έχουν δύο («άλλα» και «αλλά») από τις λέξεις γύρω τους.
    /// Λίγοι κανόνες, μόνο για περιπτώσεις που είναι σχεδόν πάντα ίδιες. Σε όλες τις άλλες η λέξη μένει άτονη.
    /// </summary>
    public static class AccentContext
    {
        static HashSet<string> Set(string words) { return new HashSet<string>(words.Split(' ')); }

        static readonly HashSet<string>
            Not = Set("δεν δε μην μη"),

            OthersBefore = Set("τα και κι τι"),
            AmountBefore = Set("πολλα λιγα μερικα καποια δυο τρια τεσσερα πεντε ολα αυτα εκεινα διαφορα αρκετα τοσα οσα"),
            ButAfter = Set("δεν δε μην μη θα να ας οχι ο το την τον και αν οταν επειδη ισως δυστυχως ευτυχως επισης πρεπει τωρα εγω εσυ παντως οπως μονο"),

            WhenBefore = Set("καθε μεχρι ως"),
            NeverBefore = Set("αν οσο παρα"),
            NeverAfter = Set("δεν δε μην μη ξανα πια"),
            WhenStart = Set("ειναι ηταν εχει εχεις εχουμε ερχεσαι ερχεται φευγεις φευγουμε ηρθες ηρθε πας παμε θες θελεις μπορεις μπορουμε γινεται εγινε ξεκιναει ξεκιναμε τελειωνεις ανοιγει κλεινει σε"),

            DoBefore = Set("τι θα να δεν δε μην μη το μου"),
            NobodyAfter = Set("δεν δε μην μη αλλος"),
            NotVerb = Set("οταν γιατι ποσο αυτο αυτα εκεινο οπως παντα τιποτα ποτε καλα σωστα μονο τοσο κατι απλα"),

            SumBefore = Set("συνολικο χρηματικο αρχικο τελικο καθαρο υπολοιπο μεγαλο μικρο"),
            SumAfter = Set("των της του ειναι ηταν που αυτο για"),
            HowMuchAfter = Set("κανει κανουν κοστιζει κοστιζουν πολυ καιρο χρονων χρονο μαλλον μεγαλο μεγαλη μεγαλα συχνα καλα θα"),

            TimeBefore = Set("μια καθε πρωτη δευτερη τριτη τεταρτη αλλη επομενη τελευταια προηγουμενη αυτη τη"),

            HowStart = Set("εισαι ειστε ειναι ηταν παει πας πατε πανε περασες περασε λεγεσαι σε μπορω μπορεις μπορει μπορουμε γινεται λειτουργει δουλευει θα να το τα"),
            WhereStart = Set("εισαι ειστε ειναι ηταν ησουν πας πατε παει παμε μενεις βρισκεσαι βρισκεται μπορω μπορουμε θα να εχεις");

        // Ρήματα που μετά από άρνηση τα ακολουθεί συχνά ερώτηση: «δεν ξέρω πότε», «δεν μας είπε πότε».
        static readonly string[] AskVerbs =
            ("ξερ ηξερ θυμ ειπ πει πες πω πουν λε ελεγ γνωρ γνωσ μαθ εμαθ καταλαβ βρ βλεπ εβλεπ ειδ δει δω αναφερ γραφ γραψ εγραψ ρωτ " +
             "αποφασ ορισ ανακοιν διευκριν προσδιορ καθορ κανονισ κανονιζ συμφων νοιαζ ενδιαφερ φαιν βεβαι σιγουρ σημασ απαντ δηλων " +
             "δηλωσ εξηγ υπολογ κοιτ ενημερ προσεξ προσεχ ξεκαθαρ σκεφτ σκεφτηκ ελεγξ ρωτησ επιβεβαι οτι πως που αν γιατι").Split(' ');

        /// <summary>
        /// Η λέξη words[i] με τον τόνο που της ταιριάζει, ή όπως είναι όταν δεν είναι σίγουρο.
        /// Ένα null στη λίστα χωρίζει προτάσεις. ends: μετά την τελευταία λέξη δεν ακολουθεί άλλη στην ίδια γραμμή.
        /// </summary>
        public static string Apply(IList<string> words, int i, bool begins, bool ends)
        {
            string text = words[i], core = Decider.Core(text);
            if (core == null) return text;
            string word = core.ToLowerInvariant();
            if (LayoutMap.StripAccents(word) != word || !IsKnown(word)) return text;

            int at = text.IndexOf(core, StringComparison.Ordinal);
            string tail = text.Substring(at + core.Length);
            bool last = i == words.Count - 1;
            string previous = at > 0 || i == 0 ? null : words[i - 1];

            // Οι προηγούμενες λέξεις, από την πιο κοντινή, μέχρι την πρώτη στίξη.
            var before = new List<string>();
            for (int j = i - 1; at == 0 && j >= 0 && before.Count < 4; j--)
            {
                string w = words[j], c = w == null ? null : Decider.Core(w);
                if (c == null || !w.EndsWith(c, StringComparison.Ordinal)) break;
                before.Add(Plain(c));
                if (!w.StartsWith(c, StringComparison.Ordinal)) break;
            }
            string next = tail != "" || last || words[i + 1] == null ? null : Decider.Core(words[i + 1]);
            if (next != null && !words[i + 1].StartsWith(next, StringComparison.Ordinal)) next = null;

            string form = Choose(word, before,
                next == null ? "" : Plain(next),
                at == 0 && (i == 0 ? begins : previous == null || ".!?;".IndexOf(previous[previous.Length - 1]) >= 0),
                previous != null && previous[previous.Length - 1] == ',',
                tail != "" || (last && ends) || (!last && words[i + 1] == null),
                tail.StartsWith(";", StringComparison.Ordinal),
                next != null && words[i + 1].EndsWith(next + ";", StringComparison.Ordinal));
            if (form == null) return text;
            if (char.IsUpper(core[0])) form = char.ToUpperInvariant(form[0]) + form.Substring(1);
            return text.Substring(0, at) + form + tail;
        }

        static string Plain(string s) { return LayoutMap.StripAccents(s.ToLowerInvariant()); }

        public static bool IsKnown(string plain)
        {
            switch (plain)
            {
                case "αλλα": case "ποτε": case "κανεις": case "ποσο": case "φορα": case "πως": case "που": return true;
                default: return false;
            }
        }

        /// <param name="start">Είναι σίγουρα η πρώτη λέξη πρότασης.</param>
        /// <param name="comma">Αμέσως πριν υπάρχει κόμμα.</param>
        /// <param name="closed">Μετά τη λέξη υπάρχει στίξη ή τέλος γραμμής.</param>
        /// <param name="asked">Η λέξη έχει ερωτηματικό.</param>
        /// <param name="nextAsked">Η επόμενη λέξη έχει ερωτηματικό.</param>
        static string Choose(string word, List<string> before, string next, bool start, bool comma, bool closed, bool asked, bool nextAsked)
        {
            string p = before.Count > 0 ? before[0] : "";
            switch (word)
            {
                case "αλλα":
                    if (OthersBefore.Contains(p)) return "άλλα";
                    if (comma) return "αλλά";
                    return !AmountBefore.Contains(p) && ButAfter.Contains(next) ? "αλλά" : null;

                case "ποτε":
                    if (WhenBefore.Contains(p)) return "πότε";
                    if (NeverBefore.Contains(p) || NeverAfter.Contains(next)) return "ποτέ";
                    if (next == "θα") return "πότε";
                    int not = before.FindIndex(Not.Contains);
                    if (not >= 0)
                    {
                        bool question = before.GetRange(0, not).Exists(w => Array.Exists(AskVerbs, v => w.StartsWith(v, StringComparison.Ordinal)));
                        return not > 0 && !question && next != "να" && (closed || next != "") ? "ποτέ" : null;
                    }
                    if (next == "να" || (start && (asked || WhenStart.Contains(next)))) return "πότε";
                    return asked && p == "απο" && before.Count == 1 ? "πότε" : null;

                case "κανεις":
                    if (DoBefore.Contains(p) || (p == "πως" && (asked || start))) return "κάνεις";
                    if (NobodyAfter.Contains(next)) return "κανείς";
                    return closed && before.Count > 1 && Not.Contains(before[1]) && p.Length > 3 && !NotVerb.Contains(p) ? "κανείς" : null;

                case "ποσο":
                    if (SumBefore.Contains(p) || (p == "το" && before.Count > 1 && before[1] == "αυτο")) return "ποσό";
                    if (p == "το")
                        return closed || SumAfter.Contains(next) ? "ποσό" : next == "πολυ" || next == "συχνα" || next == "καλα" ? "πόσο" : null;
                    return HowMuchAfter.Contains(next) || (asked && p == "") ? "πόσο" : null;

                case "φορα":
                    return TimeBefore.Contains(p) ? "φορά" : null;

                case "πως":
                    return asked || (nextAsked && HowStart.Contains(next)) || (start && HowStart.Contains(next)) ? "πώς" : null;

                case "που":
                    return asked || p == "απο" || (nextAsked && WhereStart.Contains(next)) || (start && WhereStart.Contains(next)) ? "πού" : null;
            }
            return null;
        }
    }
}
