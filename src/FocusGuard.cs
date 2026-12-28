using System;
using System.Threading;
using System.Windows.Automation;

namespace GreeklishSwitch
{
    /// <summary>
    /// Ρωτά τα Windows, έξω από το thread του hook, αν το ενεργό πεδίο είναι πεδίο κωδικού.
    /// Μέχρι να έρθει η απάντηση για την τρέχουσα λέξη, η λέξη δεν αλλάζει.
    /// </summary>
    class FocusGuard
    {
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        int requested, answered;
        volatile bool password;
        readonly object gate = new object();

        public FocusGuard()
        {
            var t = new Thread(Loop) { IsBackground = true, Name = "FocusGuard" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            Request();   // το πρώτο ερώτημα είναι αργό, γι' αυτό γίνεται πριν αρχίσει να γράφει ο χρήστης
        }

        /// <summary>Καλείται στο πρώτο πλήκτρο κάθε λέξης.</summary>
        public void Request()
        {
            Interlocked.Increment(ref requested);
            wake.Set();
        }

        /// <summary>
        /// Ξέρουμε ήδη ότι είναι απλό κείμενο, οπότε δεν ρωτάμε. Το Excel κάποιες φορές αργεί πάνω από ένα
        /// δευτερόλεπτο να απαντήσει σε κάθε ερώτηση, και οι λέξεις έμεναν αδιόρθωτες.
        /// </summary>
        public void SetPlainText()
        {
            lock (gate)
            {
                password = false;
                Volatile.Write(ref answered, Interlocked.Increment(ref requested));
            }
        }

        /// <summary>Περιμένει την απάντηση για την τρέχουσα λέξη. False αν δεν ήρθε εγκαίρως.</summary>
        public bool WaitForAnswer(int ms)
        {
            for (int waited = 0; Volatile.Read(ref answered) != Volatile.Read(ref requested); waited += 5)
            {
                if (waited >= ms) return false;
                Thread.Sleep(5);
            }
            return true;
        }

        /// <summary>Αν δεν υπάρχει απάντηση, το πεδίο δεν θεωρείται ασφαλές.</summary>
        public bool IsSafe { get { return WaitForAnswer(0) && !password; } }
        void Loop()
        {
            while (true)
            {
                wake.WaitOne();
                int id = Volatile.Read(ref requested);
                bool result = false;
                // Εφαρμογές που δεν υποστηρίζουν καθόλου το ερώτημα αντιμετωπίζονται ως απλό κείμενο.
                try { var e = AutomationElement.FocusedElement; result = e != null && e.Current.IsPassword; }
                catch (Exception) { }
                lock (gate)
                {
                    if (id != Volatile.Read(ref requested)) continue;   // αφορά παλιότερη λέξη
                    password = result;
                    Volatile.Write(ref answered, id);
                }
            }
        }
    }
}
