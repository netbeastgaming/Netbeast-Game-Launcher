// Netbeast - live CPU / RAM / GPU readings and the system specs line
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class Snapshot
{
    public int Cpu = -1,
        Ram = -1,
        Gpu = -1,
        GpuTemp = -1,
        CpuTemp = -1;
    public int Fps = -1;
    public string FpsGame; // only while a library game is running
    public string PlayingNoFps; // a game is running but the FPS helper is off
}

static class SystemInfo
{
    static long lastIdle,
        lastTotal;

    // Called from one background thread at a time
    public static Snapshot Read()
    {
        if (Program.Linux)
            return ReadLinux();
        var s = new Snapshot();
        Program.Try(() =>
        {
            long idle,
                kernel,
                user;
            if (!Native.GetSystemTimes(out idle, out kernel, out user))
                return;
            long total = kernel + user,
                span = total - lastTotal;
            if (lastTotal != 0 && span > 0)
                s.Cpu = (int)Math.Max(0, Math.Min(100, 100 - 100 * (idle - lastIdle) / span));
            lastIdle = idle;
            lastTotal = total;
        });
        Program.Try(() =>
        {
            var m = new Native.MemoryStatus();
            if (Native.GlobalMemoryStatusEx(m))
                s.Ram = (int)m.Load;
        });
        s.Gpu = Nvml.Load();
        if (s.Gpu < 0)
            Program.Try(() =>
            {
                double sum = 0;
                bool any = false;
                using (
                    var q = new ManagementObjectSearcher(
                        "SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"
                    )
                )
                    foreach (ManagementObject o in q.Get())
                        if (((string)o["Name"]).EndsWith("engtype_3D"))
                        {
                            sum += Convert.ToDouble(o["UtilizationPercentage"]);
                            any = true;
                        }
                if (any)
                    s.Gpu = (int)Math.Min(100, sum);
            });
        s.GpuTemp = Nvml.Temperature();
        s.CpuTemp = Sensor.CpuTemp(); // the helper reads the CPU's own sensor, when it's turned on
        if (s.CpuTemp < 0)
            s.CpuTemp = WindowsCpuTemp();
        return s;
    }

    // ---------- Windows CPU temperature without installing anything ----------
    // Windows has no API for the CPU's own sensor, but some motherboards report their thermal
    // sensors to Windows (ACPI thermal zones). We use one when it gives a believable reading.
    static int winSource = -1; // -1 not decided yet, 0 none found, 1 ACPI (WMI), 2 thermal zone counters
    static int nextLook;
    static readonly List<double> recent = new List<double>();

    static bool Believable(double c)
    {
        return c >= 15 && c <= 110 && Math.Abs(c - 27.85) > 0.05;
    } // 27.85 °C is a common placeholder

