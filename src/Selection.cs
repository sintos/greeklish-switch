using System;
using System.IO;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace GreeklishSwitch
{
    /// <summary>
    /// Διαβάζει το επιλεγμένο κείμενο του ενεργού παραθύρου. Πρώτα ρωτά τα Windows. Αν η εφαρμογή δεν απαντά
    /// σε τέτοια ερωτήματα, χρησιμοποιεί για λίγο το πρόχειρο και μετά το επαναφέρει.
    /// </summary>
    static class Selection
    {
        public const int MaxLength = 5000;

        static readonly string[] Kept =
            { DataFormats.UnicodeText, DataFormats.Rtf, DataFormats.Html, DataFormats.CommaSeparatedValue, DataFormats.FileDrop, DataFormats.Bitmap };

        /// <summary>Σε δικό του thread με όριο χρόνου, ώστε μια εφαρμογή που κόλλησε να μην κρατά τα πλήκτρα του χρήστη.</summary>
        static T Run<T>(Func<T> f, int ms)
        {
            T result = default(T);
            var t = new Thread(() => { try { result = f(); } catch (Exception) { } }) { IsBackground = true, Name = "Selection" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            return t.Join(ms) ? result : default(T);
        }

        /// <summary>Κενό αν δεν υπάρχει επιλογή, null αν η εφαρμογή δεν απαντά.</summary>
        public static string FromAutomation()
        {
            return Run(() =>
            {
                object pattern;
                AutomationElement e = AutomationElement.FocusedElement;
                if (e == null || !e.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return null;
                var ranges = ((TextPattern)pattern).GetSelection();
                if (ranges.Length != 1) return ranges.Length == 0 ? "" : null;
                return ranges[0].GetText(MaxLength + 1);
            }, 2500);   // ένας browser αργεί στην πρώτη ερώτηση
        }

        /// <summary>Αντιγράφει την επιλογή. Κενό αν η εφαρμογή δεν αντέγραψε κείμενο.</summary>
        public static string FromCopy(Action pressCopy)
        {
            return Run(() =>
            {
                DataObject before = Save();
                uint number = Native.GetClipboardSequenceNumber();
                pressCopy();
                for (int waited = 0; Native.GetClipboardSequenceNumber() == number; waited += 10)
                {
                    if (waited >= 500) return "";
                    Thread.Sleep(10);
                }
                Thread.Sleep(50);
                string text = "";
                try { text = Clipboard.GetText(TextDataFormat.UnicodeText); }
                finally { Restore(before); }
                return text;
            }, 3000) ?? "";
        }

        /// <summary>Επικολλά το κείμενο και μετά επαναφέρει ό,τι υπήρχε στο πρόχειρο.</summary>
        public static bool Paste(string text, Action pressPaste)
        {
            return Run(() =>
            {
                DataObject before = Save();
                var data = new DataObject(DataFormats.UnicodeText, text);
                Put(data);
                try { pressPaste(); }
                finally { Restore(before); }
                return true;
            }, 6000);
        }

        static DataObject Save()
        {
            var copy = new DataObject();
            try
            {
                IDataObject now = Clipboard.GetDataObject();
                if (now == null) return copy;
                foreach (string format in Kept)
                {
                    object value = now.GetDataPresent(format) ? now.GetData(format) : null;
                    if (value != null) copy.SetData(format, value);
                }
            }
            catch (Exception) { }
            return copy;
        }

        static void Restore(DataObject before)
        {
            if (before.GetFormats().Length == 0) Clipboard.Clear(); else Put(before);
        }

        /// <summary>Ζητά από τα Windows να μην κρατήσουν το περιεχόμενο στο ιστορικό του προχείρου.</summary>
        static void Put(DataObject data)
        {
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
            Clipboard.SetDataObject(data, true, 10, 30);
        }
    }
}
