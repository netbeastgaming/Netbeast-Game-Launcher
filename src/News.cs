// Netbeast - scrolling game news headlines (titles and links from public RSS feeds)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;

class NewsItem
{
    public string Title,
        Link,
        Source;
    public float Width;
}

static class News
{
    static readonly string[][] feeds =
    {
        new[] { "PC Gamer", "https://www.pcgamer.com/rss/" },
        new[] { "GameSpot", "https://www.gamespot.com/feeds/game-news" },
        new[] { "Polygon", "https://www.polygon.com/rss/index.xml" },
        new[] { "Rock Paper Shotgun", "https://www.rockpapershotgun.com/feed" },
    };

    public static List<NewsItem> Fetch()
    {
        var bySource = new List<List<NewsItem>>();
        foreach (var f in feeds)
            Program.Try(() =>
            {
                string xml;
                using (var w = Web.Client())
                {
                    w.Headers[HttpRequestHeader.UserAgent] = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Netbeast/" + Program.Version;
                    xml = w.DownloadString(f[1]);
                }
                var doc = XDocument.Parse(xml.TrimStart('\uFEFF', ' ', '\r', '\n', '\t'));
                var list = new List<NewsItem>();
                foreach (var it in doc.Descendants().Where(e => e.Name.LocalName == "item" || e.Name.LocalName == "entry").Take(8))
                {
                    var title = Child(it, "title");
                    var link = Child(it, "link");
                    if (string.IsNullOrEmpty(link))
                    { // Atom feeds keep the link in an attribute
                        var l = it.Elements().FirstOrDefault(e => e.Name.LocalName == "link" && e.Attribute("href") != null);
                        if (l != null)
                            link = l.Attribute("href").Value;
                    }
                    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(link))
                        continue;
                    list.Add(
                        new NewsItem
                        {
                            Title = WebUtility.HtmlDecode(title).Replace('\n', ' ').Trim(),
                            Link = link.Trim(),
                            Source = f[0],
                        }
                    );
                }
                lock (bySource)
                    bySource.Add(list);
            });
        // take turns between sources so one site doesn't fill the strip
        var mixed = new List<NewsItem>();
        for (int i = 0; i < 8; i++)
            foreach (var l in bySource)
                if (i < l.Count)
                    mixed.Add(l[i]);
        return mixed;
    }

    static string Child(XElement e, string name)
    {
        var c = e.Elements().FirstOrDefault(x => x.Name.LocalName == name);
        return c == null ? null : c.Value;
    }
}

