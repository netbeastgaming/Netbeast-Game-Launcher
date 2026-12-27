// Netbeast - your own Steam library, as Steam knows it: real hours for every game, and the games you own that aren't installed here.
// Uses the same Steam Web API key as the friends list, asks about your own account only, and changes nothing on Steam.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

static class SteamOwned
{
    class Own
    {
        public string Id,
            Name;
        public double Minutes;
        public DateTime? Last;
    }

    static readonly string file = Path.Combine(Program.DataDir, "steam-library.txt"); // the last answer, so the hours are there straight away (and without internet)
    static readonly object gate = new object();
    static Dictionary<string, Own> own;
    static readonly Dictionary<string, Game> cards = new Dictionary<string, Game>();
    static DateTime askedAt = DateTime.MinValue;
    static readonly string[] notGames = { "Dedicated Server", " SDK", "Steamworks Common", "Soundtrack" };

    static void Load()
    {
        if (own != null)
            return;
        own = new Dictionary<string, Own>();
        Program.Try(() =>
        {
            if (File.Exists(file))
                foreach (var l in File.ReadAllLines(file))
                {
                    var p = l.Split('\t');
                    double m;
                    long t;
                    if (
                        p.Length != 4
                        || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out m)
                        || !long.TryParse(p[2], out t)
                    )
                        continue;
                    own[p[0]] = new Own
                    {
                        Id = p[0],
                        Minutes = m,
                        Last = t > 0 ? new DateTime(t) : (DateTime?)null,
                        Name = p[3],
                    };
                }
        });
    }

    // Reads Steam's answer (GetOwnedGames); null when there's no list in it (a private profile, for one)
    static Dictionary<string, Own> Read(string json)
    {
        var list = Json.At(Json.Parse(json), "response.games") as List<object>;
        if (list == null || list.Count == 0)
            return null;
        var o = new Dictionary<string, Own>();
        foreach (var g in list)
        {
            var id = Json.At(g, "appid");
            var name = (Json.At(g, "name") as string ?? "").Replace('\t', ' ').Replace('\n', ' ').Trim();
            if (!(id is double) || name == "")
                continue;
            var min = Json.At(g, "playtime_forever");
            var last = Json.At(g, "rtime_last_played");
            var key = ((long)(double)id).ToString(CultureInfo.InvariantCulture);
            o[key] = new Own
            {
                Id = key,
                Name = name,
                Minutes = min is double ? (double)min : 0,
                Last =
                    last is double && (double)last > 86400
                        ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds((double)last).ToLocalTime()
                        : (DateTime?)null,
            };
        }
        return o.Count > 0 ? o : null;
    }

    public static void AskAgain()
    {
        lock (gate)
            askedAt = DateTime.MinValue;
    } // the next look asks Steam, however recent the last answer

    public static void Forget()
    {
        lock (gate)
        {
            own = new Dictionary<string, Own>();
            askedAt = DateTime.MinValue;
            Program.Try(() => File.Delete(file));
        }
    }

    // Background thread. True when something is different from before
    static readonly object asking = new object();

    public static bool Refresh(bool force)
    {
        lock (asking)
            return Ask(force);
    } // one at a time

    static bool Ask(bool force)
    {
        lock (gate)
        {
            Load();
            if (!force && DateTime.UtcNow - askedAt < TimeSpan.FromHours(3))
                return false;
        }
        if (!SteamFriends.Ready)
            return false;
        Dictionary<string, Own> now;
        try
        {
            now = Read(SteamFriends.OwnedJson());
        }
        catch
        {
            return false;
        } // offline: the last answer stays
        if (now == null)
            return false;
        lock (gate)
        {
            askedAt = DateTime.UtcNow;
            bool same =
                now.Count == own.Count
                && now.Values.All(n =>
                {
                    Own w;
                    return own.TryGetValue(n.Id, out w) && w.Minutes == n.Minutes && w.Name == n.Name;
                });
            own = now;
            if (!same)
                Program.Try(() =>
                {
                    Directory.CreateDirectory(Program.DataDir);
                    File.WriteAllLines(
                        file,
                        now.Values.Select(x =>
                                x.Id
                                + "\t"
                                + x.Minutes.ToString("0", CultureInfo.InvariantCulture)
                                + "\t"
                                + (x.Last.HasValue ? x.Last.Value.Ticks : 0)
                                + "\t"
                                + x.Name
                            )
                            .ToArray()
                    );
                });
            return !same;
        }
    }

    // Steam's hours for the installed games
    public static void Apply(IEnumerable<Game> games)
    {
        lock (gate)
        {
            Load();
            foreach (var g in games)
            {
                Own o;
                if (g.Store == "Steam" && g.AppId != null && own.TryGetValue(g.AppId, out o))
                {
                    g.SteamMinutes = Math.Max(g.SteamMinutes, o.Minutes);
                    if (o.Last.HasValue && !PlayHistory.Undone(g.Key, o.Last) && (!g.LastPlayed.HasValue || o.Last > g.LastPlayed))
                        g.LastPlayed = o.Last;
                }
            }
        }
    }

    // The Steam games you own that aren't in this list. The same Game each time, so its cover is only loaded once.
    public static List<Game> NotInstalled(List<Game> games)
    {
        var here = new HashSet<string>(games.Where(g => g.Store == "Steam" && g.AppId != null).Select(g => g.AppId));
        var o = new List<Game>();
        lock (gate)
        {
            Load();
            foreach (var w in own.Values)
            {
                if (here.Contains(w.Id) || notGames.Any(n => w.Name.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0))
                    continue;
                Game g;
                if (!cards.TryGetValue(w.Id, out g))
                    cards[w.Id] = g = new Game
                    {
                        Store = "Steam",
                        AppId = w.Id,
                        NotInstalled = true,
                        Target = "steam://install/" + w.Id,
                    };
                g.Name = w.Name;
                g.SteamMinutes = w.Minutes;
                g.LastPlayed = PlayHistory.Undone(g.Key, w.Last) ? null : w.Last;
                o.Add(g);
            }
        }
        return o;
    }
}
