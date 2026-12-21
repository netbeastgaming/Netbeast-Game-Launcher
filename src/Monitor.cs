// Netbeast - live CPU / RAM / GPU readings and the system specs line
using System;
using System.Collections.Generic;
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

  public static string Specs() {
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
