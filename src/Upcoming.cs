// Netbeast - upcoming games: the most-wanted games coming soon on Steam, kept up to date in the background
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

class UpcomingGame
{
    public string Capsule; // the small picture from Steam's list, used when no bigger one can be found
    public string Id,
        Name,
        When; // When: the release date as Steam shows it ("Mar 6, 2027", "Q2 2027", "Coming soon")
    public DateTime Sort; // for ordering: the earliest day it could come out
    public bool ExactDay; // true when Steam gives a full date
    public string Url
    {
        get { return "https://store.steampowered.com/app/" + Id + "/"; }
    }
}

static class Upcoming
{
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromHours(6);
    static string CacheFile
    {
        get { return Path.Combine(Program.DataDir, "upcoming.txt"); }
    }
    public static string ArtDir
    {
        get { return Path.Combine(Program.DataDir, "upcoming-art"); }
    }
    static readonly object gate = new object();
    static List<UpcomingGame> games;
    static DateTime updated = DateTime.MinValue;
    static int refreshing;
    public static event Action Changed; // raised on a background thread after new data or artwork arrives

    public static DateTime Updated
    {
        get
        {
            lock (gate)
            {
                Load();
                return updated;
            }
        }
    }
    public static bool Refreshing
    {
        get { return refreshing == 1; }
    }

    // Games not out yet, soonest first
    public static List<UpcomingGame> List()
    {
        lock (gate)
        {
            Load();
            var today = DateTime.Today;
            // an exact day sorts by that day; "February 2027", "Q2 2027" or "2027" sort after the exact days inside that span
            return games
                .Where(g => !Released(g, today))
                .OrderBy(g =>
                    g.Sort == DateTime.MaxValue ? DateTime.MaxValue
                    : g.ExactDay ? g.Sort
                    : Ends(g)
                )
                .ThenBy(g => g.When == "Coming soon" ? 0 : 1)
                .ToList();
        }
    }

    // Past its date: drop it (a month or quarter counts as passed once it has ended)
    public static bool Released(UpcomingGame g, DateTime today)
    {
        if (g.Sort == DateTime.MaxValue)
            return false;
        if (g.ExactDay)
            return g.Sort < today;
        return Ends(g) < today;
    }

    public static DateTime Ends(UpcomingGame g)
    {
        if (g.ExactDay || g.Sort == DateTime.MaxValue)
            return g.Sort;
        if (Regex.IsMatch(g.When, @"^Q[1-4]"))
            return g.Sort.AddMonths(3).AddDays(-1);
        if (Regex.IsMatch(g.When.Trim(), @"^\d{4}$"))
            return g.Sort.AddYears(1).AddDays(-1);
        return g.Sort.AddMonths(1).AddDays(-1);
    }

    // Release text -> earliest possible day; MaxValue for "Coming soon" / "To be announced"
    public static DateTime ParseWhen(string text, out bool exact)
    {
        exact = false;
        text = (text ?? "").Trim();
        var ci = CultureInfo.InvariantCulture;
        DateTime d;
        if (
            DateTime.TryParseExact(
                text,
                new[] { "MMM d, yyyy", "d MMM, yyyy", "MMMM d, yyyy", "d MMMM, yyyy", "MMM d yyyy", "d MMM yyyy" },
                ci,
                DateTimeStyles.AllowWhiteSpaces,
                out d
            )
        )
        {
            exact = true;
            return d.Date;
        }
        if (
            DateTime.TryParseExact(
                text,
                new[] { "MMMM yyyy", "MMM yyyy", "MMMM, yyyy", "MMM, yyyy" },
                ci,
                DateTimeStyles.AllowWhiteSpaces,
                out d
            )
        )
            return d.Date;
        var q = Regex.Match(text, @"^Q([1-4])\s*,?\s*(\d{4})$", RegexOptions.IgnoreCase);
        if (q.Success)
            return new DateTime(int.Parse(q.Groups[2].Value), (int.Parse(q.Groups[1].Value) - 1) * 3 + 1, 1);
        var y = Regex.Match(text, @"^(\d{4})$");
        if (y.Success)
            return new DateTime(int.Parse(y.Groups[1].Value), 1, 1);
        return DateTime.MaxValue;
    }