class NewsTicker : Control
{
    readonly SynchronizationContext ui = Program.Ui ?? new WindowsFormsSynchronizationContext();
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 33 }; // 30 steps a second
    readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer { Interval = 30 * 60 * 1000 };
    readonly List<KeyValuePair<RectangleF, NewsItem>> spots = new List<KeyValuePair<RectangleF, NewsItem>>();
    List<NewsItem> items = new List<NewsItem>();
    string message = "Loading game news...";
    NewsItem hovered;
    float offset;
    const float Speed = 64; // pixels a second: one pixel each time the screen timer comes round
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    double moved;
    int loading;
    const float BadgeWidth = 136,
        Gap = 46;

    public NewsTicker()
    {
        Dock = DockStyle.Bottom;
        Height = 36;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        tick.Tick += delegate
        {
            if (!Showing())
            {
                moved = 0;
                if (tick.Interval != 500)
                    tick.Interval = 500;
                return;
            } // idle/minimized/in-game: wake 2x a second, not 60x
            if (tick.Interval != 15)
                tick.Interval = 15;
            // only the moving headlines are redrawn each step; the label on the left only when its red dot blinks
            // moved by the clock, not by a fixed step: Windows' timers come early and late, and a fixed step makes that show as stutter
            double now = clock.Elapsed.TotalSeconds,
                gone = moved > 0 ? Math.Min(0.1, now - moved) : 0;
            moved = now;
            // Windows doesn't always say the mouse left (it can go straight onto a page inside Netbeast): then the headline
            // would stay underlined and the ticker stopped. So while one is underlined, the mouse is looked for
            if (hovered != null && !ClientRectangle.Contains(PointToClient(Cursor.Position)))
            {
                hovered = null;
                Cursor = Cursors.Default;
                Invalidate();
            }
            if (hovered == null && items.Count > 0 && message == null)
            {
                int was = (int)offset;
                offset += (float)(gone * Speed);
                if ((int)offset != was)
                    Invalidate(new Rectangle((int)BadgeWidth, 0, Width - (int)BadgeWidth, Height));
            }
            bool blink = ((Environment.TickCount / 600) % 2) == 0;
            if (blink != blinkShown)
                Invalidate(new Rectangle(0, 0, (int)BadgeWidth + 1, Height));
        };
        refresh.Tick += delegate
        {
            Load();
        };
    }

    public void Start()
    {
        tick.Start();
        refresh.Start();
        if (items.Count == 0)
            Load();
    }

    // Only move when someone can see it: not while Netbeast is minimized or in the tray, or behind a game that fills the screen
    bool behind;
    int behindAt = Environment.TickCount - 2000;

    bool Showing()
    {
        if (!Visible)
            return false;
        var f = FindForm();
        if (f == null || !f.Visible || f.WindowState == FormWindowState.Minimized)
            return false;
        if (PlayTracker.Current == null)
            return true;
        if (PlayTracker.Resting)
            return false; // on another screen beside the game: the headlines stand still until you're back
        if (Environment.TickCount - behindAt > 1000)
        {
            behindAt = Environment.TickCount;
            behind = LaunchNotice.Hidden(f);
        }
        return !behind;
    }

    // The headlines are drawn once into a strip; each step just slides that picture (redrawing all the text 60 times a second was costly)
    Bitmap strip;
    NewsItem stripHover;
    List<NewsItem> stripItems;
    int stripHeight;

    void Forget()
    {
        if (strip != null)
        {
            strip.Dispose();
            strip = null;
        }
    }

    Bitmap Strip(Graphics like)
    {
        if (strip != null && stripItems == items && stripHover == hovered && stripHeight == Height)
            return strip;
        Forget();
        var titleFont = Theme.Font(9.5f);
        var sourceFont = Theme.Font(8.5f, FontStyle.Bold);
        foreach (var n in items)
            if (n.Width == 0)
                n.Width = like.MeasureString(n.Source, sourceFont).Width + 8 + like.MeasureString(n.Title, titleFont).Width + Gap;
        int w = Math.Max(1, (int)Math.Ceiling(items.Sum(n => n.Width)));
        var b = new Bitmap(w, Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb); // (the format Windows draws fastest)
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.FromArgb(17, 18, 26));
            float x = 0;
            using (var gold = new SolidBrush(Theme.Gold))
            using (var dot = new SolidBrush(Theme.Accent))
            using (var pen = new Pen(Theme.Cyan))
                foreach (var n in items)
                {
                    var sw = g.MeasureString(n.Source, sourceFont).Width;
                    g.DrawString(n.Source, sourceFont, gold, x, 10);
                    var tx = x + sw + 8;
                    var tw = n.Width - sw - 8 - Gap;
                    bool over = n == hovered;
                    g.DrawString(n.Title, titleFont, over ? Brushes.White : Brushes.Gainsboro, tx, 8.5f);
                    if (over)
                        g.DrawLine(pen, tx + 2, 27, tx + tw - 2, 27);
                    g.FillEllipse(dot, x + n.Width - Gap / 2 - 3, 15, 6, 6);
                    x += n.Width;
                }
        }
        strip = b;
        stripItems = items;
        stripHover = hovered;
        stripHeight = Height;
        return strip;
    }

    public void Stop()
    {
        tick.Stop();
        refresh.Stop();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tick.Dispose();
            refresh.Dispose();
            Forget();
        }
        base.Dispose(disposing);
    }

    void Load()
    {
        if (Interlocked.Exchange(ref loading, 1) == 1)
            return;
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                List<NewsItem> list;
                try
                {
                    list = News.Fetch();
                }
                catch
                {
                    list = new List<NewsItem>();
                }
                ui.Post(
                    delegate
                    {
                        loading = 0;
                        if (list.Count > 0)
                        {
                            items = list;
                            message = null;
                            offset = 0;
                        }
                        else if (items.Count == 0)
                            message = "Couldn't load game news right now. It will try again soon.";
                        Invalidate();
                    },
                    null
                );
            }
        );
    }

    internal void SetItems(List<NewsItem> list)
    {
        items = list;
        message = null;
        offset = 0;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = spots.FirstOrDefault(s => s.Key.Contains(e.Location)).Value;
        if (hit != hovered)
        {
            hovered = hit;
            Cursor = hit != null ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hovered = null;
        Invalidate();
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (hovered != null)
        {
            var link = hovered.Link;
            Program.Try(() => Program.Open(link));
        }
    }

    bool blinkShown;

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Draw(e.Graphics, e.ClipRectangle);
        }
        catch { }
    }

    void Draw(Graphics g, Rectangle area)
    {
        g.Clear(Color.FromArgb(17, 18, 26));
        using (var line = new Pen(Theme.Line))
            g.DrawLine(line, 0, 0, Width, 0);
        var titleFont = Theme.Font(9.5f);

        if (area.Right <= BadgeWidth) { } // only the label changed
        else if (message != null)
        {
            spots.Clear();
            using (var dim = new SolidBrush(Theme.Dim))
                g.DrawString(message, titleFont, dim, BadgeWidth + 16, 9);
        }
        else if (items.Count > 0)
        {
            spots.Clear();
            var picture = Strip(g);
            float total = items.Sum(n => n.Width);
            if (total > 0)
                offset %= total;
            g.SetClip(new RectangleF(BadgeWidth, 0, Width - BadgeWidth, Height));
            float start = BadgeWidth + 14 - (int)offset;
            for (float x0 = start; x0 < Width; x0 += total)
            {
                g.DrawImageUnscaled(picture, (int)Math.Round(x0), 0);
                if (total <= 0)
                    break;
            }
            // where each headline is now, for hovering and clicking
            float x = start;
            int i = 0;
            while (x < Width && i < items.Count * 3 && total > 0)
            {
                var n = items[i % items.Count];
                if (x + n.Width > BadgeWidth)
                    spots.Add(new KeyValuePair<RectangleF, NewsItem>(new RectangleF(x, 0, n.Width - Gap / 2, Height), n));
                x += n.Width;
                i++;
            }
            g.ResetClip();
            // soft fade at both ends of the strip
            using (
                var fade = new LinearGradientBrush(
                    new RectangleF(BadgeWidth, 0, 30, Height),
                    Color.FromArgb(17, 18, 26),
                    Color.FromArgb(0, 17, 18, 26),
                    0f
                )
            )
                g.FillRectangle(fade, BadgeWidth, 0, 30, Height);
            using (
                var fade = new LinearGradientBrush(
                    new RectangleF(Width - 40, 0, 40, Height),
                    Color.FromArgb(0, 17, 18, 26),
                    Color.FromArgb(17, 18, 26),
                    0f
                )
            )
                g.FillRectangle(fade, Width - 40, 0, 40, Height);
        }

        // label on the left
        if (area.Left >= BadgeWidth)
            return; // only the headlines moved
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var badge = new RectangleF(10, 6, BadgeWidth - 20, Height - 12);
        using (var p = Theme.Round(badge, 6))
        using (var b = new LinearGradientBrush(badge, Theme.Accent, Color.FromArgb(170, 70, 255), 0f))
            g.FillPath(b, p);
        bool blink = ((Environment.TickCount / 600) % 2) == 0;
        blinkShown = blink;
        using (var red = new SolidBrush(blink ? Color.FromArgb(255, 80, 90) : Color.FromArgb(150, 255, 80, 90)))
            g.FillEllipse(red, badge.X + 9, badge.Y + 9, 7, 7);
        g.DrawString("GAME NEWS", Theme.Font(8.5f, FontStyle.Bold), Brushes.White, badge.X + 21, badge.Y + 4);
    }
}
