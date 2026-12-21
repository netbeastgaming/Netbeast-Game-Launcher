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
  string driveFilter;               // show only games on this drive
  // controller
  readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 16 };
  Pad padBefore; int padRepeat; int selected = -1; bool padUsed, searchByPad;
  ContextMenuStrip padMenu;
  string driveSignature;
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
  readonly NewsTicker ticker = new NewsTicker();
  readonly NowPlayingBar nowPlaying = new NowPlayingBar();
  readonly NotifyIcon tray = new NotifyIcon { Text = "Netbeast" };
  readonly ToolTip tips = new ToolTip();
  readonly System.Windows.Forms.Timer statsTimer = new System.Windows.Forms.Timer { Interval = 2000 };
  int statsBusy;

  public MainForm(bool hidden, EventWaitHandle wakeHandle) {
    startHidden = hidden; wake = wakeHandle;
    Text = "Netbeast " + Program.Version; Size = new Size(1200, 820); MinimumSize = new Size(940, 680);
    StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Bg; ForeColor = Color.White;
    Font = Theme.Font(10); DoubleBuffered = true;
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
    Native.BlackTitleBar(this);

    var side = BuildSidebar();
    var top = BuildTopBar();
    var content = new Panel { Dock = DockStyle.Fill };
    content.Controls.Add(grid); content.Controls.Add(empty); content.Controls.Add(status); content.Controls.Add(nowPlaying);
    // docked controls are laid out from the last added to the first
    Controls.Add(content); Controls.Add(top); Controls.Add(side); Controls.Add(ticker); Controls.Add(monitor);
    ticker.Visible = Settings.ShowNews;
    StartPosition = FormStartPosition.Manual;
    Program.Try(() => Displays.Place(this));

    BuildTray();
    PlayTracker.Changed += () => ui.Post(delegate { PlayChanged(); }, null);
    Startup.RefreshPath();
    statsTimer.Tick += delegate { ReadStats(); };
    var fpsTimer = new System.Windows.Forms.Timer { Interval = 200 };
    int fpsBusy = 0;
    fpsTimer.Tick += delegate {
      if (Program.Linux || sampleMode || Interlocked.Exchange(ref fpsBusy, 1) == 1) return;
      ThreadPool.QueueUserWorkItem(delegate {
        try {
          var playing = FpsWatch.Current();
          string noFps = !playing.HasValue && PlayTracker.Current != null && PlayTracker.Detected && !Sensor.Running ? PlayTracker.Current.Name : null;
          monitor.ShowFps(playing.HasValue ? playing.Value.Value : -1, playing.HasValue ? playing.Value.Key.Name : null, noFps);
        } catch { }
        fpsBusy = 0;
      });
    };
    fpsTimer.Start();
    padTimer.Tick += delegate { Program.Try(PollPad); };
    padTimer.Start();
    var driveTimer = new System.Windows.Forms.Timer { Interval = 8000 };
    driveTimer.Tick += delegate { WatchDrives(); };
    driveTimer.Start();
    status.Click += delegate { if (driveFilter != null) { driveFilter = null; ShowGames(); } };
  }

  // ---------- layout ----------
  Control BuildSidebar() {
    var side = new Panel { Dock = DockStyle.Left, Width = 224, BackColor = Theme.Panel, Padding = new Padding(16, 16, 16, 16) };
    var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
    flow.Controls.Add(new Logo { Margin = new Padding(0, 0, 0, 14) });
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
    var settings = Theme.FlatButton("\u2699  Settings", 186, 34); settings.Click += delegate { OpenSettings(); }; settings.Margin = new Padding(0, 0, 0, 3);
    var drives = Theme.FlatButton("\uD83D\uDCBE  Drives & duplicates", 186, 34); drives.UseMnemonic = false; drives.Click += delegate { OpenStorage(); };
    flow.Controls.Add(add); flow.Controls.Add(rescan); flow.Controls.Add(drives); flow.Controls.Add(settings);
    weather.Dock = DockStyle.Bottom;
    tips.SetToolTip(weather, "Click to open settings");
    if (!Program.Linux) tips.SetToolTip(monitor, "For your CPU\u2019s own temperature, turn on CPU temperature in Settings. While a game is open, its FPS shows here too.");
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
    var channels = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 110, Padding = new Padding(14, 0, 0, 0), WrapContents = false };
    var twitch = new ChannelIcon("https://www.twitch.tv/netbeast", false) { Margin = new Padding(0, 0, 8, 0) };
    var discord = new ChannelIcon("https://discord.gg/TypHTbM", true) { Margin = new Padding(0) };
    tips.SetToolTip(twitch, "My Twitch \u2014 twitch.tv/netbeast");
    tips.SetToolTip(discord, "My Discord \u2014 discord.gg/TypHTbM");
    channels.Controls.Add(twitch); channels.Controls.Add(discord);
    top.Controls.Add(box);
    top.Controls.Add(channels);
    return top;
  }

  void OpenSettings() {
    SettingsWindow.Open(this, () => weather.CityChanged(), () => { ShowGames(); Rescan(true); }, ApplyNews, () => Program.Try(() => Displays.Place(this)));
  }

  void ApplyNews() {
    ticker.Visible = Settings.ShowNews;
    if (Settings.ShowNews) ticker.Start(); else ticker.Stop();
  }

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

  // Netbeast was updated but the CPU temperature / FPS helper is still the old copy
  void OfferHelperUpdate() {
    if (!Visible) {                       // started in the tray: ask once the window is opened
      EventHandler later = null;
      later = delegate { if (Visible) { VisibleChanged -= later; BeginInvoke((Action)OfferHelperUpdate); } };
      VisibleChanged += later;
      return;
    }
    var answer = MessageBox.Show(this,
      "Netbeast was updated, so its CPU temperature and FPS helper needs updating too (this makes the game FPS real time).\n\nUpdate it now? Windows will ask for permission once.",
      "Update the helper", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
    if (answer != DialogResult.Yes) { Sensor.SkipHelperUpdate(); return; }
    status.Text = "Updating the CPU temperature and FPS helper\u2026";
    ThreadPool.QueueUserWorkItem(delegate {
      string done;
      try {
        int code = Sensor.Elevated("/setup-sensor");
        done = code == 0 || code == 3 ? "Helper updated \u2014 game FPS is now real time" : "The helper update didn't finish (code " + code + "). Turn CPU temperature off and on in Settings to try again.";
      } catch (System.ComponentModel.Win32Exception x) { done = x.NativeErrorCode == 1223 ? "Helper not updated \u2014 permission wasn't given" : x.Message; }
      catch (Exception x) { done = x.Message; }
      ui.Post(delegate { status.Text = done; tray.ShowBalloonTip(5000, "Netbeast", done, ToolTipIcon.Info); }, null);
    });
  }

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    if (statsTimer.Enabled) return; // only once
    statsTimer.Start();
    ReadStats();
    ThreadPool.QueueUserWorkItem(delegate { var s = SystemInfo.Specs(); ui.Post(delegate { monitor.SetSpecs(s); }, null); });
    weather.RefreshWeather();
    if (!Program.Linux && !sampleMode) ThreadPool.QueueUserWorkItem(delegate {
      if (Sensor.HelperOutdated()) ui.Post(delegate { OfferHelperUpdate(); }, null);
      else if (!Sensor.Running && Sensor.TaskExists()) Sensor.StartTask();
    });
    if (Settings.ShowNews) ticker.Start();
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
    Program.Try(() => Displays.Remember(this));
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
      Program.Try(() => FpsWatch.Build(list));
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

    var shown = games.Where(g => !Settings.Hidden.Contains(g.Store) && (filter == "All" || g.Store == filter) && (driveFilter == null || g.Drive == driveFilter) &&
      g.Name.IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
    grid.SuspendLayout();
    while (grid.Controls.Count > 0) grid.Controls[0].Dispose();
    foreach (var g in shown) {
      var tile = new GameTile(g);
      tile.Play += Play;
      var menu = TileMenu(g);
      tile.ContextMenuStrip = menu;
      tile.Disposed += delegate { menu.Dispose(); };
      tips.SetToolTip(tile, TipFor(g));
      grid.Controls.Add(tile);
    }
    grid.ResumeLayout();
    if (padUsed) Select(shown.Count == 0 ? -1 : Math.Max(0, Math.Min(selected, shown.Count - 1)));

    empty.Visible = shown.Count == 0;
    grid.Visible = !empty.Visible;
    empty.Text = scanning ? "Scanning your library..." : games.Count == 0 ? "No games found yet.\nUse \u201C+ Add a game\u201D to add one." : "No games match.";
    status.Cursor = driveFilter != null ? Cursors.Hand : Cursors.Default;
    if (!scanning && padUsed) status.Text = PadHint;
    else if (!scanning)
      status.Text = (driveFilter != null ? "Showing games on " + Storage.Short(driveFilter) + " \u2014 click here to show all drives   \u00B7   " : "") + games.Count + " games   \u00B7   " + (Library.EpicNote != "" ? Library.EpicNote + "   \u00B7   " : "") + "\u2605 = likely runs without its launcher   \u00B7   right-click a game for more";
  }

  ContextMenuStrip TileMenu(Game g) {
    var m = new ContextMenuStrip { Renderer = new DarkMenu() };
    m.Items.Add("\u25B6  Play", null, delegate { BeginInvoke((Action)(() => Play(g))); });
    if (g.Store == "Steam")
      m.Items.Add("\uD83C\uDFC6  Achievements", null, delegate { BeginInvoke((Action)(() => AchievementsWindow.Open(this, g))); });
    if (g.Copies != null)
      m.Items.Add("\uD83D\uDCBE  " + g.Copies.Count + " copies installed \u2014 see Drives & duplicates", null, delegate { BeginInvoke((Action)OpenStorage); });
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
    if (EpicLaunch.CanTry(g)) { PlayEpic(g); return; }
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
      PlayTracker.Begin(g);
      LauncherCloser.Watch(g);
    } catch (Exception x) {
      MessageBox.Show(this, x.Message, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
  }

  void OpenStorage() {
    var chosen = StorageWindow.Open(this, games.Where(g => !Settings.Hidden.Contains(g.Store)).ToList());
    if (chosen == null) return;
    driveFilter = chosen == "" ? null : chosen;
    ShowGames();
  }

  // Notice drives being plugged in or removed
  void WatchDrives() {
    ThreadPool.QueueUserWorkItem(delegate {
      var sig = Storage.Signature();
      ui.Post(delegate {
        if (driveSignature != null && sig != driveSignature && Settings.DriveRescan && !sampleMode) {
          if (driveFilter != null && !sig.Split(',').Any(d => d.Equals(driveFilter, StringComparison.OrdinalIgnoreCase) || driveFilter.StartsWith(d))) driveFilter = null;
          status.Text = "A drive was connected or removed \u2014 rescanning your library...";
          Rescan(true);
        }
        driveSignature = sig;
      }, null);
    });
  }

  // ---------- controller ----------
  const string PadHint = "\uD83C\uDFAE  A Play   \u00B7   X Options   \u00B7   LB / RB Stores   \u00B7   Y Search   \u00B7   B Back   \u00B7   Start Settings   \u00B7   View Drives";

  void PollPad() {
    var now = Settings.Controller ? Gamepad.Read() : Pad.None;
    var pressed = now & ~padBefore;
    var dirs = now & Pad.Directions;
    if ((pressed & Pad.Directions) != 0) padRepeat = Environment.TickCount + 350;
    else if (dirs != 0 && Environment.TickCount - padRepeat >= 0) { pressed |= dirs; padRepeat = Environment.TickCount + 110; }
    padBefore = now;
    if (pressed == Pad.None) return;

    var active = Form.ActiveForm;
    if (active == null) return;                       // another app (or a game) is in front: leave it alone

    if (padMenu != null && padMenu.Visible) {          // a game's options menu is open
      if ((pressed & Pad.Up) != 0) SendKeys.SendWait("{UP}");
      if ((pressed & Pad.Down) != 0) SendKeys.SendWait("{DOWN}");
      if ((pressed & Pad.A) != 0) SendKeys.SendWait("{ENTER}");
      if ((pressed & Pad.B) != 0) padMenu.Close();
      return;
    }
    if (active != this) {                              // Settings and other Netbeast windows
      if ((pressed & Pad.Up) != 0) SendKeys.SendWait("+{TAB}");
      if ((pressed & Pad.Down) != 0) SendKeys.SendWait("{TAB}");
      if ((pressed & Pad.Left) != 0) SendKeys.SendWait("{LEFT}");
      if ((pressed & Pad.Right) != 0) SendKeys.SendWait("{RIGHT}");
      if ((pressed & Pad.A) != 0) SendKeys.SendWait(" ");
      if ((pressed & Pad.B) != 0) SendKeys.SendWait("{ESC}");
      return;
    }

    if (!padUsed) {
      padUsed = true;
      if (search.Focused) ActiveControl = null;       // the search box has the keyboard when Netbeast opens
      if (selected < 0 && grid.Controls.Count > 0) Select(0);
      if (!scanning) status.Text = PadHint;
    }
    if (searchByPad) {                                 // typing a search after pressing Y
      if (!search.Focused) searchByPad = false;
      else if ((pressed & (Pad.Down | Pad.B | Pad.A)) != 0) {
        if ((pressed & Pad.B) != 0) search.Text = "";
        ActiveControl = null; searchByPad = false;
        return;
      }
    }

    int count = grid.Controls.Count;
    if (count > 0 && (pressed & Pad.Directions) != 0) {
      int cols = Math.Max(1, grid.Controls.Cast<Control>().Count(c => c.Top == grid.Controls[0].Top));
      int i = Math.Max(0, selected);
      if ((pressed & Pad.Left) != 0) i = Math.Max(0, i - 1);
      if ((pressed & Pad.Right) != 0) i = Math.Min(count - 1, i + 1);
      if ((pressed & Pad.Up) != 0 && i - cols >= 0) i -= cols;
      if ((pressed & Pad.Down) != 0) i = i + cols < count ? i + cols : (i / cols < (count - 1) / cols ? count - 1 : i);
      Select(i);
    }
    var tile = selected >= 0 && selected < count ? grid.Controls[selected] as GameTile : null;
    if ((pressed & Pad.A) != 0 && tile != null) Play(tile.Game);
    if ((pressed & Pad.X) != 0 && tile != null && tile.ContextMenuStrip != null) {
      padMenu = tile.ContextMenuStrip;
      padMenu.Show(tile, new Point(tile.Width / 2, tile.Height / 2));
      if (padMenu.Items.Count > 0) padMenu.Items[0].Select();
    }
    if ((pressed & Pad.Y) != 0) { search.Focus(); searchByPad = true; }
    if ((pressed & (Pad.LB | Pad.RB)) != 0) {
      var visible = stores.Where(s => tabs[s].Visible).ToList();
      int at = Math.Max(0, visible.IndexOf(filter));
      at = (at + ((pressed & Pad.RB) != 0 ? 1 : visible.Count - 1)) % visible.Count;
      filter = visible[at]; selected = 0; ShowGames();
    }
    if ((pressed & Pad.B) != 0) {
      if (search.Text != "") search.Text = "";
      else if (driveFilter != null) { driveFilter = null; ShowGames(); }
      else if (filter != "All") { filter = "All"; ShowGames(); }
    }
    if ((pressed & Pad.Start) != 0) BeginInvoke((Action)OpenSettings);
    if ((pressed & Pad.Back) != 0) BeginInvoke((Action)OpenStorage);
  }

  void Select(int i) {
    for (int k = 0; k < grid.Controls.Count; k++) {
      var t = grid.Controls[k] as GameTile;
      if (t == null) continue;
      bool on = k == i;
      if (t.Selected != on) { t.Selected = on; t.Invalidate(); }
      if (on) grid.ScrollControlIntoView(t);
    }
    selected = i;
  }

  static string TipFor(Game g) {
    var tip = g.Name + (g.Drive != null ? "\nOn drive " + Storage.Short(g.Drive) : "") + (g.Size > 0 ? "  \u00B7  " + Storage.Size(g.Size) : "");
    if (g.LastPlayed.HasValue)
      tip += "\nLast played " + g.LastPlayed.Value.ToString("ddd, MMM d, yyyy") + " (" + PlayHistory.Relative(g.LastPlayed.Value).Replace("Played ", "") + ")";
    if (g.MinutesPlayed > 0) tip += "\nTime played from Netbeast: " + PlayHistory.Duration(g.MinutesPlayed);
    if (g.Copies != null) tip += "\nInstalled " + g.Copies.Count + " times: " + string.Join(", ", g.Copies.Select(c => (c.Store == "Emulators" ? c.Platform : c.Store) + (c.Drive != null ? " (" + Storage.Short(c.Drive) + ")" : "")).ToArray());
    if (g.NoLauncher) tip += "\n\u2605 Likely runs without its launcher";
    return tip;
  }

  void PlayChanged() {
    if (IsDisposed) return;
    var g = PlayTracker.Current;
    nowPlaying.Refresh2();
    Text = "Netbeast " + Program.Version + (g != null ? "  \u2014  Playing " + g.Name : "");
    var tip = g != null ? "Netbeast \u2014 playing " + g.Name : "Netbeast";
    tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "..." : tip;
    foreach (Control c in grid.Controls) { c.Invalidate(); var t = c as GameTile; if (t != null) tips.SetToolTip(t, TipFor(t.Game)); }
  }

  // Starts an Epic game straight from its program file; falls back to the Epic launcher if that's not possible
  void PlayEpic(Game g) {
    status.Text = "Starting " + g.Name + " without the Epic launcher\u2026";
    ThreadPool.QueueUserWorkItem(delegate {
      string reason = null; ProcessStartInfo start = null;
      try { start = EpicLaunch.Prepare(g, out reason); } catch (Exception x) { reason = x.Message; }
      ui.Post(delegate {
        if (start != null) {
          try {
            Process.Start(start);
            status.Text = "Started " + g.Name + " without the Epic launcher";
            PlayTracker.Begin(g);
            return;
          } catch (Exception x) { reason = x.Message; }
        }
        try {
          Process.Start(new ProcessStartInfo(g.Target) { UseShellExecute = true });
          status.Text = "Started " + g.Name + " with the Epic launcher" + (reason != null ? " \u2014 " + reason : "");
          PlayTracker.Begin(g);
          LauncherCloser.Watch(g);
        } catch (Exception x) { MessageBox.Show(this, x.Message, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
      }, null);
    });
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
  internal void ShowSampleNews(List<NewsItem> list) { ticker.SetItems(list); }
  internal void ShowSamplePlaying(Game g) { PlayTracker.Current = g; PlayTracker.Started = DateTime.Now.AddMinutes(-23).AddSeconds(-7); PlayTracker.Detected = true; PlayChanged(); }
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
  readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };
  string shown = "";

  public Logo() {
    Size = new Size(192, 66); DoubleBuffered = true;
    clock.Tick += delegate { if (Now() != shown) Invalidate(); };
    clock.Start();
  }

  protected override void Dispose(bool disposing) { if (disposing) clock.Dispose(); base.Dispose(disposing); }

  // Date and time in the format set in Windows (or the system on Linux)
  static string Now() {
    var t = DateTime.Now;
    return t.ToString("ddd") + " " + t.ToShortDateString() + "  \u00B7  " + t.ToShortTimeString();
  }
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
      shown = Now();
      using (var b = new SolidBrush(Color.FromArgb(205, 212, 228))) g.DrawString(shown, Theme.Font(8.5f, FontStyle.Bold), b, 1, 47);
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
