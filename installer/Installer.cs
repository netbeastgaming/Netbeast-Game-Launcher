// Netbeast Setup - a small, self-contained installer. It carries Netbeast.exe inside it and, when run, copies it to a
// per-user folder (no administrator rights needed), makes Start Menu and optional Desktop shortcuts, registers an
// uninstaller in "Apps & features", and can turn on Start with Windows. Running it with /uninstall removes all of that,
// and /quiet installs without a window (winget uses that).
// Written as its own tiny .NET app so people need nothing else installed to use it.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

static class Setup {
  const string AppName = "Netbeast Gaming Launcher";
  const string Publisher = "Netbeast Gaming Launcher";
  const string RunName = "Netbeast";                 // the Run-registry value name the app itself reads/writes \u2014 must match
  const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Netbeast Gaming Launcher";
  const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

  static string Version() {
    try { using (var st = typeof(Setup).Assembly.GetManifestResourceStream("version.txt")) using (var r = new StreamReader(st)) return r.ReadToEnd().Trim(); }
    catch { return ""; }
  }
  static string DefaultDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName); } }
  static string DataDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName); } }

  [STAThread]
  static void Main(string[] args) {
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    if (args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase))) { Uninstaller.Run(args); return; }
    if (args.Any(a => a.Equals("/quiet", StringComparison.OrdinalIgnoreCase))) { Environment.Exit(Quiet(args)); return; }
    Application.Run(new InstallForm());
  }

  // Without a window, for winget and scripts: /quiet, and /dir "folder" for another place. 0: done. 1: it failed (the reason goes to the output)
  // An update keeps what was picked before: the folder, the Desktop shortcut and Start with Windows
  static int Quiet(string[] args) {
    try {
      string had = null; bool starts = false;
      Try(() => { using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey)) if (k != null) had = k.GetValue("InstallLocation") as string; });
      Try(() => { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) starts = k != null && k.GetValue(RunName) != null; });
      var dir = Uninstaller.Arg(args, "/dir");
      if (string.IsNullOrWhiteSpace(dir)) dir = string.IsNullOrWhiteSpace(had) ? DefaultDir : had;
      bool desktop = string.IsNullOrWhiteSpace(had) || File.Exists(DesktopLink);
      Install(Path.GetFullPath(dir), desktop, starts);
      if (!WebView2Installed()) Try(InstallWebView2);
      return 0;
    } catch (Exception x) { Console.Error.WriteLine("Couldn't install: " + x.Message); return 1; }
  }
  static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"); } }

  // ---------- installing ----------
  public static void Install(string dir, bool desktop, bool startWithWindows) {
    Directory.CreateDirectory(dir);
    var exe = Path.Combine(dir, "Netbeast.exe");
    // if Netbeast is running from this folder, it can't be overwritten: stop it first
    StopRunning(exe);
    using (var st = typeof(Setup).Assembly.GetManifestResourceStream("Netbeast.exe"))
    using (var f = File.Create(exe)) st.CopyTo(f);

    // the uninstaller is a copy of this setup program, kept beside Netbeast
    var uninst = Path.Combine(dir, "uninstall.exe");
    File.Copy(Assembly.GetEntryAssembly().Location, uninst, true);

    // Start Menu shortcut (and optional Desktop shortcut)
    var start = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    Shortcut(Path.Combine(start, AppName + ".lnk"), exe, dir, "Your game hub");
    var deskLnk = DesktopLink;
    if (desktop) Shortcut(deskLnk, exe, dir, "Your game hub"); else Try(() => File.Delete(deskLnk));

    // Start with Windows (the same entry Netbeast itself writes)
    using (var run = Registry.CurrentUser.CreateSubKey(RunKey)) {
      if (startWithWindows) run.SetValue(RunName, "\"" + exe + "\" /tray");
      else run.DeleteValue(RunName, false);
    }

    // show up in Settings > Apps (Apps & features), per-user
    using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey)) {
      k.SetValue("DisplayName", AppName);
      k.SetValue("DisplayVersion", Version());
      k.SetValue("Publisher", Publisher);
      k.SetValue("DisplayIcon", exe);
      k.SetValue("InstallLocation", dir);
      k.SetValue("UninstallString", "\"" + uninst + "\" /uninstall");
      k.SetValue("QuietUninstallString", "\"" + uninst + "\" /uninstall /quiet");
      k.SetValue("NoModify", 1, RegistryValueKind.DWord);
      k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
      try { k.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord); } catch { }
      k.SetValue("URLInfoAbout", "https://github.com/netbeastgaming/Netbeast-Game-Launcher");
    }
  }

  // Makes a Windows shortcut (.lnk) through Windows Script Host, so no extra libraries are needed
  static void Shortcut(string lnkPath, string target, string workingDir, string desc) {
    Try(() => {
      var t = Type.GetTypeFromProgID("WScript.Shell");
      object shell = Activator.CreateInstance(t);
      object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
      var lt = lnk.GetType();
      lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
      lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { workingDir });
      lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { target + ",0" });
      lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { desc });
      lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
    });
  }

  static void StopRunning(string exe) {
    Try(() => {
      foreach (var p in Process.GetProcessesByName("Netbeast")) {
        try { if (string.Equals(p.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase)) { p.CloseMainWindow(); if (!p.WaitForExit(4000)) p.Kill(); p.WaitForExit(4000); } } catch { }
        finally { p.Dispose(); }
      }
    });
  }

  public static bool WebView2Installed() {
    foreach (var where in new[] {
      @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
      @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" }) {
      foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser }) {
        try { using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
              using (var k = root.OpenSubKey(where)) { var v = k == null ? null : k.GetValue("pv") as string; if (!string.IsNullOrEmpty(v) && v != "0.0.0.0") return true; } } catch { }
      }
    }
    return false;
  }

  static void Try(Action a) { try { a(); } catch { } }

  // Downloads Microsoft's official WebView2 Evergreen bootstrapper and installs it silently (no admin needed).
  // Used only when the runtime is missing; throws on failure so the caller can fall back to a note.
  public static void InstallWebView2() {
    var tmp = Path.Combine(Path.GetTempPath(), "MicrosoftEdgeWebview2Setup.exe");
    try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
    using (var wc = new WebClient()) wc.DownloadFile("https://go.microsoft.com/fwlink/p/?LinkId=2124703", tmp);
    using (var p = Process.Start(new ProcessStartInfo(tmp, "/silent /install") { UseShellExecute = true }))
      if (p != null) p.WaitForExit();
    Try(() => File.Delete(tmp));
  }

  // ---------- the install window ----------
  class InstallForm : Form {
    static readonly Color Bg = Color.FromArgb(18, 19, 26), Panel = Color.FromArgb(28, 30, 40), Accent = Color.FromArgb(124, 92, 255), Dim = Color.FromArgb(150, 156, 174);
    readonly TextBox dirBox;
    readonly CheckBox desktop, startWith, launch;
    readonly Label status;
    readonly Button install;

    public InstallForm() {
      Text = AppName + " Setup"; ClientSize = new Size(500, 340); FormBorderStyle = FormBorderStyle.FixedDialog;
      StartPosition = FormStartPosition.CenterScreen; MaximizeBox = false; BackColor = Bg; ForeColor = Color.White; Font = new Font("Segoe UI", 9.75f);
      Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));

      var logo = LoadLogo();
      if (logo != null) { var pic = new PictureBox { Image = logo, SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(24, 20), Size = new Size(56, 56) }; Controls.Add(pic); }
      Controls.Add(new Label { Text = "Install " + AppName, Location = new Point(92, 24), AutoSize = true, Font = new Font("Segoe UI", 16f, FontStyle.Bold) });
      Controls.Add(new Label { Text = "Version " + Version() + "  \u00B7  your game hub", Location = new Point(94, 56), AutoSize = true, ForeColor = Dim });

      Controls.Add(new Label { Text = "Install to", Location = new Point(24, 100), AutoSize = true, ForeColor = Dim });
      dirBox = new TextBox { Location = new Point(24, 122), Width = 360, Text = DefaultDir, BackColor = Panel, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
      var browse = Flat("Browse\u2026", 88, 26); browse.Location = new Point(388, 121);
      browse.Click += delegate { using (var d = new FolderBrowserDialog { Description = "Choose where to install " + AppName, SelectedPath = dirBox.Text }) if (d.ShowDialog(this) == DialogResult.OK) dirBox.Text = Path.Combine(d.SelectedPath, AppName); };
      Controls.Add(dirBox); Controls.Add(browse);

      desktop = Check("Create a Desktop shortcut", 158, true);
      startWith = Check("Start " + AppName + " when I sign in to Windows", 186, false);
      launch = Check("Launch " + AppName + " when setup finishes", 214, true);
      Controls.Add(desktop); Controls.Add(startWith); Controls.Add(launch);

      status = new Label { Location = new Point(24, 252), Size = new Size(460, 36), ForeColor = Dim };
      Controls.Add(status);

      install = Flat("Install", 130, 38); install.Location = new Point(24, 290); install.BackColor = Accent;
      var cancel = Flat("Cancel", 100, 38); cancel.Location = new Point(164, 290); cancel.BackColor = Panel;
      install.Click += delegate { DoInstall(); };
      cancel.Click += delegate { Close(); };
      Controls.Add(install); Controls.Add(cancel);
    }

    void DoInstall() {
      var dir = dirBox.Text.Trim();
      if (dir.Length < 3) { status.ForeColor = Color.FromArgb(255, 150, 150); status.Text = "Choose a folder to install to."; return; }
      install.Enabled = false; status.ForeColor = Dim; status.Text = "Installing\u2026";
      bool d = desktop.Checked, sw = startWith.Checked, run = launch.Checked;
      System.Threading.ThreadPool.QueueUserWorkItem(delegate {
        string err = null;
        try { Install(dir, d, sw); } catch (Exception x) { err = x.Message; }
        // if the WebView2 Runtime is missing (needed for Spotify, GOG, YouTube & Rumble), fetch and install it silently
        bool wvFailed = false;
        if (err == null && !WebView2Installed()) {
          BeginInvoke((Action)(() => { status.Text = "Getting the Microsoft WebView2 Runtime (for Spotify, GOG & YouTube)\u2026"; }));
          try { InstallWebView2(); } catch { wvFailed = true; }
        }
        BeginInvoke((Action)(() => {
          if (err != null) {
            install.Enabled = true; status.ForeColor = Color.FromArgb(255, 150, 150);
            status.Text = "Couldn't install: " + err;
            return;
          }
          status.ForeColor = Color.FromArgb(120, 210, 120);
          status.Text = "Installed to " + dir + (wvFailed ? "\n(Couldn't add the Microsoft WebView2 Runtime \u2014 install it for the Spotify, GOG & YouTube features.)" : "");
          if (run) Try(() => Process.Start(new ProcessStartInfo(Path.Combine(dir, "Netbeast.exe")) { UseShellExecute = true, WorkingDirectory = dir }));
          var close = new Timer { Interval = run ? 600 : 2500 }; close.Tick += delegate { close.Stop(); Close(); }; close.Start();
        }));
      });
    }

    static Image LoadLogo() {
      Image img = null;
      Try(() => { using (var st = typeof(Setup).Assembly.GetManifestResourceStream("netbeast-logo.png")) if (st != null) img = Image.FromStream(st); });
      if (img == null) Try(() => { using (var ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath)) img = ic.ToBitmap(); });
      return img;
    }
    static Button Flat(string text, int w, int h) {
      var b = new Button { Text = text, Size = new Size(w, h), FlatStyle = FlatStyle.Flat, BackColor = Panel, ForeColor = Color.White, Font = new Font("Segoe UI", 9.75f, FontStyle.Bold), Cursor = Cursors.Hand };
      b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 50, 64);
      return b;
    }
    CheckBox Check(string text, int y, bool on) { return new CheckBox { Text = text, Checked = on, Location = new Point(24, y), AutoSize = true, ForeColor = Color.White, Cursor = Cursors.Hand }; }
  }

  // ---------- uninstalling ----------
  static class Uninstaller {
    public static void Run(string[] args) {
      bool quiet = args.Any(a => a.Equals("/quiet", StringComparison.OrdinalIgnoreCase));
      string fromDir = Arg(args, "/dir");
      // When run from inside the install folder, copy out to Temp and relaunch, so we can delete the folder (and ourselves)
      if (fromDir == null) {
        var selfDir = Path.GetDirectoryName(Assembly.GetEntryAssembly().Location);
        if (!quiet && MessageBox.Show("Remove " + AppName + " and its shortcuts from this PC?", "Uninstall " + AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var temp = Path.Combine(Path.GetTempPath(), "netbeast-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
        try {
          File.Copy(Assembly.GetEntryAssembly().Location, temp, true);
          var a = "/uninstall /dir \"" + selfDir + "\"" + (quiet ? " /quiet" : "");
          Process.Start(new ProcessStartInfo(temp, a) { UseShellExecute = false });
        } catch (Exception x) { if (!quiet) MessageBox.Show("Couldn't start the uninstaller: " + x.Message, "Uninstall " + AppName); }
        return;
      }
      // running from Temp now: wait for the original to exit, then remove everything
      System.Threading.Thread.Sleep(1200);
      Try(() => StopRunning(Path.Combine(fromDir, "Netbeast.exe")));

      var start = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
      Try(() => File.Delete(Path.Combine(start, AppName + ".lnk")));
      Try(() => File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk")));
      Try(() => { using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (run != null) run.DeleteValue(RunName, false); });
      Try(() => { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true)) if (k != null) k.DeleteValue(RunName, false); });
      Try(() => Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false));

      DeleteFolder(fromDir);

      bool keepData = true;
      if (!quiet) keepData = MessageBox.Show("Also delete your " + AppName + " settings and saved data?\n\n" + DataDir, "Uninstall " + AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes;
      if (!keepData) DeleteFolder(DataDir);

      if (!quiet) MessageBox.Show(AppName + " has been removed.", "Uninstall " + AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    static void DeleteFolder(string dir) {
      for (int i = 0; i < 10; i++) {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); return; }
        catch { System.Threading.Thread.Sleep(500); }
      }
    }
    public static string Arg(string[] args, string name) {
      for (int i = 0; i < args.Length - 1; i++) if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
      return null;
    }
  }
}
