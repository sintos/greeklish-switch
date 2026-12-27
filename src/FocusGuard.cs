using System;
using System.Threading;
using System.Windows.Automation;

namespace GreeklishSwitch
{
    /// <summary>
    /// Asks Windows, off the hook thread, whether the focused field is a password.
    /// Until the answer for the current word arrives, that word is not touched.
    /// </summary>
    class FocusGuard
    {
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        int requested, answered;
        volatile bool password;

        public FocusGuard()
        {
            var t = new Thread(Loop) { IsBackground = true, Name = "FocusGuard" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            Request();   // the very first query is slow, so it is made before the user types
        }

        /// <summary>Call at the first key of each word.</summary>
        public void Request()
        {
            Interlocked.Increment(ref requested);
            wake.Set();
        }

        /// <summary>Waits for the answer about the current word; false if none came in time.</summary>
        public bool WaitForAnswer(int ms)
        {
            for (int waited = 0; Volatile.Read(ref answered) != Volatile.Read(ref requested); waited += 5)
            {
                if (waited >= ms) return false;
                Thread.Sleep(5);
            }
            return true;
        }

        /// <summary>No answer counts as unsafe.</summary>
        public bool IsSafe { get { return WaitForAnswer(0) && !password; } }
        void Loop()
        {
            while (true)
            {
                wake.WaitOne();
                int id = Volatile.Read(ref requested);
                bool result = false;
                // Apps that do not support the query at all are treated as ordinary text.
                try { var e = AutomationElement.FocusedElement; result = e != null && e.Current.IsPassword; }
                catch (Exception) { }
                password = result;
                Volatile.Write(ref answered, id);
            }
        }
    }
}
