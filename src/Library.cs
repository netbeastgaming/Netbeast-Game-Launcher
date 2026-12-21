// Netbeast - finding installed games and their artwork
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

class Game {
  public string Name, Store, Target, Args = "", Folder, AppId;
  public string Platform, WatchExe, RomFile, RomRoot;   // emulated games
  public string Drive;                 // drive or mount point the game is on
  public long Size;                    // bytes, when the launcher records it
  public List<Game> Copies;            // all installs of this game, when there is more than one
  public string EpicExe, EpicCommand, EpicNs, EpicItem;   // Epic: program file and launch options from its install record
  public bool EpicOffline, EpicOwnership;
  public DateTime? LastPlayed;         // from Netbeast's own record or the launcher's
  public double MinutesPlayed;         // time played when started from Netbeast
  public Image Cover, Logo;
  public bool NoLauncher;
  public string Key { get { return Store + ":" + (AppId ?? Target).ToLowerInvariant(); } }
}

static class Library {
  public const int CoverW = 176, CoverH = 256;
  public static string SteamRoot;
  public static string EpicNote = "";
  public static readonly string[] Launchers = Program.Linux ? new[] { "Steam", "Epic", "GOG", "Emulators" } : new[] { "Steam", "Epic", "Rockstar", "GOG", "Ubisoft", "EA", "Battle.net", "Emulators" };
  static bool On(string store) { return !Settings.Hidden.Contains(store); }

  public static List<Game> Scan() {
    var games = new List<Game>();
    if (Program.Linux) {
      if (On("Steam")) Program.Try(() => Steam(games));
      if (On("Epic")) Program.Try(() => HeroicEpic(games));
      if (On("GOG")) Program.Try(() => HeroicGog(games));
      EpicNote = "";
      if (On("Emulators")) Program.Try(() => Roms.Scan(games));
      Program.Try(() => Added(games));
      return Finish(games);
    }
    if (On("Steam")) Program.Try(() => Steam(games));
    if (On("Epic")) Program.Try(() => Epic(games)); else EpicNote = "";
    if (On("Rockstar")) Program.Try(() => Rockstar(games));
    if (On("GOG")) Program.Try(() => Gog(games));
    if (On("Ubisoft")) Program.Try(() => Ubisoft(games));
    if (On("EA")) Program.Try(() => Ea(games));
    if (On("Battle.net")) Program.Try(() => BattleNet(games));
    if (On("Emulators")) Program.Try(() => Roms.Scan(games));
    Program.Try(() => Added(games));
    return Finish(games);
  }

  static List<Game> Finish(List<Game> games) {
    var unique = games.GroupBy(g => g.Key).Select(x => x.First()).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
    foreach (var g in unique) Program.Try(() => g.NoLauncher = RunsAlone(g));
    Program.Try(() => Storage.Mark(unique));
    Program.Try(() => PlayHistory.Apply(unique));
    return unique;
  }

  static string Reg(RegistryKey root, string key, string value) {
    using (var k = root.OpenSubKey(key)) return k == null ? null : k.GetValue(value) as string;
  }

  static long ParseLong(string s) { long v; return long.TryParse(s, out v) ? v : 0; }
  // Steam stores the last-played time as seconds since 1970
  static DateTime? SteamDate(string s) {
    long v = ParseLong(s);
    if (v <= 0) return null;
    return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(v).ToLocalTime();
  }