    static double Acpi()
    {
        double best = -1;
        using (var q = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
            foreach (ManagementObject o in q.Get())
            {
                double c = Convert.ToDouble(o["CurrentTemperature"]) / 10.0 - 273.15;
                if (Believable(c))
                    best = Math.Max(best, c);
            }
        return best;
    }

    static double Zones()
    {
        double best = -1;
        using (
            var q = new ManagementObjectSearcher(
                "SELECT Temperature, HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"
            )
        )
            foreach (ManagementObject o in q.Get())
            {
                double tenths = 0;
                try
                {
                    tenths = Convert.ToDouble(o["HighPrecisionTemperature"]);
                }
                catch { }
                double c = tenths > 0 ? tenths / 10.0 - 273.15 : Convert.ToDouble(o["Temperature"]) - 273.15;
                if (Believable(c))
                    best = Math.Max(best, c);
            }
        return best;
    }

    static int WindowsCpuTemp()
    {
        if (winSource == 0 && Environment.TickCount - nextLook < 0)
            return -1; // nothing found; look again every few minutes
        double c = -1;
        if (winSource == -1 || winSource == 1 || winSource == 0)
        {
            try
            {
                c = Acpi();
                if (c > 0)
                {
                    winSource = 1;
                }
            }
            catch { }
        }
        if (c <= 0 && winSource != 1)
        {
            try
            {
                c = Zones();
                if (c > 0)
                {
                    winSource = 2;
                }
            }
            catch { }
        }
        if (c <= 0)
        {
            if (winSource == 1 || winSource == 2)
                winSource = -1;
            else
            {
                winSource = 0;
                nextLook = Environment.TickCount + 180000;
            }
            return -1;
        }
        // a sensor stuck on one value for several minutes isn't a real reading
        recent.Add(c);
        if (recent.Count > 90)
            recent.RemoveAt(0);
        if (recent.Count == 90 && recent.Max() - recent.Min() < 0.01)
        {
            winSource = 0;
            nextLook = Environment.TickCount + 600000;
            return -1;
        }
        return (int)Math.Round(c);
    }

    // ---------- Linux: /proc, /sys and the NVIDIA tool ----------
    static long lastIdleL,
        lastTotalL;

    // CPU temperature from the kernel's hardware sensors (AMD k10temp/zenpower, Intel coretemp)
    static string cpuTempFile;
    static bool cpuTempSearched;

    static int LinuxCpuTemp()
    {
        if (!cpuTempSearched)
        {
            cpuTempSearched = true;
            Program.Try(() =>
            {
                var root = Environment.GetEnvironmentVariable("NETBEAST_HWMON") ?? "/sys/class/hwmon";
                foreach (var want in new[] { "k10temp", "zenpower", "coretemp", "cpu_thermal" })
                foreach (var dir in Directory.GetDirectories(root))
                {
                    var nameFile = Path.Combine(dir, "name");
                    if (!File.Exists(nameFile) || File.ReadAllText(nameFile).Trim() != want)
                        continue;
                    // prefer the package / Tctl / Tdie sensor, otherwise the first one
                    string pick = null;
                    foreach (var label in Directory.GetFiles(dir, "temp*_label").OrderBy(f => f))
                    {
                        var text = File.ReadAllText(label).Trim();
                        if (text == "Tdie" || text == "Tctl" || text.StartsWith("Package"))
                        {
                            pick = label.Replace("_label", "_input");
                            if (text != "Tctl")
                                break;
                        }
                    }
                    if (pick == null && File.Exists(Path.Combine(dir, "temp1_input")))
                        pick = Path.Combine(dir, "temp1_input");
                    if (pick != null && File.Exists(pick))
                    {
                        cpuTempFile = pick;
                        return;
                    }
                }
            });
        }
        if (cpuTempFile == null)
            return -1;
        try
        {
            return (int)Math.Round(int.Parse(File.ReadAllText(cpuTempFile).Trim()) / 1000.0);
        }
        catch
        {
            return -1;
        }
    }

    static Snapshot ReadLinux()
    {
        var s = new Snapshot();
        s.CpuTemp = LinuxCpuTemp();
        Program.Try(() =>
        {
            var f = File.ReadAllLines("/proc/stat")[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            long total = 0;
            for (int i = 1; i < f.Length; i++)
                total += long.Parse(f[i]);
            long idle = long.Parse(f[4]) + (f.Length > 5 ? long.Parse(f[5]) : 0);
            long span = total - lastTotalL;
            if (lastTotalL != 0 && span > 0)
                s.Cpu = (int)Math.Max(0, Math.Min(100, 100 - 100 * (idle - lastIdleL) / span));
            lastIdleL = idle;
            lastTotalL = total;
        });
        Program.Try(() =>
        {
            long total = MemInfo("MemTotal"),
                avail = MemInfo("MemAvailable");
            if (total > 0)
                s.Ram = (int)(100 - avail * 100 / total);
        });
        var nv = Program.Run("nvidia-smi", "--query-gpu=utilization.gpu,temperature.gpu --format=csv,noheader,nounits");
        if (nv != null)
            Program.Try(() =>
            {
                var v = nv.Trim().Split('\n')[0].Split(',');
                s.Gpu = int.Parse(v[0].Trim());
                s.GpuTemp = int.Parse(v[1].Trim());
            });
        else
            Program.Try(() =>
            { // AMD and Intel cards
                foreach (var card in Directory.GetDirectories("/sys/class/drm", "card*"))
                {
                    var busy = Path.Combine(card, "device", "gpu_busy_percent");
                    if (!File.Exists(busy))
                        continue;
                    s.Gpu = int.Parse(File.ReadAllText(busy).Trim());
                    var hw = Path.Combine(card, "device", "hwmon");
                    if (Directory.Exists(hw))
                        foreach (var d in Directory.GetDirectories(hw))
                        {
                            var t = Path.Combine(d, "temp1_input");
                            if (File.Exists(t))
                            {
                                s.GpuTemp = int.Parse(File.ReadAllText(t).Trim()) / 1000;
                                break;
                            }
                        }
                    break;
                }
            });
        return s;
    }

    static long MemInfo(string key)
    {
        foreach (var line in File.ReadAllLines("/proc/meminfo"))
            if (line.StartsWith(key + ":"))
                return long.Parse(line.Substring(key.Length + 1).Trim().Split(' ')[0]);
        return 0;
    }

    static string SpecsLinux()
    {
        string cpu = "",
            gpu = "",
            ram = "",
            os = "";
        Program.Try(() =>
        {
            var lines = File.ReadAllLines("/proc/cpuinfo");
            var model = lines.FirstOrDefault(l => l.StartsWith("model name"));
            var cores = lines.FirstOrDefault(l => l.StartsWith("cpu cores"));
            if (model != null)
                cpu = Regex.Replace(model.Substring(model.IndexOf(':') + 1).Replace("(R)", "").Replace("(TM)", ""), "\\s+", " ").Trim();
            if (cpu != "")
                cpu +=
                    " (" + (cores != null ? cores.Substring(cores.IndexOf(':') + 1).Trim() + "C/" : "") + Environment.ProcessorCount + "T)";
        });
        var nv = Program.Run("nvidia-smi", "--query-gpu=name,memory.total --format=csv,noheader,nounits");
        if (nv != null)
            Program.Try(() =>
            {
                var v = nv.Trim().Split('\n')[0].Split(',');
                gpu =
                    v[0].Trim()
                    + " \u00B7 "
                    + Math.Round(double.Parse(v[1].Trim(), System.Globalization.CultureInfo.InvariantCulture) / 1024)
                    + " GB";
            });
        if (gpu == "")
            Program.Try(() =>
            {
                var pci = Program.Run("lspci", "");
                var line = pci == null ? null : pci.Split('\n').FirstOrDefault(l => l.Contains("VGA") || l.Contains("3D controller"));
                if (line != null)
                    gpu = line.Substring(line.IndexOf(": ") + 2).Trim();
            });
        Program.Try(() => ram = Math.Round(MemInfo("MemTotal") / 1048576.0) + " GB RAM");
        Program.Try(() =>
        {
            var line = File.ReadAllLines("/etc/os-release").FirstOrDefault(l => l.StartsWith("PRETTY_NAME="));
            if (line != null)
                os = line.Substring(12).Trim('"');
        });
        var text = string.Join("     \u2502     ", new[] { cpu, gpu, ram, os }.Where(x => x != "").ToArray());
        return text == "" ? "System info unavailable" : text;
    }

    public static string Specs()
    {
        if (Program.Linux)
            return SpecsLinux();
        string cpu = "",
            gpu = "",
            ram = "",
            os = "";
        Program.Try(() =>
        {
            using (var q = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor"))
                foreach (ManagementObject o in q.Get())
                {
                    cpu =
                        Regex.Replace(((string)o["Name"]).Replace("(R)", "").Replace("(TM)", ""), "\\s+", " ").Trim()
                        + " ("
                        + o["NumberOfCores"]
                        + "C/"
                        + o["NumberOfLogicalProcessors"]
                        + "T)";
                    break;
                }
        });
        Program.Try(() =>
        {
            var names = new List<string>();
            using (var q = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                foreach (ManagementObject o in q.Get())
                {
                    var n = o["Name"] as string;
                    if (n != null && !n.Contains("Microsoft") && !n.Contains("Remote") && !n.Contains("Virtual"))
                        names.Add(n.Trim());
                }
            // prefer a dedicated card over integrated graphics
            gpu =
                names.FirstOrDefault(n => Regex.IsMatch(n, "NVIDIA|GeForce|RTX|GTX|Radeon RX|Radeon Pro|Arc "))
                ?? names.FirstOrDefault()
                ?? "";
            if (Regex.IsMatch(gpu, "NVIDIA|GeForce"))
            {
                var gb = Nvml.MemoryGB();
                if (gb > 0)
                    gpu += " \u00B7 " + Math.Round(gb) + " GB";
            }
        });
        Program.Try(() =>
        {
            using (var q = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem"))
                foreach (ManagementObject o in q.Get())
                {
                    ram = Math.Round(Convert.ToUInt64(o["TotalPhysicalMemory"]) / 1073741824.0) + " GB RAM";
                    break;
                }
        });
        Program.Try(() =>
        {
            using (var q = new ManagementObjectSearcher("SELECT Caption FROM Win32_OperatingSystem"))
                foreach (ManagementObject o in q.Get())
                {
                    os = ((string)o["Caption"]).Replace("Microsoft ", "").Trim();
                    break;
                }
        });
        var text = string.Join("     \u2502     ", new[] { cpu, gpu, ram, os }.Where(x => x != "").ToArray());
        return text == "" ? "System info unavailable" : text;
    }
}

// The bar along the bottom: gauges on top, specs underneath
// One streaming platform's dot on the bottom bar. Green: following your games. Gold: needs a look. Grey: not live
class StreamState
{
    public string Name,
        Says;
    public int Kind; // 0 fine, 1 needs a look, 2 not live

    // From what streamer mode reports: "Twitch: Fortnite  ·  Kick: Fortnite  ·  YouTube: stream is not live"
    public static List<StreamState> Read(string message, ICollection<string> lost)
    {
        var o = new List<StreamState>();
        foreach (var part in (message ?? "").Split(new[] { "  \u00B7  " }, StringSplitOptions.RemoveEmptyEntries))
        {
            int c = part.IndexOf(": ");
            if (c <= 0)
            {
                if (o.Count > 0)
                    o[o.Count - 1].Says += "  \u00B7  " + part;
                continue;
            }
            var name = part.Substring(0, c).Trim();
            var says = part.Substring(c + 2).Trim();
            if (name.Contains(" ") || o.Any(x => x.Name == name))
                continue;
            int kind =
                says.Contains("not live") ? 2
                : says.Contains("couldn't update")
                || says.Contains("reconnecting")
                || says.StartsWith("no category")
                || says.StartsWith("title only")
                || says.Contains("doesn't know")
                    ? 1
                : 0;
            o.Add(
                new StreamState
                {
                    Name = name,
                    Says = says,
                    Kind = kind,
                }
            );
        }
        if (lost != null)
            foreach (var n in lost)
            {
                var s = o.FirstOrDefault(x => x.Name == n);
                if (s == null)
                    o.Add(s = new StreamState { Name = n });
                s.Says = "needs reconnecting \u2014 click to connect it again";
                s.Kind = 1;
            }
        return o;
    }
}

class MonitorBar : Control
{
    Snapshot snap = new Snapshot();
    string specs = "Reading system info...";

    public MonitorBar()
    {
        Dock = DockStyle.Bottom;
        Height = OneRow;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    public void Display(Snapshot s)
    {
        if (InvokeRequired)
        {
            BeginInvoke((Action)(() => Display(s)));
            return;
        }
        var keep = snap;
        snap = s;
        snap.Fps = keep.Fps;
        snap.FpsGame = keep.FpsGame;
        snap.PlayingNoFps = keep.PlayingNoFps;
        Invalidate();
    }

    public void SetSpecs(string text)
    {
        if (InvokeRequired)
        {
            BeginInvoke((Action)(() => SetSpecs(text)));
            return;
        }
        specs = text;
        Invalidate();
    }

    string statusLine = "";

    public void SetStatus(string text)
    {
        text = Lang.T(text ?? "");
        if (statusLine == text)
            return;
        if (InvokeRequired)
        {
            BeginInvoke((Action)(() => SetStatus(text)));
            return;
        }
        statusLine = text;
        Invalidate();
    }

    // Streamer mode: a dot for each platform at the right end, what it says when you point at it. null = off
    List<StreamState> streams;
    string streamsNone;
    RectangleF[] dots = new RectangleF[0];
    RectangleF streamArea;
    int overDot = -1;
    const int OneRow = 42,
        TwoRows = 68;

    public void SetStreams(List<StreamState> list, string ifNone)
    {
        if (InvokeRequired)
        {
            BeginInvoke((Action)(() => SetStreams(list, ifNone)));
            return;
        }
        streams = list;
        streamsNone = ifNone;
        overDot = -1;
        Invalidate();
    }

    // The dots and the status line share the room beside the buttons; a small window gives them a row of their own
    bool Narrow
    {
        get { return Width < 1180; }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Fit(true);
    }

    // One row or two. Not while the window is being laid out (Windows would leave the bar where its old height put it): right after
    void Fit(bool later)
    {
        int h = Narrow ? TwoRows : OneRow;
        if (Width <= 0 || Height == h || IsDisposed)
            return;
        if (later && IsHandleCreated)
            BeginInvoke((Action)(() => Fit(false)));
        else
            Height = h;
    }

    static readonly Color[] dotColors = { Color.FromArgb(70, 220, 140), Color.FromArgb(255, 190, 80), Color.FromArgb(120, 128, 145) };

    void DrawRest(Graphics g, float left)
    {
        float y = Narrow ? 38 : 9,
            right = Width - 24;
        if (Narrow)
            left = 24;
        dots = new RectangleF[0];
        streamArea = RectangleF.Empty;
        using (
            var fmt = new StringFormat
            {
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap,
            }
        )
        {
            float wantStatus = statusLine == "" ? 0 : Math.Min(360, g.MeasureString(statusLine, Theme.Font(9)).Width + 4) + 18;
            if (streams != null)
            {
                if (streams.Count == 0)
                {
                    float w = Math.Min(right - left - wantStatus, g.MeasureString(streamsNone ?? "", Theme.Font(9)).Width + 24);
                    streamArea = new RectangleF(right - w, y, w, 22);
                    using (var b = new SolidBrush(Color.FromArgb(255, 80, 105)))
                        g.FillEllipse(b, streamArea.X, y + 7, 8, 8);
                    using (var b = new SolidBrush(overDot >= 0 ? Color.White : Color.FromArgb(205, 212, 228)))
                        g.DrawString(streamsNone, Theme.Font(9), b, new RectangleF(streamArea.X + 14, y, w - 14, 22), fmt);
                }
                else
                {
                    var f = Theme.Font(9);
                    var w = streams.Select(s => 14 + g.MeasureString(s.Name, f).Width + 8).ToArray();
                    bool names = w.Sum() <= right - left - wantStatus; // no room for the names: just the dots
                    if (!names)
                        w = streams.Select(s => 20f).ToArray();
                    float x = right - w.Sum();
                    streamArea = new RectangleF(x, y - 3, right - x, 28);
                    dots = new RectangleF[streams.Count];
                    for (int i = 0; i < streams.Count; i++)
                    {
                        dots[i] = new RectangleF(x, y - 3, w[i], 28);
                        if (overDot == i && names)
                            using (var p = Theme.Round(new RectangleF(x - 2, y - 1, w[i] - 2, 24), 6))
                            using (var b = new SolidBrush(Theme.PanelHi))
                                g.FillPath(b, p);
                        using (var b = new SolidBrush(dotColors[streams[i].Kind]))
                            g.FillEllipse(b, x + 3, y + 7, 8, 8);
                        if (names)
                            using (
                                var b = new SolidBrush(
                                    overDot == i ? Color.White
                                    : streams[i].Kind == 2 ? Theme.Dim
                                    : Color.FromArgb(205, 212, 228)
                                )
                            )
                                g.DrawString(streams[i].Name, f, b, new RectangleF(x + 14, y, w[i] - 10, 22), fmt);
                        x += w[i];
                    }
                }
                right = streamArea.X - 18;
            }
            if (statusLine != "" && right - left > 60)
            {
                fmt.Alignment = Narrow ? StringAlignment.Near : StringAlignment.Far;
                using (var b = new SolidBrush(Color.FromArgb(205, 212, 228)))
                    g.DrawString(statusLine, Theme.Font(9), b, new RectangleF(left, y, right - left, 22), fmt);
            }
        }
    }

    int DotAt(Point p)
    {
        if (streams == null || !streamArea.Contains(p))
            return -1;
        for (int i = 0; i < dots.Length; i++)
            if (dots[i].Contains(p))
                return i;
        return 0;
    }

    string DotTip(int i)
    {
        return i < 0 || streams == null ? null
            : streams.Count == 0 ? "Streaming settings"
            : streams[Math.Min(i, streams.Count - 1)].Name + "\n" + streams[Math.Min(i, streams.Count - 1)].Says;
    }

    // Clicking CPU TEMP when the helper isn't running starts it (Windows asks permission)
    public event Action CpuTempClicked;
    public event Action SettingsClicked; // the Settings button beside CPU TEMP
    public event Action FriendsClicked; // the Steam friends button beside it
    public event Action StreamerClicked; // the streamer mode row: its settings, or reconnecting
    public event Action DiscordClicked;
    public event Action<Point> DiscordMenu; // Discord beside it: click, right-click
    public string DiscordUnread = "";
    public bool DiscordOn;
    public event Action CloseLaunchersClicked; // the "Close game launchers" button on the bottom row
    RectangleF ramArea,
        cpuArea,
        gpuArea;
    bool overRam,
        overSpecs;
    int ramAsk; // CPU and GPU: the PC's parts

    // the mouse is over RAM: what's using it (looked up in the background)
    void RamHover(bool on)
    {
        if (on == overRam)
            return;
        overRam = on;
        int mine = ++ramAsk;
        var h = SettingsHover;
        if (h == null)
            return;
        if (!on)
        {
            h(null);
            return;
        }
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                string text = "";
                Program.Try(() => text = MemoryUse.Text());
                if (text != "")
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (overRam && mine == ramAsk)
                                            h(text);
                                    }
                                )
                            )
                    );
            }
        );
    }

