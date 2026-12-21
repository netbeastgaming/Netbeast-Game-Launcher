// Netbeast - main window
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

class MainForm : Form {
  static readonly string[] stores = new[] { "All" }.Concat(Library.Launchers).Concat(new[] { "Added" }).ToArray();

  readonly SynchronizationContext ui = Program.Ui ?? new WindowsFormsSynchronizationContext();
  readonly EventWaitHandle wake;
  readonly bool startHidden;
  bool firstShow = true, exiting, toldAboutTray;
  public bool JustUpdated;

  List<Game> games = new List<Game>();
  string filter = "All";
  bool scanning, sampleMode;
  int scanRound;

  readonly Dictionary<string, Button> tabs = new Dictionary<string, Button>();
  readonly Dictionary<string, int> counts = new Dictionary<string, int>();
  readonly GameGrid grid = new GameGrid();
  readonly TextBox search = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Font = Theme.Font(12) };
  readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 30, ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(22, 0, 0, 0) };
  readonly Label empty = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleCenter, Font = Theme.Font(12), Visible = false };
  readonly MonitorBar monitor = new MonitorBar();
  readonly WeatherCard weather = new WeatherCard();
  readonly NotifyIcon tray = new NotifyIcon { Text = "Netbeast" };
  readonly ToolTip tips = new ToolTip();
  readonly System.Windows.Forms.Timer statsTimer = new System.Windows.Forms.Timer { Interval = 2000 };
  int statsBusy;

  public MainForm(bool hidden, EventWaitHandle wakeHandle) {
    startHidden = hidden; wake = wakeHandle;
    Text = "Netbeast " + Program.Version; Size = new Size(1200, 820); MinimumSize = new Size(860, 680);
    StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Bg; ForeColor = Color.White;
    Font = Theme.Font(10); DoubleBuffered = true;
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));

    var side = BuildSidebar();
    var top = BuildTopBar();
    var content = new Panel { Dock = DockStyle.Fill };
    content.Controls.Add(grid); content.Controls.Add(empty); content.Controls.Add(status);
    // docked controls are laid out from the last added to the first
    Controls.Add(content); Controls.Add(top); Controls.Add(side); Controls.Add(monitor);

    BuildTray();
    Startup.RefreshPath();
    statsTimer.Tick += delegate { ReadStats(); };
  }

  // ---------- layout ----------
  Control BuildSidebar() {
    var side = new Panel { Dock = DockStyle.Left, Width = 224, BackColor = Theme.Panel, Padding = new Padding(16, 16, 16, 16) };
    var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
    flow.Controls.Add(new Logo { Margin = new Padding(0, 0, 0, 18) });
    foreach (var s in stores) {
      var name = s;
      var b = Theme.FlatButton(s == "All" ? "All games" : s, 186, 34);
      b.Margin = new Padding(0, 0, 0, 3);
      b.Click += delegate { filter = name; ShowGames(); };
      b.Paint += (o, e) => {
        int n; if (!counts.TryGetValue(name, out n)) return;
        using (var brush = new SolidBrush(filter == name ? Color.White : Theme.Dim))
        using (var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
          e.Graphics.DrawString(n.ToString(), Theme.Font(9, FontStyle.Bold), brush, new RectangleF(0, 0, b.Width - 14, b.Height), right);
      };
      tabs[s] = b; flow.Controls.Add(b);
    }
    var add = Theme.FlatButton("+  Add a game", 186, 34); add.Margin = new Padding(0, 18, 0, 3); add.Click += delegate { AddGame(); };
    var rescan = Theme.FlatButton("\u21BB  Rescan library", 186, 34); rescan.Margin = new Padding(0, 0, 0, 3); rescan.Click += delegate { Rescan(); };
    var settings = Theme.FlatButton("\u2699  Settings", 186, 34); settings.Click += delegate { OpenSettings(); };
    flow.Controls.Add(add); flow.Controls.Add(rescan); flow.Controls.Add(settings);
    weather.Dock = DockStyle.Bottom;
    tips.SetToolTip(weather, "Click to open settings");
    weather.Click += delegate { OpenSettings(); };
    side.Controls.Add(flow); side.Controls.Add(weather);
    return side;
  }

  Control BuildTopBar() {
    var top = new Panel { Dock = DockStyle.Top, Height = 74, Padding = new Padding(22, 18, 22, 14) };
    var box = new Panel { Dock = DockStyle.Fill, BackColor = Theme.PanelHi, Padding = new Padding(14, 9, 10, 4) };
    search.BackColor = Theme.PanelHi; search.ForeColor = Color.White;
    Theme.Placeholder(search, "Search your games");
    search.TextChanged += delegate { ShowGames(); };
    box.Controls.Add(search);
    top.Controls.Add(box);
    return top;
  }

  void OpenSettings() { SettingsWindow.Open(this, () => weather.CityChanged(), () => { ShowGames(); Rescan(true); }); }

  void BuildTray() {
    tray.Icon = Icon ?? SystemIcons.Application;
    tray.ContextMenuStrip = new ContextMenuStrip { Renderer = new DarkMenu() };
    tray.ContextMenuStrip.Items.Add("Open Netbeast", null, delegate { ShowFromTray(); });
    tray.ContextMenuStrip.Items.Add("Exit", null, delegate { exiting = true; Close(); });
    tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) ShowFromTray(); };
    tray.BalloonTipClicked += delegate { ShowFromTray(); if (!JustUpdated) OpenSettings(); };
    tray.Visible = true;
  }

  // ---------- window life ----------
  protected override void SetVisibleCore(bool value) {
    if (firstShow) {
      firstShow = false;
      if (startHidden) { if (!IsHandleCreated) CreateHandle(); value = false; }
    }
    base.SetVisibleCore(value);
  }

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    if (statsTimer.Enabled) return; // only once
    statsTimer.Start();
    ReadStats();
    ThreadPool.QueueUserWorkItem(delegate { var s = SystemInfo.Specs(); ui.Post(delegate { monitor.SetSpecs(s); }, null); });
    weather.RefreshWeather();
    Rescan();
    if (JustUpdated) tray.ShowBalloonTip(4000, "Netbeast updated", "You're now on version " + Program.Version + ".", ToolTipIcon.Info);
    else if (Settings.CheckUpdates && !sampleMode) ThreadPool.QueueUserWorkItem(delegate {
      Thread.Sleep(5000);
      Updater.Release r = null;
      try { r = Updater.CheckNewer(); } catch { }
      if (r != null) ui.Post(delegate {
        status.Text = "Netbeast " + r.Version + " is available \u2014 open Settings to install it";
        tray.ShowBalloonTip(6000, "Update available", "Netbeast " + r.Version + " is ready. Click here to open Settings and install it.", ToolTipIcon.Info);
      }, null);
    });
    var listener = new Thread(() => { while (true) { wake.WaitOne(); ui.Post(delegate { ShowFromTray(); }, null); } }) { IsBackground = true };
    listener.Start();
  }

  protected override void OnFormClosing(FormClosingEventArgs e) {
    if (e.CloseReason == CloseReason.UserClosing && !exiting) {
      e.Cancel = true; Hide();
      if (!toldAboutTray) {
        toldAboutTray = true;
        tray.ShowBalloonTip(3000, "Netbeast is still running", "Click the icon here to open it. Right-click it to exit.", ToolTipIcon.Info);
      }
      return;
    }
    base.OnFormClosing(e);
  }

  protected override void OnFormClosed(FormClosedEventArgs e) {
    tray.Visible = false; tray.Dispose(); statsTimer.Dispose();
    base.OnFormClosed(e);
  }

  void ShowFromTray() {
    Show();
    if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
    Activate();
  }

  // ---------- stats ----------
  void ReadStats() {
    if (Interlocked.Exchange(ref statsBusy, 1) == 1) return;
    ThreadPool.QueueUserWorkItem(delegate {
      Snapshot s = null;
      try { s = SystemInfo.Read(); } catch { }
      ui.Post(delegate { statsBusy = 0; if (s != null) monitor.Display(s); }, null);
    });
  }

  // ---------- games ----------
  void Rescan(bool force = false) {
    if ((scanning && !force) || sampleMode) return;
    scanning = true;
    int round = ++scanRound;
    status.Text = "Scanning your library...";
    ShowGames();
    ThreadPool.QueueUserWorkItem(delegate {
      List<Game> list;
      try { list = Library.Scan(); } catch { list = new List<Game>(); }
      ui.Post(delegate { if (round != scanRound) return; scanning = false; games = list; ShowGames(); }, null);
      foreach (var g in list) {
        if (round != scanRound) return;
        Library.LoadArt(g);
        if (g.Cover != null || g.Logo != null) { var game = g; ui.Post(delegate { grid.Repaint(game); }, null); }
      }
    });
  }

  void ShowGames() {
    if (InvokeRequired) { BeginInvoke((Action)ShowGames); return; }
    counts.Clear();
    counts["All"] = games.Count(g => !Settings.Hidden.Contains(g.Store));
    foreach (var s in stores.Skip(1)) counts[s] = games.Count(g => g.Store == s);
    if (filter != "All" && (Settings.Hidden.Contains(filter) || counts[filter] == 0) && !scanning) filter = "All";
    foreach (var kv in tabs) {
      kv.Value.Visible = kv.Key == "All" || (!Settings.Hidden.Contains(kv.Key) && counts[kv.Key] > 0);
      kv.Value.BackColor = kv.Key == filter ? Theme.Accent : Theme.Panel; kv.Value.Invalidate();
    }

    var shown = games.Where(g => !Settings.Hidden.Contains(g.Store) && (filter == "All" || g.Store == filter) &&
      g.Name.IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
    grid.SuspendLayout();
    while (grid.Controls.Count > 0) grid.Controls[0].Dispose();
    foreach (var g in shown) {
      var tile = new GameTile(g);
      tile.Play += Play;
      var menu = TileMenu(g);
      tile.ContextMenuStrip = menu;
      tile.Disposed += delegate { menu.Dispose(); };
      tips.SetToolTip(tile, g.Name + (g.NoLauncher ? "\n\u2605 Likely runs without its launcher" : ""));
      grid.Controls.Add(tile);
    }
    grid.ResumeLayout();

    empty.Visible = shown.Count == 0;
    grid.Visible = !empty.Visible;
    empty.Text = scanning ? "Scanning your library..." : games.Count == 0 ? "No games found yet.\nUse \u201C+ Add a game\u201D to add one." : "No games match.";
    if (!scanning)
      status.Text = games.Count + " games   \u00B7   " + (Library.EpicNote != "" ? Library.EpicNote + "   \u00B7   " : "") + "\u2605 = likely runs without its launcher   \u00B7   right-click a game for more";
  }

  ContextMenuStrip TileMenu(Game g) {
    var m = new ContextMenuStrip { Renderer = new DarkMenu() };
    m.Items.Add("\u25B6  Play", null, delegate { BeginInvoke((Action)(() => Play(g))); });
    if (g.Store == "Steam")
      m.Items.Add("\uD83C\uDFC6  Achievements", null, delegate { BeginInvoke((Action)(() => AchievementsWindow.Open(this, g))); });
    if (g.Folder != null)
      m.Items.Add("\uD83D\uDCC1  Open install folder", null, delegate { Program.Try(() => Program.Open(g.Folder)); });
    if (g.Store == "Added")
      m.Items.Add("\u2716  Remove from Netbeast", null, delegate {
        BeginInvoke((Action)(() => {
          Settings.Added.RemoveAll(a => a.Equals(g.Target, StringComparison.OrdinalIgnoreCase));
          Settings.Save(); games.Remove(g); ShowGames();
        }));
      });
    return m;
  }

  void Play(Game g) {
    using (var a = new LaunchAnimation(g)) a.ShowDialog(this);
    try {
      var dir = File.Exists(g.Target) ? Path.GetDirectoryName(g.Target) : null;
      if (Program.Linux) {
        if (g.Target.Contains("://")) Program.Open(g.Target);                       // steam:// and heroic:// links
        else if (g.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))         // Windows game added by hand
          Process.Start(new ProcessStartInfo("wine", "\"" + g.Target + "\" " + g.Args) { UseShellExecute = false, WorkingDirectory = dir ?? "" });
        else Process.Start(new ProcessStartInfo(g.Target, g.Args) { UseShellExecute = false, WorkingDirectory = dir ?? "" });
      } else {
        var p = new ProcessStartInfo(g.Target, g.Args) { UseShellExecute = true };
        if (dir != null) p.WorkingDirectory = dir;
        Process.Start(p);
      }
      status.Text = "Started " + g.Name;
      LauncherCloser.Watch(g);
    } catch (Exception x) {
      MessageBox.Show(this, x.Message, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
  }

  void AddGame() {
    using (var d = new OpenFileDialog { Title = "Choose a game's program file", Filter = Program.Linux ? "All files|*" : "Programs (*.exe)|*.exe" }) {
      if (d.ShowDialog(this) != DialogResult.OK) return;
      if (Settings.Added.Any(a => a.Equals(d.FileName, StringComparison.OrdinalIgnoreCase))) return;
      Settings.Added.Add(d.FileName); Settings.Save();
      var g = new Game { Name = Path.GetFileNameWithoutExtension(d.FileName), Store = "Added", Target = d.FileName, Folder = Path.GetDirectoryName(d.FileName) };
      games.Add(g);
      games = games.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
      ShowGames();
      ThreadPool.QueueUserWorkItem(delegate { Library.LoadArt(g); ui.Post(delegate { grid.Repaint(g); }, null); });
    }
  }

  // Test hook: show a ready-made list without scanning
  internal void ShowSample(List<Game> list) { sampleMode = true; scanRound++; statsTimer.Stop(); games = list; scanning = false; ShowGames(); }
}

class GameGrid : FlowLayoutPanel {
  public GameGrid() {
    Dock = DockStyle.Fill; AutoScroll = true; Padding = new Padding(13, 4, 13, 10); DoubleBuffered = true;
  }
  public void Repaint(Game g) {
    if (InvokeRequired) { BeginInvoke((Action)(() => Repaint(g))); return; }
    foreach (Control c in Controls) { var t = c as GameTile; if (t != null && t.Game == g) t.Invalidate(); }
  }
}

class Logo : Control {
  public Logo() { Size = new Size(192, 48); DoubleBuffered = true; }
  protected override void OnPaint(PaintEventArgs e) {
    try {
      var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
      g.Clear(Theme.Panel);
      var badge = new RectangleF(0, 3, 36, 36);
      using (var p = Theme.Round(badge, 9)) using (var b = new LinearGradientBrush(badge, Theme.Accent, Color.FromArgb(160, 80, 255), 45f)) g.FillPath(b, p);
      using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        g.DrawString("N", Theme.Font(17, FontStyle.Bold), Brushes.White, new RectangleF(badge.X, badge.Y + 1, badge.Width, badge.Height), mid);
      g.DrawString("NETBEAST", Theme.Font(15, FontStyle.Bold), Brushes.White, 44, 0);
      using (var dim = new SolidBrush(Theme.Dim)) g.DrawString("Version " + Program.Version, Theme.Font(8.5f), dim, 46, 27);
    } catch { }
  }
}

class DarkMenu : ToolStripProfessionalRenderer {
  public DarkMenu() : base(new DarkColors()) { }
  protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = Color.White; base.OnRenderItemText(e); }
  class DarkColors : ProfessionalColorTable {
    public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
    public override Color MenuBorder { get { return Theme.Line; } }
    public override Color MenuItemBorder { get { return Theme.Accent; } }
    public override Color MenuItemSelected { get { return Theme.PanelHi; } }
    public override Color MenuItemSelectedGradientBegin { get { return Theme.PanelHi; } }
    public override Color MenuItemSelectedGradientEnd { get { return Theme.PanelHi; } }
    public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
    public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
    public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
    public override Color SeparatorDark { get { return Theme.Line; } }
  }
}
