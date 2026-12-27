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

        // for "Undo last play": what the last time it was played changed
        public bool Undo; // there's a play to undo
        public DateTime? Prev; // when it had been played before that one (null: never)
        public double Added; // the minutes that one added
        public long Hide; // plays up to this moment were undone: a launcher's own date up to then isn't shown either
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
                var e = new Entry { Last = new DateTime(ticks, DateTimeKind.Local), Minutes = minutes };
                long prev,
                    hide;
                double added;
                if (
                    p.Length >= 7
                    && long.TryParse(p[4], out prev)
                    && double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out added)
                    && long.TryParse(p[6], out hide)
                )
                {
                    e.Undo = p[3] == "1";
                    e.Prev = prev > 0 ? new DateTime(prev, DateTimeKind.Local) : (DateTime?)null;
                    e.Added = added;
                    e.Hide = hide;
                }
                entries[p[0]] = e;
            }
        });
        Hides();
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
                        .Select(e =>
                            e.Key
                            + "|"
                            + e.Value.Last.Ticks
                            + "|"
                            + e.Value.Minutes.ToString("0.#", CultureInfo.InvariantCulture)
                            + ( // (an older Netbeast reads the first three and leaves the rest)
                                e.Value.Undo || e.Value.Hide > 0
                                    ? "|"
                                        + (e.Value.Undo ? "1" : "0")
                                        + "|"
                                        + (e.Value.Prev.HasValue ? e.Value.Prev.Value.Ticks : 0)
                                        + "|"
                                        + e.Value.Added.ToString("0.#", CultureInfo.InvariantCulture)
                                        + "|"
                                        + e.Value.Hide
                                    : ""
                            )
                        )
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
                if (e.Hide > 0 && Undone(g.Key, g.LastPlayed))
                    g.LastPlayed = null;
                if (e.Last.Ticks > 0 && (!g.LastPlayed.HasValue || e.Last > g.LastPlayed.Value))
                    g.LastPlayed = e.Last;
                g.OwnMinutes = e.Minutes;
            }
        }
    }

    // When each game that's on its way had been played before this start. Kept until it has closed, so a start that never became
    // a game (stopped, or it never opened) puts the old date back, also when Play was pressed more than once; and a play that did
    // happen can be undone afterwards
    static readonly Dictionary<string, DateTime?> before = new Dictionary<string, DateTime?>();
    static readonly HashSet<string> opened = new HashSet<string>(); // these did open: the start counts

    // Started and stopped, or it never opened: it wasn't played after all
    public static void NotPlayed(Game g)
    {
        lock (gate)
        {
            DateTime? was;
            if (opened.Contains(g.Key) || !before.TryGetValue(g.Key, out was))
                return;
            before.Remove(g.Key);
            g.LastPlayed = was;
            Entry e;
            if (!entries.TryGetValue(g.Key, out e))
                return;
            if (was == null && e.Minutes <= 0 && e.Hide == 0)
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
            if (before.ContainsKey(g.Key))
                opened.Add(g.Key);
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
            double mins = Math.Max(0, played.TotalMinutes);
            DateTime? was;
            e.Undo = before.TryGetValue(g.Key, out was); // (without it, there's nothing to go back to)
            e.Prev = was;
            e.Added = e.Undo ? mins : 0;
            before.Remove(g.Key);
            opened.Remove(g.Key);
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

    // ---------- undo last play ----------
    // The last time a game was played from Netbeast can be taken back: a test, a wrong click, someone else at the PC. Its date
    // goes back to what it was, and the minutes come off Netbeast's own count. The launcher's own hours aren't Netbeast's to change;
    // its date for that play is left out from then on.
    public static bool CanUndo(Game g)
    {
        lock (gate)
        {
            Load();
            Entry e;
            return g != null && entries.TryGetValue(g.Key, out e) && e.Undo;
        }
    }

    // What would be undone: when it was, and how many minutes. Null: nothing
    public static Tuple<DateTime, double, DateTime?> LastPlay(Game g)
    {
        lock (gate)
        {
            Load();
            Entry e;
            if (g == null || !entries.TryGetValue(g.Key, out e) || !e.Undo)
                return null;
            return Tuple.Create(e.Last, e.Added, e.Prev);
        }
    }

    public static bool UndoLast(Game g)
    {
        lock (gate)
        {
            Load();
            Entry e;
            if (g == null || !entries.TryGetValue(g.Key, out e) || !e.Undo)
                return false;
            if (e.Added > 0)
            {
                var key = e.Last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                double had;
                if (days.TryGetValue(key, out had))
                {
                    days[key] = Math.Max(0, had - e.Added);
                    SaveDays();
                }
            }
            e.Hide = Math.Max(e.Hide, e.Last.Ticks);
            e.Minutes = Math.Max(0, e.Minutes - e.Added);
            e.Last = e.Prev ?? DateTime.MinValue;
            e.Undo = false;
            e.Added = 0;
            e.Prev = null;
            g.LastPlayed = e.Last.Ticks > 0 ? e.Last : (DateTime?)null;
            g.OwnMinutes = e.Minutes;
            Hides();
            Save();
            return true;
        }
    }

    // Read without the lock (the Steam list asks while it holds its own): made again whenever a play is undone
    static volatile Dictionary<string, long> hides = new Dictionary<string, long>();

    static void Hides()
    {
        hides = entries.Where(e => e.Value.Hide > 0).ToDictionary(e => e.Key, e => e.Value.Hide);
    }

    // A launcher's date for a play that was undone here (it notes the same play a little later than Netbeast does)
    public static bool Undone(string key, DateTime? when)
    {
        long hide;
        return when.HasValue
            && key != null
            && hides.TryGetValue(key, out hide)
            && when.Value.Ticks <= hide + TimeSpan.FromMinutes(10).Ticks;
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
