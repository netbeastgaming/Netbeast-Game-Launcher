// Netbeast - live CPU / RAM / GPU readings and the system specs line
using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class Snapshot { public int Cpu = -1, Ram = -1, Gpu = -1, GpuTemp = -1; }

static class SystemInfo {
  static long lastIdle, lastTotal;

  // Called from one background thread at a time
  public static Snapshot Read() {
    if (Program.Linux) return ReadLinux();
    var s = new Snapshot();
    Program.Try(() => {
      long idle, kernel, user;
      if (!Native.GetSystemTimes(out idle, out kernel, out user)) return;
      long total = kernel + user, span = total - lastTotal;
      if (lastTotal != 0 && span > 0) s.Cpu = (int)Math.Max(0, Math.Min(100, 100 - 100 * (idle - lastIdle) / span));
      lastIdle = idle; lastTotal = total;
    });
    Program.Try(() => { var m = new Native.MemoryStatus(); if (Native.GlobalMemoryStatusEx(m)) s.Ram = (int)m.Load; });
    s.Gpu = Nvml.Load();
    if (s.Gpu < 0) Program.Try(() => {
      double sum = 0; bool any = false;
      using (var q = new ManagementObjectSearcher("SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"))
        foreach (ManagementObject o in q.Get())
          if (((string)o["Name"]).EndsWith("engtype_3D")) { sum += Convert.ToDouble(o["UtilizationPercentage"]); any = true; }
      if (any) s.Gpu = (int)Math.Min(100, sum);
    });
    s.GpuTemp = Nvml.Temperature();
    return s;
  }

  // ---------- Linux: /proc, /sys and the NVIDIA tool ----------
  static long lastIdleL, lastTotalL;

