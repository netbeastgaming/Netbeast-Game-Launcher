// Netbeast - a small always-on-top overlay that shows CPU/GPU temp & load and FPS over a running game.
// It is click-through (never steals input or focus) and shows ONLY while the game is the foreground window.
// It draws over borderless/windowed games; it can't draw over a game in exclusive full-screen (Windows limitation).
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Overlay
{
    static OverlayForm form;

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    // True only when the window in front is a process that's drawing frames right now (the game) - not Netbeast,
    // the desktop, or another app. This is what keeps the overlay in the game and nowhere else.
    static bool GameInForeground()
    {
        try
        {
            int pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            if (pid == 0 || pid == Process.GetCurrentProcess().Id)
                return false;
            int f;
            return Sensor.Fps().TryGetValue(pid, out f) && f > 0;
        }
        catch
        {
            return false;
        }
    }

    // Called from the UI thread as readings update. Shows only while a game is running AND in the foreground.
    public static void Update(bool gameOn, int fps, int cpuTemp, int cpu, int gpu, int gpuTemp)
    {
        if (Program.Linux)
            return;
        if (!Settings.Overlay || !gameOn || !GameInForeground())
        {
            Hide();
            return;
        }
        Program.Try(() =>
        {
            if (form == null || form.IsDisposed)
                form = new OverlayForm();
            form.Set(fps, cpuTemp, cpu, gpu, gpuTemp);
            form.Place();
            if (!form.Visible)
                form.ShowNoActivate();
        });
    }

    public static void Hide()
    {
        if (form != null && !form.IsDisposed && form.Visible)
            Program.Try(() => form.Hide());
    }

    // Flash the overlay with sample values for a few seconds, so you can see it works and where it appears.
    public static void Preview()
    {
        if (Program.Linux || !Settings.Overlay)
            return;
        Program.Try(() =>
        {
            if (form == null || form.IsDisposed)
                form = new OverlayForm();
            form.Set(120, 55, 12, 99, 58);
            var scr = Screen.PrimaryScreen.Bounds; // dead-center, so it's impossible to miss
            form.Location = new Point(scr.Left + (scr.Width - form.Width) / 2, scr.Top + (scr.Height - form.Height) / 2);
            if (!form.Visible)
                form.ShowNoActivate();
            else
            {
                form.TopMost = false;
                form.TopMost = true;
            }
            var t = new System.Windows.Forms.Timer { Interval = 5000 };
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                if (PlayTracker.Current == null)
                    Hide();
            }; // keep it up if a game is actually running
            t.Start();
        });
    }

    public static void Close()
    {
        if (form != null && !form.IsDisposed)
            Program.Try(() =>
            {
                form.Hide();
                form.Dispose();
            });
        form = null;
    }
}

class OverlayForm : Form
{
    // A plain top-most, click-through, no-activate tool window (no WS_EX_LAYERED - that can render invisible).
    const int WS_EX_TRANSPARENT = 0x20,
        WS_EX_TOOLWINDOW = 0x80,
        WS_EX_NOACTIVATE = 0x08000000,
        WS_EX_TOPMOST = 0x8;

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    int fps = -1,
        cpuTemp = -1,
        cpu = -1,
        gpu = -1,
        gpuTemp = -1;

