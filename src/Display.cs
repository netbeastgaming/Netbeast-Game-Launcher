// Netbeast - per-game display profiles: when you launch a game that has a profile, switch the monitor to
// its preferred resolution and refresh rate, then put your desktop back the way it was when you stop playing.
// Windows: ChangeDisplaySettings. Linux: the xrandr tool on an X11 desktop (a Wayland desktop doesn't let apps switch the display).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

static class Display
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public short dmSpecVersion,
            dmDriverVersion,
            dmSize,
            dmDriverExtra;
        public int dmFields;
        public int dmPositionX,
            dmPositionY,
            dmDisplayOrientation,
            dmDisplayFixedOutput;
        public short dmColor,
            dmDuplex,
            dmYResolution,
            dmTTOption,
            dmCollate;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel,
            dmPelsWidth,
            dmPelsHeight,
            dmDisplayFlags,
            dmDisplayFrequency;
        public int dmICMMethod,
            dmICMIntent,
            dmMediaType,
            dmDitherType,
            dmReserved1,
            dmReserved2,
            dmPanningWidth,
            dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    static extern int EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    static extern int ChangeDisplaySettings(ref DEVMODE dm, int flags);

    [DllImport("user32.dll")]
    static extern int ChangeDisplaySettings(IntPtr dm, int flags);

    const int ENUM_CURRENT_SETTINGS = -1;
    const int CDS_FULLSCREEN = 0x4;
    const int DM_PELSWIDTH = 0x80000,
        DM_PELSHEIGHT = 0x100000,
        DM_DISPLAYFREQUENCY = 0x400000;
    const int DISP_CHANGE_SUCCESSFUL = 0;

    static DEVMODE savedMode; // the desktop mode we switched away from
    static bool haveSaved,
        active;

    public class Mode
    {
        public int W,
            H,
            Hz;

        public override string ToString()
        {
            return W + "x" + H + "@" + Hz;
        }

        public string Label
        {
            get { return W + " \u00D7 " + H + "  \u00B7  " + Hz + " Hz"; }
        }

        public static Mode Parse(string s)
        {
            if (string.IsNullOrEmpty(s))
                return null;
            try
            {
                var a = s.Split('x', '@');
                return new Mode
                {
                    W = int.Parse(a[0]),
                    H = int.Parse(a[1]),
                    Hz = int.Parse(a[2]),
                };
            }
            catch
            {
                return null;
            }
        }
    }

    static DEVMODE Blank()
    {
        var dm = new DEVMODE();
        dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        return dm;
    }

    // ---------- Linux: xrandr ----------
    static string output; // the screen's name for xrandr
    static Dictionary<string, string> rateOf = new Dictionary<string, string>(); // a mode -> its refresh rate as xrandr writes it
    static Mode savedLinux;
    static string savedRate;

    static bool LinuxCan
    {
        get
        {
            return !string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase);
        }
    }

    // Reads what xrandr says about the main screen (the one marked primary, else the first connected): its modes, largest and fastest
    // first, and the one it's in now. Interlaced modes are left out
    internal static List<Mode> ParseXrandr(string text, out string screen, out Mode current, Dictionary<string, string> rates)
    {
        screen = null;
        current = null;
        var list = new List<Mode>();
        var lines = (text ?? "").Split('\n');
        int at = Array.FindIndex(lines, l => l.Contains(" connected primary"));
        if (at < 0)
            at = Array.FindIndex(lines, l => l.Contains(" connected"));
        if (at < 0)
            return list;
        screen = lines[at].Split(' ')[0];
        for (int i = at + 1; i < lines.Length && lines[i].StartsWith(" "); i++)
        {
            var parts = lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var size = parts.Length > 0 ? parts[0].Split('x') : new string[0];
            int w,
                h;
            if (size.Length != 2 || !int.TryParse(size[0], out w) || !int.TryParse(size[1], out h))
                continue;
            for (int k = 1; k < parts.Length; k++)
            {
                var rate = parts[k].TrimEnd('*', '+');
                double hz;
                if (
                    !double.TryParse(
                        rate,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out hz
                    )
                    || hz <= 1
                )
                    continue;
                var m = new Mode
                {
                    W = w,
                    H = h,
                    Hz = (int)Math.Round(hz),
                };
                if (parts[k].Contains("*"))
                {
                    current = m;
                    rates["*"] = rate; // exactly the rate it's in now, to go back to
                }
                if (rates.ContainsKey(m.ToString()))
                    continue; // 59.94 and 60.00 are both "60 Hz": the first one listed stands for it
                rates[m.ToString()] = rate;
                list.Add(m);
            }
        }
        return list.OrderByDescending(m => (long)m.W * m.H).ThenByDescending(m => m.Hz).ToList();
    }

    static List<Mode> LinuxModes(out Mode current)
    {
        current = null;
        if (!LinuxCan)
            return new List<Mode>();
        var rates = new Dictionary<string, string>();
        var list = ParseXrandr(Program.Run("xrandr", "--current"), out output, out current, rates);
        rateOf = rates;
        return list;
    }

    static bool LinuxSet(Mode m, string rate = null)
    {
        if (output == null || (rate == null && !rateOf.TryGetValue(m.ToString(), out rate)))
            return false;
        return Program.Run("xrandr", "--output " + output + " --mode " + m.W + "x" + m.H + " --rate " + rate) != null;
    }

    public static Mode CurrentMode()
    {
        if (Program.Linux)
        {
            Mode now;
            LinuxModes(out now);
            return now;
        }
        var dm = Blank();
        if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) == 0)
            return null;
        return new Mode
        {
            W = dm.dmPelsWidth,
            H = dm.dmPelsHeight,
            Hz = dm.dmDisplayFrequency,
        };
    }

    // Every unique resolution+refresh the primary display supports (32-bit modes), largest/fastest first.
    public static List<Mode> Modes()
    {
        var list = new List<Mode>();
        if (Program.Linux)
        {
            Mode now;
            return LinuxModes(out now);
        }
        Program.Try(() =>
        {
            var dm = Blank();
            int i = 0;
            var seen = new HashSet<string>();
            while (EnumDisplaySettings(null, i++, ref dm) != 0)
            {
                if (dm.dmBitsPerPel < 32 || dm.dmDisplayFrequency <= 1)
                {
                    dm = Blank();
                    continue;
                }
                var m = new Mode
                {
                    W = dm.dmPelsWidth,
                    H = dm.dmPelsHeight,
                    Hz = dm.dmDisplayFrequency,
                };
                if (seen.Add(m.ToString()))
                    list.Add(m);
                dm = Blank();
            }
        });
        return list.OrderByDescending(m => (long)m.W * m.H).ThenByDescending(m => m.Hz).ToList();
    }

    static bool Set(Mode m)
    {
        var dm = Blank();
        if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) == 0)
            return false;
        dm.dmPelsWidth = m.W;
        dm.dmPelsHeight = m.H;
        dm.dmDisplayFrequency = m.Hz;
        dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;
        return ChangeDisplaySettings(ref dm, CDS_FULLSCREEN) == DISP_CHANGE_SUCCESSFUL;
    }

    public static void GameStarted(Game g)
    {
        if (!Settings.DisplayProfilesOn || active || g == null)
            return;
        var m = Mode.Parse(Settings.DisplayProfile(g));
        if (m == null)
            return;
        var cur = CurrentMode();
        if (cur != null && cur.W == m.W && cur.H == m.H && cur.Hz == m.Hz)
            return; // already in that mode
        if (Program.Linux)
        {
            string was;
            rateOf.TryGetValue("*", out was);
            if (cur != null && LinuxSet(m))
            {
                savedRate = was;
                savedLinux = cur;
                active = true;
            }
            return;
        }
        Program.Try(() =>
        {
            var dm = Blank();
            if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) != 0)
            {
                savedMode = dm;
                haveSaved = true;
            }
            if (Set(m))
                active = true;
        });
    }

    public static void GameEnded(Game g)
    {
        if (!active)
            return;
        active = false;
        if (Program.Linux)
        {
            var back = savedLinux;
            savedLinux = null;
            if (back != null)
                LinuxSet(back, savedRate);
            return;
        }
        Program.Try(() =>
        {
            if (haveSaved)
            {
                var dm = savedMode;
                dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;
                ChangeDisplaySettings(ref dm, 0);
                haveSaved = false;
            }
            else
                ChangeDisplaySettings(IntPtr.Zero, 0); // fall back to the registry default
        });
    }
}