  static string VdfValue(string text, string key) {
    var m = Regex.Match(text, "\"" + key + "\"\\s+\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.IgnoreCase);
    return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : null;
  }

  // ---------- Steam ----------
  static void Steam(List<Game> games) {
    string root;
    if (Program.Linux) {
      var home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
      root = new[] { ".local/share/Steam", ".steam/steam", ".steam/root", ".var/app/com.valvesoftware.Steam/.local/share/Steam" }
        .Select(p => Path.Combine(home, p)).FirstOrDefault(p => Directory.Exists(Path.Combine(p, "steamapps")));
      if (root == null) return;
    } else {
      root = Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
      if (root == null) return;
      root = root.Replace('/', '\\');
    }
    SteamRoot = root;
    var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
    var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
    if (File.Exists(vdf))
      foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
        libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
    var skip = new[] { "228980" }; // Steamworks Common Redistributables
    foreach (var lib in libs) Program.Try(() => {
      foreach (var file in Directory.GetFiles(Path.Combine(lib, "steamapps"), "appmanifest_*.acf")) {
        var t = File.ReadAllText(file);
        var id = VdfValue(t, "appid"); var name = VdfValue(t, "name");
        if (id == null || name == null || skip.Contains(id)) continue;
        if (name.StartsWith("Steamworks") || name.StartsWith("Steam Linux Runtime") || name.StartsWith("Proton")) continue;
        games.Add(new Game {
          Name = name, Store = "Steam", AppId = id,
          Target = Program.Linux ? "steam://rungameid/" + id : Path.Combine(root, "steam.exe"),
          Args = Program.Linux ? "" : "-silent -applaunch " + id,
          Folder = Path.Combine(lib, "steamapps", "common", VdfValue(t, "installdir") ?? ""),
          Size = ParseLong(VdfValue(t, "SizeOnDisk")),
          LastPlayed = SteamDate(VdfValue(t, "LastPlayed"))
        });
      }
    });
  }

  // ---------- Epic ----------
  class EpicApp { public string App, Name, Folder, Ns, Item, Exe, Command; public long Size; public bool Offline = true, Ownership; }

  // How the Epic launcher would start the game, from its install record
  static void LaunchInfo(string manifest, EpicApp e) {
    var exe = Json.Text(manifest, "LaunchExecutable");
    if (exe != "") e.Exe = exe.Replace('/', '\\').TrimStart('\\');
    e.Command = Json.Text(manifest, "LaunchCommand");
    e.Offline = !Regex.IsMatch(manifest, "\"bCanRunOffline\"\\s*:\\s*false", RegexOptions.IgnoreCase);
    e.Ownership = Json.Text(manifest, "OwnershipToken").Equals("true", StringComparison.OrdinalIgnoreCase) || Json.True(manifest, "OwnershipToken");
  }

  static string EpicUri(EpicApp e) {
    var id = string.IsNullOrEmpty(e.Ns) || string.IsNullOrEmpty(e.Item) ? e.App : e.Ns + "%3A" + e.Item + "%3A" + e.App;
    return "com.epicgames.launcher://apps/" + id + "?action=launch&silent=true";
  }

  static void Epic(List<Game> games) {
    var found = new Dictionary<string, EpicApp>(StringComparer.OrdinalIgnoreCase);
    Func<string, EpicApp> slot = app => { EpicApp e; if (!found.TryGetValue(app, out e)) found[app] = e = new EpicApp { App = app }; return e; };
    var data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    // 1. Epic's list of installed apps
    Program.Try(() => {
      var dat = File.ReadAllText(Path.Combine(data, @"Epic\UnrealEngineLauncher\LauncherInstalled.dat"));
      foreach (var o in Json.Objects(dat, "AppName")) {
        var app = Json.Text(o, "AppName"); var folder = Json.Text(o, "InstallLocation");
        if (app == "" || folder == "" || !Directory.Exists(folder)) continue;
        var e = slot(app); e.Folder = folder;
        if (Json.Text(o, "NamespaceId") != "") e.Ns = Json.Text(o, "NamespaceId");
        if (Json.Text(o, "ItemId") != "") e.Item = Json.Text(o, "ItemId");
      }
    });

    // 2. Per-game manifests (give the proper display name)
    var dirs = new List<string> { Path.Combine(data, @"Epic\EpicGamesLauncher\Data\Manifests") };
    Program.Try(() => { var d = Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", "AppDataPath"); if (d != null) dirs.Add(Path.Combine(d, "Manifests")); });
    foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
      foreach (var file in Directory.GetFiles(dir, "*.item")) Program.Try(() => {
        var t = File.ReadAllText(file);
        var app = Json.Text(t, "AppName"); var main = Json.Text(t, "MainGameAppName");
        if (app == "" || (main != "" && !main.Equals(app, StringComparison.OrdinalIgnoreCase))) return; // add-ons
        if (Json.True(t, "bIsIncompleteInstall")) return;
        var folder = Json.Text(t, "InstallLocation");
        if (folder != "" && !Directory.Exists(folder)) return;
        var e = slot(app);
        e.Name = Json.Text(t, "DisplayName");
        e.Size = ParseLong(Json.Number(t, "InstallSize"));
        LaunchInfo(t, e);
        if (folder != "") e.Folder = folder;
        if (Json.Text(t, "CatalogNamespace") != "") e.Ns = Json.Text(t, "CatalogNamespace");
        if (Json.Text(t, "CatalogItemId") != "") e.Item = Json.Text(t, "CatalogItemId");
      });

    // 3. Look on every drive for Epic game folders the lists missed
    foreach (var drive in DriveInfo.GetDrives()) Program.Try(() => {
      if (drive.IsReady && (drive.DriveType == DriveType.Fixed || drive.DriveType == DriveType.Removable))
        Walk(drive.RootDirectory, 0, found, slot);
    });

    foreach (var e in found.Values) {
      if (e.Folder == null) continue;
      bool fortnite = e.App.Equals("Fortnite", StringComparison.OrdinalIgnoreCase);
      games.Add(new Game {
        Name = fortnite ? "Fortnite" : (string.IsNullOrEmpty(e.Name) ? Path.GetFileName(e.Folder.TrimEnd('\\')) : e.Name),
        Store = "Epic", AppId = e.App, Folder = e.Folder, Size = e.Size,
        EpicExe = e.Exe != null ? Path.Combine(e.Folder, e.Exe) : null, EpicCommand = e.Command, EpicNs = e.Ns, EpicItem = e.Item,
        EpicOffline = e.Offline, EpicOwnership = e.Ownership,
        Target = fortnite ? "com.epicgames.launcher://apps/Fortnite?action=launch&silent=true" : EpicUri(e)
      });
    }
    EpicNote = "Epic: " + games.Count(g => g.Store == "Epic") + " found";
  }

  static readonly string[] skipDirs = { "Windows", "$Recycle.Bin", "System Volume Information", "Recovery", "PerfLogs", "AppData", "node_modules" };

  static void Walk(DirectoryInfo dir, int depth, Dictionary<string, EpicApp> found, Func<string, EpicApp> slot) {
    if (Directory.Exists(Path.Combine(dir.FullName, "FortniteGame"))) {
      var e = slot("Fortnite"); if (e.Folder == null) e.Folder = dir.FullName;
      return;
    }
    var store = Path.Combine(dir.FullName, ".egstore");
    if (Directory.Exists(store)) {
      var file = Directory.GetFiles(store, "*.mancpn").FirstOrDefault();
      if (file != null) {
        var t = File.ReadAllText(file); var app = Json.Text(t, "AppName");
        if (app != "") {
          var e = slot(app);
          if (e.Folder == null) e.Folder = dir.FullName;
          if (e.Ns == null && Json.Text(t, "CatalogNamespace") != "") e.Ns = Json.Text(t, "CatalogNamespace");
          if (e.Item == null && Json.Text(t, "CatalogItemId") != "") e.Item = Json.Text(t, "CatalogItemId");
        }
      }
      return;
    }
    if (depth >= 5) return;
    foreach (var sub in dir.GetDirectories()) {
      if (skipDirs.Contains(sub.Name, StringComparer.OrdinalIgnoreCase) || (sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
      Program.Try(() => Walk(sub, depth + 1, found, slot));
    }
  }

  // ---------- Heroic Games Launcher (Epic and GOG on Linux) ----------
  static string HeroicFile(params string[] parts) {
    var home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
    foreach (var root in new[] { ".config/heroic", ".var/app/com.heroicgameslauncher.hgl/config/heroic" }) {
      var f = Path.Combine(new[] { home, root }.Concat(parts).ToArray());
      if (File.Exists(f)) return f;
    }
    return null;
  }

  static void HeroicEpic(List<Game> games) {
    var file = HeroicFile("legendaryConfig", "legendary", "installed.json");
    if (file == null) return;
    var json = File.ReadAllText(file);
    var starts = Regex.Matches(json, "\"app_name\"").Cast<Match>().Select(m => m.Index).ToList();
    for (int i = 0; i < starts.Count; i++) {
      var part = json.Substring(starts[i], (i + 1 < starts.Count ? starts[i + 1] : json.Length) - starts[i]);
      var app = Json.Text(part, "app_name"); var dir = Json.Text(part, "install_path");
      if (app == "" || dir == "" || Json.True(part, "is_dlc") || !Directory.Exists(dir)) continue;
      var title = Json.Text(part, "title");
      games.Add(new Game { Name = title != "" ? title : Path.GetFileName(dir), Store = "Epic", AppId = app, Folder = dir, Size = ParseLong(Json.Number(part, "install_size")),
        Target = "heroic://launch?appName=" + Uri.EscapeDataString(app) + "&runner=legendary" });
    }
  }

  static void HeroicGog(List<Game> games) {
    var file = HeroicFile("gog_store", "installed.json");
    if (file == null) return;
    var json = File.ReadAllText(file);
    var starts = Regex.Matches(json, "\"appName\"").Cast<Match>().Select(m => m.Index).ToList();
    for (int i = 0; i < starts.Count; i++) {
      var part = json.Substring(starts[i], (i + 1 < starts.Count ? starts[i + 1] : json.Length) - starts[i]);
      var app = Json.Text(part, "appName"); var dir = Json.Text(part, "install_path");
      if (app == "" || dir == "" || !Directory.Exists(dir)) continue;
      games.Add(new Game { Name = Path.GetFileName(dir.TrimEnd('/')), Store = "GOG", AppId = app, Folder = dir,
        Target = "heroic://launch?appName=" + Uri.EscapeDataString(app) + "&runner=gog" });
    }
  }

  // ---------- Rockstar ----------
  static void Rockstar(List<Game> games) {
    var exes = new[] { "PlayGTAV.exe", "GTA5_Enhanced.exe", "PlayRDR2.exe", "PlayGTAIV.exe", "PlayMaxPayne3.exe", "PlayLANoire.exe", "PlayBully.exe", "RDR.exe" };
    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Rockstar Games")) {
      if (k == null) return;
      foreach (var sub in k.GetSubKeyNames()) Program.Try(() => {
        if (sub == "Launcher" || sub.Contains("Social Club")) return;
        using (var g = k.OpenSubKey(sub)) {
          var folder = g.GetValue("InstallFolder") as string;
          if (folder == null || !Directory.Exists(folder)) return;
          var exe = exes.Select(n => Path.Combine(folder, n)).FirstOrDefault(File.Exists);
          if (exe != null) games.Add(new Game { Name = sub, Store = "Rockstar", Target = exe, Folder = folder });
        }
      });
    }
  }

  // ---------- GOG ----------
  static void Gog(List<Game> games) {
    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games")) {
      if (k == null) return;
      foreach (var id in k.GetSubKeyNames()) Program.Try(() => {
        using (var g = k.OpenSubKey(id)) {
          var name = g.GetValue("gameName") as string; var exe = g.GetValue("exe") as string;
          if (name == null || exe == null || !File.Exists(exe)) return;
          if (!string.IsNullOrEmpty(g.GetValue("dependsOn") as string)) return; // add-ons
          games.Add(new Game { Name = name, Store = "GOG", AppId = id, Target = exe, Args = g.GetValue("launchParam") as string ?? "", Folder = g.GetValue("path") as string });
        }
      });
    }
  }

  // ---------- Ubisoft Connect ----------
  static void Ubisoft(List<Game> games) {
    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs")) {
      if (k == null) return;
      foreach (var id in k.GetSubKeyNames()) Program.Try(() => {
        using (var g = k.OpenSubKey(id)) {
          var dir = g.GetValue("InstallDir") as string;
          if (dir == null) return;
          dir = dir.Replace('/', '\\').TrimEnd('\\');
          if (!Directory.Exists(dir)) return;
          games.Add(new Game { Name = Path.GetFileName(dir), Store = "Ubisoft", AppId = id, Folder = dir, Target = "uplay://launch/" + id + "/0" });
        }
      });
    }
  }

  // ---------- EA app ----------
  static void Ea(List<Game> games) {
    foreach (var root in new[] { @"SOFTWARE\WOW6432Node\EA Games", @"SOFTWARE\WOW6432Node\Electronic Arts" })
      using (var k = Registry.LocalMachine.OpenSubKey(root)) {
        if (k == null) continue;
        foreach (var name in k.GetSubKeyNames()) Program.Try(() => {
          if (name.Contains("EA Desktop") || name.Contains("EA app") || name.Contains("Origin")) return;
          using (var g = k.OpenSubKey(name)) {
            var dir = g.GetValue("Install Dir") as string;
            if (dir == null || !Directory.Exists(dir)) return;
            var game = new Game { Name = name, Store = "EA", AppId = name, Folder = dir.TrimEnd('\\') };
            game.Target = MainExe(game);
            if (game.Target != null) games.Add(game);
          }
        });
      }
  }

  // ---------- Battle.net (found through Windows' list of installed programs) ----------
  static void BattleNet(List<Game> games) {
    foreach (var root in new[] { @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall" })
      using (var k = Registry.LocalMachine.OpenSubKey(root)) {
        if (k == null) continue;
        foreach (var id in k.GetSubKeyNames()) Program.Try(() => {
          using (var g = k.OpenSubKey(id)) {
            var uninstall = g.GetValue("UninstallString") as string ?? "";
            var name = g.GetValue("DisplayName") as string;
            var dir = g.GetValue("InstallLocation") as string;
            if (name == null || dir == null || name == "Battle.net") return;
            if (uninstall.IndexOf("Battle.net", StringComparison.OrdinalIgnoreCase) < 0 && uninstall.IndexOf("Blizzard Uninstaller", StringComparison.OrdinalIgnoreCase) < 0) return;
            if (!Directory.Exists(dir)) return;
            var game = new Game { Name = name, Store = "Battle.net", AppId = id, Folder = dir.TrimEnd('\\') };
            game.Target = MainExe(game);
            if (game.Target != null) games.Add(game);
          }
        });
      }
  }

  // ---------- Added by hand ----------
  static void Added(List<Game> games) {
    foreach (var exe in Settings.Added)
      if (File.Exists(exe))
        games.Add(new Game { Name = Path.GetFileNameWithoutExtension(exe), Store = "Added", Target = exe, Folder = Path.GetDirectoryName(exe) });
  }

  // ---------- Star: no sign of a launcher, store library or anti-cheat ----------
  static readonly string[] launcherSigns = { "steam_api", "eossdk", "easyanticheat", "beservice", "beclient", "battleye", "uplay_", "upc_r", "socialclub", "galaxy.dll", "galaxy64.dll" };

  static bool RunsAlone(Game g) {
    if (g.Store == "Emulators") return false;
    if (Program.Linux && g.Store != "Added") return false;
    if (g.Store == "GOG") return true;
    if (g.Store == "Rockstar" || g.Store == "Ubisoft" || g.Store == "EA" || g.Store == "Battle.net" || g.Name == "Fortnite") return false;
    if (g.Folder == null || !Directory.Exists(g.Folder)) return false;
    bool exe = false;
    foreach (var f in Directory.EnumerateFiles(g.Folder, "*", SearchOption.AllDirectories)) {
      var n = Path.GetFileName(f).ToLowerInvariant();
      if (launcherSigns.Any(s => n.StartsWith(s))) return false;
      if (n.EndsWith(".exe")) exe = true;
    }
    return exe;
  }

  // ---------- Artwork ----------
  static readonly string[] skipExe = { "setup", "unins", "crash", "redist", "anticheat", "prereq", "helper", "report", "launcher", "vc_", "dxsetup", "ue4prereq", "eac" };

  public static string MainExe(Game g) {
    if (g.Target != null && !g.Target.Contains("://") && g.Store != "Steam" && g.Store != "Epic" && File.Exists(g.Target) && g.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return g.Target;
    if (g.Folder == null || !Directory.Exists(g.Folder)) return null;
    var best = new DirectoryInfo(g.Folder).EnumerateFiles("*.exe", SearchOption.AllDirectories)
      .Where(f => !skipExe.Any(w => f.Name.ToLowerInvariant().Contains(w)))
      .OrderByDescending(f => f.Length).FirstOrDefault();
    return best == null ? null : best.FullName;
  }

  public static void LoadArt(Game g) {
    if (g.Store == "Emulators") {
      Program.Try(() => { var f = Roms.FindCover(g); if (f != null) g.Cover = FitCover(f); });
      return;
    }
    if (g.Store == "Steam") Program.Try(() => g.Cover = SteamCover(g.AppId));
    if (g.Cover == null) Program.Try(() => { var exe = MainExe(g); if (exe != null) g.Logo = Native.BigIcon(exe); });
  }

  public static Image FitCover(string file) {
    using (var ms = new MemoryStream(File.ReadAllBytes(file)))
    using (var img = Image.FromStream(ms)) {
      var bmp = new Bitmap(CoverW, CoverH);
      using (var gr = Graphics.FromImage(bmp)) {
        gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
        gr.Clear(Color.Black);
        // fill the tile, cropping the picture's edges if its shape differs
        float scale = Math.Max((float)CoverW / img.Width, (float)CoverH / img.Height);
        float w = img.Width * scale, h = img.Height * scale;
        gr.DrawImage(img, (CoverW - w) / 2, (CoverH - h) / 2, w, h);
      }
      return bmp;
    }
  }

  static Image SteamCover(string id) {
    string file = null;
    if (SteamRoot != null) {
      var cache = Path.Combine(SteamRoot, "appcache", "librarycache");
      var flat = Path.Combine(cache, id + "_library_600x900.jpg");
      var nested = Path.Combine(cache, id);
      if (File.Exists(flat)) file = flat;
      else if (Directory.Exists(nested))
        file = Directory.GetFiles(nested, "library_600x900.jpg", SearchOption.AllDirectories).FirstOrDefault()
            ?? Directory.GetFiles(nested, "library_capsule.jpg", SearchOption.AllDirectories).FirstOrDefault();
    }
    if (file == null) {
      var saved = Path.Combine(Program.DataDir, "covers");
      Directory.CreateDirectory(saved);
      file = Path.Combine(saved, id + ".jpg");
      if (!File.Exists(file)) {
        byte[] data = null;
        foreach (var url in new[] {
          "https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/" + id + "/library_600x900.jpg",
          "https://cdn.cloudflare.steamstatic.com/steam/apps/" + id + "/library_600x900.jpg" }) {
          try { data = Web.Bytes(url); break; } catch { }
        }
        if (data == null) return null;
        File.WriteAllBytes(file, data);
      }
    }
    using (var ms = new MemoryStream(File.ReadAllBytes(file)))
    using (var img = Image.FromStream(ms)) {
      var bmp = new Bitmap(CoverW, CoverH);
      using (var gr = Graphics.FromImage(bmp)) {
        gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
        gr.DrawImage(img, 0, 0, CoverW, CoverH);
      }
      return bmp;
    }
  }
}
