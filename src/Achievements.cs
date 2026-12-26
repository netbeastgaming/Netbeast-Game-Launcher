// Netbeast - Steam achievements, read from the data Steam already saves on this PC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class Achievement
{
    public string Id,
        Name,
        About;
    public bool Done;
    public DateTime? Unlocked;
    public float Global = -1;
}

// What Steam saved about one game's achievements. Steam's library page keeps a short list of them
// plus the true totals, so Done/Total come from those totals when they're there.
class AchievementSummary
{
    public List<Achievement> Items = new List<Achievement>();
    public int Done,
        Total;
    public int Percent
    {
        get { return Total == 0 ? 0 : 100 * Done / Total; }
    }
}

static class SteamAchievements
{
    static readonly Dictionary<string, KeyValuePair<DateTime, AchievementSummary>> cache =
        new Dictionary<string, KeyValuePair<DateTime, AchievementSummary>>();
    static string[] accounts;
    static DateTime accountsAt;

    // null when Steam has nothing saved for this game on this PC
    public static AchievementSummary For(string appId)
    {
        if (string.IsNullOrEmpty(appId) || Library.SteamRoot == null)
            return null;
        var userdata = Path.Combine(Library.SteamRoot, "userdata");
        if (accounts == null || (DateTime.Now - accountsAt).TotalMinutes > 5)
        {
            accounts = Directory.Exists(userdata) ? Directory.GetDirectories(userdata) : new string[0];
            accountsAt = DateTime.Now;
        }
        // one file per game for each account on this PC; use the newest
        var file = accounts
            .Select(d => Path.Combine(d, "config", "librarycache", appId + ".json"))
            .Where(File.Exists)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        if (file == null)
            return null;
        var stamp = File.GetLastWriteTimeUtc(file);
        lock (cache)
        {
            KeyValuePair<DateTime, AchievementSummary> hit;
            if (cache.TryGetValue(file, out hit) && hit.Key == stamp)
                return hit.Value;
        }
        var sum = Parse(File.ReadAllText(file, System.Text.Encoding.UTF8));
        lock (cache)
            cache[file] = new KeyValuePair<DateTime, AchievementSummary>(stamp, sum);
        return sum;
    }

    internal static AchievementSummary Parse(string json)
    {
        var items = Json.Objects(json, "strID")
            .Select(o =>
            {
                var a = new Achievement
                {
                    Id = Json.Text(o, "strID"),
                    Name = Json.Text(o, "strName"),
                    About = Json.Text(o, "strDescription"),
                    Done = Regex.IsMatch(o, "\"bAchieved\"\\s*:\\s*true"),
                };
                long t;
                if (long.TryParse(Json.Number(o, "rtUnlocked"), out t) && t > 0)
                    a.Unlocked = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime();
                float f;
                if (
                    float.TryParse(
                        Json.Number(o, "flAchieved"),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out f
                    )
                )
                    a.Global = f;
                return a;
            })
            .Where(a => a.Id != "")
            .GroupBy(a => a.Id)
            .Select(x => x.First())
            .ToList();
        if (items.Count == 0)
            return null;
        var sum = new AchievementSummary
        {
            Items = items,
            Done = items.Count(a => a.Done),
            Total = items.Count,
        };
        int n;
        if (int.TryParse(Json.Number(json, "nTotal"), out n) && n >= sum.Total)
        {
            sum.Total = n;
            if (int.TryParse(Json.Number(json, "nAchieved"), out n) && n >= sum.Done && n <= sum.Total)
                sum.Done = n;
        }
        return sum;
    }
}

