// Netbeast - couch mode: your games full screen, big enough to read from the sofa, made for a controller (the keyboard and mouse work too).
// A window of its own on top of the normal one. It never changes the normal window or minimal mode: closing it brings back exactly what was there.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

class CouchWindow : Form
{
    class Row
    {
        public string Name;
        public List<Game> Games;
        public int At;
        public float Scroll;
    }

    readonly Func<List<Game>> all;
    readonly Action<Game> play;
    readonly Action closeApp;
    readonly Action changed;
    List<Row> rows = new List<Row>();
    int row;
    float down;
    bool menuOpen;
    int menuAt;
    string said = "";
    DateTime saidUntil;
    readonly System.Windows.Forms.Timer frame = new System.Windows.Forms.Timer { Interval = 15 },
        second = new System.Windows.Forms.Timer { Interval = 1000 };
    static CouchWindow open;
    public static bool IsOpen
    {
        get { return open != null && !open.IsDisposed; }
    }
    static readonly string[] menu = { "Back to your games", "Leave couch mode", "Close Netbeast" };

    // Window thread. all: the games to show (asked again after a rescan), play: starts one, changed: a favorite was changed
    public static void Open(Form owner, Func<List<Game>> all, Action<Game> play, Action closeApp, Action changed)
    {
        if (IsOpen)
        {
            open.Activate();
            return;
        }
        open = new CouchWindow(owner, all, play, closeApp, changed);
        open.Show(owner);
        open.Activate();
    }

    public static void Again()
    {
        if (IsOpen)
        {
            open.Fill();
            open.Invalidate();
        }
    }

    public static CouchWindow Now
    {
        get { return IsOpen ? open : null; }
    }

