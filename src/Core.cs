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

[assembly: AssemblyTitle("Netbeast Gaming Launcher")]
[assembly: AssemblyProduct("Netbeast Gaming Launcher")]
[assembly: AssemblyVersion(Program.Version + ".0.0")]
[assembly: AssemblyFileVersion(Program.Version + ".0.0")]

static class Program {
  public const string Version = "1.4";
  public const string AppName = "Netbeast Gaming Launcher";   // display name; the data folder, exe name etc. keep the short identity where needed
  public static readonly bool Linux = Environment.OSVersion.Platform == PlatformID.Unix || Environment.OSVersion.Platform == PlatformID.MacOSX;
  public static readonly bool OnMono = Type.GetType("Mono.Runtime") != null;
  // Hands work from background threads back to the window thread
  public static SynchronizationContext Ui;
  public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netbeast Gaming Launcher");

  // One-time move of the old "Netbeast" data folder to the new name, so settings, sign-ins and save backups carry over
  static void MigrateData() {
    try {
      var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netbeast");
      if (Directory.Exists(old) && !Directory.Exists(DataDir)) CopyTree(old, DataDir);
    } catch { }
  }
  static void CopyTree(string from, string to) {
    Directory.CreateDirectory(to);
    foreach (var f in Directory.GetFiles(from)) Try(() => File.Copy(f, Path.Combine(to, Path.GetFileName(f)), false));
    foreach (var d in Directory.GetDirectories(from)) CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
  }

  [STAThread]
  static void Main(string[] args) {
    LinuxApp.Begin(); WebView2Files.Register();      // Rumble's sign-in page uses Microsoft's WebView2, unpacked from inside Netbeast when needed
    // the optional administrator helper (CPU temperature and FPS), and turning it on or off
    if (args.Contains("/sensor")) { Sensor.RunHelper(args); return; }
    if (args.Contains("/setupsensor")) { Environment.Exit(Sensor.Setup()); return; }
    if (args.Length == 2 && args[0] == "/perf-group") { Environment.Exit(Sensor.JoinPerfGroup(args[1])); return; }
    if (args.Contains("/remove-sensor")) { Environment.Exit(Sensor.Remove()); return; }

    // started by the updater: wait for the old copy to close first
    int oldPid = 0;
    bool updated = args.Contains("/updated");
    for (int i = 0; i < args.Length - 1; i++) if (args[i] == "/updated" || args[i] == "/restart") int.TryParse(args[i + 1], out oldPid);
    if (oldPid > 0) Try(() => System.Diagnostics.Process.GetProcessById(oldPid).WaitForExit(15000));

    bool first;
    var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "NetbeastGamingLauncherWake", out first);
    if (!first) {                         // already running: bring that window forward, and pass on what was asked for
      var ask = args.FirstOrDefault(a => a == "/settings" || a == "/upcoming" || a == "/tools" || a == "/rescan");
      if (ask != null) Try(() => { Directory.CreateDirectory(DataDir); File.WriteAllText(Path.Combine(DataDir, "command.txt"), ask); });
      wake.Set(); return;
    }

    MigrateData();                        // carry over the old "Netbeast" data folder on first run after the rename
    try { Directory.CreateDirectory(DataDir); } catch { }
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
    Ui = new WindowsFormsSynchronizationContext();
    Application.ThreadException += (o, e) => CrashReport.Handle(e.Exception, "UI thread");
    AppDomain.CurrentDomain.UnhandledException += (o, e) => CrashReport.Handle(e.ExceptionObject as Exception, "background thread");

