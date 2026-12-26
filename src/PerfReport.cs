// Netbeast - a performance report for each game you play: frame rate, temperatures and load, noted once a second while the game is in front.
// Saved in perf.txt on this PC, shown when the game closes and in Playtime stats.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class PlaySession
{
    public DateTime When;
    public string Key,
        Name;
    public double Minutes;
    public int Fps,
        Low,
        GpuTemp,
        CpuTemp,
        Gpu,
        Cpu,
        Ram;
    public bool Steady; // -1: not known. Low: the average of the slowest 5% of seconds

    static string T(int v)
    {
        return v.ToString(CultureInfo.InvariantCulture);
    }

    public string Save()
    {
        return string.Join(
            "\t",
            new[]
            {
                When.Ticks.ToString(CultureInfo.InvariantCulture),
                Key,
                (Name ?? "").Replace('\t', ' '),
                Minutes.ToString("0.#", CultureInfo.InvariantCulture),
                T(Fps),
                T(Low),
                T(GpuTemp),
                T(CpuTemp),
                T(Gpu),
                T(Cpu),
                T(Ram),
                Steady ? "1" : "0",
            }
        );
    }

    public static PlaySession Read(string l)
    {
        var p = l.Split('\t');
        if (p.Length < 12)
            return null;
        try
        {
            Func<int, int> n = i => int.Parse(p[i], CultureInfo.InvariantCulture);
            return new PlaySession
            {
                When = new DateTime(long.Parse(p[0], CultureInfo.InvariantCulture)),
                Key = p[1],
                Name = p[2],
                Minutes = double.Parse(p[3], CultureInfo.InvariantCulture),
                Fps = n(4),
                Low = n(5),
                GpuTemp = n(6),
                CpuTemp = n(7),
                Gpu = n(8),
                Cpu = n(9),
                Ram = n(10),
                Steady = p[11] == "1",
            };
        }
        catch
        {
            return null;
        }
    }

    public string Line
    {
        get { return Fps + " FPS average  \u00B7  " + Low + " at its slowest"; }
    }
    public string Heat
    {
        get
        {
            return string.Join(
                "  \u00B7  ",
                new[]
                {
                    GpuTemp > 0 ? "Graphics card up to " + GpuTemp + " \u00B0C" : null,
                    CpuTemp > 0 ? "processor up to " + CpuTemp + " \u00B0C" : null,
                }
                    .Where(s => s != null)
                    .ToArray()
            );
        }
    }

    // What held the frame rate back, as far as the numbers can tell
    public string Hint
    {
        get
        {
            if (Gpu >= 92)
                return "Your graphics card was working flat out: lower graphics settings would give more FPS.";
            if (Steady)
                return "It held about " + Fps + " FPS the whole time, so an FPS limit is probably on.";
            if (Gpu >= 0 && Gpu < 75)
                return "Your graphics card had room to spare: the processor or the game itself held it back.";
            return "";
        }
    }
}

static class PerfReport
{
    static readonly string file = Path.Combine(Program.DataDir, "perf.txt");
    static readonly object gate = new object();
    static List<PlaySession> all;
    static Game game;
    static DateTime began;
    static int fpsAt;
    static readonly List<int> fps = new List<int>(),
        gpu = new List<int>(),
        cpu = new List<int>(),
        ram = new List<int>();
    static int gpuTemp,
        cpuTemp;
    public static event Action<PlaySession, double> Finished; // the session, and your usual FPS in this game before it (-1: none yet)

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    static void Load()
    {
        if (all != null)
            return;
        all = new List<PlaySession>();
        Program.Try(() =>
        {
            if (File.Exists(file))
                all.AddRange(File.ReadAllLines(file).Select(PlaySession.Read).Where(s => s != null));
        });
    }

    public static List<PlaySession> Sessions
    {
        get
        {
            lock (gate)
            {
                Load();
                return all.OrderByDescending(s => s.When).ToList();
            }
        }
    }

    // Your usual FPS in a game: the average of up to 5 sessions before this one
    public static double Usual(PlaySession s)
    {
        lock (gate)
        {
            Load();
            var b = all.Where(o => o.Key == s.Key && o.When < s.When && o.Fps > 0).OrderByDescending(o => o.When).Take(5).ToList();
            return b.Count == 0 ? -1 : b.Average(o => o.Fps);
        }
    }

    public static void Begin(Game g)
    {
        lock (gate)
        {
            game = g;
            began = DateTime.UtcNow;
            fps.Clear();
            gpu.Clear();
            cpu.Clear();
            ram.Clear();
            gpuTemp = cpuTemp = -1;
        }
    }

    static bool InFront()
    { // alt-tabbed out, games slow themselves down on purpose
        if (Program.Linux)
            return true;
        try
        {
            int pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            using (var p = System.Diagnostics.Process.GetProcessById(pid))
            {
                var n = p.ProcessName.ToLowerInvariant();
                return PlayTracker.GameNames.Contains(n) || PlayTracker.GameNames.Contains(n + ".exe");
            }
        }
        catch
        {
            return true;
        } // can't tell: counted
    }

    // The first 45 seconds are left out: starting up and loading isn't how it plays
    static bool Counting(Game g)
    {
        return game != null && g != null && (g == game || g.Key == game.Key) && (DateTime.UtcNow - began).TotalSeconds > 45;
    }

    public static void AddFps(Game g, int f)
    {
        if (f <= 0 || Environment.TickCount - fpsAt < 950)
            return;
        lock (gate)
            if (!Counting(g))
                return;
        if (!InFront())
            return;
        lock (gate)
        {
            if (!Counting(g))
                return;
            fpsAt = Environment.TickCount;
            if (fps.Count < 60000)
                fps.Add(f);
        }
    }