    CouchWindow(Form owner, Func<List<Game>> games, Action<Game> start, Action quit, Action favorites)
    {
        all = games;
        play = start;
        closeApp = quit;
        changed = favorites;
        Text = "Netbeast couch mode";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
            true
        );
        Bounds = Screen.FromControl(owner).Bounds;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Fill();
        frame.Tick += delegate
        {
            Glide();
        };
        second.Tick += delegate
        {
            Invalidate();
        };
        second.Start();
        FormClosed += delegate
        {
            frame.Dispose();
            second.Dispose();
            stop = true;
            lock (art)
            {
                foreach (var i in art.Values)
                    if (i != null)
                        i.Dispose();
                art.Clear();
            }
            if (open == this)
                open = null;
        };
    }

    // ---------- the rows ----------
    void Fill()
    {
        var here = rows.Count > 0 ? rows[row].Name : null;
        var on = Current;
        var g = all();
        var now = new List<Row>();
        Action<string, IEnumerable<Game>> add = (n, l) =>
        {
            var x = l.ToList();
            if (x.Count > 0)
                now.Add(new Row { Name = n, Games = x });
        };
        var mine = g.Where(x => !x.NotInstalled).ToList();
        add("Jump back in", mine.Where(x => x.LastPlayed.HasValue).OrderByDescending(x => x.LastPlayed.Value).Take(12));
        add("Favorites", mine.Where(x => Settings.Favorites.Contains(x.Key)).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase));
        add("All games", mine.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase));
        add("Not installed", g.Where(x => x.NotInstalled).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase));
        foreach (var r in now)
        {
            var was = rows.FirstOrDefault(o => o.Name == r.Name);
            if (was == null)
                continue;
            int i = was.At < was.Games.Count ? r.Games.IndexOf(was.Games[was.At]) : -1;
            r.At = i >= 0 ? i : Math.Min(was.At, r.Games.Count - 1);
            r.Scroll = was.Scroll;
        }
        rows = now;
        row = Math.Max(0, rows.FindIndex(r => r.Name == here));
        if (row >= rows.Count)
            row = 0;
        down = Math.Min(down, Math.Max(0, rows.Count - 1));
        StartGlide();
    }

    Game Current
    {
        get { return rows.Count == 0 || rows[row].Games.Count == 0 ? null : rows[row].Games[rows[row].At]; }
    }

    // ---------- controller, keyboard and mouse: all end up in Do ----------
    public void Press(Pad p)
    {
        if ((p & Pad.Left) != 0)
            Do(Keys.Left);
        if ((p & Pad.Right) != 0)
            Do(Keys.Right);
        if ((p & Pad.Up) != 0)
            Do(Keys.Up);
        if ((p & Pad.Down) != 0)
            Do(Keys.Down);
        if ((p & Pad.LB) != 0)
            Do(Keys.PageUp);
        if ((p & Pad.RB) != 0)
            Do(Keys.PageDown);
        if ((p & Pad.X) != 0)
            Do(Keys.F);
        if ((p & Pad.A) != 0)
            Do(Keys.Enter);
        else if ((p & Pad.B) != 0)
            Do(Keys.Escape);
        else if ((p & (Pad.Start | Pad.Back)) != 0)
            Do(Keys.Tab);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        return Do(k) || base.ProcessCmdKey(ref msg, k);
    }

    bool Do(Keys k)
    {
        if (IsDisposed)
            return true;
        if (k == Keys.F11)
        {
            Close();
            return true;
        } // the key that opens it always closes it
        if (menuOpen)
        {
            if (k == Keys.Up)
                menuAt = (menuAt + menu.Length - 1) % menu.Length;
            else if (k == Keys.Down)
                menuAt = (menuAt + 1) % menu.Length;
            else if (k == Keys.Escape || k == Keys.Tab)
                menuOpen = false;
            else if (k == Keys.Enter || k == Keys.Space)
            {
                menuOpen = false;
                if (menuAt == 1)
                {
                    Close();
                    return true;
                }
                if (menuAt == 2)
                {
                    Close();
                    closeApp();
                    return true;
                }
            }
            else
                return false;
            Invalidate();
            return true;
        }
        if (k == Keys.Escape || k == Keys.Tab)
        {
            menuOpen = true;
            menuAt = k == Keys.Escape ? 1 : 0;
            Invalidate();
            return true;
        }
        if (rows.Count == 0)
            return false;
        var r = rows[row];
        switch (k)
        {
            case Keys.Left:
                r.At = Math.Max(0, r.At - 1);
                break;
            case Keys.Right:
                r.At = Math.Min(r.Games.Count - 1, r.At + 1);
                break;
            case Keys.Up:
                row = Math.Max(0, row - 1);
                break;
            case Keys.Down:
                row = Math.Min(rows.Count - 1, row + 1);
                break;
            case Keys.PageUp:
                r.At = Letter(r, -1);
                break;
            case Keys.PageDown:
                r.At = Letter(r, 1);
                break;
            case Keys.Home:
                r.At = 0;
                break;
            case Keys.End:
                r.At = r.Games.Count - 1;
                break;
            case Keys.Enter:
            case Keys.Space:
                Go();
                return true;
            case Keys.F:
                Favorite();
                return true;
            default:
                return false;
        }
        StartGlide();
        return true;
    }

    // In the long lists: to the next or previous first letter. In "Jump back in", five along
    static int Letter(Row r, int way)
    {
        if (r.Name == "Jump back in")
            return Math.Max(0, Math.Min(r.Games.Count - 1, r.At + way * 5));
        Func<int, char> f = i =>
        {
            var n = r.Games[i].Name;
            char c = string.IsNullOrEmpty(n) ? '#' : char.ToUpperInvariant(n[0]);
            return char.IsLetter(c) ? c : '#';
        };
        int at = r.At;
        char here = f(at);
        if (way > 0)
        {
            while (at < r.Games.Count - 1 && f(at) == here)
                at++;
            return at;
        }
        if (at > 0 && f(at - 1) == here)
        {
            while (at > 0 && f(at - 1) == here)
                at--;
            return at;
        }
        if (at > 0)
        {
            at--;
            here = f(at);
            while (at > 0 && f(at - 1) == here)
                at--;
        }
        return at;
    }

    void Go()
    {
        var g = Current;
        if (g == null)
            return;
        var f = Owner as MainForm;
        if (f != null && PlayTracker.Starting(g))
        {
            if (f.StopLaunch(g))
                Say(g.Name + " was stopped");
            return;
        }
        if (PlayTracker.Current == g && PlayTracker.Detected)
        {
            Say(g.Name + " is already running");
            return;
        }
        Say(g.NotInstalled ? "Opening the install window for " + g.Name + "\u2026" : "Starting " + g.Name + "\u2026");
        Update();
        BeginInvoke((Action)(() => play(g)));
    }

    void Favorite()
    {
        var g = Current;
        if (g == null || g.NotInstalled)
            return;
        bool on = !Settings.Favorites.Contains(g.Key);
        if (on)
            Settings.Favorites.Add(g.Key);
        else
            Settings.Favorites.Remove(g.Key);
        Settings.Save();
        Say(g.Name + (on ? " added to favorites" : " removed from favorites"));
        Fill();
        changed();
        Invalidate();
    }

    void Say(string t)
    {
        said = t;
        saidUntil = DateTime.UtcNow.AddSeconds(5);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!menuOpen)
            Do((ModifierKeys & Keys.Shift) != 0 ? (e.Delta > 0 ? Keys.Left : Keys.Right) : (e.Delta > 0 ? Keys.Up : Keys.Down));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        if (leaveBox.Contains(e.Location))
        {
            Close();
            return;
        }
        if (menuOpen)
        {
            for (int i = 0; i < menu.Length; i++)
                if (MenuItemBox(i).Contains(e.Location))
                {
                    menuAt = i;
                    Do(Keys.Enter);
                    return;
                }
            menuOpen = false;
            Invalidate();
            return;
        }
        foreach (var h in hits.AsEnumerable().Reverse())
            if (h.Key.Contains(e.Location))
            {
                int hr = h.Value.X,
                    hi = h.Value.Y;
                if (hr >= rows.Count || hi >= rows[hr].Games.Count)
                    return;
                if (row == hr && rows[hr].At == hi)
                    Go();
                else
                {
                    row = hr;
                    rows[hr].At = hi;
                    StartGlide();
                }
                return;
            }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool hand = leaveBox.Contains(e.Location) || hits.Any(h => h.Key.Contains(e.Location));
        if ((Cursor == Cursors.Hand) != hand)
            Cursor = hand ? Cursors.Hand : Cursors.Default;
    }

    // ---------- moving smoothly: the timer only runs while something is still moving ----------
    void StartGlide()
    {
        if (!IsDisposed)
        {
            frame.Start();
            Invalidate();
        }
    }

    float Fit(Row r)
    {
        float step = CardW + Gap,
            room = Width - 2 * Side;
        float most = Math.Max(0, r.Games.Count * step - Gap - room);
        return Math.Max(0, Math.Min(most, r.At * step - room / 2 + CardW / 2));
    }

    void Glide()
    {
        bool more = false;
        float d = row - down;
        if (Math.Abs(d) > 0.004f)
        {
            down += d * 0.24f;
            more = true;
        }
        else
            down = row;
        foreach (var r in rows)
        {
            float t = Fit(r),
                x = t - r.Scroll;
            if (Math.Abs(x) > 0.6f)
            {
                r.Scroll += x * 0.24f;
                more = true;
            }
            else
                r.Scroll = t;
        }
        Invalidate();
        if (!more)
            frame.Stop();
    }

    // ---------- drawing. U: one step of size, so it looks the same on a 1080p and a 4K TV ----------
    float U
    {
        get { return Math.Max(0.6f, Math.Min(Height / 1080f, Width / 1500f)); }
    }
    float Side
    {
        get { return 90 * U; }
    }
    float Gap
    {
        get { return 26 * U; }
    }
    float CardW
    {
        get { return 236 * U; }
    }
    float CardH
    {
        get { return CardW * Library.CoverH / Library.CoverW; }
    }
    RectangleF leaveBox;
    readonly List<KeyValuePair<RectangleF, Point>> hits = new List<KeyValuePair<RectangleF, Point>>();
    static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

    Font F(float size, FontStyle st = FontStyle.Regular)
    {
        int px = Math.Max(9, (int)Math.Round(size * U));
        var k = px + "|" + st;
        Font f;
        if (!fonts.TryGetValue(k, out f))
            fonts[k] = f = new Font("Segoe UI", px, st, GraphicsUnit.Pixel);
        return f;
    }

    static readonly StringFormat one = new StringFormat
        {
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        },
        mid = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
        float u = U;
        hits.Clear();
        using (var back = new LinearGradientBrush(new Rectangle(0, 0, Width, Height + 1), Theme.PanelHi, Theme.Bg, 90f))
            g.FillRectangle(back, ClientRectangle);
        var cur = Current;
        float top = 330 * u,
            rowH = CardH + 120 * u;

        if (rows.Count == 0)
            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(Lang.T("No games here yet. Add some in the normal window first."), F(34), b, ClientRectangle, mid);
        var clip = g.Save();
        g.SetClip(new RectangleF(0, top - 30 * u, Width, Height - top - 50 * u));
        for (int i = 0; i < rows.Count; i++)
        {
            float y = top + (i - down) * rowH;
            if (y > Height || y + rowH < top - rowH * 0.6f)
                continue;
            var r = rows[i];
            using (var b = new SolidBrush(i == row ? Color.White : Theme.Dim))
                g.DrawString(r.Name + "   " + r.Games.Count, F(28, FontStyle.Bold), b, Side, y - 18 * u);
            float cy = y + 42 * u,
                step = CardW + Gap;
            int from = Math.Max(0, (int)((r.Scroll - Side - CardW) / step)),
                to = Math.Min(r.Games.Count - 1, (int)((r.Scroll + Width) / step) + 1);
            for (int k = from; k <= to; k++)
                if (i != row || k != r.At)
                    Card(g, r.Games[k], new RectangleF(Side + k * step - r.Scroll, cy, CardW, CardH), false, i, k);
            if (i == row)
            {
                float grow = 13 * u;
                Card(
                    g,
                    r.Games[r.At],
                    new RectangleF(
                        Side + r.At * step - r.Scroll - grow,
                        cy - grow,
                        CardW + 2 * grow,
                        CardH + 2 * grow * Library.CoverH / Library.CoverW
                    ),
                    true,
                    i,
                    r.At
                );
            }
        }
        g.Restore(clip);

        // the chosen game, along the top
        using (var dim = new SolidBrush(Color.FromArgb(200, 206, 220)))
        {
            if (cur != null)
            {
                g.DrawString(
                    cur.Name,
                    F(62, FontStyle.Bold),
                    Brushes.White,
                    new RectangleF(Side - 4 * u, 84 * u, Width - 2 * Side, 86 * u),
                    one
                );
                var bits = new List<string> { cur.Store == "Emulators" && !string.IsNullOrEmpty(cur.Platform) ? cur.Platform : cur.Store };
                if (cur.NotInstalled)
                    bits.Add("not installed");
                if (cur.LastPlayed.HasValue)
                    bits.Add(PlayHistory.Relative(cur.LastPlayed.Value).ToLowerInvariant());
                if (cur.MinutesPlayed > 0)
                    bits.Add(PlayHistory.Duration(cur.MinutesPlayed) + " in all");
                if (cur.Size > 0)
                    bits.Add(Storage.Size(cur.Size));
                if (Settings.Favorites.Contains(cur.Key))
                    bits.Add("\u2665 favorite");
                g.DrawString(
                    string.Join("   \u00B7   ", bits.ToArray()),
                    F(27),
                    dim,
                    new RectangleF(Side, 176 * u, Width - 2 * Side, 42 * u),
                    one
                );
                var wait = PlayTracker.Wait != null && PlayTracker.Wait.Game == cur ? PlayTracker.Wait : null;
                string line =
                    said != "" && DateTime.UtcNow < saidUntil ? said
                    : PlayTracker.Current == cur || PlayTracker.Pending == cur
                        ? (
                            PlayTracker.Detected && PlayTracker.Pending != cur ? "Playing now"
                            : wait != null && wait.Busy ? wait.Head + (wait.Percent >= 0 ? "  \u00B7  " + wait.Percent + "%" : "")
                            : "Starting\u2026"
                        )
                    : GameUpdates.For(cur) != null ? "An update is waiting"
                    : "";
                if (line != "")
                    using (var b = new SolidBrush(Theme.Gold))
                        g.DrawString(line, F(26, FontStyle.Bold), b, new RectangleF(Side, 222 * u, Width - 2 * Side, 40 * u), one);
            }
            g.DrawString(DateTime.Now.ToString("t"), F(30, FontStyle.Bold), dim, Side, 30 * u);
        }
        // always there for the mouse: the way out
        leaveBox = new RectangleF(Width - Side - 250 * u, 26 * u, 250 * u, 46 * u);
        using (var p = Theme.Round(leaveBox, 12 * u))
        using (var b = new SolidBrush(Theme.Panel))
            g.FillPath(b, p);
        g.DrawString(Lang.T("Leave couch mode"), F(23), Brushes.White, leaveBox, mid);
        // what the buttons do
        float hx = Side,
            hy = Height - 52 * u;
        bool pad = Gamepad.Connected;
        foreach (
            var h in new[]
            {
                new[]
                {
                    pad ? "A" : "Enter",
                    cur != null && cur.NotInstalled ? "Install"
                    : PlayTracker.Starting(cur) ? "Stop"
                    : "Play",
                },
                new[] { pad ? "X" : "F", "Favorite" },
                new[] { pad ? "LB RB" : "PgUp PgDn", "Jump" },
                new[] { pad ? "B" : "Esc", "Menu" },
            }
        )
        {
            float w = g.MeasureString(h[0], F(20, FontStyle.Bold)).Width + 20 * u;
            var box = new RectangleF(hx, hy, w, 32 * u);
            using (var p = Theme.Round(box, 9 * u))
            using (var b = new SolidBrush(Theme.Accent))
                g.FillPath(b, p);
            g.DrawString(h[0], F(20, FontStyle.Bold), Brushes.White, box, mid);
            hx += w + 8 * u;
            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(h[1], F(22), b, hx, hy + 1 * u);
            hx += g.MeasureString(h[1], F(22)).Width + 30 * u;
        }
        if (menuOpen)
        {
            using (var b = new SolidBrush(Color.FromArgb(170, 6, 7, 11)))
                g.FillRectangle(b, ClientRectangle);
            var all4 = RectangleF.Inflate(RectangleF.Union(MenuItemBox(0), MenuItemBox(menu.Length - 1)), 26 * u, 26 * u);
            using (var p = Theme.Round(all4, 24 * u))
            using (var b = new SolidBrush(Theme.Panel))
                g.FillPath(b, p);
            for (int i = 0; i < menu.Length; i++)
            {
                var m = MenuItemBox(i);
                using (var p = Theme.Round(m, 14 * u))
                using (var b = new SolidBrush(i == menuAt ? Theme.Accent : Theme.PanelHi))
                    g.FillPath(b, p);
                g.DrawString(menu[i], F(30, FontStyle.Bold), Brushes.White, m, mid);
            }
        }
    }

    RectangleF MenuItemBox(int i)
    {
        float u = U,
            w = 520 * u,
            h = 78 * u,
            gap = 14 * u,
            all3 = menu.Length * (h + gap) - gap;
        return new RectangleF((Width - w) / 2, (Height - all3) / 2 + i * (h + gap), w, h);
    }

    void Card(Graphics g, Game game, RectangleF at, bool on, int r, int k)
    {
        hits.Add(new KeyValuePair<RectangleF, Point>(at, new Point(r, k)));
        float u = U;
        var pic = Big(game) ?? game.Cover;
        using (var shape = Theme.Round(at, 16 * u))
        {
            if (on)
                using (var pen = new Pen(Color.FromArgb(120, Theme.Accent), 16 * u))
                    g.DrawPath(pen, shape);
            bool drawn = false;
            if (pic != null)
                try
                {
                    using (var brush = new TextureBrush(pic, WrapMode.Clamp))
                    {
                        brush.TranslateTransform(at.X, at.Y);
                        brush.ScaleTransform(at.Width / pic.Width, at.Height / pic.Height);
                        g.FillPath(brush, shape);
                        drawn = true;
                    }
                }
                catch { }
            if (!drawn)
            {
                using (var b = new LinearGradientBrush(at, Theme.StoreColor(game.Store), Theme.Panel, 90f))
                    g.FillPath(b, shape);
                if (game.Logo != null)
                    Program.Try(() =>
                    {
                        float s = at.Width * 0.5f;
                        g.DrawImage(game.Logo, at.X + (at.Width - s) / 2, at.Y + at.Height * 0.2f, s, s);
                    });
                using (
                    var wrap = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center,
                        Trimming = StringTrimming.EllipsisWord,
                    }
                )
                    g.DrawString(
                        game.Name,
                        F(25, FontStyle.Bold),
                        Brushes.White,
                        new RectangleF(
                            at.X + 12 * u,
                            at.Y + at.Height * (game.Logo != null ? 0.6f : 0.2f),
                            at.Width - 24 * u,
                            at.Height * (game.Logo != null ? 0.35f : 0.6f)
                        ),
                        wrap
                    );
            }
            if (game.NotInstalled && !on)
                using (var b = new SolidBrush(Color.FromArgb(120, 8, 9, 14)))
                    g.FillPath(b, shape);
            if (on)
                using (var pen = new Pen(Color.White, 4 * u))
                    g.DrawPath(pen, shape);
        }
    }

    // ---------- covers in twice the size, loaded in the background; the least recently shown are dropped ----------
    const int Most = 60;
    readonly Dictionary<Game, Image> art = new Dictionary<Game, Image>();
    readonly List<Game> order = new List<Game>(),
        todo = new List<Game>();
    bool loading;
    volatile bool stop;

    Image Big(Game g)
    {
        lock (art)
        {
            Image i;
            if (art.TryGetValue(g, out i))
            {
                order.Remove(g);
                order.Add(g);
                return i;
            }
            todo.Remove(g);
            todo.Add(g);
            if (todo.Count > 40)
                todo.RemoveAt(0);
            if (loading)
                return null;
            loading = true;
        }
        new Thread(LoadArt) { IsBackground = true }.Start();
        return null;
    }

    void LoadArt()
    {
        Library.Bigger = 2;
        while (true)
        {
            Game g;
            lock (art)
            {
                if (stop || todo.Count == 0)
                {
                    loading = false;
                    return;
                }
                g = todo[todo.Count - 1];
                todo.RemoveAt(todo.Count - 1);
                if (art.ContainsKey(g))
                    continue;
            }
            var copy = new Game
            {
                Name = g.Name,
                Store = g.Store,
                AppId = g.AppId,
                EpicNs = g.EpicNs,
                EpicItem = g.EpicItem,
                Platform = g.Platform,
                Target = g.Target,
                Folder = null,
                NotInstalled = g.NotInstalled,
            };
            Program.Try(() => Library.LoadArt(copy));
            if (copy.Logo != null)
                Program.Try(() => copy.Logo.Dispose());
            Program.Try(() =>
            {
                if (stop)
                {
                    if (copy.Cover != null)
                        copy.Cover.Dispose();
                    return;
                }
                BeginInvoke(
                    (Action)(
                        () =>
                        { // window thread, so nothing is dropped while it's being drawn
                            lock (art)
                            {
                                if (stop || IsDisposed)
                                {
                                    if (copy.Cover != null)
                                        copy.Cover.Dispose();
                                    return;
                                }
                                art[g] = copy.Cover;
                                order.Add(g);
                                while (order.Count > Most)
                                {
                                    var o = order[0];
                                    order.RemoveAt(0);
                                    Image i;
                                    if (art.TryGetValue(o, out i))
                                    {
                                        art.Remove(o);
                                        if (i != null)
                                            i.Dispose();
                                    }
                                }
                            }
                            Invalidate();
                        }
                    )
                );
            });
        }
    }
}