class AchievementsWindow : Form
{
    readonly ListBox list = new ListBox
    {
        Dock = DockStyle.Fill,
        DrawMode = DrawMode.OwnerDrawFixed,
        ItemHeight = 72,
        BorderStyle = BorderStyle.None,
        IntegralHeight = false,
    };
    readonly TextBox search = new TextBox
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        Font = Theme.Font(11),
    };
    readonly Panel header = new Panel { Dock = DockStyle.Top, Height = 120 };
    readonly Label message = new Label
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Theme.Dim,
        Visible = false,
        Font = Theme.Font(11),
    };
    readonly List<Button> tabs = new List<Button>();
    List<Achievement> items = new List<Achievement>();
    readonly string game;
    string filter = "All";
    int done,
        total;

    internal AchievementsWindow(string name)
    {
        game = name;
        Text = name + " - Achievements";
        Size = new Size(780, 660);
        MinimumSize = new Size(560, 420);
        StartPosition = FormStartPosition.CenterParent;
        DoubleBuffered = true;
        Font = Theme.Font(10);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
        Native.BlackTitleBar(this);
        list.BackColor = Theme.Bg;
        list.ForeColor = Color.White;
        list.DrawItem += DrawRow;
        header.Paint += (o, e) =>
        {
            try
            {
                DrawHeader(e.Graphics);
            }
            catch { }
        };
        header.Resize += delegate
        {
            header.Invalidate();
        };

        var bar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 52,
            Padding = new Padding(18, 8, 18, 8),
        };
        var searchBox = new Card
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.PanelHi,
            Padding = new Padding(10, 6, 10, 4),
        };
        search.BackColor = Theme.PanelHi;
        search.ForeColor = Color.White;
        Theme.Placeholder(search, "Search achievements");
        search.TextChanged += delegate
        {
            Refill();
        };
        searchBox.Controls.Add(search);
        var tabRow = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 316 };
        foreach (var t in new[] { "All", "Unlocked", "Locked" })
        {
            var which = t;
            var b = Theme.FlatButton(t, 96, 34);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.Tag = t;
            b.Margin = new Padding(0, 0, 8, 0);
            b.Click += delegate
            {
                filter = which;
                Refill();
            };
            tabs.Add(b);
            tabRow.Controls.Add(b);
        }
        bar.Controls.Add(searchBox);
        bar.Controls.Add(tabRow);
        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 4, 18, 14) };
        host.Controls.Add(list);
        host.Controls.Add(message);
        Controls.Add(host);
        Controls.Add(bar);
        Controls.Add(header);
    }

    public static void Open(IWin32Window owner, Game g)
    {
        var w = new AchievementsWindow(g.Name);
        try
        {
            w.LoadFrom(g.AppId);
        }
        catch (Exception x)
        {
            w.Say("Couldn't read Steam's saved data.\n" + x.Message);
        }
        w.Show(owner);
    }

    void Say(string text)
    {
        message.Text = text;
        message.Visible = true;
        list.Visible = false;
        header.Invalidate();
    }

    void LoadFrom(string appId)
    {
        if (Library.SteamRoot == null || !Directory.Exists(Path.Combine(Library.SteamRoot, "userdata")))
        {
            Say("Steam data folder not found.");
            return;
        }
        var sum = SteamAchievements.For(appId);
        if (sum == null)
        {
            Say("Nothing saved yet.\nOpen this game's page in your Steam library, then try again.");
            return;
        }
        Populate(sum.Items, sum.Done, sum.Total);
    }

    internal void Populate(List<Achievement> found, int doneCount = -1, int totalCount = -1)
    {
        items = found.OrderByDescending(a => a.Done).ThenByDescending(a => a.Unlocked ?? DateTime.MinValue).ToList();
        done = doneCount >= 0 ? doneCount : items.Count(a => a.Done);
        total = totalCount >= 0 ? totalCount : items.Count;
        Refill();
        header.Invalidate();
    }

    void Refill()
    {
        foreach (var t in tabs)
            t.BackColor = (string)t.Tag == filter ? Theme.Accent : Theme.Panel;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var a in items)
            if (
                (filter == "All" || (filter == "Unlocked") == a.Done)
                && (a.Name + " " + a.About).IndexOf(search.Text, StringComparison.OrdinalIgnoreCase) >= 0
            )
                list.Items.Add(a);
        list.EndUpdate();
        if (items.Count > 0)
        {
            message.Visible = list.Items.Count == 0;
            if (message.Visible)
                message.Text = "No achievements match.";
            list.Visible = !message.Visible;
        }
    }

    void DrawHeader(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new LinearGradientBrush(header.ClientRectangle, Color.FromArgb(52, 40, 120), Theme.Bg, 90f))
            g.FillRectangle(back, header.ClientRectangle);
        using (var gold = new SolidBrush(Theme.Gold))
        { // trophy
            g.FillPie(gold, 26, 22, 44, 50, 0, 180);
            g.FillRectangle(gold, 43, 62, 10, 12);
            g.FillRectangle(gold, 33, 74, 30, 7);
            using (var pen = new Pen(Theme.Gold, 4))
            {
                g.DrawArc(pen, 16, 28, 18, 18, 90, 180);
                g.DrawArc(pen, 62, 28, 18, 18, 270, 180);
            }
        }
        using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            g.DrawString(game, Theme.Font(18, FontStyle.Bold), Brushes.White, new RectangleF(94, 16, header.Width - 112, 34), fmt);
            var pct = total == 0 ? 0 : 100 * done / total;
            g.DrawString(
                Lang.T(total == 0 ? "Achievements" : done + " of " + total + " unlocked  \u00B7  " + pct + "%"),
                Theme.Font(10),
                Brushes.Gainsboro,
                96,
                52
            );
        }
        var track = new RectangleF(96, 84, Math.Max(40, header.Width - 132), 14);
        using (var p = Theme.Round(track, 7))
        using (var b = new SolidBrush(Color.FromArgb(55, 255, 255, 255)))
            g.FillPath(b, p);
        if (total > 0 && done > 0)
        {
            var fill = new RectangleF(track.X, track.Y, Math.Max(14, track.Width * done / total), track.Height);
            using (var p = Theme.Round(fill, 7))
            using (var b = new LinearGradientBrush(track, Theme.Accent, Theme.Gold, 0f))
                g.FillPath(b, p);
        }
    }

    void DrawRow(object o, DrawItemEventArgs e)
    {
        if (e.Index < 0)
            return;
        try
        {
            var a = (Achievement)list.Items[e.Index];
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Bg))
                g.FillRectangle(bg, e.Bounds);
            var card = new RectangleF(e.Bounds.X, e.Bounds.Y + 4, e.Bounds.Width - 2, e.Bounds.Height - 8);
            using (var p = Theme.Round(card, 10))
            {
                using (var b = new SolidBrush(a.Done ? Color.FromArgb(40, 37, 72) : Theme.Panel))
                    g.FillPath(b, p);
                if (a.Done)
                    using (var pen = new Pen(Color.FromArgb(120, Theme.Gold)))
                        g.DrawPath(pen, p);
            }
            var ic = new RectangleF(card.X + 12, card.Y + 10, 44, 44);
            using (var b = new SolidBrush(a.Done ? Theme.Gold : Color.FromArgb(52, 56, 74)))
                g.FillEllipse(b, ic);
            if (a.Done)
                using (
                    var pen = new Pen(Color.FromArgb(40, 30, 0), 4)
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round,
                        LineJoin = LineJoin.Round,
                    }
                )
                    g.DrawLines(
                        pen,
                        new[] { new PointF(ic.X + 12, ic.Y + 23), new PointF(ic.X + 20, ic.Y + 31), new PointF(ic.X + 33, ic.Y + 14) }
                    );
            else
            {
                using (var pen = new Pen(Color.FromArgb(150, 156, 178), 3))
                    g.DrawArc(pen, ic.X + 15, ic.Y + 9, 14, 16, 180, 180);
                using (var b = new SolidBrush(Color.FromArgb(150, 156, 178)))
                    g.FillRectangle(b, ic.X + 12, ic.Y + 22, 20, 14);
            }
            float left = card.X + 70,
                width = card.Width - 70 - 110;
            using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var wrap = new StringFormat { Trimming = StringTrimming.EllipsisWord })
            using (var dim = new SolidBrush(Theme.Dim))
            using (var tag = new SolidBrush(a.Done ? Theme.Gold : Theme.Dim))
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
            {
                g.DrawString(
                    a.Name,
                    Theme.Font(11, FontStyle.Bold),
                    a.Done ? Brushes.White : Brushes.Gainsboro,
                    new RectangleF(left, card.Y + 8, width, 24),
                    one
                );
                g.DrawString(
                    Lang.T(string.IsNullOrEmpty(a.About) ? "Hidden achievement" : a.About),
                    Theme.Font(9),
                    dim,
                    new RectangleF(left, card.Y + 32, width, 32),
                    wrap
                );
                g.DrawString(
                    Lang.T(a.Done ? "UNLOCKED" : "LOCKED"),
                    Theme.Font(8.5f, FontStyle.Bold),
                    tag,
                    new RectangleF(card.Right - 104, card.Y + 24, 92, 20),
                    right
                );
            }
        }
        catch { }
    }
}

