// Netbeast - when each game was last played, and time played from Netbeast
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

static class PlayHistory
{
    class Entry
    {
        public DateTime Last;
        public double Minutes;
    }

    static readonly string file = Path.Combine(Program.DataDir, "played.txt");
    static readonly string dayFile = Path.Combine(Program.DataDir, "playdays.txt"); // minutes played per calendar day, for the heatmap & streaks
    static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
    static readonly Dictionary<string, double> days = new Dictionary<string, double>(); // "yyyy-MM-dd" -> minutes
    static bool loaded;
    static readonly object gate = new object();

    static void Load()
    {
        if (loaded)
            return;
        loaded = true;
        Program.Try(() =>
        {
            if (!File.Exists(file))
                return;
            foreach (var line in File.ReadAllLines(file))
            {
                var p = line.Split('|');
                long ticks;
                double minutes;
                if (
                    p.Length < 3
                    || !long.TryParse(p[1], out ticks)
                    || !double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out minutes)
                )
                    continue;
                entries[p[0]] = new Entry { Last = new DateTime(ticks, DateTimeKind.Local), Minutes = minutes };
            }
        });
        Program.Try(() =>
        {
            if (!File.Exists(dayFile))
                return;
            foreach (var line in File.ReadAllLines(dayFile))
            {
                var p = line.Split('|');
                double minutes;
                if (p.Length < 2 || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out minutes))
                    continue;
                days[p[0]] = minutes;
            }
        });
    }

    static void Save()
    {
        Program.Try(
            () =>
                File.WriteAllLines(
                    file,
                    entries
                        .Select(e => e.Key + "|" + e.Value.Last.Ticks + "|" + e.Value.Minutes.ToString("0.#", CultureInfo.InvariantCulture))
                        .ToArray()
                )
        );
    }

    static void SaveDays()
    {
        Program.Try(
            () =>
                File.WriteAllLines(
                    dayFile,
                    days.OrderBy(d => d.Key).Select(d => d.Key + "|" + d.Value.ToString("0.#", CultureInfo.InvariantCulture)).ToArray()
                )
        );
    }

    // Minutes played per day, keyed by date, for the days on or after 'from'. Snapshot; safe to read on the UI thread.
    public static Dictionary<DateTime, double> DaysFrom(DateTime from)
    {
        var outp = new Dictionary<DateTime, double>();
        lock (gate)
        {
            Load();
            foreach (var kv in days)
            {
                DateTime d;
                if (
                    DateTime.TryParseExact(kv.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)
                    && d.Date >= from.Date
                )
                    outp[d.Date] = kv.Value;
            }
        }
        return outp;
    }

    // Fills in LastPlayed and minutes for a freshly scanned list
    public static void Apply(IEnumerable<Game> games)
    {
        lock (gate)
        {
            Load();
            foreach (var g in games)
            {
                Entry e;
                if (!entries.TryGetValue(g.Key, out e))
                    continue;
                if (e.Last.Ticks > 0 && (!g.LastPlayed.HasValue || e.Last > g.LastPlayed.Value))
                    g.LastPlayed = e.Last;
                g.OwnMinutes = e.Minutes;
            }
        }
    }

    // When each game that's on its way had been played before this start. Kept until it has opened (or was closed), so a start that
    // never became a game (stopped, or it never opened) puts the old date back, also when Play was pressed more than once
    static readonly Dictionary<string, DateTime?> before = new Dictionary<string, DateTime?>();

    // Started and stopped, or it never opened: it wasn't played after all
    public static void NotPlayed(Game g)
    {
        lock (gate)
        {
            DateTime? was;
            if (!before.TryGetValue(g.Key, out was))
                return;
            before.Remove(g.Key);
            g.LastPlayed = was;
            Entry e;
            if (!entries.TryGetValue(g.Key, out e))
                return;
            if (was == null && e.Minutes <= 0)
                entries.Remove(g.Key);
            else
                e.Last = was ?? DateTime.MinValue;
            Save();
        }
    }

    // It's open: this start counts
    public static void Opened(Game g)
    {
        lock (gate)
            before.Remove(g.Key);
    }

    public static void Started(Game g)
    {
        lock (gate)
        {
            Load();
            if (!before.ContainsKey(g.Key))
                before[g.Key] = g.LastPlayed;
            Entry e;
            if (!entries.TryGetValue(g.Key, out e))
                entries[g.Key] = e = new Entry();
            e.Last = DateTime.Now;
            g.LastPlayed = e.Last;
            Save();
        }
    }

    public static void Finished(Game g, TimeSpan played)
    {
        lock (gate)
        {
            Load();
            Entry e;
            if (!entries.TryGetValue(g.Key, out e))
                entries[g.Key] = e = new Entry();
            before.Remove(g.Key);
            double mins = Math.Max(0, played.TotalMinutes);
            e.Last = DateTime.Now;
            e.Minutes += mins;
            g.LastPlayed = e.Last;
            g.OwnMinutes = e.Minutes;
            if (g.SteamMinutes > 0)
                g.SteamMinutes += mins;
            if (g.Store == "Steam")
                SteamOwned.AskAgain();
            Save();
            if (mins > 0)
            {
                var key = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                double had;
                days.TryGetValue(key, out had);
                days[key] = had + mins;
                SaveDays();
            }
        }
    }

    // "Played today", "Played 3 days ago", "Played Nov 3"
    public static string Relative(DateTime when)
    {
        var days = (DateTime.Today - when.Date).Days;
        if (days <= 0)
            return "Played today";
        if (days == 1)
            return "Played yesterday";
        if (days < 7)
            return "Played " + days + " days ago";
        if (days < 35)
        {
            int w = days / 7;
            return "Played " + w + (w == 1 ? " week ago" : " weeks ago");
        }
        return "Played " + when.ToString(when.Year == DateTime.Today.Year ? "MMM d" : "MMM d, yyyy");
    }

    public static string Duration(double minutes)
    {
        var t = TimeSpan.FromMinutes(minutes);
        return t.TotalHours >= 1 ? (int)t.TotalHours + "h " + t.Minutes + "m" : Math.Max(1, (int)Math.Round(t.TotalMinutes)) + "m";
    }
}