    bool tray = args.Any(a => a.Equals("/tray", StringComparison.OrdinalIgnoreCase));
    Secret.Tidy();                        // Linux: sign-ins are encrypted, and Netbeast's folder is yours alone
    CloudSave.Start();                    // bring in changes from the person's other PCs before anything reads the files
    Settings.Load();
    // get GOG's real icon cached early (before the intro's "Powered by" row is built), when GOG is in use and Galaxy isn't installed
    if (!Linux) System.Threading.ThreadPool.QueueUserWorkItem(delegate { Try(() => StoreIcons.EnsureGogBrandIcon(GogAccount.SignedIn || Library.HasGogGames())); });
    Themes.Apply();
    if (updated) Updater.CleanUp();
    if (GoBack.Starting()) { Environment.Exit(0); return; }
    bool playedIntro = !tray && !Settings.Minimal && oldPid == 0;
    if (playedIntro) Application.Run(new Opening(() => new MainForm(tray, wake) { JustUpdated = updated }));
    else Application.Run(new MainForm(tray, wake) { JustUpdated = updated });
    GoBack.Started(); CloudSave.Finish();
    // The window (and its tray icon) is gone; end the process even if a download is still waiting on the network
    Environment.Exit(0);
  }

  // The intro, then the main window: it's made ready behind the intro's last picture, which then dissolves into it, with no gap in between
  class Opening : ApplicationContext {
    public Opening(Func<MainForm> make) {
      var intro = new Intro();
      intro.Over += delegate {
        try {
          var main = make(); main.Intro = intro; MainForm = main; main.Show();
        } catch (Exception x) { intro.Finish(); CrashReport.Handle(x, "opening the main window"); ExitThread(); }
      };
      intro.Show();
    }
  }

  public static void Report(Exception x) { CrashReport.Handle(x, "reported"); }

  // Adds a line to one of Netbeast's logs. Past 256 KB only the newer half is kept
  static readonly object logGate = new object();
  public static void Log(string file, string line) {
    lock (logGate) Try(() => {
      Directory.CreateDirectory(DataDir); var f = Path.Combine(DataDir, file); var i = new FileInfo(f);
      if (i.Exists && i.Length > 262144) { var t = File.ReadAllText(f); t = t.Substring(t.Length / 2); File.WriteAllText(f, t.Substring(t.IndexOf('\n') + 1)); }
      File.AppendAllText(f, line + Environment.NewLine);
    });
  }
  public static void Try(Action a) { try { a(); } catch { } }
  public static bool Try2(Action a) { try { a(); return true; } catch { return false; } }

  // Starts a fresh copy (used after changing the theme) and closes this one
  public static void Restart() {
    var exe = Updater.ExePath; var args = "/restart " + System.Diagnostics.Process.GetCurrentProcess().Id;
    if (OnMono) LinuxApp.Start(exe, args);
    else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args) { UseShellExecute = false });
    Application.Exit();
  }

  // Opens a web link, folder or launch link with the system's default handler
  public static void Open(string target) {
    if (Linux) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("xdg-open", "\"" + target + "\"") { UseShellExecute = false });
    else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
  }

  // True when Netbeast is running with administrator rights.
  public static bool IsAdmin() {
    if (Linux) return false;
    try { return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); } catch { return false; }
  }

  // Relaunch Netbeast with administrator rights (Windows shows its permission prompt), then quit this copy.
  // Needed so AntiMicroX inherits admin rights (and so Netbeast can close it again). Returns false if declined.
  public static bool RestartAsAdmin() {
    if (Linux) return false;
    try {
      System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Updater.ExePath) { UseShellExecute = true, Verb = "runas" });
      System.Windows.Forms.Application.Exit();
      return true;
    } catch { return false; }   // Win32Exception 1223 = the person said no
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
  public static bool CheckUpdates = true;
  public static bool ShowNews, DriveRescan = true, Controller = true, EpicDirect = true, SteamDirect = true, ListView, CpuTemp;
  public static string Theme = "Netbeast Purple", Accent = "";
  public static string Priority = "Normal";        // Normal, AboveNormal or High
  public static string Monitor = "main", LastBounds = "";
  public static HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  public static HashSet<string> Favorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // game keys
  public static HashSet<string> Wishlist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);    // game keys marked as wishlist
  public static HashSet<string> HiddenGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // individual game keys hidden from the library
  public static HashSet<string> Subscriptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // game keys you have through a subscription (Game Pass, EA Play, Ubisoft+)
  public static List<string> WishlistExtra = new List<string>();                                     // free-text wishlist entries (games not in the library)
  public static bool DiscordRpc = false;                                                             // show the game you're playing on your Discord profile (linked to Discord, or with the Discord app open)
  public static bool ObsOn = false, ClipOn = false; public static string ClipKey = "Ctrl+Alt+C", VoiceKey = "", LinuxRunner = "";      // OBS connected; the clip button and its key
  public static bool StoreSaves = false;                                                             // Epic's and GOG's cloud saves, for games started without their launcher
  public static string SkipVersion = "";                                                             // the version you went back from: not offered again
  public static bool DiscordIdle = false;                                                            // and Netbeast itself when no game is running
  public static string DiscordAppId = "";                                                            // your Discord application (client) ID for Rich Presence
  public static bool DiscordAnnounce = false;                                                        // post a "Now playing" message to a Discord channel (works without the Discord app)
  public static string DiscordAnnounceWebhook = "";                                                  // the channel webhook URL to post "Now playing" messages to
  public static Dictionary<string, string> Completion = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // game key -> status (playing/beaten/completed/abandoned)
  public static Dictionary<string, int> Ratings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);            // game key -> your 1..5 star rating
  public static Dictionary<string, HashSet<string>> Collections = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);   // collection name -> game keys
  public static List<string> FilterPresets = new List<string>();                                     // saved filter+sort presets, serialized as name\tstore\tsort\tstatus\tonlyInstalled
  public static bool FirstRun = false;                                                                // true when there was no settings file yet (show the first-run setup checklist)
  public static string Sort = "name";
  public static string BackupDir = "";   // where save backups go; "" = Documents\Netbeast Save Backups
  public static bool AutoBackup = true;
  public static bool HoverCard = true;
  public static string TikTokCategories = "";
  public const string DefaultPlayerSpotify = "spotify:playlist:6ubwzk54oWADPq1er4kg4W";   // the Spotify player in the main window
  public static string PlayerSpotify = DefaultPlayerSpotify;
  public static bool PlayerOpen, MiniPlayer;
  public static int DownloadLimit;                         // MB a second for Netbeast's own downloads, 0: no limit
  public static bool HoldPlaying = true, HoldStreaming = true;      // downloads wait while you play, or stream
  public static bool IntroSound = true;                    // the intro has sound
  public static bool MenuSounds = true;
  public static bool SendCrashReports = true;      // send a crash report to the developer when Netbeast crashes
  public static string CrashWebhook = "";          // where to send it (a Discord webhook URL); empty = use the one built into this copy
  public static bool Minimal;
  public static bool FriendsOpen, FriendsOffline;        // the friends list; its offline friends unfolded
  public static bool SteamChatApp = true;                  // chat in Netbeast with the Steam app's own window, so with its sign-in, instead of the web page
  public static bool StreamPrivate = true;                // cover your town and friends' names while streaming software is open
  public static bool DiscordDocked = true, SteamChatDocked = true;     // Discord and Steam chat open over the games in the main window, not in their own one
  public static bool DefenderAsked;
  public static bool UseAntiMicro;
  public static bool HolidayThemes = true;        // dress Netbeast up for holidays, then go back to your theme after         // load AntiMicroX controller profiles when games start              // the one-time "add a Defender exclusion?" offer has been shown                // the Steam friends list on the right of the main window                    // minimal mode: a small, light window with only the basics          // sound effects when choosing things in menus
  public static bool VoiceCommands, VoiceWake = true;     // open and close games by voice; only after "Netbeast"
  public static string VoiceDevice = "";                  // preferred microphone (product name) for voice control; "" = system default
  public static int VoiceStrictness = 1;                  // how sure voice must be: 0 relaxed, 1 balanced, 2 strict (fewer stray commands)
  public static bool VoiceConfirmOpen = true;             // show a 7-second countdown with Cancel before a game heard by voice is opened
  public static bool VoiceGames = true;                   // allow opening/closing games by voice (off = music control only, no stray launches)
  public static bool DisplayProfilesOn;                    // switch the monitor's resolution/refresh for a game, then restore when you stop
  public static Dictionary<string, string> DisplayProfiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // game key -> "WxH@Hz"
  public static string DisplayProfile(Game g) { string v; return g != null && DisplayProfiles.TryGetValue(g.Key, out v) ? v : ""; }
  public static void SetDisplayProfile(Game g, string mode) { if (g == null) return; if (string.IsNullOrEmpty(mode)) DisplayProfiles.Remove(g.Key); else DisplayProfiles[g.Key] = mode; Save(); }
  public static bool Transparent = true;           // see-through windows
  public static int OpacityLevel = 95;
  public static string HidusbfSetup = "";
  public static bool HelperAtStartup;
  public static bool PerfGroupJoined;        // asked Windows to add this account to Performance Log Users (counts after signing back in)        // ask for the CPU temperature helper each time Netbeast opens (off: start it from the bar)
  public static bool Overlay;                 // show a small CPU-temp/FPS overlay over running games
  public static int OverlayCorner;            // 0 top-left, 1 top-right, 2 bottom-left, 3 bottom-right
  public static bool CloseStartupLaunchers;       // launchers that start with Windows are closed too when nothing needs them
  public static bool MinimizeLaunchers;       // minimize a store launcher to the taskbar when its game starts
  public static bool StreamerMode, StreamTwitch = true, StreamKick, StreamYouTube, StreamRumble, StreamTikTok, StreamOnlyLive, StreamChangeTitle;
  public static string StreamPlayingTitle = "Playing {game}", StreamIdleTitle = "", StreamIdleCategory = "Just Chatting";
  public static Dictionary<string, string> Profiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // game key -> AntiMicroX profile        // the person's own copy of HIDUSBF's SETUP.EXE             // percent, when see-through windows are on   // back up a game's saves after you finish playing it   // a music file for the intro, chosen by the person; "" = Netbeast's own
  public static List<string> Added = new List<string>();
  public static List<EmulatorSetup> Emulators = new List<EmulatorSetup>();

  // Back to the defaults: keeps only your own data (favourites, games you added, learned TikTok categories); Netbeast restarts after
  public static void ResetToDefault() {
    var keep = new[] { "favorites", "added", "tiktokCategories" };
    var lines = new List<string>();
    try { if (File.Exists(file)) lines = File.ReadAllLines(file).Where(l => keep.Any(k => l.StartsWith(k + "="))).ToList(); } catch { }
    lines.Add(Since12);                                // (a file must exist, or Netbeast would import old settings again)
    Directory.CreateDirectory(Path.GetDirectoryName(file));
    File.WriteAllLines(file, lines.ToArray());
    Frozen = true;
    CloudSave.Disconnect();                            // otherwise the cloud save would bring the old settings straight back
  }

  // What's on from the start changed in 1.2. Settings from before keep what was on then, also where the file doesn't mention it
  const string Since12 = "defaults=1.2";
  public static void Load() {
    try {
      if (!File.Exists(file)) { FirstRun = true; Import(); return; }
      var saved = File.ReadAllLines(file); if (!saved.Contains(Since12)) { ShowNews = MiniPlayer = UseAntiMicro = true; Transparent = false; OpacityLevel = 88; }
      foreach (var line in saved) {
        int i = line.IndexOf('=');
        if (i < 0) continue;
        string k = line.Substring(0, i), v = line.Substring(i + 1);
        if (k == "city") City = v;
        else if (k == "autoClose") AutoClose = v != "0";
        else if (k == "checkUpdates") CheckUpdates = v != "0";
        else if (k == "showNews") ShowNews = v != "0";
        else if (k == "driveRescan") DriveRescan = v != "0";
        else if (k == "controller") Controller = v != "0";
        else if (k == "epicDirect") EpicDirect = v != "0";
        else if (k == "steamDirect") SteamDirect = v != "0";
        else if (k == "listView") ListView = v == "1";
        else if (k == "cpuTemp") CpuTemp = v == "1";
        else if (k == "theme") Theme = v;
        else if (k == "priority") Priority = v;
        else if (k == "accent") Accent = v;
        else if (k == "monitor") Monitor = v;
        else if (k == "lastBounds") LastBounds = v;
        else if (k == "favorites") foreach (var h in v.Split('|')) { if (h.Trim() != "") Favorites.Add(h.Trim()); }
        else if (k == "wishlist") foreach (var h in v.Split('|')) { if (h.Trim() != "") Wishlist.Add(h.Trim()); }
        else if (k == "hiddenGames") foreach (var h in v.Split('|')) { if (h.Trim() != "") HiddenGames.Add(h.Trim()); }
        else if (k == "subscriptions") foreach (var h in v.Split('|')) { if (h.Trim() != "") Subscriptions.Add(h.Trim()); }
        else if (k == "wishlistExtra" && v.Trim() != "") WishlistExtra.Add(v.Trim());
        else if (k == "discordRpc") DiscordRpc = v == "1";
        else if (k == "obsOn") ObsOn = v == "1";
        else if (k == "clipOn") ClipOn = v == "1";
        else if (k == "clipKey") ClipKey = v;
        else if (k == "voiceKey") VoiceKey = v;
        else if (k == "linuxRunner") LinuxRunner = v;
        else if (k == "storeSaves") StoreSaves = v == "1";
        else if (k == "skipVersion") SkipVersion = v.Trim();
        else if (k == "discordIdle") DiscordIdle = v == "1";
        else if (k == "discordAppId") DiscordAppId = v.Trim() == "1404063855583297538" ? "" : v.Trim();      // (Netbeast's own first one: the built-in one took over)
        else if (k == "discordAnnounce") DiscordAnnounce = v == "1";
        else if (k == "discordAnnounceWebhook") DiscordAnnounceWebhook = v.Trim();
        else if (k == "completion" && v.Trim() != "") foreach (var e in v.Split('|')) { int gt = e.LastIndexOf('>'); if (gt > 0) Completion[e.Substring(0, gt)] = e.Substring(gt + 1); }
        else if (k == "ratings" && v.Trim() != "") foreach (var e in v.Split('|')) { int gt = e.LastIndexOf('>'); int r; if (gt > 0 && int.TryParse(e.Substring(gt + 1), out r)) Ratings[e.Substring(0, gt)] = r; }
        else if (k == "collection" && v.Trim() != "") { var parts = v.Split('\t'); if (parts.Length >= 1 && parts[0] != "") { var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase); for (int ci = 1; ci < parts.Length; ci++) if (parts[ci] != "") set.Add(parts[ci]); Collections[parts[0]] = set; } }
        else if (k == "preset" && v.Trim() != "") FilterPresets.Add(v);
        else if (k == "sort") Sort = v;
        else if (k == "wrappedShown") WrappedShown = v.Trim();
        else if (k == "backupDir") BackupDir = v;
        else if (k == "autoBackup") AutoBackup = v != "0";
        else if (k == "hoverCard") HoverCard = v != "0";
        else if (k == "transparent") Transparent = v == "1";
        else if (k == "hidusbf") HidusbfSetup = v;
        else if (k == "streamerMode") StreamerMode = v == "1";
        else if (k == "helperAtStartup") HelperAtStartup = v == "1";
        else if (k == "perfGroup") PerfGroupJoined = v == "1";
        else if (k == "overlay") Overlay = v == "1";
        else if (k == "overlayCorner") int.TryParse(v, out OverlayCorner);
        else if (k == "closeStartupLaunchers") CloseStartupLaunchers = v == "1";
        else if (k == "minimizeLaunchers") MinimizeLaunchers = v == "1";
        else if (k == "streamTwitch") StreamTwitch = v != "0";
        else if (k == "streamOnlyLive") StreamOnlyLive = v == "1";
        else if (k == "streamPlaying") StreamPlayingTitle = v;
        else if (k == "streamIdle") StreamIdleTitle = v;
        else if (k == "streamKick") StreamKick = v == "1";
        else if (k == "streamYouTube") StreamYouTube = v == "1";
        else if (k == "streamRumble") StreamRumble = v == "1";
        else if (k == "streamTikTok") StreamTikTok = v == "1";
        else if (k == "tiktokCategories") TikTokCategories = v;
        else if (k == "playerSpotify") PlayerSpotify = v;
        else if (k == "playerOpen") PlayerOpen = v == "1";
        else if (k == "miniPlayer") MiniPlayer = v != "0";
        else if (k == "downloadLimit") int.TryParse(v, out DownloadLimit);
        else if (k == "holdPlaying") HoldPlaying = v != "0";
        else if (k == "holdStreaming") HoldStreaming = v != "0";
        else if (k == "introSound") IntroSound = v != "0";
        else if (k == "menuSounds") MenuSounds = v != "0";
        else if (k == "sendCrashReports") SendCrashReports = v != "0";
        else if (k == "crashWebhook") CrashWebhook = v;
        else if (k == "minimalMode") Minimal = v == "1";
        else if (k == "friendsOpen") FriendsOpen = v == "1";
        else if (k == "friendsOffline") FriendsOffline = v == "1";
        else if (k == "steamChatApp") SteamChatApp = v == "1";
        else if (k == "streamPrivate") StreamPrivate = v != "0";
        else if (k == "discordDocked") DiscordDocked = v == "1";
        else if (k == "steamChatDocked") SteamChatDocked = v == "1";
        else if (k == "defenderAsked") DefenderAsked = v == "1";
        else if (k == "useAntiMicro") UseAntiMicro = v != "0";
        else if (k == "holidayThemes") HolidayThemes = v != "0";
        else if (k == "voiceCommands") VoiceCommands = v == "1";
        else if (k == "voiceWake") VoiceWake = v != "0";
        else if (k == "voiceDevice") VoiceDevice = v;
        else if (k == "voiceStrictness") { int s; if (int.TryParse(v, out s)) VoiceStrictness = Math.Max(0, Math.Min(2, s)); }
        else if (k == "voiceGames") VoiceGames = v != "0";
        else if (k == "voiceConfirmOpen") VoiceConfirmOpen = v != "0";
        else if (k == "displayProfilesOn") DisplayProfilesOn = v == "1";
        else if (k == "displayProfiles" && v.Trim() != "") foreach (var entry in v.Split('\t')) { int bar = entry.LastIndexOf('|'); if (bar > 0) DisplayProfiles[entry.Substring(0, bar)] = entry.Substring(bar + 1); }
        else if (k == "streamChangeTitle") StreamChangeTitle = v == "1";
        else if (k == "streamIdleCategory") StreamIdleCategory = v;
        else if (k == "profiles") foreach (var entry in v.Split('\t')) { int bar = entry.LastIndexOf('|'); if (bar > 0) Profiles[entry.Substring(0, bar)] = entry.Substring(bar + 1); }
        else if (k == "opacity") { int o; if (int.TryParse(v, out o)) OpacityLevel = Math.Max(50, Math.Min(100, o)); }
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

  public static string WrappedShown = "";      // the day the weekly Gaming Wrapped last opened by itself
  public static bool Frozen;      // the file was just replaced (restore, reset, joining a cloud save) and Netbeast is about to restart: don't write the old settings over it
  public static void Save() {
    if (Frozen) return;
    try {
      var lines = new List<string> { Since12, "city=" + City, "autoClose=" + (AutoClose ? "1" : "0"), "checkUpdates=" + (CheckUpdates ? "1" : "0"), "showNews=" + (ShowNews ? "1" : "0"), "driveRescan=" + (DriveRescan ? "1" : "0"), "controller=" + (Controller ? "1" : "0"), "epicDirect=" + (EpicDirect ? "1" : "0"), "steamDirect=" + (SteamDirect ? "1" : "0"), "listView=" + (ListView ? "1" : "0"), "cpuTemp=" + (CpuTemp ? "1" : "0"), "theme=" + Theme, "accent=" + Accent, "priority=" + Priority, "monitor=" + Monitor, "lastBounds=" + LastBounds, "hidden=" + string.Join(",", Hidden.ToArray()), "favorites=" + string.Join("|", Favorites.ToArray()), "wishlist=" + string.Join("|", Wishlist.ToArray()), "hiddenGames=" + string.Join("|", HiddenGames.ToArray()), "subscriptions=" + string.Join("|", Subscriptions.ToArray()), "discordRpc=" + (DiscordRpc ? "1" : "0"), "obsOn=" + (ObsOn ? "1" : "0"), "clipOn=" + (ClipOn ? "1" : "0"), "clipKey=" + ClipKey, "voiceKey=" + VoiceKey, "linuxRunner=" + LinuxRunner, "storeSaves=" + (StoreSaves ? "1" : "0"), "skipVersion=" + SkipVersion, "discordIdle=" + (DiscordIdle ? "1" : "0"), "discordAppId=" + DiscordAppId, "discordAnnounce=" + (DiscordAnnounce ? "1" : "0"), "discordAnnounceWebhook=" + DiscordAnnounceWebhook, "completion=" + string.Join("|", Completion.Select(kv => kv.Key + ">" + kv.Value).ToArray()), "ratings=" + string.Join("|", Ratings.Select(kv => kv.Key + ">" + kv.Value).ToArray()), "sort=" + Sort, "backupDir=" + BackupDir, "autoBackup=" + (AutoBackup ? "1" : "0"), "hoverCard=" + (HoverCard ? "1" : "0"), "transparent=" + (Transparent ? "1" : "0"), "opacity=" + OpacityLevel, "hidusbf=" + HidusbfSetup, "streamerMode=" + (StreamerMode ? "1" : "0"), "helperAtStartup=" + (HelperAtStartup ? "1" : "0"), "perfGroup=" + (PerfGroupJoined ? "1" : "0"), "overlay=" + (Overlay ? "1" : "0"), "overlayCorner=" + OverlayCorner, "minimizeLaunchers=" + (MinimizeLaunchers ? "1" : "0"), "streamTwitch=" + (StreamTwitch ? "1" : "0"), "streamOnlyLive=" + (StreamOnlyLive ? "1" : "0"),
      "steamChatApp=" + (SteamChatApp ? "1" : "0"), "closeStartupLaunchers=" + (CloseStartupLaunchers ? "1" : "0"), "downloadLimit=" + DownloadLimit, "holdPlaying=" + (HoldPlaying ? "1" : "0"), "holdStreaming=" + (HoldStreaming ? "1" : "0"), "introSound=" + (IntroSound ? "1" : "0"), "streamPlaying=" + StreamPlayingTitle, "streamIdle=" + StreamIdleTitle, "streamKick=" + (StreamKick ? "1" : "0"), "streamYouTube=" + (StreamYouTube ? "1" : "0"), "streamRumble=" + (StreamRumble ? "1" : "0"), "streamTikTok=" + (StreamTikTok ? "1" : "0"), "tiktokCategories=" + TikTokCategories, "playerSpotify=" + PlayerSpotify, "playerOpen=" + (PlayerOpen ? "1" : "0"), "miniPlayer=" + (MiniPlayer ? "1" : "0"), "menuSounds=" + (MenuSounds ? "1" : "0"), "sendCrashReports=" + (SendCrashReports ? "1" : "0"), "crashWebhook=" + CrashWebhook, "minimalMode=" + (Minimal ? "1" : "0"), "friendsOpen=" + (FriendsOpen ? "1" : "0"), "friendsOffline=" + (FriendsOffline ? "1" : "0"), "streamPrivate=" + (StreamPrivate ? "1" : "0"), "discordDocked=" + (DiscordDocked ? "1" : "0"), "steamChatDocked=" + (SteamChatDocked ? "1" : "0"), "defenderAsked=" + (DefenderAsked ? "1" : "0"), "useAntiMicro=" + (UseAntiMicro ? "1" : "0"), "holidayThemes=" + (HolidayThemes ? "1" : "0"), "voiceCommands=" + (VoiceCommands ? "1" : "0"), "voiceWake=" + (VoiceWake ? "1" : "0"),
      "streamChangeTitle=" + (StreamChangeTitle ? "1" : "0"), "streamIdleCategory=" + StreamIdleCategory, "profiles=" + string.Join("\t", Profiles.Select(kv => kv.Key + "|" + kv.Value).ToArray()),
      "wrappedShown=" + WrappedShown, "voiceDevice=" + VoiceDevice, "voiceStrictness=" + VoiceStrictness, "voiceGames=" + (VoiceGames ? "1" : "0"), "voiceConfirmOpen=" + (VoiceConfirmOpen ? "1" : "0"), "displayProfilesOn=" + (DisplayProfilesOn ? "1" : "0"), "displayProfiles=" + string.Join("\t", DisplayProfiles.Select(kv => kv.Key + "|" + kv.Value).ToArray()) };
      lines.AddRange(Added.Distinct(StringComparer.OrdinalIgnoreCase).Select(a => "added=" + a));
      lines.AddRange(WishlistExtra.Distinct(StringComparer.OrdinalIgnoreCase).Select(w => "wishlistExtra=" + w));
      lines.AddRange(Collections.Select(kv => "collection=" + kv.Key + "\t" + string.Join("\t", kv.Value.ToArray())));
      lines.AddRange(FilterPresets.Select(p => "preset=" + p));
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
      case "Amazon": return Color.FromArgb(0, 168, 225);
      case "Xbox": return Color.FromArgb(16, 124, 16);
      case "itch.io": return Color.FromArgb(250, 90, 95);
      case "Riot Games": return Color.FromArgb(208, 40, 46);
      case "HoYoPlay": return Color.FromArgb(72, 104, 208);
      case "Minecraft": return Color.FromArgb(70, 140, 60);
      case "Roblox": return Color.FromArgb(88, 94, 108);
      case "Meta Quest": return Color.FromArgb(0, 110, 220);
      case "Humble": return Color.FromArgb(190, 58, 46);
      case "Game Jolt": return Color.FromArgb(44, 140, 80);
      case "IndieGala": return Color.FromArgb(180, 46, 90);
      case "Google Play": return Color.FromArgb(0, 135, 95);
      case "STOVE": return Color.FromArgb(236, 90, 30);
      case "Viveport": return Color.FromArgb(0, 140, 170);
      case "Big Fish": return Color.FromArgb(0, 110, 170);
      case "Legacy Games": return Color.FromArgb(130, 90, 50);
      case "LoadingBay": return Color.FromArgb(200, 60, 60);
      case "Robot Cache": return Color.FromArgb(90, 80, 180);
      case "Hikari Field": return Color.FromArgb(190, 80, 140);
      case "Emulators": return Color.FromArgb(0, 150, 136);
      default: var c = AddOns.ColorOf(store); return c.IsEmpty ? Accent : c;
    }
  }

  // A lighter shade of a colour, for hover highlights (so an active, coloured button brightens instead of turning grey)
  public static Color Hover(Color c) {
    return Color.FromArgb(c.A, c.R + (255 - c.R) * 18 / 100, c.G + (255 - c.G) * 18 / 100, c.B + (255 - c.B) * 18 / 100);
  }

  // A flat button that matches the dark theme
  // A row in the side menu: like FlatButton, with its icon and name lined up with the others
  public static Button MenuButton(string text, int width, int height) { var b = FlatButton(text, width, height); ((SoftButton)b).Menu = true; return b; }
  public static Button FlatButton(string text, int width, int height) {
    var b = new SoftButton { Text = text, Width = width, Height = height, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
      BackColor = Panel, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0), Font = Font(10) };
    b.FlatAppearance.BorderSize = 0;
    // hover brightens the button's current colour rather than forcing grey, so active (coloured) icons keep their colour on hover
    b.FlatAppearance.MouseOverBackColor = Hover(b.BackColor);
    b.MouseEnter += delegate { b.FlatAppearance.MouseOverBackColor = Hover(b.BackColor); b.Invalidate(); };
    b.FlatAppearance.MouseDownBackColor = Accent;
    return b;
  }

  public static void Placeholder(TextBox box, string text) {
    box.HandleCreated += delegate { Program.Try(() => Native.SendMessage(box.Handle, 0x1501, (IntPtr)1, text)); };
  }
}

