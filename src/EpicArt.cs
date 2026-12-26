// Netbeast - real titles and cover art for Epic games. The Epic launcher keeps a list of the person's library on this PC
// (catcache.bin: base64 text holding JSON) with each game's title and pictures. Games missing from it are looked up with the
// person's own Epic sign-in, when there is one. Also: Steam's cover for a game from any store, when the title is exactly the same.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

static class EpicArt
{
    public class Info
    {
        public string Title = "",
            Tall = "",
            Wide = "";
        public bool Extra;
    } // Extra: an add-on, not a game

    static readonly Dictionary<string, Info> known = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase); // by catalog item id, and by app name
    static readonly object gate = new object();
    static readonly string saved = Path.Combine(Program.DataDir, "epic-titles.txt"); // looked up with the Epic sign-in: item, title, tall, wide
    static readonly HashSet<string> asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // Reads Epic's list again (called at the start of every scan, so newly bought games are found too)
    public static void Load(IEnumerable<string> dataFolders)
    {
        lock (gate)
        {
            known.Clear();
            Program.Try(() =>
            {
                if (File.Exists(saved))
                    foreach (var line in File.ReadAllLines(saved))
                    {
                        var p = line.Split('\t');
                        if (p.Length >= 4)
                            known[p[0]] = new Info
                            {
                                Title = p[1],
                                Tall = p[2],
                                Wide = p[3],
                                Extra = p.Length > 4 && p[4] == "x",
                            };
                    }
            });
            foreach (var dir in dataFolders)
                Program.Try(() =>
                {
                    var f = Path.Combine(dir, "Catalog", "catcache.bin");
                    if (!File.Exists(f))
                        return;
                    string text; // the launcher may have it open
                    using (var st = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var r = new StreamReader(st))
                        text = r.ReadToEnd();
                    Read(Encoding.UTF8.GetString(Convert.FromBase64String(text.Trim())));
                });
            Log("Epic's list: " + known.Count + " entries", true);
        }
    }

    internal static void Read(string json)
    {
        var all = Json.Parse(json) as List<object>;
        if (all == null)
            return;
        foreach (var o in all)
        {
            var i = From(o);
            if (i == null)
                continue;
            var id = Json.At(o, "id") as string;
            if (!string.IsNullOrEmpty(id))
                known[id] = i;
            var rel = Json.At(o, "releaseInfo") as List<object>;
            if (rel != null)
                foreach (var x in rel)
                {
                    var app = Json.At(x, "appId") as string;
                    if (!string.IsNullOrEmpty(app))
                        known[app] = i;
                }
        }
    }

    static Info From(object item)
    {
        var title = Json.At(item, "title") as string;
        if (string.IsNullOrWhiteSpace(title))
            return null;
        var i = new Info { Title = Regex.Replace(title, "[\u00AE\u2122\u00A9]", "").Trim() };
        var kinds = (Json.At(item, "categories") as List<object> ?? new List<object>())
            .Select(c => Json.At(c, "path") as string ?? "")
            .ToList();
        i.Extra =
            Json.At(item, "mainGameItem") is Dictionary<string, object>
            || (
                kinds.Count > 0
                && !kinds.Any(k => k == "games" || k.StartsWith("games/") || k == "applications")
                && kinds.Any(k =>
                    k.StartsWith("addons") || k.StartsWith("digitalextras") || k.StartsWith("plugins") || k.StartsWith("assets")
                )
            );
        var pics = Json.At(item, "keyImages") as List<object>;
        if (pics != null)
        {
            Func<string, string> pic = type =>
                pics.Where(p => (Json.At(p, "type") as string) == type)
                    .Select(p => Json.At(p, "url") as string)
                    .FirstOrDefault(u => !string.IsNullOrEmpty(u));
            i.Tall = pic("DieselGameBoxTall") ?? pic("OfferImageTall") ?? pic("DieselStoreFrontTall") ?? "";
            i.Wide = pic("DieselGameBox") ?? pic("OfferImageWide") ?? pic("DieselStoreFrontWide") ?? "";
        }
        return i;
    }

    public static Info Find(string app, string ns, string item)
    {
        lock (gate)
        {
            Info i;
            if (!string.IsNullOrEmpty(item) && known.TryGetValue(item, out i))
                return i;
            if (!string.IsNullOrEmpty(app) && known.TryGetValue(app, out i))
                return i;
            return null;
        }
    }

    // Looks up games Epic's list doesn't have, with the person's Epic sign-in (once per run each). Each entry: catalog namespace, item
    public static void Ask(List<string[]> missing)
    {
        if (!EpicAccount.SignedIn)
            return;
        List<string[]> todo;
        lock (gate)
            todo = missing.Where(m => !string.IsNullOrEmpty(m[0]) && !string.IsNullOrEmpty(m[1]) && asked.Add(m[1])).ToList();
        if (todo.Count == 0)
            return;
        EpicAccount.Catalog(
            todo,
            (id, item) =>
            {
                var i = From(item);
                if (i == null)
                    return;
                lock (gate)
                    known[id] = i;
                Program.Try(
                    () =>
                        File.AppendAllText(
                            saved,
                            string.Join(
                                "\t",
                                new[] { id, i.Title, i.Tall, i.Wide, i.Extra ? "x" : "" }.Select(x => x.Replace('\t', ' ')).ToArray()
                            ) + Environment.NewLine
                        )
                );
            }
        );
    }

    // A folder name made readable, for a game whose title can't be found: "ShadowoftheTombRaider" -> "Shadow of the Tomb Raider"
    public static string FromFolder(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Contains(" "))
            return name;
        var s = name.Replace('_', ' ');
        s = Regex.Replace(
            s,
            "(?<=[a-z]{3})(ofthe|inthe|tothe|andthe)(?=[A-Z0-9 ]|$)",
            m => " " + m.Value.Substring(0, m.Length - 3) + " the"
        );
        s = Regex.Replace(s, "(?<=[a-z])(?=[A-Z])|(?<=[A-Za-z]{2})(?=[0-9])|(?<=[A-Z])(?=[A-Z][a-z]{2})", " ");
        return Regex.Replace(s, " +", " ").Trim();
    }

    static readonly string covers = Path.Combine(Program.DataDir, "covers");

    // Epic's own cover for the game (the wide picture only when asked for: it gets cropped a lot)
    public static Image Cover(Game g, bool wide)
    {
        var i = Find(g.AppId, g.EpicNs, g.EpicItem);
        var url =
            i == null ? ""
            : wide ? i.Wide
            : i.Tall;
        if (url == "")
            return null;
        var file = Path.Combine(covers, "epic-" + Igdb.Key(g.EpicItem ?? g.AppId) + (wide ? "-w" : "") + ".jpg");
        if (url.StartsWith("http") && !url.Contains("?"))
            url += wide ? "?h=360&w=640&resize=1" : "?h=640&w=480&resize=1";
        return Keep(file, url);
    }

    // The saved copy of a picture, or a new download. Only kept once it's known to open as a picture
    static Image Keep(string file, string url)
    {
        if (File.Exists(file))
        {
            try
            {
                return Library.FitCover(file);
            }
            catch
            {
                Program.Try(() => File.Delete(file));
            }
        }
        var bytes = Web.Bytes(url);
        Directory.CreateDirectory(covers);
        File.WriteAllBytes(file, bytes);
        try
        {
            return Library.FitCover(file);
        }
        catch
        {
            Program.Try(() => File.Delete(file));
            throw;
        }
    }

    // ---------- Steam's cover for the same game ----------
    static Dictionary<string, string> steamIds; // title key -> Steam app id
    static readonly string steamFile = Path.Combine(Program.DataDir, "steam-matches.txt");

    public static string SteamId(string name)
    {
        var clean = Igdb.Clean(name);
        var key = Igdb.Key(clean);
        if (key == "")
            return null;
        lock (gate)
        {
            if (steamIds == null)
            {
                steamIds = new Dictionary<string, string>();
                Program.Try(() =>
                {
                    if (File.Exists(steamFile))
                        foreach (var l in File.ReadAllLines(steamFile))
                        {
                            var p = l.Split('\t');
                            if (p.Length == 2)
                                steamIds[p[0]] = p[1];
                        }
                });
            }
            string id;
            if (steamIds.TryGetValue(key, out id))
                return id;
        }
        var hit = MatchSteam(
            Web.Get("https://store.steampowered.com/api/storesearch/?l=english&cc=US&term=" + Uri.EscapeDataString(clean)),
            key
        );
        if (hit != null)
            lock (gate)
            {
                steamIds[key] = hit;
                Program.Try(() => File.AppendAllText(steamFile, key + "\t" + hit + Environment.NewLine));
            }
        return hit;
    }

    internal static string MatchSteam(string json, string key)
    {
        var items = Json.At(Json.Parse(json), "items") as List<object>;
        if (items == null)
            return null;
        foreach (var x in items)
        {
            var id = Json.At(x, "id");
            if (id is double && Igdb.Key(Igdb.Clean(Json.At(x, "name") as string)) == key)
                return ((long)(double)id).ToString();
        }
        return null;
    }

    // What was found for each game, replaced at every scan: %AppData%\Netbeast Gaming Launcher\art.log
    static readonly object logGate = new object();

    public static void Log(string what, bool fresh = false)
    {
        lock (logGate)
            Program.Try(() =>
            {
                var f = Path.Combine(Program.DataDir, "art.log");
                var line = DateTime.Now.ToString("HH:mm:ss") + "  " + what + Environment.NewLine;
                if (fresh)
                    File.WriteAllText(f, line);
                else
                    File.AppendAllText(f, line);
            });
    }
}
