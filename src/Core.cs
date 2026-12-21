// Netbeast - core: startup, settings, theme, web helper, native calls
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Netbeast")]
[assembly: AssemblyProduct("Netbeast")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

static class Program {
  public const string Version = "1.1";
  public static readonly bool Linux = Environment.OSVersion.Platform == PlatformID.Unix || Environment.OSVersion.Platform == PlatformID.MacOSX;
  public static readonly bool OnMono = Type.GetType("Mono.Runtime") != null;
  // Hands work from background threads back to the window thread
  public static SynchronizationContext Ui;
  public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netbeast");

  [STAThread]
  static void Main(string[] args) {
    // the optional administrator helper (CPU temperature and FPS), and turning it on or off
    if (args.Contains("/sensor")) { Sensor.RunHelper(); return; }
    if (args.Contains("/setup-sensor")) { Environment.Exit(Sensor.Setup()); return; }
    if (args.Contains("/remove-sensor")) { Environment.Exit(Sensor.Remove()); return; }

    // started by the updater: wait for the old copy to close first
    int oldPid = 0;
    bool updated = args.Contains("/updated");
    for (int i = 0; i < args.Length - 1; i++) if (args[i] == "/updated" || args[i] == "/restart") int.TryParse(args[i + 1], out oldPid);
    if (oldPid > 0) Try(() => System.Diagnostics.Process.GetProcessById(oldPid).WaitForExit(15000));

    bool first;
    var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "NetbeastWake", out first);
    if (!first) { wake.Set(); return; } // already running: bring that window forward

    try { Directory.CreateDirectory(DataDir); } catch { }
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
    Ui = new WindowsFormsSynchronizationContext();
    Application.ThreadException += (o, e) => Report(e.Exception);
    AppDomain.CurrentDomain.UnhandledException += (o, e) => Report(e.ExceptionObject as Exception);

    bool tray = args.Any(a => a.Equals("/tray", StringComparison.OrdinalIgnoreCase));
    Settings.Load();
    Themes.Apply();
    if (updated) Updater.CleanUp();
    if (!tray && !Settings.SkipIntro && oldPid == 0) Application.Run(new Intro());
    Application.Run(new MainForm(tray, wake) { JustUpdated = updated });
    // The window (and its tray icon) is gone; end the process even if a download is still waiting on the network
    Environment.Exit(0);
  }

  public static void Report(Exception x) {
    var log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Netbeast-error.txt");
    try { File.AppendAllText(log, DateTime.Now + Environment.NewLine + x + Environment.NewLine + Environment.NewLine); } catch { }
    try {
      MessageBox.Show((x == null ? "Unknown error" : x.Message) + "\n\nDetails were saved to Netbeast-error.txt on your desktop.",
        "Netbeast error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    } catch { }
  }

  public static void Try(Action a) { try { a(); } catch { } }

  // Starts a fresh copy (used after changing the theme) and closes this one
  public static void Restart() {
    var exe = Updater.ExePath; var args = "/restart " + System.Diagnostics.Process.GetCurrentProcess().Id;
    if (OnMono) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("mono", "\"" + exe + "\" " + args) { UseShellExecute = false });
    else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args) { UseShellExecute = false });
    Application.Exit();
  }

  // Opens a web link, folder or launch link with the system's default handler
  public static void Open(string target) {
    if (Linux) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("xdg-open", "\"" + target + "\"") { UseShellExecute = false });
    else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
  }

  // Runs a command-line tool and returns its output, or null
  public static string Run(string tool, string args) {
    try {
      var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(tool, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
      var text = p.StandardOutput.ReadToEnd();
      p.WaitForExit(3000);
      return p.ExitCode == 0 ? text : null;
    } catch { return null; }
  }
}

static class Settings {
  static readonly string file = Path.Combine(Program.DataDir, "settings.txt");
  public static string City = "";            // "label|lat|lon", or a plain city name
  public static volatile bool AutoClose = true;
  public static bool SkipIntro, IntroMusic = true;
  public static bool CheckUpdates = true;
  public static bool ShowNews = true, DriveRescan = true, Controller = true, EpicDirect = true;
  public static string Theme = "Netbeast Purple", Accent = "";
  public static string Priority = "Normal";        // Normal, AboveNormal or High
  public static string Monitor = "main", LastBounds = "";
  public static HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  public static List<string> Added = new List<string>();
  public static List<EmulatorSetup> Emulators = new List<EmulatorSetup>();