    public OverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(18, 18, 24);
        Size = new Size(184, Program.Store && !Sensor.Offered ? 66 : 120);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
            return cp;
        }
    }

    public void ShowNoActivate()
    {
        if (!Visible)
            Visible = true;
        TopMost = false;
        TopMost = true;
    }

    public void Set(int newFps, int newCpuTemp, int newCpu, int newGpu, int newGpuTemp)
    {
        if (newFps == fps && newCpuTemp == cpuTemp && newCpu == cpu && newGpu == gpu && newGpuTemp == gpuTemp)
            return;
        fps = newFps;
        cpuTemp = newCpuTemp;
        cpu = newCpu;
        gpu = newGpu;
        gpuTemp = newGpuTemp;
        if (IsHandleCreated)
            Invalidate();
    }

    // Put it in a corner of the screen the game is on (the screen under the foreground window).
    public void Place()
    {
        var scr = Screen.FromHandle(GetForegroundWindow()) ?? Screen.PrimaryScreen;
        var a = scr.Bounds;
        int m = 16;
        int x,
            y;
        switch (Settings.OverlayCorner)
        {
            case 1:
                x = a.Right - Width - m;
                y = a.Top + m;
                break; // top-right
            case 2:
                x = a.Left + m;
                y = a.Bottom - Height - m;
                break; // bottom-left
            case 3:
                x = a.Right - Width - m;
                y = a.Bottom - Height - m;
                break; // bottom-right
            default:
                x = a.Left + m;
                y = a.Top + m;
                break; // top-left
        }
        if (Location.X != x || Location.Y != y)
            Location = new Point(x, y);
        if (TopMost)
        {
            TopMost = false;
            TopMost = true;
        } // keep above the game
    }

    static new Color Load(int v)
    {
        return v >= 90 ? Color.FromArgb(255, 105, 105)
            : v >= 70 ? Color.FromArgb(240, 200, 90)
            : Color.White;
    }

    static Color Temp(int t)
    {
        return t >= 85 ? Color.FromArgb(255, 105, 105)
            : t >= 70 ? Color.FromArgb(240, 200, 90)
            : Color.White;
    }

    static Color FpsColor(int f)
    {
        return f >= 60 ? Color.FromArgb(80, 230, 150)
            : f >= 30 ? Color.FromArgb(240, 200, 90)
            : Color.FromArgb(255, 105, 105);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(BackColor);
        using (var accent = new Pen(Color.FromArgb(70, 70, 90), 1))
            g.DrawRectangle(accent, 0, 0, Width - 1, Height - 1);

        using (var label = new Font("Segoe UI", 8.5f, FontStyle.Bold))
        using (var value = new Font("Segoe UI", 11.5f, FontStyle.Bold))
        using (var dim = new SolidBrush(Color.FromArgb(150, 160, 175)))
        {
            int x = 12,
                y = 9,
                row = 25;
            // CPU: temperature and load
            g.DrawString("CPU", label, dim, x, y + 2);
            if (cpuTemp >= 0)
                using (var b = new SolidBrush(Temp(cpuTemp)))
                    g.DrawString(cpuTemp + "\u00B0", value, b, x + 44, y - 1);
            if (cpu >= 0)
                using (var b = new SolidBrush(Load(cpu)))
                    g.DrawString(cpu + "%", value, b, x + 110, y - 1);
            y += row;
            // GPU: temperature and load
            g.DrawString("GPU", label, dim, x, y + 2);
            if (gpuTemp >= 0)
                using (var b = new SolidBrush(Temp(gpuTemp)))
                    g.DrawString(gpuTemp + "\u00B0", value, b, x + 44, y - 1);
            if (gpu >= 0)
                using (var b = new SolidBrush(Load(gpu)))
                    g.DrawString(gpu + "%", value, b, x + 110, y - 1);
            y += row;
            if (Program.Store && !Sensor.Offered)
                return; // no game FPS in the Store edition without its Sensor Helper add-on
            // FPS
            g.DrawString("FPS", label, dim, x, y + 2);
            if (fps >= 0)
                using (var b = new SolidBrush(FpsColor(fps)))
                    g.DrawString(fps.ToString(), value, b, x + 44, y - 1);
            y += row;
            // Frame time (ms) - the time each frame takes; derived from FPS
            g.DrawString("FRAME", label, dim, x, y + 2);
            if (fps > 0)
                using (var b = new SolidBrush(Color.White))
                    g.DrawString((1000.0 / fps).ToString("0.0") + " ms", value, b, x + 54, y - 1);
        }
    }
}
