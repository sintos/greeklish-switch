using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Στέλνει πραγματικά πλήκτρα στο δικό του παράθυρο, ενώ τρέχει το GreeklishSwitch.exe.
// Σταματά αμέσως αν έρθει μπροστά άλλο παράθυρο, ώστε να μη γράψει ποτέ αλλού.
static class TypingTest
{
    [StructLayout(LayoutKind.Sequential)] struct KI { public ushort vk, scan; public uint flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KI ki; }
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern short VkKeyScanEx(char c, IntPtr hkl);
    [DllImport("user32.dll")] static extern IntPtr LoadKeyboardLayout(string id, uint flags);

    static Form form; static TextBox box, secret; static IntPtr handle, us;
    static int failed, delay = 25;

    static void Send(int vk, bool up)
    {
        if (GetForegroundWindow() != handle) throw new InvalidOperationException("the test window lost focus");
        var i = new INPUT { type = 1 };
        i.ki.vk = (ushort)vk; i.ki.scan = (ushort)MapVirtualKey((uint)vk, 0); i.ki.flags = up ? 2u : 0u;
        SendInput(1, new[] { i }, 40);
    }
    /// <summary>Χωρίς έλεγχο παραθύρου, ώστε να μη μείνει ποτέ ανοιχτό αν διακοπεί η δοκιμή.</summary>
    static void CapsLock()
    {
        foreach (uint flags in new[] { 0u, 2u })
        {
            var i = new INPUT { type = 1 };
            i.ki.vk = 0x14; i.ki.scan = (ushort)MapVirtualKey(0x14, 0); i.ki.flags = flags;
            SendInput(1, new[] { i }, 40);
        }
        Thread.Sleep(50);
    }
    static void Press(int vk, params int[] mods)
    {
        foreach (int m in mods) Send(m, false);
        Send(vk, false); Send(vk, true);
        foreach (int m in mods) Send(m, true);
        Thread.Sleep(delay);
    }
    /// <summary>Οι χαρακτήρες είναι πλήκτρα διάταξης ΗΠΑ. '\b' Backspace, '\n' Enter, '\t' Tab, '^' Ctrl+Alt+Space, '#' Ctrl+Shift+K, '%' Ctrl+Alt+T, '@' End.</summary>
    static void Keys(string s)
    {
        foreach (char c in s)
        {
            if (c == '\b') Press(8);
            else if (c == '\n') Press(13);
            else if (c == '\t') Press(9);
            else if (c == '@') Press(0x23);
            else if (c == '^') { Press(0x20, 0xA2, 0xA4); Thread.Sleep(150); }
            else if (c == '%') { Press(0x54, 0xA2, 0xA4); Thread.Sleep(150); }
            else if (c == '#') { Press(0x4B, 0xA2, 0xA0); Thread.Sleep(150); }
            else { short v = VkKeyScanEx(c, us); if ((v & 0x100) != 0) Press(v & 0xFF, 0xA0); else Press(v & 0xFF); }
        }
    }
    static T Ui<T>(Func<T> f) { return (T)form.Invoke(f); }

