// Netbeast - every setting, and reading and writing them
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

static class Settings
{
    static readonly string file = Path.Combine(Program.DataDir, "settings.txt");
    public static string City = ""; // "label|lat|lon", or a plain city name
    public static volatile bool AutoClose = true;
    public static bool CheckUpdates = true;
    public static bool ShowNews,
        DriveRescan = true,
        Controller = true,
        EpicDirect = true,
        SteamDirect = true,
        ListView,
        CpuTemp;
    public static string Theme = "Netbeast Purple",
        Accent = "";
    public static string Priority = "Normal"; // Normal, AboveNormal or High
    public static string Monitor = "main",
        LastBounds = "";
    public static HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public static HashSet<string> HiddenParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // parts of Netbeast you don't want to see (see Parts)
    public static List<string> MyThemes = new List<string>(); // themes you made or added, each as its share code (see Themes)
    public static HashSet<string> Favorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // game keys
    public static HashSet<string> Wishlist = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // game keys marked as wishlist
    public static HashSet<string> HiddenGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // individual game keys hidden from the library
    public static HashSet<string> Subscriptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // game keys you have through a subscription (Game Pass, EA Play, Ubisoft+)
    public static List<string> WishlistExtra = new List<string>(); // free-text wishlist entries (games not in the library)
    public static bool DiscordRpc = false; // show the game you're playing on your Discord profile (linked to Discord, or with the Discord app open)
    public static bool ObsOn = false,
        ClipOn = false;
    public static string ClipKey = "Ctrl+Alt+C",
        VoiceKey = "",
        LinuxRunner = "",
        Language = ""; // Language: "" = the system's      // OBS connected; the clip button and its key
    public static bool StoreSaves = false; // Epic's and GOG's cloud saves, for games started without their launcher
    public static string SkipVersion = ""; // the version you went back from: not offered again
    public static bool DiscordIdle = false; // and Netbeast itself when no game is running
    public static string DiscordAppId = ""; // your Discord application (client) ID for Rich Presence
    public static bool DiscordAnnounce = false; // post a "Now playing" message to a Discord channel (works without the Discord app)
    public static string DiscordAnnounceWebhook = ""; // the channel webhook URL to post "Now playing" messages to
    public static Dictionary<string, string> Completion = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // game key -> status (playing/beaten/completed/abandoned)
    public static Dictionary<string, int> Ratings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); // game key -> your 1..5 star rating
    public static Dictionary<string, HashSet<string>> Collections = new Dictionary<string, HashSet<string>>(
        StringComparer.OrdinalIgnoreCase
    ); // collection name -> game keys
    public static List<string> FilterPresets = new List<string>(); // saved filter+sort presets, serialized as name\tstore\tsort\tstatus\tonlyInstalled
    public static bool FirstRun = false; // true when there was no settings file yet (show the first-run setup checklist)
    public static string Sort = "name";
    public static string BackupDir = ""; // where save backups go; "" = Documents\Netbeast Save Backups
    public static bool AutoBackup = true;
    public static bool HoverCard = true;
    public static bool ReviewScores = true; // how players rate each game on Steam, on its cover
    public static bool MovingCovers; // covers that move, from SteamGridDB (Windows)
    public static string TikTokCategories = "";
    public const string DefaultPlayerSpotify = "spotify:playlist:6ubwzk54oWADPq1er4kg4W"; // the Spotify player in the main window
    public static string PlayerSpotify = DefaultPlayerSpotify;
    public static bool PlayerOpen,
        MiniPlayer;
    public static int DownloadLimit; // MB a second for Netbeast's own downloads, 0: no limit
    public static bool HoldPlaying = true,
        HoldStreaming = true; // downloads wait while you play, or stream
    public static bool IntroSound = true; // the intro has sound
    public static bool MenuSounds = true;
    public static bool SendCrashReports = true; // send a crash report to the developer when Netbeast crashes
    public static string CrashWebhook = ""; // where to send it (a Discord webhook URL); empty = use the one built into this copy
    public static bool Minimal;
    public static bool FriendsOpen,
        FriendsOffline; // the friends list; its offline friends unfolded
    public static bool SteamChatApp = true; // chat in Netbeast with the Steam app's own window, so with its sign-in, instead of the web page
    public static bool StreamPrivate = true; // cover your town and friends' names while streaming software is open

    // Discord, Steam chat and the Store open over the games in the main window, not in a window of their own
    public static bool DiscordDocked = true,
        SteamChatDocked = true,
        StoreDocked = true,
        XboxMicDocked = true,
        XboxSound = true, // the people you talk to on the Xbox are heard on this PC
        XboxHoldToTalk, // the Xbox bridge's key is held to talk, instead of pressed to mute
        XboxAutoConnect, // Xbox bridge picks your console by itself when it opens
        XboxReconnect; // and again when the link drops by itself
    public static int XboxPad; // which controller plays the Xbox through the bridge. 0: the first one found, 1 to 4: that one
    public static string FriendsTab = "Steam"; // the friends panel's tab you looked at last
    public static string XboxMuteKey = "",
        XboxMicDevice = "", // the microphone the Xbox hears, by name. Empty: the one Windows uses
        XboxSoundDevice = ""; // and the speakers its sound plays on
    public static bool EpicStoreSignIn = true; // the Epic sign-in Netbeast has also signs you in to Epic's store. Off once you sign out of the stores
    public static bool DefenderAsked;
    public static bool UseAntiMicro;
    public static bool HolidayThemes = true; // dress Netbeast up for holidays, then go back to your theme after         // load AntiMicroX controller profiles when games start              // the one-time "add a Defender exclusion?" offer has been shown                // the Steam friends list on the right of the main window                    // minimal mode: a small, light window with only the basics          // sound effects when choosing things in menus
    public static bool VoiceCommands,
        VoiceWake = true; // open and close games by voice; only after "Netbeast"
    public static string VoiceDevice = ""; // preferred microphone (product name) for voice control; "" = system default
    public static int VoiceStrictness = 1; // how sure voice must be: 0 relaxed, 1 balanced, 2 strict (fewer stray commands)
    public static bool VoiceConfirmOpen = true; // show a 7-second countdown with Cancel before a game heard by voice is opened
    public static bool VoiceGames = true; // allow opening/closing games by voice (off = music control only, no stray launches)
    public static bool DisplayProfilesOn; // switch the monitor's resolution/refresh for a game, then restore when you stop
    public static Dictionary<string, string> DisplayProfiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // game key -> "WxH@Hz"

    public static string DisplayProfile(Game g)
    {
        string v;
        return g != null && DisplayProfiles.TryGetValue(g.Key, out v) ? v : "";
    }

    public static void SetDisplayProfile(Game g, string mode)
    {
        if (g == null)
            return;
        if (string.IsNullOrEmpty(mode))
            DisplayProfiles.Remove(g.Key);
        else
            DisplayProfiles[g.Key] = mode;
        Save();
    }

    public static bool Transparent = true; // see-through windows
    public static int OpacityLevel = 95;
    public static string HidusbfSetup = "";
    public static string SeenVersion = ""; // the newest version of Netbeast that has run here (for "what's new" after an update)
    public static bool HelperAtStartup;
    public static bool PerfGroupJoined; // asked Windows to add this account to Performance Log Users (counts after signing back in)        // ask for the CPU temperature helper each time Netbeast opens (off: start it from the bar)
    public static bool Overlay; // show a small CPU-temp/FPS overlay over running games
    public static int OverlayCorner; // 0 top-left, 1 top-right, 2 bottom-left, 3 bottom-right
    public static string QuickKey = ""; // the key that opens the search box from anywhere ("": Netbeast picks one that's free)
    public static bool CloseStartupLaunchers = true; // launchers that start with Windows are closed too when nothing needs them
    public static bool MinimizeLaunchers; // minimize a store launcher to the taskbar when its game starts
    public static bool StreamerMode,
        StreamTwitch = true,
        StreamKick,
        StreamYouTube,
        StreamRumble,
        StreamTikTok,
        StreamOnlyLive,
        StreamChangeTitle;
    public static string StreamPlayingTitle = "Playing {game}",
        StreamIdleTitle = "",
        StreamIdleCategory = "Just Chatting";
    public static Dictionary<string, string> Profiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // game key -> AntiMicroX profile        // the person's own copy of HIDUSBF's SETUP.EXE             // percent, when see-through windows are on   // back up a game's saves after you finish playing it   // a music file for the intro, chosen by the person; "" = Netbeast's own
    public static List<string> Added = new List<string>();
    public static List<EmulatorSetup> Emulators = new List<EmulatorSetup>();

    // Back to the defaults: keeps only your own data (favourites, games you added, learned TikTok categories); Netbeast restarts after
    public static void ResetToDefault()
    {
        var keep = new[] { "favorites", "added", "tiktokCategories", "myThemes", "seenVersion" };
        var lines = new List<string>();
        try
        {
            if (File.Exists(file))
                lines = File.ReadAllLines(file).Where(l => keep.Any(k => l.StartsWith(k + "="))).ToList();
        }
        catch { }
        lines.Add(Since12); // (a file must exist, or Netbeast would import old settings again)
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllLines(file, lines.ToArray());
        Frozen = true;
        CloudSave.Disconnect(); // otherwise the cloud save would bring the old settings straight back
    }

    // What's on from the start changed in 1.2. Settings from before keep what was on then, also where the file doesn't mention it
    const string Since12 = "defaults=1.2";

    public static void Load()
    {
        try
        {
            if (!File.Exists(file))
            {
                FirstRun = true;
                Import();
                return;
            }
            var saved = File.ReadAllLines(file);
            if (!saved.Contains(Since12))
            {
                ShowNews = MiniPlayer = UseAntiMicro = true;
                Transparent = false;
                OpacityLevel = 88;
            }
            foreach (var line in saved)
            {
                int i = line.IndexOf('=');
                if (i < 0)
                    continue;
                string k = line.Substring(0, i),
                    v = line.Substring(i + 1);
                if (k == "city")
                    City = v;
                else if (k == "autoClose")
                    AutoClose = v != "0";
                else if (k == "checkUpdates")
                    CheckUpdates = v != "0";
                else if (k == "showNews")
                    ShowNews = v != "0";
                else if (k == "driveRescan")
                    DriveRescan = v != "0";
                else if (k == "controller")
                    Controller = v != "0";
                else if (k == "epicDirect")
                    EpicDirect = v != "0";
                else if (k == "steamDirect")
                    SteamDirect = v != "0";
                else if (k == "listView")
                    ListView = v == "1";
                else if (k == "cpuTemp")
                    CpuTemp = v == "1";
                else if (k == "theme")
                    Theme = v;
                else if (k == "priority")
                    Priority = v;
                else if (k == "accent")
                    Accent = v;
                else if (k == "monitor")
                    Monitor = v;
                else if (k == "lastBounds")
                    LastBounds = v;
                else if (k == "favorites")
                    foreach (var h in v.Split('|'))
                    {
                        if (h.Trim() != "")
                            Favorites.Add(h.Trim());
                    }
                else if (k == "wishlist")
                    foreach (var h in v.Split('|'))
                    {
                        if (h.Trim() != "")
                            Wishlist.Add(h.Trim());
                    }
                else if (k == "hiddenParts")
                    HiddenParts = new HashSet<string>(
                        v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries),
                        StringComparer.OrdinalIgnoreCase
                    );
                else if (k == "myThemes")
                    MyThemes = v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                else if (k == "hiddenGames")
                    foreach (var h in v.Split('|'))
                    {
                        if (h.Trim() != "")
                            HiddenGames.Add(h.Trim());
                    }
                else if (k == "subscriptions")
                    foreach (var h in v.Split('|'))
                    {
                        if (h.Trim() != "")
                            Subscriptions.Add(h.Trim());
                    }
                else if (k == "wishlistExtra" && v.Trim() != "")
                    WishlistExtra.Add(v.Trim());
                else if (k == "discordRpc")
                    DiscordRpc = v == "1";
                else if (k == "obsOn")
                    ObsOn = v == "1";
                else if (k == "clipOn")
                    ClipOn = v == "1";
                else if (k == "clipKey")
                    ClipKey = v;
                else if (k == "voiceKey")
                    VoiceKey = v;
                else if (k == "quickKey")
                    QuickKey = v.Trim();
                else if (k == "linuxRunner")
                    LinuxRunner = v;
                else if (k == "language")
                    Language = v;
                else if (k == "storeSaves")
                    StoreSaves = v == "1";
                else if (k == "skipVersion")
                    SkipVersion = v.Trim();
                else if (k == "discordIdle")
                    DiscordIdle = v == "1";
                else if (k == "discordAppId")
                    DiscordAppId = v.Trim() == "1404063855583297538" ? "" : v.Trim(); // (Netbeast's own first one: the built-in one took over)
                else if (k == "discordAnnounce")
                    DiscordAnnounce = v == "1";
                else if (k == "discordAnnounceWebhook")
                    DiscordAnnounceWebhook = v.Trim();
                else if (k == "completion" && v.Trim() != "")
                    foreach (var e in v.Split('|'))
                    {
                        int gt = e.LastIndexOf('>');
                        if (gt > 0)
                            Completion[e.Substring(0, gt)] = e.Substring(gt + 1);
                    }
                else if (k == "ratings" && v.Trim() != "")
                    foreach (var e in v.Split('|'))
                    {
                        int gt = e.LastIndexOf('>');
                        int r;
                        if (gt > 0 && int.TryParse(e.Substring(gt + 1), out r))
                            Ratings[e.Substring(0, gt)] = r;
                    }
                else if (k == "collection" && v.Trim() != "")
                {
                    var parts = v.Split('\t');
                    if (parts.Length >= 1 && parts[0] != "")
                    {
                        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int ci = 1; ci < parts.Length; ci++)
                            if (parts[ci] != "")
                                set.Add(parts[ci]);
                        Collections[parts[0]] = set;
                    }
                }
                else if (k == "preset" && v.Trim() != "")
                    FilterPresets.Add(v);
                else if (k == "sort")
                    Sort = v;
                else if (k == "wrappedShown")
                    WrappedShown = v.Trim();
                else if (k == "backupDir")
                    BackupDir = v;
                else if (k == "autoBackup")
                    AutoBackup = v != "0";
                else if (k == "hoverCard")
                    HoverCard = v != "0";
                else if (k == "reviewScores")
                    ReviewScores = v != "0";
                else if (k == "movingCovers")
                    MovingCovers = v == "1";
                else if (k == "transparent")
                    Transparent = v == "1";
                else if (k == "hidusbf")
                    HidusbfSetup = v;
                else if (k == "seenVersion")
                    SeenVersion = v;
                else if (k == "streamerMode")
                    StreamerMode = v == "1";
                else if (k == "helperAtStartup")
                    HelperAtStartup = v == "1";
                else if (k == "perfGroup")
                    PerfGroupJoined = v == "1";
                else if (k == "overlay")
                    Overlay = v == "1";
                else if (k == "overlayCorner")
                    int.TryParse(v, out OverlayCorner);
                else if (k == "closeStartupLaunchers")
                    CloseStartupLaunchers = v == "1";
                else if (k == "minimizeLaunchers")
                    MinimizeLaunchers = v == "1";
                else if (k == "streamTwitch")
                    StreamTwitch = v != "0";
                else if (k == "streamOnlyLive")
                    StreamOnlyLive = v == "1";
                else if (k == "streamPlaying")
                    StreamPlayingTitle = v;
                else if (k == "streamIdle")
                    StreamIdleTitle = v;
                else if (k == "streamKick")
                    StreamKick = v == "1";
                else if (k == "streamYouTube")
                    StreamYouTube = v == "1";
                else if (k == "streamRumble")
                    StreamRumble = v == "1";
                else if (k == "streamTikTok")
                    StreamTikTok = v == "1";
                else if (k == "tiktokCategories")
                    TikTokCategories = v;
                else if (k == "playerSpotify")
                    PlayerSpotify = v;
                else if (k == "playerOpen")
                    PlayerOpen = v == "1";
                else if (k == "miniPlayer")
                    MiniPlayer = v != "0";
                else if (k == "downloadLimit")
                    int.TryParse(v, out DownloadLimit);
                else if (k == "holdPlaying")
                    HoldPlaying = v != "0";
                else if (k == "holdStreaming")
                    HoldStreaming = v != "0";
                else if (k == "introSound")
                    IntroSound = v != "0";
                else if (k == "menuSounds")
                    MenuSounds = v != "0";
                else if (k == "sendCrashReports")
                    SendCrashReports = v != "0";
                else if (k == "crashWebhook")
                    CrashWebhook = v;
                else if (k == "minimalMode")
                    Minimal = v == "1";
                else if (k == "friendsOpen")
                    FriendsOpen = v == "1";
                else if (k == "friendsOffline")
                    FriendsOffline = v == "1";
                else if (k == "steamChatApp")
                    SteamChatApp = v == "1";
                else if (k == "streamPrivate")
                    StreamPrivate = v != "0";
                else if (k == "discordDocked")
                    DiscordDocked = v == "1";
                else if (k == "steamChatDocked")
                    SteamChatDocked = v == "1";
                else if (k == "epicStoreSignIn")
                    EpicStoreSignIn = v == "1";
                else if (k == "xboxMicDocked")
                    XboxMicDocked = v == "1";
                else if (k == "xboxSound")
                    XboxSound = v == "1";
                else if (k == "xboxHoldToTalk")
                    XboxHoldToTalk = v == "1";
                else if (k == "xboxAutoConnect")
                    XboxAutoConnect = v == "1";
                else if (k == "xboxReconnect")
                    XboxReconnect = v == "1";
                else if (k == "xboxPad")
                {
                    int n;
                    XboxPad = int.TryParse(v, out n) && n >= 1 && n <= 4 ? n : 0;
                }
                else if (k == "friendsTab")
                    FriendsTab = v == "Xbox" || v == "GOG" ? v : "Steam";
                else if (k == "xboxMuteKey")
                    XboxMuteKey = v;
                else if (k == "xboxMicDevice")
                    XboxMicDevice = v;
                else if (k == "xboxSoundDevice")
                    XboxSoundDevice = v;
                else if (k == "storeDocked")
                    StoreDocked = v == "1";
                else if (k == "defenderAsked")
                    DefenderAsked = v == "1";
                else if (k == "useAntiMicro")
                    UseAntiMicro = v != "0";
                else if (k == "holidayThemes")
                    HolidayThemes = v != "0";
                else if (k == "voiceCommands")
                    VoiceCommands = v == "1";
                else if (k == "voiceWake")
                    VoiceWake = v != "0";
                else if (k == "voiceDevice")
                    VoiceDevice = v;
                else if (k == "voiceStrictness")
                {
                    int s;
                    if (int.TryParse(v, out s))
                        VoiceStrictness = Math.Max(0, Math.Min(2, s));
                }
                else if (k == "voiceGames")
                    VoiceGames = v != "0";
                else if (k == "voiceConfirmOpen")
                    VoiceConfirmOpen = v != "0";
                else if (k == "displayProfilesOn")
                    DisplayProfilesOn = v == "1";
                else if (k == "displayProfiles" && v.Trim() != "")
                    foreach (var entry in v.Split('\t'))
                    {
                        int bar = entry.LastIndexOf('|');
                        if (bar > 0)
                            DisplayProfiles[entry.Substring(0, bar)] = entry.Substring(bar + 1);
                    }
                else if (k == "streamChangeTitle")
                    StreamChangeTitle = v == "1";
                else if (k == "streamIdleCategory")
                    StreamIdleCategory = v;
                else if (k == "profiles")
                    foreach (var entry in v.Split('\t'))
                    {
                        int bar = entry.LastIndexOf('|');
                        if (bar > 0)
                            Profiles[entry.Substring(0, bar)] = entry.Substring(bar + 1);
                    }
                else if (k == "opacity")
                {
                    int o;
                    if (int.TryParse(v, out o))
                        OpacityLevel = Math.Max(50, Math.Min(100, o));
                }
                else if (k == "hidden")
                    foreach (var h in v.Split(','))
                    {
                        if (h.Trim() != "")
                            Hidden.Add(h.Trim());
                    }
                else if (k == "added" && v.Trim() != "")
                    Added.Add(v.Trim());
                else if (k == "emu")
                {
                    var e = EmulatorSetup.Parse(v);
                    if (e != null)
                        Emulators.Add(e);
                }
            }
        }
        catch { }
    }

    // Carry over games and settings saved by earlier versions
    static void Import()
    {
        var app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Program.Try(() =>
        {
            var f = Path.Combine(app, "GameHub.txt");
            if (File.Exists(f))
                Added.AddRange(File.ReadAllLines(f).Select(l => l.Trim()).Where(l => l != ""));
        });
        Program.Try(() =>
        {
            var f = Path.Combine(app, "GameHubCity2.txt");
            if (File.Exists(f))
                City = File.ReadAllText(f).Trim();
        });
        AutoClose = !File.Exists(Path.Combine(app, "NetbeastKeepLaunchers.txt"));
        Save();
    }

    public static string WrappedShown = ""; // the day the weekly Gaming Wrapped last opened by itself
    public static bool Frozen; // the file was just replaced (restore, reset, joining a cloud save) and Netbeast is about to restart: don't write the old settings over it

    public static void Save()
    {
        if (Frozen)
            return;
        try
        {
            var lines = new List<string>
            {
                Since12,
                "city=" + City,
                "autoClose=" + (AutoClose ? "1" : "0"),
                "checkUpdates=" + (CheckUpdates ? "1" : "0"),
                "showNews=" + (ShowNews ? "1" : "0"),
                "driveRescan=" + (DriveRescan ? "1" : "0"),
                "controller=" + (Controller ? "1" : "0"),
                "epicDirect=" + (EpicDirect ? "1" : "0"),
                "steamDirect=" + (SteamDirect ? "1" : "0"),
                "listView=" + (ListView ? "1" : "0"),
                "cpuTemp=" + (CpuTemp ? "1" : "0"),
                "theme=" + Theme,
                "accent=" + Accent,
                "priority=" + Priority,
                "monitor=" + Monitor,
                "lastBounds=" + LastBounds,
                "hiddenParts=" + string.Join(",", HiddenParts.ToArray()),
                "myThemes=" + string.Join("|", MyThemes.ToArray()),
                "hidden=" + string.Join(",", Hidden.ToArray()),
                "favorites=" + string.Join("|", Favorites.ToArray()),
                "wishlist=" + string.Join("|", Wishlist.ToArray()),
                "hiddenGames=" + string.Join("|", HiddenGames.ToArray()),
                "subscriptions=" + string.Join("|", Subscriptions.ToArray()),
                "discordRpc=" + (DiscordRpc ? "1" : "0"),
                "obsOn=" + (ObsOn ? "1" : "0"),
                "clipOn=" + (ClipOn ? "1" : "0"),
                "clipKey=" + ClipKey,
                "voiceKey=" + VoiceKey,
                "quickKey=" + QuickKey,
                "linuxRunner=" + LinuxRunner,
                "language=" + Language,
                "storeSaves=" + (StoreSaves ? "1" : "0"),
                "skipVersion=" + SkipVersion,
                "discordIdle=" + (DiscordIdle ? "1" : "0"),
                "discordAppId=" + DiscordAppId,
                "discordAnnounce=" + (DiscordAnnounce ? "1" : "0"),
                "discordAnnounceWebhook=" + DiscordAnnounceWebhook,
                "completion=" + string.Join("|", Completion.Select(kv => kv.Key + ">" + kv.Value).ToArray()),
                "ratings=" + string.Join("|", Ratings.Select(kv => kv.Key + ">" + kv.Value).ToArray()),
                "sort=" + Sort,
                "backupDir=" + BackupDir,
                "autoBackup=" + (AutoBackup ? "1" : "0"),
                "hoverCard=" + (HoverCard ? "1" : "0"),
                "reviewScores=" + (ReviewScores ? "1" : "0"),
                "movingCovers=" + (MovingCovers ? "1" : "0"),
                "transparent=" + (Transparent ? "1" : "0"),
                "opacity=" + OpacityLevel,
                "hidusbf=" + HidusbfSetup,
                "seenVersion=" + SeenVersion,
                "streamerMode=" + (StreamerMode ? "1" : "0"),
                "helperAtStartup=" + (HelperAtStartup ? "1" : "0"),
                "perfGroup=" + (PerfGroupJoined ? "1" : "0"),
                "overlay=" + (Overlay ? "1" : "0"),
                "overlayCorner=" + OverlayCorner,
                "minimizeLaunchers=" + (MinimizeLaunchers ? "1" : "0"),
                "streamTwitch=" + (StreamTwitch ? "1" : "0"),
                "streamOnlyLive=" + (StreamOnlyLive ? "1" : "0"),
                "steamChatApp=" + (SteamChatApp ? "1" : "0"),
                "closeStartupLaunchers=" + (CloseStartupLaunchers ? "1" : "0"),
                "downloadLimit=" + DownloadLimit,
                "holdPlaying=" + (HoldPlaying ? "1" : "0"),
                "holdStreaming=" + (HoldStreaming ? "1" : "0"),
                "introSound=" + (IntroSound ? "1" : "0"),
                "streamPlaying=" + StreamPlayingTitle,
                "streamIdle=" + StreamIdleTitle,
                "streamKick=" + (StreamKick ? "1" : "0"),
                "streamYouTube=" + (StreamYouTube ? "1" : "0"),
                "streamRumble=" + (StreamRumble ? "1" : "0"),
                "streamTikTok=" + (StreamTikTok ? "1" : "0"),
                "tiktokCategories=" + TikTokCategories,
                "playerSpotify=" + PlayerSpotify,
                "playerOpen=" + (PlayerOpen ? "1" : "0"),
                "miniPlayer=" + (MiniPlayer ? "1" : "0"),
                "menuSounds=" + (MenuSounds ? "1" : "0"),
                "sendCrashReports=" + (SendCrashReports ? "1" : "0"),
                "crashWebhook=" + CrashWebhook,
                "minimalMode=" + (Minimal ? "1" : "0"),
                "friendsOpen=" + (FriendsOpen ? "1" : "0"),
                "friendsOffline=" + (FriendsOffline ? "1" : "0"),
                "streamPrivate=" + (StreamPrivate ? "1" : "0"),
                "discordDocked=" + (DiscordDocked ? "1" : "0"),
                "steamChatDocked=" + (SteamChatDocked ? "1" : "0"),
                "storeDocked=" + (StoreDocked ? "1" : "0"),
                "xboxMicDocked=" + (XboxMicDocked ? "1" : "0"),
                "xboxSound=" + (XboxSound ? "1" : "0"),
                "xboxHoldToTalk=" + (XboxHoldToTalk ? "1" : "0"),
                "xboxAutoConnect=" + (XboxAutoConnect ? "1" : "0"),
                "xboxReconnect=" + (XboxReconnect ? "1" : "0"),
                "xboxPad=" + XboxPad,
                "friendsTab=" + FriendsTab,
                "xboxMuteKey=" + XboxMuteKey,
                "xboxMicDevice=" + XboxMicDevice,
                "xboxSoundDevice=" + XboxSoundDevice,
                "epicStoreSignIn=" + (EpicStoreSignIn ? "1" : "0"),
                "defenderAsked=" + (DefenderAsked ? "1" : "0"),
                "useAntiMicro=" + (UseAntiMicro ? "1" : "0"),
                "holidayThemes=" + (HolidayThemes ? "1" : "0"),
                "voiceCommands=" + (VoiceCommands ? "1" : "0"),
                "voiceWake=" + (VoiceWake ? "1" : "0"),
                "streamChangeTitle=" + (StreamChangeTitle ? "1" : "0"),
                "streamIdleCategory=" + StreamIdleCategory,
                "profiles=" + string.Join("\t", Profiles.Select(kv => kv.Key + "|" + kv.Value).ToArray()),
                "wrappedShown=" + WrappedShown,
                "voiceDevice=" + VoiceDevice,
                "voiceStrictness=" + VoiceStrictness,
                "voiceGames=" + (VoiceGames ? "1" : "0"),
                "voiceConfirmOpen=" + (VoiceConfirmOpen ? "1" : "0"),
                "displayProfilesOn=" + (DisplayProfilesOn ? "1" : "0"),
                "displayProfiles=" + string.Join("\t", DisplayProfiles.Select(kv => kv.Key + "|" + kv.Value).ToArray()),
            };
            lines.AddRange(Added.Distinct(StringComparer.OrdinalIgnoreCase).Select(a => "added=" + a));
            lines.AddRange(WishlistExtra.Distinct(StringComparer.OrdinalIgnoreCase).Select(w => "wishlistExtra=" + w));
            lines.AddRange(Collections.Select(kv => "collection=" + kv.Key + "\t" + string.Join("\t", kv.Value.ToArray())));
            lines.AddRange(FilterPresets.Select(p => "preset=" + p));
            lines.AddRange(Emulators.Select(e => "emu=" + e.Save()));
            File.WriteAllLines(file, lines.ToArray());
        }
        catch { }
    }
}
