// Netbeast - settings page
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

// "Start with Windows" is a value in the current user's Run key
static class Startup {
  const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
  // Task Manager's Startup tab turns entries off here without deleting them (first byte 3 = off)
  const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
  static string Command() { return "\"" + Updater.ExePath + "\" /tray"; }
  // Linux: a launcher file in ~/.config/autostart
  static string AutostartFile { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", "netbeast.desktop"); } }

  // The saved start-up command, or null when there's no entry
  static string Entry() {
    if (Program.Linux) { try { return System.IO.File.Exists(AutostartFile) ? System.IO.File.ReadAllText(AutostartFile) : null; } catch { return null; } }
    try { using (var run = Registry.CurrentUser.OpenSubKey(RunKey)) return run == null ? null : run.GetValue("Netbeast") as string; } catch { return null; }
  }

  static bool TurnedOffInTaskManager() {
    if (Program.Linux) return false;
    try {
      using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey)) {
        var v = k == null ? null : k.GetValue("Netbeast") as byte[];
        return v != null && v.Length > 0 && (v[0] & 1) == 1;
      }
    } catch { return false; }
  }

  // Ticked whenever Netbeast is set to start with Windows, whichever copy of Netbeast the entry opens.
  // Netbeast never changes the entry by itself: only ticking or unticking "Start with Windows" writes it.
  public static bool IsOn() { return !string.IsNullOrEmpty(Entry()) && !TurnedOffInTaskManager(); }

  // The entry opens a different copy of Netbeast (moved, renamed or downloaded again): that copy's path, else null
  public static string OtherCopy() {
    var e = Entry();
    if (string.IsNullOrEmpty(e)) return null;
    if (e.IndexOf(LinuxApp.File ?? Updater.ExePath, StringComparison.OrdinalIgnoreCase) >= 0) return null;
    if (Program.Linux) return "another copy";
    var m = System.Text.RegularExpressions.Regex.Match(e, "^\"([^\"]+)\"");
    return m.Success ? m.Groups[1].Value : e;
  }

  public static void Set(bool on) {
    if (Program.Linux) {
      Program.Try(() => {
        if (!on) { System.IO.File.Delete(AutostartFile); return; }
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AutostartFile));
        System.IO.File.WriteAllText(AutostartFile, "[Desktop Entry]\nType=Application\nName=Netbeast\nExec=" + LinuxApp.Command + " /tray\nIcon=netbeast\nX-GNOME-Autostart-enabled=true\n");
      });
      return;
    }
    Program.Try(() => {
      using (var run = Registry.CurrentUser.CreateSubKey(RunKey)) {
        if (on) run.SetValue("Netbeast", Command()); else run.DeleteValue("Netbeast", false);
      }
    });
    // clear Task Manager's on/off mark too, so a ticked box really starts Netbeast and an unticked one leaves nothing behind
    Program.Try(() => { using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true)) if (k != null) k.DeleteValue("Netbeast", false); });
  }
}

class SettingsWindow : Form {
  readonly Label city = new Label { AutoSize = true, ForeColor = Color.White, Font = Theme.Font(11, FontStyle.Bold) };
  readonly Action cityChanged, newsChanged, displayChanged;
  bool launchersChanged, needsRestart;

  SettingsWindow(Action onCityChanged, Action onNewsChanged = null, Action onDisplayChanged = null) {
    cityChanged = onCityChanged; newsChanged = onNewsChanged; displayChanged = onDisplayChanged;
    Text = "Netbeast settings"; ClientSize = new Size(Nav + 548, 700); FormBorderStyle = FormBorderStyle.FixedDialog;
    StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10);
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
    Native.BlackTitleBar(this);


    // Theme
    var theme = Section("\uD83C\uDFA8  Theme", 104);
    theme.Controls.Add(Note("Current theme", 16, 42));
    var holiday = Themes.ActiveHoliday();
    theme.Controls.Add(new Label { Text = holiday != null ? holiday.Emoji + " " + holiday.Name + " theme" : Settings.Theme + (Settings.Accent != "" ? " with a custom accent" : ""), AutoSize = false, AutoEllipsis = true, Size = new Size(264, 24), Location = new Point(16, 62), ForeColor = Color.White, Font = Theme.Font(11, FontStyle.Bold) });
    var themes = Theme.FlatButton("Open theme manager\u2026", 168, 36);
    themes.TextAlign = ContentAlignment.MiddleCenter; themes.Padding = Padding.Empty; themes.BackColor = Theme.Accent; themes.Location = new Point(292, 46);
    themes.Click += delegate { if (ThemeWindow.Open(this)) Program.Restart(); };
    theme.Controls.Add(themes);
    // (Holiday themes on/off lives in Settings -> Plugins now, with the other feature toggles)
    Page("Appearance", theme);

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
    Page("Appearance", weather);

    // Game launchers
    var shownStores = Library.Launchers.Where(OtherStores.Show).ToArray();
    var launchers = Section("\uD83D\uDDC2  Game launchers", 78 + (shownStores.Length + 1) / 2 * 34 + 42 + (Program.Linux ? 110 : 236));
    launchers.Controls.Add(Note("Turn a launcher off to hide its games from Netbeast.", 16, 40));
    launchers.Controls.Add(Note(Program.Linux ? "Sign in to Epic and GOG below to install their games. The ones you have in the Heroic Games Launcher are found too."
      : "Smaller ones, like Riot Games and HoYoPlay, are listed once you have games there. Games installed with Heroic are found too.", 16, 78 + (shownStores.Length + 1) / 2 * 34, 450));
    for (int i = 0; i < shownStores.Length; i++) {
      var store = shownStores[i];
      int x = 16 + (i % 2) * 230, y = 70 + (i / 2) * 34;
      var dot = new Label { Text = "\u25CF", AutoSize = true, Location = new Point(x, y + 1), ForeColor = Theme.StoreColor(store), Font = Theme.Font(12) };
      var box = new CheckBox { Text = store == "Ubisoft" ? "Ubisoft Connect" : store == "EA" ? "EA app" : store == "Emulators" ? "Emulators & ROMs" : store == "Amazon" ? (Program.Linux ? "Amazon (via Heroic)" : "Amazon") : store == "Xbox" ? "Xbox / MS Store" : store, Checked = !Settings.Hidden.Contains(store),
        AutoSize = true, UseMnemonic = false, Location = new Point(x + 20, y + 2), ForeColor = Color.White, Font = Theme.Font(10.5f), Cursor = Cursors.Hand };
      box.CheckedChanged += delegate {
        if (box.Checked) Settings.Hidden.Remove(store); else Settings.Hidden.Add(store);
        Settings.Save(); launchersChanged = true;
      };
      launchers.Controls.Add(dot); launchers.Controls.Add(box);
    }
    int at = 78 + (shownStores.Length + 1) / 2 * 34 + 48;      // below that: what Netbeast does with their windows
    var minLaunch = Check("Minimize the launcher to the taskbar when a game starts", Settings.MinimizeLaunchers && !Program.Linux, at);
    minLaunch.Enabled = !Program.Linux;
    minLaunch.CheckedChanged += delegate { Settings.MinimizeLaunchers = minLaunch.Checked; Settings.Save(); };
    launchers.Controls.Add(minLaunch);
    launchers.Controls.Add(Note(Program.Linux ? "Available on Windows only." : "When you start a game that opens its store launcher (Steam, Epic, Ubisoft, EA, Battle.net, Rockstar, GOG), Netbeast tucks the launcher window out of the way \u2014 it keeps running.", 38, at + 24, 440));
    launchers.Controls[launchers.Controls.Count - 1].Height = 50;
    launchers.Controls.Add(Note(Program.Linux ? "" : "\u201CClose launchers after playing\u201D is in Settings \u2192 Plugins.", 16, at + 76));
    if (!Program.Linux) {
      var closeAll = Check("Also close launchers that start with Windows", Settings.CloseStartupLaunchers, at + 106); launchers.Controls.Add(closeAll); closeAll.CheckedChanged += delegate { Settings.CloseStartupLaunchers = closeAll.Checked; Settings.Save(); };
      var why = Note("Netbeast closes launchers when nothing needs them, but leaves these open, because it looks like you want them running. With this on, they\u2019re closed after 2 minutes too. "
        + "They still start with Windows, and open again when a game needs them. While Steam is closed, friends see you as offline.", 38, at + 130, 440); why.Height = 72; launchers.Controls.Add(why);
      var now = Note("", 38, at + 202, 440); launchers.Controls.Add(now); Program.Try(() => { var l = LauncherStartup.List(); now.Text = l.Count == 0 ? "None of your launchers start with Windows." : "Starts with Windows: " + string.Join(", ", l.ToArray()) + "."; });
    }
    Page("Games", launchers);

    // Controller
    var pad = Section("\uD83C\uDFAE  Controller", 120);
    pad.Controls.Add(Note("Turn controller navigation on or off in Settings \u2192 Plugins.", 16, 42));
    pad.Controls.Add(Note("D-pad or stick to move, A to play, X for options, LB / RB to switch stores, Y to search, B to go back, Start for Settings. "
      + "Netbeast only listens when it's the window in front, so it won't react while you're playing.", 16, 66, 450));
    pad.Controls[pad.Controls.Count - 1].Height = 50;
    Page("Controller", pad);

