using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

// Jaquettes et catégories : dossier images, cache de Steam, puis magasin Steam en ligne.
static class Covers
{
    public static readonly string[] Categories = { "Action & aventure", "Tir", "Horreur", "RPG", "Survie",
        "Coop entre amis", "Course & conduite", "Gestion & simulation", "Autres" };

    // Identifiants des tags Steam -> catégorie ; les tags précis passent avant les génériques.
    static readonly Dictionary<int, string> Precise = Map(
        "Horreur", 1667, 3978, "Course & conduite", 699, 1644, 1100687, "Tir", 1774, 1663, 3814,
        "Survie", 1662, 1100689, "Gestion & simulation", 12472, 4328, 255534, 87918, 1643, 9,
        "RPG", 122, 4231, "Coop entre amis", 1685, 3843, 4508, 3841);
    static readonly Dictionary<int, string> Generic = Map("Action & aventure", 19, 21, "Gestion & simulation", 599);

    static Dictionary<int, string> Map(params object[] items)
    {
        var d = new Dictionary<int, string>();
        string cat = null;
        foreach (var i in items) if (i is string) cat = (string)i; else d[(int)i] = cat;
        return d;
    }

    static string OwnFile(Game g) { return Path.Combine(Library.Dir, "images", g.Key + ".jpg"); }

    public static string Local(Game g)
    {
        if (File.Exists(OwnFile(g))) return OwnFile(g);
        if (g.SteamId == null) return null;
        var dir = Path.Combine(Library.SteamRoot, @"appcache\librarycache", g.SteamId);
        if (!Directory.Exists(dir)) return null;
        return new[] { "library_600x900.jpg", "library_capsule.jpg" }
            .SelectMany(n => Directory.GetFiles(dir, n, SearchOption.AllDirectories)).FirstOrDefault();
    }

    public static void SetOwn(Game g, string file)
    {
        Directory.CreateDirectory(Path.Combine(Library.Dir, "images"));
        File.Copy(file, OwnFile(g), true);
    }

    public static BitmapSource Read(string file, int width = 400)
    {
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        b.DecodePixelWidth = width;
        b.UriSource = new Uri(file);
        b.EndInit();
        b.Freeze();
        return b;
    }

    public static Dictionary<string, object> Get(string url) { return Get<Dictionary<string, object>>(url); }

    public static T Get<T>(string url)
    {
        using (var w = new Web { Encoding = Encoding.UTF8 })
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(w.DownloadString(url));
    }

    public static void Download(string url, string file)
    {
        var tmp = Path.GetTempFileName();
        using (var w = new Web()) w.DownloadFile(url, tmp);
        Read(tmp); // refuse un fichier qui n'est pas une image
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.Copy(tmp, file, true);
        File.Delete(tmp);
    }

    public static void DownloadRaw(string url, string file)
    {
        using (var w = new Web()) w.DownloadFile(url, file);
    }

    class Web : WebClient
    {
        protected override WebRequest GetWebRequest(Uri u)
        {
            var r = base.GetWebRequest(u);
            r.Timeout = 8000;
            var http = r as HttpWebRequest;
            if (http != null) http.UserAgent = "Loadout"; // exigé par GitHub
            return r;
        }
    }

    public static string FindId(Game g)
    {
        var r = Get("https://store.steampowered.com/api/storesearch/?l=english&cc=" + L.Country + "&term=" + Uri.EscapeDataString(g.Name));
        var items = ((ArrayList)r["items"]).Cast<Dictionary<string, object>>()
            .Select(i => new { Id = i["id"].ToString(), Key = Library.Key((string)i["name"]) }).ToList();
        var hit = items.FirstOrDefault(i => i.Key == g.Key)
               ?? items.FirstOrDefault(i => i.Key.StartsWith(g.Key) || i.Key.EndsWith(g.Key));
        return hit == null ? null : hit.Id;
    }

    // Données d'un jeu du magasin Steam ; request choisit ce qu'on demande.
    public static Dictionary<string, object> Item(string id, string request)
    {
        return Items(new[] { id }, request).First();
    }

    public static IEnumerable<Dictionary<string, object>> Items(IEnumerable<string> ids, string request)
    {
        var q = "{\"ids\":[" + string.Join(",", ids.Select(i => "{\"appid\":" + i + "}")) + "],\"context\":{\"language\":\"english\",\"country_code\":\"" + L.Country + "\"},\"data_request\":{" + request + "}}";
        var r = (Dictionary<string, object>)Get("https://api.steampowered.com/IStoreBrowseService/GetItems/v1?input_json=" + Uri.EscapeDataString(q))["response"];
        return ((ArrayList)r["store_items"]).Cast<Dictionary<string, object>>();
    }

    public static string CategoryOf(Dictionary<string, object> item)
    {
        if (!item.ContainsKey("tagids")) return "Autres";
        var tags = ((ArrayList)item["tagids"]).Cast<int>().ToList();
        return tags.Where(Precise.ContainsKey).Select(t => Precise[t]).FirstOrDefault()
            ?? tags.Where(Generic.ContainsKey).Select(t => Generic[t]).FirstOrDefault() ?? "Autres";
    }

    // Adresse de la jaquette, "" s'il n'y en a pas.
    public static string UrlOf(Dictionary<string, object> item)
    {
        if (!item.ContainsKey("assets")) return "";
        var a = (Dictionary<string, object>)item["assets"];
        var name = a.ContainsKey("library_capsule_2x") ? a["library_capsule_2x"] : a.ContainsKey("library_capsule") ? a["library_capsule"] : null;
        return name == null ? "" : "https://shared.steamstatic.com/store_item_assets/" + ((string)a["asset_url_format"]).Replace("${FILENAME}", (string)name);
    }

    // Jaquette d'un jeu non installé, téléchargée si besoin. null si elle n'existe pas.
    public static string LocalOrDownload(Game g)
    {
        var file = Local(g);
        if (file != null || g.CoverUrl == "") return file;
        Download(g.CoverUrl, OwnFile(g));
        return OwnFile(g);
    }

    // Complète ce qui manque. Lève une exception hors ligne : on réessaiera au prochain lancement.
    public static void Fetch(Game g)
    {
        var id = g.SteamId ?? FindId(g);
        string cat = "Autres";
        if (id != null)
        {
            var item = Item(id, "\"include_assets\":true,\"include_tag_count\":12");
            cat = CategoryOf(item);
            if (g.CoverUrl == null && Local(g) == null && UrlOf(item) != "") Download(UrlOf(item), OwnFile(g));
        }
        if (g.Category == null) Library.SetCategory(g, cat);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { void GetImage(System.Drawing.Size size, int flags, out IntPtr hbitmap); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr bc, [MarshalAs(UnmanagedType.LPStruct)] Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

    public static BitmapSource Icon(string path)
    {
        IShellItemImageFactory item;
        SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out item);
        IntPtr h;
        item.GetImage(new System.Drawing.Size(128, 128), 4 /* SIIGBF_ICONONLY */, out h);
        try
        {
            var b = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            b.Freeze();
            return b;
        }
        finally { DeleteObject(h); }
    }
}
