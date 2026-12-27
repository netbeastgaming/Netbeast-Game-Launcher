// Netbeast - "Gaming Wrapped": a celebratory recap built from the playtime Netbeast tracks - total hours,
// top games, a play heatmap, finishes and your highest-rated games. A warmer, year-in-review take on the stats page.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

class WrappedWindow : Form
{
    WrappedWindow(List<Game> all, bool weekly)
    {
        Text = weekly ? "Your weekly Gaming Wrapped" : "Gaming Wrapped";
        ClientSize = new Size(600, 680);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(520, 520);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        ShowInTaskbar = false;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(new WrappedCanvas(all, weekly));
        Controls.Add(scroll);

        var bar = new Panel
        {
            Dock = DockStyle.Bottom,
            Size = new Size(600, 52),
            BackColor = Theme.Panel,
        };
        var close = Theme.FlatButton("Close", 100, 34);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        close.Location = new Point(600 - 20 - 100, 9);
        close.Click += delegate
        {
            Close();
        };
        CancelButton = close;
        bar.Controls.Add(close);
        Controls.Add(bar);
    }

    // Opens by itself once a week, always on this day
    public static DayOfWeek WeeklyDay = DayOfWeek.Sunday;

    public static bool Due(DateTime today)
    {
        return today.DayOfWeek == WeeklyDay
            && Settings.WrappedShown != today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }

    // Any time, from the Library menu
    public static void Open(IWin32Window owner, List<Game> games)
    {
        using (var w = new WrappedWindow(games, false))
            w.ShowDialog(owner);
    }

    public static void OpenWeekly(IWin32Window owner, List<Game> games)
    {
        Settings.WrappedShown = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Settings.Save(); // first, so it can only ever show once
        using (var w = new WrappedWindow(games, true))
            w.ShowDialog(owner);
    }
}

class WrappedCanvas : Panel
{
    readonly List<Game> played,
        top;
    readonly List<KeyValuePair<string, double>> byStore;
    readonly List<Game> topRated;
    readonly double totalMin;
    readonly int playedCount;
    readonly int beaten,
        completed,
        playing,
        shelved;
    readonly Dictionary<DateTime, double> dayMap;
    readonly int streak,
        busiestMin;
    readonly DateTime busiestDay;
    const int HeatWeeks = 26;
    readonly bool weekly;
    readonly double weekMin,
        lastWeekMin;
    readonly int weekDays;

    public WrappedCanvas(List<Game> all, bool weekly)
    {
        this.weekly = weekly;
        DoubleBuffered = true;
        BackColor = Theme.Bg;
        Dock = DockStyle.Top;
        Width = 600;
        var games = all ?? new List<Game>();
        played = games.Where(g => g != null && g.MinutesPlayed > 0).ToList();
        playedCount = played.Count;
        totalMin = played.Sum(g => g.MinutesPlayed);
        top = played.OrderByDescending(g => g.MinutesPlayed).Take(5).ToList();
        byStore = played
            .GroupBy(g => g.Store ?? "?")
            .Select(gr => new KeyValuePair<string, double>(gr.Key, gr.Sum(x => x.MinutesPlayed)))
            .OrderByDescending(x => x.Value)
            .Take(6)
            .ToList();

        foreach (var g in games)
        {
            string st;
            if (g == null || !Settings.Completion.TryGetValue(g.Key, out st))
                continue;
            if (st == "beaten")
                beaten++;
            else if (st == "completed")
                completed++;
            else if (st == "playing")
                playing++;
            else if (st == "abandoned")
                shelved++;
        }
        topRated = games
            .Where(g =>
            {
                int r;
                return g != null && Settings.Ratings.TryGetValue(g.Key, out r) && r >= 4;
            })
            .OrderByDescending(g => Settings.Ratings[g.Key])
            .ThenByDescending(g => g.MinutesPlayed)
            .Take(5)
            .ToList();

        dayMap = PlayHistory.DaysFrom(DateTime.Today.AddDays(-7 * HeatWeeks));
        // current streak: consecutive days up to today with any play
        var d = DateTime.Today;
        while (dayMap.ContainsKey(d) && dayMap[d] > 0)
        {
            streak++;
            d = d.AddDays(-1);
        }
        foreach (var kv in dayMap)
            if (kv.Value > busiestMin)
            {
                busiestMin = (int)kv.Value;
                busiestDay = kv.Key;
            }

        // the last 7 days, today included, and the 7 before them
        for (int i = 0; i < 14; i++)
        {
            double m;
            if (!dayMap.TryGetValue(DateTime.Today.AddDays(-i), out m) || m <= 0)
                continue;
            if (i < 7)
            {
                weekMin += m;
                weekDays++;
            }
            else
                lastWeekMin += m;
        }

        int h = 70; // title
        h += 30 + 84; // this week
        h += 30; // "all time" heading
        h += 84; // headline tiles
        h += 34; // fun fact
        h += 40 + Math.Max(1, top.Count) * 34 + 16; // top games
        h += 40 + Math.Max(1, byStore.Count) * 34 + 16; // by store
        h += 40 + 70 + 16; // finishes
        h += 40 + 7 * 15 + 44; // heatmap + streak line
        if (topRated.Count > 0)
            h += 40 + topRated.Count * 26 + 10;
        h += 40; // footer
        Height = h;
    }

