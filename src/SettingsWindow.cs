// Netbeast - settings page
using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

// "Start with Windows" is a value in the current user's Run key
static class Startup {
  const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
  static string Command() { return "\"" + Updater.ExePath + "\" /tray"; }
  // Linux: a launcher file in ~/.config/autostart
  static string AutostartFile { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", "netbeast.desktop"); } }

  public static bool IsOn() {
    if (Program.Linux) return System.IO.File.Exists(AutostartFile);
    try { using (var run = Registry.CurrentUser.OpenSubKey(RunKey)) return run != null && run.GetValue("Netbeast") != null; } catch { return false; }
  }
  public static void Set(bool on) {
    if (Program.Linux) {
      Program.Try(() => {
        if (!on) { System.IO.File.Delete(AutostartFile); return; }
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AutostartFile));
        System.IO.File.WriteAllText(AutostartFile, "[Desktop Entry]\nType=Application\nName=Netbeast\nExec=mono \"" + Updater.ExePath + "\" /tray\nIcon=netbeast\nX-GNOME-Autostart-enabled=true\n");
      });
      return;
    }
    Program.Try(() => {
      using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) {
        if (on) run.SetValue("Netbeast", Command()); else run.DeleteValue("Netbeast", false);
      }
    });
  }
  // Keep the saved path current if the program was moved
  public static void RefreshPath() { if (IsOn()) Set(true); }
}

class SettingsWindow : Form {
  readonly Label city = new Label { AutoSize = true, ForeColor = Color.White, Font = Theme.Font(11, FontStyle.Bold) };
  readonly Action cityChanged, newsChanged, displayChanged;
  bool launchersChanged;

  SettingsWindow(Action onCityChanged, Action onNewsChanged = null, Action onDisplayChanged = null) {
    cityChanged = onCityChanged; newsChanged = onNewsChanged; displayChanged = onDisplayChanged;
    Text = "Netbeast settings"; ClientSize = new Size(548, 760); FormBorderStyle = FormBorderStyle.FixedDialog;
    StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10);
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
    Native.BlackTitleBar(this);