    static void Case(string name, string lang, string keys, string expected, string endLang, TextBox target = null)
    {
        target = target ?? box;
        Ui(() =>
        {
            // Η εστίαση φεύγει και επιστρέφει, ώστε η εφαρμογή να ξεχάσει την προηγούμενη περίπτωση.
            form.ActiveControl = target == box ? secret : box;
            box.Text = secret.Text = "";
            return 0;
        });
        Thread.Sleep(60);
        Press(0x23);
        Ui(() =>
        {
            form.ActiveControl = target;
            InputLanguage.CurrentInputLanguage = InputLanguage.FromCulture(new System.Globalization.CultureInfo(lang));
            return 0;
        });
        Thread.Sleep(150);
        Keys(keys);
        Thread.Sleep(900);
        string text = Ui(() => target.Text.Replace("\r\n", "|"));
        string now = Ui(() => InputLanguage.CurrentInputLanguage.Culture.Name);
        bool ok = text == expected && now == endLang;
        if (!ok) failed++;
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + name + ": \"" + text + "\" " + now + (ok ? "" : "   expected \"" + expected + "\" " + endLang));
    }

    /// <summary>Μετατρέπει ένα μέρος κειμένου που υπάρχει ήδη στο πεδίο. Το «|» στο κείμενο ορίζει την επιλογή.</summary>
    static void Select(string name, string lang, string marked, string expected, string endLang, TextBox target = null)
    {
        target = target ?? box;
        string[] p = marked.Split('|');
        string clip = Clip();
        Ui(() =>
        {
            form.ActiveControl = target == box ? secret : box;
            return 0;
        });
        Thread.Sleep(60);
        Press(0x23);
        Ui(() =>
        {
            box.Text = secret.Text = "";
            target.Text = string.Join("", p);
            form.ActiveControl = target;
            target.Select(p[0].Length, p.Length > 1 ? p[1].Length : 0);
            InputLanguage.CurrentInputLanguage = InputLanguage.FromCulture(new System.Globalization.CultureInfo(lang));
            return 0;
        });
        Thread.Sleep(150);
        Keys("^");
        Thread.Sleep(1200 + 12 * marked.Length);
        string text = Ui(() => target.Text), now = Ui(() => InputLanguage.CurrentInputLanguage.Culture.Name);
        bool ok = text == expected && now == endLang, same = Clip() == clip;
        if (!ok || !same) failed++;
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + name + ": \"" + text + "\" " + now + (ok ? "" : "   expected \"" + expected + "\" " + endLang)
                          + (same ? "" : "   FAIL the clipboard changed"));
    }

    /// <summary>Η εστίαση περνά σε άλλο πεδίο στη μέση της λέξης: τα υπόλοιπα γράμματα δεν πρέπει να διορθωθούν μόνα τους.</summary>
    static void Jump(string name, string first, string rest, string expected)
    {
        Case(name + ", before", "en-US", "kalhmera ", "καλημέρα ", "el-GR");
        var second = Ui(() => { var t = new TextBox { Dock = DockStyle.Top }; form.Controls.Add(t); box.Text = ""; box.Focus(); InputLanguage.CurrentInputLanguage = InputLanguage.FromCulture(new System.Globalization.CultureInfo("en-US")); return t; });
        Thread.Sleep(200);
        Keys(first);
        Ui(() => second.Focus());
        Keys(rest);
        Thread.Sleep(900);
        string text = Ui(() => box.Text + "|" + second.Text);
        bool ok = text == expected;
        if (!ok) failed++;
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + name + ": \"" + text + "\"" + (ok ? "" : "   expected \"" + expected + "\""));
        Ui(() => { form.Controls.Remove(second); return 0; });
    }

    static string Clip() { return Ui(() => Clipboard.ContainsText() ? Clipboard.GetText() : Clipboard.ContainsImage() ? "image" : Clipboard.ContainsFileDropList() ? "files" : ""); }

    /// <summary>Με --options: το αντίγραφο που τρέχει πρέπει να έχει AddAccents και τη συντόμευση Ctrl+Shift+K.</summary>
    static bool options;

    static void RunOptions()
    {
        Case("accents", "el-GR", "eimai sto spiti ", "είμαι στο σπίτι ", "el-GR");
        Case("accents, enter", "el-GR", "Kalhmera\n", "Καλημέρα|", "el-GR");
        Case("accents, undo", "el-GR", "dromow \b", "δρομος ", "el-GR");
        Case("accents, one undo is not kept", "el-GR", "dromow ", "δρόμος ", "el-GR");
        Case("accents, second undo", "el-GR", "dromow \b", "δρομος ", "el-GR");
        Case("accents, undone twice is remembered", "el-GR", "dromow ", "δρομος ", "el-GR");
        Case("accents, fast", "el-GR", "eimai sto grafeio kai perimenv ", "είμαι στο γραφείο και περιμένω ", "el-GR");
        Case("accents, wrong language", "en-US", "kalhmera spiti ", "καλημέρα σπίτι ", "el-GR");
        Case("accents, after moving the caret", "el-GR", "kai @eimai spiti ", "και είμαι σπίτι ", "el-GR");
        Case("accents, short after moving the caret", "el-GR", "kai @egv ", "και εγω ", "el-GR");
        Case("accents, unclear first word", "el-GR", "mono spiti ", "μόνο σπίτι ", "el-GR");
        Case("accents, unclear first word, undo", "el-GR", "mono sto \b", "μονο στο ", "el-GR");
        Case("accents, word before", "el-GR", "ta alla ", "τα άλλα ", "el-GR");
        Case("accents, word after", "el-GR", "uelv alla den ", "θέλω αλλά δεν ", "el-GR");
        Case("accents, word after, undo", "el-GR", "uelv alla den \b", "θέλω αλλα δεν ", "el-GR");
        Case("accents, end of line", "el-GR", "den pav pote\nPvw eisai ", "δεν πάω ποτέ|Πώς είσαι ", "el-GR");
        Case("accents, word after, converted", "en-US", "alla den ", "αλλά δεν ", "el-GR");
        Case("accents, not sure", "el-GR", "den jerv pote hrue ", "δεν ξέρω ποτε ήρθε ", "el-GR");
        Case("capitals", "el-GR", "KALHM;ERA SE ;OLOYS ", "ΚΑΛΗΜΕΡΑ ΣΕ ΟΛΟΥΣ ", "el-GR");
        Case("capitals, enter", "el-GR", "ROL;OI\nNAI ;H ;OXI ", "ΡΟΛΟΪ|ΝΑΙ Ή ΟΧΙ ", "el-GR");
        Case("capitals, undo", "el-GR", "SP;ITI \b", "ΣΠΊΤΙ ", "el-GR");
        CapsLock();
        try
        {
            Case("caps lock", "el-GR", "kalhm;era se ;oloyw ", "ΚΑΛΗΜΕΡΑ ΣΕ ΟΛΟΥΣ ", "el-GR");
            Case("caps lock, letters with shift", "el-GR", "K;alhm;era ", "κΆΛΗΜΈΡΑ ", "el-GR");
        }
        finally { CapsLock(); }
        Case("own shortcut", "en-US", "kai #", "και ", "el-GR");
        Case("old shortcut is free", "en-US", "kai ^", "kai ", "en-US");
    }

    static void Run()
    {
        try
        {
            Thread.Sleep(500);
            Ui(() => { form.Activate(); return SetForegroundWindow(handle); });
            Thread.Sleep(500);
            if (options) { RunOptions(); form.BeginInvoke(new Action(form.Close)); return; }
            Case("en to el", "en-US", "kalhmera ", "καλημέρα ", "el-GR");
            Case("el to en", "el-GR", "hello world ", "hello world ", "en-US");
            Case("continues in new language", "en-US", "kalhmera se ;oloyw ", "καλημέρα σε όλους ", "el-GR");
            Case("ambiguous first word", "en-US", "kai eimai ", "και είμαι ", "el-GR");
            Case("capital W in Greek", "el-GR", "What is World ", "What is World ", "en-US");
            Case("enter", "en-US", "kalhmera\n", "καλημέρα|", "el-GR");
            Case("punctuation", "en-US", "kalhmera, ", "καλημέρα, ", "el-GR");
            Case("undo", "en-US", "spiti \b", "spiti ", "en-US");
            Case("one undo is not kept", "en-US", "spiti ", "σπίτι ", "el-GR");
            Case("second undo", "en-US", "spiti \b", "spiti ", "en-US");
            Case("undone twice is remembered", "en-US", "spiti ", "spiti ", "en-US");
            Case("accent, first", "el-GR", "pote %", "πότε ", "el-GR");
            Case("accent, second", "el-GR", "pote %%", "ποτέ ", "el-GR");
            Case("accent, around", "el-GR", "pote %%%", "ποτε ", "el-GR");
            Case("accent, no space yet", "el-GR", "pote% ", "πότε ", "el-GR");
            Case("accent, word just corrected", "en-US", "kalhmera %", "καλημερα ", "el-GR");
            Case("accent, goes on typing", "el-GR", "pote % ua ", "πότε  θα ", "el-GR");
            Case("accent, nothing to change", "el-GR", "kai %", "και ", "el-GR");
            Case("corrected word turned back", "en-US", "kalhmera ^", "kalhmera ", "en-US");
            Case("typo fixed with backspace", "en-US", "kalhmw\bera ", "καλημέρα ", "el-GR");
            Case("accent removed with backspace", "el-GR", "kal;a\ba ", "καλα ", "el-GR");
            Case("manual, after space", "en-US", "kai ^", "και ", "el-GR");
            Case("manual, twice", "en-US", "kai ^^", "kai ", "en-US");
            Case("manual, no space yet", "en-US", "kai^ ", "και ", "el-GR");
            Case("manual result is kept", "en-US", "hello^ ", "ηελλο ", "el-GR");
            Case("manual, turned back", "en-US", "kalhmera^^ ", "kalhmera ", "en-US");
            Select("selected phrase", "en-US", "|kalhmera ti kaneiw|", "καλημέρα τι κάνεις", "el-GR");
            Select("selected part", "el-GR", "Λέω |ηελλο ςορλδ| συχνά", "Λέω hello world συχνά", "en-US");
            Select("selected lines", "en-US", "|kalhmera\r\neimai edv|", "καλημέρα\r\nείμαι εδώ", "el-GR");
            string many = "";
            for (int i = 0; i < 40; i++) many += "kalhmera spiti ";
            Select("selected long text", "en-US", "|" + many + "|", many.Replace("kalhmera", "καλημέρα").Replace("spiti", "σπίτι"), "el-GR");
            Select("nothing selected", "en-US", "kalhmera", "kalhmera", "en-US");
            Select("already right", "el-GR", "|καλημέρα σε όλους|", "καλημέρα σε όλους", "el-GR");
            Select("selected in password field", "en-US", "|kalhmera|", "kalhmera", "en-US", secret);
            Case("url", "en-US", "www.spiti.gr/kalhmera ", "www.spiti.gr/kalhmera ", "en-US");
            Case("correct English", "en-US", "please send me the file ", "please send me the file ", "en-US");
            Case("correct Greek", "el-GR", "den j;erv ti na k;anv ", "δεν ξέρω τι να κάνω ", "el-GR");
            Case("password field", "en-US", "kalhmera ", "kalhmera ", "en-US", secret);
            Jump("focus moves inside a word", "kalh", "mera grafeio ", "kalh|mera γραφείο ");
            delay = 4;
            Case("very fast typing", "en-US", "kalhmera se oloyw ti nea ", "καλημέρα σε ολους τι νεα ", "el-GR");
            Case("very fast typing 2", "el-GR", "hello world this is a test ", "hello world this is a test ", "en-US");
        }
        catch (Exception e) { failed++; Console.WriteLine("STOPPED: " + e.Message); }
        form.BeginInvoke(new Action(form.Close));
    }

    [STAThread]
    static int Main(string[] args)
    {
        options = args.Length == 1 && args[0] == "--options";
        Console.OutputEncoding = Encoding.UTF8;
        us = LoadKeyboardLayout("00000409", 0x80);
        form = new Form { Text = "GreeklishSwitch typing test", Width = 700, Height = 260, TopMost = true, StartPosition = FormStartPosition.CenterScreen };
        box = new TextBox { Multiline = true, AcceptsReturn = true, Dock = DockStyle.Fill, Font = new System.Drawing.Font("Segoe UI", 16) };
        secret = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Bottom };
        form.Controls.Add(box); form.Controls.Add(secret);
        form.Shown += (s, e) => { handle = form.Handle; new Thread(Run) { IsBackground = true }.Start(); };
        Application.Run(form);
        Console.WriteLine(failed == 0 ? "ALL OK" : failed + " FAILED");
        return failed;
    }
}
