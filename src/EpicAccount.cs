using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Bibliothèque Epic Games, lue dans le cache que le lanceur Epic écrit quand on y est connecté.
static class EpicAccount
{
    const string CacheFile = @"C:\ProgramData\Epic\EpicGamesLauncher\Data\Catalog\catcache.bin";

    public static List<Game> Games()
    {
        var games = new List<Game>();
        if (!File.Exists(CacheFile)) return games;
        var text = Encoding.UTF8.GetString(Convert.FromBase64String(File.ReadAllText(CacheFile)));
        var items = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<ArrayList>(text);
        foreach (var i in items.OfType<Dictionary<string, object>>())
        {
            Func<string, string> s = n => i.ContainsKey(n) ? i[n] as string ?? "" : "";
            var release = List(i, "releaseInfo").FirstOrDefault(r => r.ContainsKey("appId"));
            var main = i.ContainsKey("mainGameItem") ? i["mainGameItem"] as Dictionary<string, object> : null;
            if (release == null || main != null && main.ContainsKey("id") && (string)main["id"] != "") continue; // contenu additionnel
            if (!List(i, "categories").Any(c => (string)c["path"] == "games")) continue; // moteur, logiciels...
            if (Regex.IsMatch(s("title"), @"Soundtrack|Art ?book|Wallpaper| Content$|Beta\)?$", RegexOptions.IgnoreCase)) continue;
            var image = List(i, "keyImages").FirstOrDefault(k => (string)k["type"] == "DieselGameBoxTall");
            games.Add(new Game { Name = Library.Clean(s("title")), Source = "Epic Games", NotInstalled = true, Epic = true, About = s("description"), Studio = s("developer"),
                CoverUrl = image == null ? "" : (string)image["url"] + "?w=600&h=800&resize=1",
                Target = "com.epicgames.launcher://apps/" + s("namespace") + "%3A" + s("id") + "%3A" + release["appId"] + "?action=install" });
        }
        return games;
    }

    static IEnumerable<Dictionary<string, object>> List(Dictionary<string, object> d, string key)
    {
        return d.ContainsKey(key) && d[key] is ArrayList ? ((ArrayList)d[key]).OfType<Dictionary<string, object>>() : new Dictionary<string, object>[0];
    }
}
