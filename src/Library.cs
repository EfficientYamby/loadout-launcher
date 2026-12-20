using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

class Game
{
    public string Name, Target, Icon, SteamId, StoreId, Category; // StoreId : Microsoft Store
    public bool Favorite, NotInstalled, Shared, GamePass, Epic; // Shared : partage familial Steam
    public string CoverUrl, About = "", Studio = ""; // About, Studio : fiche de secours (Epic)
    public string Source = "", Folder = "", Also = ""; // plateforme, dossier d'installation, autres plateformes où le jeu est disponible
    public string PendingBuild;  // mise à jour Steam pas encore installée, null sinon
    public bool NewUpdate;       // à signaler sur la carte
    public int Minutes;          // temps de jeu
    public DateTime? LastPlayed;
    public string Key { get { return Library.Key(Name); } }
}

// Trouve les jeux installés et gère jeux.txt / categories.txt.
static class Library
{
    public static string Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data"); // données personnelles
    static string ListFile { get { return Path.Combine(Dir, "jeux.txt"); } }
    static string CatFile { get { return Path.Combine(Dir, "categories.txt"); } }
    static string FavFile { get { return Path.Combine(Dir, "favoris.txt"); } }

    public static string Key(string name)
    {
        return new string(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    }

    public static string Clean(string name) { return Regex.Replace(name, "[™®©]", "").Trim(); }

    static List<string> Lines(string file)
    {
        return File.Exists(file) ? File.ReadAllLines(file).ToList() : new List<string>();
    }

    public static HashSet<string> Hidden = new HashSet<string>(); // jeux retirés de la liste

    public static List<Game> Load()
    {
        if (!File.Exists(ListFile))
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllLines(ListFile, new[] {
                "# Steam, Xbox, Epic, GOG, Ubisoft, EA and Riot games are found automatically. This file is for the others.",
                "# Add a game:  Name | target | icon (optional)     (or drop an .exe / shortcut on the window)",
                "# Example:  My game | \"C:\\Games\\My game\\game.exe\" -option",
                "# Folder to watch (Windows shortcuts that point inside it):  +C:\\Games",
                "# Hide a detected game:  -Exact name" }, Encoding.UTF8);
        }
        var games = new List<Game>();
        var hidden = new HashSet<string>();
        var folders = new List<string>();
        foreach (var raw in Lines(ListFile))
        {
            var line = raw.Trim();
            if (line == "" || line[0] == '#') continue;
            if (line[0] == '-') { hidden.Add(Key(line)); continue; }
            if (line[0] == '+') { folders.Add(line.Substring(1).Trim()); continue; }
            var p = line.Split('|').Select(x => x.Trim()).ToArray();
            if (p.Length < 2) continue;
            var exe = SplitTarget(p[1])[0];
            if (Regex.IsMatch(exe, @"^[A-Za-z]:\\") && !File.Exists(exe)) continue; // désinstallé
            games.Add(new Game { Name = p[0], Target = p[1], Icon = p.Length > 2 ? p[2] : exe, Folder = FolderOf(exe) });
        }

        var found = new List<Game>();
        // Une plateforme illisible ne doit pas empêcher d'afficher les autres.
        foreach (var scan in new Action<List<Game>>[] { Steam, Xbox, Epic, Gog, Uninstall, l => Shortcuts(l, folders) })
            try { scan(found); } catch (Exception e) { Log.Write(e); }

        foreach (var g in found)
        {
            g.Name = Clean(g.Name);
            var same = games.FirstOrDefault(x => x.Key == g.Key);
            if (same != null) AddPlace(same, g); else if (!hidden.Contains(g.Key)) games.Add(g);
        }
        Hidden = hidden;
        try { MarkUpdates(games); } catch (Exception e) { Log.Write(e); }
        try { SteamAccount.FillPlaytime(games); } catch (Exception e) { Log.Write(e); }
        try { Tracker.Fill(games); } catch (Exception e) { Log.Write(e); }
        ApplyChoices(games);
        return games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // Une mise à jour en attente est signalée pendant 5 jours. maj.txt retient quand on l'a vue : « appid | version | date ».
    static void MarkUpdates(List<Game> games)
    {
        var file = Path.Combine(Dir, "maj.txt");
        var before = Lines(file);
        var now = new List<string>();
        foreach (var g in games.Where(g => g.PendingBuild != null))
        {
            var start = g.SteamId + " | " + g.PendingBuild + " | ";
            var line = before.FirstOrDefault(l => l.StartsWith(start)) ?? start + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            DateTime seen;
            if (!DateTime.TryParseExact(line.Substring(start.Length), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out seen)) continue;
            g.NewUpdate = DateTime.Now - seen < TimeSpan.FromDays(5);
            now.Add(line);
        }
        if (!now.SequenceEqual(before)) File.WriteAllLines(file, now, Encoding.UTF8);
    }

    static string FolderOf(string exe) { return Regex.IsMatch(exe, @"^[A-Za-z]:\\") ? Path.GetDirectoryName(exe) : ""; }

    // « other » est le même jeu, trouvé ailleurs.
    static void AddPlace(Game g, Game other)
    {
        if (g.Source == "" && !other.NotInstalled) { g.Source = other.Source; if (other.Folder != "") g.Folder = other.Folder; }
        else if (other.Source != "" && other.Source != g.Source && !g.Also.Contains(other.Source)) g.Also += (g.Also == "" ? "" : ", ") + other.Source;
    }

    // Jeux disponibles mais pas installés : Steam, Epic, puis Game Pass. Un jeu présent à plusieurs endroits n’apparaît qu’une fois.
    public static List<Game> NotInstalled(List<Game> installed, bool online)
    {
        var games = new List<Game>();
        var known = new Dictionary<string, Game>();
        foreach (var g in installed) known[g.Key] = g;
        foreach (var source in new Func<bool, List<Game>>[] { o => SteamAccount.NotInstalled(installed, o), o => EpicAccount.Games(), o => GamePass.Games(installed, o) })
        {
            List<Game> list = null;
            try { list = source(online); }
            catch (Exception e)
            {
                Log.Write(e);
                // Hors ligne : on garde au moins ce qui est déjà connu.
                if (online) try { list = source(false); } catch (Exception e2) { Log.Write(e2); }
            }
            if (list == null) continue;
            foreach (var g in list.Where(g => !Hidden.Contains(g.Key)))
            {
                Game same;
                if (known.TryGetValue(g.Key, out same)) { AddPlace(same, g); continue; }
                known[g.Key] = g;
                games.Add(g);
            }
        }
        try { Tracker.Fill(games); } catch (Exception e) { Log.Write(e); }
        ApplyChoices(games);
        return games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static string Vdf(string text, string key)
    {
        return Regex.Match(text, "\"" + key + "\"\\s+\"(.*?)\"").Groups[1].Value;
    }

    public static string SteamRoot
    {
        get { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; }
    }

    static void Steam(List<Game> games)
    {
        var root = SteamRoot;
        if (root == null) return;
        var libs = File.ReadAllText(Path.Combine(root, @"steamapps\libraryfolders.vdf"));
        foreach (Match m in Regex.Matches(libs, "\"path\"\\s+\"(.*?)\""))
        {
            var apps = Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
            {
                var t = File.ReadAllText(f);
                var id = Vdf(t, "appid");
                if (id == "228980") continue; // Steamworks Redistributables
                var dir = Path.Combine(apps, "common", Vdf(t, "installdir"));
                if (!Directory.Exists(dir)) continue;
                games.Add(new Game { Name = Vdf(t, "name"), Target = "steam://rungameid/" + id, SteamId = id, Source = "Steam", Folder = dir,
                    PendingBuild = (int.Parse("0" + Vdf(t, "StateFlags")) & 2) != 0 ? Vdf(t, "TargetBuildID") : null });
            }
        }
    }

    static void Xbox(List<Game> games)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
        {
            if (k == null) return;
            foreach (var full in k.GetSubKeyNames())
            {
                string dir;
                using (var p = k.OpenSubKey(full)) dir = p.GetValue("PackageRootFolder") as string;
                if (dir == null || !File.Exists(Path.Combine(dir, "MicrosoftGame.config"))) continue;
                try
                {
                    var manifest = new XmlDocument();
                    manifest.Load(Path.Combine(dir, "AppxManifest.xml"));
                    var config = new XmlDocument();
                    config.Load(Path.Combine(dir, "MicrosoftGame.config"));
                    var app = (XmlElement)manifest.GetElementsByTagName("Application")[0];
                    var visuals = (XmlElement)config.GetElementsByTagName("ShellVisuals")[0];
                    var target = @"shell:AppsFolder\" + full.Split('_')[0] + "_" + full.Split('_').Last() + "!" + app.GetAttribute("Id");
                    games.Add(new Game { Name = visuals.GetAttribute("DefaultDisplayName").Replace(" - PC Edition", ""),
                        Target = target, Icon = target, Source = "Xbox", Folder = RealPath(dir) });
                }
                catch (Exception e) { Log.Write(e); }
            }
        }
    }

    // WindowsApps ne contient que des liens : le jeu est en fait dans X:\XboxGames\Nom\Content.
    static string RealPath(string dir)
    {
        var h = CreateFile(dir, 0, 7, IntPtr.Zero, 3, 0x02000000 /* ouvrir un dossier */, IntPtr.Zero);
        if (h == (IntPtr)(-1)) return dir;
        try
        {
            var s = new StringBuilder(1024);
            int n = GetFinalPathNameByHandle(h, s, s.Capacity, 0);
            if (n == 0 || n >= s.Capacity) return dir;
            var path = s.ToString().Replace(@"\\?\", "");
            return path.EndsWith(@"\Content") ? Path.GetDirectoryName(path) : path;
        }
        finally { CloseHandle(h); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFile(string name, int access, int share, IntPtr security, int create, int flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetFinalPathNameByHandle(IntPtr h, StringBuilder path, int size, int flags);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    static void Epic(List<Game> games)
    {
        var dir = @"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests";
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.GetFiles(dir, "*.item"))
        {
            var j = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
            Func<string, string> s = n => j.ContainsKey(n) ? Convert.ToString(j[n]) : "";
            if (s("LaunchExecutable") == "" || s("AppName") != s("MainGameAppName")) continue; // DLC, moteur...
            games.Add(new Game { Name = s("DisplayName"), Icon = Path.Combine(s("InstallLocation"), s("LaunchExecutable")).Replace('/', '\\'),
                Target = "com.epicgames.launcher://apps/" + s("CatalogNamespace") + "%3A" + s("CatalogItemId") + "%3A" + s("AppName") + "?action=launch&silent=true", Source = "Epic Games", Folder = s("InstallLocation").Replace('/', '\\') });
        }
    }

    static void Gog(List<Game> games)
    {
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games"))
        {
            if (k == null) return;
            foreach (var id in k.GetSubKeyNames())
                using (var g = k.OpenSubKey(id))
                {
                    var exe = g.GetValue("exe") as string;
                    if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) continue;
                    games.Add(new Game { Name = (string)g.GetValue("gameName"), Target = "\"" + exe + "\"", Icon = exe, Source = "GOG", Folder = Path.GetDirectoryName(exe) });
                }
        }
    }

    // Ubisoft, Riot et EA inscrivent leurs jeux dans la liste des programmes Windows.
    static void Uninstall(List<Game> games)
    {
        const string path = @"Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var root in new[] { Registry.LocalMachine.OpenSubKey(@"SOFTWARE\" + path),
            Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\" + path), Registry.CurrentUser.OpenSubKey(@"SOFTWARE\" + path) })
        {
            if (root == null) continue;
            foreach (var id in root.GetSubKeyNames())
                using (var k = root.OpenSubKey(id))
                {
                    Func<string, string> s = n => (k.GetValue(n) as string ?? "").Trim();
                    string icon = s("DisplayIcon").Trim('"').Replace('/', '\\'), loc = s("InstallLocation"), target = null, source = "";
                    if (id.StartsWith("Uplay Install "))
                    { target = "uplay://launch/" + id.Substring(14) + "/0"; source = "Ubisoft Connect"; }
                    else if (id.StartsWith("Riot Game ") && !id.Contains("Riot_Client") && s("UninstallString").Contains("--uninstall-patchline"))
                    { target = s("UninstallString").Replace("--uninstall-", "--launch-"); source = "Riot Games"; }
                    else if (loc != "" && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon)
                             && File.Exists(Path.Combine(loc, @"__Installer\installerdata.xml")))
                    { target = "\"" + icon + "\""; source = "EA app"; }
                    if (target != null && s("DisplayName") != "")
                        games.Add(new Game { Name = s("DisplayName"), Target = target, Icon = icon, Source = source,
                            Folder = loc != "" ? loc.Replace('/', '\\').TrimEnd('\\') : FolderOf(icon) });
                }
            root.Dispose();
        }
    }

    // Raccourcis du bureau et du menu Démarrer qui pointent vers un dossier de jeux (lignes « + » de jeux.txt).
    static void Shortcuts(List<Game> games, List<string> folders)
    {
        if (folders.Count == 0) return;
        foreach (var place in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
            foreach (var f in Files(Environment.GetFolderPath(place)))
            {
                string exe, args;
                ReadLink(f, out exe, out args);
                if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) continue;
                if (Path.GetFileName(exe).StartsWith("unins", StringComparison.OrdinalIgnoreCase)) continue;
                if (!folders.Any(d => exe.StartsWith(d.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) continue;
                games.Add(new Game { Name = Path.GetFileNameWithoutExtension(f), Target = ("\"" + exe + "\" " + args).Trim(), Icon = exe, Folder = FolderOf(exe) });
            }
    }

    static IEnumerable<string> Files(string dir)
    {
        var all = new List<string>();
        try
        {
            all.AddRange(Directory.GetFiles(dir, "*.lnk"));
            foreach (var d in Directory.GetDirectories(dir)) all.AddRange(Files(d));
        }
        catch (UnauthorizedAccessException) { } // dossier protégé
        return all;
    }

    static void ReadLink(string file, out string exe, out string args)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link = shell.CreateShortcut(file);
        exe = link.TargetPath ?? "";
        args = link.Arguments ?? "";
    }

    // "C:\x y.exe" -args  =>  [exe, args] ; sans guillemets, tout est la cible.
    static string[] SplitTarget(string t)
    {
        var m = Regex.Match(t, "^\"([^\"]+)\"\\s*(.*)$");
        return m.Success ? new[] { m.Groups[1].Value, m.Groups[2].Value } : new[] { t, "" };
    }

    public static void Launch(Game g)
    {
        var t = SplitTarget(g.Target);
        if (t[0].StartsWith("shell:")) { Process.Start("explorer.exe", t[0]); return; }
        var info = new ProcessStartInfo(t[0], t[1]) { UseShellExecute = true };
        if (File.Exists(t[0])) info.WorkingDirectory = Path.GetDirectoryName(t[0]);
        Process.Start(info);
    }

    // Ajoute un .exe, .lnk ou .url déposé sur la fenêtre.
    public static void Add(string file)
    {
        string target = "\"" + file + "\"", icon = null;
        var ext = Path.GetExtension(file).ToLowerInvariant();
        if (ext == ".lnk")
        {
            string exe, args;
            ReadLink(file, out exe, out args);
            if (exe != "") target = ("\"" + exe + "\" " + args).Trim();
        }
        else if (ext == ".url")
        {
            foreach (var l in File.ReadAllLines(file))
            {
                if (l.StartsWith("URL=")) target = l.Substring(4);
                if (l.StartsWith("IconFile=")) icon = l.Substring(9);
            }
        }
        else if (ext != ".exe") return;
        var lines = Lines(ListFile);
        lines.Add(Path.GetFileNameWithoutExtension(file) + " | " + target + (icon == null ? "" : " | " + icon));
        File.WriteAllLines(ListFile, lines, Encoding.UTF8);
    }

    public static void Remove(Game g)
    {
        var lines = Lines(ListFile);
        lines.RemoveAll(l => l.Contains("|") && !l.StartsWith("#") && Key(l.Split('|')[0]) == g.Key);
        lines.Add("-" + g.Name); // sinon la détection automatique le remettrait
        File.WriteAllLines(ListFile, lines, Encoding.UTF8);
    }

    // Catégories et favoris enregistrés.
    public static void ApplyChoices(List<Game> games)
    {
        var cats = Categories();
        var favs = new HashSet<string>(Lines(FavFile).Select(Key));
        foreach (var g in games)
        {
            string cat;
            if (cats.TryGetValue(g.Key, out cat)) g.Category = cat;
            g.Favorite = favs.Contains(g.Key);
        }
    }

    // options.txt n'existe que si les jeux non installés sont masqués.
    public static bool HideNotInstalled
    {
        get { return File.Exists(Path.Combine(Dir, "options.txt")); }
        set
        {
            var file = Path.Combine(Dir, "options.txt");
            if (value) File.WriteAllText(file, "masquer les jeux non installés", Encoding.UTF8); else File.Delete(file);
        }
    }

    static Dictionary<string, string> Categories()
    {
        var d = new Dictionary<string, string>();
        foreach (var l in Lines(CatFile))
        {
            var p = l.Split('|');
            if (p.Length == 2 && !l.StartsWith("#")) d[Key(p[0])] = p[1].Trim();
        }
        return d;
    }

    public static void SetFavorite(Game g, bool favorite)
    {
        g.Favorite = favorite;
        var lines = Lines(FavFile);
        lines.RemoveAll(l => Key(l) == g.Key);
        if (favorite) lines.Add(g.Name);
        File.WriteAllLines(FavFile, lines, Encoding.UTF8);
    }

    public static void SetCategory(Game g, string category)
    {
        g.Category = category;
        var lines = Lines(CatFile);
        lines.RemoveAll(l => Key(l.Split('|')[0]) == g.Key);
        lines.Add(g.Name + " | " + category);
        File.WriteAllLines(CatFile, lines, Encoding.UTF8);
    }
}