  static Snapshot ReadLinux() {
    var s = new Snapshot();
    Program.Try(() => {
      var f = File.ReadAllLines("/proc/stat")[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
      long total = 0; for (int i = 1; i < f.Length; i++) total += long.Parse(f[i]);
      long idle = long.Parse(f[4]) + (f.Length > 5 ? long.Parse(f[5]) : 0);
      long span = total - lastTotalL;
      if (lastTotalL != 0 && span > 0) s.Cpu = (int)Math.Max(0, Math.Min(100, 100 - 100 * (idle - lastIdleL) / span));
      lastIdleL = idle; lastTotalL = total;
    });
    Program.Try(() => {
      long total = MemInfo("MemTotal"), avail = MemInfo("MemAvailable");
      if (total > 0) s.Ram = (int)(100 - avail * 100 / total);
    });
    var nv = Program.Run("nvidia-smi", "--query-gpu=utilization.gpu,temperature.gpu --format=csv,noheader,nounits");
    if (nv != null) Program.Try(() => {
      var v = nv.Trim().Split('\n')[0].Split(',');
      s.Gpu = int.Parse(v[0].Trim()); s.GpuTemp = int.Parse(v[1].Trim());
    });
    else Program.Try(() => {                      // AMD and Intel cards
      foreach (var card in Directory.GetDirectories("/sys/class/drm", "card*")) {
        var busy = Path.Combine(card, "device", "gpu_busy_percent");
        if (!File.Exists(busy)) continue;
        s.Gpu = int.Parse(File.ReadAllText(busy).Trim());
        var hw = Path.Combine(card, "device", "hwmon");
        if (Directory.Exists(hw))
          foreach (var d in Directory.GetDirectories(hw)) {
            var t = Path.Combine(d, "temp1_input");
            if (File.Exists(t)) { s.GpuTemp = int.Parse(File.ReadAllText(t).Trim()) / 1000; break; }
          }
        break;
      }
    });
    return s;
  }

  static long MemInfo(string key) {
    foreach (var line in File.ReadAllLines("/proc/meminfo"))
      if (line.StartsWith(key + ":")) return long.Parse(line.Substring(key.Length + 1).Trim().Split(' ')[0]);
    return 0;
  }

  static string SpecsLinux() {
    string cpu = "", gpu = "", ram = "", os = "";
    Program.Try(() => {
      var lines = File.ReadAllLines("/proc/cpuinfo");
      var model = lines.FirstOrDefault(l => l.StartsWith("model name"));
      var cores = lines.FirstOrDefault(l => l.StartsWith("cpu cores"));
      if (model != null) cpu = Regex.Replace(model.Substring(model.IndexOf(':') + 1).Replace("(R)", "").Replace("(TM)", ""), "\\s+", " ").Trim();
      if (cpu != "") cpu += " (" + (cores != null ? cores.Substring(cores.IndexOf(':') + 1).Trim() + "C/" : "") + Environment.ProcessorCount + "T)";
    });
    var nv = Program.Run("nvidia-smi", "--query-gpu=name,memory.total --format=csv,noheader,nounits");
    if (nv != null) Program.Try(() => {
      var v = nv.Trim().Split('\n')[0].Split(',');
      gpu = v[0].Trim() + " \u00B7 " + Math.Round(double.Parse(v[1].Trim(), System.Globalization.CultureInfo.InvariantCulture) / 1024) + " GB";
    });
    if (gpu == "") Program.Try(() => {
      var pci = Program.Run("lspci", "");
      var line = pci == null ? null : pci.Split('\n').FirstOrDefault(l => l.Contains("VGA") || l.Contains("3D controller"));
      if (line != null) gpu = line.Substring(line.IndexOf(": ") + 2).Trim();
    });
    Program.Try(() => ram = Math.Round(MemInfo("MemTotal") / 1048576.0) + " GB RAM");
    Program.Try(() => {
      var line = File.ReadAllLines("/etc/os-release").FirstOrDefault(l => l.StartsWith("PRETTY_NAME="));
      if (line != null) os = line.Substring(12).Trim('"');
    });
    var text = string.Join("     \u2502     ", new[] { cpu, gpu, ram, os }.Where(x => x != "").ToArray());
    return text == "" ? "System info unavailable" : text;
  }

  public static string Specs() {
    if (Program.Linux) return SpecsLinux();
    string cpu = "", gpu = "", ram = "", os = "";
    Program.Try(() => {
      using (var q = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor"))
        foreach (ManagementObject o in q.Get()) {
          cpu = Regex.Replace(((string)o["Name"]).Replace("(R)", "").Replace("(TM)", ""), "\\s+", " ").Trim()
              + " (" + o["NumberOfCores"] + "C/" + o["NumberOfLogicalProcessors"] + "T)";
          break;
        }
    });
    Program.Try(() => {
      var names = new List<string>();
      using (var q = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
        foreach (ManagementObject o in q.Get()) {
          var n = o["Name"] as string;
          if (n != null && !n.Contains("Microsoft") && !n.Contains("Remote") && !n.Contains("Virtual")) names.Add(n.Trim());
        }
      // prefer a dedicated card over integrated graphics
      gpu = names.FirstOrDefault(n => Regex.IsMatch(n, "NVIDIA|GeForce|RTX|GTX|Radeon RX|Radeon Pro|Arc ")) ?? names.FirstOrDefault() ?? "";
      if (Regex.IsMatch(gpu, "NVIDIA|GeForce")) { var gb = Nvml.MemoryGB(); if (gb > 0) gpu += " \u00B7 " + Math.Round(gb) + " GB"; }
    });
    Program.Try(() => {
      using (var q = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem"))
        foreach (ManagementObject o in q.Get()) { ram = Math.Round(Convert.ToUInt64(o["TotalPhysicalMemory"]) / 1073741824.0) + " GB RAM"; break; }
    });
    Program.Try(() => {
      using (var q = new ManagementObjectSearcher("SELECT Caption FROM Win32_OperatingSystem"))
        foreach (ManagementObject o in q.Get()) { os = ((string)o["Caption"]).Replace("Microsoft ", "").Trim(); break; }
    });
    var text = string.Join("     \u2502     ", new[] { cpu, gpu, ram, os }.Where(x => x != "").ToArray());
    return text == "" ? "System info unavailable" : text;
  }
}

// The bar along the bottom: gauges on top, specs underneath
class MonitorBar : Control {
  Snapshot snap = new Snapshot();
  string specs = "Reading system info...";

  public MonitorBar() {
    Dock = DockStyle.Bottom; Height = 66; DoubleBuffered = true;
    SetStyle(ControlStyles.ResizeRedraw, true);
  }

  public void Display(Snapshot s) { if (InvokeRequired) { BeginInvoke((Action)(() => Display(s))); return; } snap = s; Invalidate(); }
  public void SetSpecs(string text) { if (InvokeRequired) { BeginInvoke((Action)(() => SetSpecs(text))); return; } specs = text; Invalidate(); }

  protected override void OnPaint(PaintEventArgs e) {
    try { Draw(e.Graphics); } catch { }
  }

  void Draw(Graphics g) {
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.Clear(Theme.Panel);
    using (var line = new Pen(Theme.Line)) g.DrawLine(line, 0, 0, Width, 0);
    float x = 24;
    x = Gauge(g, x, "CPU", snap.Cpu);
    x = Gauge(g, x, "RAM", snap.Ram);
    x = Gauge(g, x, "GPU", snap.Gpu);
    // GPU temperature
    var t = snap.GpuTemp;
    var tc = t < 0 ? Theme.Dim : t < 70 ? Color.FromArgb(70, 220, 140) : t < 83 ? Theme.Gold : Color.FromArgb(255, 90, 90);
    using (var b = new SolidBrush(Theme.Dim)) g.DrawString("GPU TEMP", Theme.Font(8.5f, FontStyle.Bold), b, x, 12);
    using (var b = new SolidBrush(tc)) g.DrawString(t < 0 ? "--" : t + " \u00B0C", Theme.Font(10.5f, FontStyle.Bold), b, x + 70, 9);
    using (var b = new SolidBrush(Theme.Dim))
    using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
      g.DrawString(specs, Theme.Font(9), b, new RectangleF(24, 39, Width - 48, 20), fmt);
  }

  float Gauge(Graphics g, float x, string label, int value) {
    using (var b = new SolidBrush(Theme.Dim)) g.DrawString(label, Theme.Font(8.5f, FontStyle.Bold), b, x, 12);
    var track = new RectangleF(x + 38, 16, 120, 8);
    using (var p = Theme.Round(track, 4)) using (var b = new SolidBrush(Theme.Line)) g.FillPath(b, p);
    if (value > 0) {
      var fill = new RectangleF(track.X, track.Y, Math.Max(8, track.Width * value / 100f), track.Height);
      var to = value >= 90 ? Color.FromArgb(255, 90, 90) : Theme.Cyan;
      using (var p = Theme.Round(fill, 4)) using (var b = new LinearGradientBrush(track, Theme.Accent, to, 0f)) g.FillPath(b, p);
    }
    g.DrawString(value < 0 ? "--" : value + "%", Theme.Font(10, FontStyle.Bold), Brushes.White, track.Right + 8, 9);
    return x + 230;
  }
}