    var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(24, 20, 24, 10), AutoScroll = true };
    flow.Controls.Add(new Label { Text = "Settings", AutoSize = true, Font = Theme.Font(20, FontStyle.Bold), Margin = new Padding(0, 0, 0, 14) });

    // Theme
    var theme = Section("\uD83C\uDFA8  Theme", 100);
    theme.Controls.Add(Note("Current theme", 16, 42));
    theme.Controls.Add(new Label { Text = Settings.Theme + (Settings.Accent != "" ? " with a custom accent" : ""), AutoSize = true, Location = new Point(16, 62), ForeColor = Color.White, Font = Theme.Font(11, FontStyle.Bold) });
    var themes = Theme.FlatButton("Open theme manager\u2026", 168, 36);
    themes.TextAlign = ContentAlignment.MiddleCenter; themes.Padding = Padding.Empty; themes.BackColor = Theme.Accent; themes.Location = new Point(292, 46);
    themes.Click += delegate { if (ThemeWindow.Open(this)) Program.Restart(); };
    theme.Controls.Add(themes);
    flow.Controls.Add(theme);

    // Weather
    var weather = Section("\u2600  Weather", 112);
    weather.Controls.Add(Note("Location", 16, 44));
    city.Location = new Point(16, 66);
    ShowCity();
    var change = Theme.FlatButton("Change location\u2026", 168, 36);
    change.TextAlign = ContentAlignment.MiddleCenter; change.Padding = Padding.Empty;
    change.BackColor = Theme.Accent; change.Location = new Point(292, 50);
    change.Click += delegate {
      var pick = CityPicker.Pick(this);
      if (pick == null) return;
      Settings.City = pick; Settings.Save();
      ShowCity();
      if (cityChanged != null) cityChanged();
    };
    weather.Controls.Add(city); weather.Controls.Add(change);
    flow.Controls.Add(weather);

    // Launchers
    var launchers = Section("\uD83C\uDFAE  Launchers", 112);
    var autoClose = Check("Close launchers after playing", Settings.AutoClose && !Program.Linux, 44);
    autoClose.Enabled = !Program.Linux;
    autoClose.CheckedChanged += delegate { Settings.AutoClose = autoClose.Checked; Settings.Save(); };
    launchers.Controls.Add(autoClose);
    launchers.Controls.Add(Note(Program.Linux ? "Available on Windows only." : "About a minute after you quit a game started from Netbeast, its launcher (Steam, Epic, Ubisoft, EA, Battle.net or Rockstar) is closed.", 38, 70, 440));
    flow.Controls.Add(launchers);

    // Controller
    var pad = Section("\uD83C\uDFAE  Controller", 128);
    var usePad = Check("Use a game controller to move around Netbeast", Settings.Controller, 42);
    usePad.CheckedChanged += delegate { Settings.Controller = usePad.Checked; Settings.Save(); };
    pad.Controls.Add(usePad);
    pad.Controls.Add(Note("D-pad or stick to move, A to play, X for options, LB / RB to switch stores, Y to search, B to go back, Start for Settings. "
      + "Netbeast only listens when it's the window in front, so it won't react while you're playing.", 38, 68, 440));
    pad.Controls[pad.Controls.Count - 1].Height = 50;
    flow.Controls.Add(pad);

    // CPU temperature (Windows)
    if (!Program.Linux) flow.Controls.Add(HelperSection());

    // Performance
    var perf = Section("\u26A1  Performance", 132);
    perf.Controls.Add(Note("Game priority", 16, 42));
    var priority = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Location = new Point(16, 62), Width = 240,
      BackColor = Theme.PanelHi, ForeColor = Color.White, Font = Theme.Font(10.5f) };
    priority.Items.Add(new Place { Label = "Normal (Windows decides)", Value = "Normal" });
    priority.Items.Add(new Place { Label = "Above normal", Value = "AboveNormal" });
    priority.Items.Add(new Place { Label = "High", Value = "High" });
    foreach (Place p in priority.Items) if (p.Value == Settings.Priority) priority.SelectedItem = p;
    if (priority.SelectedIndex < 0) priority.SelectedIndex = 0;
    priority.SelectedIndexChanged += delegate { var p = priority.SelectedItem as Place; if (p != null) { Settings.Priority = p.Value; Settings.Save(); } };
    priority.Enabled = !Program.Linux;
    perf.Controls.Add(priority);
    perf.Controls.Add(Note(Program.Linux ? "Available on Windows only."
      : "Games you start from Netbeast get more of your CPU's time. \u201CHigh\u201D can make other apps feel slower while you play. Some games with anti-cheat don't allow it and are left as they are.",
      16, 94, 450));
    perf.Controls[perf.Controls.Count - 1].Height = 34;
    flow.Controls.Add(perf);

    // Game launchers
    var launcherList = Section("\uD83D\uDDC2  Game launchers", 78 + (Library.Launchers.Length + 1) / 2 * 34 + (Program.Linux ? 24 : 0));
    launcherList.Controls.Add(Note("Turn a launcher off to hide its games from Netbeast.", 16, 40));
    if (Program.Linux) launcherList.Controls.Add(Note("On Linux, Epic and GOG games come from the Heroic Games Launcher.", 16, 78 + (Library.Launchers.Length + 1) / 2 * 34));
    for (int i = 0; i < Library.Launchers.Length; i++) {
      var store = Library.Launchers[i];
      int x = 16 + (i % 2) * 230, y = 70 + (i / 2) * 34;
      var dot = new Label { Text = "\u25CF", AutoSize = true, Location = new Point(x, y + 1), ForeColor = Theme.StoreColor(store), Font = Theme.Font(12) };
      var box = new CheckBox { Text = store == "Ubisoft" ? "Ubisoft Connect" : store == "EA" ? "EA app" : store == "Emulators" ? "Emulators & ROMs" : store, Checked = !Settings.Hidden.Contains(store),
        AutoSize = true, UseMnemonic = false, Location = new Point(x + 20, y + 2), ForeColor = Color.White, Font = Theme.Font(10.5f), Cursor = Cursors.Hand };
      box.CheckedChanged += delegate {
        if (box.Checked) Settings.Hidden.Remove(store); else Settings.Hidden.Add(store);
        Settings.Save(); launchersChanged = true;
      };
      launcherList.Controls.Add(dot); launcherList.Controls.Add(box);
    }
    flow.Controls.Add(launcherList);

    // Epic Games (Windows)
    if (!Program.Linux) flow.Controls.Add(EpicSection());

    // Emulators
    var emus = Section("\uD83D\uDD79  Emulators & ROMs", 112);
    var emuNote = Note("", 16, 44, 260); emuNote.Height = 40;
    Action showEmus = () => emuNote.Text = Settings.Emulators.Count == 0 ? "Add your emulators and ROM folders to show those games in your library."
      : Settings.Emulators.Count + (Settings.Emulators.Count == 1 ? " system set up: " : " systems set up: ") + string.Join(", ", Settings.Emulators.Select(x => x.Name).ToArray());
    showEmus();
    var manage = Theme.FlatButton("Manage emulators\u2026", 168, 36);
    manage.TextAlign = ContentAlignment.MiddleCenter; manage.Padding = Padding.Empty; manage.BackColor = Theme.Accent; manage.Location = new Point(292, 44);
    manage.Click += delegate { if (EmulatorsWindow.Open(this)) { launchersChanged = true; showEmus(); } };
    emus.Controls.Add(emuNote); emus.Controls.Add(manage);
    flow.Controls.Add(emus);

    // Startup
    var startup = Section("\u23FB  Startup", 190);
    var autoStart = Check(Program.Linux ? "Start when I log in" : "Start with Windows", Startup.IsOn(), 44);
    autoStart.CheckedChanged += delegate { Startup.Set(autoStart.Checked); };
    startup.Controls.Add(autoStart);
    startup.Controls.Add(Note(Program.Linux ? "Opens Netbeast quietly in the tray when you log in." : "Opens Netbeast quietly in the tray (by the clock) when you sign in to Windows.", 38, 70, 440));
    var skip = Check("Skip the intro animation", Settings.SkipIntro, 108);
    skip.CheckedChanged += delegate { Settings.SkipIntro = skip.Checked; Settings.Save(); };
    startup.Controls.Add(skip);
    var music = Check("Play intro music", Settings.IntroMusic, 142);
    music.CheckedChanged += delegate { Settings.IntroMusic = music.Checked; Settings.Save(); };
    startup.Controls.Add(music);
    flow.Controls.Add(startup);

    // Game news
    var news = Section("\uD83D\uDCF0  Game news", 104);
    var showNews = Check("Show the game news ticker", Settings.ShowNews, 42);
    showNews.CheckedChanged += delegate { Settings.ShowNews = showNews.Checked; Settings.Save(); if (newsChanged != null) newsChanged(); };
    news.Controls.Add(showNews);
    news.Controls.Add(Note("Headlines from " + News.Sources + ". Click one to read it in your browser.", 38, 66, 440));
    flow.Controls.Add(news);

    // Displays
    var screens = Screen.AllScreens;
    var display = Section("\uD83D\uDDA5  Display", 120);
    display.Controls.Add(Note("Open Netbeast on", 16, 42));
    var displayPick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Location = new Point(16, 62), Width = 330,
      BackColor = Theme.PanelHi, ForeColor = Color.White, Font = Theme.Font(10.5f) };
    displayPick.Items.Add(new Place { Label = "Main display", Value = Displays.Main });
    for (int i = 0; i < screens.Length; i++) displayPick.Items.Add(new Place { Label = Displays.Describe(screens[i], i), Value = screens[i].DeviceName });
    displayPick.Items.Add(new Place { Label = "Wherever I last left it", Value = Displays.Last });
    foreach (Place p in displayPick.Items) if (p.Value == Settings.Monitor) displayPick.SelectedItem = p;
    if (displayPick.SelectedIndex < 0) displayPick.SelectedIndex = 0;
    displayPick.SelectedIndexChanged += delegate {
      var p = displayPick.SelectedItem as Place;
      if (p == null || p.Value == Settings.Monitor) return;
      Settings.Monitor = p.Value; Settings.Save();
      if (displayChanged != null) displayChanged();
    };
    display.Controls.Add(displayPick);
    display.Controls.Add(Note(screens.Length > 1 ? screens.Length + " displays connected. Changing this moves Netbeast there now." : "Only one display is connected right now.", 16, 94, 440));
    flow.Controls.Add(display);

    // Updates
    var updates = Section("\u2B07  Updates", 150);
    updates.Controls.Add(new Label { Text = "You have version " + Program.Version, AutoSize = true, Location = new Point(16, 42), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold) });
    var updateNote = Note("Check GitHub for a newer version of Netbeast.", 16, 66, 260);
    updateNote.Height = 40;
    var updateButton = Theme.FlatButton("Check for updates", 168, 36);
    updateButton.TextAlign = ContentAlignment.MiddleCenter; updateButton.Padding = Padding.Empty;
    updateButton.BackColor = Theme.Accent; updateButton.Location = new Point(292, 44);
    Updater.Release found = null;
    updateButton.Click += delegate {
      updateButton.Enabled = false;
      if (found == null) {
        updateNote.Text = "Checking...";
        System.Threading.ThreadPool.QueueUserWorkItem(delegate {
          Updater.Release r = null; string error = null;
          try { r = Updater.CheckNewer(); } catch (Exception x) { error = x.Message; }
          Program.Try(() => BeginInvoke((Action)(() => {
            updateButton.Enabled = true;
            if (error != null) updateNote.Text = "Couldn't check: " + error;
            else if (r == null) updateNote.Text = "You're up to date.";
            else { found = r; updateNote.Text = "Version " + r.Version + " is available."; updateButton.Text = "Download and install"; }
          })));
        });
      } else {
        updateNote.Text = "Downloading...";
        Updater.Download(found, pct => updateNote.Text = "Downloading... " + Math.Max(0, pct) + "%", (error, file) => {
          if (error != null) { updateButton.Enabled = true; updateNote.Text = "Download failed: " + error.Message; return; }
          updateNote.Text = "Installing and restarting...";
          try { Updater.Install(file); }
          catch (Exception x) {
            updateButton.Enabled = true;
            updateNote.Text = "Couldn't install: " + x.Message + (Program.Linux ? "" : " Try moving Netbeast to a folder like C:\\Netbeast.");
          }
        });
      }
    };
    var autoCheck = Check("Check for updates when Netbeast starts", Settings.CheckUpdates, 112);
    autoCheck.CheckedChanged += delegate { Settings.CheckUpdates = autoCheck.Checked; Settings.Save(); };
    updates.Controls.Add(updateNote); updates.Controls.Add(updateButton); updates.Controls.Add(autoCheck);
    flow.Controls.Add(updates);

    // My channels
    var channels = Section("\uD83D\uDCFA  My channels", 166);
    channels.Controls.Add(new StreamLink("twitch.tv/netbeast", "Watch me live \u2014 click to open", "https://www.twitch.tv/netbeast", false) { Location = new Point(14, 42) });
    channels.Controls.Add(new StreamLink("discord.gg/TypHTbM", "Join my Discord \u2014 click to open", "https://discord.gg/TypHTbM", true) { Location = new Point(14, 102) });
    flow.Controls.Add(channels);

    // About
    var about = Section("\u2139  About", 86);
    about.Controls.Add(Note("Netbeast " + Program.Version + (Program.Linux ? " \u00B7 Linux" : " \u00B7 Windows"), 16, 44));
    var link = new LinkLabel { Text = "github.com/netbeastgaming/netbeast", AutoSize = true, Location = new Point(16, 62), LinkColor = Theme.Cyan, ActiveLinkColor = Color.White };
    link.LinkClicked += delegate { Program.Try(() => Program.Open("https://github.com/netbeastgaming/netbeast")); };
    about.Controls.Add(link);
    flow.Controls.Add(about);

    var bottom = new Panel { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(24, 10, 24, 14) };
    var done = Theme.FlatButton("Done", 120, 36);
    done.TextAlign = ContentAlignment.MiddleCenter; done.Padding = Padding.Empty; done.BackColor = Theme.PanelHi;
    done.Dock = DockStyle.Right; done.DialogResult = DialogResult.OK;
    bottom.Controls.Add(done);
    AcceptButton = done; CancelButton = done;
    Controls.Add(flow); Controls.Add(bottom);
  }

  Control EpicSection() {
    var box = Section("\uD83C\uDFAE  Epic Games", 196);
    var direct = Check("Start Epic games without the Epic Games Launcher", Settings.EpicDirect, 42);
    direct.CheckedChanged += delegate { Settings.EpicDirect = direct.Checked; Settings.Save(); };
    box.Controls.Add(direct);
    var note = Note("Games Epic allows offline start straight away. Games that need online sign-in also need you signed in below. If a game can't start this way, the Epic launcher is used. Fortnite always uses the Epic launcher.", 38, 68, 440);
    note.Height = 50;
    box.Controls.Add(note);
    var who = new Label { AutoSize = true, Location = new Point(16, 140), ForeColor = Color.White, Font = Theme.Font(10, FontStyle.Bold) };
    var button = Theme.FlatButton("", 150, 34);
    button.TextAlign = ContentAlignment.MiddleCenter; button.Padding = Padding.Empty; button.Location = new Point(310, 132);
    Action show = () => {
      bool signedIn = EpicAccount.SignedIn;
      who.Text = signedIn ? "Signed in as " + EpicAccount.DisplayName : "Not signed in to Epic";
      button.Text = signedIn ? "Sign out" : "Sign in to Epic\u2026";
      button.BackColor = signedIn ? Theme.PanelHi : Theme.Accent;
    };
    show();
    button.Click += delegate {
      if (EpicAccount.SignedIn) EpicAccount.SignOut(); else EpicSignIn.Open(this);
      show();
    };
    box.Controls.Add(who); box.Controls.Add(button);
    return box;
  }

  Control HelperSection() {
    var box = Section("\uD83C\uDF21  CPU temperature", 180);
    var state = new Label { AutoSize = true, Location = new Point(16, 42), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold) };
    var note = Note("", 16, 66, 450); note.Height = 52;
    var button = Theme.FlatButton("", 210, 36);
    button.TextAlign = ContentAlignment.MiddleCenter; button.Padding = Padding.Empty; button.Location = new Point(16, 124);
    var credit = Note("Uses PawnIO by namazso (GPL-2.0) and its modules (LGPL-2.1).", 238, 134, 230); credit.Height = 30;
    Action show = () => {
      bool on = Sensor.Running, setUp = on || Sensor.TaskExists();
      int t = Sensor.CpuTemp();
      state.Text = on ? (t >= 0 ? "On \u2014 CPU " + t + " \u00B0C" : "On \u2014 but the PawnIO driver isn't installed") : setUp ? "Set up, starting\u2026" : "Off";
      note.Text = setUp
        ? "A small helper with administrator rights reads your CPU's own sensor. Netbeast itself stays a normal program."
        : "Windows doesn't share the CPU temperature with apps. Turning this on installs the free, signed PawnIO driver that comes with Netbeast, plus a small helper. Windows asks for permission once.";
      button.Text = setUp ? "Turn off" : "Turn on";
      button.BackColor = setUp ? Theme.PanelHi : Theme.Accent;
    };
    show();
    button.Click += delegate {
      bool turnOff = button.Text == "Turn off";
      button.Enabled = false;
      state.Text = "Waiting for permission\u2026";
      System.Threading.ThreadPool.QueueUserWorkItem(delegate {
        string message = null;
        try {
          int code = Sensor.Elevated(turnOff ? "/remove-sensor" : "/setup-sensor");
          if (!turnOff) {
            if (code == 4) message = "Windows wouldn't create the helper's start-up task.";
            else if (code == 1 || code == 2) message = "Setup didn't finish (code " + code + ").";
            for (int i = 0; i < 30 && code != 1 && code != 2 && code != 4 && !Sensor.Running; i++) System.Threading.Thread.Sleep(500);
          }
        } catch (System.ComponentModel.Win32Exception x) { message = x.NativeErrorCode == 1223 ? "Permission wasn't given, so nothing was changed." : x.Message; }
        catch (Exception x) { message = x.Message; }
        Program.Try(() => BeginInvoke((Action)(() => {
          button.Enabled = true; show();
          if (message != null) MessageBox.Show(this, message, "CPU temperature", MessageBoxButtons.OK, MessageBoxIcon.Information);
        })));
      });
    };
    box.Controls.Add(state); box.Controls.Add(note); box.Controls.Add(button); box.Controls.Add(credit);
    return box;
  }

  void ShowCity() {
    var c = string.IsNullOrEmpty(Settings.City) ? WeatherCard.DefaultCity : Settings.City;
    int bar = c.IndexOf('|');
    city.Text = bar > 0 ? c.Substring(0, bar) : c;
  }

  static Panel Section(string title, int height) {
    var p = new Panel { Width = 480, Height = height, BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 12) };
    p.Controls.Add(new Label { Text = title, UseMnemonic = false, AutoSize = true, Location = new Point(14, 12), Font = Theme.Font(11, FontStyle.Bold), ForeColor = Color.White });
    return p;
  }

  static Label Note(string text, int x, int y, int width = 0) {
    var l = new Label { Text = text, Location = new Point(x, y), ForeColor = Theme.Dim, Font = Theme.Font(9) };
    if (width > 0) { l.Size = new Size(width, 34); } else l.AutoSize = true;
    return l;
  }

  static CheckBox Check(string text, bool on, int y) {
    return new CheckBox { Text = text, Checked = on, AutoSize = true, Location = new Point(16, y), ForeColor = Color.White, Font = Theme.Font(10.5f), Cursor = Cursors.Hand };
  }

  public static void Open(IWin32Window owner, Action onCityChanged, Action onLaunchersChanged, Action onNewsChanged = null, Action onDisplayChanged = null) {
    using (var f = new SettingsWindow(onCityChanged, onNewsChanged, onDisplayChanged)) {
      f.ShowDialog(owner);
      if (f.launchersChanged && onLaunchersChanged != null) onLaunchersChanged();
    }
  }
}

