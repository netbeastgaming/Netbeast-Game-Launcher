// Netbeast - which parts of Netbeast you see. The welcome window asks once; Settings, Plugins changes it later.
// Hiding a part takes its button or menu entry away. A part you turn on somewhere else in Settings shows itself again
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

class Part
{
    public string Id,
        Icon,
        Name,
        What,
        More; // in Settings, where there's more room
    public bool Windows, // only there
        Usual; // ticked at first in the welcome window
}

static class Parts
{
    static readonly Part[] Every =
    {
        new Part
        {
            Id = "store",
            Icon = "\uD83D\uDED2",
            Name = "Store and releases",
            What = "Prices, deals and what\u2019s coming",
            Usual = true,
        },
        new Part
        {
            Id = "friends",
            Icon = "\uD83D\uDC65",
            Name = "Steam friends",
            What = "See who\u2019s online, and chat",
            Usual = true,
        },
        new Part
        {
            Id = "discord",
            Icon = "\uD83D\uDCAC",
            Name = "Discord chat",
            What = "Discord inside Netbeast",
            Usual = true,
        },
        new Part
        {
            Id = "streaming",
            Icon = "\uD83D\uDCE1",
            Name = "Streaming",
            What = "For Twitch, Kick, YouTube and more",
            More = "The Streamer mode button at the top. Click it to have your stream\u2019s category follow your games.",
        },
        new Part
        {
            Id = "spotify",
            Icon = "\uD83C\uDFB5",
            Name = "Spotify",
            What = "A music player beside your games",
            Windows = true,
        },
        new Part
        {
            Id = "voice",
            Icon = "\uD83C\uDFA4",
            Name = "Voice commands",
            What = "Open and close games by voice",
            More = "The microphone button at the top. Click it to open and close games by voice.",
            Windows = true,
        },
        new Part
        {
            Id = "xboxmic",
            Icon = "\uD83C\uDF09",
            Name = "Xbox bridge",
            What = "Use this PC\u2019s microphone on your Xbox",
            Windows = true,
        },
    };

    public static Part[] All
    {
        get { return Every.Where(p => !p.Windows || !Program.Linux).ToArray(); }
    }

    // Turned on elsewhere in Settings: then it's there, whatever was picked here
    static bool InUse(string id)
    {
        return id == "streaming" ? Settings.StreamerMode
            : id == "voice" ? Settings.VoiceCommands
            : id == "spotify" ? Settings.MiniPlayer || Settings.PlayerOpen
            : id == "friends" && Settings.FriendsOpen;
    }

    public static bool Shown(string id)
    {
        return !Settings.HiddenParts.Contains(id) || InUse(id);
    }

    public static void Set(string id, bool on)
    {
        if (on)
        {
            Settings.HiddenParts.Remove(id);
            return;
        }
        Settings.HiddenParts.Add(id);
        // nothing keeps running without its button
        if (id == "streaming" && Settings.StreamerMode)
            StreamerMode.Turn(false);
        else if (id == "voice")
            Settings.VoiceCommands = false;
        else if (id == "spotify")
            Settings.MiniPlayer = Settings.PlayerOpen = false;
        else if (id == "friends")
            Settings.FriendsOpen = false;
    }

    // To see whether anything changed
    public static string State()
    {
        return string.Join(",", All.Where(p => Shown(p.Id)).Select(p => p.Id));
    }
}

// One choice in the welcome window: click it to tick it
class PartTile : Control
{
    public readonly Part Part;
    bool on,
        over;

    public bool On
    {
        get { return on; }
        set
        {
            on = value;
            Invalidate();
        }
    }

    public PartTile(Part p)
    {
        Part = p;
        on = p.Usual;
        Size = new Size(250, 62);
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.CheckButton;
        AccessibleName = Lang.T(p.Name);
        SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
    }

    protected override void OnClick(EventArgs e)
    {
        Focus();
        On = !on;
        base.OnClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
            On = !on;
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        over = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        over = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Bg);
        using (var shape = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 9))
        {
            using (var b = new SolidBrush(over ? Theme.PanelHi : Theme.Panel))
                g.FillPath(b, shape);
            using (
                var pen = new Pen(
                    on ? Theme.Accent
                        : Focused ? Theme.Dim
                        : Theme.Line,
                    on ? 2 : 1
                )
            )
                g.DrawPath(pen, shape);
        }
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(
            g,
            Part.Icon,
            Theme.Font(15),
            new Rectangle(8, 0, 36, Height),
            Color.White,
            flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
        );
        TextRenderer.DrawText(
            g,
            Lang.T(Part.Name),
            Theme.Font(10, FontStyle.Bold),
            new Rectangle(50, 12, Width - 84, 20),
            Color.White,
            flags
        );
        TextRenderer.DrawText(g, Lang.T(Part.What), Theme.Font(8.5f), new Rectangle(50, 33, Width - 58, 18), Theme.Dim, flags);
        var tick = new RectangleF(Width - 29, 11, 18, 18);
        if (on)
        {
            using (var b = new SolidBrush(Theme.Accent))
                g.FillEllipse(b, tick);
            using (var pen = new Pen(Color.White, 2))
                g.DrawLines(
                    pen,
                    new[] { new PointF(tick.X + 5, tick.Y + 9), new PointF(tick.X + 8, tick.Y + 12), new PointF(tick.X + 13, tick.Y + 6) }
                );
        }
        else
            using (var pen = new Pen(Theme.Dim, 1.4f))
                g.DrawEllipse(pen, tick);
    }
}