    public static void Add(Snapshot s)
    {
        lock (gate)
        {
            if (s == null || !Counting(game))
                return;
            if (s.Gpu >= 0)
                gpu.Add(s.Gpu);
            if (s.Cpu >= 0)
                cpu.Add(s.Cpu);
            if (s.Ram >= 0)
                ram.Add(s.Ram);
            gpuTemp = Math.Max(gpuTemp, s.GpuTemp);
            cpuTemp = Math.Max(cpuTemp, s.CpuTemp);
        }
    }

    static int Mean(List<int> l)
    {
        return l.Count == 0 ? -1 : (int)Math.Round(l.Average());
    }

    internal static PlaySession Sum(Game g, List<int> f, double minutes)
    {
        var o = f.OrderBy(x => x).ToList();
        int slow = Math.Max(1, o.Count / 20);
        return new PlaySession
        {
            When = DateTime.Now,
            Key = g.Key,
            Name = g.Name,
            Minutes = minutes,
            Fps = Mean(f),
            Low = (int)Math.Round(o.Take(slow).Average()),
            GpuTemp = gpuTemp,
            CpuTemp = cpuTemp,
            Gpu = Mean(gpu),
            Cpu = Mean(cpu),
            Ram = Mean(ram),
            Steady = o[o.Count * 9 / 10] - o[o.Count / 10] <= Math.Max(2, o[o.Count / 2] / 40),
        };
    }

    // The game closed. Kept from 3 minutes of play up
    public static void End(Game g, TimeSpan played)
    {
        PlaySession s;
        double usual;
        lock (gate)
        {
            if (game == null || g != game)
                return;
            game = null;
            if (fps.Count < 90 || played.TotalMinutes < 3)
                return;
            Load();
            s = Sum(g, fps, played.TotalMinutes);
            usual = Usual(s);
            all.Add(s);
            if (all.Count > 400)
                all = all.OrderByDescending(x => x.When).Take(400).ToList();
            Program.Try(() =>
            {
                Directory.CreateDirectory(Program.DataDir);
                File.WriteAllLines(file, all.OrderBy(x => x.When).Select(x => x.Save()).ToArray());
            });
        }
        var c = Finished;
        if (c != null)
            Program.Try(() => c(s, usual));
    }

    // "12 FPS more than usual", or "" when it's about the same or there's nothing to compare with
    public static string Against(PlaySession s, double usual)
    {
        if (usual <= 0)
            return "";
        int d = (int)Math.Round(s.Fps - usual);
        return Math.Abs(d) < Math.Max(3, usual * 0.04) ? "" : Math.Abs(d) + " FPS " + (d > 0 ? "more" : "less") + " than usual";
    }
}

// The report when a game closes: small, in the corner, never takes the keyboard, and goes by itself
class PerfNotice : Form
{
    static PerfNotice current;
    readonly System.Windows.Forms.Timer gone = new System.Windows.Forms.Timer { Interval = 25000 };

    public static void Show(PlaySession s, double usual, Form owner, Action more)
    {
        if (current != null && !current.IsDisposed)
            current.Close();
        current = new PerfNotice(s, usual, owner, more);
        current.Show();
    }

    PerfNotice(PlaySession s, double usual, Form owner, Action more)
    {
        Text = "Netbeast";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        BackColor = Theme.Panel;
        ForeColor = Color.White;
        Size = new Size(440, 200);
        var area = (owner != null && !owner.IsDisposed ? Screen.FromControl(owner) : Screen.PrimaryScreen).WorkingArea;
        Location = new Point(area.Right - Width - 18, area.Bottom - Height - 18);
        Action<string, int, int, Font, Color> put = (t, y, h, f, c) =>
            Controls.Add(
                new Label
                {
                    Text = t,
                    Location = new Point(16, y),
                    Size = new Size(408, h),
                    Font = f,
                    ForeColor = c,
                    UseMnemonic = false,
                    AutoEllipsis = true,
                }
            );
        put("How it ran  \u00B7  " + PlayHistory.Duration(s.Minutes), 12, 18, Theme.Font(9), Theme.Dim);
        put(s.Name, 30, 26, Theme.Font(13, FontStyle.Bold), Color.White);
        var vs = PerfReport.Against(s, usual);
        put(
            s.Line + (vs != "" ? "   (" + vs + ")" : ""),
            60,
            20,
            Theme.Font(10, FontStyle.Bold),
            vs.Contains("less") ? Color.FromArgb(255, 180, 90) : Color.FromArgb(70, 230, 140)
        );
        put(s.Heat, 82, 18, Theme.Font(9), Color.Gainsboro);
        put(s.Hint, 104, 38, Theme.Font(9), Color.Gainsboro);
        var a = Theme.FlatButton("All reports", 130, 32);
        a.Location = new Point(196, 154);
        a.BackColor = Theme.Accent;
        var b = Theme.FlatButton("Close", 90, 32);
        b.Location = new Point(334, 154);
        b.BackColor = Theme.PanelHi;
        foreach (var x in new[] { a, b })
        {
            x.TextAlign = ContentAlignment.MiddleCenter;
            x.Padding = Padding.Empty;
            x.TabStop = false;
            Controls.Add(x);
        }
        a.Click += delegate
        {
            Close();
            more();
        };
        b.Click += delegate
        {
            Close();
        };
        gone.Tick += delegate
        {
            Close();
        };
        gone.Start();
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var c = base.CreateParams;
            c.ExStyle |= 0x08000000 | 0x80 | 0x8;
            return c;
        }
    } // no-activate, tool window, topmost

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        gone.Dispose();
        if (current == this)
            current = null;
        base.OnFormClosed(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Theme.Accent))
            e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}