// A clickable card with a drawn "live stream" icon
class StreamLink : Control {
  readonly string title, subtitle, url;
  readonly bool chat;      // chat-bubble icon instead of the live-stream icon
  bool hover;

  public StreamLink(string title, string subtitle, string url, bool chatIcon) {
    this.title = title; this.subtitle = subtitle; this.url = url; chat = chatIcon;
    Size = new Size(452, 52); Cursor = Cursors.Hand; DoubleBuffered = true;
  }

  protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnClick(EventArgs e) { base.OnClick(e); Program.Try(() => Program.Open(url)); }


  // The channel icons (both drawn here, not anyone's logo): a 40x40 tile at (8, 6)
  public static void DrawIcon(Graphics g, bool chat) {
      var tile = new RectangleF(8, 6, 40, 40);
    if (chat) {
      // icon: indigo tile with a chat bubble and three dots
      using (var p = Theme.Round(tile, 9))
      using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(tile, Color.FromArgb(105, 120, 255), Color.FromArgb(70, 80, 220), 45f)) g.FillPath(b, p);
      using (var bubble = Theme.Round(new RectangleF(15, 14, 26, 19), 7)) g.FillPath(Brushes.White, bubble);
      g.FillPolygon(Brushes.White, new[] { new PointF(19, 31), new PointF(18, 38), new PointF(25, 32) });
      using (var dot = new SolidBrush(Color.FromArgb(80, 92, 230))) for (int i = 0; i < 3; i++) g.FillEllipse(dot, 20 + i * 6, 21.5f, 4, 4);
    } else {
    // icon: purple tile with a small screen, a play button and a red "live" dot
    using (var p = Theme.Round(tile, 9))
    using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(tile, Color.FromArgb(150, 80, 255), Color.FromArgb(100, 60, 230), 45f)) g.FillPath(b, p);
    var screen = new RectangleF(16, 15, 24, 17);
    using (var p = Theme.Round(screen, 3)) using (var pen = new Pen(Color.White, 2)) g.DrawPath(pen, p);
    g.DrawLine(Pens.White, 23, 35, 33, 35);
    g.FillPolygon(Brushes.White, new[] { new PointF(25.5f, 19), new PointF(25.5f, 28), new PointF(32.5f, 23.5f) });
    using (var red = new SolidBrush(Color.FromArgb(255, 70, 80))) g.FillEllipse(red, 37, 9, 8, 8);
    using (var ring = new Pen(Color.FromArgb(28, 30, 41), 1.5f)) g.DrawEllipse(ring, 37, 9, 8, 8);
    }
  }

  protected override void OnPaint(PaintEventArgs e) {
    try {
      var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
      g.Clear(Theme.Panel);
      var box = new RectangleF(0, 0, Width - 1, Height - 1);
      using (var p = Theme.Round(box, 10)) {
        using (var b = new SolidBrush(hover ? Theme.PanelHi : Color.FromArgb(28, 30, 41))) g.FillPath(b, p);
        using (var pen = new Pen(hover ? Theme.Accent : Theme.Line)) g.DrawPath(pen, p);
      }
      DrawIcon(g, chat);

      g.DrawString(title, Theme.Font(11, FontStyle.Bold), Brushes.White, 58, 7);
      using (var dim = new SolidBrush(Theme.Dim)) g.DrawString(subtitle, Theme.Font(8.5f), dim, 59, 28);
      using (var b = new SolidBrush(hover ? Color.White : Theme.Dim))
      using (var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
        g.DrawString("Open \u2197", Theme.Font(9, FontStyle.Bold), b, new RectangleF(0, 0, Width - 14, Height), right);
    } catch { }
  }
}

// Icon-only channel button for the main window
class ChannelIcon : Control {
  readonly string url; readonly bool chat;
  bool hover;
  public ChannelIcon(string url, bool chatIcon) {
    this.url = url; chat = chatIcon;
    Size = new Size(44, 44); Cursor = Cursors.Hand; DoubleBuffered = true;
  }
  protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnClick(EventArgs e) { base.OnClick(e); Program.Try(() => Program.Open(url)); }
  protected override void OnPaint(PaintEventArgs e) {
    try {
      var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
      g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
      g.TranslateTransform(-6, -4);           // tile lands at (2, 2)
      StreamLink.DrawIcon(g, chat);
      g.ResetTransform();
      if (hover) using (var p = Theme.Round(new RectangleF(1, 1, 41, 41), 10)) using (var pen = new Pen(Color.White, 2)) g.DrawPath(pen, p);
    } catch { }
  }
}
