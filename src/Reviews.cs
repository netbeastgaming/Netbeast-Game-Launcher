// Netbeast - review scores on the covers: how many of a game's reviews on Steam are positive, as a percentage. Steam's own public
// answer, with no key and no sign-in. A game from another store is looked up on Steam by its name (the same match its cover uses).
// Each game is asked about once a month, one at a time, and kept in reviews.txt
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

static class Reviews
{
    public static event Action Changed; // new scores came in (on a background thread, not more than once in a while)
    public static string Api = "https://api.steampowered.com", // swappable for tests
        Source = "https://store.steampowered.com";
    const int Fewest = 10; // fewer reviews than this say nothing
    static readonly string file = Path.Combine(Program.DataDir, "reviews-3.txt");
    static readonly object gate = new object();
    static Dictionary<string, int[]> known; // game key -> { percent or -1, day it was asked }
    static readonly Queue<Game> waiting = new Queue<Game>();
    static readonly HashSet<string> asked = new HashSet<string>();
    static bool working,
        noted;

    static int Today
    {
        get { return (int)(DateTime.UtcNow - new DateTime(2020, 1, 1)).TotalDays; }
    }

    static void Load()
    {
        if (known != null)
            return;
        known = new Dictionary<string, int[]>();
        foreach (var old in new[] { "reviews.txt", "reviews-2.txt" }) // from before 1.5.1 was finished
            Program.Try(() => File.Delete(Path.Combine(Program.DataDir, old)));
        Program.Try(() =>
        {
            if (!File.Exists(file))
                return;
            foreach (var l in File.ReadAllLines(file))
            {
                var p = l.Split('\t');
                int percent,
                    day;
                if (p.Length == 3 && int.TryParse(p[1], out percent) && int.TryParse(p[2], out day) && percent >= -1 && percent <= 100)
                    known[p[0]] = new[] { percent, day };
            }
        });
    }

    // The score to draw, from what's kept: nothing is asked here. Null: not known, or too few reviews to say
    public static int? For(Game g)
    {
        if (g == null || !Settings.ReviewScores)
            return null;
        lock (gate)
        {
            Load();
            int[] k;
            return known.TryGetValue(g.Key, out k) && k[0] >= 0 ? k[0] : (int?)null;
        }
    }

    // Steam's answer as a percentage. -1: no reviews to speak of, or not an answer
    public static int Read(string json)
    {
        var good = Regex.Match(json ?? "", "\"total_positive\"\\s*:\\s*(\\d{1,9})");
        var all = Regex.Match(json ?? "", "\"total_reviews\"\\s*:\\s*(\\d{1,9})");
        if (!good.Success || !all.Success)
            return -1;
        long n = long.Parse(all.Groups[1].Value),
            p = long.Parse(good.Groups[1].Value);
        return n < Fewest || p > n ? -1 : (int)Math.Round(100.0 * p / n);
    }

    // Asks about the games that aren't known yet, or were asked about more than a month ago: in the background, slowly
    public static void Want(IEnumerable<Game> games)
    {
        if (!Settings.ReviewScores || games == null)
            return;
        lock (gate)
        {
            Load();
            int today = Today;
            foreach (var g in games)
            {
                int[] k;
                if (g == null || string.IsNullOrEmpty(g.Name) || g.Store == "Added" || g.Store == "Emulators")
                    continue;
                if (known.TryGetValue(g.Key, out k) && today - k[1] < 30)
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
                if (waiting.Count == 0 || !Settings.ReviewScores)
                {
                    working = false;
                    waiting.Clear();
                    asked.Clear();
                    break;
                }
                g = waiting.Dequeue();
            }
            int percent = -1;
            bool answered = false;
            try
            {
                var id = g.Store == "Steam" ? g.AppId : EpicArt.SteamId(g.Name);
                if (!string.IsNullOrEmpty(id) && Regex.IsMatch(id, "^\\d{1,12}$"))
                {
                    // Steam's reviews service; its older page, which is on its way out, when that has no totals
                    var ask =
                        "{\"appid\":"
                        + id
                        + ",\"filter\":1,\"languages\":[\"all\"],\"purchase_type\":1,\"review_type\":0,\"num_per_page\":1}";
                    var json = Web.Get(Api + "/IUserReviewsService/GetAppReviews/v1/?input_json=" + Uri.EscapeDataString(ask));
                    if (!json.Contains("\"total_reviews\""))
                        Program.Try(
                            () =>
                                json = Web.Get(
                                    Source + "/appreviews/" + id + "?json=1&language=all&purchase_type=all&num_per_page=1&cursor=*"
                                )
                        );
                    percent = Read(json);
                    if (!json.Contains("\"total_reviews\"") && !noted)
                    {
                        noted = true; // once: what came instead, to find out why
                        Program.Log(
                            "reviews.log",
                            "no totals in Steam's answer: " + Regex.Replace(json.Length > 200 ? json.Substring(0, 200) : json, "\\s+", " ")
                        );
                    }
                }
                answered = true;
            }
            catch (System.Net.WebException x)
            {
                var busy = x.Response as System.Net.HttpWebResponse;
                if (busy != null && (int)busy.StatusCode == 429)
                    Thread.Sleep(30000); // Steam says to slow down
            }
            catch { } // no internet, or Steam is busy: asked again another time
            if (answered)
            {
                lock (gate)
                    known[g.Key] = new[] { percent, Today };
                if (++since >= 12)
                {
                    since = 0;
                    Keep();
                }
            }
            Thread.Sleep(answered ? 350 : 3000);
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
