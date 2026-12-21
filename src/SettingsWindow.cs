// Netbeast - settings page
using System;
using System.Diagnostics;
using System.Drawing;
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
  readonly Action cityChanged;
  bool launchersChanged;

  SettingsWindow(Action onCityChanged) {
    cityChanged = onCityChanged;
    Text = "Netbeast settings"; ClientSize = new Size(548, 760); FormBorderStyle = FormBorderStyle.FixedDialog;
    StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10);
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));

    var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(24, 20, 24, 10), AutoScroll = true };
    flow.Controls.Add(new Label { Text = "Settings", AutoSize = true, Font = Theme.Font(20, FontStyle.Bold), Margin = new Padding(0, 0, 0, 14) });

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

    // Game launchers
    var launcherList = Section("\uD83D\uDDC2  Game launchers", 78 + (Library.Launchers.Length + 1) / 2 * 34 + (Program.Linux ? 24 : 0));
    launcherList.Controls.Add(Note("Turn a launcher off to hide its games from Netbeast.", 16, 40));
    if (Program.Linux) launcherList.Controls.Add(Note("On Linux, Epic and GOG games come from the Heroic Games Launcher.", 16, 78 + (Library.Launchers.Length + 1) / 2 * 34));
    for (int i = 0; i < Library.Launchers.Length; i++) {
      var store = Library.Launchers[i];
      int x = 16 + (i % 2) * 230, y = 70 + (i / 2) * 34;
      var dot = new Label { Text = "\u25CF", AutoSize = true, Location = new Point(x, y + 1), ForeColor = Theme.StoreColor(store), Font = Theme.Font(12) };
      var box = new CheckBox { Text = store == "Ubisoft" ? "Ubisoft Connect" : store == "EA" ? "EA app" : store, Checked = !Settings.Hidden.Contains(store),
        AutoSize = true, Location = new Point(x + 20, y + 2), ForeColor = Color.White, Font = Theme.Font(10.5f), Cursor = Cursors.Hand };
      box.CheckedChanged += delegate {
        if (box.Checked) Settings.Hidden.Remove(store); else Settings.Hidden.Add(store);
        Settings.Save(); launchersChanged = true;
      };
      launcherList.Controls.Add(dot); launcherList.Controls.Add(box);
    }
    flow.Controls.Add(launcherList);

    // Startup
    var startup = Section("\u23FB  Startup", 156);
    var autoStart = Check(Program.Linux ? "Start when I log in" : "Start with Windows", Startup.IsOn(), 44);
    autoStart.CheckedChanged += delegate { Startup.Set(autoStart.Checked); };
    startup.Controls.Add(autoStart);
    startup.Controls.Add(Note(Program.Linux ? "Opens Netbeast quietly in the tray when you log in." : "Opens Netbeast quietly in the tray (by the clock) when you sign in to Windows.", 38, 70, 440));
    var skip = Check("Skip the intro animation", Settings.SkipIntro, 108);
    skip.CheckedChanged += delegate { Settings.SkipIntro = skip.Checked; Settings.Save(); };
    startup.Controls.Add(skip);
    flow.Controls.Add(startup);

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

    // Twitch
    var twitch = Section("\uD83D\uDCFA  My Twitch channel", 104);
    var card = new StreamLink("twitch.tv/netbeast", "Watch me live \u2014 click to open", "https://www.twitch.tv/netbeast") { Location = new Point(14, 42) };
    twitch.Controls.Add(card);
    flow.Controls.Add(twitch);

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

  void ShowCity() {
    var c = string.IsNullOrEmpty(Settings.City) ? WeatherCard.DefaultCity : Settings.City;
    int bar = c.IndexOf('|');
    city.Text = bar > 0 ? c.Substring(0, bar) : c;
  }

  static Panel Section(string title, int height) {
    var p = new Panel { Width = 480, Height = height, BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 12) };
    p.Controls.Add(new Label { Text = title, AutoSize = true, Location = new Point(14, 12), Font = Theme.Font(11, FontStyle.Bold), ForeColor = Color.White });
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

  public static void Open(IWin32Window owner, Action onCityChanged, Action onLaunchersChanged) {
    using (var f = new SettingsWindow(onCityChanged)) {
      f.ShowDialog(owner);
      if (f.launchersChanged && onLaunchersChanged != null) onLaunchersChanged();
    }
  }
}

// A clickable card with a drawn "live stream" icon
class StreamLink : Control {
  readonly string title, subtitle, url;
  bool hover;

  public StreamLink(string title, string subtitle, string url) {
    this.title = title; this.subtitle = subtitle; this.url = url;
    Size = new Size(452, 52); Cursor = Cursors.Hand; DoubleBuffered = true;
  }

  protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnClick(EventArgs e) { base.OnClick(e); Program.Try(() => Program.Open(url)); }

  protected override void OnPaint(PaintEventArgs e) {
    try {
      var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
      g.Clear(Theme.Panel);
      var box = new RectangleF(0, 0, Width - 1, Height - 1);
      using (var p = Theme.Round(box, 10)) {
        using (var b = new SolidBrush(hover ? Theme.PanelHi : Color.FromArgb(28, 30, 41))) g.FillPath(b, p);
        using (var pen = new Pen(hover ? Theme.Accent : Theme.Line)) g.DrawPath(pen, p);
      }
      // icon: purple tile with a small screen, a play button and a red "live" dot
      var tile = new RectangleF(8, 6, 40, 40);
      using (var p = Theme.Round(tile, 9))
      using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(tile, Color.FromArgb(150, 80, 255), Color.FromArgb(100, 60, 230), 45f)) g.FillPath(b, p);
      var screen = new RectangleF(16, 15, 24, 17);
      using (var p = Theme.Round(screen, 3)) using (var pen = new Pen(Color.White, 2)) g.DrawPath(pen, p);
      g.DrawLine(Pens.White, 23, 35, 33, 35);
      g.FillPolygon(Brushes.White, new[] { new PointF(25.5f, 19), new PointF(25.5f, 28), new PointF(32.5f, 23.5f) });
      using (var red = new SolidBrush(Color.FromArgb(255, 70, 80))) g.FillEllipse(red, 37, 9, 8, 8);
      using (var ring = new Pen(Color.FromArgb(28, 30, 41), 1.5f)) g.DrawEllipse(ring, 37, 9, 8, 8);

      g.DrawString(title, Theme.Font(11, FontStyle.Bold), Brushes.White, 58, 7);
      using (var dim = new SolidBrush(Theme.Dim)) g.DrawString(subtitle, Theme.Font(8.5f), dim, 59, 28);
      using (var b = new SolidBrush(hover ? Color.White : Theme.Dim))
      using (var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
        g.DrawString("Open \u2197", Theme.Font(9, FontStyle.Bold), b, new RectangleF(0, 0, Width - 14, Height), right);
    } catch { }
  }
}