// A small card that appears beside a game when the mouse rests on it: the game's details and,
// for Steam games, its achievements. Clicking the card opens the full achievements window.
class HoverCard : Form
{
    static HoverCard current;
    readonly Control anchor;
    readonly Game game;
    readonly string[] info;
    readonly AchievementSummary sum;
    readonly List<Achievement> recent,
        next;
    readonly Action<Game> openAll;
    readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 100 };
    DateTime outsideSince = DateTime.MaxValue;
    const int W = 330;

    public static void HideNow()
    {
        if (current != null && !current.IsDisposed)
        {
            var c = current;
            current = null;
            c.Close();
        }
        current = null;
    }

    public static void Show(Control tile, Game g, string details, Action<Game> openAll)
    {
        HideNow();
        if (tile == null || tile.IsDisposed || !tile.Visible)
            return;
        AchievementSummary s = null;
        if (g.Store == "Steam")
            try
            {
                s = SteamAchievements.For(g.AppId);
            }
            catch { }
        else if ((details ?? "").Trim().IndexOf('\n') < 0)
            return; // nothing beyond the name to show
        current = new HoverCard(tile, g, details, s, openAll);
        current.Place();
        current.Show();
    }

    HoverCard(Control tile, Game g, string details, AchievementSummary s, Action<Game> open)
    {
        anchor = tile;
        game = g;
        sum = s;
        openAll = open;
        info = (details ?? "").Split(new[] { '\n' }).Skip(1).Where(l => l.Trim() != "").ToArray(); // line 1 is the name, drawn as the title
        recent =
            s == null
                ? new List<Achievement>()
                : s.Items.Where(a => a.Done).OrderByDescending(a => a.Unlocked ?? DateTime.MinValue).Take(3).ToList();
        next = s == null ? new List<Achievement>() : s.Items.Where(a => !a.Done).OrderByDescending(a => a.Global).Take(3).ToList();
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Panel;
        ForeColor = Color.White;
        DoubleBuffered = true;
        Font = Theme.Font(9);
        Cursor = s != null ? Cursors.Hand : Cursors.Default;
        Size = new Size(W, Measure());
        watch.Tick += delegate
        {
            Check();
        };
        watch.Start();
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80 | 0x8; // no-activate, tool window (no taskbar/alt-tab), topmost
            return p;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            watch.Dispose();
        base.Dispose(disposing);
    }

    int Measure()
    {
        int h = 14 + 26 + info.Length * 18 + 8;
        if (sum != null)
        {
            h += 50;
            if (recent.Count > 0)
                h += 24 + recent.Count * 40;
            if (next.Count > 0)
                h += 24 + next.Count * 40;
            h += 30;
        }
        else if (game.Store == "Steam")
            h += 40;
        return h + 8;
    }

    void Place()
    {
        var r = anchor.RectangleToScreen(anchor.ClientRectangle);
        var area = Screen.FromRectangle(r).WorkingArea;
        int x,
            y;
        if (r.Width > W * 1.5)
        { // list rows are wide: sit under the mouse instead of beside the row
            x = Cursor.Position.X + 18;
            y = r.Bottom + 4;
            if (y + Height > area.Bottom)
                y = r.Top - 4 - Height;
        }
        else
        {
            x = r.Right + 10;
            y = r.Top;
            if (x + W > area.Right)
                x = r.Left - 10 - W;
        }
        x = Math.Max(area.Left + 4, Math.Min(x, area.Right - W - 4));
        y = Math.Max(area.Top + 4, Math.Min(y, area.Bottom - Height - 4));
        Location = new Point(x, y);
    }

    void Check()
    {
        try
        {
            var owner = anchor.IsDisposed ? null : anchor.FindForm();
            if (
                owner == null
                || !anchor.Visible
                || !owner.Visible
                || owner.WindowState == FormWindowState.Minimized
                || (anchor.ContextMenuStrip != null && anchor.ContextMenuStrip.Visible)
            )
            {
                HideNow();
                return;
            }
            var at = Cursor.Position;
            if (HoverTips.On(anchor) || Bounds.Contains(at))
            {
                outsideSince = DateTime.MaxValue;
                return;
            }
            if (outsideSince == DateTime.MaxValue)
                outsideSince = DateTime.Now;
            if ((DateTime.Now - outsideSince).TotalMilliseconds > 250)
                HideNow(); // a moment to move across onto the card
        }
        catch
        {
            HideNow();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (sum == null || openAll == null)
            return;
        var g = game;
        var open = openAll;
        HideNow();
        open(g);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Draw(e.Graphics);
        }
        catch { }
    }

    void Draw(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var edge = new Pen(Theme.Accent, 2))
            g.DrawRectangle(edge, 1, 1, Width - 2, Height - 2);
        using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        using (var dim = new SolidBrush(Theme.Dim))
        using (var soft = new SolidBrush(Color.FromArgb(200, 208, 222)))
        {
            float y = 14;
            g.DrawString(game.Name, Theme.Font(12, FontStyle.Bold), Brushes.White, new RectangleF(14, y, W - 28, 24), one);
            y += 26;
            foreach (var line in info)
            {
                g.DrawString(line, Theme.Font(8.5f), soft, new RectangleF(14, y, W - 28, 18), one);
                y += 18;
            }
            y += 8;
            if (sum == null)
            {
                if (game.Store == "Steam")
                {
                    Divider(g, ref y);
                    g.DrawString(
                        Lang.T("\uD83C\uDFC6  No achievements saved yet. Open this game's page in Steam once to load them."),
                        Theme.Font(8.5f),
                        dim,
                        new RectangleF(14, y, W - 28, 32)
                    );
                }
                return;
            }
            Divider(g, ref y);
            // trophy + totals + bar
            using (var gold = new SolidBrush(Theme.Gold))
            {
                g.FillPie(gold, 15, y - 6, 18, 20, 0, 180);
                g.FillRectangle(gold, 22, y + 3, 4, 10);
                g.FillRectangle(gold, 17, y + 13, 14, 3);
                using (var pen = new Pen(Theme.Gold, 2))
                {
                    g.DrawArc(pen, 11, y - 2, 7, 8, 90, 180);
                    g.DrawArc(pen, 30, y - 2, 7, 8, 270, 180);
                }
            }
            g.DrawString(Lang.T(sum.Done + " of " + sum.Total + " achievements"), Theme.Font(10, FontStyle.Bold), Brushes.White, 42, y);
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
            using (var gold = new SolidBrush(Theme.Gold))
                g.DrawString(sum.Percent + "%", Theme.Font(10, FontStyle.Bold), gold, new RectangleF(14, y, W - 28, 20), right);
            var track = new RectangleF(42, y + 26, W - 56, 8);
            using (var p = Theme.Round(track, 4))
            using (var b = new SolidBrush(Color.FromArgb(55, 255, 255, 255)))
                g.FillPath(b, p);
            if (sum.Done > 0 && sum.Total > 0)
            {
                var fill = new RectangleF(track.X, track.Y, Math.Max(8, track.Width * sum.Done / sum.Total), track.Height);
                using (var p = Theme.Round(fill, 4))
                using (var b = new LinearGradientBrush(track, Theme.Accent, Theme.Gold, 0f))
                    g.FillPath(b, p);
            }
            y += 50;
            if (recent.Count > 0)
            {
                Heading(g, "LATEST UNLOCKED", ref y);
                foreach (var a in recent)
                    Row(g, a, ref y, one, dim);
            }
            if (next.Count > 0)
            {
                Heading(g, sum.Done == 0 ? "TO GET" : "NEXT TO GET", ref y);
                foreach (var a in next)
                    Row(g, a, ref y, one, dim);
            }
            using (var mid = new StringFormat { Alignment = StringAlignment.Center })
            using (var accent = new SolidBrush(Theme.Accent))
                g.DrawString(
                    Lang.T("Click to see all achievements"),
                    Theme.Font(8.5f, FontStyle.Bold),
                    accent,
                    new RectangleF(0, y + 6, W, 18),
                    mid
                );
        }
    }

    static void Divider(Graphics g, ref float y)
    {
        using (var pen = new Pen(Theme.Line))
            g.DrawLine(pen, 14, y, W - 14, y);
        y += 10;
    }

    static void Heading(Graphics g, string text, ref float y)
    {
        using (var b = new SolidBrush(Theme.Dim))
            g.DrawString(text, Theme.Font(7.5f, FontStyle.Bold), b, 14, y + 4);
        y += 24;
    }

    static void Row(Graphics g, Achievement a, ref float y, StringFormat one, Brush dim)
    {
        var ic = new RectangleF(14, y + 3, 28, 28);
        using (var b = new SolidBrush(a.Done ? Theme.Gold : Color.FromArgb(52, 56, 74)))
            g.FillEllipse(b, ic);
        if (a.Done)
            using (
                var pen = new Pen(Color.FromArgb(40, 30, 0), 3)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round,
                }
            )
                g.DrawLines(
                    pen,
                    new[] { new PointF(ic.X + 8, ic.Y + 14), new PointF(ic.X + 12, ic.Y + 19), new PointF(ic.X + 20, ic.Y + 9) }
                );
        else
        {
            using (var pen = new Pen(Color.FromArgb(150, 156, 178), 2))
                g.DrawArc(pen, ic.X + 10, ic.Y + 6, 8, 10, 180, 180);
            using (var b = new SolidBrush(Color.FromArgb(150, 156, 178)))
                g.FillRectangle(b, ic.X + 8, ic.Y + 13, 12, 9);
        }
        float left = 52,
            width = W - 52 - 14;
        var tag = a.Done
            ? (a.Unlocked.HasValue ? PlayHistory.Relative(a.Unlocked.Value).Replace("Played ", "") : "")
            : (a.Global >= 0 ? a.Global.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "% of players" : "");
        float tagW = 0;
        if (tag != "")
        {
            tagW = g.MeasureString(Lang.T(tag), Theme.Font(7.5f, FontStyle.Bold)).Width + 4;
            using (var b = new SolidBrush(a.Done ? Theme.Gold : Theme.Dim))
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString(Lang.T(tag), Theme.Font(7.5f, FontStyle.Bold), b, new RectangleF(left, y + 3, width, 16), right);
        }
        g.DrawString(a.Name, Theme.Font(9, FontStyle.Bold), Brushes.White, new RectangleF(left, y + 1, width - tagW, 18), one);
        g.DrawString(
            Lang.T(string.IsNullOrEmpty(a.About) ? "Hidden achievement" : a.About),
            Theme.Font(8),
            dim,
            new RectangleF(left, y + 18, width, 16),
            one
        );
        y += 40;
    }
}
