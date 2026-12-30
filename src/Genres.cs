// Netbeast - genres, to filter the library by (View > a genre). Steam's own public store details, with no key and no sign-in.
// A game from another store is looked up on Steam by its name (the same match its cover and review score use).
// Each game is asked about once, one at a time in the background, and kept in genres.txt
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

static class Genres
{
    public static event Action Changed; // more genres came in (on a background thread, not more than once in a while)
    public static string Source = "https://store.steampowered.com"; // swappable for tests
    static readonly string file = Path.Combine(Program.DataDir, "genres.txt");
    static readonly object gate = new object();
    static Dictionary<string, string[]> known; // game key -> { its genres joined with "|" ("": none), day it was asked }
    static readonly Queue<Game> waiting = new Queue<Game>();
    static readonly HashSet<string> asked = new HashSet<string>();
    static bool working;

    static int Today
    {
        get { return (int)(DateTime.UtcNow - new DateTime(2020, 1, 1)).TotalDays; }
    }

    static void Load()
    {
        if (known != null)
            return;
        known = new Dictionary<string, string[]>();
        Program.Try(() =>
        {
            if (!File.Exists(file))
                return;
            foreach (var l in File.ReadAllLines(file))
            {
                var p = l.Split('\t');
                int day;
                if (p.Length == 3 && int.TryParse(p[2], out day))
                    known[p[0]] = new[] { p[1], p[2] };
            }
        });
    }

    // A game's genres, from what's kept: nothing is asked here
    public static string[] Of(Game g)
    {
        if (g == null)
            return new string[0];
        lock (gate)
        {
            Load();
            string[] k;
            return known.TryGetValue(g.Key, out k) && k[0] != "" ? k[0].Split('|') : new string[0];
        }
    }

    public static bool Has(Game g, string genre)
    {
        return Of(g).Contains(genre);
    }

    // The genres these games have, the one with most games first
    public static List<KeyValuePair<string, int>> Counts(IEnumerable<Game> games)
    {
        return games
            .SelectMany(g => Of(g))
            .GroupBy(x => x)
            .Select(x => new KeyValuePair<string, int>(x.Key, x.Count()))
            .OrderByDescending(x => x.Value)
            .ThenBy(x => x.Key)
            .ToList();
    }

    // Steam's answer for one game: its genres, without the labels that aren't one. Null: not an answer
    public static List<string> Read(string json, string id)
    {
        var d = Json.At(Json.Parse(json), id) as Dictionary<string, object>;
        if (d == null || !(Json.At(d, "success") is bool))
            return null;
        var list = new List<string>();
        var all = Json.At(d, "data.genres") as List<object>;
        if (all != null)
            foreach (var o in all)
            {
                var name = (Json.At(o, "description") as string ?? "").Trim();
                if (name != "" && !NotAGenre.Contains(name) && !list.Contains(name))
                    list.Add(name);
            }
        return list;
    }

    // How a game is sold or what state it's in, which Steam lists with the genres
    static readonly HashSet<string> NotAGenre = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Free To Play",
        "Early Access",
        "Indie",
        "Casual",
        "Utilities",
        "Software Training",
        "Animation & Modeling",
        "Design & Illustration",
        "Audio Production",
        "Video Production",
        "Web Publishing",
        "Education",
        "Game Development",
        "Photo Editing",
        "Accounting",
    };

    // Asks about the games that aren't known yet (a game with no answer is asked again after three months): in the background, slowly
    public static void Want(IEnumerable<Game> games)
    {
        if (games == null)
            return;
        lock (gate)
        {
            Load();
            int today = Today;
            foreach (var g in games)
            {
                string[] k;
                if (g == null || string.IsNullOrEmpty(g.Name) || g.Store == "Added" || g.Store == "Emulators")
                    continue;
                if (known.TryGetValue(g.Key, out k) && (k[0] != "" || today - int.Parse(k[1]) < 90))
                    continue;
                if (asked.Add(g.Key))
                    waiting.Enqueue(g);
            }
            if (working || waiting.Count == 0)
                return;
            working = true;
        }
        new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
    }

    static void Work()
    {
        int since = 0;
        while (true)
        {
            Game g;
            lock (gate)
            {
                if (waiting.Count == 0)
                {
                    working = false;
                    asked.Clear();
                    break;
                }
                g = waiting.Dequeue();
            }
            List<string> found = null;
            bool answered = false;
            try
            {
                var id = g.Store == "Steam" ? g.AppId : EpicArt.SteamId(g.Name);
                if (!string.IsNullOrEmpty(id) && System.Text.RegularExpressions.Regex.IsMatch(id, "^\\d{1,12}$"))
                    found = Read(Web.Get(Source + "/api/appdetails?appids=" + id + "&filters=genres&l=english"), id);
                else
                    found = new List<string>(); // not on Steam: no genres to be had
                answered = found != null;
            }
            catch (System.Net.WebException x)
            {
                var busy = x.Response as System.Net.HttpWebResponse;
                if (busy != null && (int)busy.StatusCode == 429)
                    Thread.Sleep(60000); // Steam says to slow down
            }
            catch { } // no internet, or not an answer: asked again another time
            if (answered)
            {
                lock (gate)
                    known[g.Key] = new[] { string.Join("|", found.ToArray()), Today.ToString() };
                if (++since >= 8)
                {
                    since = 0;
                    Keep();
                }
            }
            Thread.Sleep(answered ? 1600 : 4000); // Steam's store allows about 200 of these every five minutes
        }
        if (since > 0)
            Keep();
    }

    static void Keep()
    {
        string[] lines;
        lock (gate)
            lines = known.Select(k => k.Key + "\t" + k.Value[0] + "\t" + k.Value[1]).ToArray();
        Program.Try(() => File.WriteAllLines(file, lines));
        var c = Changed;
        if (c != null)
            Program.Try(c);
    }
}
