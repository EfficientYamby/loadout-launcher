using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

// Mise à jour depuis les versions publiées sur GitHub.
class Update
{
    static string api = "https://api.github.com/repos/" + Build.Repo + "/releases/latest";

    // Discord prend « Loadout.exe » pour un vieux jeu du même nom et ouvre son overlay par-dessus : l'exe a changé de nom.
    // Chaque version publie aussi une copie « Loadout.exe », que les versions 1.0 à 1.2 savent télécharger.
    public const string Name = "LoadoutLauncher.exe", OldName = "Loadout.exe";

    public string Version, Url, Sha256;

    static string Exe { get { return typeof(Update).Assembly.Location; } }

    // null si l'app est à jour, ou compilée à la main.
    public static Update Check()
    {
        Version mine, latest;
        if (Build.Repo == "" || !System.Version.TryParse(Build.Version, out mine)) return null;
        var r = Covers.Get(api);
        var tag = ((string)r["tag_name"]).TrimStart('v');
        if (!System.Version.TryParse(tag, out latest) || latest <= mine) return null;
        var assets = ((ArrayList)r["assets"]).Cast<Dictionary<string, object>>().ToList();
        var asset = assets.FirstOrDefault(a => (string)a["name"] == Name) ?? assets.FirstOrDefault(a => (string)a["name"] == OldName);
        if (asset == null) return null;
        var digest = asset.ContainsKey("digest") ? asset["digest"] as string ?? "" : "";
        return new Update { Version = tag, Url = (string)asset["browser_download_url"], Sha256 = digest.Replace("sha256:", "") };
    }

    // Télécharge la nouvelle version, la vérifie et prend la place de l'exe actuel.
    public void Install()
    {
        var fresh = Exe + ".nouveau";
        Covers.DownloadRaw(Url, fresh);
        string hash;
        using (var sha = SHA256.Create())
        using (var f = File.OpenRead(fresh)) hash = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "");
        if (!hash.Equals(Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(fresh);
            throw new InvalidDataException(L.T("Le fichier téléchargé est incomplet ou modifié : mise à jour annulée."));
        }
        // Windows interdit d'écraser un exe ouvert, mais permet de le renommer.
        var old = Exe + "." + DateTime.Now.Ticks + ".ancien";
        File.Move(Exe, old);
        try { File.Move(fresh, Exe); }
        catch { File.Move(old, Exe); throw; }
    }

    public static void Restart() { Process.Start(Exe); }

    public static void CleanUp()
    {
        foreach (var name in new[] { Name, OldName })
            foreach (var f in Directory.GetFiles(Path.GetDirectoryName(Exe), name + ".*.ancien"))
                try { File.Delete(f); }
                catch (IOException) { } // encore utilisé par le suivi d'un jeu : au prochain lancement
                catch (UnauthorizedAccessException) { }
    }

    // Bureau, menu Démarrer et barre des tâches.
    public static string[] ShortcutFolders
    {
        get
        {
            return new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch") };
        }
    }

    // Prend le nouveau nom et met à jour les raccourcis qui visaient l'ancien. Renvoie le nouveau chemin, ou null si rien n'a changé.
    public static string Rename(string[] folders)
    {
        var exe = Exe;
        if (!Path.GetFileName(exe).Equals(OldName, StringComparison.OrdinalIgnoreCase)) return null;
        var target = Path.Combine(Path.GetDirectoryName(exe), Name);
        if (File.Exists(target)) return null;
        File.Move(exe, target);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach (var f in folders.Where(Directory.Exists).SelectMany(Links))
            try
            {
                dynamic link = shell.CreateShortcut(f);
                if (!string.Equals((string)link.TargetPath, exe, StringComparison.OrdinalIgnoreCase)) continue;
                link.TargetPath = target;
                link.IconLocation = target + ",0";
                link.Save();
            }
            catch (Exception e) { Log.Write(e); } // raccourci protégé ou abîmé : il suffira de le refaire
        return target;
    }

    static IEnumerable<string> Links(string dir)
    {
        var all = new List<string>();
        try
        {
            all.AddRange(Directory.GetFiles(dir, "*.lnk"));
            foreach (var d in Directory.GetDirectories(dir)) all.AddRange(Links(d));
        }
        catch (UnauthorizedAccessException) { }
        return all;
    }
}
