using System;
using System.Runtime.InteropServices;

namespace GreeklishSwitch
{
    public interface IDictionaryCheck
    {
        bool IsWord(string word, Lang lang);
    }

    /// <summary>Ο ορθογράφος που είναι ενσωματωμένος στα Windows (λειτουργεί χωρίς σύνδεση).</summary>
    public class SpellChecker : IDictionaryCheck
    {
        [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFactory
        {
            [return: MarshalAs(UnmanagedType.Interface)] object SupportedLanguages();
            [return: MarshalAs(UnmanagedType.Bool)] bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string tag);
            [return: MarshalAs(UnmanagedType.Interface)] IChecker Create([MarshalAs(UnmanagedType.LPWStr)] string tag);
        }

        [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IChecker
        {
            [return: MarshalAs(UnmanagedType.LPWStr)] string LanguageTag();
            IErrors Check([MarshalAs(UnmanagedType.LPWStr)] string text);
        }

        [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IErrors
        {
            [PreserveSig] int Next([MarshalAs(UnmanagedType.IUnknown)] out object error);
        }

        readonly IChecker en, el;

        public SpellChecker()
        {
            var type = Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC"));
            var f = (IFactory)Activator.CreateInstance(type);
            if (!f.IsSupported("el-GR") || !f.IsSupported("en-US"))
                throw new InvalidOperationException(
                    "Λείπει ο ορθογράφος των Windows για Ελληνικά ή Αγγλικά (ΗΠΑ). " +
                    "Πρόσθεσέ τον από Ρυθμίσεις > Ώρα και γλώσσα > Γλώσσα και περιοχή.");
            en = f.Create("en-US");
            el = f.Create("el-GR");
        }

        public bool IsWord(string word, Lang lang)
        {
            object error;
            IErrors errors = (lang == Lang.En ? en : el).Check(word);
            bool ok = errors.Next(out error) != 0;
            if (error != null) Marshal.ReleaseComObject(error);
            Marshal.ReleaseComObject(errors);
            return ok;
        }
    }
}
