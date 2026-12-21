// Netbeast - when each game was last played, and time played from Netbeast
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

static class PlayHistory {
  class Entry { public DateTime Last; public double Minutes; }
  static readonly string file = Path.Combine(Program.DataDir, "played.txt");
  static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
  static bool loaded;
  static readonly object gate = new object();

  static void Load() {
    if (loaded) return;
    loaded = true;
    Program.Try(() => {
      if (!File.Exists(file)) return;
      foreach (var line in File.ReadAllLines(file)) {
        var p = line.Split('|');
        long ticks; double minutes;
        if (p.Length < 3 || !long.TryParse(p[1], out ticks) || !double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out minutes)) continue;
        entries[p[0]] = new Entry { Last = new DateTime(ticks, DateTimeKind.Local), Minutes = minutes };
      }
    });
  }

  static void Save() {
    Program.Try(() => File.WriteAllLines(file, entries.Select(e => e.Key + "|" + e.Value.Last.Ticks + "|" + e.Value.Minutes.ToString("0.#", CultureInfo.InvariantCulture)).ToArray()));
  }

  // Fills in LastPlayed and minutes for a freshly scanned list
  public static void Apply(IEnumerable<Game> games) {
    lock (gate) {
      Load();
      foreach (var g in games) {
        Entry e;
        if (!entries.TryGetValue(g.Key, out e)) continue;
        if (!g.LastPlayed.HasValue || e.Last > g.LastPlayed.Value) g.LastPlayed = e.Last;
        g.MinutesPlayed = e.Minutes;
      }
    }
  }

  public static void Started(Game g) {
    lock (gate) {
      Load();
      Entry e;
      if (!entries.TryGetValue(g.Key, out e)) entries[g.Key] = e = new Entry();
      e.Last = DateTime.Now; g.LastPlayed = e.Last;
      Save();
    }
  }

  public static void Finished(Game g, TimeSpan played) {
    lock (gate) {
      Load();
      Entry e;
      if (!entries.TryGetValue(g.Key, out e)) entries[g.Key] = e = new Entry();
      e.Last = DateTime.Now; e.Minutes += Math.Max(0, played.TotalMinutes);
      g.LastPlayed = e.Last; g.MinutesPlayed = e.Minutes;
      Save();
    }
  }

  // "Played today", "Played 3 days ago", "Played Nov 3"
  public static string Relative(DateTime when) {
    var days = (DateTime.Today - when.Date).Days;
    if (days <= 0) return "Played today";
    if (days == 1) return "Played yesterday";
    if (days < 7) return "Played " + days + " days ago";
    if (days < 35) { int w = days / 7; return "Played " + w + (w == 1 ? " week ago" : " weeks ago"); }
    return "Played " + when.ToString(when.Year == DateTime.Today.Year ? "MMM d" : "MMM d, yyyy");
  }

  public static string Duration(double minutes) {
    var t = TimeSpan.FromMinutes(minutes);
    return t.TotalHours >= 1 ? (int)t.TotalHours + "h " + t.Minutes + "m" : Math.Max(1, (int)Math.Round(t.TotalMinutes)) + "m";
  }
}
