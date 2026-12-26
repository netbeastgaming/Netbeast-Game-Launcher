// Netbeast - the links to the developer's channels in Settings, About
using System;
using System.Drawing;
using System.Windows.Forms;

// A clickable card with a drawn "live stream" icon
class StreamLink : Control
{
    readonly string title,
        subtitle,
        url;
    readonly bool chat; // chat-bubble icon instead of the live-stream icon
    bool hover;

    public StreamLink(string title, string subtitle, string url, bool chatIcon)
    {
        this.title = title;
        this.subtitle = subtitle;
        this.url = url;
        chat = chatIcon;
        Size = new Size(452, 52);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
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

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (chat)
            DiscordChat.OpenLink(url);
        else
            Program.Try(() => Program.Open(url));
    }

    // The channel icons (both drawn here, not anyone's logo): a 40x40 tile at (8, 6)
    public static void DrawIcon(Graphics g, bool chat)
    {
        var tile = new RectangleF(8, 6, 40, 40);
        var real = chat ? StoreIcons.Discord() : null;
        if (real != null)
            StoreIcons.DrawDiscord(g, real, tile);
        else if (chat)
        {
            // icon: indigo tile with a chat bubble and three dots
            using (var p = Theme.Round(tile, 9))
            using (
                var b = new System.Drawing.Drawing2D.LinearGradientBrush(
                    tile,
                    Color.FromArgb(105, 120, 255),
                    Color.FromArgb(70, 80, 220),
                    45f
                )
            )
                g.FillPath(b, p);
            using (var bubble = Theme.Round(new RectangleF(15, 14, 26, 19), 7))
                g.FillPath(Brushes.White, bubble);
            g.FillPolygon(Brushes.White, new[] { new PointF(19, 31), new PointF(18, 38), new PointF(25, 32) });
            using (var dot = new SolidBrush(Color.FromArgb(80, 92, 230)))
                for (int i = 0; i < 3; i++)
                    g.FillEllipse(dot, 20 + i * 6, 21.5f, 4, 4);
        }
        else
        {
            // icon: purple tile with a small screen, a play button and a red "live" dot
            using (var p = Theme.Round(tile, 9))
            using (
                var b = new System.Drawing.Drawing2D.LinearGradientBrush(
                    tile,
                    Color.FromArgb(150, 80, 255),
                    Color.FromArgb(100, 60, 230),
                    45f
                )
            )
                g.FillPath(b, p);
            var screen = new RectangleF(16, 15, 24, 17);
            using (var p = Theme.Round(screen, 3))
            using (var pen = new Pen(Color.White, 2))
                g.DrawPath(pen, p);
            g.DrawLine(Pens.White, 23, 35, 33, 35);
            g.FillPolygon(Brushes.White, new[] { new PointF(25.5f, 19), new PointF(25.5f, 28), new PointF(32.5f, 23.5f) });
            using (var red = new SolidBrush(Color.FromArgb(255, 70, 80)))
                g.FillEllipse(red, 37, 9, 8, 8);
            using (var ring = new Pen(Color.FromArgb(28, 30, 41), 1.5f))
                g.DrawEllipse(ring, 37, 9, 8, 8);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Theme.Panel);
            var box = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var p = Theme.Round(box, 10))
            {
                using (var b = new SolidBrush(hover ? Theme.PanelHi : Color.FromArgb(28, 30, 41)))
                    g.FillPath(b, p);
                using (var pen = new Pen(hover ? Theme.Accent : Theme.Line))
                    g.DrawPath(pen, p);
            }
            DrawIcon(g, chat);

            g.DrawString(title, Theme.Font(11, FontStyle.Bold), Brushes.White, 58, 7);
            using (var dim = new SolidBrush(Theme.Dim))
                g.DrawString(subtitle, Theme.Font(8.5f), dim, 59, 28);
            using (var b = new SolidBrush(hover ? Color.White : Theme.Dim))
            using (var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                g.DrawString("Open \u2197", Theme.Font(9, FontStyle.Bold), b, new RectangleF(0, 0, Width - 14, Height), right);
        }
        catch { }
    }
}
