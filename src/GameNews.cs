// Netbeast - "What's new": the patch notes and announcements of the Steam games installed on this PC, from Steam's public news feed
// (no key, no sign-in). A game that got an update in the last week has a small dot by its name until you've had a look.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

class NewsPost
{
    public string AppId,
        Id,
        Title,
        Url,
        Text;
    public DateTime When;
    public bool Update; // When: UTC
}

static class GameNews
{
    static readonly string file = Path.Combine(Program.DataDir, "game-news.txt"),
        seenFile = Path.Combine(Program.DataDir, "game-news-seen.txt");
    static readonly object gate = new object();
    static List<NewsPost> posts;
    static Dictionary<string, long> asked,
        seen;
    static volatile HashSet<string> fresh = new HashSet<string>();
    static int loading;
    static int busy;
    static DateTime waitUntil;
    public static event Action Changed; // background thread
    public static bool Busy
    {
        get { return busy == 1; }
    }
    const int KeepDays = 90,
        Per = 4;

    static readonly DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    static string Line(string s)
    {
        return (s ?? "").Replace("\\", "\\\\").Replace("\t", " ").Replace("\r", "").Replace("\n", "\\n");
    }

    static string Unline(string s)
    {
        return Regex.Replace(s, @"\\(.)", m => m.Groups[1].Value == "n" ? "\n" : m.Groups[1].Value);
    }

    static void Load()
    {
        if (posts != null)
            return;
        posts = new List<NewsPost>();
        asked = new Dictionary<string, long>();
        seen = new Dictionary<string, long>();
        Program.Try(() =>
        {
            if (File.Exists(file))
                foreach (var l in File.ReadAllLines(file))
                {
                    var p = l.Split('\t');
                    long t;
                    if (p.Length < 3 || !long.TryParse(p[2], out t))
                        continue;
                    if (p[0] == "asked")
                        asked[p[1]] = t;
                    else if (p[0] == "post" && p.Length == 8)
                        posts.Add(
                            new NewsPost
                            {
                                AppId = p[1],
                                When = new DateTime(t, DateTimeKind.Utc),
                                Id = p[3],
                                Update = p[4] == "1",
                                Title = Unline(p[5]),
                                Url = p[6],
                                Text = Unline(p[7]),
                            }
                        );
                }
        });
        Program.Try(() =>
        {
            if (File.Exists(seenFile))
                foreach (var l in File.ReadAllLines(seenFile))
                {
                    var p = l.Split('\t');
                    long t;
                    if (p.Length == 2 && long.TryParse(p[1], out t))
                        seen[p[0]] = t;
                }
        });
        Mark();
    }

    // (the lists are copied first, so drawing a tile never waits for the disk)
    static void Save()
    {
        KeyValuePair<string, long>[] asked;
        NewsPost[] posts;
        lock (gate)
        {
            Load();
            asked = GameNews.asked.ToArray();
            posts = GameNews.posts.ToArray();
        }
        Program.Try(() =>
        {
            Directory.CreateDirectory(Program.DataDir);
            File.WriteAllLines(
                file,
                asked
                    .Select(a => "asked\t" + a.Key + "\t" + a.Value)
                    .Concat(
                        posts.Select(p =>
                            string.Join(
                                "\t",
                                new[]
                                {
                                    "post",
                                    p.AppId,
                                    p.When.Ticks.ToString(),
                                    p.Id,
                                    p.Update ? "1" : "0",
                                    Line(p.Title),
                                    p.Url,
                                    Line(p.Text),
                                }
                            )
                        )
                    )
                    .ToArray()
            );
        });
    }

    // the games with an update from the last week that hasn't been looked at
    static void Mark()
    {
        var since = DateTime.UtcNow.AddDays(-7);
        long t;
        fresh = new HashSet<string>(
            posts.Where(p => p.Update && p.When > since && (!seen.TryGetValue(p.AppId, out t) || p.When.Ticks > t)).Select(p => p.AppId)
        );
    }