static class Web {
  static Web() {
    Program.Try(() => ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072);   // TLS 1.2
    Program.Try(() => { if (ServicePointManager.DefaultConnectionLimit < 8) ServicePointManager.DefaultConnectionLimit = 8; });   // allow downloads side by side
  }

  public static WebClient Client() {
    var w = new WebClient { Encoding = System.Text.Encoding.UTF8 };
    w.Headers[HttpRequestHeader.UserAgent] = "Netbeast";
    return w;
  }
  public static string Get(string url) { using (var w = Client()) return w.DownloadString(url); }
  public static byte[] Bytes(string url) { using (var w = Client()) return w.DownloadData(url); }
}

// Netbeast's logo (the app icon), drawn in the app's own corners
static class AppLogo {
  static Image logo; static bool tried;
  public static Image Image {
    get {
      if (!tried) {
        tried = true;
        Program.Try(() => { using (var st = typeof(AppLogo).Assembly.GetManifestResourceStream("netbeast-logo.png")) if (st != null) using (var raw = System.Drawing.Image.FromStream(st)) logo = new Bitmap(raw); });
        if (logo == null) Program.Try(() => { using (var ic = Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath)) logo = ic.ToBitmap(); });
      }
      return logo;
    }
  }
  // draws the logo in a box, smoothly scaled; false when there's no logo to draw
  public static bool Draw(Graphics g, RectangleF box) {
    var img = Image; if (img == null) return false;
    var mode = g.InterpolationMode; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
    g.DrawImage(img, box); g.InterpolationMode = mode;
    return true;
  }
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
  // A full parse, for files whose layout isn't flat: objects become Dictionary<string, object>, arrays List<object>,
  // strings string, numbers double, true/false bool, null null
  public static object Parse(string json) { int i = 0; var v = Value(json, ref i); return v; }
  static void Space(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
  static object Value(string s, ref int i) {
    Space(s, ref i);
    if (i >= s.Length) throw new FormatException("JSON ended early");
    char c = s[i];
    if (c == '{') {
      var d = new Dictionary<string, object>(); i++;
      Space(s, ref i);
      if (i < s.Length && s[i] == '}') { i++; return d; }
      while (true) {
        Space(s, ref i);
        var key = (string)Value(s, ref i);
        Space(s, ref i);
        if (i >= s.Length || s[i] != ':') throw new FormatException("expected :");
        i++;
        d[key] = Value(s, ref i);
        Space(s, ref i);
        if (i < s.Length && s[i] == ',') { i++; continue; }
        if (i < s.Length && s[i] == '}') { i++; return d; }
        throw new FormatException("expected , or }");
      }
    }
    if (c == '[') {
      var l = new List<object>(); i++;
      Space(s, ref i);
      if (i < s.Length && s[i] == ']') { i++; return l; }
      while (true) {
        l.Add(Value(s, ref i));
        Space(s, ref i);
        if (i < s.Length && s[i] == ',') { i++; continue; }
        if (i < s.Length && s[i] == ']') { i++; return l; }
        throw new FormatException("expected , or ]");
      }
    }
    if (c == '"') {
      var sb = new System.Text.StringBuilder(); i++;
      while (i < s.Length && s[i] != '"') {
        if (s[i] == '\\' && i + 1 < s.Length) {
          char e = s[++i];
          switch (e) {
            case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case 'r': sb.Append('\r'); break;
            case 'b': sb.Append('\b'); break; case 'f': sb.Append('\f'); break;
            case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; break;
            default: sb.Append(e); break;
          }
          i++;
        } else sb.Append(s[i++]);
      }
      i++;
      return sb.ToString();
    }
    if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
    if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
    if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
    int start = i;
    while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
    if (i == start) throw new FormatException("unexpected " + c);
    return double.Parse(s.Substring(start, i - start), System.Globalization.CultureInfo.InvariantCulture);
  }
  // Reads a path like "product.title" from a parsed object; null when missing
  public static object At(object node, string path) {
    foreach (var part in path.Split('.')) {
      var d = node as Dictionary<string, object>;
      object next;
      if (d == null || !d.TryGetValue(part, out next)) return null;
      node = next;
    }
    return node;
  }

  public static IEnumerable<string> Objects(string json, string key) {
    foreach (Match m in Regex.Matches(json, "\\{(?:\"(?:\\\\.|[^\"\\\\])*\"|[^{}\"])*\\}"))
      if (m.Value.Contains("\"" + key + "\"")) yield return m.Value;
  }
}

static class Native {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)]
  public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
  [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] public static extern IntPtr Foreground();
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
  // See-through windows (Settings > Appearance): every Netbeast window passes through here
  // Windows with a web page inside stay solid: in a see-through window, web pages show but don't take clicks
  public static void ApplyOpacity(Form f) { if (f is IWebWindow) return; Program.Try(() => f.Opacity = Settings.Transparent && !(f is MainForm && Docking.Any) ? Math.Max(50, Math.Min(100, Settings.OpacityLevel)) / 100.0 : 1.0); }
  public static void ApplyOpacityToAll() { foreach (Form f in Application.OpenForms) if (!(f is Intro)) ApplyOpacity(f); }

  public static void BlackTitleBar(Form f) {
    ApplyOpacity(f);
    SlimScroll.Hook(f);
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
