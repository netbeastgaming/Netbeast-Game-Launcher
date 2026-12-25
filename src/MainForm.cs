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
  static readonly string[] stores = new[] { "All", "Favorites" }.Concat(Library.Launchers).Concat(new[] { "Added" }).ToArray();

  readonly SynchronizationContext ui = Program.Ui ?? new WindowsFormsSynchronizationContext();
  readonly EventWaitHandle wake;
  readonly bool startHidden;
  bool firstShow = true, exiting, toldAboutTray;
  public bool JustUpdated;
  public Intro Intro;            // still on screen, over this window, when it opens right after the intro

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
  Panel recentWrap; FlowLayoutPanel recentFlow;
  readonly TextBox search = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Font = Theme.Font(12) };
  readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 30, ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(22, 0, 0, 0) };
  // the summary bar under the games: the persistent "N games · …" line; the status line (bottom bar) is only for one-off task messages
  readonly Label summaryBar = new Label { Dock = DockStyle.Bottom, Height = 30, ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(22, 0, 0, 0) };
  // the running game's FPS, shown in the sidebar under the star legend (moved here from the bottom bar)
  readonly FpsLine sideFps = new FpsLine { Dock = DockStyle.Bottom, Height = 26, Font = Theme.Font(9f, FontStyle.Bold), Visible = false };
  DateTime statusStamp;                   // when the status text last changed, so a finished task's message can time out
  string voicePrompt = "";                // the "Listening…" prompt text, which stays while voice is actually listening
  readonly System.Windows.Forms.Timer statusRevert = new System.Windows.Forms.Timer { Interval = 1000 };
  readonly Label empty = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleCenter, Font = Theme.Font(12), Visible = false };
  readonly MonitorBar monitor = new MonitorBar();
  readonly WeatherCard weather = new WeatherCard();
  readonly NewsTicker ticker = new NewsTicker();
  readonly NowPlayingBar nowPlaying = new NowPlayingBar();
  readonly NotifyIcon tray = new NotifyIcon { Text = Program.AppName };
  readonly HoverTips tips = new HoverTips();
  // the hover card: details + achievements after the mouse rests on a game for a moment
  readonly System.Windows.Forms.Timer hoverWait = new System.Windows.Forms.Timer { Interval = 550 };
  GameTile hoverTile;
  readonly System.Windows.Forms.Timer statsTimer = new System.Windows.Forms.Timer { Interval = 2000 };
  Snapshot lastSnap = new Snapshot();     // latest CPU/GPU readings, also fed to the in-game overlay
  int statsBusy;

  public MainForm(bool hidden, EventWaitHandle wakeHandle) {
    startHidden = hidden; wake = wakeHandle;
    Text = TitleText(); Size = new Size(1200, 820); MinimumSize = new Size(940, 680);
    StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Bg; ForeColor = Color.White;
    Font = Theme.Font(10); DoubleBuffered = true;
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
    Native.BlackTitleBar(this);

    GameTile.ListMode = Settings.ListView;
    monitor.SettingsClicked += () => { Sfx.Select(); OpenSettings(); };
    monitor.FriendsClicked += () => { Sfx.Select(); ShowFriends(friends == null || !friends.Visible); };
    monitor.CloseLaunchersClicked += CloseLaunchers;
    monitor.StreamerClicked += () => {
      Sfx.Select(); var lost = StreamHealth.NeedReconnecting();
      if (lost.Count > 0) { Reconnect(lost[0]); return; }
      SettingsWindow.NextPage = "Streaming"; OpenSettings(); ShowStreamBadge();
    };
    monitor.DiscordClicked += () => { Sfx.Select(); DiscordChat.Toggle(); };
    Docking.Can = () => !IsDisposed && Visible && !Settings.Minimal && contentPanel != null;
    Docking.In = c => { c.VisibleChanged -= DockCover; c.VisibleChanged += DockCover; contentPanel.Controls.Add(c); c.BringToFront(); CoverGames(); };
    Docking.MakeRoom = () => { if (Settings.Minimal) { Settings.Minimal = false; Settings.Save(); ApplyMinimal(); } ShowFromTray(); };
    monitor.DiscordMenu += at => {
      var m = new ContextMenuStrip { Renderer = new DarkMenu() };
      if (DiscordChat.Docked) m.Items.Add("Hide Discord (stays connected)", null, delegate { DiscordChat.Hide(); });
      else m.Items.Add("Open Discord", null, delegate { DiscordChat.Open(); });
      if (DiscordChat.Running) m.Items.Add(Settings.DiscordDocked ? "Undock Discord to its own window" : "Dock Discord in the main window", null, delegate { DiscordChat.Undock(Settings.DiscordDocked); });
      if (DiscordChat.Running) m.Items.Add("Close Discord completely (leaves calls)", null, delegate { DiscordChat.Quit(); });
      if (DiscordChat.UsedBefore) m.Items.Add("Sign out of Discord in Netbeast", null, delegate { DiscordLeave.SignOut(this); });
      m.Closed += delegate { BeginInvoke((Action)(() => m.Dispose())); };
      m.Show(monitor, at);
    };
    GameNews.Changed += () => Program.Try(() => BeginInvoke((Action)NewsChanged));
    StoreIcons.DiscordArrived += () => Program.Try(() => BeginInvoke((Action)(() => { if (!IsDisposed) Invalidate(true); })));
    DiscordChat.Changed += () => { if (IsDisposed) return; monitor.DiscordOn = DiscordChat.Running; monitor.DiscordUnread = DiscordChat.Unread; monitor.Invalidate(); };
    monitor.SettingsHover += name => { if (name != null && name.IndexOf('\n') < 0) Sfx.Hover(); };
    grid.ControlAdded += (o, e) => { var tile = e.Control; tile.MouseEnter += delegate { Sfx.Hover(); }; };
    monitor.CpuTempClicked += () => { status.Text = "Starting the CPU temperature helper\u2026"; StartHelperNow(); };
    if (!sampleMode && !Program.Linux) OnAir.Start(ui);
    if (!sampleMode && !Program.Linux) PlayTracker.FollowFront();             // with several games open: the one you're in
    // Streamer mode: notice games started outside Netbeast too, and show Just Chatting while nothing is running
    if (!sampleMode) new Thread(() => {
      Thread.Sleep(15000);                              // let the library load first
      bool idleSet = false;
      while (true) {
        Program.Try(() => {
          if (!Settings.StreamerMode) { idleSet = false; return; }
          if (Settings.StreamTikTok) SELiveTikTok.Learn(PlayTracker.Shown, StreamerMode.IdleCategory);   // remember TikTok categories you pick in SE.Live
          if (PlayTracker.Current != null) { if (PlayTracker.Shown != null) idleSet = true; return; }
          var g = FpsWatch.RunningGame();
          if (g != null) ui.Post(delegate { if (PlayTracker.Current == null) PlayTracker.Begin(g); }, null);   // switches the category to it
          else if (!idleSet) { StreamerMode.EnsureIdle(); idleSet = true; }
        });
        Thread.Sleep(8000);
      }
    }) { IsBackground = true }.Start();
    StoreSaves.Said += s => { if (s != "") Program.Try(() => BeginInvoke((Action)(() => { status.Text = s; }))); };
    StreamerMode.Status += msg => Program.Try(() => BeginInvoke((Action)(() => { if (!Settings.StreamerMode) return; lastStreamerMsg = System.Text.RegularExpressions.Regex.Replace(msg, "^Streamer mode\\s*[:\u2014-]\\s*", ""); streamNote = "Last change: " + lastStreamerMsg; ShowStreamBadge(); })));
    // streamer mode: are the connected platforms still signed in?
    StreamHealth.Changed += () => Program.Try(() => BeginInvoke((Action)StreamChecked));
    var checkTimer = new System.Windows.Forms.Timer { Interval = 15000 };
    checkTimer.Tick += delegate { if (sampleMode) return; StreamHealth.RunIfDue(); StreamerMode.LookAgainIfDue(); if (askReconnect) AskReconnect(); CloudSave.PushSoon(); WeeklyWrapped(); };
    checkTimer.Start();
    // the status line is shown in the bottom bar (left of the Close-launchers icon); this label is just its off-screen text holder
    status.TextChanged += delegate { statusStamp = DateTime.UtcNow; monitor.SetStatus(status.Text); };
    statusRevert.Tick += delegate {
      // clear a finished task's message to blank; keep the voice "Listening…" prompt only while it's actually the text showing
      if ((DateTime.UtcNow - statusStamp).TotalSeconds < 5) return;
      if (Voice.Listening && status.Text == voicePrompt) return;
      if (status.Text != "") status.Text = "";
    };
    statusRevert.Start();
    Disposed += delegate { statusRevert.Dispose(); };
    var side = BuildSidebar();
    var top = BuildTopBar();
    var content = contentPanel = new Panel { Dock = DockStyle.Fill };
    // "Jump back in" strip: a short row of your most recently played games, above the full library
    recentWrap = new Panel { Dock = DockStyle.Top, Height = 0, Visible = false, BackColor = Theme.Bg };
    recentFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(16, 0, 0, 0), BackColor = Theme.Bg };
    recentFlow.Resize += delegate { FitRecent(); };
    recentWrap.Controls.Add(recentFlow);
    content.Controls.Add(grid); content.Controls.Add(recentWrap); content.Controls.Add(empty); content.Controls.Add(summaryBar); content.Controls.Add(nowPlaying);   // summaryBar under the games; the status line is in the bottom monitor bar
    content.Layout += delegate { CoverGames(); };
    // docked controls are laid out from the last added to the first
    Controls.Add(content); Controls.Add(top); Controls.Add(side); Controls.Add(ticker); Controls.Add(monitor);
    ticker.Visible = Settings.ShowNews;
    StartPosition = FormStartPosition.Manual;
    Program.Try(() => Displays.Place(this));

    BuildTray();
    PlayTracker.Changed += () => ui.Post(delegate { PlayChanged(); }, null);
    PlayTracker.WaitChanged += () => ui.Post(delegate { WaitChanged(); }, null);
    statsTimer.Tick += delegate { ReadStats(); };
    hoverWait.Tick += delegate {
      hoverWait.Stop();
      var t = hoverTile;
      if (t == null || t.IsDisposed || !t.Visible || !HoverTips.On(t)) return;
      if (!t.RectangleToScreen(t.ClientRectangle).Contains(Cursor.Position)) return;
      if (t.ContextMenuStrip != null && t.ContextMenuStrip.Visible) return;
      HoverCard.Show(t, t.Game, TipFor(t.Game), g => AchievementsWindow.Open(this, g));
    };
    var fpsTimer = new System.Windows.Forms.Timer { Interval = 200 };
    int gameCheckAt = 0; bool outsideGame = false;
    int fpsBusy = 0;
    fpsTimer.Tick += delegate {
      UiWatch.Paused = !Visible || WindowState == FormWindowState.Minimized;
      if (badgeShown != Settings.StreamerMode) StreamerSwitched();         // switched on or off in Settings
      if (Program.Linux || sampleMode) return;
      // normally we stop polling when Netbeast isn't on screen (saves CPU) - but the in-game overlay needs
      // FPS/temp WHILE you're in the game (Netbeast minimized or behind it), so keep polling when it's on.
      bool unseen = (!Visible || WindowState == FormWindowState.Minimized) && !Settings.Overlay; if (unseen && !PlayTracker.Detected) return;      // (a running game: once a second, for its performance report)
      // poll fast only while a game is on; idle polling is 1/s to save CPU (FPS appears within ~1s of a game starting)
      bool likelyGame = PlayTracker.Current != null || outsideGame;
      int pace = likelyGame && !unseen ? 200 : 1000; if (fpsTimer.Interval != pace) fpsTimer.Interval = pace;
      if (Interlocked.Exchange(ref fpsBusy, 1) == 1) return;
      ThreadPool.QueueUserWorkItem(delegate {
        try {
          // count frames only while a game is running (also one started outside Netbeast, checked every few seconds)
          if (PlayTracker.Current == null && Environment.TickCount - gameCheckAt >= 0) { gameCheckAt = Environment.TickCount + 4000; outsideGame = FpsWatch.RunningGame() != null; }
          bool gameOn = PlayTracker.Current != null || outsideGame;
          Sensor.WantFps(gameOn);
          if (!gameOn) { SideFps(-1, null, null); fpsBusy = 0; return; }
          var playing = FpsWatch.Current(); if (playing.HasValue) PerfReport.AddFps(playing.Value.Key, playing.Value.Value);
          string noFps = !playing.HasValue && PlayTracker.Current != null && PlayTracker.Detected && !Sensor.Running ? PlayTracker.Current.Name : null;
          SideFps(playing.HasValue ? playing.Value.Value : -1, playing.HasValue ? playing.Value.Key.Name : null, noFps);
        } catch { }
        fpsBusy = 0;
      });
    };
    fpsTimer.Start();
    padTimer.Tick += delegate { Program.Try(PollPad); };
    padTimer.Start();
    var driveTimer = new System.Windows.Forms.Timer { Interval = 8000 };
    driveTimer.Tick += delegate { WatchDrives(); LookAround(false); };
    SteamFriends.KeyChanged += () => ui.Post(delegate { if (IsDisposed) return; OwnedChanged(); if (!SteamFriends.Ready) ShowGames(); LookAround(true); }, null);
    UpdateNow.Installed += () => ui.Post(delegate { if (!IsDisposed && !UpdateNow.Busy) Rescan(); }, null);
    StoreOwned.Changed += () => ui.Post(delegate { if (IsDisposed || scanning || sampleMode) return; OwnedChanged(); if (filter == "owned") ShowGames(); }, null);
    Installs.Changed += j => ui.Post(delegate { InstallChanged(j); }, null);
    LauncherCheck.Startup += s => ui.Post(delegate { if (!IsDisposed) Program.Try(() => tray.ShowBalloonTip(9000, LauncherStartup.Title(s) + " starts with Windows", "So Netbeast leaves it open. To have it closed when nothing needs it: turn on \u201CAlso close launchers that start with Windows\u201D in Settings \u2192 Games.", ToolTipIcon.Info)); }, null);
    InstallWatch.Said += (g, t) => ui.Post(delegate { if (IsDisposed) return; if (t != null) status.Text = t; else Rescan(); }, null);
    GameUpdates.Changed += () => ui.Post(delegate { UpdatesChanged(); }, null);
    PerfReport.Finished += (s, usual) => ui.Post(delegate { if (!IsDisposed) PerfNotice.Show(s, usual, this, () => { ShowFromTray(); StatsWindow.Open(this, AllOwned(), true); }); }, null);
    driveTimer.Start();
    // a holiday may begin or end while Netbeast is open: check now and then and dress up or change back
    var holidayTimer = new System.Windows.Forms.Timer { Interval = 60 * 60 * 1000 };
    holidayTimer.Tick += delegate { CheckHoliday(); };
    holidayTimer.Start();
    summaryBar.Click += delegate { if (driveFilter != null) { driveFilter = null; ShowGames(); } };
  }

  // ---------- layout ----------
  Control BuildSidebar() {
    // right padding leaves room for a scroll bar when there are many stores, so no sideways scroll bar appears
    var side = sidePanel = new Panel { Dock = DockStyle.Left, Width = 224, BackColor = Theme.Panel, Padding = new Padding(16, 16, 4, 16) };
    var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
    // scroll up and down only
    flow.AutoScroll = false; flow.HorizontalScroll.Maximum = 0; flow.HorizontalScroll.Visible = false; flow.HorizontalScroll.Enabled = false; flow.AutoScroll = true;
    flow.Controls.Add(new Logo { Margin = new Padding(0, 0, 0, 14) });
    // stores as icon tiles (each launcher's own icon); the name and game count show when you hover over one
    var storeGrid = new FlowLayoutPanel { Width = 192, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 2) };
    foreach (var s in stores) {
      var name = s;
      var b = Theme.FlatButton("", 40, 40);
      b.Padding = Padding.Empty; b.Margin = new Padding(0, 0, 8, 8); b.AccessibleName = StoreLabel(s);
      b.Click += delegate { Docking.Hide(); filter = name; ShowGames(); };
      b.Paint += (o, e) => {
        var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var icon = StoreIcons.For(name);
        g.DrawImage(icon, (b.Width - StoreIcons.Size) / 2, (b.Height - StoreIcons.Size) / 2, StoreIcons.Size, StoreIcons.Size);
        int n; if (!counts.TryGetValue(name, out n) || n <= 0) return;
        var text = n > 999 ? "999+" : n.ToString();
        { var f = Theme.Font(6.5f, FontStyle.Bold);      // shared font: not disposed
          var size = g.MeasureString(text, f);
          var pill = new RectangleF(b.Width - size.Width - 5, 1, size.Width + 4, 12);
          using (var path = Theme.Round(pill, 6)) using (var back = new SolidBrush(filter == name ? Color.FromArgb(40, 20, 90) : Color.FromArgb(230, 14, 15, 22))) g.FillPath(back, path);
          using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(text, f, Brushes.White, new RectangleF(pill.X, pill.Y + 0.5f, pill.Width, pill.Height), mid);
        }
      };
      tips.SetToolTip(b, StoreLabel(s));
      tabs[s] = b; storeGrid.Controls.Add(b);
    }
    flow.Controls.Add(storeGrid);
    var add = Theme.MenuButton("+  Add a game", 186, 30); add.Margin = new Padding(0, 6, 0, 2); add.Click += delegate { AddGame(); };
    var rescan = Theme.MenuButton("\u21BB  Rescan library", 186, 30); rescan.Margin = new Padding(0, 0, 0, 2); rescan.Click += delegate { Rescan(false, true); };
    updatesMenu = Theme.MenuButton("\u2B07  Updates & Downloads", 186, 30); updatesMenu.Margin = new Padding(0, 0, 0, 2); updatesMenu.Click += delegate { UpdatesWindow.Open(this, games); };
    Action room = () => { float want = updatesMenu.Width < 215 ? 8.5f : 10; if (updatesMenu.Font.Size != want) updatesMenu.Font = Theme.Font(want); }; updatesMenu.SizeChanged += delegate { room(); }; room();      // room for the number beside it
    ownedMenu = Theme.MenuButton("\u2601  Not installed", 186, 30); ownedMenu.Margin = new Padding(0, 0, 0, 2); ownedBack = ownedMenu.BackColor; ownedMenu.Click += delegate { Docking.Hide(); filter = "owned"; driveFilter = null; if (search.Text != "") search.Text = ""; ShowGames(); };
    updatesMenu.Paint += (o, e) => {                        // how many are waiting, in a small gold pill
      if (updatesCount == 0) return;
      var t = updatesCount > 99 ? "99+" : updatesCount.ToString(); var font = Theme.Font(8.5f, FontStyle.Bold); int w = Math.Max(20, TextRenderer.MeasureText(t, font).Width + 6), h = 18;
      var box = new Rectangle(updatesMenu.Width - w - 8, (updatesMenu.Height - h) / 2, w, h); e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
      using (var p = new System.Drawing.Drawing2D.GraphicsPath()) using (var b = new SolidBrush(Theme.Gold)) { p.AddArc(box.X, box.Y, h, h, 90, 180); p.AddArc(box.Right - h, box.Y, h, h, 270, 180); p.CloseFigure(); e.Graphics.FillPath(b, p); }
      TextRenderer.DrawText(e.Graphics, t, font, box, Color.FromArgb(25, 20, 5), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    };
    var upcoming = Theme.MenuButton("\uD83D\uDCC5  Upcoming games", 186, 30); upcoming.Margin = new Padding(0, 0, 0, 2);
    upcoming.Click += delegate { UpcomingWindow.Open(this); };
    var deals = Theme.MenuButton("\uD83D\uDED2  Store", 186, 30); deals.Margin = new Padding(0, 0, 0, 2);
    deals.Click += delegate { ShopWindow.Open(this, AllOwned, null); };

    // Inline, click-to-expand sections: Library and Tools open in place and stay open until collapsed (no pop-up menus).
    var libChildren = new List<Control>();
    var toolChildren = new List<Control>();
    var collRows = new List<Control>();              // collection rows shown nested under "Collections"
    bool libOpen = false, toolOpen = false, collOpen = false;

    // a child row: full-width, indented, hidden until its section is opened (a FlowLayoutPanel skips hidden controls, so it collapses cleanly)
    Func<string, int, Action, Button> child = (text, indent, act) => {
      var b = Theme.MenuButton(text, 190, 28); b.Margin = new Padding(0, 0, 0, 1); b.UseMnemonic = false;
      b.Padding = new Padding(indent, 0, 0, 0); b.Font = Theme.Font(9.5f); b.ForeColor = Color.FromArgb(214, 216, 226); b.Visible = false;
      if (act != null) b.Click += delegate { act(); };
      return b;
    };
    Action<Button, string, bool> setArrow = (b, baseText, open) => b.Text = baseText + "    " + (open ? "\u25BE" : "\u25B8");

    // --- Library ---
    var cWish = child("\uD83C\uDF81  Wishlist", 30, () => WishlistWindow.Open(this, AllOwned(), OpenSpace));
    var cColl = child("\uD83D\uDCC2  Collections", 30, null);
    var cSurprise = child("\uD83C\uDFB2  Surprise me", 30, SurpriseMe);
    var cBuiltin = child("\uD83C\uDFAE  Built-in games", 30, () => GamesWindow.Open(this));
    var cStats = child("\uD83D\uDCCA  Playtime stats", 30, () => StatsWindow.Open(this, AllOwned()));
    var cShots = child("\uD83D\uDDBC  Screenshots", 30, () => ScreenshotsWindow.Open(this));
    libChildren.AddRange(new Control[] { cWish, cColl, cSurprise, cBuiltin, cStats, cShots });

    Action rebuildColls = null;
    rebuildColls = () => {
      foreach (var c in collRows) { flow.Controls.Remove(c); c.Dispose(); }
      collRows.Clear();
      setArrow(cColl, "\uD83D\uDCC2  Collections", collOpen);
      if (!collOpen || !libOpen) return;
      var rows = new List<Button>();
      foreach (var nm in Settings.Collections.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()) {
        var name = nm; rows.Add(child("\uD83D\uDCC1  " + name + "  (" + Settings.Collections[name].Count + ")", 52, () => { Docking.Hide(); filter = "col:" + name; ShowGames(); }));
      }
      if (Settings.Collections.Count == 0) { var none = child("No collections yet", 52, null); none.Enabled = false; rows.Add(none); }
      int idx = flow.Controls.GetChildIndex(cColl) + 1;
      foreach (var r in rows) { r.Visible = true; flow.Controls.Add(r); flow.Controls.SetChildIndex(r, idx++); collRows.Add(r); }
    };
    cColl.Click += delegate { collOpen = !collOpen; rebuildColls(); };

    var libHeader = Theme.MenuButton("\uD83D\uDCDA  Library", 190, 30); libHeader.Margin = new Padding(0, 6, 0, 2); libHeader.UseMnemonic = false; setArrow(libHeader, "\uD83D\uDCDA  Library", false);
    libHeader.Click += delegate {
      libOpen = !libOpen; setArrow(libHeader, "\uD83D\uDCDA  Library", libOpen);
      foreach (var c in libChildren) c.Visible = libOpen;
      rebuildColls();            // show or clear the nested collection rows to match
    };

    // --- Tools ---
    var tDrives = child("\uD83D\uDDC4\uFE0F  Storage", 30, () => OpenStorage(0));
    var tSaves = child("\uD83D\uDCBE  Saves & shader cache", 30, () => ToolsWindow.Open(this, games.Where(g => !Settings.Hidden.Contains(g.Store)).ToList()));
    var tHidden = child("\uD83D\uDE48  Hidden games", 30, () => HiddenWindow.Open(this, games, () => ShowGames()));
    toolChildren.AddRange(new Control[] { tDrives, tSaves, tHidden });
    if (!Program.Linux) {
      if (Program.IsAdmin()) { var adm = child("\u2714  Running as administrator", 30, null); adm.Enabled = false; toolChildren.Add(adm); }
      else toolChildren.Add(child("\uD83D\uDEE1  Restart as administrator\u2026", 30, () => { if (MessageBox.Show(this, "Restart Netbeast with administrator rights?\n\nThis lets controller mapping (AntiMicroX) run as administrator for games that need it \u2014 and lets Netbeast close it again when you finish playing.", "Restart as administrator", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) Program.RestartAsAdmin(); }));
    }
    var toolHeader = Theme.MenuButton("\uD83D\uDEE0\uFE0F  Tools", 190, 30); toolHeader.Margin = new Padding(0, 2, 0, 2); toolHeader.UseMnemonic = false; setArrow(toolHeader, "\uD83D\uDEE0\uFE0F  Tools", false);
    toolHeader.Click += delegate { toolOpen = !toolOpen; setArrow(toolHeader, "\uD83D\uDEE0\uFE0F  Tools", toolOpen); foreach (var c in toolChildren) c.Visible = toolOpen; };

    // legend for the star badge on game tiles (shown here now that the status line clears when idle)
    var starNote = new Label { Text = "\u2605  = likely runs without its launcher", Width = 190, Height = 30, Margin = new Padding(4, 8, 0, 2), ForeColor = Theme.Dim, Font = Theme.Font(8.25f), TextAlign = ContentAlignment.MiddleLeft };
    flow.Controls.Add(add); flow.Controls.Add(rescan); flow.Controls.Add(updatesMenu); flow.Controls.Add(ownedMenu); flow.Controls.Add(upcoming); flow.Controls.Add(deals);
    flow.Controls.Add(libHeader); foreach (var c in libChildren) flow.Controls.Add(c);
    flow.Controls.Add(toolHeader); foreach (var c in toolChildren) flow.Controls.Add(c);
    flow.Controls.Add(starNote);    // Settings is on the bar at the bottom, beside CPU TEMP; the FPS line is docked below the menu
    var report = Theme.MenuButton("\uD83D\uDC1E  Report a problem", 186, 30); report.Margin = new Padding(0, 6, 0, 0);
    report.Click += delegate { ReportWindow.Open(this, string.Join(", ", games.GroupBy(g => g.Store).OrderByDescending(x => x.Count()).Select(x => x.Key + " " + x.Count()).ToArray())); };
    flow.Controls.Add(report);
    // a reliable way to fully quit (so closing never depends on the tray icon)
    var quit = Theme.MenuButton("\u23FB  Quit Netbeast", 186, 30); quit.Margin = new Padding(0, 0, 0, 2);
    quit.Click += delegate { exiting = true; Close(); };
    flow.Controls.Add(quit);
    // the rows reach the edge of the menu, less room for its scroll bar
    Action fit = () => { int w = Math.Max(186, side.Width - side.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 4); foreach (Control c in flow.Controls) { var m = c as SoftButton; if (m != null && m.Menu && m.Width != w) { m.Width = w; m.Invalidate(); } } };
    side.SizeChanged += delegate { fit(); }; flow.ControlAdded += delegate { fit(); }; fit();
    weather.Dock = DockStyle.Bottom;
    tips.SetToolTip(weather, "Click to open settings");
    string monitorTip = Program.Linux ? "" : "For your CPU\u2019s own temperature, turn on CPU temperature in Settings. While a game is open, its FPS shows here too.";
    tips.SetToolTip(monitor, monitorTip);
    monitor.SettingsHover += name => tips.SetToolTip(monitor, name ?? monitorTip);
    weather.Click += delegate { OpenSettings(); };
    var weatherHolder = new Panel { Dock = DockStyle.Bottom, Height = weather.Height + 8, Padding = new Padding(0, 8, 12, 0) };
    weather.Dock = DockStyle.Fill;
    weatherHolder.Controls.Add(weather);
    miniHolder = new Panel { Dock = DockStyle.Bottom, Height = 0 };     // the mini Spotify player, above the weather
    side.Controls.Add(flow); side.Controls.Add(sideFps); side.Controls.Add(miniHolder); side.Controls.Add(weatherHolder);
    return side;
  }

  static string StoreLabel(string s) { return s == "All" ? "All games" : s == "Favorites" ? "Favorites" : s == "Xbox" ? "Xbox / Microsoft Store" : s == "Added" ? "Games you added" : s; }

  Control BuildTopBar() {
    var top = new Panel { Dock = DockStyle.Top, Height = 74, Padding = new Padding(22, 18, 22, 14) };
    var box = new Card { Dock = DockStyle.Fill, BackColor = Theme.PanelHi, Padding = new Padding(40, 9, 12, 4), Cursor = Cursors.IBeam }; box.Click += delegate { search.Focus(); };
    box.Paint += (o, e) => { e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; float cy = box.Height / 2f; using (var pen = new Pen(Theme.Dim, 1.8f) { EndCap = System.Drawing.Drawing2D.LineCap.Round }) { e.Graphics.DrawEllipse(pen, 15, cy - 7, 10, 10); e.Graphics.DrawLine(pen, 24, cy + 2, 29, cy + 7); } };
    search.BackColor = Theme.PanelHi; search.ForeColor = Color.White;
    Theme.Placeholder(search, "Search your games");
    search.TextChanged += delegate { if (search.Text.Trim() != "") Docking.Hide(); ShowGames(); };      // looking for a game: back to the games
    box.Controls.Add(search);
    updateButton = Theme.FlatButton("", 170, 40);
    updateButton.Dock = DockStyle.Fill;
    updateHolder = new Panel { Dock = DockStyle.Right, Width = 182, Padding = new Padding(12, 0, 0, 0), Visible = false };
    updateHolder.Controls.Add(updateButton);
    updateButton.TextAlign = ContentAlignment.MiddleCenter; updateButton.Padding = Padding.Empty;
    updateButton.BackColor = Color.FromArgb(46, 160, 90); updateButton.Font = Theme.Font(10, FontStyle.Bold);
    updateButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 190, 110);
    updateButton.Click += delegate { InstallUpdate(); };
    var views = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 196, Padding = new Padding(12, 0, 0, 0), WrapContents = false };
    var sortButton = ViewButton("\u21C5", "Sort games");
    var sortMenu = new ContextMenuStrip { Renderer = new DarkMenu() };
    sortMenu.Opening += delegate {
      sortMenu.Items.Clear();
      foreach (var opt in SortOptions) {
        var key = opt[0];
        var item = new ToolStripMenuItem(opt[1]) { Tag = key, Checked = key == Settings.Sort, ForeColor = Color.White };
        item.Click += delegate { Settings.Sort = key; Settings.Save(); ShowGames(); };
        sortMenu.Items.Add(item);
      }
      sortMenu.Items.Add(new ToolStripSeparator());
      // saved views: a named filter + sort + search you can jump back to
      foreach (var p in Settings.FilterPresets.ToList()) {
        var parts = p.Split('\t'); if (parts.Length < 3) continue;
        var pr = p;
        var pi = new ToolStripMenuItem("\uD83D\uDD16  " + parts[0]) { ForeColor = Color.White };
        pi.Click += delegate { ApplyPreset(pr); };
        var del = new ToolStripMenuItem("Delete") { ForeColor = Color.White };
        del.Click += delegate { Settings.FilterPresets.Remove(pr); Settings.Save(); };
        StyleDrop(pi); pi.DropDownItems.Add(del);
        sortMenu.Items.Add(pi);
      }
      var save = new ToolStripMenuItem("Save current view\u2026") { ForeColor = Color.White };
      save.Click += delegate { SavePreset(); };
      sortMenu.Items.Add(save);
      foreach (ToolStripItem it in sortMenu.Items) it.BackColor = Theme.Panel;
    };
    sortButton.Click += delegate { sortMenu.Show(sortButton, new Point(0, sortButton.Height)); };
    // streamer mode button: always there, red while it's on; a click switches it on or off
    streamBadge = ViewButton("\u25CF  STREAMER MODE", "Streamer mode is on: your stream title follows your games. Click for settings.");
    streamBadge.Width = 150; streamBadge.Font = Theme.Font(9f, FontStyle.Bold);
    streamBadge.BackColor = Color.FromArgb(200, 30, 60); streamBadge.FlatAppearance.MouseOverBackColor = Color.FromArgb(230, 50, 80);
    streamBadge.Click += delegate { StreamerMode.Turn(!Settings.StreamerMode); StreamerSwitched(); };
    views.Controls.Add(streamBadge);
    views.Controls.Add(sortButton);
    // one View button instead of a row of them: grid or list, couch mode and minimal mode
    viewButton = ViewButton("\u25A6  View", "How your games are shown"); viewButton.Width = 86; viewButton.Font = Theme.Font(10);
    var viewMenu = new ContextMenuStrip { Renderer = new DarkMenu() };
    viewMenu.Opening += delegate {
      viewMenu.Items.Clear();
      Action<string, bool, Action> item = (text, on, act) => { var i = new ToolStripMenuItem(text) { Checked = on, ForeColor = Color.White, BackColor = Theme.Panel }; i.Click += delegate { act(); }; viewMenu.Items.Add(i); };
      item("Covers", !GameTile.ListMode, () => { Docking.Hide(); SetView(false); }); item("List", GameTile.ListMode, () => { Docking.Hide(); SetView(true); });
      viewMenu.Items.Add(new ToolStripSeparator());
      item("Couch mode (F11): full screen, for a TV", false, OpenCouch); item("Minimal mode: a small window with just your games", false, () => { Settings.Minimal = !Settings.Minimal; Settings.Save(); ApplyMinimal(); });
    };
    viewButton.Click += delegate { viewMenu.Show(viewButton, new Point(0, viewButton.Height)); };
    views.Controls.Add(viewButton);
    // minimal mode: a small window with just your games
    minimalButton = ViewButton("\u25AD", "");
    minimalButton.Click += delegate { Settings.Minimal = !Settings.Minimal; Settings.Save(); ApplyMinimal(); }; minimalButton.Visible = false;      // only in minimal mode, to leave it
    views.Controls.Add(minimalButton);
    // in minimal mode, Settings and Close-launchers move up here (and the Friends button is dropped)
    minSettingsButton = ViewButton("\u2699", "Settings");
    minSettingsButton.Font = new Font("Segoe UI Symbol", 12);
    minSettingsButton.Click += delegate { OpenSettings(); };
    minSettingsButton.Visible = false;
    views.Controls.Add(minSettingsButton);
    if (!Program.Linux) {
      minCloseButton = ViewButton("\u23FB", "Close game launchers");
      minCloseButton.Font = new Font("Segoe UI Symbol", 12);
      minCloseButton.Click += delegate { CloseLaunchers(); };
      minCloseButton.Visible = false;
      views.Controls.Add(minCloseButton);
    }
    viewsPanel = views;
    // the Spotify player (Windows): opens a panel on the right
    if (!Program.Linux) {
      playerButton = ViewButton("\u266B", "Spotify player");
      playerButton.Click += delegate { TogglePlayer(); };
      views.Controls.Add(playerButton);
    }
    // voice commands (Windows): the microphone button turns them on and off
    if (!Program.Linux) {
      voiceButton = ViewButton("\uD83C\uDFA4", "");
      voiceButton.Font = new Font("Segoe UI Emoji", 12);
      voiceButton.Click += delegate { Settings.VoiceCommands = !Settings.VoiceCommands; Settings.Save(); ApplyVoice(true); };
      views.Controls.Add(voiceButton);
    }
    ShowStreamBadge();
    ShowViewButtons();
    top.Controls.Add(box);
    top.Controls.Add(views);
    top.Controls.Add(updateHolder);
    return top;
  }

  // ---------- view: grid or list, and full screen ----------
  Button viewButton, playerButton, voiceButton, minimalButton, minSettingsButton, minCloseButton;
  bool minimalShown;
  Rectangle fullBounds;
  FormWindowState fullState;

  // ---------- minimal mode: a small window with just the search box and your games, and the extras switched off
  // (no intro, news, weather, Spotify, sound effects, voice commands or hover cards). Your settings for them are kept.
  void ApplyMinimal() {
    bool on = Settings.Minimal;
    SuspendLayout();
    if (on) Docking.Hide();
    if (sidePanel != null) sidePanel.Visible = !on;
    if (streamBadge != null) streamBadge.Visible = !on;
    foreach (var b in new[] { viewButton, playerButton, voiceButton }) if (b != null) b.Visible = !on; if (minimalButton != null) minimalButton.Visible = on;
    if (minSettingsButton != null) minSettingsButton.Visible = on;      // Settings + Close-launchers show in the top bar only in minimal mode
    if (minCloseButton != null) minCloseButton.Visible = on;
    monitor.Compact = on;                                               // hide the bottom bar's buttons (incl. Friends) in minimal mode
    ApplyNews();
    if (on) { if (player != null) player.Visible = false; }
    else if (Settings.PlayerOpen) ShowPlayer(true);
    if (on) { if (friends != null) friends.Visible = false; monitor.FriendsOn = false; }
    else if (Settings.FriendsOpen) ShowFriends(true);
    ShowMini();
    if (voiceButton != null) ApplyVoice(false);
    MinimumSize = on ? new Size(720, 520) : new Size(940, 680);     // the full window needs room for the side menu
    if (on && !minimalShown) {
      fullState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState;
      fullBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
      WindowState = FormWindowState.Normal;
      var area = Screen.FromControl(this).WorkingArea;
      var size = new Size(Math.Min(720, area.Width), Math.Min(780, area.Height));
      Bounds = new Rectangle(Math.Max(area.Left, Math.Min(Left, area.Right - size.Width)), Math.Max(area.Top, Math.Min(Top, area.Bottom - size.Height)), size.Width, size.Height);
      GameTile.ListMode = true;
    } else if (!on && minimalShown) {
      if (fullBounds.Width > 0) Bounds = fullBounds;
      WindowState = fullState;
      GameTile.ListMode = Settings.ListView;
    }
    minimalShown = on;
    if (minimalButton != null) {
      minimalButton.BackColor = on ? Theme.Accent : Theme.PanelHi;
      tips.SetToolTip(minimalButton, on ? "Leave minimal mode (back to the full window)" : "Minimal mode: a small, light window with just your games");
    }
    FitViews(); ShowViewButtons();
    ResumeLayout();
    ShowGames();
  }
  bool voiceWakeWas;

  // ---------- voice commands: "Netbeast, open <game>" / "Netbeast, close the game" ----------
  void ApplyVoice(bool tellProblems) {
    if (Program.Linux || voiceButton == null) return;
    Action<Game> openNow = g => {
      status.Text = "\uD83C\uDFA4 Opening " + g.Name + "\u2026";
      if (!Visible) Program.Try(() => tray.ShowBalloonTip(2500, "Opening " + g.Name, "You asked for it by voice.", ToolTipIcon.Info));
      Play(g);
    };
    Voice.OnOpen = g => {
      if (!Settings.VoiceConfirmOpen) { openNow(g); return; }
      status.Text = "\uD83C\uDFA4 Opening " + g.Name + " in a few seconds\u2026";
      var playing = PlayTracker.Current;
      VoiceConfirm.Ask(g, () => {
        if (PlayTracker.Current != null && PlayTracker.Current != playing) { Voice.Log("countdown: a game was already running, didn't open " + g.Name); return; }   // one was started meanwhile
        Voice.Log("countdown: opened " + g.Name); openNow(g);
      }, () => { Voice.Log("countdown: cancelled " + g.Name); status.Text = "\uD83C\uDFA4 " + g.Name + " wasn\u2019t opened."; });
    };
    Voice.OnClose = g => CloseGame(g);
    Voice.OnMedia = a => { if (!Program.Linux) Program.Try(() => SpotifyView.Media(a)); };
    Voice.OnHeard = t => status.Text = t;
    if (Settings.VoiceCommands && !Settings.Minimal) {
      voiceWakeWas = Settings.VoiceWake;
      Voice.Start(games.Where(g => !Settings.Hidden.Contains(g.Store)), Settings.VoiceWake, ok => {
        if (IsDisposed) return;
        if (!ok) {
          Settings.VoiceCommands = false; Settings.Save();
          if (tellProblems) MessageBox.Show(this, Voice.Problem, "Voice commands", MessageBoxButtons.OK, MessageBoxIcon.Information);
          else status.Text = Voice.Problem;
        } else if (tellProblems) { voicePrompt = "\uD83C\uDFA4 Listening: say " + (Settings.VoiceWake ? "\u201CNetbeast, open\u201D" : "\u201COpen\u201D") + " and a game, or \u201C" + (Settings.VoiceWake ? "Netbeast, " : "") + "close the game\u201D"; status.Text = voicePrompt; }
        ShowVoice();
      });
    } else Voice.Stop();
    ShowVoice();
  }
  void ShowVoice() {
    voiceButton.BackColor = Voice.Listening ? Theme.Accent : Theme.PanelHi;
    tips.SetToolTip(voiceButton, Voice.Listening
      ? "Voice commands are on. Say \u201C" + (Settings.VoiceWake ? "Netbeast, " : "") + "open\u201D and a game\u2019s name, or \u201C" + (Settings.VoiceWake ? "Netbeast, " : "") + "close the game\u201D.\nClick to turn them off."
      : "Voice commands: open and close games by saying \u201CNetbeast, open\u201D and a game\u2019s name. Click to turn them on.");
  }

  // Closes a game (the one running, when g is null): asked to quit first, as if you closed its window; stopped after 10 seconds if still running
  // "Close game launchers" button: shuts down every open launcher (Steam, Epic, EA, Ubisoft, Battle.net, Rockstar, GOG)
  void CloseLaunchers() {
    Sfx.Select();
    if (!LauncherCloser.AnyOpen()) { status.Text = "No game launchers are open."; return; }
    if (MessageBox.Show(this, "Close all open game launchers (Steam, Epic, EA, Ubisoft, Battle.net, Rockstar and GOG)?\n\nAny downloads or updates in progress will be interrupted. Steam stays open if a Steam game is still running.",
        "Close game launchers", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
    status.Text = "Closing game launchers\u2026";
    ThreadPool.QueueUserWorkItem(delegate {
      int n = LauncherCloser.CloseAll();
      Program.Try(() => BeginInvoke((Action)(() => status.Text = n == 0 ? "No launchers were closed." : n == 1 ? "Closed 1 launcher." : "Closed " + n + " launchers.")));
    });
  }

  void CloseGame(Game g) { CloseGame(g, true); }
  void CloseGame(Game g, bool voice) {
    var mic = voice ? "\uD83C\uDFA4 " : "";
    var target = g ?? PlayTracker.Current ?? FpsWatch.RunningGame();
    if (target == null) { status.Text = mic + "No game is running"; return; }
    var procs = FpsWatch.Processes(target, PlayTracker.Current != null && PlayTracker.Current.Name == target.Name ? PlayTracker.GameNames : null);
    foreach (var p in procs.Where(p => !PlayTracker.FromGame(p, target)).ToList()) { procs.Remove(p); p.Dispose(); }      // (only shares a name with it)
    if (procs.Count == 0) { status.Text = mic + target.Name + " isn't running"; return; }
    status.Text = mic + "Closing " + target.Name + "\u2026";
    PlayTracker.ClosedByYou = target.Key;
    if (voice && !Visible) Program.Try(() => tray.ShowBalloonTip(2500, "Closing " + target.Name, "You asked for it by voice.", ToolTipIcon.Info));
    foreach (var p in procs) { var q = p; Program.Try(() => q.CloseMainWindow()); }
    ThreadPool.QueueUserWorkItem(delegate {
      var until = DateTime.Now.AddSeconds(10);
      while (DateTime.Now < until && procs.Any(p => { try { return !p.HasExited; } catch { return false; } })) Thread.Sleep(250);
      foreach (var p in procs) { Program.Try(() => { if (!p.HasExited) p.Kill(); }); p.Dispose(); }
    });
  }
  Control player, mini;
  FriendsPanel friends;

  // ---------- Discord or Steam chat docked over the games ----------
  void DockCover(object o, EventArgs e) { CoverGames(); Program.Try(() => Native.ApplyOpacity(this)); }     // (a page in a see-through window doesn't take clicks: solid while it's there)
  void CoverGames() {
    if (contentPanel == null || contentPanel.IsDisposed) return;
    var p = Docking.Shown; if (p != null && p.Parent != contentPanel) p = null;
    grid.Covered = p != null;
    if (p == null) return;
    // beside the friends list and the Spotify player when there's room for both, otherwise over them too
    var all = contentPanel.ClientRectangle; int right = all.Right;
    if (friends != null && friends.Visible) right = Math.Min(right, friends.Left);
    if (player != null && player.Visible) right = Math.Min(right, player.Left);
    if (right - all.Left < p.Narrowest) right = all.Right;
    var want = Rectangle.FromLTRB(all.Left, all.Top, right, all.Bottom);
    if (p.Bounds != want) p.Bounds = want;
    if (contentPanel.Controls.GetChildIndex(p) != 0) p.BringToFront();
  }

  // the Steam friends list, docked on the right; hiding it keeps it ready for next time
  void ShowFriends(bool on) {
    if (on && friends == null) {
      friends = new FriendsPanel(() => ShowFriends(false)) { Visible = false };
      contentPanel.Controls.Add(friends); friends.SendToBack();
    }
    if (friends != null) friends.Visible = on && !Settings.Minimal;
    monitor.FriendsOn = friends != null && friends.Visible; monitor.Invalidate();
    if (Settings.FriendsOpen != on) { Settings.FriendsOpen = on; Settings.Save(); }
  }
  Panel miniHolder, sidePanel;

  // the mini Spotify player in the left menu (Windows)
  void ShowMini() {
    if (Program.Linux || miniHolder == null) return;
    if (Settings.MiniPlayer && !Settings.Minimal && mini == null) Program.Try(() => {
      mini = SpotifyMiniPlayer.Make();
      mini.Dock = DockStyle.Fill; miniHolder.Controls.Add(mini);
    });
    bool on = Settings.MiniPlayer && !Settings.Minimal && mini != null;
    // Spotify's small player needs about 290 pixels across for its play button, so the left menu widens while it shows
    sidePanel.Width = on ? 304 : 224;
    bool here = on && !Settings.PlayerOpen;            // while the big player is open, the player is over there
    miniHolder.Height = here ? 8 + 66 : 0;
    if (mini != null) mini.Visible = here;
    if (here) Program.Try(() => SpotifyMiniPlayer.Take(mini));
  }
  Panel contentPanel;

  // ---------- the Spotify player: a panel on the right; hiding it keeps the music playing ----------
  void TogglePlayer() { ShowPlayer(player == null || !player.Visible); }
  void ShowPlayer(bool on) {
    if (Program.Linux) return;
    UiWatch.Doing(on ? "opening the Spotify player" : "hiding the Spotify player");
    if (on && player == null) {
      Program.Try(() => { player = SpotifyPlayerPanel.Make(() => ShowPlayer(false)); contentPanel.Controls.Add(player); player.SendToBack(); });   // beside the games, under the top bar
      if (player == null) return;
    }
    if (player != null) player.Visible = on;
    if (playerButton != null) playerButton.BackColor = on ? Theme.Accent : Theme.PanelHi;
    if (Settings.PlayerOpen != on) { Settings.PlayerOpen = on; Settings.Save(); }
    if (on) Program.Try(() => SpotifyPlayerPanel.Take(player));
    ShowMini();
  }
  FlowLayoutPanel viewsPanel;

  Button streamBadge;
  string streamNote = "";
  string lastStreamerMsg = "";
  bool badgeShown;

  // ---------- a platform signed Netbeast out: ask to connect it again ----------
  readonly HashSet<string> toldLost = new HashSet<string>();
  bool askReconnect; ReconnectPrompt reconnectPrompt;
  void StreamChecked() {
    if (IsDisposed) return;
    ShowStreamBadge();
    if (!Settings.StreamerMode) return;
    var lost = StreamHealth.NeedReconnecting();
    toldLost.RemoveWhere(p => !lost.Contains(p));
    if (lost.All(p => toldLost.Contains(p))) return;            // told once per run; the badge stays until it's fixed
    foreach (var p in lost) toldLost.Add(p);
    askReconnect = true;
    if (!CanAsk()) Program.Try(() => tray.ShowBalloonTip(8000, StreamHealth.Names(lost) + (lost.Count == 1 ? " needs reconnecting" : " need reconnecting"), "Your stream category won't change there until you connect again in Netbeast.", ToolTipIcon.Warning));
    AskReconnect();
  }
  // never on top of a game, and only when Netbeast's window is there to be seen
  bool CanAsk() { return PlayTracker.Current == null && Visible && WindowState != FormWindowState.Minimized && CanFocus; }      // CanFocus: false while a dialog of ours is open
  // Once a week, always on the same day: Gaming Wrapped opens by itself. Never over a game or another window; the timer asks again later that day.
  void WeeklyWrapped() {
    if (!WrappedWindow.Due(DateTime.Today) || scanning || !CanAsk() || (reconnectPrompt != null && !reconnectPrompt.IsDisposed && reconnectPrompt.Visible)) return;
    if (!games.Any(g => g.MinutesPlayed > 0)) return;                    // nothing to wrap up yet
    WrappedWindow.OpenWeekly(this, AllOwned());
  }

  void AskReconnect() {
    var lost = StreamHealth.NeedReconnecting();
    if (lost.Count == 0 || !Settings.StreamerMode) { askReconnect = false; return; }
    if (!CanAsk()) return;                                      // asked again by the timer
    askReconnect = false;
    if (reconnectPrompt != null && !reconnectPrompt.IsDisposed) reconnectPrompt.Close();
    reconnectPrompt = new ReconnectPrompt(lost, () => Reconnect(lost[0]));
    reconnectPrompt.Location = new Point(Left + (Width - reconnectPrompt.Width) / 2, Top + 90);
    reconnectPrompt.Show(this);
  }
  void Reconnect(string platform) { SettingsWindow.NextPage = "Streaming"; SettingsWindow.ReconnectOnOpen = platform; OpenSettings(); StreamChecked(); }

  void StreamerSwitched() {
    if (!Settings.StreamerMode) { streamNote = ""; lastStreamerMsg = ""; }
    ShowStreamBadge(); OnAir.Tell();                 // your town and friends' names come back, or are covered, straight away
    if (!Settings.StreamerMode && !scanning) ShowGames();
  }
  void ShowStreamBadge() {
    badgeShown = Settings.StreamerMode;
    var lost = Settings.StreamerMode ? StreamHealth.NeedReconnecting() : new List<string>();
    bool on = Settings.StreamerMode;
    streamBadge.Text = on ? "\u25CF  STREAMER MODE ON" : "\u25CB  STREAMER MODE OFF"; streamBadge.Width = 180;
    streamBadge.BackColor = on ? Color.FromArgb(200, 30, 60) : Theme.Panel; streamBadge.ForeColor = on ? Color.White : Theme.Dim;
    streamBadge.FlatAppearance.MouseOverBackColor = Theme.Hover(streamBadge.BackColor);
    streamBadge.Visible = !Settings.Minimal;
    // the bottom bar's own row: always there while streamer mode is on
    if (!Settings.StreamerMode) monitor.SetStreams(null, null); else monitor.SetStreams(StreamState.Read(lastStreamerMsg, lost), StreamerMode.NothingConnected ? "No platform connected yet \u2014 click to connect one" : "On \u2014 your stream category follows your games");
    tips.SetToolTip(streamBadge, on ? "Streamer mode is on: your stream category follows your games. Click to turn it off." + (streamNote != "" ? "\n" + streamNote : "") : "Streamer mode is off. Click to turn it on.");
    FitViews();
  }

  // the top bar's button row sizes itself to the buttons showing
  void FitViews() {
    if (viewsPanel == null) return;
    int w = 12 + 46;                                         // sort
    if (!Settings.Minimal) {
      w += viewButton.Width + 6;                             // View
      if (playerButton != null) w += 46;                     // Spotify player
      if (voiceButton != null) w += 46;                      // voice commands
    } else {
      w += 46 + 46;                                          // leave minimal mode, Settings (minimal)
      if (minCloseButton != null) w += 46;                   // Close launchers (minimal, Windows)
    }
    if (streamBadge != null && !Settings.Minimal) w += streamBadge.Width + 6;
    if (viewsPanel.Width != w) viewsPanel.Width = w;
  }

  Button ViewButton(string icon, string tip) {
    var b = Theme.FlatButton(icon, 40, 40);
    b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; b.Margin = new Padding(0, 0, 6, 0);
    b.Font = new Font("Segoe UI Symbol", 13);
    tips.SetToolTip(b, tip);
    return b;
  }

  void ShowViewButtons() {
    viewButton.Text = (GameTile.ListMode ? "\u2630" : "\u25A6") + "  View";
  }

  static readonly string[][] SortOptions = {
    new[] { "name", "Name (A\u2013Z)" }, new[] { "recent", "Recently played" }, new[] { "played", "Most played in Netbeast" },
    new[] { "rating", "Your rating" }, new[] { "store", "Store" }, new[] { "size", "Install size" } };

  static IEnumerable<Game> Sorted(IEnumerable<Game> list) {
    switch (Settings.Sort) {
      case "recent": return list.OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
      case "played": return list.OrderByDescending(g => g.MinutesPlayed).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
      case "rating": return list.OrderByDescending(g => { int r; return Settings.Ratings.TryGetValue(g.Key, out r) ? r : 0; }).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
      case "store": return list.OrderBy(g => g.Store, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
      case "size": return list.OrderByDescending(g => g.Size).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
      default: return list.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
    }
  }

  void SetView(bool list) {
    if (GameTile.ListMode == list) return;
    GameTile.ListMode = list;
    Settings.ListView = list; Settings.Save();
    ShowViewButtons();
    ShowGames();
  }

  // Couch mode is a window of its own, over this one: nothing here changes, so minimal mode is just as it was when it closes
  void OpenCouch() {
    if (!Visible || WindowState == FormWindowState.Minimized || scanning && games.Count == 0) return;
    hoverWait.Stop(); HoverCard.HideNow();
    CouchWindow.Open(this, () => AllOwned().Where(g => !Settings.Hidden.Contains(g.Store) && !Settings.HiddenGames.Contains(g.Key)).ToList(), Play, () => { exiting = true; Close(); }, ShowGames);
  }

  protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
    if (keyData == Keys.F11) { OpenCouch(); return true; }
    return base.ProcessCmdKey(ref msg, keyData);
  }

  // CPU temperature and FPS: when turned on, Windows asks permission to start the helper once per session,
  // the first time the window is shown. The helper closes by itself when Netbeast closes.
  bool helperAsked;
  void StartHelperIfOn() {
    if (Program.Linux || sampleMode || helperAsked) return;
    if (!Settings.CpuTemp && Sensor.OldSetupExists) { Settings.CpuTemp = true; Settings.Save(); }   // was on with the older setup
    helperAsked = true;
    // already set up: make sure it's running, no prompt. (Not set up yet: start it once from the bottom bar or Settings \u2192 Performance)
    ThreadPool.QueueUserWorkItem(delegate { Program.Try(() => { if (Sensor.IsSetUp) Sensor.EnsureSilent(); }); });
  }

  // If set up, just make sure it's running (no prompt). If not, do the one-time setup: Windows asks permission ONCE,
  // then the helper starts itself automatically at every sign-in from now on.
  void StartHelperNow() {
    ThreadPool.QueueUserWorkItem(delegate {
      if (Sensor.Running) return;
      if (Sensor.IsSetUp) { Sensor.EnsureSilent(); return; }
      try {
        int code = Sensor.Elevated("/setupsensor");
        if (code == 0) { Settings.CpuTemp = true; Settings.Save(); Sensor.EnsureSilent();
          ui.Post(delegate { status.Text = "CPU temperature and FPS are set up \u2014 they'll start on their own from now on, no more prompts."; }, null); }
        else ui.Post(delegate { status.Text = "Setup didn't finish. Try again from Settings \u2192 Performance."; }, null);
      } catch (System.ComponentModel.Win32Exception x) {
        if (x.NativeErrorCode == 1223) ui.Post(delegate { status.Text = "CPU temperature and FPS are off \u2014 permission wasn't given. Settings \u2192 Performance can set them up."; }, null);
      } catch { }
    });
  }

  // the window title, with a holiday greeting while one is on
  string TitleText() {
    var h = Themes.ActiveHoliday();
    return Program.AppName + " " + Program.Version + (h != null ? "  —  " + h.Emoji + " " + h.Greeting : "");
  }

  // re-dress when a holiday starts or ends mid-session (colours read at paint update at once; a restart isn't forced)
  void CheckHoliday() {
    var was = Themes.Applied;
    Themes.Apply();
    if (Themes.Applied == was) return;
    Text = TitleText();
    Program.Try(() => { Native.ApplyOpacityToAll(); foreach (Form f in Application.OpenForms) f.Invalidate(true); });
  }

  protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Discord.WindowOpen(Visible); }

  protected override void OnShown(EventArgs e) {
    base.OnShown(e);
    if (Intro != null) BeginInvoke((Action)TakeOver);            // once everything below is in place
    Sfx.Hook(this);               // menu sounds for the buttons (game tiles get theirs as they're added)
    if (Settings.PlayerOpen && !Settings.Minimal) ShowPlayer(true);
    bool friendsStart = Settings.FriendsOpen;             // the friends list always opens with Netbeast
    if (!friendsStart) Program.Try(() => friendsStart = SteamFriends.Ready);      // (not for someone who hasn't set up Steam friends)
    if (friendsStart && !Settings.Minimal) ShowFriends(true);
    if (LinuxApp.File != null) LinuxApp.Menu(this);
    if (!sampleMode) { var going = new System.Windows.Forms.Timer { Interval = 8000 }; going.Tick += delegate { going.Dispose(); GoBack.Started(); }; going.Start(); }      // this version starts fine
    ShowMini();
    if (Settings.Minimal) ApplyMinimal();
    ApplyVoice(false);
    if (!sampleMode) Defender.OfferOnce(this);        // first run: offer a Windows Defender exclusion
    StartHelperIfOn();
    if (Settings.FirstRun && !sampleMode && !startHidden) BeginInvoke((Action)ShowFirstRunSetup);
  }

  // The one-time welcome checklist shown on the very first launch. Every step is optional; there's a Skip button.
  void ShowFirstRunSetup() {
    Settings.FirstRun = false;   // only ever once
    var steps = new List<SetupStep> {
      new SetupStep { Icon = "\uD83D\uDD0D", Title = "Scan your game library", Desc = "Find games from Steam, Epic, GOG, Xbox and more.", Button = "Scan now", Do = () => Rescan(true) },
      new SetupStep { Icon = "\uD83C\uDF21", Title = "CPU temperature & game FPS", Desc = "Turn on the optional helper to see temps and in-game FPS.", Button = "Set up", Do = () => { SettingsWindow.NextPage = "Performance"; OpenSettings(); } },
      new SetupStep { Icon = "\uD83D\uDD79", Title = "Connect GOG (optional)", Desc = "Show your full GOG library \u2014 no Galaxy needed.", Button = "Open", Do = () => { SettingsWindow.NextPage = "Games"; OpenSettings(); } },
      new SetupStep { Icon = "\uD83D\uDCE1", Title = "Streaming (optional)", Desc = "Hook up Twitch/YouTube/Kick for streamer mode.", Button = "Open", Do = () => { SettingsWindow.NextPage = "Streaming"; OpenSettings(); } },
      new SetupStep { Icon = "\uD83C\uDFA8", Title = "Pick a theme", Desc = "Make Netbeast yours with a color theme.", Button = "Choose", Do = () => { SettingsWindow.NextPage = "Appearance"; OpenSettings(); } },
    };
    if (LinuxApp.File != null) steps.Add(new SetupStep { Icon = "\uD83D\uDCCC", Title = "Add to your app menu", Desc = "Moved this file later? Just open it once.", Button = "Add", Do = () => LinuxApp.AddToMenu(this) });
    if (Program.Linux) { steps.RemoveRange(1, 2); steps[0].Desc = "From Steam, Epic, GOG, Heroic, itch.io and your emulators."; }      // (those two are for Windows)
    Program.Try(() => SetupWindow.Open(this, steps));
  }

  // ---------- updates: a green "Update to x.y" button appears in the top bar when GitHub has a newer version ----------
  Button updateButton;
  Panel updateHolder;
  Updater.Release update;
  bool updating;

  void ShowUpdate(Updater.Release r) {
    bool isNew = update == null || update.Version != r.Version;
    update = r;
    if (updating) return;
    updateButton.Text = "\u2B06  Update to " + r.Version;
    updateHolder.Visible = true;
    tips.SetToolTip(updateButton, "Netbeast " + r.Version + " is out \u2014 click to download and install it");
    if (isNew) PopUpUpdate();
  }

  // The pop-up: asks once per new version. "Later" leaves the green button in the top bar.
  void PopUpUpdate() {
    if (!Visible || WindowState == FormWindowState.Minimized) {   // in the tray or minimized: pop up when the window is back
      tray.ShowBalloonTip(6000, "Update available", "Netbeast " + update.Version + " is ready. Open Netbeast to install it.", ToolTipIcon.Info);
      EventHandler later = null;
      later = delegate {
        if (!Visible || WindowState == FormWindowState.Minimized) return;
        VisibleChanged -= later; Resize -= later;
        BeginInvoke((Action)PopUpUpdate);
      };
      VisibleChanged += later; Resize += later;
      return;
    }
    if (updating || OwnedForms.Any(o => o is UpdatePopup)) return;
    if (UpdatePopup.Ask(this, update.Version)) InstallUpdate();
  }

  void InstallUpdate() {
    if (update == null || updating) return;
    updating = true;
    updateButton.Text = "Downloading\u2026";
    Updater.Download(update, pct => updateButton.Text = "Downloading " + Math.Max(0, pct) + "%", (error, file) => {
      string problem = null;
      if (error != null) problem = "The download failed: " + error.Message;
      else {
        updateButton.Text = "Installing\u2026";
        try { Updater.Install(file); return; }
        catch (Exception x) { problem = "Couldn't install the update: " + x.Message + (Program.Linux ? "" : "\n\nTry moving Netbeast to a folder like C:\\Netbeast."); }
      }
      updating = false;
      updateButton.Text = "\u2B06  Update to " + update.Version;
      MessageBox.Show(this, problem, "Netbeast update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    });
  }

  void OpenSettings() {
    var hoverWas = Settings.HoverCard; var voiceWas = Settings.VoiceCommands; var miniWas = Settings.MiniPlayer; var minimalWas = Settings.Minimal; var voiceDevWas = Settings.VoiceDevice; var voiceStrictWas = Settings.VoiceStrictness; var voiceGamesWas = Settings.VoiceGames;
    HoverCard.HideNow(); UiWatch.Doing("opening Settings");
    SettingsWindow.Open(this, () => weather.CityChanged(), () => { ShowGames(); Rescan(true); }, ApplyNews, () => Program.Try(() => Displays.Place(this)));
    UiWatch.Doing("closing Settings");
    if (hoverWas != Settings.HoverCard && !IsDisposed) ShowGames();
    if (miniWas != Settings.MiniPlayer && !IsDisposed) ShowMini();
    if (minimalWas != Settings.Minimal && !IsDisposed) ApplyMinimal();
    if (!IsDisposed && (voiceWas != Settings.VoiceCommands || (Settings.VoiceCommands && (voiceWakeWas != Settings.VoiceWake || voiceDevWas != Settings.VoiceDevice || voiceStrictWas != Settings.VoiceStrictness || voiceGamesWas != Settings.VoiceGames)))) ApplyVoice(true);
  }

  void ApplyNews() {
    bool news = Settings.ShowNews && !Settings.Minimal;
    ticker.Visible = news;
    if (news) ticker.Start(); else ticker.Stop();
  }

  // A second launch (from the taskbar's right-click menu) leaves a note of what to open
  static string TakeCommand() {
    var file = Path.Combine(Program.DataDir, "command.txt");
    string cmd = null;
    Program.Try(() => { if (File.Exists(file)) { cmd = File.ReadAllText(file).Trim(); File.Delete(file); } });
    return cmd;
  }
  void RunCommand(string cmd) {
    if (cmd == "/settings") OpenSettings();
    else if (cmd == "/upcoming") UpcomingWindow.Open(this);
    else if (cmd == "/tools") ToolsWindow.Open(this, games.Where(g => !Settings.Hidden.Contains(g.Store)).ToList());
    else if (cmd == "/rescan") Rescan(true, true);
  }

  // The right-click menu on Netbeast's taskbar button (Windows' jump list). Set up through Windows' own shell classes,
  // loaded only on Windows so Netbeast still builds and runs without them.
  static void SetJumpList() {
    if (Program.Linux) return;
    Program.Try(() => {
      var asm = System.Reflection.Assembly.Load("PresentationFramework, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35");
      var listType = asm.GetType("System.Windows.Shell.JumpList"); var taskType = asm.GetType("System.Windows.Shell.JumpTask");
      var list = Activator.CreateInstance(listType);
      var items = listType.GetProperty("JumpItems").GetValue(list, null) as System.Collections.IList;
      foreach (var t in new[] { new[] { "Settings", "/settings", "Open Netbeast's settings" } }) {
        var task = Activator.CreateInstance(taskType);
        taskType.GetProperty("Title").SetValue(task, t[0], null);
        taskType.GetProperty("Arguments").SetValue(task, t[1], null);
        taskType.GetProperty("Description").SetValue(task, t[2], null);
        taskType.GetProperty("ApplicationPath").SetValue(task, Updater.ExePath, null);
        taskType.GetProperty("IconResourcePath").SetValue(task, Updater.ExePath, null);
        items.Add(task);
      }
      listType.GetProperty("ShowRecentCategory").SetValue(list, false, null);
      listType.GetMethod("Apply").Invoke(list, null);
    });
  }

  void BuildTray() {
    tray.Icon = Icon ?? SystemIcons.Application;
    tray.ContextMenuStrip = new ContextMenuStrip { Renderer = new DarkMenu() };
    tray.ContextMenuStrip.Items.Add("Open Netbeast", null, delegate { ShowFromTray(); });
    tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
    tray.ContextMenuStrip.Items.Add("\u2699  Settings", null, delegate { ShowFromTray(); OpenSettings(); });
    tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
    tray.ContextMenuStrip.Items.Add("Exit", null, delegate { exiting = true; Close(); });
    foreach (ToolStripItem i in tray.ContextMenuStrip.Items) i.ForeColor = Color.White;
    SetJumpList();
    tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) ShowFromTray(); };
    tray.BalloonTipClicked += delegate { ShowFromTray(); };
    tray.Visible = true;
  }

  // The window appears behind the intro and the intro dissolves into it: 0.3 seconds by the clock, however busy the PC is
  void TakeOver() {
    var intro = Intro; Intro = null;
    if (Program.Linux) { Program.Try(intro.Finish); Activate(); return; }
    double target = Settings.Transparent ? Math.Max(50, Math.Min(100, Settings.OpacityLevel)) / 100.0 : 1.0;
    Stopwatch clock = null;
    var fade = new System.Windows.Forms.Timer { Interval = 15 };
    fade.Tick += delegate {                        // (ticks come only after the window has been drawn)
      if (clock == null) clock = Stopwatch.StartNew();
      double t = clock.Elapsed.TotalSeconds, up = Math.Min(1, t / 0.14), away = Math.Min(1, Math.Max(0, (t - 0.1) / 0.2));
      Program.Try(() => { Opacity = target * up; if (!intro.IsDisposed) intro.Opacity = 1 - away; });
      if (away < 1) return;
      fade.Stop(); fade.Dispose(); Program.Try(intro.Finish); Program.Try(() => Native.ApplyOpacity(this)); Activate();
    };
    fade.Start();
  }

  // ---------- window life ----------
  protected override void SetVisibleCore(bool value) {
    if (firstShow) {
      firstShow = false;
      if (startHidden) { if (!IsHandleCreated) CreateHandle(); value = false; }
      else if (Intro != null && !Program.Linux && value) Program.Try(() => Opacity = 0);   // start invisible, until TakeOver
    }
    base.SetVisibleCore(value);
  }

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    if (!Program.Linux && !sampleMode) { Program.Try(() => wmTaskbarCreated = RegisterWindowMessage("TaskbarCreated")); RegisterQuickHotkey(); RegisterClipKey(); Clips.KeyChanged -= RegisterClipKey; Clips.KeyChanged += RegisterClipKey; }   // tray re-add message + global quick-launch hotkey
    if (statsTimer.Enabled) return; // only once
    statsTimer.Start();
    ReadStats();
    ThreadPool.QueueUserWorkItem(delegate { var s = SystemInfo.Specs(); ui.Post(delegate { monitor.SetSpecs(s); }, null); });
    weather.RefreshWeather();
    if (Settings.ShowNews && !Settings.Minimal) ticker.Start();
    Rescan();
    if (!sampleMode) ThreadPool.QueueUserWorkItem(delegate { LauncherCheck.Start(); Thread.Sleep(8000); Program.Try(Installs.GoOn); });      // installs that weren't finished last time
    if (JustUpdated) tray.ShowBalloonTip(4000, Program.AppName + " updated", "You're now on version " + Program.Version + ".", ToolTipIcon.Info);
    if (!sampleMode) new Thread(() => {
      // the upcoming games list: refresh it in the background when it's more than 6 hours old
      while (true) { Thread.Sleep(20000); Upcoming.Refresh(); Program.Try(() => GameNews.Refresh(games.ToList())); Thread.Sleep(1800000); }
    }) { IsBackground = true }.Start();
    if (!sampleMode) new Thread(() => {
      // look shortly after start, then every hour while Netbeast stays open
      Thread.Sleep(JustUpdated ? 60000 : 5000);
      while (true) {
        if (Settings.CheckUpdates) {
          Updater.Release r = null;
          try { r = Updater.CheckNewer(); } catch { }
          if (r != null && r.Version != Settings.SkipVersion) ui.Post(delegate { ShowUpdate(r); }, null);
        }
        Thread.Sleep(3600000);
      }
    }) { IsBackground = true }.Start();
    var listener = new Thread(() => { while (true) { wake.WaitOne(); ui.Post(delegate { ShowFromTray(); RunCommand(TakeCommand()); }, null); } }) { IsBackground = true };
    listener.Start();
  }

  [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int RegisterWindowMessage(string msg);
  [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mod, uint vk);
  [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
  int wmTaskbarCreated;      // set on Windows in OnHandleCreated (calling user32 at type-init would crash the Linux build)
  const int WM_HOTKEY = 0x0312, HOTKEY_QUICK = 0xB1D;
  const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, VK_SPACE = 0x20;
  bool hotkeyOn;
  string hotkeyLabel = "";

  static void QLog(string s) { Program.Log("quicklaunch.log", DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s); }

  // Register the global quick-launch hotkey. Ctrl+Alt+Space is first choice, but other apps may own it, so fall back.
  void RegisterQuickHotkey() {
    if (Program.Linux || sampleMode || hotkeyOn) return;
    var combos = new[] {
      new object[] { MOD_CONTROL | MOD_ALT, VK_SPACE, "Ctrl+Alt+Space" },
      new object[] { MOD_CONTROL | MOD_SHIFT, VK_SPACE, "Ctrl+Shift+Space" },
      new object[] { MOD_CONTROL | MOD_ALT, (uint)0x47, "Ctrl+Alt+G" },
    };
    foreach (var c in combos) {
      bool ok = false; int err = 0;
      Program.Try(() => { ok = RegisterHotKey(Handle, HOTKEY_QUICK, (uint)c[0], (uint)c[1]); err = System.Runtime.InteropServices.Marshal.GetLastWin32Error(); });
      QLog("RegisterHotKey " + c[2] + " -> " + (ok ? "OK" : "FAILED (err " + err + ")"));
      if (ok) { hotkeyOn = true; hotkeyLabel = (string)c[2]; break; }
    }
    if (!hotkeyOn) QLog("no global hotkey could be registered (all combos in use by other apps)");
  }

  // The clip button's key: only taken from other apps while it's turned on
  const int HOTKEY_CLIP = 0xB1E, HOTKEY_VOICE = 0xB1F; bool clipKeyOn, voiceKeyOn;
  void RegisterClipKey() {
    if (Program.Linux || sampleMode || !IsHandleCreated) return; uint mod, vk;
    if (clipKeyOn) Program.Try(() => UnregisterHotKey(Handle, HOTKEY_CLIP)); if (voiceKeyOn) Program.Try(() => UnregisterHotKey(Handle, HOTKEY_VOICE)); clipKeyOn = voiceKeyOn = Clips.KeyTaken = Voice.KeyTaken = false;
    if (Settings.ClipOn && HotKeys.Parse(Settings.ClipKey, out mod, out vk)) { uint a = mod, b = vk; Program.Try(() => clipKeyOn = RegisterHotKey(Handle, HOTKEY_CLIP, a | 0x4000, b)); Clips.KeyTaken = !clipKeyOn; }      // 0x4000: holding it down counts once
    if (HotKeys.Parse(Settings.VoiceKey, out mod, out vk)) { uint a = mod, b = vk; Program.Try(() => voiceKeyOn = RegisterHotKey(Handle, HOTKEY_VOICE, a | 0x4000, b)); Voice.KeyTaken = !voiceKeyOn; }
  }
  // The voice key: off when it's listening, on when it isn't
  void SwitchVoice() {
    if (Settings.Minimal) { ClipNote.Pop("Voice commands", "They\u2019re off in minimal mode."); return; }
    Settings.VoiceCommands = !Settings.VoiceCommands; Settings.Save(); ApplyVoice(false);
    ClipNote.Pop(Settings.VoiceCommands ? "Voice commands on" : "Voice commands off", Settings.VoiceCommands ? "Say " + (Settings.VoiceWake ? "\u201CNetbeast, open\u201D" : "\u201COpen\u201D") + " and a game\u2019s name." : "Press " + Settings.VoiceKey + " to turn them on again.");
  }

  protected override void WndProc(ref Message m) {
    base.WndProc(ref m);
    if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_VOICE) Program.Try(SwitchVoice);
    if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_CLIP) Clips.Take((title, text) => ui.Post(delegate { if (!IsDisposed) ClipNote.Pop(title, text); }, null));
    // Windows re-creates the notification area (Explorer restart, etc.) and drops our tray icon - put it back.
    if (wmTaskbarCreated != 0 && m.Msg == wmTaskbarCreated) Program.Try(() => { tray.Visible = false; tray.Visible = true; });
    // global quick-launch hotkey (Ctrl+Alt+Space): pop the search box from anywhere
    if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_QUICK) Program.Try(() => QuickLaunch.Toggle(games, g => Play(g)));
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
    hoverWait.Stop(); HoverCard.HideNow();
    if (hotkeyOn) Program.Try(() => UnregisterHotKey(Handle, HOTKEY_QUICK)); if (clipKeyOn) Program.Try(() => UnregisterHotKey(Handle, HOTKEY_CLIP)); if (voiceKeyOn) Program.Try(() => UnregisterHotKey(Handle, HOTKEY_VOICE));
    Overlay.Close();
    Sensor.WantFps(false);
    Sensor.StopLocalFps();
    Sensor.RequestStop();
    Voice.Quit(); DiscordLink.Quit();
    tray.Visible = false; tray.Dispose(); statsTimer.Dispose();
    base.OnFormClosed(e);
  }

  void ShowFromTray() {
    Show();
    if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
    Activate();
    StartHelperIfOn();
  }

  // ---------- stats ----------
  void ReadStats() {
    if ((!Visible || WindowState == FormWindowState.Minimized) && !Settings.Overlay && !PlayTracker.Detected) return;      // nobody sees the gauges; the in-game overlay and the performance report still need the readings
    if (Interlocked.Exchange(ref statsBusy, 1) == 1) return;
    ThreadPool.QueueUserWorkItem(delegate {
      Snapshot s = null;
      try { s = SystemInfo.Read(); } catch { }
      Program.Try(() => PerfReport.Add(s));
      ui.Post(delegate { statsBusy = 0; if (s != null) { lastSnap = s; monitor.Display(s); } }, null);
    });
  }

  // ---------- games ----------
  // Looks for games in the background. What's on screen stays until something has really changed; when Netbeast starts, that's last time's library.
  // again: the Rescan button, which looks up every cover again too
  bool looked;
  void Rescan(bool force = false, bool again = false) {
    if ((scanning && !force) || sampleMode) return;
    scanning = true;
    int round = ++scanRound; bool first = !looked; looked = true;
    summaryBar.Text = games.Count == 0 ? "Scanning your library..." : "Looking for new games...";
    if (games.Count == 0) ShowGames();
    ThreadPool.QueueUserWorkItem(delegate {
      if (first) {
        var last = Remembered.Load();
        if (last.Count > 0) ui.Post(delegate { if (IsDisposed || games.Count > 0) return; games = last; OwnedChanged(); ShowGames(); if (scanning) summaryBar.Text = "Looking for new games..."; }, null);
      }
      List<Game> list = null;
      Program.Try(() => list = Library.Scan());
      ui.Post(delegate {
        if (round != scanRound || IsDisposed) return;
        scanning = false;
        var before = Remembered.Look(games); if (list != null) games = Remembered.Merge(games, list);      // (a scan that failed changes nothing)
        OwnedChanged(); UpdatesChanged(); StoreIcons.Refresh(); foreach (var b in tabs.Values) b.Invalidate();
        if (games.Count == 0 || filter == "owned" || search.Text.Trim() != "" || Remembered.Look(games) != before) ShowGames(); else SummaryText();
        NewsChanged(); if (Settings.VoiceCommands) ApplyVoice(false);
        var now = games.ToList(); if (list != null) ThreadPool.QueueUserWorkItem(delegate { Remembered.Save(now); });
        ThreadPool.QueueUserWorkItem(delegate { Program.Try(() => FpsWatch.Build(now));                  // (reads every game's folder: the covers don't wait for it)
          bool found = false; Program.Try(() => found = LauncherCloser.FindUbisoft(now)); if (found) ui.Post(delegate { if (IsDisposed) return; if (filter == "Ubisoft") ShowGames(); else ShowTabs(); }, null); });      // which ones open Ubisoft Connect first
        ThreadPool.QueueUserWorkItem(delegate { Covers(now, round, again); });
      }, null);
    });
  }
  // Covers for games without one first, the last played ones ahead; then last time's are looked up again
  void Covers(List<Game> list, int round, bool again) {
    foreach (var g in list.Where(g => again || g.OldArt || g.Cover == null).OrderBy(g => g.Cover != null || g.Logo != null).ThenByDescending(g => g.LastPlayed ?? DateTime.MinValue).ToList()) {
      if (round != scanRound) return;
      var game = g; bool changed = false; Program.Try(() => changed = Remembered.LoadArt(game));
      if (changed) ui.Post(delegate { if (IsDisposed) return; grid.Repaint(game); RepaintRecent(game); }, null);
    }
    ui.Post(delegate { LookAround(true); }, null);
    MemoryUse.Tidy(); if (!sampleMode) { MemoryUse.Start(); UiWatch.Start(ui); }
  }

  // Ubisoft's button also has Ubisoft's games you own on Steam or Epic (they're under those as well)
  static bool InStore(Game g, string store) { return g.Store == store || (store == "Ubisoft" && LauncherCloser.ViaUbisoft(g)); }
  void ShowTabs() {
    if (ownedMenu != null) { var c = filter == "owned" ? Theme.Accent : ownedBack; if (ownedMenu.BackColor != c) ownedMenu.BackColor = c; }
    counts.Clear();
    counts["All"] = games.Count(g => !Settings.Hidden.Contains(g.Store));
    foreach (var s in stores.Skip(1)) counts[s] = s == "Favorites" ? games.Count(g => !Settings.Hidden.Contains(g.Store) && Settings.Favorites.Contains(g.Key)) : games.Count(g => InStore(g, s) && !Settings.Hidden.Contains(g.Store));
    if (filter != "All" && counts.ContainsKey(filter) && (Settings.Hidden.Contains(filter) || counts[filter] == 0) && !scanning) filter = "All";
    if (filter.StartsWith("col:") && !Settings.Collections.ContainsKey(filter.Substring(4))) filter = "All";   // collection was deleted
    foreach (var kv in tabs) {
      kv.Value.Visible = kv.Key == "All" || (!Settings.Hidden.Contains(kv.Key) && counts[kv.Key] > 0);
      kv.Value.BackColor = kv.Key == filter ? Theme.Accent : Theme.Panel; kv.Value.Invalidate();
      int n; counts.TryGetValue(kv.Key, out n); int other = kv.Key == "Ubisoft" ? games.Count(g => g.Store != "Ubisoft" && InStore(g, "Ubisoft") && !Settings.Hidden.Contains(g.Store)) : 0;
      tips.SetToolTip(kv.Value, StoreLabel(kv.Key) + "  \u2014  " + n + (n == 1 ? " game" : " games") + (other > 0 ? "\nIncludes " + other + " you have on Steam or Epic" : ""));
    }
  }

  void ShowGames() {
    if (InvokeRequired) { BeginInvoke((Action)ShowGames); return; }
    UiWatch.Doing("showing the games");
    ShowTabs();

    var shown = Sorted((filter == "owned" || search.Text.Trim() != "" || filter == "Favorites" || filter.StartsWith("col:") ? AllOwned() : games).Where(g => !Settings.Hidden.Contains(g.Store) && !Settings.HiddenGames.Contains(g.Key) && (filter == "All" || InStore(g, filter) || (filter == "owned" && g.NotInstalled) || (filter == "Favorites" && Settings.Favorites.Contains(g.Key)) || (filter == "Subscription" && Settings.Subscriptions.Contains(g.Key)) || (filter.StartsWith("col:") && InCollection(filter.Substring(4), g))) && (driveFilter == null || g.Drive == driveFilter) &&
      g.Name.IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
    int matching = shown.Count, extra = 0; var steamOwned = new HashSet<Game>(owned); shown = shown.Where(g => !steamOwned.Contains(g) || extra++ < OwnedShown).ToList();
    grid.SuspendLayout();
    while (grid.Controls.Count > 0) grid.Controls[0].Dispose();
    foreach (var g in shown) {
      var tile = new GameTile(g);
      tile.Play += PlayOrStop;
      var menu = TileMenu(g);
      tile.ContextMenuStrip = menu;
      menu.Opening += delegate { hoverWait.Stop(); HoverCard.HideNow(); };
      tile.Disposed += delegate { menu.Dispose(); };
      if (Settings.HoverCard && !Settings.Minimal) {
        tile.MouseEnter += delegate { hoverTile = tile; hoverWait.Stop(); hoverWait.Start(); };
        tile.MouseLeave += delegate { if (hoverTile == tile) { hoverWait.Stop(); hoverTile = null; } };
        tile.MouseDown += delegate { hoverWait.Stop(); HoverCard.HideNow(); };
      } else tips.SetToolTip(tile, TipFor(g));
      grid.Controls.Add(tile);
    }
    grid.ResumeLayout(); OwnedArt(shown); CouchWindow.Again();
    FillRecent();
    if (padUsed) Select(shown.Count == 0 ? -1 : Math.Max(0, Math.Min(selected, shown.Count - 1)));

    empty.Visible = shown.Count == 0;
    grid.Visible = !empty.Visible;
    empty.Text = scanning ? "Scanning your library..." : games.Count == 0 ? "No games found yet.\nUse \u201C+ Add a game\u201D to add one." : filter == "owned" && search.Text.Trim() == "" ? "Nothing here: every game Netbeast knows you own is installed.\nConnect Steam in the friends list, and your other launchers in Settings \u2192 Games, to see everything you own." : "No games match.";
    summaryBar.Cursor = driveFilter != null ? Cursors.Hand : Cursors.Default;
    shownCount = shown.Count; matchCount = matching; SummaryText();
  }
  int shownCount, matchCount;
  void SummaryText() {
    int matching = matchCount;
    if (!scanning && padUsed) summaryBar.Text = PadHint;
    else if (!scanning && filter == "owned")
      summaryBar.Text = matching == 0 ? "Connect Steam in the friends list, and your other launchers in Settings \u2192 Games" : (shownCount < matching ? "Showing " + shownCount + " of " + matching : matching.ToString()) + (matching == 1 ? " game" : " games") + " you own but haven\u2019t installed   \u00B7   click one to install it" + (shownCount < matching ? "   \u00B7   search to find the rest" : "");
    else if (!scanning)
      summaryBar.Text = (driveFilter != null ? "Showing games on " + Storage.Short(driveFilter) + " \u2014 click here to show all drives   \u00B7   " : "") + games.Count + " games   \u00B7   " + (Library.EpicNote != "" ? Library.EpicNote + "   \u00B7   " : "") + "right-click a game for more";
  }

  // Update the sidebar FPS readout (moved here from the bottom bar). Runs from a background thread, so marshal to the UI.
  void SideFps(int fps, string game, string noFps) {
    if (!IsHandleCreated) return;
    BeginInvoke((Action)(() => {
      var s = lastSnap;
      Overlay.Update(fps >= 0 && game != null, fps, s.CpuTemp, s.Cpu, s.Gpu, s.GpuTemp);   // the on-screen overlay, shown only over the game
      if (fps >= 0 && game != null) {
        sideFps.ForeColor = fps >= 60 ? Color.FromArgb(70, 230, 140) : fps >= 30 ? Theme.Gold : Color.FromArgb(255, 100, 100);
        sideFps.Say(game, fps + " FPS"); sideFps.Visible = true;
      } else if (noFps != null) {
        sideFps.ForeColor = Theme.Dim; sideFps.Say(noFps, "FPS off"); sideFps.Visible = true;
      } else { sideFps.Visible = false; }
    }));
  }

  // "Surprise me": pick a random installed game from the current (non-hidden) library and play it.
  void SurpriseMe() {
    var pool = games.Where(g => g != null && !g.NotInstalled && !Settings.Hidden.Contains(g.Store)).ToList();
    if (pool.Count == 0) { status.Text = "No installed games to pick from yet \u2014 scan or add a game first"; return; }
    var pick = pool[new Random().Next(pool.Count)];
    status.Text = "\uD83C\uDFB2  Surprise! Launching " + pick.Name;
    Play(pick);
  }

  bool InCollection(string name, Game g) { HashSet<string> set; return Settings.Collections.TryGetValue(name, out set) && set.Contains(g.Key); }

  // A game's cover has arrived: show it in the "Jump back in" strip too
  void RepaintRecent(Game g) {
    if (recentFlow == null || recentFlow.IsDisposed) return;
    foreach (Control c in recentFlow.Controls) { var t = c as GameTile; if (t != null && t.Game == g) t.Invalidate(); var h = c as HeroCard; if (h != null && h.Game == g) h.Invalidate(); }
  }

  // Populate the "Jump back in" strip with the most recently played games (only on the unfiltered grid view).
  void FillRecent() {
    if (recentWrap == null) return;
    while (recentFlow.Controls.Count > 0) recentFlow.Controls[0].Dispose();
    bool show = filter == "All" && search.Text.Trim() == "" && !GameTile.ListMode && !Settings.Minimal;
    var recents = show ? games.Where(g => g.LastPlayed != null && !Settings.Hidden.Contains(g.Store) && !Settings.HiddenGames.Contains(g.Key)).OrderByDescending(g => g.LastPlayed).Take(12).ToList() : new List<Game>();
    if (recents.Count < 2) { recentWrap.Visible = false; recentWrap.Height = 0; return; }
    // the last one played gets the wide card; the game that's running has its banner above already
    var top = recents.FirstOrDefault(g => PlayTracker.Current == null || g.Key != PlayTracker.Current.Key) ?? recents[0]; heroSkips = PlayTracker.Current;
    var hero = new HeroCard(top); hero.Play += PlayOrStop; var hm = TileMenu(top); hero.ContextMenuStrip = hm; hero.Disposed += delegate { hm.Dispose(); }; recentFlow.Controls.Add(hero);
    foreach (var g in recents.Where(x => x != top)) {
      var t = new GameTile(g) { Size = new Size(112, 164), Margin = new Padding(6, 6, 6, 2) };
      t.Play += PlayOrStop;
      recentFlow.Controls.Add(t);
    }
    recentWrap.Height = 180; recentWrap.Visible = true;
    FitRecent();
  }

  // Only whole tiles are shown: the older ones step aside when there's less room (the friends list is open, a small window)
  void FitRecent() {
    if (recentFlow.Controls.Count == 0) return;
    const int tile = 124;                              // a tile and its margins; the wide card takes what the whole tiles leave over
    int room = recentFlow.ClientSize.Width - 22 - 26 - SystemInformation.VerticalScrollBarWidth - 2, small =      // from the covers' left edge to their right one
      Math.Max(0, Math.Min(recentFlow.Controls.Count - 1, (room - 380) / tile));
    recentFlow.SuspendLayout();
    recentFlow.Controls[0].Width = Math.Max(300, Math.Min(620, room - small * tile - (small > 0 ? 2 : 0)));
    for (int i = 1; i < recentFlow.Controls.Count; i++) { var c = recentFlow.Controls[i]; bool on = i <= small; if (c.Visible != on || !recentWrap.Visible) c.Visible = on; }
    recentFlow.ResumeLayout();
  }

  // Saved views: remember the current filter + sort + search under a name.
  void SavePreset() {
    var name = PromptName("Save view", "Name this view:"); if (string.IsNullOrEmpty(name)) return;
    name = name.Replace("\t", " ").Trim(); if (name == "") return;
    Settings.FilterPresets.RemoveAll(p => { var a = p.Split('\t'); return a.Length > 0 && a[0] == name; });
    Settings.FilterPresets.Add(name + "\t" + filter + "\t" + Settings.Sort + "\t" + (search == null ? "" : search.Text.Trim()));
    Settings.Save();
  }
  void ApplyPreset(string p) {
    var a = p.Split('\t'); if (a.Length < 3) return;
    Docking.Hide();
    filter = a[1]; Settings.Sort = a[2];
    if (search != null) search.Text = a.Length > 3 ? a[3] : "";
    Settings.Save(); ShowGames();
  }

  // Apply the dark theme to a submenu dropdown.
  static void InOrder(ToolStripMenuItem group, params string[] names) {
    var all = group.DropDownItems.Cast<ToolStripItem>().ToList(); group.DropDownItems.Clear();
    group.DropDownItems.AddRange(all.OrderBy(i => { int n = Array.FindIndex(names, x => i.Text.Contains(x)); return n < 0 ? 99 : n; }).ToArray());
  }
  void StyleDrop(ToolStripMenuItem parent) {
    var dd = parent.DropDown as ToolStripDropDownMenu; if (dd != null) dd.Renderer = new DarkMenu();
    parent.DropDown.BackColor = Theme.Panel;
    foreach (ToolStripItem i in parent.DropDownItems) { i.ForeColor = Color.White; i.BackColor = Theme.Panel; }
  }

  // A small themed name prompt (for new collections, etc.). Returns the trimmed text, or null if cancelled.
  string PromptName(string title, string prompt) {
    using (var d = new Form { Text = title, ClientSize = new Size(360, 132), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = Theme.Bg, ForeColor = Color.White, Font = Theme.Font(10), ShowInTaskbar = false }) {
      Native.BlackTitleBar(d);
      var lbl = new Label { Text = prompt, Location = new Point(16, 16), AutoSize = true };
      var box = new TextBox { Location = new Point(16, 44), Width = 328, BackColor = Theme.PanelHi, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
      var ok = Theme.FlatButton("OK", 90, 32); ok.BackColor = Theme.Accent; ok.TextAlign = ContentAlignment.MiddleCenter; ok.Padding = Padding.Empty; ok.Location = new Point(254, 88); ok.DialogResult = DialogResult.OK;
      var cancel = Theme.FlatButton("Cancel", 90, 32); cancel.BackColor = Theme.PanelHi; cancel.TextAlign = ContentAlignment.MiddleCenter; cancel.Padding = Padding.Empty; cancel.Location = new Point(156, 88); cancel.DialogResult = DialogResult.Cancel;
      d.Controls.AddRange(new Control[] { lbl, box, ok, cancel }); d.AcceptButton = ok; d.CancelButton = cancel;
      return d.ShowDialog(this) == DialogResult.OK ? box.Text.Trim() : null;
    }
  }

  void OpenSpace() { OpenStorage(1); }
  // how many games were updated lately, on the menu row; and the dots on the tiles
  Button updatesMenu, ownedMenu; Color ownedBack;
int updatesCount;
  void UpdatesChanged() {
    if (IsDisposed || updatesMenu == null) return;
    int n = GameUpdates.Count(games.Where(g => !Settings.Hidden.Contains(g.Store)).ToList()); if (n == updatesCount) return;
    updatesCount = n; updatesMenu.Invalidate(); tips.SetToolTip(updatesMenu, n == 0 ? "" : n + (n == 1 ? " game has an update" : " games have an update"));
  }

  // ---------- Steam games you own but haven't installed: kept out of the main view, shown under "Not installed" and when you search ----------
  List<Game> owned = new List<Game>();
  const int OwnedShown = 150;                  // at once: more covers than this and scrolling gets heavy. Searching finds the rest
  List<Game> AllOwned() { return games.Concat(owned).ToList(); }
  void OwnedChanged() {
    SteamOwned.Apply(games); owned = SteamOwned.NotInstalled(games).Concat(StoreOwned.NotInstalled(games)).ToList();
    if (ownedMenu != null) { int n = owned.Count + games.Count(g => g.NotInstalled); ownedMenu.Text = "\u2601  Not installed" + (n > 0 ? "  (" + n + ")" : ""); }
  }
  readonly HashSet<Game> artAsked = new HashSet<Game>();
  void OwnedArt(List<Game> shown) {
    var need = shown.Where(g => g.NotInstalled && g.Store != "GOG" && g.Cover == null && g.Logo == null && artAsked.Add(g)).ToList(); if (need.Count == 0) return;
    ThreadPool.QueueUserWorkItem(delegate { foreach (var x in need) { var g = x; Program.Try(() => Library.LoadArt(g)); ui.Post(delegate { if (!IsDisposed) grid.Repaint(g); }, null); } });
  }
  int lookAt = Environment.TickCount, quickLookAt = Environment.TickCount;
  // Every 10 minutes: updates waiting and, now and then, Steam's hours
  void LookAround(bool now) {
    if (sampleMode || scanning) return;
    if (!now && Environment.TickCount - lookAt < 600000) {            // once a minute in between: only Steam's own files, so the counter keeps up
      if (PlayTracker.Current != null || Environment.TickCount - quickLookAt < 60000) return;
      quickLookAt = Environment.TickCount; var few = games.ToList(); ThreadPool.QueueUserWorkItem(delegate { Program.Try(() => GameUpdates.Look(few, false)); }); return;
    }
    lookAt = Environment.TickCount; var list = games.ToList();
    ThreadPool.QueueUserWorkItem(delegate {
      Program.Try(() => GameUpdates.Look(list, PlayTracker.Current == null)); Program.Try(UpdateNow.Tidy);
      bool changed = false; Program.Try(() => changed = SteamOwned.Refresh(false)); Program.Try(StoreOwned.Refresh);
      if (changed) ui.Post(delegate { if (IsDisposed) return; OwnedChanged(); if (PlayTracker.Current == null) ShowGames(); }, null);
    });
  }

  void NewsChanged() {
    if (IsDisposed) return;
    foreach (Control c in grid.Controls) c.Invalidate(); if (recentFlow != null) foreach (Control c in recentFlow.Controls) c.Invalidate();
  }
  // Uninstall a game using its own uninstaller / the store, or Windows "Apps & features" as a fallback. Netbeast only deletes files itself for Epic games no launcher knows about, after asking.
  void Uninstall(Game g) {
      if (AmazonGames.Has(g) || LinuxGames.Has(g) || (Installs.Ours(g) && EpicManifest.For(g.Folder) != null)) {            // no launcher knows it: Netbeast takes it away, going by Epic's list of its files
        if (MessageBox.Show(this, "Uninstall " + g.Name + "?\n\nThis deletes the game\u2019s files in " + g.Folder + ". Anything else in that folder, like mods or saves, stays.", "Uninstall " + g.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        if (PlayTracker.On(g) || Installs.For(g) != null) { status.Text = "Close " + g.Name + " first."; return; } status.Text = "Uninstalling " + g.Name + "\u2026";
        ThreadPool.QueueUserWorkItem(delegate { bool ok = false; Program.Try(() => ok = Installs.Uninstall(g)); ui.Post(delegate { if (IsDisposed) return; status.Text = ok ? g.Name + " is uninstalled." : "Couldn\u2019t uninstall " + g.Name + "."; Rescan(true); }, null); }); return;
      }
    Program.Try(() => {
      if (g.Store == "Steam" && !string.IsNullOrEmpty(g.AppId)) { Program.Open("steam://uninstall/" + g.AppId); status.Text = "Opening Steam to uninstall " + g.Name; return; }
      if (g.Folder != null && Directory.Exists(g.Folder)) {
        var un = Directory.GetFiles(g.Folder, "unins*.exe").Concat(Directory.GetFiles(g.Folder, "uninstall*.exe")).FirstOrDefault();
        if (un != null) { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(un) { UseShellExecute = true }); status.Text = "Running the uninstaller for " + g.Name; return; }
      }
      Program.Open("ms-settings:appsfeatures"); status.Text = "Opened Windows \u2018Apps & features\u2019 \u2014 remove " + g.Name + " there";
    });
  }

  // Right-click on a game. Filled in each time it opens, so what it says is always up to date (and a big library doesn't make hundreds of menus)
  ContextMenuStrip TileMenu(Game g) {
    var m = new ContextMenuStrip { Renderer = new DarkMenu(), ShowImageMargin = false };
    m.Opening += (o, e) => { var old = m.Items.Cast<ToolStripItem>().ToList(); m.Items.Clear(); foreach (var i in old) i.Dispose(); FillTileMenu(m, g); e.Cancel = false; };
    return m;
  }
  // Everyday things on top; the rest in three groups: Organize, About this game and Manage
  void FillTileMenu(ContextMenuStrip m, Game g) {
    var organize = new ToolStripMenuItem("\uD83D\uDDC2  Organize"); var about = new ToolStripMenuItem("\u2139  About this game" + (g.Store == "Steam" && !g.NotInstalled && GameNews.IsNew(g) ? "  \u2022" : "")); var manage = new ToolStripMenuItem("\uD83D\uDEE0  Manage");
    m.Items.Add(g.NotInstalled ? "\u2B07  Install" : "\u25B6  Play", null, delegate { BeginInvoke((Action)(() => Play(g))); });
    var stopIt = new ToolStripMenuItem("\u25A0  Stop") { Visible = false }; stopIt.Click += delegate { BeginInvoke((Action)(() => { if (PlayTracker.On(g)) PlayOrStop(g, true); })); }; m.Items.Add(stopIt);
    stopIt.Visible = PlayTracker.On(g); stopIt.Text = PlayTracker.Starting(g) ? "\u25A0  Stop starting it" : "\u25A0  Close game\u2026";
    // while it installs
    var hold = new ToolStripMenuItem("\u23F8  Pause") { Visible = false }; hold.Click += delegate { var j = Installs.For(g); if (j == null) return; if (j.Now == Install.State.Paused || j.Now == Install.State.Failed) Installs.Resume(j); else Installs.Pause(j); }; m.Items.Add(hold);
    var end = new ToolStripMenuItem("\u2715  Cancel install\u2026") { Visible = false }; end.Click += delegate { BeginInvoke((Action)(() => InstallWindow.AskCancel(this, Installs.For(g)))); }; m.Items.Add(end); var firstItem = m.Items[0];
    { var j = Installs.For(g); if (g.NotInstalled) firstItem.Text = j != null ? "\u2B07  Show the download" : "\u2B07  Install"; hold.Visible = j != null && !j.Steam && !j.Dropped; hold.Text = j != null && (j.Now == Install.State.Paused || j.Now == Install.State.Failed) ? "\u25B6  Resume" : "\u23F8  Pause"; end.Visible = j != null && j.CanDrop; end.Text = j != null && j.Move ? "\u2715  Cancel move\u2026" : "\u2715  Cancel install\u2026"; }
    bool fav = Settings.Favorites.Contains(g.Key);
    m.Items.Add(fav ? "\u2661  Remove from favorites" : "\u2665  Add to favorites", null, delegate {
      BeginInvoke((Action)(() => {
        if (fav) Settings.Favorites.Remove(g.Key); else Settings.Favorites.Add(g.Key);
        Settings.Save(); ShowGames();
      }));
    });
    bool wish = Settings.Wishlist.Contains(g.Key);
    organize.DropDownItems.Add(wish ? "\uD83C\uDF81  Remove from wishlist" : "\uD83C\uDF81  Add to wishlist", null, delegate {
      BeginInvoke((Action)(() => { if (wish) Settings.Wishlist.Remove(g.Key); else Settings.Wishlist.Add(g.Key); Settings.Save(); status.Text = (wish ? "Removed " : "Added ") + g.Name + (wish ? " from" : " to") + " your wishlist"; }));
    });
    organize.DropDownItems.Add((GameNotes.Has(g) ? "\uD83D\uDCDD  Notes (saved)\u2026" : "\uD83D\uDCDD  Notes\u2026"), null, delegate { BeginInvoke((Action)(() => NotesWindow.Open(this, g))); });

    if (g.Store == "Steam" && !g.NotInstalled) about.DropDownItems.Add("\uD83D\uDCF0  What\u2019s new" + (GameNews.IsNew(g) ? "  \u2022" : "\u2026"), null, delegate { BeginInvoke((Action)(() => GameNewsWindow.Open(this, games, g))); });
    if (g.Store == "Steam" && !g.NotInstalled && !Program.Linux) manage.DropDownItems.Add("\uD83D\uDD27  Check its files", null, delegate { BeginInvoke((Action)(() => CheckFiles(g))); });
    if (Installs.EpicOurs(g) && EpicAccount.SignedIn) manage.DropDownItems.Add("\u2795  Add-ons (DLC)\u2026", null, delegate { BeginInvoke((Action)(() => { if (Installs.For(g) == null) { if (AddonsWindow.Open(this, g)) status.Text = "Installing add-ons for " + g.Name + "."; } else InstallWindow.Open(this, g); })); });
    if (GameMove.Can(g)) manage.DropDownItems.Add("\u21C4  Move to another drive\u2026", null, delegate { BeginInvoke((Action)(() => { if (PlayTracker.On(g)) { status.Text = "Close " + g.Name + " first."; return; } InstallWindow.Move(this, g); })); });
    if (g.Store == "Amazon" ? AmazonGames.Has(g) && AmazonAccount.SignedIn : Installs.EpicOurs(g) && EpicAccount.SignedIn) manage.DropDownItems.Add("\uD83D\uDD27  Check its files and update", null, delegate { BeginInvoke((Action)(() => { Installs.Renew(g); status.Text = "Checking " + g.Name + "\u2019s files. Its cover shows how far it is."; })); });
    if (g.Store != "Emulators") about.DropDownItems.Add("\uD83D\uDDA5  Can my PC run it?", null, delegate { BeginInvoke((Action)(() => CanRunWindow.Open(this, g.Name, g.Store == "Steam" ? g.AppId : null, !g.NotInstalled, OpenSpace))); });

    // completion status
    var statusMenu = new ToolStripMenuItem("\u2714  Status");
    string curStatus = Settings.Completion.ContainsKey(g.Key) ? Settings.Completion[g.Key] : "";
    string[][] states = new[] { new[] { "", "Not played" }, new[] { "playing", "Playing" }, new[] { "beaten", "Beaten" }, new[] { "completed", "Completed" }, new[] { "abandoned", "Abandoned" } };
    foreach (var st in states) { var val = st[0]; var it = new ToolStripMenuItem(st[1]) { Checked = curStatus == val }; it.Click += delegate { if (val == "") Settings.Completion.Remove(g.Key); else Settings.Completion[g.Key] = val; Settings.Save(); BeginInvoke((Action)ShowGames); }; statusMenu.DropDownItems.Add(it); }
    StyleDrop(statusMenu); organize.DropDownItems.Add(statusMenu);

    // your star rating
    var rateMenu = new ToolStripMenuItem("\u2605  Rating");
    int curRate = Settings.Ratings.ContainsKey(g.Key) ? Settings.Ratings[g.Key] : 0;
    for (int r = 0; r <= 5; r++) { var val = r; var it = new ToolStripMenuItem(r == 0 ? "No rating" : new string('\u2605', r)) { Checked = curRate == r }; it.Click += delegate { if (val == 0) Settings.Ratings.Remove(g.Key); else Settings.Ratings[g.Key] = val; Settings.Save(); BeginInvoke((Action)ShowGames); }; rateMenu.DropDownItems.Add(it); }
    StyleDrop(rateMenu); organize.DropDownItems.Add(rateMenu);

    // collections
    var colMenu = new ToolStripMenuItem("\uD83D\uDCC1  Collections");
    colMenu.DropDownItems.Add("\u2026");
    colMenu.DropDownOpening += delegate {
      colMenu.DropDownItems.Clear();
      foreach (var name in Settings.Collections.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()) {
        var nm = name; var it = new ToolStripMenuItem(nm) { Checked = Settings.Collections[nm].Contains(g.Key) };
        it.Click += delegate { var set = Settings.Collections[nm]; if (set.Contains(g.Key)) set.Remove(g.Key); else set.Add(g.Key); Settings.Save(); BeginInvoke((Action)ShowGames); };
        colMenu.DropDownItems.Add(it);
      }
      if (Settings.Collections.Count > 0) colMenu.DropDownItems.Add(new ToolStripSeparator());
      colMenu.DropDownItems.Add("New collection\u2026", null, delegate { BeginInvoke((Action)(() => {
        var name = PromptName("New collection", "Name this collection:");
        if (string.IsNullOrEmpty(name)) return;
        if (!Settings.Collections.ContainsKey(name)) Settings.Collections[name] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Settings.Collections[name].Add(g.Key); Settings.Save(); status.Text = "Added " + g.Name + " to \u201C" + name + "\u201D"; ShowGames();
      })); });
      StyleDrop(colMenu);
    };
    StyleDrop(colMenu); organize.DropDownItems.Add(colMenu);

    if (!Program.Linux && !g.NotInstalled)
      manage.DropDownItems.Add((LaunchOpts.Has(g) ? "\u2699  Launch options (set)\u2026" : "\u2699  Launch options\u2026"), null, delegate { BeginInvoke((Action)(() => LaunchOptsWindow.Open(this, g))); });
    if (Settings.StreamerMode)
      manage.DropDownItems.Add(StreamSetups.Get(g).Any ? "\uD83D\uDCFA  Stream setup (set)\u2026" : "\uD83D\uDCFA  Stream setup\u2026", null, delegate { BeginInvoke((Action)(() => { if (StreamSetupWindow.Open(this, g)) status.Text = "Saved the stream setup of " + g.Name; })); });

    organize.DropDownItems.Add("\uD83D\uDE48  Hide game", null, delegate { BeginInvoke((Action)(() => { Settings.HiddenGames.Add(g.Key); Settings.Save(); status.Text = "Hid " + g.Name + "  \u2014  Tools \u25B8 Hidden games to bring it back"; ShowGames(); })); });

    // (per-game save backup lives in Tools ▸ Saves && shader cache, alongside auto-backup — one clear home)
    // keyboard/mouse mapping through AntiMicroX
    var map = new ToolStripMenuItem("\uD83C\uDFAE  Controller mapping (AntiMicroX)");
    map.DropDownItems.Add("\u2026");                       // filled in when opened, so nothing is checked for every game up front
    map.DropDownOpening += delegate {
      map.DropDownItems.Clear();
      var profile = AntiMicro.ProfileFor(g);
      if (!AntiMicro.Installed) map.DropDownItems.Add("Get AntiMicroX (free) to map your controller to keys\u2026", null, delegate { Program.Try(() => Program.Open(AntiMicro.Releases)); });
      else {
        if (profile != null) map.DropDownItems.Add(new ToolStripMenuItem("Profile: " + Path.GetFileName(profile)) { Enabled = false });
        map.DropDownItems.Add(profile == null ? "Choose a profile for this game\u2026" : "Choose a different profile\u2026", null, delegate {
          BeginInvoke((Action)(() => {
            using (var d = new OpenFileDialog { Title = "Choose an AntiMicroX profile for " + g.Name, Filter = "AntiMicroX profiles (*.amgp)|*.amgp|All files|*" }) {
              if (d.ShowDialog(this) != DialogResult.OK) return;
              Settings.Profiles[g.Key] = d.FileName; Settings.UseAntiMicro = true; Settings.Save();       // (choosing one turns the mapping on)
              status.Text = g.Name + " will use " + Path.GetFileName(d.FileName) + " whenever you start it from Netbeast";
            }
          }));
        });
        if (profile != null) map.DropDownItems.Add("Remove the profile", null, delegate { Settings.Profiles.Remove(g.Key); Settings.Save(); status.Text = g.Name + " no longer loads a controller profile"; });
        map.DropDownItems.Add("Open AntiMicroX to make or edit profiles", null, delegate { Program.Try(AntiMicro.OpenApp); });
      }
      foreach (ToolStripItem i in map.DropDownItems) { i.ForeColor = Color.White; i.BackColor = Theme.Panel; }
    };
    ((ToolStripDropDownMenu)map.DropDown).Renderer = new DarkMenu();
    map.DropDown.BackColor = Theme.Panel;
    manage.DropDownItems.Add(map);
    about.DropDownItems.Add("\u2139  Game info (IGDB)", null, delegate {
      BeginInvoke((Action)(() => { if (GameInfoWindow.Open(this, g)) { SettingsWindow.NextPage = "Games"; OpenSettings(); } }));
    });
    about.DropDownItems.Add("\u23F1  How long to beat\u2026", null, delegate {
      Program.Try(() => Program.Open("https://howlongtobeat.com/?q=" + Uri.EscapeDataString(g.Name)));   // opens HowLongToBeat's times for this game
    });
    about.DropDownItems.Add("\uD83D\uDCA1  Tips && cheats", null, delegate { BeginInvoke((Action)(() => CheatsWindow.Open(this, games, g))); });
    if (g.Store == "Steam")
      about.DropDownItems.Add("\uD83C\uDFC6  Achievements", null, delegate { BeginInvoke((Action)(() => AchievementsWindow.Open(this, g))); });
    if (g.Copies != null)
      manage.DropDownItems.Add("\uD83D\uDCBE  " + g.Copies.Count + " copies installed \u2014 show them\u2026", null, delegate { BeginInvoke((Action)(() => OpenStorage(2))); });
    if (g.Folder != null)
      manage.DropDownItems.Add("\uD83D\uDCC1  Open install folder", null, delegate { Program.Try(() => Program.Open(g.Folder)); });
    foreach (var x in AddOns.MenuFor(g)) { var a = x.Key; var i = x.Value; manage.DropDownItems.Add("\uD83E\uDDE9  " + i.Text, null, delegate { AddOns.Click(a, i, g); }); }
    m.Items.Add(new ToolStripSeparator());
    InOrder(organize, "Collections", "Status", "Rating", "Notes", "wishlist", "Hide"); InOrder(about, "Game info", "Achievements", "What\u2019s new", "How long", "Tips", "Can my PC"); InOrder(manage, "Launch options", "Controller mapping", "Open install", "Move", "Check its files", "Add-ons", "copies installed");
    foreach (var group in new[] { organize, about, manage }) if (group.DropDownItems.Count > 0) { StyleDrop(group); ((ToolStripDropDownMenu)group.DropDown).ShowImageMargin = false; m.Items.Add(group); }
    if (!g.NotInstalled) m.Items.Add(new ToolStripSeparator());
    if ((!Program.Linux || LinuxGames.Has(g)) && !g.NotInstalled && (g.Store == "Steam" || g.Folder != null || g.Store == "Added"))
      m.Items.Add("\uD83D\uDDD1  Uninstall\u2026", null, delegate { BeginInvoke((Action)(() => {
        if (Installs.Ours(g) || LinuxGames.Has(g)) { Uninstall(g); return; }
        if (MessageBox.Show(this, "Uninstall " + g.Name + "?\n\nThis runs the game's own uninstaller (or opens where you can remove it). Netbeast won't delete anything itself.", "Uninstall " + g.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes) Uninstall(g);
      })); });
    if (g.Store == "Added")
      m.Items.Add("\u2716  Remove from Netbeast", null, delegate {
        BeginInvoke((Action)(() => {
          Settings.Added.RemoveAll(a => a.Equals(g.Target, StringComparison.OrdinalIgnoreCase));
          Settings.Save(); games.Remove(g); ShowGames();
        }));
      });
    if (m.Items[m.Items.Count - 1] is ToolStripSeparator) m.Items.RemoveAt(m.Items.Count - 1);
  }

  // the game's own arguments plus any custom extra arguments the user set (when no alternate program is configured)
  static string ArgsFor(Game g) {
    var lo = LaunchOpts.Get(g);
    var extra = lo != null && string.IsNullOrEmpty(lo.Exe) ? (lo.Args ?? "").Trim() : "";
    var baseArgs = g.Args ?? "";
    return string.IsNullOrEmpty(extra) ? baseArgs : (baseArgs + " " + extra).Trim();
  }

  // A click on a cover: plays the game, or stops it when it's on its way or open. (A double-click must not start it and stop it again.)
  DateTime playedAt = DateTime.MinValue;
  void PlayOrStop(Game g) { PlayOrStop(g, false); }
  void PlayOrStop(Game g, bool sure) {
    if (!PlayTracker.On(g)) { Play(g); playedAt = DateTime.UtcNow; return; }
    if (!sure && (DateTime.UtcNow - playedAt).TotalMilliseconds < 1200) return;
    hoverWait.Stop(); HoverCard.HideNow();
    if (PlayTracker.Starting(g) && StopLaunch(g)) return;
    if (MessageBox.Show(this, "Close " + g.Name + "?\n\nAnything you haven't saved in the game will be lost.", "Close game", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes) CloseGame(g, false);
  }
  // Never mind: the game that's being started. Closed again if it still shows up. False when it's already open.
  public bool StopLaunch(Game g) {
    if (!PlayTracker.Cancel(g)) return false;
    Sfx.Select(); status.Text = "Stopped " + g.Name + ".";
    LaunchStop.Watch(g, closed => { if (closed) Program.Try(() => BeginInvoke((Action)(() => { if (!PlayTracker.On(g)) status.Text = g.Name + " opened anyway, so Netbeast closed it."; }))); });
    return true;
  }
  public void PlayNow(Game g) { if (!PlayTracker.On(g)) Play(g); }
  // Steam checks the game's files with its window out of the way; Netbeast says when it's done
  public void CheckFiles(Game g) {
    status.Text = "Steam is checking " + g.Name + "'s files\u2026";
    FileCheck.Start(g, (launch, w) => BeginInvoke((Action)(() => {
      LaunchNotice.Sync(launch, w, this); if (w.What != LaunchWait.Kind.Checked) return;
      status.Text = g.Name + ": " + w.Text; if (LaunchNotice.Hidden(this)) Program.Try(() => tray.ShowBalloonTip(8000, g.Name, w.Head + ". " + w.Text, ToolTipIcon.Info));      // you're in a game: Windows keeps it for later
    })));
  }
  // Asks Steam to start a game (again). Any thread.
  public static void AskSteam(Game g) { if (g.Target == null) return; if (g.Target.Contains("://")) Program.Open(g.Target); else Process.Start(new ProcessStartInfo(g.Target, ArgsFor(g)) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(g.Target) }); }

  // Owned but not installed: its launcher's own install window. Once it's downloading, that window goes out of the way
  void AskLauncher(Game g) {
    Sfx.Select(); var by = g.Store == "Steam" ? "Steam" : g.Store == "Epic" ? "Epic Games" : g.Store == "EA" ? "the EA app" : g.Store == "Amazon" ? "Amazon Games" : "Ubisoft Connect";
    if (!Program.Linux && StoreIcons.LauncherExe(g.Store) == null) { status.Text = g.Name + " installs with " + by + ", which isn\u2019t on this PC."; return; }
    LauncherCloser.LetItShow(15); InstallWatch.Begin(g); var link = g.Store == "Steam" ? "steam://install/" + g.AppId : g.Target; Program.Try(() => Program.Open(link)); status.Text = g.Target == "uplay://" ? "Opening Ubisoft Connect: install " + g.Name + " from your games there" : "Asking " + by + " to install " + g.Name + "\u2026";
  }
  // Once a second while something installs
  void InstallChanged(Install j) {
    if (IsDisposed) return; bool done = j.Now == Install.State.Done;
    foreach (var c in grid.Controls) { var t = c as GameTile; if (t != null && t.Game.Key == j.Game.Key) t.Invalidate(); }
    if (j.Now == Install.State.Failed) status.Text = j.Game.Name + ": " + j.Note; if (!done || j.Dropped) { if (done) { status.Text = (j.Move ? "Cancelled moving " : "Cancelled installing ") + j.Game.Name + "."; Rescan(true); } return; }
    if (j.Percent != 100) { Rescan(true); return; } var what = j.Game.Name + (j.Move ? " is moved" : j.Update ? " is up to date" : " is installed"); status.Text = what + "."; if (!Visible || WindowState == FormWindowState.Minimized || LaunchNotice.Hidden(this)) Program.Try(() => tray.ShowBalloonTip(6000, what, "You can play it from Netbeast.", ToolTipIcon.Info)); Rescan(true);
  }

  void Play(Game g) {
    hoverWait.Stop(); HoverCard.HideNow();
    var coming = Installs.For(g); if (coming != null && !Installs.Untouched(coming)) { Sfx.Select(); if (InstallWindow.Open(this, g)) AskLauncher(g); return; }                          // on its way: how far it is
    if (g.NotInstalled && (!Program.Linux || g.Store == "Epic") && ((g.Store == "Epic" && EpicAccount.SignedIn && !string.IsNullOrEmpty(g.EpicNs)) || (g.Store == "Amazon" && AmazonAccount.SignedIn) || (g.Store == "Steam" && Library.SteamRoot != null && StoreIcons.LauncherExe("Steam") != null))) {      // from Netbeast itself
      Sfx.Select(); if (InstallWindow.Open(this, g)) AskLauncher(g); return;
    }
    if (g.NotInstalled && g.Store != "GOG") { AskLauncher(g); return; }
    if (g.NotInstalled) {    // owned on GOG but not installed here: download and install it right inside Netbeast (DRM-free, no Galaxy)
      Sfx.Select();
      if (GogAccount.SignedIn) {
        if (GogInstallWindow.Open(this, g)) { status.Text = g.Name + " installed."; Rescan(true); }
        return;
      }
      Program.Try(() => Program.Open(g.Target));     // not signed in: fall back to the GOG page
      status.Text = "Opening " + g.Name + " on GOG\u2026";
      return;
    }
    Sfx.Launch();
    using (var a = new LaunchAnimation(g)) a.ShowDialog(this);
    // custom launch: run an alternate program (mod loader / config tool / different exe) in place of the game
    var lo = LaunchOpts.Get(g);
    if (!Program.Linux && lo != null && !string.IsNullOrEmpty(lo.Exe) && File.Exists(lo.Exe)) {
      try {
        var wd = !string.IsNullOrEmpty(lo.Dir) && Directory.Exists(lo.Dir) ? lo.Dir : Path.GetDirectoryName(lo.Exe);
        Process.Start(new ProcessStartInfo(lo.Exe, lo.Args ?? "") { UseShellExecute = true, WorkingDirectory = wd ?? "" });
        status.Text = "Started " + g.Name + " (custom)"; PlayTracker.Begin(g); return;
      } catch (Exception x) { status.Text = "Couldn't run the custom program: " + x.Message; return; }
    }
    if (LinuxGames.Has(g)) {      // installed by Netbeast on Linux: through Proton or Wine
      status.Text = "Starting " + g.Name + "\u2026 (the first time takes longer)"; PlayTracker.Begin(g); var more = lo != null && string.IsNullOrEmpty(lo.Exe) ? lo.Args ?? "" : "";
      ThreadPool.QueueUserWorkItem(delegate { string bad = null; try { LinuxGames.Start(g, more); } catch (Exception x) { bad = x.Message; } ui.Post(delegate { if (IsDisposed) return; if (bad == null) { status.Text = "Started " + g.Name; return; } PlayTracker.Cancel(g); status.Text = g.Name + " didn\u2019t start."; MessageBox.Show(this, bad, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); }, null); }); return;
    }
    if (EpicLaunch.CanTry(g)) { PlayEpic(g); return; }
    if (g.Store == "GOG" && g.DirectExe != null && File.Exists(g.DirectExe) && StoreSaves.On(g)) { SavesFirst(g, () => { if (!PlayDirect(g)) PlayByLauncher(g); }); return; }
    if (PlayDirect(g)) return;
    PlayByLauncher(g);
  }
  // Its save from the store's cloud first, when that's turned on
  readonly HashSet<string> fetching = new HashSet<string>();
  bool SavesReady(Game g) {      // (in the background)
    return StoreSaves.Before(g, (x, here, cloud) => { var p = StoreSaves.Pick.Cancel; ui.Send(delegate { if (!IsDisposed) p = StoreSaveAsk.Ask(this, x, here, cloud); }, null); return p; });
  }
  void SavesFirst(Game g, Action go) {
    if (!fetching.Add(g.Key)) return;                                   // pressed Play again while it's busy
    ThreadPool.QueueUserWorkItem(delegate {
      bool ok = true; try { ok = SavesReady(g); } catch { }
      ui.Post(delegate { fetching.Remove(g.Key); if (IsDisposed) return; if (ok) go(); else status.Text = g.Name + " wasn\u2019t started."; }, null);
    });
  }
  void PlayByLauncher(Game g) {
    if (g.Store == "Steam" && LauncherCloser.ViaUbisoft(g) && !LauncherCloser.IsOpen("Ubisoft")) {      // one of Ubisoft's: Ubisoft Connect first, then Steam
      status.Text = "Opening Ubisoft Connect for " + g.Name + "\u2026"; PlayTracker.Begin(g);
      ThreadPool.QueueUserWorkItem(delegate {
        string problem = null; if (!LauncherCloser.UbisoftFirst(g, () => PlayTracker.On(g))) return;
        try { AskSteam(g); LauncherCloser.Watch(g); LauncherCloser.Minimize(g); } catch (Exception x) { problem = x.Message; }
        ui.Post(delegate { if (problem == null) status.Text = "Started " + g.Name; else { PlayTracker.Cancel(g); MessageBox.Show(this, problem, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); } }, null);
      });
      return;
    }
    try {
      var dir = File.Exists(g.Target) ? Path.GetDirectoryName(g.Target) : null;
      if (Program.Linux) {
        if (g.Target.Contains("://")) Program.Open(g.Target);                       // steam:// and heroic:// links
        else if (g.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))         // Windows game added by hand
          Process.Start(new ProcessStartInfo("wine", "\"" + g.Target + "\" " + ArgsFor(g)) { UseShellExecute = false, WorkingDirectory = dir ?? "" });
        else Process.Start(new ProcessStartInfo(g.Target, ArgsFor(g)) { UseShellExecute = false, WorkingDirectory = dir ?? "" });
      } else {
        var p = new ProcessStartInfo(g.Target, ArgsFor(g)) { UseShellExecute = true };
        if (dir != null) p.WorkingDirectory = dir;
        Process.Start(p);
      }
      status.Text = "Started " + g.Name;
      PlayTracker.Begin(g);
      LauncherCloser.Watch(g); LauncherCloser.WatchUbisoft(g);
      LauncherCloser.Minimize(g);
    } catch (Exception x) {
      MessageBox.Show(this, x.Message, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
  }

  void OpenStorage(int page) {
    bool removed; var chosen = StorageWindow.Open(this, games, Uninstall, page, out removed); if (removed) Rescan();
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
  const string PadHint = "\uD83C\uDFAE  A Play   \u00B7   X Options   \u00B7   LB / RB Stores   \u00B7   Y Search   \u00B7   B Back   \u00B7   Start Settings   \u00B7   View Couch mode";

  void PollPad() {
    // only while a Netbeast window is in front: nothing to do (and no reason to keep the CPU busy) while you play
    // checks 60 times a second only while a controller is connected and Netbeast is in front; otherwise a few times a second
    if (Form.ActiveForm == null || WindowState == FormWindowState.Minimized || !Settings.Controller) { padBefore = Pad.None; if (padTimer.Interval != 250) padTimer.Interval = 250; return; }
    var now = Gamepad.Read();
    int want = Gamepad.Connected ? 16 : 100;
    if (padTimer.Interval != want) padTimer.Interval = want;
    var pressed = now & ~padBefore;
    var dirs = now & Pad.Directions;
    if ((pressed & Pad.Directions) != 0) padRepeat = Environment.TickCount + 350;
    else if (dirs != 0 && Environment.TickCount - padRepeat >= 0) { pressed |= dirs; padRepeat = Environment.TickCount + 110; }
    padBefore = now;
    if (pressed == Pad.None) return;

    var active = Form.ActiveForm;
    if (active == null) return;                       // another app (or a game) is in front: leave it alone
    if ((pressed & Pad.Directions) != 0) Sfx.Hover();
    if ((pressed & (Pad.A | Pad.X | Pad.Start | Pad.LB | Pad.RB)) != 0) Sfx.Select();
    if ((pressed & Pad.B) != 0) Sfx.Back();

    if (padMenu != null && padMenu.Visible) {          // a game's options menu is open
      if ((pressed & Pad.Up) != 0) SendKeys.SendWait("{UP}");
      if ((pressed & Pad.Down) != 0) SendKeys.SendWait("{DOWN}");
      if ((pressed & Pad.A) != 0) SendKeys.SendWait("{ENTER}");
      if ((pressed & Pad.Right) != 0) SendKeys.SendWait("{RIGHT}");      // into a group, and out again
      if ((pressed & Pad.Left) != 0) SendKeys.SendWait("{LEFT}");
      if ((pressed & Pad.B) != 0) SendKeys.SendWait("{ESC}");
      return;
    }
    if (active == CouchWindow.Now) { CouchWindow.Now.Press(pressed); return; }
    if (active != this) {                              // Settings and other Netbeast windows
      if ((pressed & Pad.Up) != 0) SendKeys.SendWait("+{TAB}");
      if ((pressed & Pad.Down) != 0) SendKeys.SendWait("{TAB}");
      if ((pressed & Pad.Left) != 0) SendKeys.SendWait("{LEFT}");
      if ((pressed & Pad.Right) != 0) SendKeys.SendWait("{RIGHT}");
      if ((pressed & Pad.A) != 0) SendKeys.SendWait(" ");
      if ((pressed & Pad.B) != 0) SendKeys.SendWait("{ESC}");
      return;
    }

    if (Docking.Any) { if ((pressed & Pad.B) != 0) Docking.Hide(); return; }     // Discord or Steam chat is over the games: only "back"
    if (!padUsed) {
      padUsed = true;
      if (search.Focused) ActiveControl = null;       // the search box has the keyboard when Netbeast opens
      if (selected < 0 && grid.Controls.Count > 0) Select(0);
      if (!scanning) summaryBar.Text = PadHint;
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
    if ((pressed & Pad.A) != 0 && tile != null) PlayOrStop(tile.Game);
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
    if ((pressed & Pad.Back) != 0) BeginInvoke((Action)OpenCouch);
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
    if (g.MinutesPlayed > 0) tip += "\nTime played" + (g.SteamMinutes > 0 ? "" : " from Netbeast") + ": " + PlayHistory.Duration(g.MinutesPlayed);
    if (g.Copies != null) tip += "\nInstalled " + g.Copies.Count + " times: " + string.Join(", ", g.Copies.Select(c => (c.Store == "Emulators" ? c.Platform : c.Store) + (c.Drive != null ? " (" + Storage.Short(c.Drive) + ")" : "")).ToArray());
    if (g.NoLauncher) tip += "\n\u2605 Likely runs without its launcher";
    return tip;
  }

  // launched, but its launcher is updating it (or it's slow to open): say so
  void WaitChanged() {
    if (IsDisposed) return;
    var w = PlayTracker.Wait;
    LaunchNotice.Sync(PlayTracker.Session, w, this);
    if (w != null && w.What == LaunchWait.Kind.GaveUp) status.Text = w.Game.Name + " hasn't opened. " + w.Text;
    if (w != null && w.What == LaunchWait.Kind.Quit) status.Text = w.Game.Name + " closed by itself. " + w.Text;
    var g = PlayTracker.Current; if (g == null) return;
    nowPlaying.Invalidate();
    var tip = Program.AppName + " \u2014 " + (w != null && w.Busy ? w.Word.ToLowerInvariant() + ": " + w.Game.Name : (PlayTracker.Detected ? "playing " : "starting ") + g.Name);
    tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "..." : tip;
    foreach (var c in grid.Controls.Cast<Control>().Concat(recentFlow != null ? recentFlow.Controls.Cast<Control>() : new Control[0])) { var t = c as GameTile; if (t == null || t.Game == g || t.Game == PlayTracker.Pending || (w != null && t.Game == w.Game)) c.Invalidate(); }
  }

  Game heroSkips;
  void PlayChanged() {
    if (IsDisposed) return;
    var g = PlayTracker.Current;
    nowPlaying.Refresh2();
    Text = Program.AppName + " " + Program.Version + (g != null ? "  \u2014  Playing " + g.Name : "");
    var tip = g != null ? Program.AppName + " \u2014 playing " + g.Name : Program.AppName;
    tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "..." : tip;
    foreach (Control c in grid.Controls) { c.Invalidate(); var t = c as GameTile; if (t != null && (!Settings.HoverCard || Settings.Minimal)) tips.SetToolTip(t, TipFor(t.Game)); }
    if (heroSkips != PlayTracker.Current && recentFlow != null) FillRecent();
    if (recentFlow != null) foreach (Control c in recentFlow.Controls) c.Invalidate();   // the "Jump back in" strip shows the same badge
  }

  // Starts an Epic game straight from its program file; falls back to the Epic launcher if that's not possible
  // Starts the game's own program when Netbeast knows it (GOG games from Heroic, starred Steam games)
  bool PlayDirect(Game g) {
    if (Program.Linux || g.DirectExe == null || !File.Exists(g.DirectExe)) return false;
    if (g.Store == "Steam" && !Settings.SteamDirect) return false;
    try {
      var lo = LaunchOpts.Get(g);
      var da = (g.DirectArgs ?? "");
      if (lo != null && string.IsNullOrEmpty(lo.Exe) && !string.IsNullOrEmpty(lo.Args)) da = (da + " " + lo.Args).Trim();   // custom extra arguments
      var p = new ProcessStartInfo(g.DirectExe, da) { UseShellExecute = false,
        WorkingDirectory = g.DirectDir != null && Directory.Exists(g.DirectDir) ? g.DirectDir : Path.GetDirectoryName(g.DirectExe) };
      if (g.Store == "Amazon") AmazonGames.Around(p, g);
      if (g.Store == "Steam") p.EnvironmentVariables["SteamAppId"] = g.AppId;   // lets a game that does look for Steam find its own entry
      Process.Start(p);
    } catch { return false; }                                                     // fall back to the launcher
    status.Text = "Started " + g.Name + (g.Store == "Steam" ? " without Steam" : g.Target != null && g.Target.StartsWith("heroic://") ? " without a launcher" : "");
    PlayTracker.Begin(g); StoreSaves.Started(g);
    return true;
  }

  void PlayEpic(Game g) {
    if (StoreSaves.On(g)) SavesFirst(g, () => StartEpic(g)); else StartEpic(g);
  }
  void StartEpic(Game g) {
    status.Text = "Starting " + g.Name + " without the Epic launcher\u2026";
    ThreadPool.QueueUserWorkItem(delegate {
      string reason = null; ProcessStartInfo start = null; LauncherCloser.UbisoftFirst(g, () => true);      // (one of Ubisoft's games: Ubisoft Connect goes first)
      try { start = EpicLaunch.Prepare(g, out reason); } catch (Exception x) { reason = x.Message; }
      ui.Post(delegate {
        if (start != null) {
          try {
            Process.Start(start);
            status.Text = "Started " + g.Name + " without the Epic launcher";
            PlayTracker.Begin(g); StoreSaves.Started(g);
            return;
          } catch (Exception x) { reason = x.Message; }
        }
        try {
          // Epic has no record of this game, so it opens its install window: nothing is starting, and that window has to stay up
          if (!g.Target.StartsWith("heroic://") && string.IsNullOrEmpty(g.EpicFile) && !g.AppId.Equals("Fortnite", StringComparison.OrdinalIgnoreCase)) {
            LauncherCloser.LetItShow(15); Process.Start(new ProcessStartInfo(g.Target) { UseShellExecute = true });
            status.Text = "Epic doesn\u2019t know " + g.Name + " is on this PC. To keep its files, choose " + (Path.GetDirectoryName((g.Folder ?? "").TrimEnd('\\')) ?? "its folder") + " as the place to install." + (reason != null ? " (" + reason + ")" : ""); return;
          }
          Process.Start(new ProcessStartInfo(g.Target) { UseShellExecute = true });
          status.Text = "Started " + g.Name + (g.Target.StartsWith("heroic://") ? " through Heroic" : " with the Epic launcher") + (reason != null ? " \u2014 " + reason : "");
          PlayTracker.Begin(g);
          LauncherCloser.Watch(g);
          LauncherCloser.Minimize(g);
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
  internal void ShowSampleStarting(Game g) { PlayTracker.Current = g; PlayTracker.Started = DateTime.Now.AddSeconds(-6); PlayTracker.Detected = false; PlayChanged(); }
  internal void ShowSample(List<Game> list) { sampleMode = true; scanRound++; statsTimer.Stop(); games = list; scanning = false; ShowGames(); }
}

// "> Game   60 FPS": a long name is cut short, the number always fits
class FpsLine : Control {
  string game = "", value = "";
  public FpsLine() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); }
  public void Say(string g, string v) { if (g == game && v == value) { Invalidate(); return; } game = g; value = v; Text = g + " " + v; Invalidate(); }
  protected override void OnPaint(PaintEventArgs e) {
    e.Graphics.Clear(Parent != null ? Parent.BackColor : BackColor); const TextFormatFlags f = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
    int w = TextRenderer.MeasureText(e.Graphics, value, Font, Size.Empty, f).Width, left = 20, room = Width - left - 8 - w - 10; if (room < 0) room = 0;
    var name = "\u25B6 " + game; int n = Math.Min(room, TextRenderer.MeasureText(e.Graphics, name, Font, Size.Empty, f).Width);
    TextRenderer.DrawText(e.Graphics, name, Font, new Rectangle(left, 0, n, Height), ForeColor, f | TextFormatFlags.EndEllipsis); TextRenderer.DrawText(e.Graphics, value, Font, new Rectangle(left + n + 10, 0, w + 4, Height), ForeColor, f);
  }
}

class GameGrid : FlowLayoutPanel {
  public GameGrid() {
    Dock = DockStyle.Fill; Padding = new Padding(13, 4, 13, 10); DoubleBuffered = true;
    HorizontalScroll.Maximum = 0; HorizontalScroll.Visible = false; HorizontalScroll.Enabled = false; AutoScroll = true;      // up and down only
    Resize += delegate { FitRows(); if (flakes != null) { int w = Math.Max(1, ClientSize.Width); for (int i = 0; i < flakes.Length; i++) if (flakes[i].X > w) flakes[i].X = (float)snowRnd.NextDouble() * w; } };   // keep snow within a resized grid
    ControlAdded += (o, e) => { var t = e.Control as GameTile; if (t != null) { if (t.Row) t.Width = RowWidth; else t.Size = CoverSize; } };
    snowTimer = new System.Windows.Forms.Timer { Interval = 40 };     // snow or fireworks behind the covers, in their season
    snowTimer.Tick += delegate {
      int show = Season(); if (show != shown) { shown = show; foreach (Control c in Controls) { var t = c as GameTile; if (t != null) t.SparkFrame(null); } Invalidate(); }      // (the last of the snow goes when its days are over)
      bool falling = show != 0 && Showing();                            // rests while nobody can see it (tray, minimized, a game over it) and outside the holidays
      // moved by the clock, so it falls evenly however busy the PC is; drawn a little less often beside a running game
      int want = !falling ? 500 : PlayTracker.Current != null ? 46 : 31; if (snowTimer.Interval != want) snowTimer.Interval = want;
      double now = snowClock.Elapsed.TotalSeconds, gone = snowAt > 0 ? Math.Min(0.15, now - snowAt) : 0.04; snowAt = falling ? now : 0;
      if (!falling) return;
      if (show == 1) Step((float)(gone / 0.04 * SnowSpeed));
      else {
        if (fireworks == null || fireworks.July != (show == 3)) { if (fireworks != null) fireworks.Dispose(); fireworks = new Fireworks(show == 3); }
        fireworks.Step((float)gone, ClientSize.Width, ClientSize.Height, NewYearJustBegan);
        foreach (Control c in Controls) { var t = c as GameTile; if (t != null && t.Visible && t.Bottom > 0 && t.Top < ClientSize.Height) t.SparkFrame(fireworks); }
      }
      Invalidate();
    };
    snowTimer.Start();
    Disposed += delegate { snowTimer.Dispose(); if (fireworks != null) fireworks.Dispose(); };
  }

  // ---------- holiday snow and New Year's fireworks ----------
  public bool Covered;                                                  // Discord or Steam chat is over the games
  bool Showing() {
    if (Covered || CouchWindow.IsOpen || PlayTracker.Resting) return false;
    var f = Visible ? FindForm() : null;
    return f != null && f.Visible && f.WindowState != FormWindowState.Minimized && (PlayTracker.Current == null || !GameOver(f));
  }
  // the game fills the screen Netbeast is on (looked at once a second)
  bool gameOver; int gameOverAt = Environment.TickCount - 2000;
  bool GameOver(Form f) {
    if (Environment.TickCount - gameOverAt > 1000) { gameOverAt = Environment.TickCount; gameOver = LaunchNotice.Hidden(f); }
    return gameOver;
  }
  const double SnowSpeed = 1.8; readonly Stopwatch snowClock = Stopwatch.StartNew(); double snowAt;
  struct Flake { public float X, Y, R, Speed, Drift, Phase; }
  Flake[] flakes;
  readonly System.Windows.Forms.Timer snowTimer;
  static readonly Random snowRnd = new Random();
  Fireworks fireworks; int shown;
  // 1: snow, December 20th to Christmas Day. 2: fireworks, New Year's Eve and New Year's Day. 3: fireworks in red, white and blue, the 4th of July. 0: none. Only while holiday themes are on.
  static int Season() {
    var test = Environment.GetEnvironmentVariable("NB_SNOW"); if (test == "1") return 1; if (test == "2") return 2; if (test == "3") return 3;
    return Settings.HolidayThemes ? SeasonOn(DateTime.Today) : 0;
  }
  internal static int SeasonOn(DateTime d) { return d.Month == 12 && d.Day >= 20 && d.Day <= 25 ? 1 : (d.Month == 12 && d.Day == 31) || (d.Month == 1 && d.Day == 1) ? 2 : d.Month == 7 && d.Day == 4 ? 3 : 0; }
  static bool NewYearJustBegan { get { var n = DateTime.Now; return n.Month == 1 && n.Day == 1 && n.Hour == 0 && n.Minute < 3; } }      // midnight: a lot more of them
  Flake NewFlake(bool anywhere) {
    int w = Math.Max(1, ClientSize.Width), ht = Math.Max(1, ClientSize.Height);
    return new Flake { X = (float)snowRnd.NextDouble() * w, Y = anywhere ? (float)snowRnd.NextDouble() * ht : -6,
      R = 1.5f + (float)snowRnd.NextDouble() * 2.6f, Speed = 1.6f + (float)snowRnd.NextDouble() * 3.0f,
      Drift = ((float)snowRnd.NextDouble() - 0.5f) * 0.6f, Phase = (float)snowRnd.NextDouble() * 6.28f };
  }
  void Step(float by) {
    if (ClientSize.Width < 60 || ClientSize.Height < 60) return;   // wait until the grid is laid out, so flakes spread across the real width
    if (flakes == null) { flakes = new Flake[320]; for (int i = 0; i < flakes.Length; i++) flakes[i] = NewFlake(true); }
    int ht = ClientSize.Height;
    for (int i = 0; i < flakes.Length; i++) {
      flakes[i].Y += flakes[i].Speed * by; flakes[i].Phase += 0.05f * by;
      flakes[i].X += (flakes[i].Drift + (float)Math.Sin(flakes[i].Phase) * 0.4f) * by;
      if (flakes[i].Y > ht + 6) flakes[i] = NewFlake(false);
    }
  }
  protected override void OnPaintBackground(PaintEventArgs e) {
    base.OnPaintBackground(e);
    int show = Season(); var g = e.Graphics;
    if (show >= 2 && fireworks != null) { fireworks.Draw(g, e.ClipRectangle); return; }
    if (show != 1 || flakes == null) return;
    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    using (var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
      foreach (var f in flakes) g.FillEllipse(b, f.X - f.R, f.Y - f.R, f.R * 2, f.R * 2);
  }
  // list rows stretch across the whole width (leaving room for the scroll bar)
  int RowWidth { get { return Math.Max(300, Width - Padding.Horizontal - 18 - SystemInformation.VerticalScrollBarWidth); } }
  // covers grow or shrink a little so a row of them always fills the width
  Size CoverSize { get {
    const int gap = 18; int room = Math.Max(Library.CoverW + gap, Width - Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 2);
    int n = Math.Max(1, (int)Math.Round(room / (double)(Library.CoverW + gap))); int w = Math.Min(Library.CoverW + 60, room / n - gap); return new Size(w, w * Library.CoverH / Library.CoverW);
  } }
  public void FitRows() {
    int w = RowWidth; var cover = CoverSize;
    SuspendLayout();
    foreach (Control c in Controls) { var t = c as GameTile; if (t == null) continue; if (t.Row) { if (t.Width != w) t.Width = w; } else if (t.Size != cover) t.Size = cover; }
    ResumeLayout();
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
    Size = new Size(200, 66); DoubleBuffered = true;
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
      var badge = new RectangleF(-2, 1, 40, 40);
      if (!AppLogo.Draw(g, badge)) {
        using (var p = Theme.Round(badge, 9)) using (var b = new LinearGradientBrush(badge, Theme.Accent, Color.FromArgb(160, 80, 255), 45f)) g.FillPath(b, p);
        using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
          g.DrawString("N", Theme.Font(17, FontStyle.Bold), Brushes.White, new RectangleF(badge.X, badge.Y + 1, badge.Width, badge.Height), mid);
      }
      var tf = Theme.Font(10.5f, FontStyle.Bold);
      g.DrawString("NETBEAST GAMING", tf, Brushes.White, 44, 0);
      g.DrawString("LAUNCHER", tf, Brushes.White, 44, 15);
      using (var dim = new SolidBrush(Theme.Dim)) g.DrawString("Version " + Program.Version, Theme.Font(8.5f), dim, 46, 32);
      shown = Now();
      using (var b = new SolidBrush(Color.FromArgb(205, 212, 228))) g.DrawString(shown, Theme.Font(8.5f, FontStyle.Bold), b, 1, 47);
    } catch { }
  }
}

class DarkMenu : ToolStripProfessionalRenderer {
  public DarkMenu() : base(new DarkColors()) { }
  protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = Color.White; base.OnRenderItemText(e); }
  protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Color.Gainsboro; base.OnRenderArrow(e); }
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

// "A new version is available" pop-up
class UpdatePopup : Form {
  UpdatePopup(string version) {
    Text = "Netbeast update"; ClientSize = new Size(440, 196); FormBorderStyle = FormBorderStyle.FixedDialog;
    StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10);
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
    Native.BlackTitleBar(this);
    Controls.Add(new Label { Text = "\u2B06", Location = new Point(24, 22), Size = new Size(44, 44), TextAlign = ContentAlignment.MiddleCenter,
      BackColor = Color.FromArgb(46, 160, 90), Font = Theme.Font(18, FontStyle.Bold) });
    Controls.Add(new Label { Text = "Netbeast " + version + " is available", UseMnemonic = false, Location = new Point(84, 22), AutoSize = true, Font = Theme.Font(14, FontStyle.Bold) });
    Controls.Add(new Label { Text = "You have version " + Program.Version + ". Update now? It downloads in the background and Netbeast restarts on its own when it's done.",
      UseMnemonic = false, Location = new Point(84, 56), Size = new Size(332, 60), ForeColor = Color.Gainsboro });
    var now = Theme.FlatButton("Update now", 130, 38);
    now.TextAlign = ContentAlignment.MiddleCenter; now.Padding = Padding.Empty; now.Font = Theme.Font(10, FontStyle.Bold);
    now.BackColor = Color.FromArgb(46, 160, 90); now.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 190, 110);
    now.Location = new Point(440 - 24 - 130 - 10 - 100, 134); now.DialogResult = DialogResult.OK;
    var later = Theme.FlatButton("Later", 100, 38);
    later.TextAlign = ContentAlignment.MiddleCenter; later.Padding = Padding.Empty; later.BackColor = Theme.PanelHi;
    later.Location = new Point(440 - 24 - 100, 134); later.DialogResult = DialogResult.Cancel;
    Controls.Add(now); Controls.Add(later);
    AcceptButton = now; CancelButton = later;
  }

  public static bool Ask(IWin32Window owner, string version) {
    using (var f = new UpdatePopup(version)) return f.ShowDialog(owner) == DialogResult.OK;
  }
}