    static bool Asked(Game g)
    {
        return g != null && g.Store == "Steam" && !g.NotInstalled && !string.IsNullOrEmpty(g.AppId);
    }

    // Asked for by every tile as it's drawn: answers at once, and reads the file in the background the first time
    public static bool IsNew(Game g)
    {
        if (!Asked(g))
            return false;
        if (posts == null && Interlocked.Exchange(ref loading, 1) == 0)
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    lock (gate)
                        Load();
                    Raise();
                }
            );
        return fresh.Contains(g.AppId);
    }

    public static List<NewsPost> For(IEnumerable<Game> games)
    {
        var ids = new HashSet<string>(games.Where(Asked).Select(g => g.AppId));
        lock (gate)
        {
            Load();
            return posts.Where(p => ids.Contains(p.AppId)).OrderByDescending(p => p.When).ToList();
        }
    }

    public static void Seen(IEnumerable<string> appIds)
    {
        lock (gate)
        {
            Load();
            bool any = false;
            foreach (var id in appIds.Distinct().ToList())
            {
                if (fresh.Contains(id))
                    any = true;
                seen[id] = DateTime.UtcNow.Ticks;
            }
            if (!any)
                return;
            Mark();
            Program.Try(() => File.WriteAllLines(seenFile, seen.Select(s => s.Key + "\t" + s.Value).ToArray()));
        }
        Raise();
    }

    static void Raise()
    {
        var c = Changed;
        if (c != null)
            Program.Try(() => c());
    }

    // Asks Steam about each installed game: at most every 6 hours, one at a time, the ones played most recently first
    public static void Refresh(IEnumerable<Game> games, bool now = false)
    {
        var list = games
            .Where(Asked)
            .GroupBy(g => g.AppId)
            .Select(x => x.First())
            .OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue)
            .Take(200)
            .Select(g => g.AppId)
            .ToList();
        var old = DateTime.UtcNow.AddHours(now ? -0.25 : -6).Ticks;
        lock (gate)
        {
            Load();
            if (DateTime.UtcNow < waitUntil)
                return;
            long t;
            list = list.Where(id => !asked.TryGetValue(id, out t) || t < old).ToList();
        }
        if (list.Count == 0 || Interlocked.Exchange(ref busy, 1) == 1)
            return;
        new Thread(() =>
        {
            int done = 0,
                bad = 0;
            try
            {
                foreach (var id in list)
                {
                    try
                    {
                        var got = Read(
                            Web.Get(
                                "https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid="
                                    + id
                                    + "&count="
                                    + Per
                                    + "&maxlength=0&feeds=steam_community_announcements"
                            ),
                            id
                        );
                        lock (gate)
                        {
                            posts.RemoveAll(p => p.AppId == id);
                            posts.AddRange(got);
                            asked[id] = DateTime.UtcNow.Ticks;
                            Mark();
                        }
                        bad = 0;
                    }
                    catch (Exception x)
                    {
                        var r = x is WebException ? ((WebException)x).Response as HttpWebResponse : null;
                        if (r != null && (r.StatusCode == HttpStatusCode.Forbidden || r.StatusCode == HttpStatusCode.NotFound))
                            lock (gate)
                                asked[id] = DateTime.UtcNow.Ticks; // this one has no news
                        else if (r != null && (int)r.StatusCode == 429 || ++bad >= 3)
                        {
                            lock (gate)
                                waitUntil = DateTime.UtcNow.AddMinutes(10);
                            break;
                        } // busy, or no internet: later
                    }
                    if (++done % 10 == 0)
                    {
                        Save();
                        Raise();
                    }
                    Thread.Sleep(250);
                }
                lock (gate)
                {
                    var gone = DateTime.UtcNow.AddDays(-KeepDays);
                    posts.RemoveAll(p => p.When < gone);
                }
                Save();
            }
            finally
            {
                busy = 0;
                Raise();
            }
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
        }.Start();
    }

    internal static List<NewsPost> Read(string json, string appId)
    {
        var list = new List<NewsPost>();
        var items = Json.At(Json.Parse(json), "appnews.newsitems") as List<object>;
        if (items == null)
            return list;
        var oldest = DateTime.UtcNow.AddDays(-KeepDays);
        foreach (var i in items)
            Program.Try(() =>
            {
                var date = Json.At(i, "date");
                if (!(date is double))
                    return;
                var tags = Json.At(i, "tags") as List<object>;
                var title = Regex.Replace(WebUtility.HtmlDecode(Json.At(i, "title") as string ?? ""), "\\s+", " ").Trim();
                var url = Json.At(i, "url") as string ?? "";
                var p = new NewsPost
                {
                    AppId = appId,
                    Id = Json.At(i, "gid") as string ?? "",
                    Title = title == "" ? "News" : title,
                    When = epoch.AddSeconds((double)date),
                    Url =
                        url.StartsWith("https://") || url.StartsWith("http://") ? url : "https://store.steampowered.com/news/app/" + appId,
                    Text = Plain(Json.At(i, "contents") as string),
                };
                p.Update =
                    tags != null && tags.Contains("patchnotes")
                    || Regex.IsMatch(
                        title,
                        "\\b(patch(?!work)|hot ?fix|update[sd]?|change ?log|release notes|version \\d|v\\d+\\.\\d)",
                        RegexOptions.IgnoreCase
                    );
                if (p.When > oldest)
                    list.Add(p);
            });
        return list;
    }

    // Steam's own markup ([h2], [list], [*], [url=...], [img]) to plain text that reads well
    internal static string Plain(string s)
    {
        s = (s ?? "").Replace("\r", "");
        const char open = '\u0002',
            shut = '\u0003';
        s = s.Replace("\\[", open.ToString()).Replace("\\]", shut.ToString()); // a bracket that is only a bracket
        s = Regex.Replace(
            s,
            @"\[(img|previewyoutube|video|dynamiclink|carousel)[^\]]*\].*?\[/\1\]|\[img[^\]]*/?\]|\{STEAM_CLAN[^}]*\}\S*|<img[^>]*>|<(script|style)\b.*?</\2>",
            "",
            RegexOptions.IgnoreCase | RegexOptions.Singleline
        );
        s = Regex.Replace(
            s,
            @"\[/(p|h\d|list|olist|quote|table|tr|code)\]|\[br/?\]|</(p|h\d|ul|ol|div|tr)>|<br\s*/?>",
            "\n",
            RegexOptions.IgnoreCase
        );
        s = Regex.Replace(s, @"\[(h\d)[^\]]*\]|<h\d[^>]*>", "\n\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s*(\[\*\]|<li[^>]*>)\s*(\[p[^\]]*\])?", "\n\u2022 ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\[/(td|th)\]", "   ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\[hr\]\s*(\[/hr\])?", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(
            s,
            @"\[/?(?:p|b|i|u|s|strike|spoiler|h\d|list|olist|\*|url|quote|code|table|tr|td|th|noparse|expand|center|c|color|size|align|section|emoticon)\b?(?:[ =][^\]]*)?\]|\[/\*\]|</?[a-zA-Z][^>]*>",
            "",
            RegexOptions.IgnoreCase
        );
        s = WebUtility.HtmlDecode(s).Replace(open, '[').Replace(shut, ']').Replace('\u00A0', ' ').Replace("\t", " ");
        s = Regex.Replace(s, "[ ]+\n", "\n");
        s = Regex.Replace(s, "\n{3,}", "\n\n");
        s = Regex.Replace(s, "\u2022 *\n+(?=\\S)(?!\u2022)", "\u2022 ");
        s = Regex.Replace(s, "(?m)^\u2022 *$\n?", "");
        s = Regex.Replace(s, "\n{2,}(?=\u2022 )", "\n").Trim();
        return s.Length > 8000 ? s.Substring(0, 8000).TrimEnd() + "\u2026" : s;
    }
}

