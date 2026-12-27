using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>
    /// Follows the keys of the word being typed. When it ends, asks the Decider and,
    /// if needed, holds back the space or Enter until the text is corrected.
    /// Only the last few words are kept, in memory.
    /// </summary>
    class KeyboardHook
    {
        class Undo { public string Original, Replacement, Word; public Lang Back; public ushort Separator; public bool FromRule; }

#if TESTBUILD
        const int RenewMs = 100, QuietMs = 100, CheckMs = 20;     // stays in front of a real copy, which then sees no keys at all
        static IntPtr Pass(int code, IntPtr w, IntPtr l) { return IntPtr.Zero; }
#else
        const int RenewMs = 60000, QuietMs = 1000, CheckMs = 1000;
        static IntPtr Pass(int code, IntPtr w, IntPtr l) { return Native.CallNextHookEx(IntPtr.Zero, code, w, l); }
#endif
        const int VK_BACK = 0x08, VK_TAB = 0x09, VK_RETURN = 0x0D, VK_CAPITAL = 0x14, VK_SPACE = 0x20;

        /// <summary>Apps that complete what is typed with a selected suggestion (address bar, Excel cells).</summary>
        static readonly HashSet<string> Suggesting =
            new HashSet<string> { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "excel" };

        readonly Settings settings;
        readonly FocusGuard guard = new FocusGuard();
        readonly Corrector corrector = new Corrector();
        readonly Native.HookProc keyProc, mouseProc;   // fields, so they are not garbage collected
        IntPtr keyHook, mouseHook;

        // Dictionary lookups run on their own thread: COM calls are not always allowed inside a hook.
        readonly AutoResetEvent work = new AutoResetEvent(false);
        volatile Job job;
        class Job { public Func<Decider, Correction> Run; public Correction Result; public readonly ManualResetEvent Done = new ManualResetEvent(false); }

        Token token = new Token();
        Token last;            // the previous word, if exactly one space followed it
        Undo undo;
        bool caps, resetDecider;
        int lastKeyTime, renewTime;
        IntPtr focus;
        uint focusThread;
        readonly uint ownProcess = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        string app = "";

        public volatile bool Paused;
        /// <summary>The app the user last typed in.</summary>
        public volatile string LastApp = "";
        public event Action<string> Failed;

        public KeyboardHook(Settings settings)
        {
            this.settings = settings;
            keyProc = OnKey;
            mouseProc = OnMouse;
        }

        public void Start()
        {
            // Created here so that a missing dictionary is reported at start-up.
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
            var decider = new Decider(dict, settings.FindRule);
            while (true)
            {
                work.WaitOne();
                Job j = job;
                try { j.Result = j.Run(decider); }
                catch (Exception) { decider.Reset(); }
                j.Done.Set();
            }
        }

        /// <summary>Runs on the dictionary thread. Gives up after 100 ms so that typing never stalls.</summary>
        Correction Ask(Func<Decider, Correction> run)
        {
            bool reset = resetDecider;
            var j = new Job { Run = d => { if (reset) d.Reset(); return run(d); } };
            job = j;
            work.Set();
            bool done = j.Done.WaitOne(100);
            resetDecider = !done;
            return done ? j.Result : null;
        }

        void HookLoop()
        {
            caps = (Native.GetKeyState(VK_CAPITAL) & 1) != 0;
            Install();
            // Windows silently drops a hook that was ever too slow, so it is renewed regularly.
            // Only between words: a key pressed at the moment of the change could slip past.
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
            // The new hook goes in before the old one is removed, so that no key slips past.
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

        /// <summary>The cursor may have moved: nothing we remember is reliable any more.</summary>
        void Forget()
        {
            token = new Token { Uncertain = true };
            last = null;
            undo = null;
            resetDecider = true;
        }

        /// <summary>Returns true to hold the key back.</summary>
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
                Forget();
                token.Uncertain = false;
            }
            focusThread = thread;
            if (pid == ownProcess) { Forget(); return false; }   // the words window
            LastApp = app;
            Lang lang;
            if (settings.IsExcluded(app) || !Corrector.TryGetLang(Native.GetKeyboardLayout(thread), out lang))
            {
                Forget();
                return false;
            }

            bool ctrl = Native.IsDown(0x11), alt = Native.IsDown(0x12), win = Native.IsDown(0x5B) || Native.IsDown(0x5C);
            if (ctrl && alt && !win && vk == VK_SPACE) return ConvertManually();
            if (ctrl && alt) { token.Poisoned = true; undo = null; return false; }   // AltGr characters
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
        /// Typing in an Excel cell moves the focus, after a key or two, from the grid to a separate
        /// editor window, which already holds those keys: it is still the same word.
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
            last = null;
            if (token.Keys.Count == 0 && !token.Poisoned)
            {
                token.Lang = lang;
                guard.Request();
            }
            else if (token.Lang != lang || token.Shown != null) token.Poisoned = true;
            if (token.Keys.Count >= 60) token.Poisoned = true;
            if (!token.Poisoned) token.Keys.Add(key);
        }

        void Rewrite(int delete, string text, ushort thenPress, Lang to, bool releaseModifiers)
        {
            corrector.Start(new Corrector.Fix
            {
                Delete = delete, Text = text, ThenPress = thenPress, To = to, Focus = focus, Thread = focusThread,
                Slow = app == "notepad", Suggests = Suggesting.Contains(app), ReleaseModifiers = releaseModifiers
            });
        }

        bool Backspace()
        {
            if (undo != null)
            {
                Undo u = undo;
                Forget();
                Rewrite(u.Replacement.Length + 1, u.Original, u.Separator, u.Back, false);
                string error = u.FromRule ? null : settings.IgnoreWord(u.Word, u.Back);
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
            // One character left the screen; if our keys disagree, stop following this word.
            string after = token.Shown == null ? token.Text : null;
            if (before == null || after == null || after.Length != before.Length - 1) token.Poisoned = true;
            else if (keys.Count == 0) token = new Token { Uncertain = token.Uncertain };
            return false;
        }

        bool EndWord(int vk, bool replay)
        {
            // Is this a password field? If Windows has not answered yet, the key waits, not the hook.
            if (!replay && token.Keys.Count > 0 && !token.Poisoned && !guard.WaitForAnswer(20))
            {
                corrector.Postpone((ushort)vk, () => guard.WaitForAnswer(1000));
                return true;
            }
            Token t = token;
            token = new Token();
            bool space = vk == VK_SPACE;
            last = null;

            if (t.Poisoned || t.Keys.Count == 0 || !guard.IsSafe) { resetDecider = true; return false; }

            if (t.Shown != null)   // converted by hand: the user has decided
            {
                resetDecider = true;
                if (space) last = t;
                return false;
            }

            Correction c = Ask(d => d.Commit(t));
            if (!space) resetDecider = true;
            if (c == null)
            {
                if (space) last = t;
                return false;
            }
            Rewrite(c.Original.Length, c.Replacement, (ushort)vk, c.To, false);
            if (space)
                undo = new Undo { Original = c.Original, Replacement = c.Replacement, Word = c.Word,
                                  Back = LayoutMap.Other(c.To), Separator = (ushort)vk, FromRule = c.FromRule };
            return true;
        }

        /// <summary>Ctrl+Alt+Space: turns the last word into the other language, or back.</summary>
        bool ConvertManually()
        {
            undo = null;
            bool typing = token.Keys.Count > 0;
            Token t = typing ? token : last;
            if (t == null || t.Poisoned || !guard.IsSafe) return true;
            Correction c = Ask(d => d.Force(t));
            if (c == null) return true;

            Rewrite(c.Original.Length + (typing ? 0 : 1), c.Replacement, (ushort)(typing ? 0 : VK_SPACE), c.To, true);
            t.Lang = c.To;
            t.Shown = c.Replacement;
            resetDecider = true;
            return true;
        }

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
