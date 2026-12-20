using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Jeux du PC Game Pass. L'abonnement est lu dans les fichiers locaux de l'app Xbox, la liste vient du catalogue de Microsoft.
static class GamePass
{
    public class Entry { public string Name, Category, Image, Family; } // Family : nom du paquet Windows une fois installé
    public class Catalog
    {
        public string Day = "";
        public List<string> Ids = new List<string>();
        public Dictionary<string, Entry> Games = new Dictionary<string, Entry>();
    }

    // « Tous les jeux PC » et « EA Play », inclus tous les deux dans l'abonnement PC.
    static readonly string[] Lists = { "fdd9e2a7-0fee-49f6-ad69-4354098401ff", "1d33fbb9-b895-4732-a8ca-a55c8b99fa2c" };

    static string CatalogFile { get { return Path.Combine(Library.Dir, "gamepass.json"); } }

    public static List<Game> Games(List<Game> installed, bool online)
    {
        var games = new List<Game>();
        if (!Subscribed()) return games;
        var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        var catalog = File.Exists(CatalogFile) ? json.Deserialize<Catalog>(File.ReadAllText(CatalogFile)) : new Catalog();
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        if (online && catalog.Day != today)
        {
            var ids = Lists.SelectMany(ListIds).Distinct().ToList();
            var missing = ids.Where(id => !catalog.Games.ContainsKey(id)).ToList();
            var groups = missing.Select((id, i) => new { id, i }).GroupBy(x => x.i / 20, x => x.id).ToList();
            foreach (var p in groups.AsParallel().WithDegreeOfParallelism(4).SelectMany(g => Products(g, "en-us")))
                catalog.Games[(string)p["ProductId"]] = Read(p);
            catalog.Ids = ids;
            catalog.Day = today;
            File.WriteAllText(CatalogFile, json.Serialize(catalog), Encoding.UTF8);
        }
        foreach (var id in catalog.Ids)
        {
            Entry e;
            if (!catalog.Games.TryGetValue(id, out e)) continue; // pas vendu dans ce pays
            var g = new Game { Name = e.Name, StoreId = id, Target = "msxbox://game/?productId=" + id, Category = e.Category,
                CoverUrl = e.Image, Source = "PC Game Pass", NotInstalled = true, GamePass = true };
            var here = installed.FirstOrDefault(x => x.SteamId == null
                && (x.Key == g.Key || e.Family != "" && x.Target.StartsWith(@"shell:AppsFolder\" + e.Family + "!", StringComparison.OrdinalIgnoreCase)));
            if (here == null) games.Add(g);
            else { here.StoreId = id; here.GamePass = true; }
        }
        return games;
    }

    static IEnumerable<string> ListIds(string list)
    {
        return Covers.Get<ArrayList>("https://catalog.gamepass.com/sigls/v2?language=en-us&market=" + L.Country + "&id=" + list)
            .Cast<Dictionary<string, object>>().Where(x => x.ContainsKey("id")).Select(x => (string)x["id"]);
    }

    static List<Dictionary<string, object>> Products(IEnumerable<string> ids, string languages)
    {
        return List(Covers.Get("https://displaycatalog.mp.microsoft.com/v7.0/products?market=" + L.Country + "&languages=" + languages
            + "&bigIds=" + string.Join(",", ids)), "Products");
    }

    static List<Dictionary<string, object>> List(Dictionary<string, object> d, string key)
    {
        object v;
        return d.TryGetValue(key, out v) && v is ArrayList ? ((ArrayList)v).OfType<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
    }

    static string Text(Dictionary<string, object> d, string key)
    {
        object v;
        return d.TryGetValue(key, out v) ? v as string ?? "" : "";
    }

    static List<string> Images(Dictionary<string, object> texts, string purpose, string size)
    {
        return List(texts, "Images").Where(i => Text(i, "ImagePurpose") == purpose).Select(i =>
        {
            var u = Text(i, "Uri");
            return (u.StartsWith("//") ? "https:" + u : u) + size;
        }).ToList();
    }

    static Entry Read(Dictionary<string, object> p)
    {
        var texts = List(p, "LocalizedProperties")[0];
        var props = (Dictionary<string, object>)p["Properties"];
        var kinds = props.ContainsKey("Categories") && props["Categories"] is ArrayList
            ? ((ArrayList)props["Categories"]).OfType<string>().ToList() : new List<string> { Text(props, "Category") };
        return new Entry { Name = CleanName(Text(texts, "ProductTitle")), Category = CategoryOf(kinds, Attributes(props)),
            Image = Images(texts, "Poster", "?w=600&h=900&q=85").FirstOrDefault() ?? "", Family = Text(props, "PackageFamilyName") };
    }

    // « Avowed Standard Edition », « F1 25 - PC »... : même nom que sur les autres plateformes, pour repérer les doublons.
    static string CleanName(string name)
    {
        return Regex.Replace(Library.Clean(name), @"(\s*\((Game Preview|PC|Windows)\)|\s*[-–:]\s*(PC|Windows)( Edition)?|\s+for (PC|Windows)( 10)?|\s*[-–:]?\s+Standard Edition)+$", "");
    }

    static HashSet<string> Attributes(Dictionary<string, object> props)
    {
        return new HashSet<string>(List(props, "Attributes").Select(a => Text(a, "Name")));
    }

    static string CategoryOf(List<string> kinds, HashSet<string> attributes)
    {
        foreach (var k in kinds)
            switch (k)
            {
                case "Shooter": return "Tir";
                case "Racing & flying": return "Course & conduite";
                case "Role playing": return "RPG";
                case "Simulation": case "Strategy": return "Gestion & simulation";
            }
        if (kinds.Any(k => k == "Action & adventure" || k == "Platformer" || k == "Fighting" || k == "Classics")) return "Action & aventure";
        return attributes.Contains("XblOnlineCoop") || attributes.Contains("XblLocalCoop") ? "Coop entre amis" : "Autres";
    }

    // Fiche prise sur le Microsoft Store.
    public static Sheet SheetOf(string id)
    {
        var p = Products(new[] { id }, L.Current.Ms + ",en-us").FirstOrDefault();
        if (p == null) return null;
        var texts = List(p, "LocalizedProperties")[0];
        var attributes = Attributes((Dictionary<string, object>)p["Properties"]);
        var s = new Sheet { Description = Text(texts, "ShortDescription"), Studio = Text(texts, "DeveloperName") };
        if (s.Description == "") s.Description = Text(texts, "ProductDescription").Trim().Split('\n')[0].Trim();
        if (s.Studio == "") s.Studio = Text(texts, "PublisherName");
        var modes = new List<string>();
        if (attributes.Contains("SinglePlayer")) modes.Add(L.T("Solo"));
        if (attributes.Contains("XblOnlineMultiPlayer")) modes.Add(L.T("Multijoueur en ligne"));
        if (attributes.Contains("XblOnlineCoop")) modes.Add(L.T("Coopération en ligne"));
        if (attributes.Contains("XblLocalCoop")) modes.Add(L.T("Coopération locale"));
        s.Modes = string.Join(", ", modes);
        var market = List(p, "MarketProperties").FirstOrDefault();
        if (market != null)
        {
            DateTime date;
            if (DateTime.TryParse(Text(market, "OriginalReleaseDate"), out date) && date.Year > 1980) s.Date = date.ToString("d MMM yyyy", L.Culture);
            var usage = List(market, "UsageData").FirstOrDefault(u => Text(u, "AggregateTimeSpan") == "AllTime");
            if (usage != null) { s.Stars = Convert.ToDouble(usage["AverageRating"]); s.Reviews = Convert.ToInt32(usage["RatingCount"]); }
        }
        s.Shots = Images(texts, "SuperHeroArt", "?w=1280&h=720&q=85").Take(1).Concat(Images(texts, "Screenshot", "?w=1280&h=720&q=85").Distinct().Take(3)).ToList();
        return s;
    }

    // ---- Abonnement : base SQLite de l'app Xbox, ouverte en lecture seule avec le SQLite fourni par Windows.

    static bool Subscribed()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Packages\Microsoft.GamingApp_8wekyb3d8bbwe\LocalState\AsyncCache.db");
        if (!File.Exists(file)) return false;
        // PC Game Pass ou Ultimate.
        return Regex.IsMatch(Query(file, "select value from AsyncCache where scope='user_subscriptions' and key='subscriptions'"),
            "\"productId\":\"(CFQ7TTC0KGQ8|CFQ7TTC0KHS0)\",\"isActive\":true");
    }

    static string Query(string file, string sql)
    {
        IntPtr db, st = IntPtr.Zero;
        try
        {
            if (sqlite3_open_v2(Encoding.UTF8.GetBytes(file + "\0"), out db, 1 /* lecture seule */, IntPtr.Zero) != 0) throw new IOException("Base de l'app Xbox illisible");
            try
            {
                sqlite3_busy_timeout(db, 2000);
                if (sqlite3_prepare16_v2(db, sql, -1, out st, IntPtr.Zero) != 0) throw new IOException("Base de l'app Xbox : format inconnu");
                return sqlite3_step(st) == 100 ? Marshal.PtrToStringUni(sqlite3_column_text16(st, 0)) ?? "" : "";
            }
            finally { sqlite3_finalize(st); sqlite3_close(db); }
        }
        catch (DllNotFoundException) { return ""; } // Windows trop ancien
    }

    [DllImport("winsqlite3.dll")] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport("winsqlite3.dll", CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int size, out IntPtr st, IntPtr tail);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_step(IntPtr st);
    [DllImport("winsqlite3.dll")] static extern IntPtr sqlite3_column_text16(IntPtr st, int i);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_finalize(IntPtr st);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_close(IntPtr db);
}
