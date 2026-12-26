// Netbeast - the parts of Windows and NVIDIA's driver that Netbeast calls directly
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Native
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    public static extern IntPtr Foreground();

    [DllImport("kernel32.dll")]
    public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [StructLayout(LayoutKind.Sequential)]
    public class MemoryStatus
    {
        public uint Length = 64,
            Load;
        public ulong TotalPhys,
            AvailPhys,
            TotalPageFile,
            AvailPageFile,
            TotalVirtual,
            AvailVirtual,
            AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    public static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus status);

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    // Black title bar with white text (Windows 11); dark title bar on Windows 10
    // See-through windows (Settings > Appearance): every Netbeast window passes through here
    // Windows with a web page inside stay solid: in a see-through window, web pages show but don't take clicks
    public static void ApplyOpacity(Form f)
    {
        if (f is IWebWindow)
            return;
        Program.Try(
            () =>
                f.Opacity =
                    Settings.Transparent && !(f is MainForm && Docking.Any)
                        ? Math.Max(50, Math.Min(100, Settings.OpacityLevel)) / 100.0
                        : 1.0
        );
    }

    public static void ApplyOpacityToAll()
    {
        foreach (Form f in Application.OpenForms)
            if (!(f is Intro))
                ApplyOpacity(f);
    }

    public static void BlackTitleBar(Form f)
    {
        ApplyOpacity(f);
        SlimScroll.Hook(f);
        Lang.Hook(f);
        if (Program.Linux)
            return; // the desktop draws title bars on Linux
        f.HandleCreated += delegate
        {
            Program.Try(() =>
            {
                int on = 1;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0)
                    DwmSetWindowAttribute(f.Handle, 19, ref on, 4); // dark mode
                int black = 0x000000,
                    white = 0xFFFFFF;
                DwmSetWindowAttribute(f.Handle, 35, ref black, 4); // caption colour
                DwmSetWindowAttribute(f.Handle, 36, ref white, 4); // caption text colour
            });
        };
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHDefExtractIcon(string iconFile, int index, uint flags, out IntPtr large, out IntPtr small, uint size);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);

    // The program's own icon at a large size (falls back to the small one)
    public static Bitmap BigIcon(string exe)
    {
        try
        {
            IntPtr large,
                small;
            if (SHDefExtractIcon(exe, 0, 0, out large, out small, 256 | (16 << 16)) == 0 && large != IntPtr.Zero)
            {
                try
                {
                    using (var ic = Icon.FromHandle(large))
                        return ic.ToBitmap();
                }
                finally
                {
                    DestroyIcon(large);
                    if (small != IntPtr.Zero)
                        DestroyIcon(small);
                }
            }
        }
        catch { }
        try
        {
            using (var ic = Icon.ExtractAssociatedIcon(exe))
                return ic.ToBitmap();
        }
        catch
        {
            return null;
        }
    }
}

// NVIDIA's driver library, used for GPU temperature, load and memory size
static class Nvml
{
    [StructLayout(LayoutKind.Sequential)]
    struct Util
    {
        public uint Gpu,
            Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Mem
    {
        public ulong Total,
            Free,
            Used;
    }

    [DllImport("nvml.dll")]
    static extern int nvmlInit_v2();

    [DllImport("nvml.dll")]
    static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

    [DllImport("nvml.dll")]
    static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);

    [DllImport("nvml.dll")]
    static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Util util);

    [DllImport("nvml.dll")]
    static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Mem mem);

    static IntPtr device;
    static bool tried,
        ok;
    static readonly object gate = new object();

    static bool Ready()
    {
        lock (gate)
        {
            if (!tried)
            {
                tried = true;
                try
                {
                    ok = nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out device) == 0;
                }
                catch
                {
                    ok = false;
                }
            }
            return ok;
        }
    }

    public static int Temperature()
    {
        uint t;
        try
        {
            return Ready() && nvmlDeviceGetTemperature(device, 0, out t) == 0 ? (int)t : -1;
        }
        catch
        {
            return -1;
        }
    }

    public static int Load()
    {
        Util u;
        try
        {
            return Ready() && nvmlDeviceGetUtilizationRates(device, out u) == 0 ? (int)u.Gpu : -1;
        }
        catch
        {
            return -1;
        }
    }

    public static double MemoryGB()
    {
        Mem m;
        try
        {
            return Ready() && nvmlDeviceGetMemoryInfo(device, out m) == 0 ? m.Total / 1073741824.0 : 0;
        }
        catch
        {
            return 0;
        }
    }
}
