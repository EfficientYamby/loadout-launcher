using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

// Fiche d'un jeu, prise sur le magasin Steam puis gardée dans le dossier « fiches ».
class Sheet
{
    public string Description = "", Genres = "", Modes = "", Studio = "", Date = "";
    public int Score, Reviews;
    public List<string> Shots = new List<string>(); // la première sert aussi de fond

    static string PathOf(Game g, string end) { return Path.Combine(Library.Dir, "fiches", g.Key + end); }

    // null si le jeu est introuvable ; lève une WebException hors ligne.
    public static Sheet Load(Game g)
    {
        var file = PathOf(g, ".json");
        var json = new JavaScriptSerializer();
        if (File.Exists(file)) return json.Deserialize<Sheet>(File.ReadAllText(file));

        var id = g.SteamId ?? Covers.FindId(g);
        if (id == null) return null;
        var app = (Dictionary<string, object>)Covers.Get("https://store.steampowered.com/api/appdetails?l=french&cc=FR&appids=" + id)[id];
        if (!(bool)app["success"]) return null;
        var d = (Dictionary<string, object>)app["data"];
        var s = new Sheet
        {
            Description = WebUtility.HtmlDecode(d["short_description"] as string ?? ""),
            Genres = Join(d, "genres", 4),
            Modes = string.Join(", ", Join(d, "categories", 50).Split(new[] { ", " }, StringSplitOptions.None).Where(IsMode).Take(4)),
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

        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, json.Serialize(s), Encoding.UTF8);
        return s;
    }

    // Garde « Solo, Coopération... » et écarte « Succès Steam, Partage familial... ».
    static bool IsMode(string c)
    {
        return new[] { "Solo", "Multijoueur", "Coop", "PvP", "JcJ", "MMO" }.Any(c.StartsWith);
    }

    static string Join(Dictionary<string, object> d, string key, int max)
    {
        if (!d.ContainsKey(key)) return "";
        return string.Join(", ", ((ArrayList)d[key]).Cast<Dictionary<string, object>>().Take(max).Select(x => (string)x["description"]));
    }

    public string ShotFile(Game g, int i)
    {
        var file = PathOf(g, "-" + i + ".jpg");
        if (!File.Exists(file)) Covers.Download(Shots[i], file);
        return file;
    }
}
