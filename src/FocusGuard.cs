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
        }

        /// <summary>Call at the first key of each word.</summary>
        public void Request()
        {
            Interlocked.Increment(ref requested);
            wake.Set();
        }

        /// <summary>
        /// Waits briefly for the answer: the first query in a new browser window can take over 100 ms.
        /// No answer counts as unsafe.
        /// </summary>
        public bool IsSafe()
        {
            for (int waited = 0; Volatile.Read(ref answered) != Volatile.Read(ref requested); waited += 10)
            {
                if (waited >= 120) return false;
                Thread.Sleep(10);
            }
            return !password;
        }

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
