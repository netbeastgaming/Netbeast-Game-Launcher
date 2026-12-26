// Netbeast - the wide card at the start of "Jump back in": the last game you played, with its cover, your time in it and a Play button
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

class HeroCard : Control
{
    public readonly Game Game;
    public event Action<Game> Play;
    bool hover;
    Bitmap back;
    Image backOf;
    Size backAt;

    public HeroCard(Game g)
    {
        Game = g;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Size = new Size(420, 164);
        Margin = new Padding(6, 6, 8, 2);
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

    protected override void Dispose(bool disposing)
    {
        if (disposing && back != null)
        {
            back.Dispose();
            back = null;
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Draw(e.Graphics);
        }
        catch { }
    }

    // The cover, spread out and blurred, behind the words: made once for a cover and a size
    Bitmap Back()
    {
        if (back != null && backOf == Game.Cover && backAt == Size)
            return back;
        if (back != null)
            back.Dispose();
        back = null;
        backOf = Game.Cover;
        backAt = Size;
        int w = Math.Max(1, Width),
            h = Math.Max(1, Height);
        var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
        {
            var area = new Rectangle(0, 0, w, h);
            if (Game.Cover == null)
                using (var fill = new LinearGradientBrush(area, Theme.StoreColor(Game.Store), Theme.Panel, 0f))
                    g.FillRectangle(fill, area);
            else
            {
                // a strip from the upper half of the cover (most have their picture there), made tiny and big again
                using (var tiny = new Bitmap(24, 10))
                {
                    using (var t = Graphics.FromImage(tiny))
                    {
                        t.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        float ch = Game.Cover.Width * h / (float)w;
                        t.DrawImage(
                            Game.Cover,
                            new RectangleF(0, 0, 24, 10),
                            new RectangleF(0, Game.Cover.Height * 0.15f, Game.Cover.Width, Math.Max(20, ch)),
                            GraphicsUnit.Pixel
                        );
                    }
                    Spread(tiny, b);
                }
            }
            using (
                var dark = new LinearGradientBrush(
                    new Rectangle(-1, 0, w + 2, h),
                    Color.FromArgb(150, 8, 9, 14),
                    Color.FromArgb(205, 8, 9, 14),
                    0f
                )
            )
                g.FillRectangle(dark, area);
        }
        return back = b;
    }

    // Stretches a few pixels smoothly over the whole picture
    static void Spread(Bitmap from, Bitmap to)
    {
        int fw = from.Width,
            fh = from.Height,
            w = to.Width,
            h = to.Height;
        var px = new Color[fw, fh];
        for (int y = 0; y < fh; y++)
        for (int x = 0; x < fw; x++)
            px[x, y] = from.GetPixel(x, y);
        var data = to.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        var row = new int[w];
        try
        {
            for (int y = 0; y < h; y++)
            {
                float v = Math.Max(0, Math.Min(fh - 1.001f, (y + 0.5f) * fh / h - 0.5f));
                int y0 = (int)v;
                float ty = v - y0;
                ty = ty * ty * (3 - 2 * ty);
                for (int x = 0; x < w; x++)
                {
                    float u = Math.Max(0, Math.Min(fw - 1.001f, (x + 0.5f) * fw / w - 0.5f));
                    int x0 = (int)u;
                    float tx = u - x0;
                    tx = tx * tx * (3 - 2 * tx);
                    Color a = px[x0, y0],
                        b = px[x0 + 1, y0],
                        c = px[x0, y0 + 1],
                        d = px[x0 + 1, y0 + 1];
                    float ka = (1 - tx) * (1 - ty),
                        kb = tx * (1 - ty),
                        kc = (1 - tx) * ty,
                        kd = tx * ty;
                    row[x] =
                        unchecked((int)0xFF000000)
                        | (int)(a.R * ka + b.R * kb + c.R * kc + d.R * kd) << 16
                        | (int)(a.G * ka + b.G * kb + c.G * kc + d.G * kd) << 8
                        | (int)(a.B * ka + b.B * kb + c.B * kc + d.B * kd);
                }
                System.Runtime.InteropServices.Marshal.Copy(row, 0, new IntPtr(data.Scan0.ToInt64() + y * (long)data.Stride), w);
            }
        }
        finally
        {
            to.UnlockBits(data);
        }
    }

    void Draw(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Theme.Bg);
        var box = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var shape = Theme.Round(box, 14))
        {
            g.SetClip(shape);
            g.DrawImage(Back(), 0, 0, Width, Height);
            g.ResetClip();
            float ph = Height - 28,
                pw = ph * Library.CoverW / Library.CoverH;
            var pic = new RectangleF(14, 14, pw, ph);
            using (var p = Theme.Round(pic, 9))
            {
                g.SetClip(p);
                if (Game.Cover != null)
                    g.DrawImage(Game.Cover, pic);
                else
                {
                    using (var b = new LinearGradientBrush(pic, Theme.StoreColor(Game.Store), Theme.Panel, 90f))
                        g.FillRectangle(b, pic);
                    if (Game.Logo != null)
                        g.DrawImage(Game.Logo, pic.X + 14, pic.Y + pic.Height / 2 - (pic.Width - 28) / 2, pic.Width - 28, pic.Width - 28);
                    else
                        using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(Game.Name.Substring(0, 1).ToUpper(), Theme.Font(24, FontStyle.Bold), Brushes.White, pic, mid);
                }
                g.ResetClip();
            }
            float x = pic.Right + 18,
                w = Width - x - 16;
            using (var line = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                using (var b = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
                    g.DrawString(Lang.T("JUMP BACK IN"), Theme.Font(8, FontStyle.Bold), b, new RectangleF(x, 18, w, 16), line);
                g.DrawString(Game.Name, Theme.Font(15, FontStyle.Bold), Brushes.White, new RectangleF(x - 2, 36, w, 30), line);
                var when = Game.LastPlayed.HasValue ? PlayHistory.Relative(Game.LastPlayed.Value) : "";
                if (Game.MinutesPlayed >= 1)
                    when += (when != "" ? "   \u00B7   " : "") + PlayHistory.Duration(Game.MinutesPlayed) + " in all";
                when = Lang.T(when);
                using (var b = new SolidBrush(Color.FromArgb(215, 222, 235)))
                    g.DrawString(when, Theme.Font(9.5f), b, new RectangleF(x, 68, w, 20), line);
            }
            bool on = PlayTracker.Current == Game || PlayTracker.Pending == Game;
            var text = on ? (PlayTracker.Detected && PlayTracker.Pending != Game ? "Close" : "Stop") : "Play";
            text = Lang.T(text);
            var btn = new RectangleF(x, Height - 56, 116, 38);
            using (var p = Theme.Round(btn, 9))
            using (
                var b = new SolidBrush(
                    on ? Color.FromArgb(215, 50, 62)
                    : hover ? Theme.Hover(Theme.Accent)
                    : Theme.Accent
                )
            )
                g.FillPath(b, p);
            float tw = g.MeasureString(text, Theme.Font(11, FontStyle.Bold)).Width,
                bx = btn.X + (btn.Width - tw - 18) / 2;
            if (on)
                g.FillRectangle(Brushes.White, bx + 1, btn.Y + 14, 11, 11);
            else
                g.FillPolygon(
                    Brushes.White,
                    new[] { new PointF(bx + 1, btn.Y + 12), new PointF(bx + 1, btn.Y + 26), new PointF(bx + 13, btn.Y + 19) }
                );
            g.DrawString(text, Theme.Font(11, FontStyle.Bold), Brushes.White, bx + 17, btn.Y + 9);
            using (var pen = new Pen(hover ? Theme.Accent : Theme.Line, hover ? 2.5f : 1))
                g.DrawPath(pen, shape);
        }
    }
}
