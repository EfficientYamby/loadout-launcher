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
        var asset = ((ArrayList)r["assets"]).Cast<Dictionary<string, object>>().FirstOrDefault(a => (string)a["name"] == "Loadout.exe");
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
        foreach (var f in Directory.GetFiles(Path.GetDirectoryName(Exe), Path.GetFileName(Exe) + ".*.ancien"))
            try { File.Delete(f); }
            catch (IOException) { } // encore utilisé par le suivi d'un jeu : au prochain lancement
            catch (UnauthorizedAccessException) { }
    }
}