    // Reads Steam's search result rows
    public static List<UpcomingGame> Parse(string html)
    {
        var found = new List<UpcomingGame>();
        var rows = Regex.Split(html, "(?=<a\\s[^>]*search_result_row)");
        foreach (var row in rows)
        {
            if (row.IndexOf("search_result_row", StringComparison.Ordinal) < 0)
                continue;
            var id = Regex.Match(row, "data-ds-appid=\"(\\d+)\"").Groups[1].Value; // bundles list several ids and are skipped
            var name = Regex.Match(row, "<span class=\"title\">(.*?)</span>", RegexOptions.Singleline).Groups[1].Value;
            var when = Regex.Match(row, "class=\"[^\"]*\\bsearch_released\\b[^\"]*\">(.*?)</div>", RegexOptions.Singleline).Groups[1].Value;
            if (id == "" || name == "")
                continue;
            when = WebUtility.HtmlDecode(Regex.Replace(when, "<[^>]+>", "")).Trim();
            bool exact;
            var img = Regex.Match(row, "<img[^>]*\\ssrc=\"([^\"]+)\"").Groups[1].Value;
            var g = new UpcomingGame
            {
                Id = id,
                Name = WebUtility.HtmlDecode(name).Trim(),
                When = when == "" ? "Coming soon" : when,
                Capsule = WebUtility.HtmlDecode(img),
            };
            g.Sort = ParseWhen(g.When, out exact);
            g.ExactDay = exact;
            if (!found.Any(x => x.Id == id))
                found.Add(g);
        }
        return found;
    }

    static void Load()
    {
        if (games != null)
            return;
        games = new List<UpcomingGame>();
        try
        {
            if (!File.Exists(CacheFile))
                return;
            var lines = File.ReadAllLines(CacheFile);
            long ticks;
            if (lines.Length > 0 && long.TryParse(lines[0], out ticks))
                updated = new DateTime(ticks, DateTimeKind.Utc);
            foreach (var line in lines.Skip(1))
            {
                var p = line.Split('\t');
                if (p.Length < 3)
                    continue;
                bool exact;
                var g = new UpcomingGame
                {
                    Id = p[0],
                    Name = p[1],
                    When = p[2],
                    Capsule = p.Length > 3 ? p[3] : "",
                };
                g.Sort = ParseWhen(g.When, out exact);
                g.ExactDay = exact;
                games.Add(g);
            }
        }
        catch
        {
            games = new List<UpcomingGame>();
            updated = DateTime.MinValue;
        }
    }

    static void Save()
    {
        Program.Try(() =>
        {
            Directory.CreateDirectory(Program.DataDir);
            var lines = new List<string> { updated.Ticks.ToString() };
            lines.AddRange(
                games.Select(g => g.Id + "\t" + g.Name.Replace('\t', ' ') + "\t" + g.When.Replace('\t', ' ') + "\t" + (g.Capsule ?? ""))
            );
            File.WriteAllLines(CacheFile + ".new", lines.ToArray());
            if (File.Exists(CacheFile))
                File.Delete(CacheFile);
            File.Move(CacheFile + ".new", CacheFile);
        });
    }

    public static bool Stale
    {
        get { return DateTime.UtcNow - Updated > RefreshEvery; }
    }