class GameNewsWindow : Form
{
    readonly ListBox list = new ListBox();
    readonly RichTextBox text = new RichTextBox();
    readonly Label head = new Label(),
        sub = new Label(),
        state = new Label();
    readonly Button open;
    readonly CheckBox updates;
    readonly List<Game> games;
    readonly Dictionary<string, Game> byId;
    readonly HashSet<string> wasNew;
    List<NewsPost> shown = new List<NewsPost>();
    readonly Action changed;

    GameNewsWindow(List<Game> all, Game only)
    {
        games = (only != null ? new List<Game> { only } : all)
            .Where(g => g.Store == "Steam" && !g.NotInstalled && !string.IsNullOrEmpty(g.AppId))
            .ToList();
        GameNews.For(games); // (makes sure the list has been read)
        byId = games.GroupBy(g => g.AppId).ToDictionary(x => x.Key, x => x.First());
        wasNew = new HashSet<string>(games.Where(GameNews.IsNew).Select(g => g.AppId));
        Text = only != null ? "What\u2019s new \u2014 " + only.Name : "What\u2019s new in your games";
        ClientSize = new Size(980, 640);
        MinimumSize = new Size(760, 460);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);

        var top = new Panel { Dock = DockStyle.Top, Height = 64 };
        top.Controls.Add(
            new Label
            {
                Text = "\uD83D\uDCF0  " + (only != null ? only.Name : "What\u2019s new"),
                AutoSize = true,
                Location = new Point(18, 12),
                Font = Theme.Font(17, FontStyle.Bold),
                UseMnemonic = false,
                MaximumSize = new Size(only != null ? 540 : 660, 40),
                AutoEllipsis = true,
            }
        );
        updates = new CheckBox
        {
            Text = "Updates only",
            AutoSize = true,
            ForeColor = Color.White,
            Location = new Point(600, 24),
            Checked = false,
        };
        updates.CheckedChanged += delegate
        {
            Fill();
        };
        var again = Theme.FlatButton("\u21BB  Refresh", 110, 34);
        again.TextAlign = ContentAlignment.MiddleCenter;
        again.Padding = Padding.Empty;
        again.BackColor = Theme.PanelHi;
        again.Click += delegate
        {
            GameNews.Refresh(games, true);
            Say();
        };
        if (only != null)
        {
            var every = Theme.FlatButton("All my games", 120, 34);
            every.TextAlign = ContentAlignment.MiddleCenter;
            every.Padding = Padding.Empty;
            every.BackColor = Theme.PanelHi;
            every.Click += delegate
            {
                wantAll = true;
                Close();
            };
            top.Controls.Add(every);
            top.Resize += delegate
            {
                every.Location = new Point(top.Width - 408, 15);
            };
        }
        top.Controls.Add(updates);
        top.Controls.Add(again);
        top.Resize += delegate
        {
            again.Location = new Point(top.Width - 130, 15);
            updates.Left = top.Width - 270;
        };
        var left = new Panel
        {
            Dock = DockStyle.Left,
            Width = 372,
            Padding = new Padding(16, 0, 8, 16),
        };
        list.Dock = DockStyle.Fill;
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.ItemHeight = 66;
        list.BorderStyle = BorderStyle.None;
        list.IntegralHeight = false;
        list.BackColor = Theme.Bg;
        list.ForeColor = Color.White;
        list.DrawItem += (o, e) => Program.Try(() => DrawPost(e));
        list.SelectedIndexChanged += delegate
        {
            ShowPost();
        };
        left.Controls.Add(list);
        state.Dock = DockStyle.Fill;
        state.TextAlign = ContentAlignment.MiddleCenter;
        state.ForeColor = Theme.Dim;
        state.Visible = false;
        left.Controls.Add(state);
        var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 16, 16) };
        var card = new Card
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Panel,
            Padding = new Padding(20, 14, 6, 12),
        };
        head.Dock = DockStyle.Top;
        head.Height = 54;
        head.Font = Theme.Font(14, FontStyle.Bold);
        head.UseMnemonic = false;
        head.AutoEllipsis = true;
        sub.Dock = DockStyle.Top;
        sub.Height = 26;
        sub.ForeColor = Theme.Dim;
        sub.Font = Theme.Font(9);
        sub.UseMnemonic = false;
        text.Dock = DockStyle.Fill;
        text.BorderStyle = BorderStyle.None;
        text.ReadOnly = true;
        text.BackColor = Theme.Panel;
        text.ForeColor = Color.FromArgb(222, 226, 236);
        text.Font = Theme.Font(10.5f);
        text.DetectUrls = true;
        text.ScrollBars = RichTextBoxScrollBars.Vertical;
        text.TabStop = false;
        text.LinkClicked += (o, e) =>
        {
            Uri u;
            if (Uri.TryCreate(e.LinkText, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http"))
                Program.Try(() => Program.Open(u.AbsoluteUri));
        };
        var foot = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 42,
            Padding = new Padding(0, 8, 14, 0),
        };
        open = Theme.FlatButton("Read on Steam", 140, 34);
        open.TextAlign = ContentAlignment.MiddleCenter;
        open.Padding = Padding.Empty;
        open.BackColor = Theme.Accent;
        open.Dock = DockStyle.Left;
        open.Visible = false;
        open.Click += delegate
        {
            var p = Picked;
            if (p != null)
                Program.Try(() => Program.Open(p.Url));
        };
        foot.Controls.Add(open);
        var close = Theme.FlatButton("Close", 90, 34);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Dock = DockStyle.Right;
        close.Click += delegate
        {
            Close();
        };
        foot.Controls.Add(close);
        CancelButton = close;
        card.Controls.Add(text);
        card.Controls.Add(sub);
        card.Controls.Add(head);
        card.Controls.Add(foot);
        right.Controls.Add(card);
        Controls.Add(right);
        Controls.Add(left);
        Controls.Add(top);
        changed = () =>
            Program.Try(() =>
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)Fill);
            });
        GameNews.Changed += changed;
        FormClosed += delegate
        {
            GameNews.Changed -= changed;
            GameNews.Seen(byId.Keys);
        }; // having had this window open counts as having looked
        Shown += delegate
        {
            Fill();
            GameNews.Refresh(games, only != null);
            Say();
        };
    }

    NewsPost Picked
    {
        get
        {
            int i = list.SelectedIndex;
            return i >= 0 && i < shown.Count ? shown[i] : null;
        }
    }

    void Say()
    {
        state.Visible = shown.Count == 0;
        list.Visible = shown.Count > 0;
        state.Text =
            games.Count == 0 ? "This shows news for the Steam games\ninstalled on this PC. None were found."
            : GameNews.Busy ? "Getting the latest from Steam\u2026"
            : updates.Checked ? "No updates in the last 90 days."
            : "No news in the last 90 days.";
        if (shown.Count == 0)
        {
            head.Text = sub.Text = text.Text = "";
            open.Visible = false;
        }
    }

    void Fill()
    {
        var was = Picked;
        var now = GameNews.For(games).Where(p => !updates.Checked || p.Update).ToList();
        if (now.Count != shown.Count || !now.Select(p => p.Id).SequenceEqual(shown.Select(p => p.Id)))
        {
            shown = now;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var p in shown)
                list.Items.Add(p.Title);
            list.EndUpdate();
            int keep = was == null ? -1 : shown.FindIndex(p => p.Id == was.Id && p.AppId == was.AppId);
            if (shown.Count > 0)
                list.SelectedIndex = Math.Max(0, keep);
        }
        Say();
    }

    static string Ago(DateTime utc)
    {
        int d = (int)(DateTime.Today - utc.ToLocalTime().Date).TotalDays;
        return d <= 0 ? "Today"
            : d == 1 ? "Yesterday"
            : d < 7 ? d + " days ago"
            : utc.ToLocalTime().ToString("MMM d");
    }

    string NameOf(NewsPost p)
    {
        Game g;
        return byId.TryGetValue(p.AppId, out g) ? g.Name : "";
    }

    void ShowPost()
    {
        var p = Picked;
        if (p == null)
            return;
        head.Text = p.Title;
        sub.Text = NameOf(p) + "  \u00B7  " + p.When.ToLocalTime().ToString("MMMM d, yyyy") + (p.Update ? "  \u00B7  Update" : "");
        text.Text = p.Text == "" ? "This post is only pictures or video. Read it on Steam." : p.Text;
        text.SelectionStart = 0;
        Program.Try(text.ScrollToCaret);
        open.Visible = true;
    }

    void DrawPost(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= shown.Count)
            return;
        var p = shown[e.Index];
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool on = (e.State & DrawItemState.Selected) != 0;
        using (var b = new SolidBrush(Theme.Bg))
            g.FillRectangle(b, e.Bounds);
        var card = new RectangleF(e.Bounds.X, e.Bounds.Y + 3, e.Bounds.Width - 6, e.Bounds.Height - 6);
        using (var s = Theme.Round(card, 8))
        {
            using (var b = new SolidBrush(on ? Theme.PanelHi : Theme.Panel))
                g.FillPath(b, s);
            if (on)
                using (var pen = new Pen(Theme.Accent, 1.5f))
                    g.DrawPath(pen, s);
        }
        Game game;
        byId.TryGetValue(p.AppId, out game);
        var pic = new RectangleF(card.X + 8, card.Y + 6, 33, 48);
        using (var s = Theme.Round(pic, 4))
        {
            if (game != null && game.Cover != null)
            {
                var clip = g.Save();
                g.SetClip(s, CombineMode.Intersect);
                g.DrawImage(game.Cover, pic);
                g.Restore(clip);
            }
            else
                using (var b = new SolidBrush(Theme.StoreColor("Steam")))
                    g.FillPath(b, s);
        }
        bool dot = p.Update && wasNew.Contains(p.AppId) && p.When > DateTime.UtcNow.AddDays(-7);
        float x = pic.Right + 10;
        if (dot)
        {
            using (var b = new SolidBrush(Theme.Cyan))
                g.FillEllipse(b, x, card.Y + 13, 8, 8);
        }
        using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        using (var dim = new SolidBrush(Theme.Dim))
        {
            g.DrawString(
                p.Title,
                Theme.Font(10, FontStyle.Bold),
                Brushes.White,
                new RectangleF(x + (dot ? 12 : 0), card.Y + 7, card.Right - x - (dot ? 20 : 8), 20),
                one
            );
            g.DrawString(
                NameOf(p) + "  \u00B7  " + Ago(p.When),
                Theme.Font(8.75f),
                dim,
                new RectangleF(x, card.Y + 31, card.Right - x - (p.Update ? 66 : 8), 18),
                one
            );
            if (p.Update)
            {
                var pill = new RectangleF(card.Right - 62, card.Y + 31, 54, 18);
                using (var s = Theme.Round(pill, 9))
                using (var b = new SolidBrush(Color.FromArgb(60, Theme.Cyan)))
                    g.FillPath(b, s);
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("Update", Theme.Font(7.5f, FontStyle.Bold), Brushes.White, pill, mid);
            }
        }
    }

    bool wantAll; // "All my games", from one game's news

    public static void Open(IWin32Window owner, List<Game> all, Game only)
    {
        bool more;
        using (var w = new GameNewsWindow(all, only))
        {
            w.ShowDialog(owner);
            more = w.wantAll;
        }
        if (more)
            Open(owner, all, null);
    }
}
