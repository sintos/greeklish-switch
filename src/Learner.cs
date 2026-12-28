using System.Collections.Generic;

namespace GreeklishSwitch
{
    /// <summary>Μια λέξη που προτείνεται να μπει στις λέξεις του χρήστη.</summary>
    public class Suggestion
    {
        public string Typed, Result;
        public Lang From;
    }

    /// <summary>
    /// Μετρά ποιες λέξεις μετατρέπει ο χρήστης με το χέρι, ώστε να προταθούν για τις λέξεις του, και ποιες
    /// διορθώσεις αναιρεί, ώστε να σταματήσουν.
    /// Οι μετρήσεις μένουν μόνο στη μνήμη.
    /// </summary>
    public class Learner
    {
        const int Needed = 2;
        readonly Dictionary<string, int> counts = new Dictionary<string, int>();

        static string Id(Suggestion s) { return s.From + " " + s.Typed; }

        static Suggestion From(Correction c)
        {
            string typed = Decider.Core(c.Original), result = Decider.Core(c.Replacement);
            // Διαφορετικό μήκος σημαίνει ότι κάποιο πλήκτρο ήταν στίξη στη μία μόνο γλώσσα.
            if (typed == null || result == null || typed.Length != result.Length || typed.Length < 2) return null;
            return new Suggestion { Typed = typed.ToLowerInvariant(), Result = result.ToLowerInvariant(), From = c.From };
        }

        /// <summary>Επιστρέφει την πρόταση όταν η ίδια λέξη μετατράπηκε αρκετές φορές, αλλιώς null.</summary>
        public Suggestion Converted(Correction c)
        {
            Suggestion s = c.FromRule || c.Automatic ? null : From(c);
            if (s == null) return null;
            int n;
            counts.TryGetValue(Id(s), out n);
            counts[Id(s)] = ++n;
            return n == Needed ? s : null;
        }

        /// <summary>Ο χρήστης γύρισε τη λέξη πίσω, άρα αυτή η φορά δεν μετρά.</summary>
        public void TakenBack(Correction c)
        {
            Suggestion s = From(c);
            int n;
            if (s != null && counts.TryGetValue(Id(s), out n) && n > 0) counts[Id(s)] = n - 1;
        }

        /// <summary>Ο χρήστης αναίρεσε τη διόρθωση αυτής της λέξης. True όταν το έκανε αρκετές φορές για να εξαιρεθεί.</summary>
        public bool Undone(string word, Lang from)
        {
            string id = "undo " + from + " " + word.ToLowerInvariant();
            int n;
            counts.TryGetValue(id, out n);
            counts[id] = ++n;
            if (n < Needed) return false;
            counts.Remove(id);
            return true;
        }
    }
}
