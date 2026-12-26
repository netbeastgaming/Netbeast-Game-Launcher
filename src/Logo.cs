// Netbeast - the name, version and clock at the top of the side menu, and a game's FPS
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// "> Game   60 FPS": a long name is cut short, the number always fits
class FpsLine : Control
{
    string game = "",
        value = "";

    public FpsLine()
    {
        SetStyle(
            ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor,
            true
        );
    }

    public void Say(string g, string v)
    {
        if (g == game && v == value)
        {
            Invalidate();
            return;
        }
        game = g;
        value = v;
        Text = g + " " + v;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent != null ? Parent.BackColor : BackColor);
        const TextFormatFlags f =
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        int w = TextRenderer.MeasureText(e.Graphics, value, Font, Size.Empty, f).Width,
            left = 20,
            room = Width - left - 8 - w - 10;
        if (room < 0)
            room = 0;
        var name = "\u25B6 " + game;
        int n = Math.Min(room, TextRenderer.MeasureText(e.Graphics, name, Font, Size.Empty, f).Width);
        TextRenderer.DrawText(e.Graphics, name, Font, new Rectangle(left, 0, n, Height), ForeColor, f | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(e.Graphics, value, Font, new Rectangle(left + n + 10, 0, w + 4, Height), ForeColor, f);
    }
}

class Logo : Control
{
    readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };
    string shown = "";

    public Logo()
    {
        Size = new Size(200, 66);
        DoubleBuffered = true;
        clock.Tick += delegate
        {
            if (Now() != shown)
                Invalidate();
        };
        clock.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            clock.Dispose();
        base.Dispose(disposing);
    }

    // Date and time in the format set in Windows (or the system on Linux)
    static string Now()
    {
        var t = DateTime.Now;
        return t.ToString("ddd") + " " + t.ToShortDateString() + "  \u00B7  " + t.ToShortTimeString();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Panel);
            var badge = new RectangleF(-2, 1, 40, 40);
            if (!AppLogo.Draw(g, badge))
            {
                using (var p = Theme.Round(badge, 9))
                using (var b = new LinearGradientBrush(badge, Theme.Accent, Color.FromArgb(160, 80, 255), 45f))
                    g.FillPath(b, p);
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(
                        "N",
                        Theme.Font(17, FontStyle.Bold),
                        Brushes.White,
                        new RectangleF(badge.X, badge.Y + 1, badge.Width, badge.Height),
                        mid
                    );
            }
            var tf = Theme.Font(10.5f, FontStyle.Bold);
            g.DrawString("NETBEAST GAMING", tf, Brushes.White, 44, 0);
            g.DrawString("LAUNCHER", tf, Brushes.White, 44, 15);
            using (var dim = new SolidBrush(Theme.Dim))
                g.DrawString("Version " + Program.Version, Theme.Font(8.5f), dim, 46, 32);
            shown = Now();
            using (var b = new SolidBrush(Color.FromArgb(205, 212, 228)))
                g.DrawString(shown, Theme.Font(8.5f, FontStyle.Bold), b, 1, 47);
        }
        catch { }
    }
}