    RectangleF cpuTempArea,
        settingsArea,
        friendsArea,
        discordArea,
        closeArea;
    bool overSettings,
        overFriends,
        overDiscord,
        overClose;
    public bool FriendsOn; // the friends list is showing (the button is lit)
    public bool FriendsShown = true,
        DiscordShown = true; // their buttons (see Parts)
    public bool Compact; // minimal mode: hide the Settings/Friends/Close buttons (they move up to the top bar)

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        RamHover(ramArea.Contains(e.Location));
        bool over = settingsArea.Contains(e.Location),
            overF = friendsArea.Contains(e.Location),
            overC = closeArea.Contains(e.Location),
            overD = discordArea.Contains(e.Location);
        if (over != overSettings)
        {
            overSettings = over;
            Invalidate(Rectangle.Ceiling(settingsArea));
            var h = SettingsHover;
            if (h != null)
                h(over ? "Settings" : null);
        }
        if (overF != overFriends)
        {
            overFriends = overF;
            Invalidate(Rectangle.Ceiling(friendsArea));
            var h = SettingsHover;
            if (h != null)
                h(overF ? "Steam friends" : null);
        }
        if (overC != overClose)
        {
            overClose = overC;
            Invalidate(Rectangle.Ceiling(closeArea));
            var h = SettingsHover;
            if (h != null)
                h(overC ? "Close game launchers" : null);
        }
        if (overD != overDiscord)
        {
            overDiscord = overD;
            Invalidate(Rectangle.Ceiling(discordArea));
            var h = SettingsHover;
            if (h != null)
                h(overD ? "Discord" : null);
        }
        over |= overF || overC || overD;
        int dot = DotAt(e.Location);
        if (dot != overDot)
        {
            overDot = dot;
            Invalidate();
            var h = SettingsHover;
            if (h != null)
                h(DotTip(dot));
        }
        over |= dot >= 0;
        bool sp = cpuArea.Contains(e.Location) || gpuArea.Contains(e.Location);
        if (sp != overSpecs)
        {
            overSpecs = sp;
            var h = SettingsHover;
            if (h != null)
                h(sp ? "This PC\n" + string.Join("\n", specs.Split('|').Select(x => x.Trim()).Where(x => x != "").ToArray()) : null);
        }
        Cursor =
            over || (cpuTempArea.Contains(e.Location) && Sensor.Offered && Settings.CpuTemp && !Sensor.Running)
                ? Cursors.Hand
                : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        RamHover(false);
        if (overSettings || overFriends || overDiscord || overClose || overSpecs || overDot >= 0)
        {
            overDot = -1;
            overSpecs = overSettings = overFriends = overDiscord = overClose = false;
            Invalidate();
            var h = SettingsHover;
            if (h != null)
                h(null);
        }
    }

    public event Action<string> SettingsHover; // the name of the button under the mouse, or null

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Right)
        {
            if (discordArea.Contains(e.Location))
            {
                var dm = DiscordMenu;
                if (dm != null)
                    dm(e.Location);
            }
            return;
        }
        if (DotAt(e.Location) >= 0)
        {
            var sc = StreamerClicked;
            if (sc != null)
                sc();
            return;
        }
        if (discordArea.Contains(e.Location))
        {
            var dc = DiscordClicked;
            if (dc != null)
                dc();
            return;
        }
        if (settingsArea.Contains(e.Location))
        {
            var s = SettingsClicked;
            if (s != null)
                s();
            return;
        }
        if (friendsArea.Contains(e.Location))
        {
            var fc = FriendsClicked;
            if (fc != null)
                fc();
            return;
        }
        if (closeArea.Contains(e.Location))
        {
            var cl = CloseLaunchersClicked;
            if (cl != null)
                cl();
            return;
        }
        if (cpuTempArea.Contains(e.Location) && Sensor.Offered && Settings.CpuTemp && !Sensor.Running)
        {
            var c = CpuTempClicked;
            if (c != null)
                c();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Draw(e.Graphics);
        }
        catch { }
    }

    void Draw(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Panel);
        using (var line = new Pen(Theme.Line))
            g.DrawLine(line, 0, 0, Width, 0);
        float x = 24;
        cpuArea = new RectangleF(x, 0, 200, 36);
        x = Gauge(g, x, "CPU", snap.Cpu);
        float ramAt = x;
        x = Gauge(g, x, "RAM", snap.Ram);
        ramArea = new RectangleF(ramAt, 0, x - ramAt - 10, 36);
        gpuArea = new RectangleF(x, 0, 200, 36);
        x = Gauge(g, x, "GPU", snap.Gpu);
        bool offerStart = Sensor.Offered && snap.CpuTemp < 0 && Settings.CpuTemp && !Sensor.Running;
        bool roomy = x + 146 + 260 + 50 <= Width; // a small window (minimal mode): the temperatures make room for the Settings button
        cpuTempArea = roomy ? new RectangleF(x + 146, 0, 150, 36) : RectangleF.Empty;
        if (roomy)
        {
            Temperature(g, x, "GPU TEMP", snap.GpuTemp, 70, 83, "--");
            if (snap.CpuTemp >= 0 || !Program.Store)
                Temperature(
                    g,
                    x + 146,
                    "CPU TEMP",
                    snap.CpuTemp,
                    70,
                    85,
                    Program.Linux ? "--"
                        : offerStart ? "click to start"
                        : "N/A"
                );
        }
        // Settings / Steam friends / Close-launchers buttons. In minimal mode these move up to the top bar, so hide them here.
        if (Compact)
        {
            settingsArea = friendsArea = discordArea = closeArea = RectangleF.Empty;
        }
        else
        {
            var cpuShown =
                snap.CpuTemp < 0
                    ? (
                        Program.Linux ? "--"
                        : offerStart ? "click to start"
                        : "N/A"
                    )
                    : snap.CpuTemp + " \u00B0C";
            float afterTemp =
                snap.CpuTemp < 0 && Program.Store
                    ? x + 146
                    : x + 146 + 70 + g.MeasureString(cpuShown, Theme.Font(10.5f, FontStyle.Bold)).Width + 14;
            int btnCount = 1 + (FriendsShown ? 1 : 0) + (DiscordShown ? 1 : 0) + (Program.Linux ? 0 : 1); // Settings, Steam friends, Discord, and (Windows) Close game launchers
            float groupW = btnCount * 32 + (btnCount - 1) * 6;
            float gx = roomy ? afterTemp : Width - 24 - groupW;
            float at = gx;
            Func<bool, RectangleF> place = there =>
            {
                if (!there)
                    return RectangleF.Empty;
                var area = new RectangleF(at, 4, 32, 30);
                at += 38;
                return area;
            };
            settingsArea = place(true);
            friendsArea = place(FriendsShown);
            discordArea = place(DiscordShown);
            closeArea = place(!Program.Linux);
            buttonsEnd = at - 6;
            if (DiscordShown)
                DrawDiscord(g);
            if (FriendsShown)
                DrawFriends(g);
            using (var p = Theme.Round(settingsArea, 6))
            using (var b = new SolidBrush(overSettings ? Theme.Accent : Theme.PanelHi))
                g.FillPath(b, p);
            using (var gear = new Font("Segoe UI Symbol", 13f))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(
                    "\u2699",
                    gear,
                    Brushes.White,
                    new RectangleF(settingsArea.X, settingsArea.Y + 1, settingsArea.Width, settingsArea.Height),
                    fmt
                );
            // Close game launchers — a compact power icon beside the Steam friends button (Windows only); hover shows its name
            if (!Program.Linux)
            {
                using (var p = Theme.Round(closeArea, 6))
                using (var b = new SolidBrush(overClose ? Theme.Accent : Theme.PanelHi))
                    g.FillPath(b, p);
                using (var icon = new Font("Segoe UI Symbol", 12.5f))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(
                        "\u23FB",
                        icon,
                        Brushes.White,
                        new RectangleF(closeArea.X, closeArea.Y, closeArea.Width, closeArea.Height),
                        fmt
                    );
            }
            x = Math.Max(x, buttonsEnd + 16 - 290); // keeps spacing after the buttons
        }
        // (the running game's FPS now shows in the sidebar, under the star legend, instead of here)
        DrawRest(g, Compact ? 24 + 3 * 210 : buttonsEnd + 24);
    }

    float buttonsEnd;

    void DrawDiscord(Graphics g)
    {
        var dicon = StoreIcons.Discord();
        var dback = overDiscord || (DiscordOn && dicon == null) ? Theme.Accent : Theme.PanelHi;
        using (var p = Theme.Round(discordArea, 6))
        using (var b = new SolidBrush(dback))
            g.FillPath(b, p);
        if (dicon != null)
        {
            StoreIcons.DrawDiscord(g, dicon, new RectangleF(discordArea.X + 5, discordArea.Y + 4, 22, 22));
            if (DiscordOn)
                using (
                    var p = Theme.Round(
                        new RectangleF(discordArea.X + 0.75f, discordArea.Y + 0.75f, discordArea.Width - 1.5f, discordArea.Height - 1.5f),
                        6
                    )
                )
                using (var pen = new Pen(Theme.Accent, 1.5f))
                    g.DrawPath(pen, p); // connected
        }
        else
        {
            // until the real icon is here: a speech bubble with three dots
            var bub = new RectangleF(discordArea.X + 7, discordArea.Y + 7, 18, 12);
            using (var p = Theme.Round(bub, 4))
                g.FillPath(Brushes.White, p);
            g.FillPolygon(
                Brushes.White,
                new[]
                {
                    new PointF(bub.X + 4, bub.Bottom - 1),
                    new PointF(bub.X + 4, bub.Bottom + 5),
                    new PointF(bub.X + 10, bub.Bottom - 1),
                }
            );
            using (var b = new SolidBrush(dback))
                for (int i = 0; i < 3; i++)
                    g.FillEllipse(b, bub.X + 3.5f + i * 4.2f, bub.Y + 4.7f, 2.6f, 2.6f);
        }
        if (DiscordUnread != "")
        {
            float bw = DiscordUnread == "*" ? 9
                : DiscordUnread.Length > 1 ? 18
                : 14,
                bh = DiscordUnread == "*" ? 9 : 14;
            var dot = new RectangleF(discordArea.Right - bw + 3, discordArea.Y - 2, bw, bh);
            using (var p = Theme.Round(dot, bh / 2))
            using (var b = new SolidBrush(Color.FromArgb(235, 60, 70)))
                g.FillPath(b, p);
            if (DiscordUnread != "*")
                using (
                    var fmt = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center,
                        FormatFlags = StringFormatFlags.NoWrap,
                    }
                )
                    g.DrawString(
                        DiscordUnread,
                        Theme.Font(7.5f, FontStyle.Bold),
                        Brushes.White,
                        new RectangleF(dot.X - 4, dot.Y, dot.Width + 8, dot.Height + 1),
                        fmt
                    );
        }
    }

    void DrawFriends(Graphics g)
    {
        using (var p = Theme.Round(friendsArea, 6))
        using (var b = new SolidBrush(overFriends || FriendsOn ? Theme.Accent : Theme.PanelHi))
            g.FillPath(b, p);
        using (var icon = new Font("Segoe UI Symbol", 12f))
        using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(
                "\uD83D\uDC65",
                icon,
                Brushes.White,
                new RectangleF(friendsArea.X, friendsArea.Y + 1, friendsArea.Width, friendsArea.Height),
                fmt
            );
    }

    static void Temperature(Graphics g, float x, string label, int t, int warm, int hot, string missing)
    {
        var tc =
            t < 0 ? Theme.Dim
            : t < warm ? Color.FromArgb(70, 220, 140)
            : t < hot ? Theme.Gold
            : Color.FromArgb(255, 90, 90);
        using (var b = new SolidBrush(Theme.Dim))
            g.DrawString(label, Theme.Font(8.5f, FontStyle.Bold), b, x, 12);
        using (var b = new SolidBrush(tc))
            g.DrawString(t < 0 ? missing : t + " \u00B0C", Theme.Font(10.5f, FontStyle.Bold), b, x + 70, 9);
    }

    float Gauge(Graphics g, float x, string label, int value)
    {
        using (var b = new SolidBrush(Theme.Dim))
            g.DrawString(label, Theme.Font(8.5f, FontStyle.Bold), b, x, 12);
        var track = new RectangleF(x + 38, 16, 108, 8);
        using (var p = Theme.Round(track, 4))
        using (var b = new SolidBrush(Theme.Line))
            g.FillPath(b, p);
        if (value > 0)
        {
            var fill = new RectangleF(track.X, track.Y, Math.Max(8, track.Width * value / 100f), track.Height);
            var to = value >= 90 ? Color.FromArgb(255, 90, 90) : Theme.Cyan;
            using (var p = Theme.Round(fill, 4))
            using (var b = new LinearGradientBrush(track, Theme.Accent, to, 0f))
                g.FillPath(b, p);
        }
        g.DrawString(value < 0 ? "--" : value + "%", Theme.Font(10, FontStyle.Bold), Brushes.White, track.Right + 8, 9);
        return x + 210;
    }
}
