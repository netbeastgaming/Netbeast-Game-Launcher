// Netbeast - which screen to open on, and remembering where the window was
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

static class Displays
{
    public const string Main = "main",
        Last = "last";

    public static Screen Target()
    {
        var m = Settings.Monitor;
        if (m == Last)
        {
            bool max;
            var b = LastBounds(out max);
            if (!b.IsEmpty)
                return Screen.FromRectangle(b);
        }
        else if (!string.IsNullOrEmpty(m) && m != Main)
            foreach (var s in Screen.AllScreens)
                if (s.DeviceName == m)
                    return s;
        return Screen.PrimaryScreen;
    }

    // The saved window position, if it's still on a connected screen
    public static Rectangle LastBounds(out bool maximized)
    {
        maximized = false;
        var p = (Settings.LastBounds ?? "").Split(',');
        int x,
            y,
            w,
            h;
        if (
            p.Length < 4
            || !int.TryParse(p[0], out x)
            || !int.TryParse(p[1], out y)
            || !int.TryParse(p[2], out w)
            || !int.TryParse(p[3], out h)
        )
            return Rectangle.Empty;
        maximized = p.Length > 4 && p[4] == "1";
        var r = new Rectangle(x, y, w, h);
        return Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(r)) ? r : Rectangle.Empty;
    }

    public static void Remember(Form f)
    {
        var r = f.WindowState == FormWindowState.Normal ? f.Bounds : f.RestoreBounds;
        Settings.LastBounds =
            r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (f.WindowState == FormWindowState.Maximized ? "1" : "0");
        Settings.Save();
    }

    // Puts a window on the chosen screen
    public static void Place(Form f)
    {
        if (Settings.Monitor == Last)
        {
            bool max;
            var b = LastBounds(out max);
            if (!b.IsEmpty)
            {
                f.WindowState = FormWindowState.Normal;
                f.Bounds = b;
                if (max)
                    f.WindowState = FormWindowState.Maximized;
                return;
            }
        }
        var area = Target().WorkingArea;
        bool wasMax = f.WindowState == FormWindowState.Maximized;
        if (wasMax)
            f.WindowState = FormWindowState.Normal;
        int w = Math.Min(f.Width, area.Width - 20),
            h = Math.Min(f.Height, area.Height - 20);
        f.Bounds = new Rectangle(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
        if (wasMax)
            f.WindowState = FormWindowState.Maximized;
    }

    // Centres a fixed-size window (the intro) on the chosen screen
    public static Point CenterFor(Size size)
    {
        var b = Target().Bounds;
        return new Point(b.X + (b.Width - size.Width) / 2, b.Y + (b.Height - size.Height) / 2);
    }

    public static string Describe(Screen s, int index)
    {
        return "Display " + (index + 1) + "  \u2014  " + s.Bounds.Width + " \u00D7 " + s.Bounds.Height + (s.Primary ? "  (main)" : "");
    }
}
