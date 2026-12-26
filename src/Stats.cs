// Netbeast - Playtime stats: a dashboard built from the playtime Netbeast already tracks (total hours, most-played, by store, recent).
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

class StatsWindow : Form
{
    StatsWindow(List<Game> all, bool perf)
    {
        Text = "Playtime stats";
        ClientSize = new Size(560, 640);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(460, 480);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        ShowInTaskbar = false;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);

        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(0),
        };
        var canvas = new StatsCanvas(all);
        scroll.Controls.Add(canvas);
        if (perf)
            Shown += delegate
            {
                scroll.AutoScrollPosition = new Point(0, canvas.PerfAt);
            };
        Controls.Add(scroll);

        var bar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            BackColor = Theme.Panel,
        };
        var close = Theme.FlatButton("Close", 100, 34);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        close.Location = new Point(560 - 20 - 100, 9);
        close.Click += delegate
        {
            Close();
        };
        CancelButton = close;
        bar.Controls.Add(close);
        Controls.Add(bar);
    }

    public static void Open(IWin32Window owner, List<Game> games, bool perf = false)
    {
        using (var w = new StatsWindow(games, perf))
            w.ShowDialog(owner);
    }
}

class StatsCanvas : Panel
{
    readonly List<Game> played,
        top,
        recent;
    readonly List<KeyValuePair<string, double>> byStore;
    readonly double totalMin;
    readonly int playedCount;
    readonly bool steam;
    readonly List<KeyValuePair<PlaySession, string>> runs;
    public readonly int PerfAt; // how games ran, newest first, and where on the page that is

    public StatsCanvas(List<Game> all)
    {
        DoubleBuffered = true;
        BackColor = Theme.Bg;
        Dock = DockStyle.Top;
        Width = 560;
        var games = all ?? new List<Game>();
        played = games.Where(g => g != null && g.MinutesPlayed > 0).ToList();
        playedCount = played.Count;
        totalMin = played.Sum(g => g.MinutesPlayed);
        top = played.OrderByDescending(g => g.MinutesPlayed).Take(8).ToList();
        byStore = played
            .GroupBy(g => g.Store ?? "?")
            .Select(gr => new KeyValuePair<string, double>(gr.Key, gr.Sum(x => x.MinutesPlayed)))
            .OrderByDescending(x => x.Value)
            .ToList();
        recent = games.Where(g => g != null && g.LastPlayed.HasValue).OrderByDescending(g => g.LastPlayed.Value).Take(6).ToList();
        steam = played.Any(g => g.SteamMinutes > 0);
        runs = PerfReport
            .Sessions.Take(15)
            .Select(r => new KeyValuePair<PlaySession, string>(r, PerfReport.Against(r, PerfReport.Usual(r))))
            .ToList();
        PerfAt =
            played.Count == 0
                ? 160
                : 144 + (steam ? 20 : 0) + 28 + top.Count * 34 + 16 + 28 + byStore.Count * 34 + 16 + 28 + recent.Count * 26 + 16;
        Height = PerfAt + 28 + (runs.Count == 0 ? 50 : runs.Count * 62) + 24;
    }

    static string Hrs(double min)
    {
        if (min < 60)
            return (int)min + " min";
        double h = min / 60.0;
        return h < 10 ? h.ToString("0.0") + " h" : ((int)h) + " h";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int x = 24,
            y = 20,
            w = Width - 48;
        g.DrawString(Lang.T("Playtime stats"), Theme.Font(17, FontStyle.Bold), Brushes.White, x, y);
        y += 40;

        // two headline tiles
        DrawTile(g, x, y, (w - 16) / 2, 64, Hrs(totalMin), "total playtime");
        DrawTile(g, x + (w - 16) / 2 + 16, y, (w - 16) / 2, 64, playedCount.ToString(), playedCount == 1 ? "game played" : "games played");
        y += 84;
        if (steam)
        {
            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(
                    Lang.T("Steam games show Steam's own hours, including time played before Netbeast."),
                    Theme.Font(8.5f),
                    b,
                    x,
                    y - 12
                );
            y += 20;
        }

        if (played.Count == 0)
        {
            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(
                    Lang.T("No playtime recorded yet \u2014 launch a game from Netbeast and it'll show up here."),
                    Theme.Font(10),
                    b,
                    x,
                    y
                );
            Perf(g, x, w);
            return;
        }

        double maxTop = top.Count > 0 ? top[0].MinutesPlayed : 1;
        y = Section(g, "Most played", x, y, w);
        foreach (var gm in top)
        {
            y = Bar(g, x, y, w, gm.Name, gm.MinutesPlayed, maxTop, Hrs(gm.MinutesPlayed), Theme.Accent);
        }
        y += 16;

        double maxStore = byStore.Count > 0 ? byStore[0].Value : 1;
        y = Section(g, "By store", x, y, w);
        foreach (var s in byStore)
        {
            y = Bar(g, x, y, w, s.Key, s.Value, maxStore, Hrs(s.Value), Theme.StoreColor(s.Key));
        }
        y += 16;

        y = Section(g, "Recently played", x, y, w);
        using (var dim = new SolidBrush(Theme.Dim))
        using (
            var right = new StringFormat
            {
                Alignment = StringAlignment.Far,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap,
            }
        )
        using (var left = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            foreach (var gm in recent)
            {
                g.DrawString(gm.Name, Theme.Font(10), Brushes.White, new RectangleF(x, y, w - 150, 20), left);
                g.DrawString(PlayHistory.Relative(gm.LastPlayed.Value), Theme.Font(9), dim, new RectangleF(x + w - 150, y, 150, 20), right);
                y += 26;
            }
        }
        Perf(g, x, w);
    }

