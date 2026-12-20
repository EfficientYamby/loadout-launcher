using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

// Fiche d'un jeu, prise sur Steam ou le Microsoft Store puis gardée dans le dossier « fiches », une par langue.
class Sheet
{
    public string Description = "", Genres = "", Modes = "", Studio = "", Date = "";
    public int Score, Reviews; // Score : % d'avis positifs sur Steam
    public double Stars;       // note sur 5 du Microsoft Store
    public List<string> Shots = new List<string>(); // la première sert aussi de fond

    static string PathOf(Game g, string end) { return Path.Combine(Library.Dir, "fiches", g.Key + end); }

    // null si le jeu est introuvable ; lève une WebException hors ligne.
    public static Sheet Load(Game g)
    {
        var file = PathOf(g, L.Current.Code == "fr" ? ".json" : "." + L.Current.Code + ".json");
        var json = new JavaScriptSerializer();
        if (File.Exists(file)) return json.Deserialize<Sheet>(File.ReadAllText(file));

        Sheet s = null;
        if (g.StoreId != null) s = GamePass.SheetOf(g.StoreId);
        if (s == null) s = OfSteam(g);
        if (s == null && g.About != "") s = new Sheet { Description = g.About, Studio = g.Studio };
        if (s == null) return null;
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, json.Serialize(s), Encoding.UTF8);
        return s;
    }

    static Sheet OfSteam(Game g)
    {
        var id = g.SteamId ?? Covers.FindId(g);
        if (id == null) return null;
        var app = (Dictionary<string, object>)Covers.Get("https://store.steampowered.com/api/appdetails?l=" + L.Current.Steam + "&cc=" + L.Country + "&appids=" + id)[id];
        if (!(bool)app["success"]) return null;
        var d = (Dictionary<string, object>)app["data"];
        var s = new Sheet
        {
            Description = WebUtility.HtmlDecode(d["short_description"] as string ?? ""),
            Genres = Join(d, "genres", 4),
            Modes = Join(d, "categories", 4, IsMode),
            Studio = d.ContainsKey("developers") ? string.Join(", ", ((ArrayList)d["developers"]).Cast<string>().Take(2)) : "",
            Date = (string)((Dictionary<string, object>)d["release_date"])["date"]
        };
        if (d.ContainsKey("screenshots"))
            s.Shots = ((ArrayList)d["screenshots"]).Cast<Dictionary<string, object>>().Take(4).Select(x => (string)x["path_full"]).ToList();

        var item = Covers.Item(id, "\"include_reviews\":true");
        if (item.ContainsKey("reviews"))
        {
            var r = (Dictionary<string, object>)item["reviews"];
            if (r.ContainsKey("summary_filtered"))
            {
                r = (Dictionary<string, object>)r["summary_filtered"];
                s.Reviews = Convert.ToInt32(r["review_count"]);
                s.Score = Convert.ToInt32(r["percent_positive"]);
            }
        }

        return s;
    }

    // Garde « Solo, Coopération, JcJ, MMO... » et écarte « Succès Steam, Partage familial... ».
    static bool IsMode(Dictionary<string, object> c)
    {
        return new[] { 1, 2, 9, 20, 36, 37, 38, 39, 47, 48, 49 }.Contains(Convert.ToInt32(c["id"]));
    }

    static string Join(Dictionary<string, object> d, string key, int max, Func<Dictionary<string, object>, bool> keep = null)
    {
        if (!d.ContainsKey(key)) return "";
        return string.Join(", ", ((ArrayList)d[key]).Cast<Dictionary<string, object>>().Where(x => keep == null || keep(x)).Take(max).Select(x => (string)x["description"]));
    }

    public string ShotFile(Game g, int i)
    {
        var file = PathOf(g, "-" + i + ".jpg");
        if (!File.Exists(file)) Covers.Download(Shots[i], file);
        return file;
    }
}