  public static void Load() {
    try {
      if (!File.Exists(file)) { Import(); return; }
      foreach (var line in File.ReadAllLines(file)) {
        int i = line.IndexOf('=');
        if (i < 0) continue;
        string k = line.Substring(0, i), v = line.Substring(i + 1);
        if (k == "city") City = v;
        else if (k == "autoClose") AutoClose = v != "0";
        else if (k == "skipIntro") SkipIntro = v == "1";
        else if (k == "introMusic") IntroMusic = v != "0";
        else if (k == "checkUpdates") CheckUpdates = v != "0";
        else if (k == "showNews") ShowNews = v != "0";
        else if (k == "driveRescan") DriveRescan = v != "0";
        else if (k == "controller") Controller = v != "0";
        else if (k == "epicDirect") EpicDirect = v != "0";
        else if (k == "theme") Theme = v;
        else if (k == "priority") Priority = v;
        else if (k == "accent") Accent = v;
        else if (k == "monitor") Monitor = v;
        else if (k == "lastBounds") LastBounds = v;
        else if (k == "hidden") foreach (var h in v.Split(',')) { if (h.Trim() != "") Hidden.Add(h.Trim()); }
        else if (k == "added" && v.Trim() != "") Added.Add(v.Trim());
        else if (k == "emu") { var e = EmulatorSetup.Parse(v); if (e != null) Emulators.Add(e); }
      }
    } catch { }
  }

  // Carry over games and settings saved by earlier versions
  static void Import() {
    var app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    Program.Try(() => { var f = Path.Combine(app, "GameHub.txt"); if (File.Exists(f)) Added.AddRange(File.ReadAllLines(f).Select(l => l.Trim()).Where(l => l != "")); });
    Program.Try(() => { var f = Path.Combine(app, "GameHubCity2.txt"); if (File.Exists(f)) City = File.ReadAllText(f).Trim(); });
    AutoClose = !File.Exists(Path.Combine(app, "NetbeastKeepLaunchers.txt"));
    Save();
  }

  public static void Save() {
    try {
      var lines = new List<string> { "city=" + City, "autoClose=" + (AutoClose ? "1" : "0"), "skipIntro=" + (SkipIntro ? "1" : "0"), "introMusic=" + (IntroMusic ? "1" : "0"), "checkUpdates=" + (CheckUpdates ? "1" : "0"), "showNews=" + (ShowNews ? "1" : "0"), "driveRescan=" + (DriveRescan ? "1" : "0"), "controller=" + (Controller ? "1" : "0"), "epicDirect=" + (EpicDirect ? "1" : "0"), "theme=" + Theme, "accent=" + Accent, "priority=" + Priority, "monitor=" + Monitor, "lastBounds=" + LastBounds, "hidden=" + string.Join(",", Hidden.ToArray()) };
      lines.AddRange(Added.Distinct(StringComparer.OrdinalIgnoreCase).Select(a => "added=" + a));
      lines.AddRange(Emulators.Select(e => "emu=" + e.Save()));
      File.WriteAllLines(file, lines.ToArray());
    } catch { }
  }
}

static class Theme {
  public static Color Bg = Color.FromArgb(13, 14, 20);
  public static Color Panel = Color.FromArgb(22, 24, 33);
  public static Color PanelHi = Color.FromArgb(34, 37, 51);
  public static Color Line = Color.FromArgb(44, 47, 63);
  public static Color Accent = Color.FromArgb(112, 92, 255);
  public static Color Cyan = Color.FromArgb(0, 214, 255);
  public static readonly Color Gold = Color.FromArgb(255, 196, 40);
  public static readonly Color Dim = Color.FromArgb(140, 146, 168);

  static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
  public static Font Font(float size, FontStyle style = FontStyle.Regular) {
    var key = size + "/" + style;
    Font f;
    lock (fonts) if (!fonts.TryGetValue(key, out f)) fonts[key] = f = new Font("Segoe UI", size, style);
    return f;
  }

  public static GraphicsPath Round(RectangleF r, float radius) {
    var p = new GraphicsPath();
    float d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
    p.AddArc(r.X, r.Y, d, d, 180, 90);
    p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
    p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
    p.CloseFigure();
    return p;
  }

  public static Color StoreColor(string store) {
    switch (store) {
      case "Steam": return Color.FromArgb(28, 88, 150);
      case "Epic": return Color.FromArgb(70, 72, 86);
      case "Rockstar": return Color.FromArgb(196, 130, 16);
      case "GOG": return Color.FromArgb(120, 40, 160);
      case "Ubisoft": return Color.FromArgb(40, 70, 190);
      case "EA": return Color.FromArgb(200, 45, 60);
      case "Battle.net": return Color.FromArgb(0, 135, 215);
      case "Emulators": return Color.FromArgb(0, 150, 136);
      default: return Accent;
    }
  }

