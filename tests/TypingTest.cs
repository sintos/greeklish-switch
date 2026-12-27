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
    static void Press(int vk, params int[] mods)
    {
        foreach (int m in mods) Send(m, false);
        Send(vk, false); Send(vk, true);
        foreach (int m in mods) Send(m, true);
        Thread.Sleep(delay);
    }
    /// <summary>Οι χαρακτήρες είναι πλήκτρα διάταξης ΗΠΑ. '\b' Backspace, '\n' Enter, '\t' Tab, '^' Ctrl+Alt+Space.</summary>
    static void Keys(string s)
    {
        foreach (char c in s)
        {
            if (c == '\b') Press(8);
            else if (c == '\n') Press(13);
            else if (c == '\t') Press(9);
            else if (c == '^') { Press(0x20, 0xA2, 0xA4); Thread.Sleep(150); }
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

    static void Run()
    {
        try
        {
            Thread.Sleep(500);
            Ui(() => { form.Activate(); return SetForegroundWindow(handle); });
            Thread.Sleep(500);
            Case("en to el", "en-US", "kalhmera ", "καλημέρα ", "el-GR");
            Case("el to en", "el-GR", "hello world ", "hello world ", "en-US");
            Case("continues in new language", "en-US", "kalhmera se ;oloyw ", "καλημέρα σε όλους ", "el-GR");
            Case("ambiguous first word", "en-US", "kai eimai ", "και είμαι ", "el-GR");
            Case("capital W in Greek", "el-GR", "What is World ", "What is World ", "en-US");
            Case("enter", "en-US", "kalhmera\n", "καλημέρα|", "el-GR");
            Case("punctuation", "en-US", "kalhmera, ", "καλημέρα, ", "el-GR");
            Case("undo", "en-US", "spiti \b", "spiti ", "en-US");
            Case("undone word is remembered", "en-US", "spiti ", "spiti ", "en-US");
            Case("typo fixed with backspace", "en-US", "kalhmw\bera ", "καλημέρα ", "el-GR");
            Case("accent removed with backspace", "el-GR", "kal;a\ba ", "καλα ", "el-GR");
            Case("manual, after space", "en-US", "kai ^", "και ", "el-GR");
            Case("manual, twice", "en-US", "kai ^^", "kai ", "en-US");
            Case("manual, no space yet", "en-US", "kai^ ", "και ", "el-GR");
            Case("manual result is kept", "en-US", "hello^ ", "ηελλο ", "el-GR");
            Case("url", "en-US", "www.spiti.gr/kalhmera ", "www.spiti.gr/kalhmera ", "en-US");
            Case("correct English", "en-US", "please send me the file ", "please send me the file ", "en-US");
            Case("correct Greek", "el-GR", "den j;erv ti na k;anv ", "δεν ξέρω τι να κάνω ", "el-GR");
            Case("password field", "en-US", "kalhmera ", "kalhmera ", "en-US", secret);
            delay = 4;
            Case("very fast typing", "en-US", "kalhmera se oloyw ti nea ", "καλημέρα σε ολους τι νεα ", "el-GR");
            Case("very fast typing 2", "el-GR", "hello world this is a test ", "hello world this is a test ", "en-US");
        }
        catch (Exception e) { failed++; Console.WriteLine("STOPPED: " + e.Message); }
        form.BeginInvoke(new Action(form.Close));
    }

    [STAThread]
    static int Main()
    {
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
