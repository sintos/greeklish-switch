using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace GreeklishSwitch
{
    /// <summary>Excluded apps and ignored words, kept in settings.json next to the program.</summary>
    class Settings
    {
        class Data { public List<string> ExcludedApps { get; set; } public List<string> IgnoredWords { get; set; } }

        static readonly string[] DefaultApps =
        {
            // terminals
            "windowsterminal", "openconsole", "conhost", "cmd", "powershell", "pwsh", "mintty", "wezterm-gui", "alacritty", "putty", "kitty",
            // remote desktops and virtual machines
            "mstsc", "msrdc", "anydesk", "teamviewer", "rustdesk", "vmware", "vmware-view", "vmconnect", "virtualboxvm"
        };

        public static readonly string FilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");

        readonly object gate = new object();
        HashSet<string> apps = new HashSet<string>(DefaultApps);
        HashSet<string> words = new HashSet<string>();

        /// <summary>Reads the file; keeps the current values and returns the error if it is not valid.</summary>
        public string Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return Save();
                var d = new JavaScriptSerializer().Deserialize<Data>(File.ReadAllText(FilePath, Encoding.UTF8));
                if (d == null) return "Το settings.json είναι άδειο.";
                lock (gate)
                {
                    apps = Normalize(d.ExcludedApps);
                    words = Normalize(d.IgnoredWords);
                }
                return null;
            }
            catch (Exception e) { return e.Message; }
        }

        static HashSet<string> Normalize(List<string> list)
        {
            var set = new HashSet<string>();
            foreach (string s in list ?? new List<string>())
            {
                if (s == null) continue;
                string v = s.Trim().ToLowerInvariant();
                if (v.EndsWith(".exe")) v = v.Substring(0, v.Length - 4);
                if (v != "") set.Add(v);
            }
            return set;
        }

        string Save()
        {
            var sb = new StringBuilder("{\r\n");
            lock (gate)
            {
                Append(sb, "ExcludedApps", apps); sb.Append(",\r\n");
                Append(sb, "IgnoredWords", words); sb.Append("\r\n}\r\n");
            }
            try { File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false)); return null; }
            catch (Exception e) { return e.Message; }
        }

        static void Append(StringBuilder sb, string name, HashSet<string> set)
        {
            var js = new JavaScriptSerializer();
            var list = new List<string>(set);
            list.Sort(StringComparer.Ordinal);
            sb.Append("  \"" + name + "\": [");
            for (int i = 0; i < list.Count; i++) sb.Append(i == 0 ? "\r\n    " : ",\r\n    ").Append(js.Serialize(list[i]));
            sb.Append(list.Count == 0 ? "]" : "\r\n  ]");
        }

        public bool IsExcluded(string app) { lock (gate) return apps.Contains(app); }
        public bool IsIgnored(string word) { lock (gate) return words.Contains(word); }

        public string IgnoreWord(string word)
        {
            lock (gate) words.Add(word.ToLowerInvariant());
            return Save();
        }

        public string ToggleApp(string app)
        {
            lock (gate) if (!apps.Remove(app)) apps.Add(app);
            return Save();
        }
    }
}