  // A flat button that matches the dark theme
  public static Button FlatButton(string text, int width, int height) {
    var b = new Button { Text = text, Width = width, Height = height, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
      BackColor = Panel, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0), Font = Font(10) };
    b.FlatAppearance.BorderSize = 0;
    b.FlatAppearance.MouseOverBackColor = PanelHi;
    b.FlatAppearance.MouseDownBackColor = Accent;
    return b;
  }

  public static void Placeholder(TextBox box, string text) {
    box.HandleCreated += delegate { Program.Try(() => Native.SendMessage(box.Handle, 0x1501, (IntPtr)1, text)); };
  }
}

static class Web {
  static Web() { Program.Try(() => ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072); } // TLS 1.2

  public static WebClient Client() {
    var w = new WebClient { Encoding = System.Text.Encoding.UTF8 };
    w.Headers[HttpRequestHeader.UserAgent] = "Netbeast";
    return w;
  }
  public static string Get(string url) { using (var w = Client()) return w.DownloadString(url); }
  public static byte[] Bytes(string url) { using (var w = Client()) return w.DownloadData(url); }
}

static class Json {
  public static string Text(string json, string key) {
    var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
    if (!m.Success) return "";
    try { return Regex.Unescape(m.Groups[1].Value); } catch { return m.Groups[1].Value; }
  }
  public static string Number(string json, string key) {
    return Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?[\\d.]+)").Groups[1].Value;
  }
  public static bool True(string json, string key) {
    return Regex.IsMatch(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*true", RegexOptions.IgnoreCase);
  }
  // Flat objects (no nested braces) that contain the given key
  public static IEnumerable<string> Objects(string json, string key) {
    foreach (Match m in Regex.Matches(json, "\\{(?:\"(?:\\\\.|[^\"\\\\])*\"|[^{}\"])*\\}"))
      if (m.Value.Contains("\"" + key + "\"")) yield return m.Value;
  }
}

static class Native {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)]
  public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
  [DllImport("kernel32.dll")]
  public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

  [StructLayout(LayoutKind.Sequential)]
  public class MemoryStatus {
    public uint Length = 64, Load;
    public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
  }
  [DllImport("kernel32.dll")]
  public static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus status);

  [DllImport("dwmapi.dll")]
  static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

  // Black title bar with white text (Windows 11); dark title bar on Windows 10
  public static void BlackTitleBar(Form f) {
    if (Program.Linux) return;                 // the desktop draws title bars on Linux
    f.HandleCreated += delegate {
      Program.Try(() => {
        int on = 1;
        if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);   // dark mode
        int black = 0x000000, white = 0xFFFFFF;
        DwmSetWindowAttribute(f.Handle, 35, ref black, 4);     // caption colour
        DwmSetWindowAttribute(f.Handle, 36, ref white, 4);     // caption text colour
      });
    };
  }

  [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
  static extern int SHDefExtractIcon(string iconFile, int index, uint flags, out IntPtr large, out IntPtr small, uint size);
  [DllImport("user32.dll")]
  static extern bool DestroyIcon(IntPtr icon);

  // The program's own icon at a large size (falls back to the small one)
  public static Bitmap BigIcon(string exe) {
    try {
      IntPtr large, small;
      if (SHDefExtractIcon(exe, 0, 0, out large, out small, 256 | (16 << 16)) == 0 && large != IntPtr.Zero) {
        try { using (var ic = Icon.FromHandle(large)) return ic.ToBitmap(); }
        finally { DestroyIcon(large); if (small != IntPtr.Zero) DestroyIcon(small); }
      }
    } catch { }
    try { using (var ic = Icon.ExtractAssociatedIcon(exe)) return ic.ToBitmap(); } catch { return null; }
  }
}

// NVIDIA's driver library, used for GPU temperature, load and memory size
static class Nvml {
  [StructLayout(LayoutKind.Sequential)] struct Util { public uint Gpu, Memory; }
  [StructLayout(LayoutKind.Sequential)] struct Mem { public ulong Total, Free, Used; }
  [DllImport("nvml.dll")] static extern int nvmlInit_v2();
  [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
  [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
  [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Util util);
  [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Mem mem);

  static IntPtr device; static bool tried, ok;
  static readonly object gate = new object();

  static bool Ready() {
    lock (gate) {
      if (!tried) {
        tried = true;
        try { ok = nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out device) == 0; } catch { ok = false; }
      }
      return ok;
    }
  }
  public static int Temperature() { uint t; try { return Ready() && nvmlDeviceGetTemperature(device, 0, out t) == 0 ? (int)t : -1; } catch { return -1; } }
  public static int Load() { Util u; try { return Ready() && nvmlDeviceGetUtilizationRates(device, out u) == 0 ? (int)u.Gpu : -1; } catch { return -1; } }
  public static double MemoryGB() { Mem m; try { return Ready() && nvmlDeviceGetMemoryInfo(device, out m) == 0 ? m.Total / 1073741824.0 : 0; } catch { return 0; } }
}
