using System;
using System.Collections.Generic;
using System.Linq;

namespace GreeklishSwitch
{
    /// <summary>
    /// Συχνές λέξεις 1-3 γραμμάτων. Ο ορθογράφος των Windows δέχεται πάρα πολλούς
    /// σύντομους συνδυασμούς γραμμάτων, οπότε σε αυτά τα μήκη αποφασίζει η λίστα.
    /// </summary>
    public static class CommonWords
    {
        const string En =
            "a i am an as at be by do go he hi if in is it me my no of oh ok on or so to up us we vs pc tv id ip os uk eu re pm cv hr qa ui " +
            "i'm i'd it's he's he'd we'd " +
            "the and you for are but not all any can had has her him his how its may new now old one our out own say see she " +
            "too two use was way who why yes yet did get got let put run set try ask add age ago air art bad bag bar bed big bit " +
            "box boy bus buy car cat cut day die dog dry due eat end eye far fax few fit fix fly fun gas god guy hey hit hot ice " +
            "ill job joy key kid lab law led leg lie lot low man map men mix mom net nor odd off oil pay pen per pet pie pin pop " +
            "raw red rid row sad sea sex sir sit six sky son sun tax tea ten tie tip top toy van war wet win won web app api pdf " +
            "url usb faq ram cpu gpu css php sql ftp vpn dns ssh git zip doc bug log tab tag bot sms gym pub nil null usa sum max min via";

        const string El =
            "ο η α ε " +
            "το τα τη τι να θα με σε αν ως ας οι κι μη εκ εν " +
            "και του της την τον των τις στο στη στα που πως πώς πού για απ' δεν μην μια μία ένα έως από ότι όχι ναι εγώ εσύ " +
            "μου σου μας σας τρία δύο έξι όσο όλα όλη όλο όλο έχω έξω έχει εδώ εκεί άρα άμα " +
            "αφού πιο πια πάω πας πες δες πάλι γεια γη νέα νέο νέα νέος ώρα " +
            "ενώ ήδη ίσα ίδια ίδιο έτη ποια ποιο δυο δύο ζω ζει λέω λες λέει θες θέλω είπα πει δει βγω μπω πω δω ζωή ώρα " +
            "μέσω άλλο άλλη άλλα μην τους στις στον στην σαν προς πριν όπως ούτε εάν ήτα αυτό " +
            "φως νερό γιος γιο παιδί γάλα οκ κος κα τότε τέσσερα οχτώ αχ ωχ ρε βρε άσε έλα πού";

        // Μεγαλύτερες λέξεις όπου το λεξικό ξέρει δύο τόνους, αλλά ο ένας είναι πολύ συχνότερος.
        const string Preferred =
            "καλό καλός όπου αυτή ύστερα πάρα γράφω γράφει γράφεις δουλειά παιδιά χρόνια βράδυ φίλε γυναίκα μάνα " +
            "μόνο μόνος δίπλα συνέχεια ευρώ προσφορά παραγγελία εκτός ανάμεσα μάτια αθήνα " +
            "εύκολα γρήγορα ίδια μόνη μόνοι φορές στοιχεία συνήθως απλά μήνα δουλειές";

        static readonly Dictionary<string, string> preferred =
            Preferred.Split(' ').ToDictionary(w => LayoutMap.StripAccents(w));

        public static string PreferredAccent(string unaccented)
        {
            string w;
            return preferred.TryGetValue(unaccented, out w) ? w : null;
        }

        static readonly HashSet<string> english = new HashSet<string>(En.Split(' '));
        static readonly Dictionary<string, List<string>> greek = BuildGreek();

        static Dictionary<string, List<string>> BuildGreek()
        {
            var map = new Dictionary<string, List<string>>();
            foreach (string w in El.Split(' '))
            {
                string key = LayoutMap.StripAccents(w);
                List<string> forms;
                if (!map.TryGetValue(key, out forms)) map[key] = forms = new List<string>();
                if (!forms.Contains(w)) forms.Add(w);
            }
            return map;
        }

        public static bool IsEnglish(string lower) { return english.Contains(lower); }

        /// <summary>
        /// Η ελληνική λέξη για κείμενο με πεζά: με τόνο όταν υπάρχει μόνο μία μορφή,
        /// όπως γράφτηκε όταν υπάρχουν πολλές, null όταν η λέξη δεν είναι στη λίστα.
        /// </summary>
        public static string FindGreek(string lower)
        {
            List<string> forms;
            if (!greek.TryGetValue(LayoutMap.StripAccents(lower), out forms)) return null;
            if (forms.Contains(lower)) return lower;
            if (LayoutMap.StripAccents(lower) != lower) return null;
            return forms.Count == 1 ? forms[0] : lower;
        }
    }
}