    static string Hrs(double min)
    {
        if (min < 60)
            return (int)min + " min";
        double hh = min / 60.0;
        return hh < 10 ? hh.ToString("0.0") + " h" : ((int)hh) + " h";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int x = 24,
            y = 22,
            w = Width - 48;

        // (the present is drawn in Windows' own picture font: the text font has no such sign, and an empty box showed instead)
        float tx = x;
        if (Program.Linux)
            tx = x + g.MeasureString("\uD83C\uDF81 ", Theme.Font(19, FontStyle.Bold)).Width;
        else
            tx = x + 42;
        Program.Try(() =>
        {
            if (Program.Linux)
                g.DrawString("\uD83C\uDF81", Theme.Font(19, FontStyle.Bold), Brushes.White, x, y);
            else
                using (var sign = new Font("Segoe UI Emoji", 17))
                    g.DrawString("\uD83C\uDF81", sign, Brushes.White, x - 4, y + 1);
        });
        g.DrawString(Lang.T(weekly ? "Your weekly Wrapped" : "Gaming Wrapped"), Theme.Font(19, FontStyle.Bold), Brushes.White, tx, y);
        using (var d = new SolidBrush(Theme.Dim))
            g.DrawString(Lang.T("Your gaming, all wrapped up"), Theme.Font(9.5f), d, x + 1, y + 32);
        y += 66;

        if (played.Count == 0)
        {
            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(
                    Lang.T("No playtime yet \u2014 launch a game from Netbeast and your Wrapped will fill up here."),
                    Theme.Font(10),
                    b,
                    x,
                    y
                );
            return;
        }

        // this week
        y = Section(g, "This week", x, y, w);
        int third = (w - 24) / 3;
        double diff = weekMin - lastWeekMin;
        DrawTile(g, x, y, third, 64, Hrs(weekMin), "played in the last 7 days");
        DrawTile(g, x + third + 12, y, third, 64, weekDays + " / 7", weekDays == 1 ? "day with a game" : "days with a game");
        DrawTile(
            g,
            x + 2 * (third + 12),
            y,
            third,
            64,
            Math.Abs(diff) < 1 ? "Same" : (diff > 0 ? "+" : "\u2212") + Hrs(Math.Abs(diff)),
            "vs the week before"
        );
        y += 84;
        y = Section(g, "All time", x, y, w);

        // headline tiles
        DrawTile(g, x, y, (w - 16) / 2, 64, Hrs(totalMin), "hours at the controller");
        DrawTile(g, x + (w - 16) / 2 + 16, y, (w - 16) / 2, 64, playedCount.ToString(), playedCount == 1 ? "game played" : "games played");
        y += 84;

        // fun fact
        double totalHours = totalMin / 60.0;
        string fact =
            totalHours >= 24
                ? "That's about " + (totalHours / 24.0).ToString("0.0") + " full days of gaming."
                : "That's " + Hrs(totalMin) + " well spent.";
        using (var d = new SolidBrush(Theme.Dim))
            g.DrawString(fact, Theme.Font(10, FontStyle.Italic), d, x, y);
        y += 34;

        double maxTop = top.Count > 0 ? top[0].MinutesPlayed : 1;
        y = Section(g, "Your top games", x, y, w);
        int rank = 1;
        foreach (var gm in top)
        {
            y = StatsCanvas.Bar(g, x, y, w, rank + ".  " + gm.Name, gm.MinutesPlayed, maxTop, Hrs(gm.MinutesPlayed), Theme.Accent);
            rank++;
        }
        y += 16;

        double maxStore = byStore.Count > 0 ? byStore[0].Value : 1;
        y = Section(g, "Where you played", x, y, w);
        foreach (var s in byStore)
        {
            y = StatsCanvas.Bar(g, x, y, w, s.Key, s.Value, maxStore, Hrs(s.Value), Theme.StoreColor(s.Key));
        }
        y += 16;

        // finishes
        y = Section(g, "Finishes", x, y, w);
        int tw = (w - 3 * 12) / 4;
        DrawTile(g, x + 0 * (tw + 12), y, tw, 62, beaten.ToString(), "beaten");
        DrawTile(g, x + 1 * (tw + 12), y, tw, 62, completed.ToString(), "100%");
        DrawTile(g, x + 2 * (tw + 12), y, tw, 62, playing.ToString(), "playing");
        DrawTile(g, x + 3 * (tw + 12), y, tw, 62, shelved.ToString(), "shelved");
        y += 70 + 16;

        // heatmap
        y = Section(g, "Your play, day by day", x, y, w);
        y = Heatmap(g, x, y, w);
        string streakText = streak > 0 ? "\uD83D\uDD25 " + streak + "-day streak" : "No active streak \u2014 play today to start one";
        using (var sb = new SolidBrush(streak > 0 ? Theme.Accent : Theme.Dim))
            g.DrawString(streakText, Theme.Font(9.5f, FontStyle.Bold), sb, x, y);
        if (busiestMin > 0)
            using (var d = new SolidBrush(Theme.Dim))
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString(
                    Lang.T("Busiest day: " + busiestDay.ToString("MMM d") + " (" + Hrs(busiestMin) + ")"),
                    Theme.Font(9),
                    d,
                    new RectangleF(x, y, w, 18),
                    right
                );
        y += 44;

        // top rated
        if (topRated.Count > 0)
        {
            y = Section(g, "Your favorites", x, y, w);
            using (var left = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
            {
                foreach (var gm in topRated)
                {
                    g.DrawString(gm.Name, Theme.Font(10), Brushes.White, new RectangleF(x, y, w - 120, 20), left);
                    int r = Settings.Ratings[gm.Key];
                    using (var gold = new SolidBrush(Color.FromArgb(255, 200, 70)))
                        g.DrawString(
                            new string('\u2605', r) + new string('\u2606', 5 - r),
                            Theme.Font(10),
                            gold,
                            new RectangleF(x + w - 120, y, 120, 20),
                            right
                        );
                    y += 26;
                }
            }
            y += 10;
        }

        using (var d = new SolidBrush(Theme.Dim))
            g.DrawString(Lang.T("Based on time tracked by Netbeast. The day-by-day heatmap fills in as you play."), Theme.Font(8), d, x, y);
    }

    int Heatmap(Graphics g, int x, int y, int w)
    {
        const int cell = 13,
            gap = 2,
            step = cell + gap;
        var start = DateTime.Today.AddDays(-(int)DateTime.Today.DayOfWeek - 7 * (HeatWeeks - 1)); // Sunday of the oldest week
        for (int col = 0; col < HeatWeeks; col++)
        {
            for (int row = 0; row < 7; row++)
            {
                var date = start.AddDays(col * 7 + row);
                if (date > DateTime.Today)
                    continue;
                double m;
                dayMap.TryGetValue(date, out m);
                var rect = new Rectangle(x + col * step, y + row * step, cell, cell);
                using (var p = Theme.Round(rect, 3))
                using (var b = new SolidBrush(CellColor(m)))
                    g.FillPath(b, p);
            }
        }
        return y + 7 * step + 8;
    }

    static Color CellColor(double minutes)
    {
        if (minutes <= 0)
            return Theme.PanelHi;
        int lvl =
            minutes < 30 ? 0
            : minutes < 90 ? 1
            : minutes < 180 ? 2
            : 3;
        int[] alpha = { 95, 150, 200, 255 };
        return Color.FromArgb(alpha[lvl], Theme.Accent);
    }

    void DrawTile(Graphics g, int x, int y, int w, int h, string big, string small)
    {
        using (var p = Theme.Round(new RectangleF(x, y, w, h), 10))
        using (var b = new SolidBrush(Theme.Panel))
            g.FillPath(b, p);
        g.DrawString(big, Theme.Font(w < 140 ? 18 : 20, FontStyle.Bold), Brushes.White, x + 12, y + 8);
        using (var d = new SolidBrush(Theme.Dim))
        using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString(small, Theme.Font(8.5f), d, new RectangleF(x + 13, y + h - 22, w - 18, 18), fmt);
    }

    int Section(Graphics g, string t, int x, int y, int w)
    {
        using (var b = new SolidBrush(Theme.Accent))
            g.DrawString(t, Theme.Font(12, FontStyle.Bold), b, x, y);
        return y + 30;
    }
}
