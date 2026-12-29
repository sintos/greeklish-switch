using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace GreeklishSwitch
{
    /// <summary>Τι να πει η ένδειξη στην οθόνη, εκτός από την αλλαγή γλώσσας.</summary>
    enum Mark { None, Accent, Excluded }

    /// <summary>
    /// Ξαναγράφει κείμενο στο ενεργό παράθυρο και αλλάζει τη γλώσσα του πληκτρολογίου, σε δικό του thread.
    /// Μερικές εφαρμογές (το Notepad των Windows 11) χάνουν πλήκτρα που φτάνουν όλα μαζί, γι' αυτό στέλνονται
    /// με μικρά κενά. Στο μεταξύ το hook παραδίδει όσα γράφει ο χρήστης, και ξαναστέλνονται με τη σειρά.
    /// </summary>
    class Corrector
    {
        public class Fix
        {
            public int Delete;
            public string Text;
            public ushort ThenPress;        // 0 για κανένα
            public bool Suggests, Slow, ReleaseModifiers;
            public Mark Mark;
            public Lang To;
            public IntPtr Focus;
            public uint Thread;
        }

        /// <summary>Σημαδεύει τις δικές μας διορθώσεις, που το hook αγνοεί.</summary>
        public static readonly UIntPtr Magic = new UIntPtr(0x47524B53);
        /// <summary>Σημαδεύει πλήκτρα του χρήστη που ξαναστέλνονται και που το hook χειρίζεται κανονικά.</summary>
        public static readonly UIntPtr ReplayMagic = new UIntPtr(0x47524B54);

        const uint EXTENDED = 1, KEYUP = 2, UNICODE = 4;
        const ushort VK_BACK = 0x08, VK_SPACE = 0x20;
        const char Filler = '¤';   // τόσο σπάνιος που καμία πρόταση συμπλήρωσης δεν συνεχίζει με αυτόν
        const int GapMs = 8, ReplayGapMs = 5, SettleMs = 30, SwitchTimeoutMs = 300;
        // Τόσο χρειάζεται το Notepad των Windows 11, κυρίως μετά από αλλαγή γλώσσας.
        const int SlowGapMs = 30, SlowReplayGapMs = 25, SlowSwitchMs = 120;

        readonly object gate = new object();
        readonly Queue<Native.INPUT> held = new Queue<Native.INPUT>();
        readonly AutoResetEvent wake = new AutoResetEvent(false), replayed = new AutoResetEvent(false);
        Fix next;
        Native.INPUT? postponed;   // πλήκτρο που περιμένει, πριν από όσα έχουν ήδη κρατηθεί
        Action before;
        /// <summary>Η γλώσσα του πληκτρολογίου άλλαξε από εμάς.</summary>
        public event Action<Lang> Switched;
        /// <summary>Άλλαξε μόνο ο τόνος, ή μια λέξη μπήκε στις εξαιρέσεις.</summary>
        public event Action<Mark> Marked;
        bool busy, slow;   // slow: για την εφαρμογή της τελευταίας διόρθωσης

        public Corrector()
        {
            new Thread(Loop) { IsBackground = true, Name = "Corrector", Priority = ThreadPriority.AboveNormal }.Start();
        }

        public bool Busy { get { lock (gate) return busy; } }

        /// <summary>Καλείται από το hook και επιστρέφει αμέσως.</summary>
        public void Start(Fix fix)
        {
            lock (gate) { next = fix; busy = true; }
            wake.Set();
        }

        /// <summary>Καλείται από το hook για κάθε πλήκτρο του χρήστη. True αν κρατήθηκε για αργότερα.</summary>
        public bool Hold(Native.KBDLLHOOKSTRUCT k, bool up)
        {
            lock (gate)
            {
                if (!busy) return false;
                var i = new Native.INPUT { type = 1 };
                i.ki.vk = (ushort)k.vkCode;
                i.ki.scan = (ushort)k.scanCode;
                i.ki.flags = (up ? KEYUP : 0) | ((k.flags & 1) != 0 ? EXTENDED : 0);
                i.ki.extra = ReplayMagic;
                held.Enqueue(i);
                return true;
            }
        }

        /// <summary>
        /// Καλείται από το hook: κρατά αυτό το πλήκτρο και όσα ακολουθούν μέχρι να τελειώσει η αναμονή.
        /// Μετά το hook τα παίρνει ξανά.
        /// </summary>
        public void Postpone(ushort vk, Action wait)
        {
            lock (gate)
            {
                var i = new Native.INPUT { type = 1 };
                i.ki.vk = vk;
                i.ki.scan = (ushort)Native.MapVirtualKey(vk, 0);
                i.ki.extra = ReplayMagic;
                postponed = i;
                before = wait;
                busy = true;
            }
            wake.Set();
        }

        /// <summary>Καλείται από το hook: εκτελεί μια εργασία, ενώ τα πλήκτρα του χρήστη κρατιούνται.</summary>
        public void Run(Action task)
        {
            lock (gate) { before = task; busy = true; }
            wake.Set();
        }

        /// <summary>Αντιγραφή με Ctrl+Insert: σε τερματικό, το Ctrl+C θα σταματούσε το πρόγραμμα που τρέχει.</summary>
        public void PressCopy()
        {
            Send(Vk(0x11, false), Vk(0x2D, false), Vk(0x2D, true), Vk(0x11, true));
        }

        /// <summary>Γράφει το κείμενο στη θέση της επιλογής. Μεγάλα κείμενα και γραμμές επικολλούνται.</summary>
        public void Replace(string text, Lang to, IntPtr focus, uint thread, bool slowApp, bool typeFirst)
        {
            slow = slowApp;
            IntPtr window = Native.GetForegroundWindow();
            Lang was;
            bool known = TryGetLang(Native.GetKeyboardLayout(thread), out was);
            SwitchLanguage(focus, thread, to);
            if (slow) Thread.Sleep(SlowSwitchMs);
            Settle(focus);
            // Το Enter σε εφαρμογή μηνυμάτων θα έστελνε το κείμενο, οπότε οι γραμμές δεν πληκτρολογούνται.
            if (text.Length <= (slow ? 60 : 300) && text.IndexOfAny(new[] { '\r', '\n', '\v', '\t' }) < 0)
            {
                foreach (char c in text)
                    if (!Press(Char(c, false), Char(c, true), window)) return;
            }
            else
            {
                text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\v', '\n').Replace("\n", "\r\n");
                // Το Word δίνει στο επικολλημένο κείμενο τη γλώσσα του προηγούμενου γράμματος, και σε αυτό που
                // πληκτρολογείται τη γλώσσα του πληκτρολογίου. Έτσι ο ορθογράφος του βρίσκει το σωστό λεξικό.
                if (typeFirst && text.Length > 1 && !char.IsControl(text[0]) && !char.IsSurrogate(text[0]))
                {
                    if (!Press(Char(text[0], false), Char(text[0], true), window)) return;
                    text = text.Substring(1);
                    Settle(focus);
                }
                Selection.Paste(text, () =>
                {
                    if (Native.GetForegroundWindow() != window) return;
                    Send(Vk(0x11, false), Vk(0x56, false), Vk(0x56, true), Vk(0x11, true));
                    Thread.Sleep(400);
                    Settle(focus);
                });
            }
            SwitchLanguage(focus, thread, to);
            if (known && was != to && Switched != null) Switched(to);
        }

        /// <summary>Αφήνει τα πλήκτρα της συντόμευσης, που ο χρήστης ίσως κρατά ακόμη.</summary>
        public static void ReleaseModifiers()
        {
            // Πρώτα ένα πλήκτρο χωρίς λειτουργία: σκέτα Ctrl+Shift ή Alt αλλάζουν γλώσσα ή ανοίγουν μενού.
            Send(Vk(0xE8, false), Vk(0xE8, true));
            foreach (ushort vk in new ushort[] { 0xA4, 0xA5, 0xA2, 0xA3, 0xA0, 0xA1 })
                if (Native.IsDown(vk)) Send(Vk(vk, true));
        }

        /// <summary>Καλείται από το hook όταν τελειώσει με ένα πλήκτρο που ξαναστάλθηκε.</summary>
        public void ReplayHandled() { replayed.Set(); }

        void Loop()
        {
            while (true)
            {
                wake.WaitOne();
                Native.timeBeginPeriod(1);
                try { Work(); }
                finally { Native.timeEndPeriod(1); }
            }
        }

        void Work()
        {
            while (true)
            {
                Action wait;
                lock (gate) { wait = before; before = null; }
                try { if (wait != null) wait(); }
                catch (Exception) { }   // τα πλήκτρα που κρατήθηκαν πρέπει να σταλούν σε κάθε περίπτωση

                Fix fix;
                var key = new Native.INPUT();
                lock (gate)
                {
                    fix = next;
                    next = null;
                    if (fix == null)
                    {
                        if (postponed != null) { key = postponed.Value; postponed = null; }
                        else if (held.Count == 0) { busy = false; return; }
                        else key = held.Dequeue();
                    }
                }
                if (fix != null) { Apply(fix); continue; }
                // Ένα κάθε φορά: ένα πλήκτρο που ξαναστέλνεται μπορεί να ξεκινήσει άλλη διόρθωση.
                replayed.Reset();
                Send(key);
                // Αν ο υπολογιστής καθυστερεί, το επόμενο πλήκτρο δεν πρέπει να προλάβει μια διόρθωση που τώρα ξεκινά.
                replayed.WaitOne(1500);
                if ((key.ki.flags & KEYUP) == 0) Thread.Sleep(slow ? SlowReplayGapMs : ReplayGapMs);
            }
        }

        void Apply(Fix f)
        {
            slow = f.Slow;
            IntPtr window = Native.GetForegroundWindow();
            if (f.ReleaseModifiers) ReleaseModifiers();
            Lang was;
            bool known = TryGetLang(Native.GetKeyboardLayout(f.Thread), out was);

            int delete = f.Delete;
            if (f.Suggests)
            {
                // Μια επιλεγμένη πρόταση θα απορροφούσε το πρώτο Backspace, οπότε γράφουμε από πάνω της.
                if (!Press(Char(Filler, false), Char(Filler, true), window)) return;
                delete++;
            }
            for (int i = 0; i < delete; i++)
                if (!Press(Vk(VK_BACK, false), Vk(VK_BACK, true), window)) return;
            Settle(f.Focus);
            // Πριν από το κείμενο: το Word σημειώνει κάθε λέξη με τη γλώσσα που έχει το πληκτρολόγιο εκείνη
            // τη στιγμή, αλλιώς ο ορθογράφος του θα χρησιμοποιούσε λάθος λεξικό.
            SwitchLanguage(f.Focus, f.Thread, f.To);
            if (slow) Thread.Sleep(SlowSwitchMs);
            Settle(f.Focus);
            foreach (char c in f.Text)
                if (!Press(Char(c, false), Char(c, true), window)) return;
            if (f.Suggests && f.ThenPress != 0 && f.ThenPress != VK_SPACE)
            {
                // Το Enter ή το Tab θα δεχόταν μια πρόταση για το νέο κείμενο που ο χρήστης δεν είδε ποτέ.
                if (!Press(Char(Filler, false), Char(Filler, true), window)) return;
                if (!Press(Vk(VK_BACK, false), Vk(VK_BACK, true), window)) return;
            }
            if (f.ThenPress != 0 && !Press(Vk(f.ThenPress, false), Vk(f.ThenPress, true), window)) return;
            SwitchLanguage(f.Focus, f.Thread, f.To);   // μήπως η εφαρμογή γύρισε πίσω μόνη της
            bool turned = known && was != f.To;
            if (f.Mark == Mark.Excluded || (f.Mark != Mark.None && !turned)) { if (Marked != null) Marked(f.Mark); }
            else if (turned && Switched != null) Switched(f.To);
        }

        /// <summary>
        /// Αφήνει την εφαρμογή να τελειώσει τις διαγραφές. Αν είναι απασχολημένη (PowerPoint), μπορεί να βάλει
        /// πρώτα το νέο κείμενο και μετά να σβήσει ένα μέρος του. Γι' αυτό περιμένει δύο άμεσες απαντήσεις.
        /// </summary>
        static void Settle(IntPtr focus)
        {
            int prompt = 0;
            var total = System.Diagnostics.Stopwatch.StartNew();
            while (prompt < 2 && total.ElapsedMilliseconds < 600)
            {
                Thread.Sleep(SettleMs);
                IntPtr result;
                var answer = System.Diagnostics.Stopwatch.StartNew();
                Native.SendMessageTimeout(focus, 0, IntPtr.Zero, IntPtr.Zero, 2, 200, out result);   // WM_NULL
                prompt = answer.ElapsedMilliseconds < 8 ? prompt + 1 : 0;
            }
        }

        /// <summary>Σταματά τη διόρθωση αν ο χρήστης πήγε σε άλλο παράθυρο.</summary>
        bool Press(Native.INPUT down, Native.INPUT up, IntPtr window)
        {
            if (Native.GetForegroundWindow() != window) return false;
            Send(down, up);
            Thread.Sleep(slow ? SlowGapMs : GapMs);
            return true;
        }

        static void Send(params Native.INPUT[] inputs)
        {
            Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        static Native.INPUT Vk(ushort vk, bool up)
        {
            var i = new Native.INPUT { type = 1 };
            i.ki.vk = vk;
            i.ki.scan = (ushort)Native.MapVirtualKey(vk, 0);
            i.ki.flags = up ? KEYUP : 0;
            i.ki.extra = Magic;
            return i;
        }

        static Native.INPUT Char(char c, bool up)
        {
            var i = new Native.INPUT { type = 1 };
            i.ki.scan = c;
            i.ki.flags = UNICODE | (up ? KEYUP : 0);
            i.ki.extra = Magic;
            return i;
        }

        public static bool TryGetLang(IntPtr hkl, out Lang lang)
        {
            int primary = (int)(hkl.ToInt64() & 0x3FF);
            lang = primary == 0x08 ? Lang.El : Lang.En;
            return primary == 0x08 || primary == 0x09;
        }

        /// <summary>Ζητά από το παράθυρο να αλλάξει γλώσσα και περιμένει μέχρι να γίνει.</summary>
        static void SwitchLanguage(IntPtr hwnd, uint thread, Lang to)
        {
            Lang l;
            if (TryGetLang(Native.GetKeyboardLayout(thread), out l) && l == to) return;
            var list = new IntPtr[32];
            int n = Native.GetKeyboardLayoutList(list.Length, list);
            for (int i = 0; i < n; i++)
            {
                if (!TryGetLang(list[i], out l) || l != to) continue;
                Native.PostMessage(hwnd, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, list[i]);
                for (int waited = 0; waited < SwitchTimeoutMs; waited += 5)
                {
                    if (TryGetLang(Native.GetKeyboardLayout(thread), out l) && l == to) return;
                    Thread.Sleep(5);
                }
                return;
            }
        }
    }
}