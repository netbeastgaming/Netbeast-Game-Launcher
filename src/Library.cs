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
  public Image Cover, Logo;
  public bool NoLauncher;
  public string Key { get { return Store + ":" + (AppId ?? Target).ToLowerInvariant(); } }
}

static class Library {
  public const int CoverW = 176, CoverH = 256;
  public static string SteamRoot;
  public static string EpicNote = "";

  public static List<Game> Scan() {
    var games = new List<Game>();
    Program.Try(() => Steam(games));
    Program.Try(() => Epic(games));
    Program.Try(() => Rockstar(games));
    Program.Try(() => Gog(games));
    Program.Try(() => Added(games));
    var unique = games.GroupBy(g => g.Key).Select(x => x.First()).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
    foreach (var g in unique) Program.Try(() => g.NoLauncher = RunsAlone(g));
    return unique;
  }

  static string Reg(RegistryKey root, string key, string value) {
    using (var k = root.OpenSubKey(key)) return k == null ? null : k.GetValue(value) as string;
  }

  static string VdfValue(string text, string key) {
    var m = Regex.Match(text, "\"" + key + "\"\\s+\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.IgnoreCase);
    return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : null;
  }

  // ---------- Steam ----------
  static void Steam(List<Game> games) {
    var root = Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
    if (root == null) return;
    root = root.Replace('/', '\\');
    SteamRoot = root;
    var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
    var vdf = Path.Combine(root, @"steamapps\libraryfolders.vdf");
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
          Target = Path.Combine(root, "steam.exe"), Args = "-silent -applaunch " + id,
          Folder = Path.Combine(lib, @"steamapps\common\" + (VdfValue(t, "installdir") ?? ""))
        });
      }
    });
  }

  // ---------- Epic ----------
  class EpicApp { public string App, Name, Folder, Ns, Item; }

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
        Store = "Epic", AppId = e.App, Folder = e.Folder,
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

  // ---------- Added by hand ----------
  static void Added(List<Game> games) {
    foreach (var exe in Settings.Added)
      if (File.Exists(exe))
        games.Add(new Game { Name = Path.GetFileNameWithoutExtension(exe), Store = "Added", Target = exe, Folder = Path.GetDirectoryName(exe) });
  }

  // ---------- Star: no sign of a launcher, store library or anti-cheat ----------
  static readonly string[] launcherSigns = { "steam_api", "eossdk", "easyanticheat", "beservice", "beclient", "battleye", "uplay_", "upc_r", "socialclub", "galaxy.dll", "galaxy64.dll" };

  static bool RunsAlone(Game g) {
    if (g.Store == "GOG") return true;
    if (g.Store == "Rockstar" || g.Name == "Fortnite") return false;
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
    if (g.Store != "Steam" && g.Store != "Epic" && File.Exists(g.Target) && g.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return g.Target;
    if (g.Folder == null || !Directory.Exists(g.Folder)) return null;
    var best = new DirectoryInfo(g.Folder).EnumerateFiles("*.exe", SearchOption.AllDirectories)
      .Where(f => !skipExe.Any(w => f.Name.ToLowerInvariant().Contains(w)))
      .OrderByDescending(f => f.Length).FirstOrDefault();
    return best == null ? null : best.FullName;
  }

  public static void LoadArt(Game g) {
    if (g.Store == "Steam") Program.Try(() => g.Cover = SteamCover(g.AppId));
    if (g.Cover == null) Program.Try(() => { var exe = MainExe(g); if (exe != null) g.Logo = Native.BigIcon(exe); });
  }

  static Image SteamCover(string id) {
    string file = null;
    if (SteamRoot != null) {
      var cache = Path.Combine(SteamRoot, @"appcache\librarycache");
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