    // Keyboard & mouse mapping with AntiMicroX
    var am = Section("\u2328  Keyboard & mouse mapping", 232);
    var amUse = Check("Use AntiMicroX controller mapping", Settings.UseAntiMicro, 40);
    var amState = new Label { AutoSize = true, Location = new Point(16, 74), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold) };
    bool amHere = AntiMicro.Installed;
    amState.Text = amHere ? "\u2714 AntiMicroX is installed" : "AntiMicroX isn't installed";
    var amNote = Note("AntiMicroX (free, open source) turns controller buttons and sticks into keyboard keys and mouse moves, for games without controller support. "
      + "Make a profile in AntiMicroX, then right-click a game in Netbeast \u2192 Controller mapping to give it that profile: it loads when the game starts and unloads when it closes.", 16, 98, 450);
    amNote.Height = 82;
    var amOpen = Theme.FlatButton(amHere ? "Open AntiMicroX" : "Get AntiMicroX", 150, 34);
    amOpen.TextAlign = ContentAlignment.MiddleCenter; amOpen.Padding = Padding.Empty; amOpen.BackColor = Theme.Accent; amOpen.Location = new Point(16, 182);
    amOpen.Click += delegate { Program.Try(() => { if (AntiMicro.Installed) AntiMicro.OpenApp(); else Program.Open(AntiMicro.Releases); }); };
    var amCount = Note(Settings.Profiles.Count == 0 ? "No games have a profile yet." : Settings.Profiles.Count + (Settings.Profiles.Count == 1 ? " game has" : " games have") + " a profile.", 180, 190, 280);
    Action amShow = () => { bool on = amUse.Checked; amState.Enabled = amNote.Enabled = amOpen.Enabled = amCount.Enabled = on; amState.ForeColor = on ? Color.White : Theme.Dim; };
    amUse.CheckedChanged += delegate { Settings.UseAntiMicro = amUse.Checked; Settings.Save(); amShow(); };
    amShow();
    am.Controls.Add(amUse); am.Controls.Add(amState); am.Controls.Add(amNote); am.Controls.Add(amOpen); am.Controls.Add(amCount);
    Page("Controller", am);

    // Polling rate overclock (Windows): measure it here, change it with HIDUSBF
    if (!Program.Linux) {
      var oc = Section("\uD83D\uDE80  Polling rate overclock", 266);
      var ocState = new Label { AutoSize = true, Location = new Point(16, 42), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold) };
      Action showOc = () => ocState.Text = HidUsbf.Installed ? "\u2714 HIDUSBF is installed" : "HIDUSBF isn't installed";
      showOc();
      var ocNote = Note("Raising a USB controller's polling rate (for example from 125 to 1000 updates a second) is done by HIDUSBF, a free tool by LordOfMice that you download and run yourself. "
        + "It works with PlayStation, Switch Pro and most other USB controllers, but not Xbox controllers, which use Microsoft's own driver. "
        + "Its newest drivers are signed by Microsoft; its \u201Cpatching\u201D versions need Windows' Memory Integrity turned off. Some anti-cheat systems dislike changed drivers, so check before playing those games.", 16, 66, 450);
      ocNote.Height = 120;
      var test = Theme.FlatButton("Test polling rate", 150, 34);
      var get = Theme.FlatButton("Get HIDUSBF", 120, 34);
      var setup = Theme.FlatButton("Open HIDUSBF setup\u2026", 170, 34);
      foreach (var b in new[] { test, get, setup }) { b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; b.BackColor = Theme.PanelHi; }
      test.BackColor = Theme.Accent;
      test.Location = new Point(16, 194); get.Location = new Point(172, 194); setup.Location = new Point(298, 194);
      test.Click += delegate { PollingTester.Open(this); };
      get.Click += delegate { Program.Try(() => Program.Open(HidUsbf.Page)); };
      setup.Click += delegate { HidUsbf.OpenSetup(this); showOc(); };
      oc.Controls.Add(ocState); oc.Controls.Add(ocNote); oc.Controls.Add(test); oc.Controls.Add(get); oc.Controls.Add(setup);
      oc.Controls.Add(Note("Test first, change the rate in HIDUSBF, then test again to see the difference.", 16, 236, 450));
      Page("Controller", oc);
    }

    // CPU temperature (Windows)
    if (!Program.Linux) Page("Performance", HelperSection());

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
    var priorityNote = Note("", 16, 94, 450); perf.Controls.Add(priorityNote);
    Action sayPriority = () => {
      bool high = Settings.Priority == "High" && !Program.Linux; priorityNote.ForeColor = high ? Color.FromArgb(240, 200, 90) : Theme.Dim;
      priorityNote.Text = Program.Linux ? "Available on Windows only."
        : high ? "\u201CHigh\u201D can cause mouse, keyboard or controller lag in some games, and slows other apps down while you play. If a game feels laggy, choose Normal and restart the game."
        : "Above normal and High give games you start from Netbeast more of your CPU's time. Some games with anti-cheat don't allow it and are left as they are.";
    };
    sayPriority(); priority.SelectedIndexChanged += delegate { sayPriority(); };
    perf.Controls[perf.Controls.Count - 1].Height = 50; perf.Height = Math.Max(perf.Height, 152);
    Page("Performance", perf);

    // Plugins (the module hub: Netbeast's own features, on/off in one place)
    Page("Plugins", PluginsSection());
    Page("Plugins", AddOnsSection());


    // Steam (Windows): starred games straight from their own program
    if (!Program.Linux) {
      var steamBox = Section("\uD83D\uDCA8  Steam", 132);
      var steamDirect = Check("Start \u2605 Steam games without Steam", Settings.SteamDirect, 42);
      steamDirect.CheckedChanged += delegate { Settings.SteamDirect = steamDirect.Checked; Settings.Save(); };
      steamBox.Controls.Add(steamDirect);
      var steamNote = Note("Games marked \u2605 have no Steam copy protection, so they can run on their own. Steam's overlay, cloud saves and achievements aren't used for those sessions. Every other Steam game still opens through Steam.", 38, 68, 440);
      steamNote.Height = 52;
      steamBox.Controls.Add(steamNote);
      Page("Games", steamBox);
    }

    // Epic Games (Windows)
    if (Program.Linux) Page("Games", LinuxSection()); Page("Games", EpicSection());

    // GOG (Windows): the whole owned library via sign-in, no Galaxy needed
    Page("Games", GogSection()); if (!Program.Linux) { Page("Games", OwnedSection("Amazon", "Amazon")); Page("Games", OwnedSection("EA", "EA")); Page("Games", OwnedSection("Ubisoft", "Ubisoft")); }

    // IGDB: game details and cover art
    // Hover card: details and achievements when the mouse rests on a game
    var hoverBox = Section("\uD83C\uDFC6  Achievements", 108);
    hoverBox.Controls.Add(Note("Rest the mouse on a game to see its details. Steam games also show your progress, latest unlocks and what to get next. Click the card for the full list.", 16, 44, 450));
    hoverBox.Controls.Add(Note("Turn hover info cards on or off in Settings \u2192 Plugins.", 16, 80));
    Page("Games", hoverBox);

    Page("Games", IgdbSection());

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
    Page("Games", emus);

    // Startup
    var startup = Section("\u23FB  Startup", 112);
    var autoStart = Check(Program.Linux ? "Start when I log in" : "Start with Windows", Startup.IsOn(), 44);
    var startNote = Note("", 38, 70, 440);
    var useThis = new LinkLabel { Text = "Use this copy", AutoSize = true, Location = new Point(300, 47), LinkColor = Theme.Cyan, ActiveLinkColor = Color.White };
    Action showStart = () => {
      var other = autoStart.Checked ? Startup.OtherCopy() : null;
      useThis.Visible = other != null;
      startNote.Text = other != null ? "Windows opens the copy at " + other + ". Click \u201CUse this copy\u201D to open this one instead."
        : Program.Linux ? "Opens Netbeast quietly in the tray when you log in." : "Opens Netbeast quietly in the tray (by the clock) when you sign in to Windows.";
    };
    autoStart.CheckedChanged += delegate { Startup.Set(autoStart.Checked); showStart(); };
    useThis.LinkClicked += delegate { Startup.Set(true); showStart(); };
    showStart();
    startup.Controls.Add(autoStart); startup.Controls.Add(useThis);
    startup.Controls.Add(startNote);
    Page("General", startup);

    if (!Program.Linux) Page("General", DiscordSection());

    // Sounds
    var sounds = Section("\uD83D\uDD0A  Sounds", 146);
    var sfx = Check("Play sound effects when choosing things in menus", Settings.MenuSounds, 44);
    sfx.CheckedChanged += delegate { Settings.MenuSounds = sfx.Checked; Settings.Save(); };
    sounds.Controls.Add(sfx);
    sounds.Controls.Add(Note("Short clicks and ticks for buttons, menus and the controller. Untick to mute them.", 38, 70, 430));
    var introOn = Check("Play the intro's sound when Netbeast opens", Settings.IntroSound, 108); introOn.CheckedChanged += delegate { Settings.IntroSound = introOn.Checked; Settings.Save(); }; sounds.Controls.Add(introOn);
    Page("General", sounds);

    // Spotify player (Windows)
    if (!Program.Linux) {
      var sp = Section("\u266B  Spotify player", 108);
      var miniOn = Check("Show the mini Spotify player above the weather", Settings.MiniPlayer, 44);
      miniOn.CheckedChanged += delegate { Settings.MiniPlayer = miniOn.Checked; Settings.Save(); };
      var spNote = Note("The \u266B button at the top opens the big player. Both play the same song, playlist or album.", 38, 72, 430);
      sp.Controls.Add(miniOn); sp.Controls.Add(spNote);
      Page("General", sp);
    }

    // Voice commands (Windows)
    if (!Program.Linux) {
      var voice = Section("\uD83C\uDFA4  Voice commands", 562);
      voice.Controls.Add(Note("Turn voice commands on or off in Settings \u2192 Plugins.", 16, 42));
      var wake = Check("Only when I say \u201CNetbeast\u201D first", Settings.VoiceWake, 70);
      var voiceNote = Note("Say \u201CNetbeast, open Fortnite\u201D or \u201CNetbeast, close the game\u201D. You can also control the Spotify player: \u201Cskip song\u201D, \u201Cprevious song\u201D, \u201Cpause music\u201D or \u201Cplay music\u201D. Uses Windows\u2019 own speech recognition, on this PC: nothing you say is recorded or sent anywhere. A closed game gets 10 seconds to save and quit before it\u2019s stopped.", 38, 100, 430);
      voiceNote.Height = 94;
      wake.CheckedChanged += delegate { Settings.VoiceWake = wake.Checked; Settings.Save(); };
      voice.Controls.Add(wake); voice.Controls.Add(voiceNote);

      // Microphone picker
      voice.Controls.Add(new Label { Text = "Microphone", Location = new Point(16, 208), AutoSize = true, ForeColor = Color.White, Font = Theme.Font(9, FontStyle.Bold) });
      var mic = new ComboBox { Location = new Point(18, 230), Width = 440, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Panel, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = Theme.Font(10) };
      var micDevices = Mic.Devices();
      mic.Items.Add("System default microphone");
      foreach (var d in micDevices) mic.Items.Add(d);
      int micSel = micDevices.FindIndex(d => string.Equals(d, Settings.VoiceDevice, StringComparison.OrdinalIgnoreCase));
      mic.SelectedIndex = micSel >= 0 ? micSel + 1 : 0;
      mic.SelectedIndexChanged += delegate {
        Settings.VoiceDevice = (mic.SelectedIndex >= 1 && mic.SelectedIndex - 1 < micDevices.Count) ? micDevices[mic.SelectedIndex - 1] : "";
        Settings.Save();   // voice restarts on the new device when this window closes
      };
      voice.Controls.Add(mic);
      voice.Controls.Add(Note(Program.Linux ? "" : (micDevices.Count == 0 ? "No microphones detected." : "Tip: pick your real mic, not a virtual \u201Cmix\u201D device \u2014 those carry game audio and cause stray commands."), 18, 260, 448));

      // Stray-command controls
      var games = Check("Let voice open and close games", Settings.VoiceGames, 300);
      games.CheckedChanged += delegate { Settings.VoiceGames = games.Checked; Settings.Save(); };
      voice.Controls.Add(games);
      voice.Controls.Add(Note("Turn this off for music-only control \u2014 no game can be launched by voice.", 38, 326));
      var ask = Check("Count down before opening a game", Settings.VoiceConfirmOpen, 356);
      ask.CheckedChanged += delegate { Settings.VoiceConfirmOpen = ask.Checked; Settings.Save(); };
      ask.Enabled = games.Checked; games.CheckedChanged += delegate { ask.Enabled = games.Checked; };
      voice.Controls.Add(ask);
      voice.Controls.Add(Note("The game opens after 7 seconds unless you click Cancel.", 38, 382));

      voice.Controls.Add(new Label { Text = "Sensitivity", Location = new Point(16, 412), AutoSize = true, ForeColor = Color.White, Font = Theme.Font(9, FontStyle.Bold) });
      var strict = new ComboBox { Location = new Point(18, 434), Width = 260, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Panel, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = Theme.Font(10) };
      strict.Items.AddRange(new object[] { "Relaxed \u2014 easiest to trigger", "Balanced", "Strict \u2014 fewest stray commands" });
      strict.SelectedIndex = Math.Max(0, Math.Min(2, Settings.VoiceStrictness));
      strict.SelectedIndexChanged += delegate { Settings.VoiceStrictness = strict.SelectedIndex; Settings.Save(); };
      voice.Controls.Add(strict);
      voice.Controls.Add(new Label { Text = "Key to turn voice commands off and on", Location = new Point(16, 474), AutoSize = true, ForeColor = Color.White, Font = Theme.Font(9, FontStyle.Bold) });
      var vkey = new KeyBox(Settings.VoiceKey, true) { Location = new Point(18, 496), Width = 180 }; voice.Controls.Add(vkey);
      var vtaken = new Label { Location = new Point(208, 500), Size = new Size(256, 20), ForeColor = Color.FromArgb(255, 190, 120), Font = Theme.Font(9) }; voice.Controls.Add(vtaken); Action vsay = () => vtaken.Text = Settings.VoiceKey != "" && Voice.KeyTaken ? "Another app uses that key. Pick another." : ""; vsay();
      vkey.Picked += n => { Settings.VoiceKey = n; Settings.Save(); Clips.Tell(); vsay(); };
      voice.Controls.Add(Note("Click the box and press the keys you want. It works in games too. Backspace: no key.", 16, 528, 448));
      Page("General", voice);
    }

    // (Game news on/off lives in Settings -> Plugins now, with the other feature toggles)

    // See-through windows
    var glass = Section("\u25D0  Transparency", 140);
    var see = Check("Make Netbeast's windows see-through", Settings.Transparent, 42);
    var level = new TrackBar { Minimum = 50, Maximum = 95, TickFrequency = 5, SmallChange = 1, LargeChange = 5, Value = Math.Max(50, Math.Min(95, Settings.OpacityLevel)),
      Location = new Point(34, 70), Width = 300, BackColor = Theme.Panel, AutoSize = false, Height = 32 };
    var levelText = Note("", 344, 76, 130);
    Action showLevel = () => { levelText.Text = "Opacity " + level.Value + "%"; level.Enabled = see.Checked; };
    showLevel();
    see.CheckedChanged += delegate { Settings.Transparent = see.Checked; Settings.Save(); showLevel(); Native.ApplyOpacityToAll(); };
    level.ValueChanged += delegate { Settings.OpacityLevel = level.Value; showLevel(); if (Settings.Transparent) Native.ApplyOpacityToAll(); };
    level.MouseUp += delegate { Settings.Save(); };
    level.KeyUp += delegate { Settings.Save(); };
    glass.Controls.Add(see); glass.Controls.Add(level); glass.Controls.Add(levelText);
    glass.Controls.Add(Note("Lower is more see-through. Applies to every Netbeast window straight away.", 38, 106, 440));
    Page("Appearance", glass);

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
    Page("General", display);

    // Updates
    var updates = Section("\u2B07  Updates", 176);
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
    // a bad update: back to the version before
    var back = new LinkLabel { Text = "Go back to the version before\u2026", AutoSize = true, Location = new Point(17, 142), LinkColor = Theme.Cyan, ActiveLinkColor = Color.White, DisabledLinkColor = Theme.Dim, Font = Theme.Font(9) };
    back.LinkClicked += delegate {
      back.Enabled = updateButton.Enabled = false; updateNote.Text = "Looking for the version before\u2026"; Action<string> stop = text => { back.Enabled = updateButton.Enabled = true; updateNote.Text = text; };
      System.Threading.ThreadPool.QueueUserWorkItem(delegate {
        Updater.Release r = null; string error = null; try { r = GoBack.Find(); } catch (Exception x) { error = x.Message; }
        Program.Try(() => BeginInvoke((Action)(() => {
          if (error != null) { stop("Couldn't look: " + error); return; } if (r == null) { stop("There's no earlier version to go back to."); return; }
          if (!GoBack.Ask(this, r.Version)) { stop("You're still on " + Program.Version + "."); return; }
          updateNote.Text = "Going back to " + r.Version + "\u2026"; GoBack.To(r, pct => updateNote.Text = "Downloading... " + Math.Max(0, pct) + "%", problem => { if (problem != null) stop(problem); });
        })));
      });
    };
    updates.Controls.Add(back);
    updates.Controls.Add(updateNote); updates.Controls.Add(updateButton); updates.Controls.Add(autoCheck);
    Page("General", updates);

    Page("General", CloudSection());
    Page("General", CrashSection());

    // Reset to default
    var reset = Section("\u21BA  Reset", 146);
    reset.Controls.Add(Note("Puts every setting back the way it was when Netbeast was first installed, then restarts Netbeast. Your favourites, the games you added, your connected accounts, save backups and play history are kept.", 16, 42, 450));
    reset.Controls[reset.Controls.Count - 1].Height = 54;
    var resetButton = Theme.FlatButton("Reset to default\u2026", 170, 32);
    resetButton.TextAlign = ContentAlignment.MiddleCenter; resetButton.Padding = Padding.Empty; resetButton.BackColor = Color.FromArgb(150, 40, 55); resetButton.Location = new Point(16, 100);
    resetButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 50, 70);
    resetButton.Click += delegate {
      if (MessageBox.Show(this, "Reset all settings to their defaults?\n\nNetbeast will restart. Your favourites, added games, connected accounts, save backups and play history stay as they are." + (CloudSave.On ? "\n\nCloud save is turned off on this PC too, so it doesn\u2019t bring the old settings back." : ""),
            "Reset to default", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
      Settings.ResetToDefault();
      Startup.Set(false);                                // "Start with Windows" is off by default
      Program.Restart();
    };
    reset.Controls.Add(resetButton);
    Page("General", reset);

    // My channels
    var channels = Section("\uD83D\uDCFA  My channels", 166);
    channels.Controls.Add(new StreamLink("twitch.tv/netbeast", "Watch me live \u2014 click to open", "https://www.twitch.tv/netbeast", false) { Location = new Point(14, 42) });
    channels.Controls.Add(new StreamLink("discord.gg/TypHTbM", "Join my Discord \u2014 click to open", "https://discord.gg/TypHTbM", true) { Location = new Point(14, 102) });
    Page("Streaming", StreamerSection()); if (!Program.Linux) Page("Streaming", ClipSection());
    Page("About", channels);

    // About
    var about = Section("\u2139  About", 86);
    about.Controls.Add(Note(Program.AppName + " " + Program.Version + (Program.Linux ? " \u00B7 Linux" : " \u00B7 Windows"), 16, 44));
    var link = new LinkLabel { Text = "github.com/netbeastgaming/Netbeast-Game-Launcher", AutoSize = true, Location = new Point(16, 62), LinkColor = Theme.Cyan, ActiveLinkColor = Color.White };
    link.LinkClicked += delegate { Program.Try(() => Program.Open("https://github.com/netbeastgaming/Netbeast-Game-Launcher")); };
    about.Controls.Add(link);
    Page("About", about);

    var bottom = new Panel { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(24, 10, 24, 14) };
    var done = Theme.FlatButton("Done", 120, 36);
    done.TextAlign = ContentAlignment.MiddleCenter; done.Padding = Padding.Empty; done.BackColor = Theme.PanelHi;
    done.Dock = DockStyle.Right; done.DialogResult = DialogResult.OK;
    bottom.Controls.Add(done);
    AcceptButton = done; CancelButton = done;
    pages["Games"].Controls.SetChildIndex(launchers, 2);   // which launchers to show comes first
    pages["Performance"].Controls.SetChildIndex(perf, 2);
    var content = new Panel { Dock = DockStyle.Fill };
    foreach (var page in pages) content.Controls.Add(page.Value);
    content.Controls.Add(noMatch);
    Controls.Add(content); Controls.Add(bottom); Controls.Add(BuildNav());
    ShowPage(pages.ContainsKey(lastPage) ? lastPage : "General");
    Sfx.Hook(this);
  }

  // ---------- pages: a list of categories on the left, one page of sections on the right ----------
  const int Nav = 196;
  static string lastPage = "General";   // reopening Settings goes back to the page you were on
  public static string ReconnectOnOpen;          // a platform to start connecting as soon as the window is open
  public static string NextPage { set { lastPage = value; } }
  static readonly string[][] Categories = {
    new[] { "General", "\u2699", "Startup, display and updates" },
    new[] { "Appearance", "\uD83C\uDFA8", "Theme, weather and transparency" },
    new[] { "Games", "\uD83C\uDFAE", "Launchers, Epic, emulators" },
    new[] { "Performance", "\u26A1", "Game priority and CPU temperature" },
    new[] { "Plugins", "\uD83E\uDDE9", "Turn Netbeast's features on and off" },
    new[] { "Controller", "\uD83D\uDD79", "Use a gamepad in Netbeast" },
    new[] { "Streaming", "\uD83D\uDCFA", "Streamer mode: your stream category follows your games" },
    new[] { "About", "\u2139", "Version and my channels" },
  };
  readonly System.Collections.Generic.Dictionary<string, FlowLayoutPanel> pages = new System.Collections.Generic.Dictionary<string, FlowLayoutPanel>();
  readonly System.Collections.Generic.Dictionary<string, Button> navButtons = new System.Collections.Generic.Dictionary<string, Button>();

  void Page(string name, Control section) {
    FlowLayoutPanel page;
    if (!pages.TryGetValue(name, out page)) {
      page = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(24, 20, 24, 10), AutoScroll = true, Visible = false };
      var info = Categories.First(c => c[0] == name);
      page.Controls.Add(new Label { Text = name, AutoSize = true, Font = Theme.Font(20, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2) });
      page.Controls.Add(new Label { Text = info[2], AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Font(10), Margin = new Padding(2, 0, 0, 16) });
      pages[name] = page;
    }
    page.Controls.Add(section);
  }

  Control BuildNav() {
    var nav = new Panel { Dock = DockStyle.Left, Width = Nav, BackColor = Theme.Panel, Padding = new Padding(12, 20, 12, 12) };
    var title = new Label { Text = "Settings", Location = new Point(18, 18), AutoSize = true, Font = Theme.Font(14, FontStyle.Bold), ForeColor = Color.White };
    nav.Controls.Add(title);
    // search: shows only the settings that mention what you type
    var searchBox = new Card { Location = new Point(12, 56), Size = new Size(Nav - 24, 32), BackColor = Theme.PanelHi, Padding = new Padding(8, 6, 6, 2) };
    var search = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.PanelHi, ForeColor = Color.White, Font = Theme.Font(10) };
    Theme.Placeholder(search, "Search settings");
    searchBox.Controls.Add(search);
    nav.Controls.Add(searchBox);
    search.TextChanged += delegate { Filter(search.Text); };
    search.KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape && search.Text != "") { search.Text = ""; e.SuppressKeyPress = true; e.Handled = true; } };
    int y = 100;
    foreach (var c in Categories) {
      if (!pages.ContainsKey(c[0])) continue;
      string name = c[0];
      var b = Theme.MenuButton(c[1] + "  " + name, Nav - 24, 40);
      b.Location = new Point(12, y); b.Font = Theme.Font(10.5f);
      b.Click += delegate { ShowPage(name); };
      nav.Controls.Add(b); navButtons[name] = b;
      y += 46;
    }
    return nav;
  }

  // ---------- search ----------
  readonly Label noMatch = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Dim, Font = Theme.Font(11), Visible = false };
  string filter = "";

  static string AllText(Control c) {
    var b = new System.Text.StringBuilder(c.Text ?? "");
    var combo = c as ComboBox;
    if (combo != null && combo.Items.Count <= 60) foreach (var item in combo.Items) b.Append(' ').Append(item);
    foreach (Control child in c.Controls) b.Append(' ').Append(AllText(child));
    return b.ToString();
  }
  internal static bool Matches(string text, string query) {
    var t = (text ?? "").ToLowerInvariant();
    return query.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(w => t.Contains(w));
  }

  void Filter(string query) {
    filter = (query ?? "").Trim();
    string first = null;
    foreach (var p in pages) {
      var info = Categories.First(c => c[0] == p.Key);
      bool wholePage = filter != "" && Matches(p.Key + " " + info[2], filter);     // "streaming", "controller"...: the whole page
      bool any = false;
      for (int i = 2; i < p.Value.Controls.Count; i++) {             // the first two are the page's title and description
        var section = p.Value.Controls[i];
        bool show = filter == "" || wholePage || Matches(AllText(section), filter);
        section.Visible = show; any |= show;
      }
      if (navButtons.ContainsKey(p.Key)) navButtons[p.Key].Visible = filter == "" || any;
      if (any && first == null) first = p.Key;
    }
    // the nav buttons close up around the hidden ones
    int y = 100;
    foreach (var c in Categories) { Button b; if (navButtons.TryGetValue(c[0], out b) && b.Visible) { b.Top = y; y += 46; } }
    noMatch.Text = "No settings match \u201C" + filter + "\u201D";
    noMatch.Visible = filter != "" && first == null;
    if (noMatch.Visible) { foreach (var p in pages) p.Value.Visible = false; noMatch.BringToFront(); return; }
    if (filter == "") { ShowPage(lastPage); return; }
    bool currentHas = pages.ContainsKey(lastPage) && navButtons.ContainsKey(lastPage) && navButtons[lastPage].Visible;
    ShowPage(currentHas ? lastPage : first);
  }

  void ShowPage(string name) {
    lastPage = name;
    noMatch.Visible = false;
    foreach (var p in pages) p.Value.Visible = p.Key == name;
    foreach (var b in navButtons) {
      bool on = b.Key == name;
      b.Value.BackColor = on ? Theme.Accent : Theme.Panel;
      b.Value.Font = Theme.Font(10.5f, on ? FontStyle.Bold : FontStyle.Regular);
    }
  }

  Control StreamerSection() {
    var box = Section("\uD83D\uDCFA  Streamer mode", 600);
    var pointer = Note("Turn streamer mode on or off with the button next to the search bar.", 16, 42);
    box.Controls.Add(pointer);
    var intro = Note("When you start a game from Netbeast, your stream's category switches to that game automatically. When the game closes, it switches to the category you pick below.", 38, 66, 430);
    intro.Height = 54;
    box.Controls.Add(intro);

    // platforms
    box.Controls.Add(new Label { Text = "Platforms", AutoSize = true, Location = new Point(16, 124), ForeColor = Theme.Dim, Font = Theme.Font(9, FontStyle.Bold) });
    var test = Theme.FlatButton("Test connections", 126, 26); test.TextAlign = ContentAlignment.MiddleCenter; test.Padding = Padding.Empty; test.BackColor = Theme.PanelHi; test.Location = new Point(330, 118);
    var testNote = new Label { AutoSize = false, AutoEllipsis = true, Size = new Size(232, 18), Location = new Point(92, 124), ForeColor = Theme.Dim, Font = Theme.Font(9), UseMnemonic = false };
    box.Controls.Add(test); box.Controls.Add(testNote);
    var rows = new List<Action>(); var health = new ToolTip();
    box.Disposed += delegate { health.Dispose(); };
    int y = 152;
    Func<string, bool, Action<bool>, Func<bool>, Func<string>, Action, Action, int> row = (name, ticked, tick, connected, who, connect, disconnect) => {
      var cb = new CheckBox { Text = name, Checked = ticked, AutoSize = true, Location = new Point(16, y + 4), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold), Cursor = Cursors.Hand };
      cb.CheckedChanged += delegate { tick(cb.Checked); Settings.Save(); };
      var st = new Label { AutoSize = false, AutoEllipsis = true, Size = new Size(222, 20), Location = new Point(120, y + 7), ForeColor = Theme.Dim, UseMnemonic = false };
      var b = Theme.FlatButton("", 110, 30);
      b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; b.Location = new Point(346, y);
      Action show = () => {
        bool c = connected(), lost = StreamHealth.IsLost(name); var r = StreamHealth.Last(name);
        bool ok = c && r != null && r.State == StreamHealth.State.Ok, unsure = c && r != null && r.State == StreamHealth.State.Unknown;
        st.Text = lost ? "\u26A0 Signed out \u2014 reconnect it" : !c ? "Not connected" : unsure ? "? Couldn\u2019t test it just now" : "\u2714 " + who() + (ok ? " \u2014 working" : "");
        st.ForeColor = lost || unsure ? Color.FromArgb(255, 190, 120) : ok ? Color.FromArgb(90, 220, 140) : Theme.Dim;
        health.SetToolTip(st, unsure ? (r.Note.StartsWith(name) ? "" : name + " ") + r.Note.TrimEnd('.') + ". You\u2019re still signed in." : "");
        b.Text = c ? "Disconnect" : lost ? "Reconnect" : "Connect\u2026"; b.BackColor = c ? Theme.PanelHi : Theme.Accent;
      };
      show(); rows.Add(show);
      if (ReconnectOnOpen == name) { ReconnectOnOpen = null; Shown += delegate { BeginInvoke((Action)(() => { if (!connected()) b.PerformClick(); })); }; }
      b.Click += delegate { if (connected()) { disconnect(); StreamHealth.Forget(name); } else { connect(); if (connected()) { StreamHealth.Forget(name); cb.Checked = true; StreamerMode.EnsureIdle(); } } show(); };
      box.Controls.Add(cb); box.Controls.Add(st); box.Controls.Add(b);
      y += 38; return y;
    };
    row("Twitch", Settings.StreamTwitch, v => Settings.StreamTwitch = v, () => TwitchStream.Connected, () => TwitchStream.Login, () => ConnectPlatform("Twitch"), TwitchStream.Disconnect);
    row("Kick", Settings.StreamKick, v => Settings.StreamKick = v, () => KickStream.Connected, () => KickStream.Login, () => ConnectPlatform("Kick"), KickStream.Disconnect);
    row("Rumble", Settings.StreamRumble, v => Settings.StreamRumble = v, () => RumbleStream.Connected, () => RumbleStream.Login, () => RumbleConnect.Run(this), RumbleStream.Disconnect);
    { // TikTok goes through StreamElements SE.Live (no sign-in here)
      var cb = new CheckBox { Text = "TikTok", Checked = Settings.StreamTikTok, AutoSize = true, Location = new Point(16, y + 4), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold), Cursor = Cursors.Hand };
      cb.CheckedChanged += delegate { Settings.StreamTikTok = cb.Checked; Settings.Save(); };
      bool found = !Program.Linux && SELiveTikTok.Found;
      var st = new Label { AutoSize = true, Location = new Point(120, y + 7), ForeColor = found ? Theme.Dim : Color.FromArgb(255, 190, 120), UseMnemonic = false,
        Text = found ? "\u2714 through StreamElements SE.Live" : "\u2013 StreamElements SE.Live needs to be installed" };
      box.Controls.Add(cb); box.Controls.Add(st);
      if (!found) {
        var get = new LinkLabel { Text = "Get StreamElements SE.Live", AutoSize = true, Location = new Point(132, y + 29), LinkColor = Theme.Cyan, ActiveLinkColor = Color.White };
        get.LinkClicked += delegate { Program.Try(() => Program.Open("https://streamelements.com/obslive")); };
        box.Controls.Add(get);
        y += 22;
      }
      y += 38;
    }
    row("YouTube", Settings.StreamYouTube, v => Settings.StreamYouTube = v, () => YouTubeStream.Connected, () => YouTubeStream.Login, () => ConnectPlatform("YouTube"), YouTubeStream.Disconnect);
    box.Controls.Add(Note("YouTube has no per-game categories that other apps can set, so there it switches between Gaming and the closest YouTube category.", 16, y + 2, 440));
    y += 40;
    var tiktokNote = Note("TikTok: Netbeast sets the category in SE.Live for your next Go Live. The first time you play a game, pick its TikTok category in SE.Live and Netbeast remembers it.", 16, y - 2, 440);
    tiktokNote.Height = 52;
    box.Controls.Add(tiktokNote);
    y += 56;

    // testing the connections (nothing on the stream is changed)
    Action showTest = () => {
      foreach (var r in rows) r();
      test.Text = StreamHealth.Checking ? "Testing\u2026" : "Test connections";
      var on = StreamHealth.Platforms.Where(p => StreamHealth.Connected(p) || StreamHealth.IsLost(p)).ToList();
      var lost = on.Where(StreamHealth.IsLost).ToList(); var tested = on.Select(StreamHealth.Last).Where(r => r != null).ToList();
      testNote.Text = StreamHealth.Checking ? "Asking each platform\u2026" : on.Count == 0 ? "Connect a platform first" : lost.Count > 0 ? StreamHealth.Names(lost) + (lost.Count == 1 ? " needs reconnecting" : " need reconnecting")
        : tested.Count < on.Count ? "" : tested.Any(r => r.State == StreamHealth.State.Unknown) ? "Some couldn\u2019t be tested \u2014 try again" : "All working (tested " + tested.Min(r => r.At).ToShortTimeString() + ")";
      testNote.ForeColor = lost.Count > 0 ? Color.FromArgb(255, 190, 120) : Theme.Dim;
    };
    Action checkedNow = () => Program.Try(() => BeginInvoke((Action)(() => { if (!box.IsDisposed) showTest(); })));
    StreamHealth.Changed += checkedNow; box.Disposed += delegate { StreamHealth.Changed -= checkedNow; };
    test.Click += delegate { StreamHealth.Run(); showTest(); };
    showTest();

    // category when not playing
    box.Controls.Add(new Label { Text = "What category do you want your stream in after the game closes?", UseMnemonic = false, AutoSize = true, Location = new Point(16, y), ForeColor = Color.White });
    var cat = new ComboBox { Location = new Point(16, y + 22), Width = 300, DropDownStyle = ComboBoxStyle.DropDown, BackColor = Theme.PanelHi, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
    cat.Items.AddRange(StreamerMode.IdleCategories);
    cat.Text = StreamerMode.IdleCategory;
    cat.TextChanged += delegate { Settings.StreamIdleCategory = cat.Text.Trim(); Settings.Save(); };
    box.Controls.Add(cat);
    var catNote = Note(TwitchStream.Connected ? "Twitch's categories: type to search." : "Connect Twitch to list all of its categories.", 326, y + 22, 140);
    catNote.Height = 36;
    box.Controls.Add(catNote);
    // with Twitch connected, the list comes from Twitch itself: its most watched categories, then a search as you type
    var searchTimer = new Timer { Interval = 450 };
    int searchRound = 0;
    Action<string> fill = query => {
      if (!TwitchStream.Connected) return;
      int mine = ++searchRound;
      System.Threading.ThreadPool.QueueUserWorkItem(delegate {
        System.Collections.Generic.List<string> names = null;
        try { names = TwitchStream.CategoryNames(query); } catch { }
        if (names == null || names.Count == 0) return;
        Program.Try(() => BeginInvoke((Action)(() => {
          if (mine != searchRound || cat.IsDisposed) return;
          var typed = cat.Text; int caret = cat.SelectionStart;
          cat.BeginUpdate();
          cat.Items.Clear();
          if (string.IsNullOrWhiteSpace(query)) cat.Items.AddRange(StreamerMode.IdleCategories);    // the usual non-game ones first
          foreach (var n in names) if (!cat.Items.Contains(n)) cat.Items.Add(n);
          cat.EndUpdate();
          cat.Text = typed; cat.SelectionStart = Math.Min(caret, typed.Length); cat.SelectionLength = 0;
          if (!string.IsNullOrWhiteSpace(query) && cat.Focused) { cat.DroppedDown = true; Cursor.Current = Cursors.Default; cat.Text = typed; cat.SelectionStart = Math.Min(caret, typed.Length); }
        })));
      });
    };
    cat.TextUpdate += delegate { searchTimer.Stop(); searchTimer.Start(); };
    searchTimer.Tick += delegate { searchTimer.Stop(); fill(cat.Text); };
    cat.HandleDestroyed += delegate { searchTimer.Dispose(); };
    fill("");
    y += 62;

    // optional title change
    var titles = Check("Also change the stream title", Settings.StreamChangeTitle, y);
    box.Controls.Add(titles);
    var playing = new TextBox { Location = new Point(38, y + 30), Width = 418, BackColor = Theme.PanelHi, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Text = Settings.StreamPlayingTitle, MaxLength = 140 };
    var idle = new TextBox { Location = new Point(38, y + 62), Width = 418, BackColor = Theme.PanelHi, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Text = Settings.StreamIdleTitle, MaxLength = 140 };
    Theme.Placeholder(playing, "Title while playing ({game} = the game's name)");
    Theme.Placeholder(idle, "Title when not playing");
    Action showTitles = () => { playing.Enabled = idle.Enabled = titles.Checked; };
    showTitles();
    titles.CheckedChanged += delegate { Settings.StreamChangeTitle = titles.Checked; Settings.Save(); showTitles(); };
    playing.TextChanged += delegate { Settings.StreamPlayingTitle = playing.Text; Settings.Save(); };
    idle.TextChanged += delegate { Settings.StreamIdleTitle = idle.Text; Settings.Save(); };
    box.Controls.Add(playing); box.Controls.Add(idle);
    y += 100;

    var live = Check("Twitch: only change it while I'm live", Settings.StreamOnlyLive, y);
    live.CheckedChanged += delegate { Settings.StreamOnlyLive = live.Checked; Settings.Save(); };
    box.Controls.Add(live);
    y += 28;
    var hide = Check("Hide my town and friends' names while OBS is open", Settings.StreamPrivate, y); new ToolTip().SetToolTip(hide, "Also Streamlabs, XSplit, TikTok LIVE Studio and others. Only while streamer mode is on.");
    hide.CheckedChanged += delegate { Settings.StreamPrivate = hide.Checked; Settings.Save(); OnAir.Tell(); };
    box.Controls.Add(hide);
    var now = Theme.FlatButton("Switch category now", 180, 32);
    now.TextAlign = ContentAlignment.MiddleCenter; now.Padding = Padding.Empty; now.BackColor = Theme.PanelHi; now.Location = new Point(16, y + 34);
    now.Click += delegate {
      StreamerMode.Switch(null);
      MessageBox.Show(this, "Asked your connected platforms to switch to " + StreamerMode.IdleCategory + ". The result shows in the bar at the bottom of Netbeast.", "Streamer mode");
    };
    box.Controls.Add(now);
    box.Controls.Add(Note("Sign-ins are kept encrypted for your account on this PC.", 206, y + 40, 260));
    box.Height = y + 84;
    // the platform setup below is greyed out while streamer mode is off (toggle it in Settings -> Plugins)
    Action follow = () => {
      bool sm = Settings.StreamerMode;
      foreach (Control c in box.Controls) {
        if (c == pointer || c == intro) continue;
        c.Enabled = sm;
        var b = c as Button;                           // coloured buttons fade too
        if (b != null && !sm && !(b.Tag is Color)) { b.Tag = b.BackColor; b.BackColor = Theme.PanelHi; }
        else if (b != null && sm && b.Tag is Color) { b.BackColor = (Color)b.Tag; b.Tag = null; }
      }
    };
    follow();
    return box;
  }

  // OBS and the clip button (Windows)
  Control ClipSection() {
    var box = Section("\u2702  OBS and clips", 330);
    box.Controls.Add(new Label { Text = "OBS Studio", AutoSize = true, Location = new Point(16, 46), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold) });
    var state = new Label { Location = new Point(16, 72), Size = new Size(446, 38), ForeColor = Theme.Dim, UseMnemonic = false }; var link = Theme.FlatButton("", 110, 30); link.TextAlign = ContentAlignment.MiddleCenter; link.Padding = Padding.Empty; link.Location = new Point(346, 40);
    Action show = () => { state.Text = Settings.ObsOn ? "\u2714 Connected. Netbeast can save clips and change scenes. Pick a scene for a game: right-click it \u2192 Manage \u2192 Stream setup." : "Not connected. For saving clips with OBS and changing its scene with the game."; state.ForeColor = Theme.Dim; link.Text = Settings.ObsOn ? "Disconnect" : "Connect"; link.BackColor = Settings.ObsOn ? Theme.PanelHi : Theme.Accent; }; show();
    link.Click += delegate {
      if (Settings.ObsOn) { Settings.ObsOn = false; Settings.Save(); show(); return; } link.Enabled = false; state.ForeColor = Theme.Dim; state.Text = "Asking OBS\u2026";
      System.Threading.ThreadPool.QueueUserWorkItem(delegate { string why = null; try { using (new Obs()) { } } catch (Exception x) { why = x.Message; } Program.Try(() => BeginInvoke((Action)(() => { if (box.IsDisposed) return; link.Enabled = true; if (why == null) { Settings.ObsOn = true; Settings.Save(); show(); } else { state.Text = why; state.ForeColor = Color.FromArgb(255, 190, 120); } }))); });
    };
    box.Controls.Add(state); box.Controls.Add(link);
    var on = Check("Clip button: press a key to keep what just happened", Settings.ClipOn, 122); box.Controls.Add(on);
    var key = new KeyBox(Settings.ClipKey, false) { Location = new Point(38, 154), Width = 150 }; box.Controls.Add(key);
    var taken = new Label { Location = new Point(198, 158), Size = new Size(264, 20), ForeColor = Color.FromArgb(255, 190, 120), Font = Theme.Font(9) }; box.Controls.Add(taken);
    Action keys = () => { key.Enabled = Settings.ClipOn; taken.Text = Settings.ClipOn && Clips.KeyTaken ? "Another app uses that key. Pick another." : ""; }; keys();
    on.CheckedChanged += delegate { Settings.ClipOn = on.Checked; Settings.Save(); Clips.Tell(); keys(); }; key.Picked += n => { Settings.ClipKey = n; Settings.Save(); Clips.Tell(); keys(); };
    var what = Note("Works in any game. Live on Twitch: makes a clip there. OBS connected: saves its replay buffer, and marks the spot in a Hybrid MP4 recording. Every press is also written down with the time and game, so you can find it later.", 38, 190, 424); what.Height = 68; box.Controls.Add(what);
    var list = Theme.FlatButton("Open my moments", 160, 32); list.TextAlign = ContentAlignment.MiddleCenter; list.Padding = Padding.Empty; list.BackColor = Theme.PanelHi; list.Location = new Point(38, 270);
    list.Click += delegate { if (System.IO.File.Exists(Clips.List)) Program.Try(() => Program.Open(Clips.List)); else MessageBox.Show(this, "Nothing here yet. Press " + Settings.ClipKey + " while you play.", "My moments"); }; box.Controls.Add(list);
    return box;
  }

  // Connecting a platform: Twitch and YouTube sign in with a code (no keys), Kick through the browser with the person's own app keys
  void ConnectPlatform(string platform) {
    bool own = false, wrong = false;
    // no keys to enter: Netbeast's own apps sign in with a code
    if (platform == "Twitch" && TwitchStream.BuiltInClientId != "") { if (TwitchConnect.Run(this, TwitchStream.BuiltInClientId, out own) || !own) return; }
    if (platform == "YouTube" && YouTubeStream.BuiltInClientId != "" && YouTubeStream.BuiltInSecret != "") {
      string id = YouTubeStream.BuiltInClientId, secret = YouTubeStream.BuiltInSecret;
      if (CodeConnect.Run(this, "YouTube", "google.com/device", "https://www.google.com/device",
            "Google will say Netbeast can manage your YouTube account. It only changes your live stream's category.",
            () => YouTubeStream.Begin(id), d => YouTubeStream.Poll(id, secret, d), out own, out wrong, true)) return;
      if (wrong) { using (var wait = new BrowserWait(platform, id, secret)) wait.ShowDialog(this); return; }   // a Desktop-type app: browser sign-in
      if (!own) return;
    }
    using (var d = new PlatformKeys(platform)) {
      if (d.ShowDialog(this) != DialogResult.OK) return;
      if (platform == "Twitch") { TwitchConnect.Run(this, d.Id); return; }
      using (var wait = new BrowserWait(platform, d.Id, d.Secret)) wait.ShowDialog(this);
    }
  }

  Control IgdbSection() {
    var box = Section("\uD83D\uDCDA  IGDB game details", 268);
    var state = new Label { AutoSize = true, Location = new Point(16, 42), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold) };
    var note = Note("Adds descriptions, release dates, ratings and cover art from IGDB.com (right-click a game \u2192 Game info), plus covers for games that have none. "
      + "IGDB needs free Twitch developer keys: in the Twitch developer console, register an application (redirect URL http://localhost, category Application Integration), then paste its Client ID and a new Client Secret below.", 16, 66, 450);
    note.Height = 96;
    var keysLink = new LinkLabel { Text = "Open the Twitch developer console", AutoSize = true, Location = new Point(16, 168), LinkColor = Theme.Cyan, ActiveLinkColor = Color.White };
    keysLink.LinkClicked += delegate { Program.Try(() => Program.Open(Igdb.KeysPage)); };
    var id = new TextBox { Location = new Point(16, 196), Width = 200, BackColor = Theme.PanelHi, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    var key = new TextBox { Location = new Point(224, 196), Width = 130, BackColor = Theme.PanelHi, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = true };
    Theme.Placeholder(id, "Client ID"); Theme.Placeholder(key, "Client Secret");
    var save = Theme.FlatButton("", 100, 30);
    save.TextAlign = ContentAlignment.MiddleCenter; save.Padding = Padding.Empty; save.Location = new Point(362, 194);
    var error = Note("", 16, 230, 450); error.Height = 30; error.ForeColor = Color.FromArgb(255, 140, 140);
    Action show = () => {
      bool on = Igdb.Ready;
      state.Text = on ? "\u2714 Connected to IGDB" : "Not connected";
      id.Visible = key.Visible = !on;
      save.Text = on ? "Disconnect" : "Connect";
      save.BackColor = on ? Theme.PanelHi : Theme.Accent;
      save.Location = on ? new Point(16, 196) : new Point(362, 194);
    };
    show();
    save.Click += delegate {
      error.Text = "";
      if (Igdb.Ready) { Igdb.ClearKeys(); show(); return; }
      save.Enabled = false; state.Text = "Checking the keys with Twitch\u2026";
      string i = id.Text, k = key.Text;
      System.Threading.ThreadPool.QueueUserWorkItem(delegate {
        var problem = Igdb.SetKeys(i, k);
        Program.Try(() => BeginInvoke((Action)(() => {
          save.Enabled = true;
          if (problem != null) error.Text = problem; else { key.Text = ""; launchersChanged = true; }   // rescan so covers get filled in
          show();
        })));
      });
    };
    box.Controls.AddRange(new Control[] { state, note, keysLink, id, key, save, error });
    return box;
  }

  // Linux: what runs the Windows games
  Control LinuxSection() {
    var all = LinuxRunner.All(); var box = Section("\uD83D\uDC27  Windows games on Linux", all.Count == 0 ? 116 : 148);
    var note = Note(all.Count == 0 ? LinuxRunner.Missing : "Epic\u2019s games, and GOG\u2019s that have no Linux version, are run with this. If a game doesn\u2019t start, try another one.", 16, 42, 448); note.Height = 52; box.Controls.Add(note); if (all.Count == 0) return box;
    var pick = new ComboBox { Location = new Point(16, 100), Width = 300, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.PanelHi, ForeColor = Color.White, FlatStyle = FlatStyle.Flat }; pick.Items.Add("Best one here (" + all[0].Name + ")"); foreach (var r in all) pick.Items.Add(r.Name);
    pick.SelectedIndex = all.FindIndex(r => r.Name == Settings.LinuxRunner) + 1; pick.SelectedIndexChanged += delegate { Settings.LinuxRunner = pick.SelectedIndex > 0 ? all[pick.SelectedIndex - 1].Name : ""; Settings.Save(); }; box.Controls.Add(pick); return box;
  }

  Control EpicSection() {
    var box = Section("\uD83C\uDFAE  Epic Games", 196);
    var direct = Check("Start Epic games without the Epic Games Launcher", Settings.EpicDirect, 42);
    direct.CheckedChanged += delegate { Settings.EpicDirect = direct.Checked; Settings.Save(); };
    box.Controls.Add(direct); if (Program.Linux) direct.Visible = false;
    var note = Note(Program.Linux ? "Sign in to see the Epic games you own, and install and play them without Heroic. Games with an anti-cheat that doesn\u2019t allow Linux, like Fortnite, can\u2019t be played." : "Games Epic allows offline start straight away. Games that need online sign-in also need you signed in below. If a game can't start this way, the Epic launcher is used. Fortnite always uses the Epic launcher.", 38, 68, 440);
    note.Height = 50; if (Program.Linux) note.SetBounds(16, 44, 448, 66);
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
      if (EpicAccount.SignedIn) EpicAccount.SignOut(); else { EpicSignIn.Open(this); StoreOwned.AskAgain(); }
      show(); launchersChanged = true;
    };
    box.Controls.Add(who); box.Controls.Add(button);
    return box;
  }

  // EA and Ubisoft: only for seeing the games you own there. Playing them works without this
  Control OwnedSection(string store, string name) {
    var box = Section("\u2601  " + name, 150);
    var note = Note(store == "Amazon" ? "Sign in to see the games you\u2019ve claimed with Prime Gaming, and install and play them without Amazon\u2019s launcher. You sign in on Amazon\u2019s own page." : "Sign in to see the " + name + " games you own but haven't installed. You sign in on " + name + "'s own page; Netbeast only gets the list of games.", 16, 42, 450); note.Height = 40; box.Controls.Add(note);
    var who = new Label { AutoSize = true, Location = new Point(16, 102), ForeColor = Color.White, Font = Theme.Font(10, FontStyle.Bold) };
    var main = Theme.FlatButton("", 130, 34); main.TextAlign = ContentAlignment.MiddleCenter; main.Padding = Padding.Empty; main.Location = new Point(330, 94);
    var outB = Theme.FlatButton("Sign out", 90, 34); outB.TextAlign = ContentAlignment.MiddleCenter; outB.Padding = Padding.Empty; outB.BackColor = Theme.PanelHi; outB.Location = new Point(232, 94);
    Action show = () => { bool on = StoreOwned.Has(store); int n = StoreOwned.Count(store); who.Text = on ? n + (n == 1 ? " game found" : " games found") : "Not signed in"; main.Text = on ? "Refresh list" : "Sign in\u2026"; main.BackColor = on ? Theme.PanelHi : Theme.Accent; outB.Visible = on; };
    show(); main.Click += delegate { StoreSignInWindow.Open(this, store); show(); }; outB.Click += delegate { StoreSignInWindow.SignOut(store); show(); };
    box.Controls.AddRange(new Control[] { who, main, outB }); return box;
  }

  Control GogSection() {
    var box = Section("\uD83D\uDCBF  GOG", 184);
    var note = Note(Program.Linux ? "Sign in to see the GOG games you own, and install and play them right here. When GOG has a Linux version, you get that one." : "GOG games are DRM-free, so Netbeast starts the ones you've installed directly \u2014 no GOG Galaxy needed. Sign in to also see every game you own on GOG; the ones you haven't installed are marked and open on GOG to install.", 16, 42, 450);
    note.Height = 64;
    box.Controls.Add(note);
    var who = new Label { AutoSize = true, Location = new Point(16, 128), ForeColor = Color.White, Font = Theme.Font(10, FontStyle.Bold) };
    var button = Theme.FlatButton("", 150, 34);
    button.TextAlign = ContentAlignment.MiddleCenter; button.Padding = Padding.Empty; button.Location = new Point(310, 120);
    Action show = () => {
      bool signedIn = GogAccount.SignedIn;
      who.Text = signedIn ? (GogAccount.DisplayName != "" ? "Signed in as " + GogAccount.DisplayName : "Signed in to GOG") : "Not signed in to GOG";
      button.Text = signedIn ? "Sign out" : "Sign in to GOG\u2026";
      button.BackColor = signedIn ? Theme.PanelHi : Theme.Accent;
    };
    show();
    button.Click += delegate {
      if (GogAccount.SignedIn) GogAccount.SignOut(); else GogSignIn.Open(this);
      show(); launchersChanged = true;
    };
    box.Controls.Add(who); box.Controls.Add(button);
    return box;
  }

  Control DiscordSection() {
    var box = Section("\uD83C\uDFAE  Discord", 442);
    var about = Note("Shows \u201CPlaying <game>\u201D on your Discord profile while you play. You don\u2019t need the Discord app: link your account once, on Discord\u2019s own page, with the same sign-in as Discord inside Netbeast. When the Discord app is open, Netbeast uses that instead. Turn it on or off in Settings \u2192 Plugins.", 16, 42, 450);
    about.Height = 66; box.Controls.Add(about);
    var state = new Label { Location = new Point(16, 116), Size = new Size(286, 40), Font = Theme.Font(9.5f, FontStyle.Bold), UseMnemonic = false };
    var link = Theme.FlatButton("", 150, 34); link.TextAlign = ContentAlignment.MiddleCenter; link.Padding = Padding.Empty; link.Location = new Point(310, 114);
    box.Controls.Add(state); box.Controls.Add(link);
    Action show = () => {
      bool can = DiscordLink.Possible, on = DiscordLink.Linked, busy = DiscordLink.Linking;
      state.Text = DiscordLink.InBrowser ? "Approve it on Discord\u2019s page in your browser\u2026" : busy ? "Linking\u2026" : DiscordLink.Problem != "" ? DiscordLink.Problem : on ? (Settings.DiscordRpc ? "Linked to Discord" : "Linked, but turned off in Plugins") : can ? "Not linked to Discord" : "This copy of Netbeast needs the Discord app";
      state.ForeColor = !busy && DiscordLink.Problem != "" ? Theme.Gold : Color.White;
      link.Visible = can || on; link.Text = busy ? "Cancel" : on ? "Unlink" : "Link Discord\u2026"; link.BackColor = busy || on ? Theme.PanelHi : Theme.Accent;
    };
    show();
    Action heard = () => Program.Try(() => { if (box.IsHandleCreated && !box.IsDisposed) box.BeginInvoke((Action)(() => { if (!box.IsDisposed) show(); })); });
    DiscordLink.Changed += heard; box.Disposed += delegate { DiscordLink.Changed -= heard; };
    link.Click += delegate { if (DiscordLink.Linking) DiscordLink.Cancel(); else if (DiscordLink.Linked) DiscordLeave.Unlink(this); else DiscordLinkPage.Link(this); show(); };

    var idle = Check("Show Netbeast when no game is running", Settings.DiscordIdle, 166);
    idle.CheckedChanged += delegate { Settings.DiscordIdle = idle.Checked; Settings.Save(); Discord.Again(); };
    box.Controls.Add(idle);

    var idLabel = new Label { Text = "Your own Discord app ID (optional \u2014 Netbeast has its own):", AutoSize = true, Location = new Point(16, 208), ForeColor = Theme.Dim, Font = Theme.Font(8.5f) };
    var id = new TextBox { Location = new Point(16, 230), Width = 252, BackColor = Theme.PanelHi, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    if (Settings.DiscordAppId != "") id.Text = Settings.DiscordAppId; else Theme.Placeholder(id, "Leave empty to use Netbeast\u2019s");
    id.Leave += delegate { var was = Discord.AppId; Settings.DiscordAppId = System.Text.RegularExpressions.Regex.IsMatch(id.Text.Trim(), @"^\d{15,22}$") ? id.Text.Trim() : ""; Settings.Save(); if (was != Discord.AppId) { DiscordLink.Reset(); Discord.Again(); } show(); };
    var portal = Theme.FlatButton("Open Developer Portal", 180, 30);
    portal.TextAlign = ContentAlignment.MiddleCenter; portal.Padding = Padding.Empty; portal.BackColor = Theme.PanelHi; portal.Location = new Point(280, 229);
    portal.Click += delegate { Program.Try(() => Program.Open("https://discord.com/developers/applications")); };
    box.Controls.AddRange(new Control[] { idLabel, id, portal });

    var announce = Check("\u201CNow playing\u201D to a channel", Settings.DiscordAnnounce, 284);
    announce.CheckedChanged += delegate { Settings.DiscordAnnounce = announce.Checked; Settings.Save(); };
    box.Controls.Add(announce);
    box.Controls.Add(Note("Posts \u201C\uD83C\uDFAE Now playing: <game>\u201D to a Discord channel when you start a game (and when you finish), using a channel webhook.", 38, 310, 430));
    var hookLabel = new Label { Text = "Channel webhook URL:", AutoSize = true, Location = new Point(38, 364), ForeColor = Theme.Dim, Font = Theme.Font(8.5f) };
    var hook = new TextBox { Location = new Point(38, 386), Width = 420, BackColor = Theme.PanelHi, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    if (Settings.DiscordAnnounceWebhook != "") hook.Text = Settings.DiscordAnnounceWebhook; else Theme.Placeholder(hook, "https://discord.com/api/webhooks/\u2026");
    hook.Leave += delegate { Settings.DiscordAnnounceWebhook = hook.Text.Trim(); Settings.Save(); };
    box.Controls.AddRange(new Control[] { hookLabel, hook });
    return box;
  }

  // Cloud save: a folder that OneDrive, Dropbox, Google Drive or similar keeps the same on every PC
  static List<string[]> drivesFound; static bool? helperSetUp;

  // Finds something out in the background and hands it to the window, if it's still open
  void Later<T>(Func<T> find, Action<T> then) {
    Action go = () => System.Threading.ThreadPool.QueueUserWorkItem(delegate {
      T got; try { got = find(); } catch { return; }
      Program.Try(() => BeginInvoke((Action)(() => { if (!IsDisposed) Program.Try(() => then(got)); })));
    });
    if (IsHandleCreated) go(); else { EventHandler once = null; once = delegate { HandleCreated -= once; go(); }; HandleCreated += once; }
  }

  Control CloudSection() {
    var box = Section("\u2601  Backup & cloud save", 330);
    Func<string, int, Label> head = (text, y) => new Label { Text = text, AutoSize = true, Location = new Point(16, y), ForeColor = Color.White, Font = Theme.Font(10, FontStyle.Bold) };
    box.Controls.Add(head("Cloud save", 42));
    var about = Note("Keeps your settings, collections, ratings, notes and playtime the same on all your PCs, through a folder you already sync (OneDrive, Dropbox, Google Drive\u2026). Sign-ins, game folders, launch options and this PC\u2019s microphone and display settings are never copied.", 16, 64, 450);
    about.Height = 66; box.Controls.Add(about);
    var state = new Label { Location = new Point(16, 132), Size = new Size(450, 52), Font = Theme.Font(9.5f), UseMnemonic = false, AutoEllipsis = true }; box.Controls.Add(state);
    var first = Theme.FlatButton("", 212, 34); first.TextAlign = ContentAlignment.MiddleCenter; first.Padding = Padding.Empty; first.Location = new Point(16, 186);
    var second = Theme.FlatButton("", 160, 34); second.TextAlign = ContentAlignment.MiddleCenter; second.Padding = Padding.Empty; second.BackColor = Theme.PanelHi; second.Location = new Point(236, 186);
    box.Controls.Add(first); box.Controls.Add(second);
    var drives = drivesFound ?? new List<string[]>();            // looked up in the background: a drive that's asleep can take seconds to answer
    Action show = delegate {
      first.BackColor = Theme.Accent; first.Visible = CloudSave.On || drives.Count > 0; second.Left = first.Visible ? 236 : 16;
      if (CloudSave.On) {
        bool bad = CloudSave.Note != "";
        state.ForeColor = bad ? Color.FromArgb(255, 180, 90) : Color.FromArgb(120, 220, 140);
        state.Text = (bad ? "\u26A0 " + CloudSave.Note.TrimEnd('.') + "." : "\u2714 On" + (CloudSave.LastSaved > DateTime.MinValue ? ", last saved " + CloudSave.LastSaved.ToString("HH:mm") : "")) + "\n" + CloudSave.Folder;
        first.Text = "Sync now"; second.Text = "Turn off";
      } else {
        state.ForeColor = Theme.Dim; state.Text = "Off. Pick the same folder on each PC.";
        if (drives.Count > 0) first.Text = "Use my " + drives[0][0]; second.Text = "Choose a folder\u2026";
      }
    };
    Action<string> connect = dir => {
      try {
        Settings.Save(); string how = "";
        if (CloudSave.Existing(dir) > 0) {
          var a = MessageBox.Show(this, "There\u2019s already a Netbeast cloud save in this folder.\n\nYes: use the settings from the cloud save on this PC.\nNo: keep this PC\u2019s settings, and use them on your other PCs.\n\nEither way, collections, notes and playtime from both are kept. Netbeast restarts to finish.", "Cloud save", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
          if (a == DialogResult.Cancel) return;
          how = a == DialogResult.Yes ? "cloud" : "pc";
        }
        CloudSave.Connect(dir, how);
        if (how != "") { Settings.Frozen = true; Program.Restart(); return; }
        show();
      } catch (Exception x) { MessageBox.Show(this, "Netbeast couldn\u2019t save to that folder: " + x.Message, "Cloud save", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    };
    first.Click += delegate {
      if (!CloudSave.On) { connect(drives[0][1]); return; }
      first.Enabled = false; state.ForeColor = Theme.Dim; state.Text = "Syncing\u2026"; Settings.Save();
      System.Threading.ThreadPool.QueueUserWorkItem(delegate {
        bool news = false; Program.Try(() => { CloudSave.Push(); news = CloudSave.NewsWaiting(); });
        Program.Try(() => BeginInvoke((Action)(() => {
          first.Enabled = true; show();
          if (news && MessageBox.Show(this, "There are newer changes from another PC. Restart Netbeast now to bring them in?", "Cloud save", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Program.Restart();
        })));
      });
    };
    second.Click += delegate {
      if (CloudSave.On) {
        if (MessageBox.Show(this, "Turn off cloud save on this PC?\n\nYour settings stay here, and the files in the cloud folder stay for your other PCs.", "Cloud save", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        CloudSave.Disconnect(); show(); return;
      }
      using (var d = new FolderBrowserDialog { Description = "Pick a folder that syncs to all your PCs", ShowNewFolderButton = true }) {
        if (drives.Count > 0) d.SelectedPath = drives[0][1];
        if (d.ShowDialog(this) == DialogResult.OK) connect(d.SelectedPath);
      }
    };
    box.Controls.Add(head("Backup file", 232));
    box.Controls.Add(Note("Everything in your library data and settings, in one file to keep or move to another PC. Games, saves and sign-ins aren\u2019t in it.", 16, 252, 450));
    var save = Theme.FlatButton("Back up to a file\u2026", 170, 32); save.TextAlign = ContentAlignment.MiddleCenter; save.Padding = Padding.Empty; save.BackColor = Theme.PanelHi; save.Location = new Point(16, 288); save.Click += delegate { BackupData.Save(this); };
    var restore = Theme.FlatButton("Restore from a file\u2026", 170, 32); restore.TextAlign = ContentAlignment.MiddleCenter; restore.Padding = Padding.Empty; restore.BackColor = Theme.PanelHi; restore.Location = new Point(194, 288); restore.Click += delegate { BackupData.Restore(this); };
    box.Controls.Add(save); box.Controls.Add(restore);
    if (!Program.Linux) {
      box.Height += 126; box.Controls.Add(head("Game saves", 340)); var games = Check("Sync game saves with Epic and GOG", Settings.StoreSaves, 362); games.CheckedChanged += delegate { Settings.StoreSaves = games.Checked; Settings.Save(); }; box.Controls.Add(games);
      var what = Note("For games Netbeast starts without their launcher, when you\u2019re signed in to the store. The save is fetched before the game starts and sent when you close it. This PC\u2019s save is copied to your save backups before it\u2019s replaced, and you\u2019re asked if both changed.", 38, 388, 432); what.Height = 66; box.Controls.Add(what);
    }
    show();
    Later(() => CloudSave.Drives(), found => { drivesFound = drives = found; if (first.Enabled) show(); });
    return box;
  }

  Control CrashSection() {
    var box = Section("\uD83D\uDC1E  Crash reports", 212);
    var on = Check("Send a crash report to the developer if Netbeast crashes", Settings.SendCrashReports, 42);
    on.CheckedChanged += delegate { Settings.SendCrashReports = on.Checked; Settings.Save(); };
    box.Controls.Add(on);
    var crashNote = Note("If Netbeast ever crashes it saves the details to crash.log and \u2014 with this on \u2014 sends them to the developer so it can be fixed. You're always shown what happened, and reports leave out your Windows user name.", 38, 68, 452); crashNote.Height = 50; box.Controls.Add(crashNote);
    var webLabel = new Label { Text = "Send to (Discord webhook URL) \u2014 optional, for your own builds:", AutoSize = true, Location = new Point(16, 132), ForeColor = Theme.Dim, Font = Theme.Font(8.5f) };
    var web = new TextBox { Location = new Point(16, 154), Width = 312, BackColor = Theme.PanelHi, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    if (Settings.CrashWebhook != "") web.Text = Settings.CrashWebhook; else Theme.Placeholder(web, "https://discord.com/api/webhooks/\u2026");
    web.Leave += delegate { Settings.CrashWebhook = web.Text.Trim(); Settings.Save(); };
    var view = Theme.FlatButton("View crash log", 132, 30);
    view.TextAlign = ContentAlignment.MiddleCenter; view.Padding = Padding.Empty; view.BackColor = Theme.PanelHi; view.Location = new Point(336, 153);
    view.Click += delegate { Program.Try(() => { if (System.IO.File.Exists(CrashReport.LogPath)) Program.Open(CrashReport.LogPath); else MessageBox.Show("No crashes have been logged \u2014 nice.", "Crash log", MessageBoxButtons.OK, MessageBoxIcon.Information); }); };
    box.Controls.AddRange(new Control[] { webLabel, web, view });
    return box;
  }

  Control HelperSection() {
    var box = Section("\uD83C\uDF21  CPU temperature and game FPS", 196);
    var state = new Label { AutoSize = true, Location = new Point(16, 42), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold) };
    var note = Note("", 16, 66, 450); note.Height = 68;
    var button = Theme.FlatButton("", 150, 36);
    button.TextAlign = ContentAlignment.MiddleCenter; button.Padding = Padding.Empty; button.Location = new Point(16, 142);
    var start = Theme.FlatButton("Start now", 120, 36);
    start.TextAlign = ContentAlignment.MiddleCenter; start.Padding = Padding.Empty; start.Location = new Point(174, 142); start.BackColor = Theme.Accent;
    var credit = Note("Uses PawnIO by namazso (GPL-2.0) and its modules (LGPL-2.1).", 302, 146, 170); credit.Height = 50;
    Action draw = () => {
      if (helperSetUp == null) { state.Text = "Checking\u2026"; button.Visible = start.Visible = false; return; }
      bool setup = helperSetUp.Value, running = Sensor.Running; button.Visible = true;
      int t = Sensor.CpuTemp();
      state.Text = !setup ? "Off" : running ? (t >= 0 ? "On \u2014 CPU " + t + " \u00B0C" : "On \u2014 FPS only (the PawnIO driver isn't installed)") : "Set up \u2014 starting\u2026";
      note.Text = setup
        ? "Set up. A small helper reads your CPU's own sensor and game FPS, and Windows starts it automatically every time you sign in \u2014 no more permission prompts. Turn off to remove it."
        : "Windows doesn't share CPU temperature or game FPS with apps. Setting this up installs the free, signed PawnIO driver and adds a sign-in task so the helper starts on its own. Windows asks permission just this once; after that it's automatic, with no prompts.";
      button.Text = setup ? "Turn off" : "Set up (one time)";
      button.BackColor = setup ? Theme.PanelHi : Theme.Accent;
      start.Visible = setup && !running;
    };
    // (asking Windows about the sign-in task can be slow, most of all with a game running)
    Action show = () => { draw(); Later(() => Sensor.IsSetUp, yes => { helperSetUp = yes; draw(); }); };
    show();
    // One-time setup: Windows asks permission once, then the sign-in task runs the helper automatically forever.
    Action begin = () => {
      button.Enabled = start.Enabled = false;
      state.Text = "Waiting for permission\u2026";
      System.Threading.ThreadPool.QueueUserWorkItem(delegate {
        string message = null;
        try {
          int code = Sensor.Elevated("/setupsensor");
          if (code == 0) { Settings.CpuTemp = true; Settings.Save(); for (int i = 0; i < 60 && !Sensor.Running; i++) System.Threading.Thread.Sleep(500); }
          else message = "Setup didn't finish (code " + code + "). Please try again.";
        } catch (System.ComponentModel.Win32Exception x) { message = x.NativeErrorCode == 1223 ? "Permission wasn't given, so nothing was changed." : x.Message; }
        catch (Exception x) { message = x.Message; }
        Program.Try(() => BeginInvoke((Action)(() => {
          button.Enabled = start.Enabled = true; show();
          if (message != null) MessageBox.Show(this, message, "CPU temperature and game FPS", MessageBoxButtons.OK, MessageBoxIcon.Information);
        })));
      });
    };
    start.Click += delegate {                      // already set up: just start it for this session, no prompt
      start.Enabled = false;
      System.Threading.ThreadPool.QueueUserWorkItem(delegate {
        Program.Try(() => Sensor.EnsureSilent());
        Program.Try(() => BeginInvoke((Action)(() => { start.Enabled = true; show(); })));
      });
    };
    button.Click += delegate {
      if (helperSetUp != true) { begin(); return; }
      // turning off: stop the helper, delete the sign-in task, and remove the PawnIO driver if Netbeast installed it (Windows asks permission)
      button.Enabled = start.Enabled = false;
      state.Text = "Waiting for permission\u2026";
      System.Threading.ThreadPool.QueueUserWorkItem(delegate {
        string message = null;
        try { Sensor.Elevated("/remove-sensor"); Settings.CpuTemp = false; Settings.Save(); }
        catch (System.ComponentModel.Win32Exception x) { message = x.NativeErrorCode == 1223 ? "Permission wasn't given, so nothing was changed." : x.Message; }
        catch (Exception x) { message = x.Message; }
        Program.Try(() => BeginInvoke((Action)(() => {
          button.Enabled = start.Enabled = true; show();
          if (message != null) MessageBox.Show(this, message, "CPU temperature and game FPS", MessageBoxButtons.OK, MessageBoxIcon.Information);
        })));
      });
    };
    box.Controls.Add(state); box.Controls.Add(note); box.Controls.Add(button); box.Controls.Add(start); box.Controls.Add(credit);
    return box;
  }

  // Add-ons made by other people
  Control AddOnsSection() {
    var box = Section("\uD83E\uDDE9  Add-ons", 200);
    var about = Note("Made by other people: new stores, and more in a game\u2019s right-click menu. An add-on can run programs on your PC, so only use ones from people you trust.", 16, 42, 448); about.Height = 36; box.Controls.Add(about);
    var said = Note("", 16, 0, 448); box.Controls.Add(said); var rows = new List<Control>(); Action fill = null;
    var add = Theme.FlatButton("Add from a file\u2026", 150, 32); var folder = Theme.FlatButton("Open the folder", 140, 32); var how = Theme.FlatButton("Make your own", 140, 32);
    foreach (var b in new[] { add, folder, how }) { b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; b.BackColor = b == add ? Theme.Accent : Theme.PanelHi; box.Controls.Add(b); }
    fill = delegate {
      foreach (var r in rows) r.Dispose(); rows.Clear(); int y = 86;
      foreach (var x in AddOns.All()) {
        var a = x; bool on = a.On, bad = a.Problem != "", changed = !on && !bad && AddOns.Changed(a);
        var text = bad ? "Doesn\u2019t work: " + a.Problem : changed ? "Its files changed, so it was turned off. Turn it on again if you trust the change." : (a.About != "" ? a.About + " " : "") + a.Does + ".";
        const int room = 300; int tall = TextRenderer.MeasureText(text, Theme.Font(8), new Size(room, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2;
        var row = new Card { Location = new Point(14, y), Size = new Size(452, Math.Max(46, 25 + tall + 7)), BackColor = Theme.PanelHi };
        row.Controls.Add(new Label { Text = a.Name + (a.Version != "" ? "  " + a.Version : "") + (a.Author != "" ? "  by " + a.Author : ""), Location = new Point(12, 6), Size = new Size(room + 8, 18), AutoEllipsis = true, UseMnemonic = false, ForeColor = Color.White, Font = Theme.Font(9.5f, FontStyle.Bold) });
        row.Controls.Add(new Label { Text = text, Location = new Point(12, 25), Size = new Size(room + 8, tall), UseMnemonic = false, ForeColor = bad || changed ? Color.FromArgb(255, 190, 120) : Theme.Dim, Font = Theme.Font(8) });
        var sw = Theme.FlatButton(on ? "On" : "Off", 52, 28); sw.Location = new Point(324, (row.Height - 28) / 2); sw.BackColor = on ? Theme.Accent : Theme.Panel; sw.Enabled = !bad;
        var off = Theme.FlatButton("Remove", 64, 28); off.Font = Theme.Font(9); off.Location = new Point(382, (row.Height - 28) / 2); off.BackColor = Theme.Panel;
        foreach (var b in new[] { sw, off }) { b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; row.Controls.Add(b); }
        sw.Click += delegate {
          if (!on && MessageBox.Show(this, "Turn on " + a.Name + (a.Author != "" ? " by " + a.Author : "") + "?\n\n" + a.Does + "." + (a.Runs ? "\n\nIt runs its own program on your PC, with the same rights as you. Netbeast hasn\u2019t checked it. Only go on if you trust who made it." : ""), "Turn on an add-on", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
          try { AddOns.Allow(a, !on); } catch (Exception e) { MessageBox.Show(this, e.Message, "Add-ons"); }
          if (a.Store != "") said.Text = "Restart Netbeast to see the change in your stores."; launchersChanged = true; BeginInvoke((Action)(() => { if (!box.IsDisposed) fill(); }));
        };
        off.Click += delegate { if (MessageBox.Show(this, "Remove " + a.Name + "?\n\nIts files are deleted. Your games stay.", "Remove an add-on", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return; try { AddOns.Remove(a); } catch (Exception e) { MessageBox.Show(this, "Couldn\u2019t remove it: " + e.Message, "Add-ons"); } launchersChanged = true; BeginInvoke((Action)(() => { if (!box.IsDisposed) fill(); })); };
        box.Controls.Add(row); rows.Add(row); y += row.Height + 8;
      }
      if (rows.Count == 0) { var none = Note("You don\u2019t have any yet.", 16, y); box.Controls.Add(none); rows.Add(none); y += 26; }
      add.Location = new Point(16, y + 4); folder.Location = new Point(174, y + 4); how.Location = new Point(322, y + 4); said.Location = new Point(16, y + 44); box.Height = y + 76;
    };
    add.Click += delegate { using (var d = new OpenFileDialog { Title = "Choose an add-on", Filter = "Netbeast add-on (*.zip)|*.zip" }) { if (d.ShowDialog(this) != DialogResult.OK) return; try { var a = AddOns.Install(d.FileName); said.Text = a.Name + " was added. It\u2019s off until you turn it on."; } catch (Exception e) { MessageBox.Show(this, e.Message, "Add-ons", MessageBoxButtons.OK, MessageBoxIcon.Information); } fill(); } };
    folder.Click += delegate { Program.Try(() => { System.IO.Directory.CreateDirectory(AddOns.Root); Program.Open(AddOns.Root); }); }; how.Click += delegate { Program.Try(() => Program.Open("https://github.com/netbeastgaming/Netbeast-Game-Launcher/blob/main/ADDONS.md")); };
    AddOns.Again(); fill(); return box;
  }

  // The module hub: Netbeast's own optional features, turned on and off in one place.
  Control PluginsSection() {
    string[][] mods = {
      new[] { "discord", "Discord Rich Presence", "Show your game on your Discord profile. Link it on the General page." },
      new[] { "news", "News ticker", "Scrolling gaming headlines along the bottom of the window." },
      new[] { "controller", "Controller navigation", "Drive Netbeast with a gamepad." },
      new[] { "autoclose", "Close launchers after playing", "Close a game's store launcher after you quit the game, and any launcher left open that nothing needs." },
      new[] { "holiday", "Holiday themes", "Dress Netbeast up on holidays, then return to your theme." },
      new[] { "streamer", "Streamer mode", "Your stream's category follows your games. Can also hide your town and friends' names." },
      new[] { "hover", "Hover info cards", "Show game details when you hover a tile." },
      new[] { "backup", "Automatic save backups", "Back up your game saves on a schedule." },
      new[] { "voice", "Voice commands", "Open and close games by voice after \u201CNetbeast\u201D." },
      new[] { "overlay", "In-game overlay", "Show CPU temp and FPS over games (borderless/windowed)." },
      new[] { "displayprofiles", "Display profiles", "Switch resolution/refresh per game, then restore on exit." },
    };
    var box = Section("\uD83E\uDDE9  Modules", 60 + mods.Length * 54 + 30);
    Func<string, bool> get = k =>
      k == "discord" ? Settings.DiscordRpc : k == "news" ? Settings.ShowNews : k == "controller" ? Settings.Controller :
      k == "autoclose" ? Settings.AutoClose : k == "holiday" ? Settings.HolidayThemes : k == "streamer" ? Settings.StreamerMode :
      k == "hover" ? Settings.HoverCard : k == "backup" ? Settings.AutoBackup : k == "voice" ? Settings.VoiceCommands : k == "overlay" ? Settings.Overlay : Settings.DisplayProfilesOn;
    Action<string, bool> set = (k, v) => {
      if (k == "discord") Settings.DiscordRpc = v; else if (k == "news") Settings.ShowNews = v; else if (k == "controller") Settings.Controller = v;
      else if (k == "autoclose") Settings.AutoClose = v; else if (k == "holiday") Settings.HolidayThemes = v; else if (k == "streamer") Settings.StreamerMode = v;
      else if (k == "hover") Settings.HoverCard = v; else if (k == "backup") Settings.AutoBackup = v; else if (k == "voice") Settings.VoiceCommands = v; else if (k == "overlay") Settings.Overlay = v; else Settings.DisplayProfilesOn = v;
      Settings.Save();
      if (k == "discord") Discord.Again();
      if (k == "news" && newsChanged != null) newsChanged();      // ticker shows/hides right away
      if (k == "hover" || k == "controller") launchersChanged = true;   // the grid refreshes when Settings closes
    };
    int y = 44;
    foreach (var m in mods) {
      string key = m[0];
      // the description keeps clear of the switch, on as many lines as it needs
      const int room = 346; int tall = TextRenderer.MeasureText(m[2], Theme.Font(8), new Size(room, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2;
      var row = new Card { Location = new Point(14, y), Size = new Size(452, Math.Max(46, 25 + tall + 7)), BackColor = Theme.PanelHi };
      row.Controls.Add(new Label { Text = m[1], Location = new Point(12, 6), AutoSize = true, ForeColor = Color.White, Font = Theme.Font(9.5f, FontStyle.Bold) });
      row.Controls.Add(new Label { Text = m[2], Location = new Point(12, 25), AutoSize = false, Size = new Size(room + 8, tall), UseMnemonic = false, ForeColor = Theme.Dim, Font = Theme.Font(8) });
      bool on = get(key);
      var sw = Theme.FlatButton(on ? "On" : "Off", 64, 28);
      sw.Location = new Point(372, (row.Height - 28) / 2); sw.TextAlign = ContentAlignment.MiddleCenter; sw.Padding = Padding.Empty;
      sw.BackColor = on ? Theme.Accent : Theme.Panel;
      sw.Click += delegate {
        bool now = !get(key); set(key, now);
        sw.Text = now ? "On" : "Off"; sw.BackColor = now ? Theme.Accent : Theme.Panel;
        if (key == "overlay" && now) Program.Try(Overlay.Preview);      // flash it so you can see it works
      };
      row.Controls.Add(sw);
      box.Controls.Add(row);
      y += row.Height + 8;
    }
    box.Controls.Add(Note("Controller navigation finishes applying next time Netbeast starts.", 16, y + 2, 448));
    box.Height = y + 34;
    return box;
  }

  void ShowCity() {
    if (string.IsNullOrEmpty(Settings.City)) { city.Text = "No city chosen yet"; return; }
    if (OnAir.Private) { city.Text = OnAir.Instead; return; }
    var c = Settings.City;
    int bar = c.IndexOf('|');
    city.Text = bar > 0 ? c.Substring(0, bar) : c;
  }

  // A small dark box asking for one line of text; null when cancelled
  internal static string PromptFor(IWin32Window owner, string title, string text, string value) {
    using (var f = new Form { Text = title, ClientSize = new Size(460, 190), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                              MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, BackColor = Theme.Bg, ForeColor = Color.White, Font = Theme.Font(10) }) {
      Native.BlackTitleBar(f);
      f.Controls.Add(new Label { Text = text, Location = new Point(20, 16), Size = new Size(420, 76), ForeColor = Color.Gainsboro });
      var box = new TextBox { Text = value, Location = new Point(20, 98), Width = 420, BackColor = Theme.PanelHi, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
      f.Controls.Add(box);
      var ok = Theme.FlatButton("OK", 100, 34); ok.TextAlign = ContentAlignment.MiddleCenter; ok.Padding = Padding.Empty; ok.BackColor = Theme.Accent; ok.Location = new Point(226, 140); ok.DialogResult = DialogResult.OK;
      var cancel = Theme.FlatButton("Cancel", 100, 34); cancel.TextAlign = ContentAlignment.MiddleCenter; cancel.Padding = Padding.Empty; cancel.BackColor = Theme.PanelHi; cancel.Location = new Point(340, 140); cancel.DialogResult = DialogResult.Cancel;
      f.Controls.Add(ok); f.Controls.Add(cancel); f.AcceptButton = ok; f.CancelButton = cancel;
      return f.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
    }
  }

  static Panel Section(string title, int height) {
    var p = new Card { Width = 480, Height = height, BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 12) };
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
      if (f.needsRestart) Program.Restart();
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
  protected override void OnClick(EventArgs e) { base.OnClick(e); if (chat) DiscordChat.OpenLink(url); else Program.Try(() => Program.Open(url)); }


  // The channel icons (both drawn here, not anyone's logo): a 40x40 tile at (8, 6)
  public static void DrawIcon(Graphics g, bool chat) {
      var tile = new RectangleF(8, 6, 40, 40);
    var real = chat ? StoreIcons.Discord() : null;
    if (real != null) StoreIcons.DrawDiscord(g, real, tile);
    else if (chat) {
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