    // Fetches the list from Steam (in the background), then any missing artwork
    public static void Refresh(bool force = false)
    {
        if (!force && !Stale)
            return;
        if (Interlocked.Exchange(ref refreshing, 1) == 1)
            return;
        new Thread(() =>
        {
            try
            {
                var fresh = new List<UpcomingGame>();
                for (int start = 0; start < 100; start += 50)
                {
                    string json;
                    using (var w = Web.Client())
                    {
                        w.Headers[HttpRequestHeader.UserAgent] = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Netbeast/" + Program.Version;
                        w.Headers[HttpRequestHeader.AcceptLanguage] = "en-US";
                        json = w.DownloadString(
                            "https://store.steampowered.com/search/results/?filter=popularcomingsoon&infinite=1&count=50&start="
                                + start
                                + "&cc=us&l=english"
                        );
                    }
                    var html = Json.Text(json, "results_html");
                    foreach (var g in Parse(html))
                        if (!fresh.Any(x => x.Id == g.Id))
                            fresh.Add(g);
                }
                if (fresh.Count > 0)
                {
                    lock (gate)
                    {
                        Load();
                        games = fresh;
                        updated = DateTime.UtcNow;
                        Save();
                    }
                    Raise();
                }
                FetchArt(fresh);
            }
            catch { }
            finally
            {
                refreshing = 0;
                Raise();
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    static void Raise()
    {
        var c = Changed;
        if (c != null)
            Program.Try(() => c());
    }

    public static string ArtFile(string id)
    {
        return Path.Combine(ArtDir, id + ".jpg");
    }

    // Fills in any missing artwork (in the background); the Upcoming window calls this when it opens
    static int fetchingArt;

    public static void FetchMissingArt()
    {
        List<UpcomingGame> list;
        lock (gate)
        {
            Load();
            list = games.Where(g => !File.Exists(ArtFile(g.Id))).ToList();
        }
        if (list.Count == 0 || Refreshing || Interlocked.Exchange(ref fetchingArt, 1) == 1)
            return;
        new Thread(() =>
        {
            try
            {
                FetchArt(list, false);
            }
            catch { }
            finally
            {
                fetchingArt = 0;
                Raise();
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    // Downloads artwork six at a time, soonest games first, showing each batch as it lands
    static void FetchArt(List<UpcomingGame> list, bool tidy = true)
    {
        Directory.CreateDirectory(ArtDir);
        var queue = new System.Collections.Concurrent.ConcurrentQueue<UpcomingGame>(list.Where(g => !File.Exists(ArtFile(g.Id))));
        long lastShown = Environment.TickCount;
        int pending = 0;
        var workers = Enumerable
            .Range(0, 6)
            .Select(n => new Thread(() =>
            {
                UpcomingGame g;
                while (queue.TryDequeue(out g))
                {
                    if (FetchOne(g))
                        Interlocked.Increment(ref pending);
                    // refresh the window at most four times a second while pictures arrive
                    long now = Environment.TickCount;
                    if (pending > 0 && now - Interlocked.Read(ref lastShown) > 250)
                    {
                        Interlocked.Exchange(ref lastShown, now);
                        pending = 0;
                        Raise();
                    }
                }
            })
            {
                IsBackground = true,
            })
            .ToList();
        workers.ForEach(w => w.Start());
        workers.ForEach(w => w.Join());
        Raise();
        if (!tidy)
            return;
        // remove artwork for games no longer on the list
        var keep = new HashSet<string>(list.Select(g => g.Id + ".jpg"));
        foreach (var f in Directory.GetFiles(ArtDir, "*.jpg"))
            if (!keep.Contains(Path.GetFileName(f)))
                Program.Try(() => File.Delete(f));
    }

    // One game's picture. The quick guesses come first; Steam's store details (one extra request) only when they miss.
    static bool FetchOne(UpcomingGame g)
    {
        var file = ArtFile(g.Id);
        var guesses = new List<string>();
        if (!string.IsNullOrEmpty(g.Capsule) && g.Capsule.StartsWith("http"))
            guesses.Add(Regex.Replace(g.Capsule, "capsule_sm_120", "header"));
        guesses.Add("https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + g.Id + "/header.jpg");
        if (TryDownload(guesses, file))
            return true;
        var more = new List<string>();
        try
        {
            var details = Web.Get("https://store.steampowered.com/api/appdetails?appids=" + g.Id + "&filters=basic&cc=us&l=english");
            var header = Json.Text(details, "header_image");
            if (header.StartsWith("http"))
                more.Add(header);
        }
        catch { }
        more.Add("https://cdn.cloudflare.steamstatic.com/steam/apps/" + g.Id + "/header.jpg");
        if (!string.IsNullOrEmpty(g.Capsule) && g.Capsule.StartsWith("http"))
            more.Add(g.Capsule); // small, but better than nothing
        return TryDownload(more.Except(guesses).ToList(), file);
    }

    static bool TryDownload(List<string> urls, string file)
    {
        foreach (var url in urls.Distinct())
        {
            try
            {
                var bytes = Web.Bytes(url);
                if (bytes.Length < 1000 || bytes[0] != 0xFF || bytes[1] != 0xD8)
                    continue; // must be a real JPEG picture
                var tmp = file + "." + Thread.CurrentThread.ManagedThreadId + ".new";
                File.WriteAllBytes(tmp, bytes);
                if (File.Exists(file))
                    File.Delete(file);
                File.Move(tmp, file);
                return true;
            }
            catch { }
        }
        return false;
    }

    // "Today", "Tomorrow", "In 12 days", or "" when the day isn't known yet
    public static string Countdown(UpcomingGame g, DateTime today)
    {
        if (!g.ExactDay)
            return "";
        int days = (int)(g.Sort - today).TotalDays;
        return days <= 0 ? "Out today"
            : days == 1 ? "Tomorrow"
            : "In " + days + " days";
    }
}

// One game card in the Upcoming window
class UpcomingCard : Control
{
    public readonly UpcomingGame Game;
    Image art;
    bool hover;

    public UpcomingCard(UpcomingGame g)
    {
        Game = g;
        Size = new Size(246, 196);
        Margin = new Padding(0, 0, 16, 16);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        LoadArt();
    }

    public void LoadArt()
    {
        if (art != null)
            return;
        var file = Upcoming.ArtFile(Game.Id);
        if (!File.Exists(file))
            return;
        try
        {
            using (var s = new MemoryStream(File.ReadAllBytes(file)))
                art = new Bitmap(Image.FromStream(s));
            Invalidate();
        }
        catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && art != null)
            art.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left)
        {
            if (pill.Contains(e.Location))
                CanRunWindow.Open(FindForm(), Game.Name, Game.Id, false, null);
            else
                Program.Try(() => Program.Open(Game.Url));
        }
        if (e.Button != MouseButtons.Right)
            return;
        var m = new ContextMenuStrip { Renderer = new DarkMenu() };
        m.Items.Add(
            "\uD83D\uDDA5  Can my PC run it?",
            null,
            delegate
            {
                BeginInvoke((Action)(() => CanRunWindow.Open(FindForm(), Game.Name, Game.Id, false, null)));
            }
        );
        m.Items.Add(
            "Open on Steam",
            null,
            delegate
            {
                Program.Try(() => Program.Open(Game.Url));
            }
        );
        m.Closed += delegate
        {
            BeginInvoke((Action)(() => m.Dispose()));
        };
        m.Show(this, e.Location);
    }

    RectangleF pill; // where the "should run" label is, for clicking it

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var card = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var shape = Theme.Round(card, 10))
            {
                using (var b = new SolidBrush(hover ? Theme.PanelHi : Theme.Panel))
                    g.FillPath(b, shape);
                g.SetClip(shape);
                var pic = new RectangleF(0, 0, Width, Width * 215f / 460f);
                if (art != null)
                {
                    // fill the picture area, trimming the edges if the picture's shape differs
                    float scale = Math.Max(pic.Width / art.Width, pic.Height / art.Height);
                    float w = art.Width * scale,
                        h = art.Height * scale;
                    g.SetClip(pic, CombineMode.Intersect);
                    g.DrawImage(art, pic.X + (pic.Width - w) / 2, pic.Y + (pic.Height - h) / 2, w, h);
                    g.SetClip(shape);
                }
                else
                    using (var b = new LinearGradientBrush(pic, Theme.Accent, Theme.PanelHi, 45f))
                    {
                        g.FillRectangle(b, pic);
                        using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(Game.Name.Substring(0, 1).ToUpper(), Theme.Font(26, FontStyle.Bold), Brushes.White, pic, mid);
                    }
                // whether this PC can run it, once Steam has said what it needs
                var fit = CanRun.Quick(Game.Id);
                pill = RectangleF.Empty;
                if (fit != null)
                {
                    var size = g.MeasureString(Lang.T(fit.Title), Theme.Font(8, FontStyle.Bold));
                    pill = new RectangleF(8, pic.Bottom - 28, size.Width + 14, 20);
                    using (var p = Theme.Round(pill, 10))
                    using (var b = new SolidBrush(Color.FromArgb(235, FitResult.Tint(fit.Overall))))
                        g.FillPath(b, p);
                    using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(Lang.T(fit.Title), Theme.Font(8, FontStyle.Bold), Brushes.White, pill, mid);
                }
                g.ResetClip();
                if (hover)
                    using (var pen = new Pen(Theme.Accent, 2))
                        g.DrawPath(pen, shape);
                float y = pic.Bottom + 8;
                using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(Game.Name, Theme.Font(10.5f, FontStyle.Bold), Brushes.White, new RectangleF(12, y, Width - 24, 22), fmt);
                using (var dim = new SolidBrush(Color.FromArgb(200, 210, 225)))
                    g.DrawString("\uD83D\uDCC5  " + Game.When, Theme.Font(9.5f), dim, 12, y + 26);
                var countdown = Upcoming.Countdown(Game, DateTime.Today);
                if (countdown != "")
                {
                    var size = g.MeasureString(Lang.T(countdown), Theme.Font(8.5f, FontStyle.Bold));
                    var pill = new RectangleF(Width - 12 - size.Width - 14, y + 50, size.Width + 14, 22);
                    int days = (int)(Game.Sort - DateTime.Today).TotalDays;
                    var col = days <= 7 ? Color.FromArgb(46, 160, 90) : Theme.Accent;
                    using (var p = Theme.Round(pill, 11))
                    using (var b = new SolidBrush(col))
                        g.FillPath(b, p);
                    using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(Lang.T(countdown), Theme.Font(8.5f, FontStyle.Bold), Brushes.White, pill, mid);
                }
            }
        }
        catch { }
    }
}

class UpcomingWindow : Form
{
    static UpcomingWindow open;
    readonly FlowLayoutPanel grid = new FlowLayoutPanel
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        Padding = new Padding(22, 6, 6, 14),
    };
    readonly TextBox search = new TextBox
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        Font = Theme.Font(11),
    };
    readonly Label sub = new Label
    {
        AutoSize = true,
        ForeColor = Theme.Dim,
        Font = Theme.Font(10),
        Location = new Point(24, 58),
    };
    readonly Label empty = new Label
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Theme.Dim,
        Font = Theme.Font(11),
        Visible = false,
    };
    readonly List<Button> tabs = new List<Button>();
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 60000 };
    string range = "All";
    readonly Action changed;
    readonly Action<string> arrived;

