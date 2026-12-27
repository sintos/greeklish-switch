using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace GreeklishSwitch
{
    /// <summary>
    /// Rewrites text in the focused window and changes its keyboard language, on its own thread.
    /// Some apps (the Windows 11 Notepad) lose keys that arrive all at once, so they are sent with
    /// small gaps. Meanwhile the hook hands over what the user types, and it is replayed in order.
    /// </summary>
    class Corrector
    {
        public class Fix
        {
            public int Delete;
            public string Text;
            public ushort ThenPress;        // 0 for none
            public bool Suggests, Slow, ReleaseModifiers;
            public Lang To;
            public IntPtr Focus;
            public uint Thread;
        }

        /// <summary>Marks our corrections, which the hook ignores.</summary>
        public static readonly UIntPtr Magic = new UIntPtr(0x47524B53);
        /// <summary>Marks replayed user keys, which the hook handles as usual.</summary>
        public static readonly UIntPtr ReplayMagic = new UIntPtr(0x47524B54);

        const uint EXTENDED = 1, KEYUP = 2, UNICODE = 4;
        const ushort VK_BACK = 0x08, VK_SPACE = 0x20;
        const char Filler = '¤';   // rare enough that no suggestion continues with it
        const int GapMs = 8, ReplayGapMs = 5, SettleMs = 30, SwitchTimeoutMs = 300;
        // The Windows 11 Notepad needs this much, above all after a language change.
        const int SlowGapMs = 30, SlowReplayGapMs = 25, SlowSwitchMs = 120;

        readonly object gate = new object();
        readonly Queue<Native.INPUT> held = new Queue<Native.INPUT>();
        readonly AutoResetEvent wake = new AutoResetEvent(false), replayed = new AutoResetEvent(false);
        Fix next;
        Action before;
        bool busy, slow;   // slow: for the app of the latest correction

        public Corrector()
        {
            new Thread(Loop) { IsBackground = true, Name = "Corrector", Priority = ThreadPriority.AboveNormal }.Start();
        }

        public bool Busy { get { lock (gate) return busy; } }

        /// <summary>Called from the hook; returns at once.</summary>
        public void Start(Fix fix)
        {
            lock (gate) { next = fix; busy = true; }
            wake.Set();
        }

        /// <summary>Called from the hook for each user key event. True if it was kept for later.</summary>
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
        /// Called from the hook: keeps this key, and all that follow, until the wait is over;
        /// then the hook gets them again.
        /// </summary>
        public void Postpone(ushort vk, Action wait)
        {
            lock (gate)
            {
                var i = new Native.INPUT { type = 1 };
                i.ki.vk = vk;
                i.ki.scan = (ushort)Native.MapVirtualKey(vk, 0);
                i.ki.extra = ReplayMagic;
                held.Enqueue(i);
                before = wait;
                busy = true;
            }
            wake.Set();
        }

        /// <summary>Called from the hook when it has finished with a replayed key.</summary>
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
                if (wait != null) wait();

                Fix fix;
                var key = new Native.INPUT();
                lock (gate)
                {
                    fix = next;
                    next = null;
                    if (fix == null)
                    {
                        if (held.Count == 0) { busy = false; return; }
                        key = held.Dequeue();
                    }
                }
                if (fix != null) { Apply(fix); continue; }
                // One at a time: a replayed key may itself start another correction.
                replayed.Reset();
                Send(key);
                replayed.WaitOne(200);
                if ((key.ki.flags & KEYUP) == 0) Thread.Sleep(slow ? SlowReplayGapMs : ReplayGapMs);
            }
        }

        void Apply(Fix f)
        {
            slow = f.Slow;
            IntPtr window = Native.GetForegroundWindow();
            if (f.ReleaseModifiers)
                // Alt goes first, while Ctrl is still held, so that no menu opens.
                foreach (ushort vk in new ushort[] { 0xA4, 0xA5, 0xA2, 0xA3 })
                    if (Native.IsDown(vk)) Send(Vk(vk, true));

            int delete = f.Delete;
            if (f.Suggests)
            {
                // A selected suggestion would absorb the first Backspace, so it is typed over.
                if (!Press(Char(Filler, false), Char(Filler, true), window)) return;
                delete++;
            }
            for (int i = 0; i < delete; i++)
                if (!Press(Vk(VK_BACK, false), Vk(VK_BACK, true), window)) return;
            Settle(f.Focus);
            // Before the text: Word marks each word with the language of the keyboard at that moment,
            // and its spell checker would use the wrong dictionary.
            SwitchLanguage(f.Focus, f.Thread, f.To);
            if (slow) Thread.Sleep(SlowSwitchMs);
            Settle(f.Focus);
            foreach (char c in f.Text)
                if (!Press(Char(c, false), Char(c, true), window)) return;
            if (f.Suggests && f.ThenPress != 0 && f.ThenPress != VK_SPACE)
            {
                // Enter or Tab would accept a suggestion for the new text that the user never saw.
                if (!Press(Char(Filler, false), Char(Filler, true), window)) return;
                if (!Press(Vk(VK_BACK, false), Vk(VK_BACK, true), window)) return;
            }
            if (f.ThenPress != 0 && !Press(Vk(f.ThenPress, false), Vk(f.ThenPress, true), window)) return;
            SwitchLanguage(f.Focus, f.Thread, f.To);   // in case the app went back by itself
        }

        /// <summary>
        /// Lets the app finish the deletions. A busy app (PowerPoint) may otherwise insert the new
        /// text first and then delete part of it, so this waits until it answers promptly twice.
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

        /// <summary>Stops the correction if the user moved to another window.</summary>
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

        /// <summary>Asks the window to change language and waits until it does.</summary>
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