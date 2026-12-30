using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>
    /// Παρακολουθεί τα πλήκτρα της λέξης που γράφεται. Όταν τελειώσει, ρωτά τον Decider και,
    /// αν χρειάζεται, κρατά το κενό ή το Enter μέχρι να διορθωθεί το κείμενο.
    /// Κρατά μόνο τις τελευταίες λίγες λέξεις, στη μνήμη.
    /// </summary>
    class KeyboardHook
    {
        class Undo { public string Original, Replacement, Word; public Lang Back; public ushort Separator; public bool FromRule; }

#if TESTBUILD
        const int RenewMs = 100, QuietMs = 100, CheckMs = 20;     // μένει μπροστά από ένα κανονικό αντίγραφο, που έτσι δεν βλέπει πλήκτρα
        static IntPtr Pass(int code, IntPtr w, IntPtr l) { return IntPtr.Zero; }
#else
        const int RenewMs = 60000, QuietMs = 1000, CheckMs = 1000;
        static IntPtr Pass(int code, IntPtr w, IntPtr l) { return Native.CallNextHookEx(IntPtr.Zero, code, w, l); }
#endif
        const int VK_BACK = 0x08, VK_TAB = 0x09, VK_RETURN = 0x0D, VK_CAPITAL = 0x14, VK_SPACE = 0x20;

        /// <summary>Εφαρμογές που συμπληρώνουν όσα γράφονται με επιλεγμένη πρόταση (γραμμή διευθύνσεων, κελιά Excel).</summary>
        static readonly HashSet<string> Suggesting =
            new HashSet<string> { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "excel" };

        /// <summary>Κελιά και γραμμή τύπων του Excel, κείμενο του Word και του Outlook: ποτέ πεδία κωδικού.</summary>
        static readonly HashSet<string> PlainText = new HashSet<string> { "EXCEL7", "EXCEL6", "EXCEL<", "_WwG" };

        /// <summary>Editors που, χωρίς επιλογή, αντιγράφουν ολόκληρη τη γραμμή.</summary>
        static readonly HashSet<string> CopyWholeLine = new HashSet<string>
        {
            "code", "code - insiders", "vscodium", "cursor", "windsurf", "zed", "devenv", "sublime_text", "notepad++",
            "idea64", "pycharm64", "webstorm64", "phpstorm64", "rider64", "clion64", "goland64", "studio64"
        };

        readonly Settings settings;
        readonly FocusGuard guard = new FocusGuard();
        readonly Corrector corrector = new Corrector();
        readonly Native.HookProc keyProc, mouseProc;   // πεδία, για να μην τα αφαιρέσει ο garbage collector
        IntPtr keyHook, mouseHook;

        // Η αναζήτηση στο λεξικό γίνεται σε δικό της thread: οι κλήσεις COM δεν επιτρέπονται πάντα μέσα σε hook.
        readonly AutoResetEvent work = new AutoResetEvent(false);
        volatile Job job;
        class Job { public Func<Decider, object> Run; public object Result; public readonly ManualResetEvent Done = new ManualResetEvent(false); }

        Token token = new Token();
        Token last;            // η προηγούμενη λέξη, αν την ακολούθησε ακριβώς ένα κενό
        Undo undo;
        bool caps, resetDecider;
        bool waited;   // το πλήκτρο που τελειώνει τη λέξη έχει ήδη περιμένει μία φορά την απάντηση για κωδικό
        int lastKeyTime, renewTime, letterTime;
        IntPtr focus;
        uint focusThread;
        readonly uint ownProcess = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        string app = "";

        public volatile bool Paused;
        /// <summary>Η εφαρμογή στην οποία έγραψε τελευταία ο χρήστης.</summary>
        public volatile string LastApp = "";
        public event Action<string> Failed;
        /// <summary>Απάντηση σε κάτι που ζήτησε ο χρήστης με τη συντόμευση.</summary>
        public event Action<string> Notice;
        /// <summary>Ο χρήστης μετατρέπει συχνά αυτή τη λέξη με το χέρι.</summary>
        public event Action<Suggestion> Learned;
        public event Action<Lang> Switched { add { corrector.Switched += value; } remove { corrector.Switched -= value; } }
        public event Action<Mark> Marked { add { corrector.Marked += value; } remove { corrector.Marked -= value; } }
        readonly Learner learner = new Learner();

        public KeyboardHook(Settings settings)
        {
            this.settings = settings;
            keyProc = OnKey;
            mouseProc = OnMouse;
        }

        public void Start()
        {
            // Δημιουργείται εδώ, ώστε αν λείπει λεξικό να φανεί στην εκκίνηση.
            var ready = new ManualResetEvent(false);
            Exception error = null;
            var worker = new Thread(() =>
            {
                SpellChecker dict;
                try { dict = new SpellChecker(); dict.IsWord("hello", Lang.En); dict.IsWord("γεια", Lang.El); }
                catch (Exception e) { error = e; ready.Set(); return; }
                ready.Set();
                Lookup(dict);
            }) { IsBackground = true, Name = "Dictionary" };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
            ready.WaitOne();
            if (error != null) throw new InvalidOperationException(error.Message, error);

            var t = new Thread(HookLoop) { IsBackground = true, Name = "Hook", Priority = ThreadPriority.Highest };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        void Lookup(IDictionaryCheck dict)
        {
            var decider = new Decider(dict, settings.FindRule, () => settings.Options.AddAccents, () => settings.Options.PlainCapitals);
            // Η πρώτη αναζήτηση αργεί πάνω από το όριο του Ask, και η πρώτη λέξη του χρήστη έμενε αδιόρθωτη.
            try { WarmUp(decider); }
            catch (Exception) { }
            decider.Reset();
            while (true)
            {
                work.WaitOne();
                Job j = job;
                try { j.Result = j.Run(decider); }
                catch (Exception) { decider.Reset(); }
                j.Done.Set();
            }
        }

        static void WarmUp(Decider decider)
        {
            foreach (string word in new[] { "kai", "eimai", "kalhmera", "hello" })
                foreach (Lang lang in new[] { Lang.En, Lang.El })
                {
                    var t = new Token { Lang = lang };
                    foreach (char c in word) t.Keys.Add(new Key(c, false));
                    decider.Commit(t);
                }
        }

        /// <summary>Τρέχει στο thread του λεξικού. Σταματά μετά από 100 ms, ώστε να μην κολλά ποτέ η πληκτρολόγηση.</summary>
        Correction Ask(Func<Decider, Correction> run) { return (Correction)Ask(run, 100); }

        object Ask(Func<Decider, object> run, int ms)
        {
            bool reset = resetDecider;
            var j = new Job { Run = d => { if (reset) d.Reset(); return run(d); } };
            job = j;
            work.Set();
            bool done = j.Done.WaitOne(ms);
            resetDecider = !done;
            return done ? j.Result : null;
        }

        void HookLoop()
        {
            caps = (Native.GetKeyState(VK_CAPITAL) & 1) != 0;
            Install();
            // Τα Windows αφαιρούν σιωπηλά ένα hook που άργησε έστω και μία φορά, γι' αυτό ανανεώνεται τακτικά.
            // Μόνο ανάμεσα σε λέξεις: ένα πλήκτρο που πατιέται τη στιγμή της αλλαγής μπορεί να ξεφύγει.
            var timer = new System.Windows.Forms.Timer { Interval = CheckMs };
            timer.Tick += (s, e) =>
            {
                int now = Environment.TickCount;
                if (now - renewTime >= RenewMs && now - lastKeyTime >= QuietMs && !corrector.Busy) Install();
            };
            timer.Start();
            Application.Run();
        }

        void Install()
        {
            renewTime = Environment.TickCount;
            // Το νέο hook μπαίνει πριν αφαιρεθεί το παλιό, για να μην ξεφύγει κανένα πλήκτρο.
            IntPtr oldKeys = keyHook, oldMouse = mouseHook;
            IntPtr module = Native.GetModuleHandle(null);
            keyHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, keyProc, module, 0);
            mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, mouseProc, module, 0);
            if (oldKeys != IntPtr.Zero) Native.UnhookWindowsHookEx(oldKeys);
            if (oldMouse != IntPtr.Zero) Native.UnhookWindowsHookEx(oldMouse);
            if (keyHook == IntPtr.Zero && Failed != null) Failed("Τα Windows δεν επέτρεψαν την παρακολούθηση του πληκτρολογίου.");
        }

        IntPtr OnMouse(int code, IntPtr w, IntPtr l)
        {
            int m = (int)w;
            if (code >= 0 && (m == Native.WM_LBUTTONDOWN || m == Native.WM_RBUTTONDOWN || m == Native.WM_MBUTTONDOWN)) Forget();
            return Pass(code, w, l);
        }

        IntPtr OnKey(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                lastKeyTime = Environment.TickCount;
                bool down = (int)w == Native.WM_KEYDOWN || (int)w == Native.WM_SYSKEYDOWN;
                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.KBDLLHOOKSTRUCT));
                if (k.extra != Corrector.Magic)
                {
                    bool replay = k.extra == Corrector.ReplayMagic, swallow = false;
                    if (!replay && corrector.Hold(k, !down)) return new IntPtr(1);
                    try { swallow = down && OnKeyDown((int)k.vkCode, replay); }
                    catch (Exception) { Forget(); }
                    if (replay) corrector.ReplayHandled();
                    if (swallow) return new IntPtr(1);
                }
            }
            return Pass(code, w, l);
        }

        /// <summary>Ο δρομέας μπορεί να μετακινήθηκε: τίποτα από όσα θυμόμαστε δεν είναι πια αξιόπιστο.</summary>
        void Forget()
        {
            token = new Token { Uncertain = true };
            last = null;
            undo = null;
            resetDecider = true;
        }

        /// <summary>Επιστρέφει true για να κρατηθεί το πλήκτρο.</summary>
        bool OnKeyDown(int vk, bool replay)
        {
            if (vk == VK_CAPITAL) { caps = !caps; return false; }
            if (vk == 0x10 || vk == 0x11 || vk == 0x12 || (vk >= 0xA0 && vk <= 0xA5)) return false;   // Shift, Ctrl, Alt
            if (Paused) { Forget(); return false; }

            uint pid, thread;
            IntPtr window = FindFocus(out thread, out pid);
            if (window != focus && CellEditorOpened(window)) focus = window;
            if (window != focus)
            {
                focus = window;
                app = Native.ProcessName(pid);
                // Αν η εστίαση άλλαξε στη μέση μιας λέξης, τα υπόλοιπα γράμματα μόνα τους θα διορθώνονταν λάθος
                // («kalh» + «mera» → «kalhμέρα»). Αυτή η λέξη μένει όπως γράφτηκε.
                bool middle = token.Keys.Count > 0 && Environment.TickCount - letterTime < 1000;
                Forget();
                token.Uncertain = false;
                token.Poisoned = middle;
            }
            focusThread = thread;
            if (pid == ownProcess) { Forget(); return false; }   // το παράθυρο με τις λέξεις
            LastApp = app;
            Lang lang;
            if (settings.IsExcluded(app) || !Corrector.TryGetLang(Native.GetKeyboardLayout(thread), out lang))
            {
                Forget();
                return false;
            }

            bool ctrl = Native.IsDown(0x11), alt = Native.IsDown(0x12), win = Native.IsDown(0x5B) || Native.IsDown(0x5C);
            bool shift = Native.IsDown(0x10);
            Options options = settings.Options;
            if (!win && options.Shortcut.Matches(vk, ctrl, alt, shift)) return ConvertManually();
            if (!win && options.AccentShortcut.Matches(vk, ctrl, alt, shift)) return ChangeAccent();
            if (ctrl && alt) { token.Poisoned = true; undo = null; return false; }   // χαρακτήρες AltGr
            if (ctrl || alt || win) { Forget(); return false; }

            if (vk == VK_BACK) return Backspace();
            undo = null;
            if (vk == VK_SPACE || vk == VK_RETURN || vk == VK_TAB) return EndWord(vk, replay);

            Key key;
            if (!TryGetKey(vk, out key)) { Forget(); return false; }
            Append(key, lang);
            return false;
        }

        /// <summary>
        /// Όταν γράφεις σε κελί του Excel, η εστίαση περνά μετά από ένα-δύο πλήκτρα από το πλέγμα σε ξεχωριστό
        /// παράθυρο επεξεργασίας, που έχει ήδη αυτά τα πλήκτρα: είναι ακόμη η ίδια λέξη.
        /// </summary>
        bool CellEditorOpened(IntPtr window)
        {
            return app == "excel" && token.Keys.Count > 0 && Native.ClassName(focus) == "EXCEL7"
                && Native.ClassName(window) == "EXCEL6";
        }

        static IntPtr FindFocus(out uint thread, out uint pid)
        {
            IntPtr window = Native.GetForegroundWindow();
            thread = Native.GetWindowThreadProcessId(window, out pid);
            var info = new Native.GUITHREADINFO { size = Marshal.SizeOf(typeof(Native.GUITHREADINFO)) };
            if (Native.GetGUIThreadInfo(0, ref info) && info.focus != IntPtr.Zero)
            {
                window = info.focus;
                thread = Native.GetWindowThreadProcessId(window, out pid);
            }
            return window;
        }

        void Append(Key key, Lang lang)
        {
            letterTime = Environment.TickCount;
            last = null;
            if (token.Keys.Count == 0 && !token.Poisoned)
            {
                token.Lang = lang;
                if (PlainText.Contains(Native.ClassName(focus))) guard.SetPlainText(); else guard.Request();
            }
            else if (token.Lang != lang || token.Shown != null) token.Poisoned = true;
            if (token.Keys.Count >= 60) token.Poisoned = true;
            if (!token.Poisoned) token.Keys.Add(key);
        }

        void Rewrite(int delete, string text, ushort thenPress, Lang to, bool releaseModifiers, Mark mark = Mark.None)
        {
            corrector.Start(new Corrector.Fix
            {
                Delete = delete, Text = text, ThenPress = thenPress, To = to, Focus = focus, Thread = focusThread,
                Slow = app == "notepad", Suggests = Suggesting.Contains(app), ReleaseModifiers = releaseModifiers,
                Mark = mark
            });
        }

        bool Backspace()
        {
            if (undo != null)
            {
                Undo u = undo;
                Forget();
                // Ένα μόνο Backspace μπορεί να ήταν τυχαίο, οπότε η λέξη εξαιρείται στη δεύτερη αναίρεση.
                bool exclude = !u.FromRule && learner.Undone(u.Word, u.Back);
                Rewrite(u.Replacement.Length + 1, u.Original, u.Separator, u.Back, false, exclude ? Mark.Excluded : Mark.None);
                string error = exclude ? settings.IgnoreWord(u.Word, u.Back) : null;
                if (error != null && Failed != null) Failed("Δεν αποθηκεύτηκε η εξαίρεση: " + error);
                return true;
            }

            var keys = token.Keys;
            if (keys.Count == 0) { Forget(); return false; }
            if (token.Poisoned) return false;
            string before = token.Text;
            keys.RemoveAt(keys.Count - 1);
            if (token.Lang == Lang.El && keys.Count > 0 && LayoutMap.DeadKey(keys[keys.Count - 1]) != '\0')
                keys.RemoveAt(keys.Count - 1);
            // Έφυγε ένας χαρακτήρας από την οθόνη. Αν τα πλήκτρα μας δεν συμφωνούν, σταματάμε να ακολουθούμε τη λέξη.
            string after = token.Shown == null ? token.Text : null;
            if (before == null || after == null || after.Length != before.Length - 1) token.Poisoned = true;
            else if (keys.Count == 0) token = new Token { Uncertain = token.Uncertain, Start = token.Start };
            return false;
        }

        bool EndWord(int vk, bool replay)
        {
            // Είναι πεδίο κωδικού; Αν τα Windows δεν απάντησαν ακόμη, περιμένει το πλήκτρο, όχι το hook.
            // Και για πλήκτρα που ξαναστέλνονται μετά από διόρθωση: έρχονται τόσο γρήγορα που δεν υπάρχει ακόμη απάντηση.
            bool again = replay && waited;
            waited = false;
            if (!again && token.Keys.Count > 0 && !token.Poisoned && !guard.WaitForAnswer(replay ? 0 : 20))
            {
                waited = true;
                corrector.Postpone((ushort)vk, () => guard.WaitForAnswer(1000));
                return true;
            }
            Token t = token;
            token = new Token { Start = vk == VK_RETURN };
            bool space = vk == VK_SPACE;
            last = null;

            if (t.Poisoned || t.Keys.Count == 0 || !guard.IsSafe) { resetDecider = true; return false; }

            if (t.Shown != null)   // μετατράπηκε με το χέρι: ο χρήστης έχει αποφασίσει
            {
                resetDecider = true;
                if (space) last = t;
                return false;
            }

            Correction c = Ask(d => d.Commit(t, !space));
            if (!space) resetDecider = true;
            if (c == null)
            {
                if (space) last = t;
                return false;
            }
            Rewrite(c.Original.Length, c.Replacement, (ushort)vk, c.To, false, c.From == c.To ? Mark.Accent : Mark.None);
            if (space)
            {
                undo = new Undo { Original = c.Original, Replacement = c.Replacement, Word = c.Word,
                                  Back = c.From, Separator = (ushort)vk, FromRule = c.FromRule };
                if (!c.FromRule)
                {
                    // Οι συντομεύσεις δουλεύουν και στη λέξη που μόλις διορθώθηκε.
                    t.Shown = c.Replacement.Substring(c.Replacement.LastIndexOf(' ') + 1);
                    t.Turned = c.From != c.To;
                    t.Lang = c.To;
                    last = t;
                }
            }
            return true;
        }

        /// <summary>Η συντόμευση: γυρίζει την τελευταία λέξη στην άλλη γλώσσα, ή πίσω. Αν δεν υπάρχει, την επιλογή.</summary>
        bool ConvertManually()
        {
            undo = null;
            if (token.Keys.Count == 0 && last == null)
            {
                IntPtr window = focus;
                uint thread = focusThread;
                string program = app;
                Forget();
                corrector.Run(() => ConvertSelection(window, thread, program));
                return true;
            }
            bool typing = token.Keys.Count > 0;
            Token t = typing ? token : last;
            if (t == null || t.Poisoned || !guard.IsSafe) return true;
            Correction c = Ask(d => d.Force(t));
            if (c == null) return true;

            Rewrite(c.Original.Length + (typing ? 0 : 1), c.Replacement, (ushort)(typing ? 0 : VK_SPACE), c.To, true);
            if (t.Turned) learner.TakenBack(new Correction { Original = c.Replacement, Replacement = c.Original, From = c.To, To = c.From });
            else
            {
                Suggestion s = learner.Converted(c);
                if (s != null && Learned != null) Learned(s);
            }
            t.Lang = c.To;
            t.Shown = c.Replacement;
            t.Turned = !t.Turned;
            resetDecider = true;
            return true;
        }

        /// <summary>Η δεύτερη συντόμευση: δείχνει την επόμενη μορφή της τελευταίας λέξης, π.χ. πότε, ποτέ, ποτε.</summary>
        bool ChangeAccent()
        {
            undo = null;
            bool typing = token.Keys.Count > 0;
            Token t = typing ? token : last;
            Correction c = t == null || t.Poisoned || !guard.IsSafe ? null : Ask(d => d.NextAccent(t));
            if (c == null)
            {
                corrector.Run(() => { Corrector.ReleaseModifiers(); Tell("Δεν βρέθηκε άλλος τόνος για την τελευταία λέξη"); });
                return true;
            }
            Rewrite(c.Original.Length + (typing ? 0 : 1), c.Replacement, (ushort)(typing ? 0 : VK_SPACE), c.To, true, Mark.Accent);
            t.Shown = c.Replacement;
            resetDecider = true;
            return true;
        }

        /// <summary>Τρέχει στο thread του Corrector, ενώ τα πλήκτρα του χρήστη κρατιούνται.</summary>
        void ConvertSelection(IntPtr window, uint thread, string program)
        {
            Corrector.ReleaseModifiers();
            guard.Request();
            if (!guard.WaitForAnswer(3000)) { Tell("Η εφαρμογή δεν απάντησε. Δοκίμασε ξανά"); return; }
            if (!guard.IsSafe) return;
            if (program == "excel" && Native.ClassName(window) == "EXCEL7")
            {
                // Ολόκληρα κελιά μπορεί να έχουν τύπους, που θα χάνονταν.
                Tell("Κάνε διπλό κλικ στο κελί και επίλεξε το κείμενο");
                return;
            }
            string text = Selection.FromAutomation();
            // Το Google Docs απαντά με ένα σκέτο κενό στη θέση του πραγματικού κειμένου.
            if (string.IsNullOrWhiteSpace(text) && !(text == "" && CopyWholeLine.Contains(program)))
            {
                text = Selection.FromCopy(corrector.PressCopy);
                if (CopyWholeLine.Contains(program) && text.EndsWith("\n")) text = "";
            }
            if (string.IsNullOrEmpty(text)) { Tell("Δεν υπάρχει επιλεγμένο κείμενο"); return; }
            if (text.Length > Selection.MaxLength) { Tell("Το κείμενο είναι πολύ μεγάλο. Επίλεξε ένα μέρος του"); return; }
            // Εικόνες, πίνακες και άλλα αντικείμενα θα χάνονταν.
            foreach (char c in text)
                if (c == '\uFFFC' || (char.IsControl(c) && "\r\n\v\t".IndexOf(c) < 0)) { Tell("Η επιλογή έχει και κάτι που δεν είναι κείμενο"); return; }

            Lang to = Lang.En;
            var result = (string)Ask(d => d.ConvertText(text, out to), 5000);
            if (result == null) { Tell("Δεν βρέθηκε κάτι για μετατροπή"); return; }
            corrector.Replace(result, to, window, thread, program == "notepad", program == "winword" || program == "outlook");
        }

        void Tell(string message) { if (Notice != null) Notice(message); }

        bool TryGetKey(int vk, out Key key)
        {
            bool shift = Native.IsDown(0x10);
            char c;
            if (vk >= 'A' && vk <= 'Z') c = shift != caps ? (char)vk : char.ToLowerInvariant((char)vk);
            else if (vk >= '0' && vk <= '9') c = shift ? ")!@#$%^&*("[vk - '0'] : (char)vk;
            else if (vk >= 0x60 && vk <= 0x6F) c = "0123456789*+\0-./"[vk - 0x60];
            else
            {
                int i = Array.IndexOf(OemKeys, vk);
                c = i < 0 ? '\0' : (shift ? ":+<_>?~{|}\"" : ";=,-./`[\\]'")[i];
            }
            key = new Key(c, shift);
            return c != '\0';
        }

        static readonly int[] OemKeys = { 0xBA, 0xBB, 0xBC, 0xBD, 0xBE, 0xBF, 0xC0, 0xDB, 0xDC, 0xDD, 0xDE };
    }
}
