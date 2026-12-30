using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace GreeklishSwitch
{
    static class DeciderTests
    {
        static int failed, passed;
        static SpellChecker dict;

        static void Check(string name, string expected, string actual)
        {
            if (expected == actual) { passed++; return; }
            failed++;
            Console.WriteLine("FAIL " + name + "\n   expected: " + expected + "\n   actual:   " + actual);
        }

        /// <summary>Πληκτρολογεί με πλήκτρα διάταξης ΗΠΑ σε μια διάταξη και επιστρέφει τι βγαίνει στην οθόνη.</summary>
        static string Type(string keys, Lang lang, bool uncertain, params string[] rules)
        {
            // κανόνες: κείμενο, αποτέλεσμα, κείμενο, αποτέλεσμα...
            var own = new WordRules(lang);
            for (int i = 0; i < rules.Length; i += 2) Check("rule " + rules[i], null, own.Add(rules[i], rules[i + 1]));
            var d = new Decider(dict, (k, l) => l == own.From ? own.Find(k) : null, () => accents, () => capitals);
            var screen = new StringBuilder();
            foreach (string word in keys.Split(' '))
            {
                var t = new Token { Lang = lang, Uncertain = uncertain };
                uncertain = false;
                foreach (char c in word) t.Keys.Add(new Key(c, char.IsUpper(c) || ":\"!?()".IndexOf(c) >= 0));
                screen.Append(t.Text);
                var fix = d.Commit(t);
                if (fix != null)
                {
                    if (!screen.ToString().EndsWith(fix.Original, StringComparison.Ordinal))
                        return "MISMATCH " + screen + " / " + fix.Original;
                    screen.Length -= fix.Original.Length;
                    screen.Append(fix.Replacement);
                    lang = fix.To;
                }
                screen.Append(' ');
            }
            return screen.ToString().TrimEnd(' ');
        }

        static string Shown(Correction c) { return c == null ? null : c.Replacement; }

        /// <summary>Τι δείχνει η συντόμευση τόνου σε κάθε πάτημα.</summary>
        static void Cycle(string word, string expected)
        {
            var d = new Decider(dict, (k, l) => null);
            var t = new Token(LayoutMap.KeysOf(word, Lang.El)) { Lang = Lang.El };
            var seen = new List<string>();
            foreach (string x in (expected ?? "-").Split(' '))
            {
                Correction c = d.NextAccent(t);
                if (c == null) { Check("cycle " + word, expected, null); return; }
                Check("cycle " + word + ", original", t.Text, c.Original);
                seen.Add(t.Shown = c.Replacement);
            }
            Check("cycle " + word, expected, string.Join(" ", seen));
        }

        static void En(string keys, string expected) { Check("[EN] " + keys, expected, Type(keys, Lang.En, false)); }
        /// <summary>Κάθε λέξη μόνη της, ως η πρώτη που γράφτηκε με λάθος διάταξη.</summary>
        static void Each(string keys, string expected)
        {
            var words = new List<string>();
            foreach (string w in keys.Split(' ')) words.Add(Type(w, Lang.En, false));
            Check("[each] " + keys, expected, string.Join(" ", words));
        }
        static void El(string keys, string expected) { Check("[EL] " + keys, expected, Type(keys, Lang.El, false)); }

        /// <summary>Κείμενο γραμμένο με τη σωστή διάταξη δεν πρέπει να αλλάζει ποτέ.</summary>
        static void Same(string keys, Lang lang)
        {
            var plain = new StringBuilder();
            foreach (string word in keys.Split(' '))
            {
                var ks = new List<Key>();
                foreach (char c in word) ks.Add(new Key(c, char.IsUpper(c) || c == ':'));
                plain.Append(LayoutMap.Render(ks, lang)).Append(' ');
            }
            Check("[same " + lang + "] " + keys, plain.ToString().TrimEnd(' '), Type(keys, lang, false));
        }

        static Token TokenOf(string keys, Lang lang)
        {
            var t = new Token { Lang = lang };
            foreach (char c in keys) t.Keys.Add(new Key(c, char.IsUpper(c)));
            return t;
        }

        static string Show(Suggestion s) { return s == null ? null : s.Typed + ">" + s.Result; }

        static void Selected(string text, string expected, Lang expectedTo)
        {
            Lang to;
            string got = new Decider(dict, (k, l) => null).ConvertText(text, out to);
            Check("[selected] " + text, expected, got);
            if (expected != null) Check("[selected, language] " + text, "" + expectedTo, "" + to);
        }

        static bool accents, capitals;
        static void Capitals(string keys, string expected, params string[] rules)
        {
            capitals = true;
            Check("[capitals] " + keys, expected, Type(keys, Lang.El, false, rules));
            capitals = false;
        }

        static void Accents(string keys, string expected)
        {
            accents = true;
            Check("[accents] " + keys, expected, Type(keys, Lang.El, false));
            accents = false;
        }

        /// <summary>
        /// Σωστό κείμενο, γραμμένο χωρίς τόνους: στις λέξεις με δύο τόνους επιτρέπεται ο σωστός ή κανένας, ποτέ ο λάθος.
        /// Το «|» είναι Enter. Επιστρέφει πόσες από αυτές τονίστηκαν.
        /// </summary>
        static void Prose(string text, ref int right, ref int open)
        {
            var d = new Decider(dict, (k, l) => null, () => true);
            var want = new List<string>(); var got = new List<string>();
            bool start = true;
            foreach (string part in text.Split(' '))
            {
                bool enter = part.EndsWith("|");
                string word = enter ? part.Substring(0, part.Length - 1) : part;
                var t = new Token(LayoutMap.KeysOf(LayoutMap.StripAccents(word), Lang.El)) { Lang = Lang.El, Start = start };
                want.Add(word); got.Add(t.Text);
                var fix = d.Commit(t, enter);
                if (fix != null)
                {
                    string[] now = fix.Replacement.Split(' ');
                    int at = got.Count - now.Length;
                    Check("prose, on screen: " + text, fix.Original, string.Join(" ", got.GetRange(at, now.Length)));
                    for (int i = 0; i < now.Length; i++) got[at + i] = now[i];
                }
                if (enter) d.Reset();
                start = enter;
            }
            for (int i = 0; i < want.Count; i++)
            {
                string plain = LayoutMap.StripAccents(want[i]), core = Decider.Core(plain);
                if (core == null || !AccentContext.IsKnown(core.ToLowerInvariant())) continue;
                if (got[i] == plain && want[i] != plain) { open++; continue; }
                Check("prose, " + want[i] + " in: " + text, want[i], got[i]);
                right++;
            }
        }

        [DllImport("user32.dll")] static extern IntPtr LoadKeyboardLayout(string id, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder buf, int size, uint flags, IntPtr hkl);
        [DllImport("user32.dll")] static extern uint MapVirtualKeyEx(uint code, uint type, IntPtr hkl);

        /// <summary>Συγκρίνει τον πίνακά μας με την ελληνική διάταξη που είναι εγκατεστημένη στα Windows.</summary>
        static void LayoutMatchesWindows()
        {
            IntPtr hkl = LoadKeyboardLayout("00000408", 0x80);
            var all = new List<Key>();
            foreach (char c in "abcdefghijklmnopqrstuvwxyz") { all.Add(new Key(c, false)); all.Add(new Key(char.ToUpper(c), true)); }
            var deads = new[] { new Key(';', false), new Key(':', true), new Key('W', true) };
            var sequences = new List<Key[]>();
            foreach (Key k in all) if (LayoutMap.DeadKey(k) == '\0')
            {
                sequences.Add(new[] { k });
                foreach (Key d in deads) sequences.Add(new[] { d, k });
            }
            sequences.Add(new[] { new Key('W', false) });   // Caps Lock + w
            sequences.Add(new[] { new Key('Q', false) });   // Caps Lock + q
            foreach (Key[] seq in sequences)
            {
                var got = new StringBuilder();
                foreach (Key k in seq)
                {
                    uint vk = k.C == ';' || k.C == ':' ? 0xBAu : char.ToUpper(k.C);
                    var state = new byte[256];
                    if (k.Shift) state[0x10] = 0x80;
                    if (char.IsUpper(k.C) && !k.Shift) state[0x14] = 1;
                    var buf = new StringBuilder(8);
                    int n = ToUnicodeEx(vk, MapVirtualKeyEx(vk, 0, hkl), state, buf, 8, 0, hkl);
                    if (n > 0) got.Append(buf.ToString().Substring(0, n));
                }
                Check("layout " + seq[0].C + (seq.Length > 1 ? "+" + seq[1].C : ""), got.ToString(), LayoutMap.Render(seq, Lang.El));
            }
        }

        static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            dict = new SpellChecker();
            LayoutMatchesWindows();

            // Αγγλική διάταξη, ενώ εννοούσε ελληνικά
            En("kalhmera", "καλημέρα");
            En("Kalhmera", "Καλημέρα");
            En("kalhm;era", "καλημέρα");
            En("kai eimai", "και είμαι");
            En("kai", "kai");
            En("den jervm;", "den jervm;");
            En("den jervv", "den jervv");
            En("den jerv", "δεν ξέρω");
            En("me lene", "με λένε");
            En("pote", "ποτε");
            En("ti kaneiwq", "τι κανεις;");   // γράφτηκε ήδη στα ελληνικά, με κλειστούς τους τόνους
            Each("spiti, dromow", "σπίτι, δρόμος");
            En("(kalhmera)", "(καλημέρα)");
            En("thn", "την");
            En("gia soy", "για σου");
            En("eruv ayrio", "έρθω αύριο");
            Each(";exv doyleia", "έχω δουλειά");
            En("poly kalhmera", "πολύ καλημέρα");

            Each("h prosfora einai sto grafeio thw promhueiaw", "η προσφορά είναι στο γραφείο της προμήθειας");
            Each("poiow einai o arxhgow", "ποιος είναι ο αρχηγός");
            Each("shmera to brady ua pame ejv", "σήμερα to brady θα πάμε έξω");
            Each("h Auhna kai h Ellada", "η Αθήνα kai η Ελλάδα");
            En("to Pavlo", "to Pavlo");

            // Ελληνική διάταξη, ενώ εννοούσε αγγλικά
            El("hello", "hello");
            El("Hello", "Hello");
            El("world", "world");
            El("World", "World");
            El("What is this", "What is this");
            El("With", "With");
            El("Windows", "Windows");
            El("the", "the");
            El("don't", "don't");
            El("I'm here", "I'm here");
            El("to the office", "to the office");
            El("password", "password");
            El("question", "question");
            El("hello, world!", "hello, world!");

            // Μια ελληνική λέξη πριν από αγγλική, αφού έχουν επιβεβαιωθεί τα ελληνικά
            El("grafv me password", "γραφω με password");
            // Και ξανά πίσω
            El("password kalhmera", "password καλημέρα");

            // Το σωστό κείμενο δεν αλλάζει
            Same("gmail github", Lang.En);
            Same("https://www.example.com/kalhmera user@example.com C:\\spiti\\thn kalhmera2 my_spiti", Lang.En);
            Same("NATO KAI USB iPhone", Lang.En);
            Same("Please send me the updated file before the meeting and let me know if you need anything else.", Lang.En);
            Same("I think we can do it, but it is up to you. Do not forget to call me when you get home.", Lang.En);
            Same("The meta data is in a den near the pan. Set up the app, run the test, fix the bug.", Lang.En);
            Same("Our cat ate the hen; a pit and a tin are on the mat. Ann, Bob, Tom and Maria say hi.", Lang.En);
            Same("Kalhm;era saw, u;a ;huela na rvt;hsv an e;inai ;etoimo to arxe;io gia th syn;anthsh.", Lang.El);
            Same("Den jervm;a", Lang.El);
            Same("den jerv ti na kanv me to spiti moy kai thn oikogeneia moy", Lang.El);
            Same("eimai sto grafeio kai perimenv na mou apanthsoun apo to ypourgeio", Lang.El);
            Same("S;hmera p;hgame sth u;alassa me toyw f;iloyw maw kai f;agame c;aria. Hta v;raia!", Lang.El);
            Same("Ti k;aneiw; E;imai kal;a, ey;xarist;v. Esyq", Lang.El);

            // Αμέσως μετά από κλικ, ένα μικρό κομμάτι μπορεί να ανήκει σε άλλη λέξη
            Check("uncertain short", "thn", Type("thn", Lang.En, true));
            Check("uncertain short, settled", "την καλημέρα", Type("thn kalhmera", Lang.En, true));
            Check("uncertain long", "καλημέρα", Type("kalhmera", Lang.En, true));

            Check("ignored", "kalhmera", Type("kalhmera", Lang.En, false, "kalhmera", ""));

            // Οι λέξεις του χρήστη
            Check("own accent", "πότε θα", Type("pote ua", Lang.En, false, "pote", "πότε"));
            Check("own, question mark", "πότε;", Type("poteq", Lang.En, false, "pote", "πότε"));
            Check("own, punctuation", "(Πότε),", Type("(Pote),", Lang.En, false, "pote", "πότε"));
            Check("own, ambiguous word", "και", Type("kai", Lang.En, false, "kai", "και"));
            Check("own, after English", "hello και", Type("hello kai", Lang.En, false, "kai", "και"));
            Check("own, unknown word", "gmail", Type("gmail", Lang.El, false, "γμαιλ", "gmail"));
            Check("own, own capitals", "GitHub", Type("github", Lang.El, false, "γιτηθβ", "GitHub"));
            Check("own, capital W", "What", Type("What", Lang.El, false, "ςηατ", "what"));
            Check("own, several words", "με εκτίμηση", Type("mek", Lang.En, false, "mek", "με εκτίμηση"));
            Check("own, accent typed", "καλημέρα", Type("kalhm;era", Lang.En, false, "kalhm;era", "καλημέρα"));
            Check("own, only one direction", "kai", Type("kai", Lang.En, false, "xyz", "ξυζ"));
            Check("ignored Greek", "ηελλο", Type("hello", Lang.El, false, "ηελλο", ""));

            // Τι δεν δέχεται το παράθυρο
            var bad = new WordRules(Lang.En);
            Check("refuse empty", "True", (bad.Add("", "και") != null).ToString());
            Check("refuse two words", "True", (bad.Add("kai na", "και να") != null).ToString());
            Check("refuse wrong alphabet left", "True", (bad.Add("και", "και") != null).ToString());
            Check("refuse wrong alphabet right", "True", (bad.Add("kai", "kai") != null).ToString());
            Check("accept", null, bad.Add("kai", "και"));
            Check("refuse duplicate", "True", (bad.Add("KAI", "κι") != null).ToString());

            // Από κείμενο σε πλήκτρα και πίσω
            foreach (string w in new[] { "καλημέρα", "ηελλο", "προϊόν", "ςηατ", "όλος;", "δον'τ" })
                Check("keys " + w, w, LayoutMap.Show(LayoutMap.KeysFor(w, Lang.El), Lang.El));

            // Χειροκίνητη μετατροπή
            var d = new Decider(dict, (k, l) => null);
            var kai = new Token { Lang = Lang.En };
            foreach (char c in "kai") kai.Keys.Add(new Key(c, false));
            Check("force", "και", d.Force(kai).Replacement);

            Check("force, automatic", "True", d.Force(TokenOf("kalhmera", Lang.En)).Automatic.ToString());
            Check("force, not automatic", "False", d.Force(TokenOf("kai", Lang.En)).Automatic.ToString());

            // Επιλεγμένο κείμενο
            Selected("kalhmera, eimai sto grafeio", "καλημέρα, είμαι στο γραφείο", Lang.El);
            Selected("ηελλο ςορλδ, ηος αρε υοθ;", "hello world, how are youq", Lang.En);
            Selected("΅ηατ ισ τηισ?", "What is this?", Lang.En);
            Selected("ΐτη τηε οφφιψε", "With the office", Lang.En);
            Selected("steile moy to office sto info@example.com", "στείλε μου το office στο info@example.com", Lang.El);
            Selected("Kalhmera\r\n\r\n  ti  kaneiw\tkala", "Καλημέρα\r\n\r\n  τι  κάνεις\tκαλά", Lang.El);
            Selected("KALHMERA KAI KALO MHNA", "ΚΑΛΗΜΕΡΑ ΚΑΙ ΚΑΛΟ ΜΗΝΑ", Lang.El);
            Selected("θέλω το σπίτι ηερε", "θέλω το σπίτι here", Lang.En);
            Selected("kai me to", "και με το", Lang.El);
            Selected("den jerv;", "δεν ξέρω;", Lang.El);
            Selected("12345 --- 6.7", null, Lang.El);
            Selected("https://www.example.com/a", null, Lang.El);

            // Τόνοι σε κείμενο γραμμένο ήδη στα ελληνικά
            Accents("eimai sto spiti kai perimenv", "είμαι στο σπίτι και περιμένω");
            Accents("Kalhmera, ti kaneiw", "Καλημέρα, τι κάνεις");
            Accents("me lene Maria kai menv sthn Auhna", "με λένε Μαρία και μένω στην Αθήνα");
            Accents("o dromow einai kleistow. H polh einai megalh", "ο δρόμος είναι κλειστός. Η πόλη είναι μεγάλη");
            Accents("u;elv na p;av", "θέλω να πάω");
            Accents("pv pote alla ua doyme", "πω ποτε αλλά θα δούμε");
            // Αμφίβολη πρώτη λέξη (mono, tote): παίρνει τον τόνο όταν η επόμενη δείξει ελληνικά
            Accents("mono", "μονο");
            Accents("mono spiti", "μόνο σπίτι");
            Accents("tote mono sto", "τότε μόνο στο");
            Accents("spiti. Mono ayto", "σπίτι. Μόνο αυτό");
            Accents("spiti. mono, eimai", "σπίτι. μόνο, είμαι");
            Accents("mono hello", "mono hello");
            Accents("mono xyzkq spiti", "μονο χυζκ; σπίτι");
            // Μετά από κλικ
            accents = true;
            Check("accents, after click", "είμαι σπίτι", Type("eimai spiti", Lang.El, true));
            Check("accents, after click, ambiguous", "μόνο σπίτι", Type("mono spiti", Lang.El, true));
            Check("accents, after click, short", "εγω είμαι", Type("egv eimai", Lang.El, true));
            Check("accents, after click, excluded", "ειμαι σπίτι", Type("eimai spiti", Lang.El, true, "ειμαι", ""));
            var waiting = new Decider(dict, (k, l) => null, () => true);
            waiting.Commit(TokenOf("mono", Lang.El));
            Check("accents, word to exclude", "μονο", waiting.Commit(TokenOf("sto", Lang.El)).Word);
            accents = false;
            Check("accents off, ambiguous", "μονο σπιτι", Type("mono spiti", Lang.El, false));
            Check("accents off, after click", "ειμαι σπιτι", Type("eimai spiti", Lang.El, true));
            Check("accents off", "ειμαι σπιτι", Type("eimai spiti", Lang.El, false));

            // Τόνος από τις γύρω λέξεις
            Accents("ta alla paidia", "τα άλλα παιδιά");
            Accents("uelv alla den mporv", "θέλω αλλά δεν μπορώ");
            Accents("kalo, alla akribo", "καλό, αλλά ακριβό");
            Accents("den kapnizv pote.", "δεν καπνίζω ποτέ.");
            Accents("den jerv pote hrue", "δεν ξέρω ποτε ήρθε");
            Accents("apo poy eisai", "από πού είσαι");
            Accents("mia fora", "μια φορά");
            Accents("spiti. Pvw eisai", "σπίτι. Πώς είσαι");
            Accents("leei pvw eisai kala", "λέει πως είσαι καλά");
            Accents("ayto to poso", "αυτό το ποσό");
            Accents("poso kanei", "πόσο κάνει");
            En("alla den", "αλλά δεν");
            accents = true; En("uelv alla den", "θέλω αλλά δεν"); accents = false;
            Selected("ta alla den", "τα άλλα δεν", Lang.El);
            Selected("spiti\r\nalla den", "σπίτι\r\nαλλά δεν", Lang.El);
            int right = 0, unsure = 0;
            foreach (string s in new[] {
                "Τα άλλα παιδιά ήρθαν, αλλά εγώ έμεινα σπίτι.", "Θέλω να έρθω αλλά δεν μπορώ.", "Έχω πολλά αλλά δεν φτάνουν.", "Τι άλλα νέα;",
                "Είναι μικρό αλλά και ωραίο.", "Πήρα ψωμί και άλλα πράγματα.", "Μερικά άλλα θα τα δούμε αύριο.", "Θέλω δύο αλλά έχει ένα.",
                "Άλλα λέει και άλλα κάνει.", "Κι άλλα τέτοια.", "Αλλά δεν πειράζει.", "Λίγα αλλά καλά.", "Πες μου κάτι άλλο, αλλά γρήγορα.",
                "Πότε θα έρθεις;", "Δεν ξέρω πότε θα έρθει.", "Δεν έχω πάει ποτέ εκεί.", "Δεν αποφάσισα πότε θα φύγω.", "Δεν θέλω ποτέ να σε χάσω.",
                "Δεν είπε πότε έρχεται.", "Ποτέ δεν το είδα.", "Αν ποτέ έρθεις, πάρε με.", "Μέχρι πότε θα περιμένω;", "Καλύτερα από ποτέ.", "Από πότε;",
                "Δεν μας είπαν ακόμη πότε ανοίγει.", "Μην το ξεχάσεις ποτέ.", "Ποτέ ξανά.", "Πότε να σε πάρω;", "Δεν κάνει ποτέ λάθος.", "Πιο πολύ από ποτέ|",
                "Δεν λέει ποτέ ψέματα.", "Ήρθες ποτέ εδώ;", "Κάθε πότε πας;", "Δεν ήρθε ποτέ|", "Δεν θυμάμαι πότε|", "Πότε πότε έρχεται.",
                "Τι κάνεις σήμερα;", "Δεν ήρθε κανείς.", "Κανείς δεν μίλησε.", "Αν κανείς θέλει, ας έρθει.", "Τι θα κάνεις αύριο;", "Δεν ξέρω αν κάνεις λάθος.",
                "Λέει ότι κανείς δεν πήγε.", "Θέλω να μου κάνεις μια χάρη.", "Ήταν κανείς εκεί;", "Δεν είναι κανείς εδώ.", "Όταν κάνεις διάλειμμα, πάρε με.", "Δεν πειράζει που κάνεις θόρυβο.",
                "Πόσο κάνει;", "Το ποσό είναι μεγάλο.", "Πλήρωσα το ποσό των εκατό ευρώ.", "Πόσο καιρό λείπεις;", "Δεν ξέρω πόσο κοστίζει.", "Το συνολικό ποσό.",
                "Ξέρεις το πόσο πολύ σε αγαπώ.", "Μεγάλο ποσό για μένα.", "Πόσο μάλλον τώρα.",
                "Μία φορά την εβδομάδα.", "Την επόμενη φορά θα έρθω.", "Πήρε φόρα και πήδηξε.", "Κάθε φορά τα ίδια.", "Αυτή τη φορά όχι.",
                "Πώς είσαι;", "Λέει πως είσαι καλός.", "Νομίζω πως θα βρέξει.", "Πού πας;", "Το σπίτι που είναι στη γωνία.", "Ο φίλος που πάει μαζί.", "Από πού είσαι;",
                "Ξέρω πως μπορεί.", "Το σπίτι. Πού θα πάμε;", "Αυτό που να πω.", "Καλά|", "Πού είναι το γραφείο;|", "Η μέρα που θα φύγω.", "Ο λόγος που σε πήρα.",
                "Πρέπει να πας από εκεί που είναι ανοιχτά." }) Prose(s, ref right, ref unsure);
            Console.WriteLine("prose: " + right + " right, " + unsure + " left without accent");

            // Λέξεις που μαθαίνει
            var learner = new Learner();
            Check("learn 1", null, Show(learner.Converted(d.Force(TokenOf("kai", Lang.En)))));
            Check("learn 2", "kai>και", Show(learner.Converted(d.Force(TokenOf("Kai,", Lang.En)))));
            Check("learn 3", null, Show(learner.Converted(d.Force(TokenOf("kai", Lang.En)))));
            Check("learn, automatic", null, Show(learner.Converted(d.Force(TokenOf("kalhmera", Lang.En)))) ?? Show(learner.Converted(d.Force(TokenOf("kalhmera", Lang.En)))));
            var back = d.Force(TokenOf("meta", Lang.En));
            learner.Converted(back); learner.TakenBack(back);
            Check("learn, taken back", null, Show(learner.Converted(back)));
            Check("learn, then again", "meta>" + back.Replacement, Show(learner.Converted(back)));

            // Αλλαγή τόνου με τη συντόμευση
            Cycle("ποτε", "πότε ποτέ ποτε πότε");
            Cycle("ποτέ,", "ποτε, πότε,");
            Cycle("Αλλα", "Άλλα Αλλά Αλλα");
            Cycle("πως", "πώς πως");
            Cycle("ή", "η ή");
            Cycle("σπίτι", "σπιτι σπίτι");
            Cycle("ξζξζ", null);
            Cycle("και", null);
            Check("cycle, English word", null, Shown(d.NextAccent(TokenOf("hello", Lang.En))));

            // Κεφαλαία χωρίς τόνο
            Capitals("KALHM;ERA SE ;OLOYS", "ΚΑΛΗΜΕΡΑ ΣΕ ΟΛΟΥΣ");
            Capitals("(;ELA), ;OXI! ;ATOMA-;ORIA ;O,TI", "(ΕΛΑ), ΟΧΙ! ΑΤΟΜΑ-ΟΡΙΑ Ο,ΤΙ");
            Capitals("NAI ;H ;OXI ;H/KAI ;A", "ΝΑΙ Ή ΟΧΙ Ή/ΚΑΙ Ά");
            Capitals("ROL;OI TS;AI M;AIOS ;AYLOS", "ΡΟΛΟΪ ΤΣΑΪ ΜΑΪΟΣ ΑΫΛΟΣ");
            Capitals("E;INAI ;EINAI TO;YS A;YRIO", "ΕΙΝΑΙ ΕΙΝΑΙ ΤΟΥΣ ΑΥΡΙΟ");
            Capitals("DR;OMOw TOYw", "ΔΡΟΜΟΣ ΤΟΥς");
            Capitals("PRO:IST;AMENOS MA:IOY", "ΠΡΟΪΣΤΑΜΕΝΟΣ ΜΑΪΟΥ");
            Capitals("kalhm;era ;Anna ;Ela sp;iti k;AN", "καλημέρα Άννα Έλα σπίτι κΆΝ");
            Capitals(";ARURO5 ;A_B KALHMERA", "ΆΡΘΡΟ5 Ά_Β ΚΑΛΗΜΕΡΑ");
            Capitals("SP;ITI ;OXI", "ΣΠΊΤΙ ΟΧΙ", "σπίτι", "");
            El("KALHM;ERA", "ΚΑΛΗΜΈΡΑ");
            var caps = new Decider(dict, (k, l) => null, null, () => true);
            var upper = TokenOf("RO", Lang.El); upper.Keys.Add(new Key('W', true)); upper.Keys.Add(new Key('I', false));
            Check("capitals, two accents key", "ΡΟΪ", Shown(caps.Commit(upper)));
            Lang capsTo;
            Check("capitals, selected", "ΚΑΛΗΜΕΡΑ καλημέρα", caps.ConvertText("KALHM;ERA kalhm;era", out capsTo));

            // Αναίρεση: η λέξη εξαιρείται στη δεύτερη φορά
            Check("undo 1", "False", "" + learner.Undone("spiti", Lang.En));
            Check("undo, other word", "False", "" + learner.Undone("dromos", Lang.En));
            Check("undo 2", "True", "" + learner.Undone("Spiti", Lang.En));
            Check("undo, starts again", "False", "" + learner.Undone("spiti", Lang.En));

            // Εξαγωγή και εισαγωγή λέξεων
            var outEl = new WordRules(Lang.El); var outEn = new WordRules(Lang.En);
            outEl.Add("γιτηθβ", "GitHub"); outEn.Add("kai", "και"); outEn.Add("na", ""); outEn.Add("i\"m", "");
            WordRules inEl, inEn; int skipped;
            Check("import", null, WordFile.Read(WordFile.Write(outEl, outEn), out inEl, out inEn, out skipped));
            Check("import, same words", WordFile.Write(outEl, outEn), WordFile.Write(inEl, inEn));
            Check("import, none skipped", "0", "" + skipped);
            Check("import, whole settings file", null, WordFile.Read("{\"AddAccents\":true,\"EnglishToGreek\":{\"kai\":\"και\",\"δεν\":\"x\",\"a b\":\"\"}}", out inEl, out inEn, out skipped));
            Check("import, wrong words are skipped", "2", "" + skipped);
            foreach (string broken in new[] { "", "text", "[1]", "{\"a\":1}", "{\"EnglishToGreek\":" })
                Check("import refused " + broken, "True", "" + (WordFile.Read(broken, out inEl, out inEn, out skipped) != null));

            // Χρώματα ένδειξης
            Check("color", "#0A0B0C", IndicatorStyle.Hex(IndicatorStyle.Color("#0a0b0c", 1)));
            foreach (string color in new[] { null, "", "red", "#12345", "#12345G", "#1234567" })
                Check("color refused " + color, "7", "" + IndicatorStyle.Color(color, 7));

            // Συντομεύσεις
            foreach (string s in new[] { "Ctrl+Alt+Space", "Ctrl+Shift+K", "F9", "Pause", "Ctrl+Alt+Shift+F12", "Ctrl+Shift+1" })
                Check("shortcut " + s, s, "" + Shortcut.Parse(s));
            foreach (string s in new[] { "", "Space", "A", "Alt+Q", "Ctrl+C", "Shift+A", "Ctrl+Alt+Tab", "Ctrl+Shift+A+B", "F99", "Ctrl+Alt" })
                Check("shortcut refused " + s, "", "" + Shortcut.Parse(s));

            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) Type("oikogeneiaka", Lang.En, false);
            Console.WriteLine("long word: " + sw.ElapsedMilliseconds / 20.0 + " ms");
            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }
}
