// Netbeast - one game in the grid
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

class GameTile : Control
{
    public readonly Game Game;
    public event Action<Game> Play;
    public bool Selected; // highlighted with a controller
    bool hover;

    public static bool ListMode; // rows instead of cover tiles
    public const int RowHeight = 76;
    public readonly bool Row;

    public GameTile(Game g)
    {
        Game = g;
        Row = ListMode;
        Size = Row ? new Size(600, RowHeight) : new Size(Library.CoverW, Library.CoverH);
        Margin = Row ? new Padding(9, 4, 9, 4) : new Padding(9);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true); // (Windows redraws only the new edge of something that grows, unless asked)
        BackColor = Theme.Bg;
        if (!Row)
            moving = MovingCovers.For(g, this);
    }

    MovingCover moving; // its cover moves, when it has one that does

    // A moving cover for this game has just arrived
    public void CoverArrived()
    {
        if (moving == null && !Row && !IsDisposed)
            moving = MovingCovers.For(Game, this);
        Invalidate();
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
        if (e.Button == MouseButtons.Left && Play != null)
            Play(Game);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var fw = sparks;
        if (fw == null)
        {
            try
            {
                Draw(e.Graphics);
            }
            catch { }
            return;
        }
        try
        {
            if (self == null || self.Width != Width || self.Height != Height)
            {
                if (self != null)
                    self.Dispose();
                self = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                selfOk = false;
            }
            if (!selfOk)
            {
                using (var g = Graphics.FromImage(self))
                    Draw(g);
                selfOk = true;
            }
            e.Graphics.DrawImage(self, new Rectangle(0, 0, Width, Height));
            e.Graphics.TranslateTransform(-Left, -Top);
            fw.Draw(e.Graphics, Bounds);
            e.Graphics.ResetTransform();
        }
        catch { }
    }

    // Fireworks crossing this cover: drawn over a copy of it, which is made again only when the cover itself changes
    Fireworks sparks;
    Bitmap self;
    bool selfOk,
        onlySparks,
        lit;

    public void SparkFrame(Fireworks fw)
    {
        if (fw == null)
        {
            if (sparks == null)
                return;
            sparks = null;
            lit = false;
            if (self != null)
                self.Dispose();
            self = null;
            Invalidate();
            return;
        }
        bool now = fw.Touches(Bounds);
        if (!now && !lit)
            return;
        lit = now;
        if (sparks != fw)
        {
            sparks = fw;
            selfOk = false;
        }
        onlySparks = true;
        Invalidate();
        onlySparks = false;
    }

    protected override void OnInvalidated(InvalidateEventArgs e)
    {
        if (!onlySparks)
            selfOk = false;
        if (!onlySparks && !stepping)
            overOk = false; // (a new frame of a moving cover, or a spark, leaves what lies over the picture as it is)
        base.OnInvalidated(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && self != null)
        {
            self.Dispose();
            self = null;
        }
        if (disposing && over != null)
        {
            over.Dispose();
            over = null;
        }
        if (disposing && moving != null)
        {
            MovingCovers.Done(moving);
            moving = null;
        }
        base.Dispose(disposing);
    }

    void Draw(Graphics g)
    {
        if (Row)
        {
            DrawRow(g);
            return;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var frame = moving != null ? moving.Frame(Width, Height) : null;
        if (frame != null)
        {
            DrawMoving(g, frame);
            return;
        }
        g.Clear(Theme.Bg);
        var box = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var shape = Theme.Round(box, 12))
        {
            g.SetClip(shape);
            if (Game.Cover != null)
                g.DrawImage(Game.Cover, 0, 0, Width, Height);
            else
            {
                using (var back = new LinearGradientBrush(ClientRectangle, Theme.StoreColor(Game.Store), Theme.Panel, 90f))
                    g.FillRectangle(back, ClientRectangle);
                int pic = Math.Min(96, Width - 40),
                    picY = Width < 150 ? 12 : 58; // smaller in the "Jump back in" strip
                if (Game.Logo != null)
                    g.DrawImage(Game.Logo, (Width - pic) / 2, picY, pic, pic);
                else
                {
                    using (var ring = new SolidBrush(Color.FromArgb(50, 255, 255, 255)))
                        g.FillEllipse(ring, (Width - pic) / 2, picY, pic, pic);
                    using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(
                            Game.Name.Substring(0, 1).ToUpper(),
                            Theme.Font(pic < 96 ? 22 : 34, FontStyle.Bold),
                            Brushes.White,
                            new RectangleF((Width - pic) / 2, picY, pic, pic),
                            mid
                        );
                }
            }
            Over(g, shape);
        }
    }

    // A cover that moves is drawn many times a second. Everything that lies over the picture (the shade, name, pills, border and the
    // rounded corners) is kept as one ready-made layer, made again only when the tile was asked to redraw for another reason than a
    // new frame (and once a second, to be sure). A frame is then two plain copies: the picture, already at the tile's size, and the layer.
    Bitmap over;
    bool overOk,
        stepping;
    long overAt;

    // (the window's thread) The next frame of its moving cover is ready
    public void FrameReady()
    {
        stepping = true;
        try
        {
            Invalidate();
        }
        finally
        {
            stepping = false;
        }
    }

    void DrawMoving(Graphics g, Bitmap frame)
    {
        long t = MovingCovers.Clock;
        if (over == null || over.Width != Width || over.Height != Height)
        {
            if (over != null)
                over.Dispose();
            over = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            overOk = false;
        }
        if (!overOk || t - overAt > 1000)
        {
            using (var og = Graphics.FromImage(over))
            {
                og.Clear(Color.Transparent);
                og.SmoothingMode = SmoothingMode.AntiAlias;
                og.InterpolationMode = InterpolationMode.HighQualityBicubic;
                og.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; // (the kind that works with nothing behind it yet)
                var box = new RectangleF(1, 1, Width - 3, Height - 3);
                using (var shape = Theme.Round(box, 12))
                {
                    using (var outside = new GraphicsPath(FillMode.Alternate))
                    using (var b = new SolidBrush(Theme.Bg))
                    {
                        outside.AddRectangle(new Rectangle(-1, -1, Width + 2, Height + 2));
                        outside.AddPath(shape, false);
                        og.FillPath(b, outside);
                    }
                    og.SetClip(shape);
                    Over(og, shape);
                }
            }
            overOk = true;
            overAt = t;
        }
        bool same = frame.Width == Width && frame.Height == Height;
        g.InterpolationMode = same ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(frame, 0, 0, Width, Height);
        g.CompositingMode = CompositingMode.SourceOver;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(over, 0, 0, Width, Height);
    }

    // What lies over the cover's picture. The clip is the tile's rounded shape when this starts
    void Over(Graphics g, GraphicsPath shape)
    {
        {
            using (
                var shade = new LinearGradientBrush(
                    new RectangleF(0, Height - 118, Width, 121),
                    Color.FromArgb(0, 8, 9, 14),
                    Color.FromArgb(240, 8, 9, 14),
                    90f
                )
            )
                g.FillRectangle(shade, 0, Height - 116, Width, 116);
            if (Game.LastPlayed.HasValue)
                using (var dim = new SolidBrush(Color.FromArgb(200, 205, 215)))
                using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    var when = PlayHistory.Relative(Game.LastPlayed.Value);
                    if (Width < 150 && when.StartsWith("Played "))
                        when = char.ToUpper(when[7]) + when.Substring(8); // little room in the "Jump back in" strip
                    g.DrawString(
                        Lang.T(Width < 150 ? when : "\u25F7 " + when),
                        Theme.Font(8, FontStyle.Bold),
                        dim,
                        new RectangleF(10, Height - 72, Width - 14, 16),
                        fmt
                    );
                }
            using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                bool news = GameNews.IsNew(Game); // updated lately and not looked at: a dot before the name
                if (news)
                    using (var b = new SolidBrush(Theme.Cyan))
                        g.FillEllipse(b, 12, Height - 48, 8, 8);
                g.DrawString(
                    Game.Name,
                    Theme.Font(10, FontStyle.Bold),
                    Brushes.White,
                    new RectangleF(news ? 22 : 10, Height - 54, Width - (news ? 32 : 20), 20),
                    fmt
                );
            }
            // store chip
            var chipText = Game.Store == "Emulators" && !string.IsNullOrEmpty(Game.Platform) ? Game.Platform : Game.Store;
            var size = g.MeasureString(chipText, Theme.Font(7.5f, FontStyle.Bold));
            var chip = new RectangleF(10, Height - 29, size.Width + 10, 18);
            using (var p = Theme.Round(chip, 9))
            using (var b = new SolidBrush(Theme.StoreColor(Game.Store)))
                g.FillPath(b, p);
            g.DrawString(chipText, Theme.Font(7.5f, FontStyle.Bold), Brushes.White, chip.X + 5, chip.Y + 2);
            // your completion status, as a small pill beside the store chip
            string stLbl;
            Color stCol;
            if (StatusChip(out stLbl, out stCol))
            {
                stLbl = Lang.T(stLbl);
                var ss = g.MeasureString(stLbl, Theme.Font(7.5f, FontStyle.Bold));
                var sp = new RectangleF(chip.Right + 6, Height - 29, ss.Width + 10, 18);
                if (sp.Right <= Width - 6)
                { // left off when the cover has no room for it
                    using (var p = Theme.Round(sp, 9))
                    using (var b = new SolidBrush(Color.FromArgb(235, stCol)))
                        g.FillPath(b, p);
                    g.DrawString(stLbl, Theme.Font(7.5f, FontStyle.Bold), Brushes.White, sp.X + 5, sp.Y + 2);
                }
            }

            // owned but not installed: dim the tile and badge it. On its way: how far it is
            var job = Installs.For(Game);
            if (job != null)
            {
                using (var wash = new SolidBrush(Color.FromArgb(110, 8, 9, 14)))
                    g.FillRectangle(wash, ClientRectangle);
                var word = job.Word;
                var tw = 20 + g.MeasureString(word, Theme.Font(8, FontStyle.Bold)).Width;
                if (tw > Width - 20)
                {
                    word = job.Percent >= 0 ? job.Percent + "%" : "\u2026";
                    tw = 20 + g.MeasureString(word, Theme.Font(8, FontStyle.Bold)).Width;
                }
                var tag = new RectangleF(10, 10, tw, 22);
                bool stuck = job.Now == Install.State.Failed;
                using (var p = Theme.Round(tag, 11))
                using (var b = new SolidBrush(stuck ? Color.FromArgb(235, 200, 120, 20) : Color.FromArgb(235, Theme.Accent)))
                    g.FillPath(b, p);
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(word, Theme.Font(8, FontStyle.Bold), Brushes.White, tag, mid);
                if (job.Percent >= 0)
                {
                    using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                        g.FillRectangle(b, 0, Height - 7, Width, 7);
                    using (var b = new SolidBrush(Theme.Accent))
                        g.FillRectangle(b, 0, Height - 7, Width * job.Percent / 100f, 7);
                }
            }
            else if (Game.NotInstalled)
            {
                using (var wash = new SolidBrush(Color.FromArgb(140, 8, 9, 14)))
                    g.FillRectangle(wash, ClientRectangle);
                var pill = new RectangleF(10, 10, 92, 22);
                using (var p = Theme.Round(pill, 11))
                using (var b = new SolidBrush(Color.FromArgb(235, 70, 80, 98)))
                    g.FillPath(b, p);
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(Lang.T("\u2601 OWNED"), Theme.Font(8, FontStyle.Bold), Brushes.White, pill, mid);
            }

            // how its reviews on Steam are, in the top corner: under the pill that's there for a game on its way or not installed
            var score = Reviews.For(Game);
            if (score != null)
            {
                var word = score.Value + "%";
                var sw = g.MeasureString(word, Theme.Font(8, FontStyle.Bold)).Width + 14;
                var at = new RectangleF(10, job != null || Game.NotInstalled ? 38 : 10, sw, 20);
                var col =
                    score.Value >= 80 ? Color.FromArgb(235, 34, 140, 84)
                    : score.Value >= 50 ? Color.FromArgb(235, 176, 122, 20)
                    : Color.FromArgb(235, 176, 54, 54);
                using (var p = Theme.Round(at, 10))
                using (var b = new SolidBrush(col))
                    g.FillPath(b, p);
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(word, Theme.Font(8, FontStyle.Bold), Brushes.White, at, mid);
            }

            bool on = PlayTracker.On(Game),
                starting = on && PlayTracker.Starting(Game),
                lit = hover || Selected;
            if (on && (lit || starting))
            { // running: a stop button instead. On its way: always there, in case it was a mistake
                using (var dim = new SolidBrush(Color.FromArgb(lit ? 90 : 60, 0, 0, 0)))
                    g.FillRectangle(dim, ClientRectangle);
                float cx = Width / 2f,
                    cy = Height / 2f - (Width < 150 ? 14 : 22),
                    r = Width < 150 ? 20 : 30;
                LaunchStop.Draw(g, cx, cy, r, lit);
                using (var mid = new StringFormat { Alignment = StringAlignment.Center })
                    g.DrawString(
                        Lang.T(starting ? "Stop" : "Close game"),
                        Theme.Font(Width < 150 ? 8.5f : 10, FontStyle.Bold),
                        Brushes.White,
                        new RectangleF(0, cy + r * 1.27f + 2, Width, 20),
                        mid
                    );
            }
            else if (lit)
            {
                using (var dim = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                    g.FillRectangle(dim, ClientRectangle);
                float cx = Width / 2f,
                    cy = Height / 2f - 22;
                using (var glow = new SolidBrush(Color.FromArgb(90, Theme.Accent)))
                    g.FillEllipse(glow, cx - 38, cy - 38, 76, 76);
                using (var b = new SolidBrush(Theme.Accent))
                    g.FillEllipse(b, cx - 30, cy - 30, 60, 60);
                if (Game.NotInstalled)
                { // a download arrow: clicking installs it
                    using (var pen = new Pen(Color.White, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(pen, cx, cy - 15, cx, cy + 7);
                    g.FillPolygon(
                        Brushes.White,
                        new[] { new PointF(cx - 11, cy + 1), new PointF(cx + 11, cy + 1), new PointF(cx, cy + 16) }
                    );
                    using (var pen = new Pen(Color.White, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(pen, cx - 12, cy + 21, cx + 12, cy + 21);
                }
                else
                    g.FillPolygon(
                        Brushes.White,
                        new[] { new PointF(cx - 9, cy - 14), new PointF(cx - 9, cy + 14), new PointF(cx + 15, cy) }
                    );
            }
            g.ResetClip();
            using (var pen = new Pen(hover || Selected ? Theme.Accent : Theme.Line, hover || Selected ? 3 : 1))
                g.DrawPath(pen, shape);
        }
        if (PlayTracker.Current == Game || PlayTracker.Pending == Game)
        {
            bool det = PlayTracker.Detected && PlayTracker.Pending != Game; // match the Now Playing banner: STARTING until the game is seen running
            var wait = PlayTracker.Wait;
            string txt =
                det ? "PLAYING"
                : wait != null && wait.Busy ? wait.Word
                : "STARTING";
            float tw = det ? 84 : 94;
            if (!det && wait != null && wait.Busy)
            { // as much of it as the cover has room for
                foreach (var t in new[] { wait.Word, wait.Percent >= 0 ? wait.Percent + "%" : "UPDATE" })
                {
                    txt = wait.What == LaunchWait.Kind.Asking ? wait.Word : t;
                    tw = 28 + g.MeasureString(t, Theme.Font(8, FontStyle.Bold)).Width;
                    if (tw <= Width - 20)
                        break;
                }
            }
            var chip = new RectangleF(10, 10, tw, 22);
            using (var p = Theme.Round(chip, 11))
            using (var b = new SolidBrush(Color.FromArgb(235, 40, 170, 100)))
                g.FillPath(b, p);
            g.FillEllipse(Brushes.White, chip.X + 9, chip.Y + 8, 6, 6);
            g.DrawString(txt, Theme.Font(8, FontStyle.Bold), Brushes.White, chip.X + 20, chip.Y + 3);
        }
        if (Game.Copies != null)
        {
            var chip = new RectangleF(10, PlayTracker.Current == Game || PlayTracker.Pending == Game ? 38 : 10, 72, 22);
            using (var p = Theme.Round(chip, 11))
            using (var b = new SolidBrush(Color.FromArgb(235, 230, 140, 30)))
                g.FillPath(b, p);
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(Lang.T(Game.Copies.Count + " copies"), Theme.Font(8, FontStyle.Bold), Brushes.White, chip, mid);
        }
        if (Game.Drive != null)
        {
            var tag = Storage.Short(Game.Drive);
            using (var dim = new SolidBrush(Color.FromArgb(170, 180, 195)))
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString("\u25A0 " + tag, Theme.Font(7.5f, FontStyle.Bold), dim, new RectangleF(0, Height - 27, Width - 10, 16), right);
        }
        if (Game.NoLauncher)
        {
            var badge = new RectangleF(Width - 36, 9, 26, 26);
            using (var b = new SolidBrush(Color.FromArgb(220, 10, 10, 16)))
                g.FillEllipse(b, badge);
            using (var b = new SolidBrush(Theme.Gold))
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var star = new Font("Segoe UI Symbol", 11, FontStyle.Bold))
                g.DrawString("\u2605", star, b, new RectangleF(badge.X, badge.Y + 1, badge.Width, badge.Height), mid);
        }
        int rate;
        if (Settings.Ratings.TryGetValue(Game.Key, out rate) && rate > 0)
        {
            using (var b = new SolidBrush(Theme.Gold))
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString(
                    new string('\u2605', rate),
                    Theme.Font(9, FontStyle.Bold),
                    b,
                    new RectangleF(0, Game.NoLauncher ? 40 : 12, Width - 12, 18),
                    right
                );
        }
    }

    bool StatusChip(out string label, out Color col)
    {
        label = null;
        col = Color.Empty;
        string s;
        if (!Settings.Completion.TryGetValue(Game.Key, out s))
            return false;
        switch (s)
        {
            case "playing":
                label = "Playing";
                col = Color.FromArgb(90, 170, 230);
                return true;
            case "beaten":
                label = "Beaten";
                col = Color.FromArgb(120, 200, 120);
                return true;
            case "completed":
                label = "Completed";
                col = Theme.Gold;
                return true;
            case "abandoned":
                label = "Abandoned";
                col = Color.FromArgb(200, 110, 110);
                return true;
        }
        return false;
    }

    // ---------- list mode: one row per game ----------
    void DrawRow(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Theme.Bg);
        bool lit = hover || Selected || PlayTracker.Starting(Game);
        var box = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var shape = Theme.Round(box, 10))
        {
            using (var back = new SolidBrush(lit ? Theme.PanelHi : Theme.Panel))
                g.FillPath(back, shape);
            using (var pen = new Pen(lit ? Theme.Accent : Theme.Line, lit ? 2 : 1))
                g.DrawPath(pen, shape);
        }
        // cover thumbnail
        var thumb = new RectangleF(8, 7, (Height - 14) * Library.CoverW / (float)Library.CoverH, Height - 14);
        using (var p = Theme.Round(thumb, 6))
        {
            g.SetClip(p);
            if (Game.Cover != null)
                g.DrawImage(Game.Cover, thumb);
            else
            {
                using (var b = new LinearGradientBrush(thumb, Theme.StoreColor(Game.Store), Theme.Panel, 90f))
                    g.FillRectangle(b, thumb);
                if (Game.Logo != null)
                    g.DrawImage(
                        Game.Logo,
                        thumb.X + 4,
                        thumb.Y + thumb.Height / 2 - (thumb.Width - 8) / 2,
                        thumb.Width - 8,
                        thumb.Width - 8
                    );
                else
                    using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(Game.Name.Substring(0, 1).ToUpper(), Theme.Font(14, FontStyle.Bold), Brushes.White, thumb, mid);
            }
            g.ResetClip();
        }
        float x = thumb.Right + 14;
        // right side, from the edge inwards: play button (on hover), star, playing, copies
        float right = Width - 14;
        if (lit)
        {
            float cy = Height / 2f,
                cx = right - 20;
            if (PlayTracker.On(Game))
                LaunchStop.Draw(g, cx, cy, 18, true);
            else
            {
                using (var b = new SolidBrush(Theme.Accent))
                    g.FillEllipse(b, cx - 18, cy - 18, 36, 36);
                if (Game.NotInstalled)
                { // a download arrow, like on the covers
                    using (var pen = new Pen(Color.White, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawLine(pen, cx, cy - 9, cx, cy + 3);
                        g.DrawLine(pen, cx - 7, cy + 10, cx + 7, cy + 10);
                    }
                    g.FillPolygon(Brushes.White, new[] { new PointF(cx - 7, cy - 1), new PointF(cx + 7, cy - 1), new PointF(cx, cy + 7) });
                }
                else
                    g.FillPolygon(Brushes.White, new[] { new PointF(cx - 5, cy - 9), new PointF(cx - 5, cy + 9), new PointF(cx + 10, cy) });
            }
            right -= 50;
        }
        if (Game.NoLauncher)
        {
            using (var b = new SolidBrush(Theme.Gold))
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var star = new Font("Segoe UI Symbol", 12, FontStyle.Bold))
                g.DrawString("\u2605", star, b, new RectangleF(right - 26, 0, 26, Height), mid);
            right -= 34;
        }
        if (PlayTracker.Current == Game || PlayTracker.Pending == Game)
            right = Pill(
                g,
                PlayTracker.Detected && PlayTracker.Pending != Game ? "PLAYING"
                    : PlayTracker.Wait != null && PlayTracker.Wait.Busy ? PlayTracker.Wait.Word
                    : "STARTING",
                Color.FromArgb(235, 40, 170, 100),
                right
            );
        var coming = Installs.For(Game);
        if (coming != null)
            right = Pill(g, coming.Word, Color.FromArgb(235, Theme.Accent), right);
        if (Game.Copies != null)
            right = Pill(g, Game.Copies.Count + " copies", Color.FromArgb(235, 230, 140, 30), right);

        using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            bool news = GameNews.IsNew(Game);
            if (news)
                using (var b = new SolidBrush(Theme.Cyan))
                    g.FillEllipse(b, x + 2, 20, 8, 8);
            g.DrawString(
                Game.Name,
                Theme.Font(11.5f, FontStyle.Bold),
                Brushes.White,
                new RectangleF(x + (news ? 14 : 0), 13, Math.Max(40, right - x - (news ? 22 : 8)), 24),
                fmt
            );
        }
        // second line: store chip, last played, drive
        var chipText = Game.Store == "Emulators" && !string.IsNullOrEmpty(Game.Platform) ? Game.Platform : Game.Store;
        var size = g.MeasureString(chipText, Theme.Font(7.5f, FontStyle.Bold));
        var chip = new RectangleF(x, 43, size.Width + 10, 18);
        using (var p = Theme.Round(chip, 9))
        using (var b = new SolidBrush(Theme.StoreColor(Game.Store)))
            g.FillPath(b, p);
        g.DrawString(chipText, Theme.Font(7.5f, FontStyle.Bold), Brushes.White, chip.X + 5, chip.Y + 2);
        var details = new List<string>();
        if (Game.LastPlayed.HasValue)
            details.Add("\u25F7 " + PlayHistory.Relative(Game.LastPlayed.Value));
        if (Game.Drive != null)
            details.Add("\u25A0 " + Storage.Short(Game.Drive));
        if (Game.Size > 0)
            details.Add(Storage.Size(Game.Size));
        if (details.Count > 0)
            using (var dim = new SolidBrush(Color.FromArgb(185, 195, 210)))
            using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(
                    string.Join("    ", details.ToArray()),
                    Theme.Font(8.5f, FontStyle.Bold),
                    dim,
                    new RectangleF(chip.Right + 12, 44, Math.Max(40, right - chip.Right - 20), 18),
                    fmt
                );
    }

    static float Pill(Graphics g, string text, Color color, float right)
    {
        var size = g.MeasureString(text, Theme.Font(8, FontStyle.Bold));
        var pill = new RectangleF(right - size.Width - 16, 27, size.Width + 16, 22);
        using (var p = Theme.Round(pill, 11))
        using (var b = new SolidBrush(color))
            g.FillPath(b, p);
        using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(text, Theme.Font(8, FontStyle.Bold), Brushes.White, pill, mid);
        return pill.X - 8;
    }
}
