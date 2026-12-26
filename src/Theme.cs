// Netbeast - colors, fonts and the shared look of buttons
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

static class Theme
{
    public static Color Bg = Color.FromArgb(13, 14, 20);
    public static Color Panel = Color.FromArgb(22, 24, 33);
    public static Color PanelHi = Color.FromArgb(34, 37, 51);
    public static Color Line = Color.FromArgb(44, 47, 63);
    public static Color Accent = Color.FromArgb(112, 92, 255);
    public static Color Cyan = Color.FromArgb(0, 214, 255);
    public static readonly Color Gold = Color.FromArgb(255, 196, 40);
    public static readonly Color Dim = Color.FromArgb(140, 146, 168);

    static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

    public static Font Font(float size, FontStyle style = FontStyle.Regular)
    {
        var key = size + "/" + style;
        Font f;
        lock (fonts)
            if (!fonts.TryGetValue(key, out f))
                fonts[key] = f = new Font("Segoe UI", size, style);
        return f;
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color StoreColor(string store)
    {
        switch (store)
        {
            case "Steam":
                return Color.FromArgb(28, 88, 150);
            case "Epic":
                return Color.FromArgb(70, 72, 86);
            case "Rockstar":
                return Color.FromArgb(196, 130, 16);
            case "GOG":
                return Color.FromArgb(120, 40, 160);
            case "Ubisoft":
                return Color.FromArgb(40, 70, 190);
            case "EA":
                return Color.FromArgb(200, 45, 60);
            case "Battle.net":
                return Color.FromArgb(0, 135, 215);
            case "Amazon":
                return Color.FromArgb(0, 168, 225);
            case "Xbox":
                return Color.FromArgb(16, 124, 16);
            case "itch.io":
                return Color.FromArgb(250, 90, 95);
            case "Riot Games":
                return Color.FromArgb(208, 40, 46);
            case "HoYoPlay":
                return Color.FromArgb(72, 104, 208);
            case "Minecraft":
                return Color.FromArgb(70, 140, 60);
            case "Roblox":
                return Color.FromArgb(88, 94, 108);
            case "Meta Quest":
                return Color.FromArgb(0, 110, 220);
            case "Humble":
                return Color.FromArgb(190, 58, 46);
            case "Game Jolt":
                return Color.FromArgb(44, 140, 80);
            case "IndieGala":
                return Color.FromArgb(180, 46, 90);
            case "Google Play":
                return Color.FromArgb(0, 135, 95);
            case "STOVE":
                return Color.FromArgb(236, 90, 30);
            case "Viveport":
                return Color.FromArgb(0, 140, 170);
            case "Big Fish":
                return Color.FromArgb(0, 110, 170);
            case "Legacy Games":
                return Color.FromArgb(130, 90, 50);
            case "LoadingBay":
                return Color.FromArgb(200, 60, 60);
            case "Robot Cache":
                return Color.FromArgb(90, 80, 180);
            case "Hikari Field":
                return Color.FromArgb(190, 80, 140);
            case "Emulators":
                return Color.FromArgb(0, 150, 136);
            default:
                var c = AddOns.ColorOf(store);
                return c.IsEmpty ? Accent : c;
        }
    }

    // A lighter shade of a colour, for hover highlights (so an active, coloured button brightens instead of turning grey)
    public static Color Hover(Color c)
    {
        return Color.FromArgb(c.A, c.R + (255 - c.R) * 18 / 100, c.G + (255 - c.G) * 18 / 100, c.B + (255 - c.B) * 18 / 100);
    }

    // A flat button that matches the dark theme
    // A row in the side menu: like FlatButton, with its icon and name lined up with the others
    public static Button MenuButton(string text, int width, int height)
    {
        var b = FlatButton(text, width, height);
        ((SoftButton)b).Menu = true;
        return b;
    }

    public static Button FlatButton(string text, int width, int height)
    {
        var b = new SoftButton
        {
            Text = text,
            Width = width,
            Height = height,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            BackColor = Panel,
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0),
            Font = Font(10),
        };
        b.FlatAppearance.BorderSize = 0;
        // hover brightens the button's current colour rather than forcing grey, so active (coloured) icons keep their colour on hover
        b.FlatAppearance.MouseOverBackColor = Hover(b.BackColor);
        b.MouseEnter += delegate
        {
            b.FlatAppearance.MouseOverBackColor = Hover(b.BackColor);
            b.Invalidate();
        };
        b.FlatAppearance.MouseDownBackColor = Accent;
        return b;
    }

    public static void Placeholder(TextBox box, string text)
    {
        box.HandleCreated += delegate
        {
            Program.Try(() => Native.SendMessage(box.Handle, 0x1501, (IntPtr)1, Lang.T(text)));
        };
    }
}
