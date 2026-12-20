using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Compte le temps des jeux hors Steam. Au lancement d'un jeu, une copie sans fenêtre de l'app
// (« Loadout.exe --suivi ») attend le jeu, note sa durée dans temps.txt, puis s'arrête avec lui.
static class Tracker
{
    static string TimeFile { get { return Path.Combine(Library.Dir, "temps.txt"); } }

    public static void Start(Game g)
    {
        // Xbox : nom du paquet ; sinon : dossier de l'exécutable du jeu.
        string where;
        if (g.Target.StartsWith(@"shell:AppsFolder\")) where = g.Target.Substring(17).Split('!')[0];
        else if (g.Icon != null && g.Icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) where = Path.GetDirectoryName(g.Icon);
        else return;
        Process.Start(typeof(Tracker).Assembly.Location, "--suivi \"" + g.Name + "\" \"" + where + "\"");
    }

    public static void Run(string name, string where)
    {
        bool first;
        using (new Mutex(true, "Jeux-suivi-" + Library.Key(name), out first))
        {
            if (!first) return; // ce jeu est déjà suivi
            var clock = Stopwatch.StartNew();
            double pending = 0;
            bool seen = false;
            TimeSpan last = clock.Elapsed, alive = clock.Elapsed;
            while (true)
            {
                bool running = Running(where);
                var now = clock.Elapsed;
                if (running)
                {
                    // Plafonné : une mise en veille du PC ne compte pas comme du jeu.
                    if (seen) pending += Math.Min(30, (now - last).TotalSeconds);
                    seen = true;
                    alive = now;
                }
                if (pending >= 60 || !running && pending > 0) { Add(name, (int)pending); pending = 0; }
                // Laisse 30 min à une mise à jour avant le jeu, et 30 s à un jeu qui se relance.
                if (!running && now - alive > (seen ? TimeSpan.FromSeconds(30) : TimeSpan.FromMinutes(30))) return;
                last = now;
                Thread.Sleep(5000);
            }
        }
    }

    static bool Running(string where)
    {
        bool folder = where.Contains("\\");
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                var h = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, p.Id);
                if (h == IntPtr.Zero) continue;
                try
                {
                    var s = new StringBuilder(1024);
                    int n = s.Capacity;
                    if (folder
                        ? QueryFullProcessImageName(h, 0, s, ref n) && s.ToString().StartsWith(where.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)
                        : GetPackageFamilyName(h, ref n, s) == 0 && s.ToString().Equals(where, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                finally { CloseHandle(h); }
            }
        return false;
    }

    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder s, ref int n);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackageFamilyName(IntPtr h, ref int n, StringBuilder s);

    // temps.txt : Nom | secondes | dernière partie
    static Dictionary<string, string[]> Read()
    {
        var d = new Dictionary<string, string[]>();
        if (File.Exists(TimeFile))
            foreach (var l in File.ReadAllLines(TimeFile))
            {
                var p = l.Split('|').Select(x => x.Trim()).ToArray();
                if (p.Length == 3) d[Library.Key(p[0])] = p;
            }
        return d;
    }

    static void Add(string name, int seconds)
    {
        using (var m = new Mutex(false, "Jeux-temps"))
        {
            m.WaitOne();
            try
            {
                var d = Read();
                string[] p;
                int total = d.TryGetValue(Library.Key(name), out p) ? int.Parse(p[1]) : 0;
                d[Library.Key(name)] = new[] { name, (total + seconds).ToString(), DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
                File.WriteAllLines(TimeFile, d.Values.Select(x => string.Join(" | ", x)), Encoding.UTF8);
            }
            finally { m.ReleaseMutex(); }
        }
    }

    public static void Fill(IEnumerable<Game> games)
    {
        var d = Read();
        foreach (var g in games)
        {
            string[] p;
            if (g.SteamId != null || !d.TryGetValue(g.Key, out p)) continue;
            g.Minutes = int.Parse(p[1]) / 60;
            g.LastPlayed = DateTime.ParseExact(p[2], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }
    }
}
