// Netbeast - the look shared by every window: softly rounded buttons and rows, and side-menu rows with their icons and names lined up.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

static class Soft
{
    // Rounds a control's corners by painting what's behind it over them (smooth edges, and no cut-out window region to keep up to date)
    public static void Corners(Graphics g, Control c, float radius)
    {
        if (square || c.Parent == null || c.Width < 4 || c.Height < 4)
            return;
        var was = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (var shape = Theme.Round(new RectangleF(-0.5f, -0.5f, c.Width, c.Height), radius))
            using (var outside = new GraphicsPath(FillMode.Alternate))
            using (var back = new SolidBrush(c.Parent.BackColor))
            {
                outside.AddRectangle(new RectangleF(-2, -2, c.Width + 4, c.Height + 4));
                outside.AddPath(shape, false);
                g.FillPath(back, outside);
            }
        }
        catch (Exception)
        {
            square = true; // an older drawing library on Linux (Ubuntu 22.04's) can't fill this shape: square corners there, not a crash
        }
        g.SmoothingMode = was;
    }

    static bool square;
}

class SoftButton : Button
{
    bool menu,
        painting;

    // A side-menu row. Its text is "icon  name" or "icon  name  extra": the icon gets its own column and the extra (a count, an arrow) goes to the right edge
    public bool Menu
    {
        get { return menu; }
        set
        {
            menu = value;
            Invalidate();
        }
    }
    public override string Text
    {
        get { return painting ? "" : base.Text; }
        set { base.Text = value; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        painting = menu;
        try
        {
            base.OnPaint(e);
        }
        finally
        {
            painting = false;
        }
        if (menu)
            Row(e.Graphics);
        Soft.Corners(e.Graphics, this, Math.Min(8, Height / 4f));
    }

    void Row(Graphics g)
    {
        var p = base.Text.Split(new[] { "  " }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length == 0)
            return;
        int x = Padding.Left;
        var color = Enabled ? ForeColor : Theme.Dim;
        const TextFormatFlags line =
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        if (p.Length > 1)
        {
            TextRenderer.DrawText(
                g,
                p[0].Trim(),
                Font,
                new Rectangle(x - 2, 0, 24, Height),
                color,
                line | TextFormatFlags.HorizontalCenter
            );
            x += 30;
        }
        int right = Width - 10;
        if (p.Length > 2)
        {
            var extra = p[p.Length - 1].Trim().Trim('(', ')');
            int w = TextRenderer.MeasureText(g, extra, Font, Size.Empty, line).Width;
            TextRenderer.DrawText(g, extra, Font, new Rectangle(right - w, 0, w + 2, Height), Theme.Dim, line);
            right -= w + 8;
        }
        TextRenderer.DrawText(
            g,
            (p.Length > 1 ? p[1] : p[0]).Trim(),
            Font,
            new Rectangle(x, 0, Math.Max(10, right - x), Height),
            color,
            line | TextFormatFlags.EndEllipsis
        );
    }
}

// A row or box with rounded corners
class Card : Panel
{
    public Card()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Soft.Corners(e.Graphics, this, Math.Min(10, Height / 4f));
    }
}
