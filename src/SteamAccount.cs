using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

// Compte Steam connecté : temps de jeu et jeux possédés, lus dans les fichiers locaux de Steam.
static class SteamAccount
{
    static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    static string CatalogFile { get { return Path.Combine(Library.Dir, "bibliotheque.json"); } }

    static int Id()
    {
        var active = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", 0);
        if (active is int && (int)active != 0) return (int)active;
        // Steam fermé : dernier compte connecté.
        var text = File.ReadAllText(Path.Combine(Library.SteamRoot, @"config\loginusers.vdf"));
        var last = Regex.Matches(text, "\"(7656\\d+)\"\\s*\\{([^{}]*)\\}").Cast<Match>()
            .OrderByDescending(m => long.Parse("0" + Regex.Match(m.Groups[2].Value, "\"timestamp\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase).Groups[1].Value)).First();
        return (int)(long.Parse(last.Groups[1].Value) - 76561197960265728L);
    }

    static string Config(string file) { return Path.Combine(Library.SteamRoot, "userdata", Id().ToString(), "config", file); }

    public static void FillPlaytime(IEnumerable<Game> games)
    {
        if (Library.SteamRoot == null) return;
        var apps = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(File.ReadAllText(Config("localconfig.vdf")), "\"(\\d+)\"\\s*\\{([^{}]*)"))
            if (m.Groups[2].Value.Contains("\"Playtime\"") || m.Groups[2].Value.Contains("\"LastPlayed\"")) apps[m.Groups[1].Value] = m.Groups[2].Value;
        foreach (var g in games)
        {
            string t;
            if (g.SteamId == null || !apps.TryGetValue(g.SteamId, out t)) continue;
            g.Minutes = (int)Number(t, "Playtime");
            long last = Number(t, "LastPlayed");
            if (last > 86400) g.LastPlayed = Epoch.AddSeconds(last).ToLocalTime();
        }
    }

    static long Number(string text, string key)
    {
        return long.Parse("0" + Regex.Match(text, "\"" + key + "\"\\s+\"(\\d+)\"").Groups[1].Value);
    }

    // ---- Jeux possédés : licences du compte -> paquets -> applications.

    static HashSet<uint> Packages(bool family)
    {
        var b = File.ReadAllBytes(Config("licensecache"));
        int me = Id();
        var random = new ValveRandom(me);
        for (int i = 0; i < b.Length; i++) b[i] ^= random.NextChar();
        var packages = new HashSet<uint>();
        int p = 0;
        while (p < b.Length - 4) // les 4 derniers octets sont une somme de contrôle
        {
            ulong tag = Varint(b, ref p);
            if (tag != 18) { Skip(b, ref p, tag); continue; }
            int end = (int)Varint(b, ref p);
            end += p;
            uint package = 0;
            int owner = 0;
            while (p < end)
            {
                tag = Varint(b, ref p);
                if (tag == 8) package = (uint)Varint(b, ref p);       // champ 1 : paquet
                else if (tag == 96) owner = (int)Varint(b, ref p);    // champ 12 : propriétaire
                else Skip(b, ref p, tag);
            }
            if (family || owner == me) packages.Add(package);
        }
        return packages;
    }

    static ulong Varint(byte[] b, ref int p)
    {
        ulong v = 0;
        for (int s = 0; ; s += 7) { byte c = b[p++]; v |= (ulong)(c & 127) << s; if (c < 128) return v; }
    }

    static void Skip(byte[] b, ref int p, ulong tag)
    {
        switch (tag & 7)
        {
            case 0: Varint(b, ref p); break;
            case 1: p += 8; break;
            case 2: int n = (int)Varint(b, ref p); p += n; break;
            case 5: p += 4; break;
            default: throw new InvalidDataException("licensecache illisible");
        }
    }

    // Générateur pseudo-aléatoire de Valve, qui brouille licensecache.
    class ValveRandom
    {
        int seed, last;
        readonly int[] table = new int[32];

        public ValveRandom(int s)
        {
            seed = Math.Max(1, s);
            for (int j = 39; j >= 0; j--) { Step(); if (j < 32) table[j] = seed; }
            last = table[0];
        }

        void Step()
        {
            int k = seed / 127773;
            seed = 16807 * (seed - k * 127773) - 2836 * k;
            if (seed < 0) seed += int.MaxValue;
        }

        public byte NextChar()
        {
            const uint max = 0x7FFFFFFF - 0x80000000u % 95;
            do
            {
                Step();
                int j = last / (1 + (int.MaxValue - 1) / 32);
                last = table[j];
                table[j] = seed;
            } while ((uint)last > max);
            return (byte)(32 + last % 95);
        }
    }

    static HashSet<string> Apps(bool family)
    {
        var mine = Packages(family);
        var b = File.ReadAllBytes(Path.Combine(Library.SteamRoot, @"appcache\packageinfo.vdf"));
        var s = Encoding.GetEncoding(28591).GetString(b);
        var apps = new HashSet<string>();
        const string idKey = "\x02packageid\0", appsKey = "\0appids\0";
        for (int p = 0; (p = s.IndexOf(idKey, p, StringComparison.Ordinal)) >= 0; )
        {
            p += idKey.Length;
            uint package = BitConverter.ToUInt32(b, p);
            int next = s.IndexOf(idKey, p, StringComparison.Ordinal), q = s.IndexOf(appsKey, p, StringComparison.Ordinal);
            if (!mine.Contains(package) || q < 0 || next >= 0 && q > next) continue;
            for (q += appsKey.Length; b[q] == 2; q += 4)
            {
                q = s.IndexOf('\0', q) + 1;
                apps.Add(BitConverter.ToInt32(b, q).ToString());
            }
        }
        return apps;
    }

    // Jeux du compte et de son partage familial, mais absents de « installed ». Les noms viennent du magasin Steam et sont gardés
    // dans bibliotheque.json ; online autorise à demander ceux qui manquent.
    public static List<Game> NotInstalled(List<Game> installed, bool online)
    {
        if (Library.SteamRoot == null) return new List<Game>();
        var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        var catalog = File.Exists(CatalogFile)
            ? json.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(CatalogFile))
            : new Dictionary<string, Dictionary<string, string>>();
        HashSet<string> owned = Apps(true), mine = Apps(false);
        if (online)
        {
            var missing = owned.Where(id => !catalog.ContainsKey(id)).ToList();
            for (int i = 0; i < missing.Count; i += 50)
            {
                foreach (var item in Covers.Items(missing.Skip(i).Take(50), "\"include_assets\":true,\"include_tag_count\":12"))
                {
                    bool game = item.ContainsKey("name") && item.ContainsKey("type") && Convert.ToInt32(item["type"]) == 0
                        // Steam range aussi des outils et serveurs parmi les jeux : ils n'ont presque pas de tags.
                        && item.ContainsKey("tagids") && ((ArrayList)item["tagids"]).Count >= 4
                        && !Regex.IsMatch((string)item["name"], "Dedicated Server|Test Server|- Test$|Tools?$|^SteamVR$");
                    // Nom vide : logiciel, DLC, démo... à ne plus redemander.
                    catalog[(item.ContainsKey("appid") ? item["appid"] : item["id"]).ToString()] = new Dictionary<string, string>
                        { { "nom", game ? (string)item["name"] : "" }, { "categorie", Covers.CategoryOf(item) }, { "image", Covers.UrlOf(item) } };
                }
                File.WriteAllText(CatalogFile, json.Serialize(catalog), Encoding.UTF8);
            }
        }
        var ids = new HashSet<string>(installed.Select(g => g.SteamId));
        var seen = new HashSet<string>(installed.Select(g => g.Key).Concat(Library.Hidden));
        var games = new List<Game>();
        foreach (var id in owned)
        {
            Dictionary<string, string> c;
            if (ids.Contains(id) || !catalog.TryGetValue(id, out c) || c["nom"] == "") continue;
            var g = new Game { Name = Library.Clean(c["nom"]), SteamId = id, Target = "steam://install/" + id,
                Category = c["categorie"], CoverUrl = c["image"], NotInstalled = true, Shared = !mine.Contains(id) };
            if (seen.Add(g.Key)) games.Add(g);
        }
        FillPlaytime(games);
        Library.ApplyChoices(games);
        return games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