    // How each session ran: what you played, its frame rate against your usual, and how hot things got
    void Perf(Graphics g, int x, int w)
    {
        int y = Section(g, "How your games ran", x, PerfAt, w);
        using (var dim = new SolidBrush(Theme.Dim))
        using (var good = new SolidBrush(Color.FromArgb(70, 230, 140)))
        using (var bad = new SolidBrush(Color.FromArgb(255, 180, 90)))
        using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
        using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            if (runs.Count == 0)
            {
                g.DrawString(
                    Lang.T(
                        "Nothing yet. Play a game for a few minutes with game FPS on (Settings \u2192 Performance)\nand its frame rate and temperatures will be kept here."
                    ),
                    Theme.Font(9.5f),
                    dim,
                    x,
                    y
                );
                return;
            }
            foreach (var kv in runs)
            {
                var s = kv.Key;
                g.DrawString(s.Name, Theme.Font(10, FontStyle.Bold), Brushes.White, new RectangleF(x, y, w - 170, 20), one);
                g.DrawString(
                    Lang.T(s.When.ToString("MMM d, h:mm tt") + "  \u00B7  " + PlayHistory.Duration(s.Minutes)),
                    Theme.Font(8.5f),
                    dim,
                    new RectangleF(x + w - 200, y + 1, 200, 18),
                    right
                );
                g.DrawString(s.Line, Theme.Font(9.5f), Brushes.Gainsboro, new RectangleF(x, y + 19, w - 160, 18), one);
                if (kv.Value != "")
                    g.DrawString(
                        kv.Value,
                        Theme.Font(9, FontStyle.Bold),
                        kv.Value.Contains("less") ? bad : good,
                        new RectangleF(x + w - 200, y + 19, 200, 18),
                        right
                    );
                g.DrawString(s.Heat, Theme.Font(9), dim, new RectangleF(x, y + 37, w, 18), one);
                y += 62;
            }
        }
    }

    void DrawTile(Graphics g, int x, int y, int w, int h, string big, string small)
    {
        using (var p = Theme.Round(new RectangleF(x, y, w, h), 10))
        using (var b = new SolidBrush(Theme.Panel))
            g.FillPath(b, p);
        g.DrawString(big, Theme.Font(20, FontStyle.Bold), Brushes.White, x + 14, y + 8);
        using (var d = new SolidBrush(Theme.Dim))
            g.DrawString(small, Theme.Font(9), d, x + 15, y + 40);
    }

    int Section(Graphics g, string t, int x, int y, int w)
    {
        using (var b = new SolidBrush(Theme.Accent))
            g.DrawString(t, Theme.Font(12, FontStyle.Bold), b, x, y);
        return y + 28;
    }

    // Also used by Wrapped
    public static int Bar(Graphics g, int x, int y, int w, string name, double val, double max, string valText, Color col)
    {
        using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString(name, Theme.Font(9.5f), Brushes.White, new RectangleF(x, y, w - 90, 18), fmt);
        using (var d = new SolidBrush(Theme.Dim))
        using (var right = new StringFormat { Alignment = StringAlignment.Far })
            g.DrawString(valText, Theme.Font(9, FontStyle.Bold), d, new RectangleF(x + w - 90, y, 90, 18), right);
        float bw = (float)(max > 0 ? val / max : 0) * w;
        if (bw < 3)
            bw = 3;
        using (var p = Theme.Round(new RectangleF(x, y + 20, w, 8), 4))
        using (var b = new SolidBrush(Theme.PanelHi))
            g.FillPath(b, p);
        using (var p = Theme.Round(new RectangleF(x, y + 20, bw, 8), 4))
        using (var b = new SolidBrush(col))
            g.FillPath(b, p);
        return y + 34;
    }
}