    UpcomingWindow()
    {
        Text = "Upcoming games";
        Size = new Size(1160, 760);
        MinimumSize = new Size(620, 460);
        StartPosition = FormStartPosition.CenterParent;
        DoubleBuffered = true;
        Font = Theme.Font(10);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
        Native.BlackTitleBar(this);

        var header = new Panel { Dock = DockStyle.Top, Height = 92 };
        header.Controls.Add(
            new Label
            {
                Text = "\uD83D\uDCC5  Upcoming games",
                AutoSize = true,
                Font = Theme.Font(20, FontStyle.Bold),
                Location = new Point(20, 16),
            }
        );
        header.Controls.Add(sub);
        var refresh = Theme.FlatButton("\u21BB  Refresh", 120, 36);
        refresh.TextAlign = ContentAlignment.MiddleCenter;
        refresh.Padding = Padding.Empty;
        refresh.BackColor = Theme.PanelHi;
        refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        refresh.Location = new Point(header.Width - 144, 24);
        refresh.Click += delegate
        {
            Upcoming.Refresh(true);
            ShowSub();
        };
        header.Controls.Add(refresh);
        header.Resize += delegate
        {
            refresh.Left = header.Width - 144;
        };

        var bar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 52,
            Padding = new Padding(22, 6, 22, 10),
        };
        var searchBox = new Card
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.PanelHi,
            Padding = new Padding(10, 7, 10, 4),
        };
        search.BackColor = Theme.PanelHi;
        search.ForeColor = Color.White;
        Theme.Placeholder(search, "Search upcoming games");
        search.TextChanged += delegate
        {
            Fill();
        };
        searchBox.Controls.Add(search);
        var tabRow = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 470 };
        foreach (var t in new[] { "All", "This week", "This month", "Next 3 months" })
        {
            var which = t;
            var b = Theme.FlatButton(
                t,
                t == "All" ? 64
                    : t == "This week" ? 104
                    : t == "This month" ? 112
                    : 140,
                36
            );
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.Tag = t;
            b.Margin = new Padding(0, 0, 8, 0);
            b.Click += delegate
            {
                range = which;
                Fill();
            };
            tabs.Add(b);
            tabRow.Controls.Add(b);
        }
        bar.Controls.Add(searchBox);
        bar.Controls.Add(tabRow);

        var host = new Panel { Dock = DockStyle.Fill };
        host.Controls.Add(grid);
        host.Controls.Add(empty);
        Controls.Add(host);
        Controls.Add(bar);
        Controls.Add(header);

        changed = () =>
            Program.Try(() =>
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)Fill);
            });
        Upcoming.Changed += changed;
        arrived = id =>
            Program.Try(
                () =>
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                foreach (var c in grid.Controls.OfType<UpcomingCard>())
                                    if (c.Game.Id == id)
                                        c.Invalidate();
                            }
                        )
                    )
            );
        SteamNeeds.Arrived += arrived;
        CanRun.Ready(() =>
        {
            SteamNeeds.Want(Upcoming.List().Select(g => g.Id));
            Program.Try(() => BeginInvoke((Action)(() => grid.Invalidate(true))));
        });
        tick.Tick += delegate
        {
            ShowSub();
            if (DateTime.Today != shownDay)
                Fill();
        }; // countdowns roll over at midnight
        tick.Start();
        Fill();
        Upcoming.Refresh();
        Upcoming.FetchMissingArt();
    }

    DateTime shownDay;

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Upcoming.Changed -= changed;
        SteamNeeds.Arrived -= arrived;
        SteamNeeds.StopWanting();
        tick.Dispose();
        open = null;
        base.OnFormClosed(e);
    }

    public static void Open(IWin32Window owner)
    {
        if (open != null && !open.IsDisposed)
        {
            open.Activate();
            return;
        }
        open = new UpcomingWindow();
        open.Show(owner);
    }

    void ShowSub()
    {
        var u = Upcoming.Updated;
        string when = u == DateTime.MinValue ? "not yet" : Ago(DateTime.UtcNow - u);
        sub.Text =
            "The most-wanted games coming to Steam, soonest first \u00B7 "
            + (Upcoming.Refreshing ? "updating now\u2026" : "updated " + when + ", refreshes every 6 hours");
    }

    static string Ago(TimeSpan t)
    {
        if (t.TotalMinutes < 1)
            return "just now";
        if (t.TotalMinutes < 60)
            return (int)t.TotalMinutes + (t.TotalMinutes < 2 ? " minute ago" : " minutes ago");
        if (t.TotalHours < 24)
            return (int)t.TotalHours + ((int)t.TotalHours == 1 ? " hour ago" : " hours ago");
        return (int)t.TotalDays + ((int)t.TotalDays == 1 ? " day ago" : " days ago");
    }

    void Fill()
    {
        shownDay = DateTime.Today;
        ShowSub();
        foreach (var b in tabs)
            b.BackColor = (string)b.Tag == range ? Theme.Accent : Theme.Panel;
        var today = DateTime.Today;
        var list = Upcoming
            .List()
            .Where(g =>
            {
                if (search.Text.Trim() != "" && g.Name.IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
                if (range == "All")
                    return true;
                if (g.Sort == DateTime.MaxValue)
                    return false;
                var until =
                    range == "This week" ? today.AddDays(7)
                    : range == "This month" ? new DateTime(today.Year, today.Month, 1).AddMonths(1)
                    : today.AddMonths(3);
                return Upcoming.Ends(g) < until; // only games sure to land inside the range
            })
            .ToList();

        // keep existing cards (and their loaded artwork) where possible
        var current = grid.Controls.OfType<UpcomingCard>().ToDictionary(c => c.Game.Id + "|" + c.Game.When + "|" + c.Game.Name);
        var wanted = list.Select(g => g.Id + "|" + g.When + "|" + g.Name).ToList();
        if (!current.Keys.SequenceEqual(wanted))
        {
            grid.SuspendLayout();
            var cards = list.Select(g =>
                {
                    UpcomingCard c;
                    return current.TryGetValue(g.Id + "|" + g.When + "|" + g.Name, out c) ? c : new UpcomingCard(g);
                })
                .ToList();
            foreach (var old in current.Values.Except(cards))
                old.Dispose();
            grid.Controls.Clear();
            grid.Controls.AddRange(cards.ToArray());
            grid.ResumeLayout();
        }
        foreach (var c in grid.Controls.OfType<UpcomingCard>())
        {
            c.LoadArt();
            c.Invalidate();
        }

        empty.Visible = list.Count == 0;
        grid.Visible = list.Count > 0;
        empty.Text =
            Upcoming.List().Count == 0
                ? (
                    Upcoming.Refreshing
                        ? "Getting the list of upcoming games\u2026"
                        : "Couldn't get the list of upcoming games.\nCheck your internet connection and click Refresh."
                )
                : "No upcoming games match.";
    }
}
