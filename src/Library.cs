// Netbeast - finding installed games and their artwork
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

class Game
{
    public string Name,
        Store,
        Target,
        Args = "",
        Folder,
        AppId;
    public string Platform,
        WatchExe,
        RomFile,
        RomRoot; // emulated games
    public string Drive; // drive or mount point the game is on
    public long Size; // bytes, when the launcher records it
    public List<Game> Copies; // all installs of this game, when there is more than one
    public string EpicExe,
        EpicCommand,
        EpicNs,
        EpicItem,
        EpicVersion,
        EpicFile;
    public string GogVersion;
    public bool GogAddOns; // Epic: program file and launch options from its install record
    public bool EpicOffline,
        EpicOwnership;
    public DateTime? LastPlayed; // from Netbeast's own record or the launcher's
    public double OwnMinutes,
        SteamMinutes; // time played: counted by Netbeast, and by Steam itself
    public double MinutesPlayed
    {
        get { return Math.Max(OwnMinutes, SteamMinutes); }
    } // (Steam counts the games started from Netbeast too, so they aren't added up)
    public Image Cover,
        Logo;
    internal bool OldArt; // its picture is last time's: looked up again after the scan

    internal Game Bare()
    {
        var g = (Game)MemberwiseClone();
        g.Cover = null;
        g.Logo = null;
        return g;
    }

    public bool NoLauncher;
    public bool NotInstalled; // owned on a store (GOG) but not installed on this PC
    public string DirectExe,
        DirectArgs = "",
        DirectDir;
    public string Art; // the cover an add-on gave: a file or a web address
    public string XboxLogo; // Xbox / Microsoft Store: the game's own square logo   // starting the game's own program, skipping its launcher
    public string Key
    {
        get { return Store + ":" + (AppId ?? Target ?? Name ?? "").ToLowerInvariant(); }
    }
}

static class Library
{
    public const int CoverW = 176,
        CoverH = 256;
    public static string SteamRoot;
    public static string EpicNote = "";
    public static readonly string[] Launchers = Program.Linux
        ? new[] { "Steam", "Epic", "GOG", "Amazon", "itch.io" }.Concat(AddOns.Stores()).Concat(new[] { "Emulators" }).ToArray()
        : new[] { "Steam", "Epic", "Xbox", "Rockstar", "GOG", "Ubisoft", "EA", "Battle.net", "Amazon", "itch.io" }
            .Concat(OtherStores.Names)
            .Concat(AddOns.Stores())
            .Concat(new[] { "Emulators" })
            .ToArray();

    static bool On(string store)
    {
        return !Settings.Hidden.Contains(store);
    }

    public static List<Game> Scan()
    {
        var games = new List<Game>();
        if (Program.Linux)
        {
            if (On("Steam"))
                Program.Try(() => Steam(games));
            if (On("Epic"))
                Program.Try(() => HeroicEpic(games));
            if (On("GOG"))
                Program.Try(() => HeroicGog(games));
            if (On("Amazon"))
                Program.Try(() => HeroicAmazon(games));
            if (On("Epic") || On("GOG"))
                Program.Try(() =>
                {
                    var l = new List<Game>();
                    LinuxGames.Read(l);
                    games.AddRange(l.Where(g => On(g.Store) && !games.Any(x => x.Key == g.Key)));
                });
            if (On("GOG"))
                Program.Try(() => GogOwned(games));
            if (On("itch.io"))
                Program.Try(() => Itch(games));
            Program.Try(() => AddOns.Games(games));
            EpicNote = "";
            games.RemoveAll(g => !Here(g));
            if (On("Emulators"))
                Program.Try(() => Roms.Scan(games));
            Program.Try(() => Added(games));
            return Finish(games);
        }
        if (On("Steam"))
            Program.Try(() => Steam(games));
        if (On("Epic"))
            Program.Try(() => Epic(games));
        else
            EpicNote = "";
        if (On("Rockstar"))
            Program.Try(() => Rockstar(games));
        if (On("GOG"))
            Program.Try(() => Gog(games));
        if (On("Ubisoft"))
            Program.Try(() => Ubisoft(games));
        if (On("EA"))
            Program.Try(() => Ea(games));
        if (On("Battle.net"))
            Program.Try(() => BattleNet(games));
        if (On("Xbox"))
            Program.Try(() => Xbox(games));
        // games installed with the Heroic Games Launcher (Epic, GOG and Amazon Prime Gaming)
        if (On("Epic"))
            Program.Try(() => HeroicEpic(games));
        if (On("GOG"))
            Program.Try(() => HeroicGog(games));
        if (On("Amazon"))
        {
            Program.Try(() => AmazonGames.Read(games));
            Program.Try(() =>
            {
                var h = new List<Game>();
                HeroicAmazon(h);
                games.AddRange(h.Where(x => !games.Any(g => g.Key == x.Key)));
            });
        }
        games.RemoveAll(g => !Here(g)); // leftovers of removed games: they belong with the not-installed ones
        if (On("GOG"))
            Program.Try(() => GogOwned(games)); // the rest of the GOG library (signed in), shown as not-installed
        if (On("GOG"))
            Program.Try(() => StoreIcons.EnsureGogBrandIcon(games.Any(g => g.Store == "GOG"))); // GOG's real icon without Galaxy, when GOG is in use
        if (On("itch.io"))
            Program.Try(() => Itch(games));
        Program.Try(() => OtherStores.Read(games));
        Program.Try(() => AddOns.Games(games));
        if (On("Emulators"))
            Program.Try(() => Roms.Scan(games));
        Program.Try(() => Added(games));
        return Finish(games);
    }

    // Programs that stay behind when a game is removed, or that come with it: they don't make it installed
    static readonly string[] extras =
    {
        "unins",
        "vc_redist",
        "vcredist",
        "dxsetup",
        "touchup",
        "cleanup",
        "crashpad",
        "crashreport",
        "crashhandler",
        "unitycrash",
        "easyanticheat",
        "beservice",
        "ue4prereq",
        "ueprereq",
    };

    // Are the game's files on this PC? A launcher's record, or the folder alone, doesn't say so. When it can't be told, it stays as it was
    internal static bool Here(Game g)
    {
        if (g.NotInstalled || g.Store == "Emulators" || g.Store == "Added" || string.IsNullOrEmpty(g.Folder))
            return true;
        bool here = true;
        try
        {
            if (!Directory.Exists(g.Folder))
                here = false;
            else if (g.EpicExe != null)
                here = File.Exists(g.EpicExe);
            else if (g.Store == "Steam" || Program.Linux)
                here = Directory.EnumerateFiles(g.Folder, "*", SearchOption.AllDirectories).Any(); // (soundtracks and art books have no program)
            else if (g.Store == "Epic" && EpicManifest.For(g.Folder) != null)
                here = true; // looked at file by file already
            else
                here = Directory
                    .EnumerateFiles(g.Folder, "*.exe", SearchOption.AllDirectories)
                    .Any(f =>
                    {
                        var n = Path.GetFileName(f).ToLowerInvariant();
                        return !extras.Any(x => n.StartsWith(x));
                    });
            // Steam is still downloading it: it keeps its place, with the progress
            if (!here && g.Store == "Steam")
            {
                var apps = Path.GetDirectoryName(Path.GetDirectoryName(g.Folder.TrimEnd('\\', '/')));
                if (apps != null && Directory.Exists(Path.Combine(apps, "downloading", g.AppId)))
                    here = true;
            }
        }
        catch
        {
            return true;
        }
        if (!here)
            EpicArt.Log(g.Store + " / " + g.Name + ": not in " + g.Folder + ", shown as not installed");
        return here;
    }

    static List<Game> Finish(List<Game> games)
    {
        var unique = games.GroupBy(g => g.Key).Select(x => x.First()).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var g in unique)
            Program.Try(() => g.NoLauncher = RunsAlone(g));
        if (!Program.Linux)
            Program.Try(() => SteamDirect(unique));
        Program.Try(() => Storage.Mark(unique));
        Program.Try(() => PlayHistory.Apply(unique));
        return unique;
    }

    static string Reg(RegistryKey root, string key, string value)
    {
        using (var k = root.OpenSubKey(key))
            return k == null ? null : k.GetValue(value) as string;
    }

    static long ParseLong(string s)
    {
        long v;
        return long.TryParse(s, out v) ? v : 0;
    }

    // Steam stores the last-played time as seconds since 1970
    static DateTime? SteamDate(string s)
    {
        long v = ParseLong(s);
        if (v <= 0)
            return null;
        return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(v).ToLocalTime();
    }

    static string VdfValue(string text, string key)
    {
        var m = Regex.Match(text, "\"" + key + "\"\\s+\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : null;
    }

    // ---------- Steam ----------
    static void Steam(List<Game> games)
    {
        string root;
        if (Program.Linux)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            root = new[] { ".local/share/Steam", ".steam/steam", ".steam/root", ".var/app/com.valvesoftware.Steam/.local/share/Steam" }
                .Select(p => Path.Combine(home, p))
                .FirstOrDefault(p => Directory.Exists(Path.Combine(p, "steamapps")));
            if (root == null)
                return;
        }
        else
        {
            root = Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
            if (root == null)
                return;
            root = root.Replace('/', '\\');
        }
        SteamRoot = root;
        var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
        var skip = new[] { "228980" }; // Steamworks Common Redistributables
        foreach (var lib in libs)
            Program.Try(() =>
            {
                foreach (var file in Directory.GetFiles(Path.Combine(lib, "steamapps"), "appmanifest_*.acf"))
                {
                    var t = File.ReadAllText(file);
                    var id = VdfValue(t, "appid");
                    var name = VdfValue(t, "name");
                    if (id == null || name == null || skip.Contains(id))
                        continue;
                    if (name.StartsWith("Steamworks") || name.StartsWith("Steam Linux Runtime") || name.StartsWith("Proton"))
                        continue;
                    // Steam is fetching it for the first time: not playable yet
                    if (((int)GameUpdate.Number(t, "StateFlags") & 4) == 0 && ParseLong(VdfValue(t, "SizeOnDisk")) == 0 && !Program.Linux)
                    {
                        var g = new Game
                        {
                            Name = name,
                            Store = "Steam",
                            AppId = id,
                            NotInstalled = true,
                            Target = "steam://install/" + id,
                        };
                        games.Add(g);
                        Installs.Seen(g);
                        continue;
                    }
                    games.Add(
                        new Game
                        {
                            Name = name,
                            Store = "Steam",
                            AppId = id,
                            Target = Program.Linux ? "steam://rungameid/" + id : Path.Combine(root, "steam.exe"),
                            Args = Program.Linux ? "" : "-silent -applaunch " + id,
                            Folder = Path.Combine(lib, "steamapps", "common", VdfValue(t, "installdir") ?? ""),
                            Size = ParseLong(VdfValue(t, "SizeOnDisk")),
                            LastPlayed = SteamDate(VdfValue(t, "LastPlayed")),
                        }
                    );
                }
            });
    }

    // ---------- Epic ----------
    class EpicApp
    {
        public string App,
            Name,
            Folder,
            Ns,
            Item,
            Exe,
            Command,
            Version,
            File;
        public long Size;
        public bool Offline = true,
            Ownership;
    }

    // How the Epic launcher would start the game, from its install record
    static void LaunchInfo(string manifest, EpicApp e)
    {
        var exe = Json.Text(manifest, "LaunchExecutable");
        if (exe != "")
            e.Exe = exe.Replace('/', '\\').TrimStart('\\');
        e.Command = Json.Text(manifest, "LaunchCommand");
        e.Offline = !Regex.IsMatch(manifest, "\"bCanRunOffline\"\\s*:\\s*false", RegexOptions.IgnoreCase);
        e.Ownership =
            Json.Text(manifest, "OwnershipToken").Equals("true", StringComparison.OrdinalIgnoreCase)
            || Json.True(manifest, "OwnershipToken");
    }

    static string EpicUri(EpicApp e)
    {
        var id = string.IsNullOrEmpty(e.Ns) || string.IsNullOrEmpty(e.Item) ? e.App : e.Ns + "%3A" + e.Item + "%3A" + e.App;
        return "com.epicgames.launcher://apps/" + id + "?action=launch&silent=true";
    }

    static void Epic(List<Game> games)
    {
        var found = new Dictionary<string, EpicApp>(StringComparer.OrdinalIgnoreCase);
        Func<string, EpicApp> slot = app =>
        {
            EpicApp e;
            if (!found.TryGetValue(app, out e))
                found[app] = e = new EpicApp { App = app };
            return e;
        };
        var data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        // 1. Epic's list of installed apps
        Program.Try(() =>
        {
            var dat = File.ReadAllText(Path.Combine(data, @"Epic\UnrealEngineLauncher\LauncherInstalled.dat"));
            foreach (var o in Json.Objects(dat, "AppName"))
            {
                var app = Json.Text(o, "AppName");
                var folder = Json.Text(o, "InstallLocation");
                if (app == "" || folder == "" || !Directory.Exists(folder))
                    continue;
                var e = slot(app);
                e.Folder = folder;
                if (Json.Text(o, "NamespaceId") != "")
                    e.Ns = Json.Text(o, "NamespaceId");
                if (Json.Text(o, "ItemId") != "")
                    e.Item = Json.Text(o, "ItemId");
            }
        });

        // 2. Per-game manifests (give the proper display name)
        var dirs = new List<string> { Path.Combine(data, @"Epic\EpicGamesLauncher\Data\Manifests") };
        Program.Try(() =>
        {
            var d = Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", "AppDataPath");
            if (d != null)
                dirs.Add(Path.Combine(d, "Manifests"));
        });
        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
        foreach (var file in Directory.GetFiles(dir, "*.item"))
            Program.Try(() =>
            {
                var t = File.ReadAllText(file);
                var app = Json.Text(t, "AppName");
                var main = Json.Text(t, "MainGameAppName");
                if (app == "" || (main != "" && !main.Equals(app, StringComparison.OrdinalIgnoreCase)))
                    return; // add-ons
                if (Json.True(t, "bIsIncompleteInstall"))
                    return;
                var folder = Json.Text(t, "InstallLocation");
                if (folder != "" && !Directory.Exists(folder))
                    return;
                var e = slot(app);
                e.Name = Json.Text(t, "DisplayName");
                e.Size = ParseLong(Json.Number(t, "InstallSize"));
                LaunchInfo(t, e);
                e.Version = Json.Text(t, "AppVersionString");
                e.File = file;
                if (folder != "")
                    e.Folder = folder;
                if (Json.Text(t, "CatalogNamespace") != "")
                    e.Ns = Json.Text(t, "CatalogNamespace");
                if (Json.Text(t, "CatalogItemId") != "")
                    e.Item = Json.Text(t, "CatalogItemId");
            });

        // 3. Look on every drive for Epic game folders the lists missed
        foreach (var drive in DriveInfo.GetDrives())
            Program.Try(() =>
            {
                if (drive.IsReady && (drive.DriveType == DriveType.Fixed || drive.DriveType == DriveType.Removable))
                    Walk(drive.RootDirectory, 0, found, slot);
            });

        // 4. Real titles and pictures from Epic's own list of the library
        Program.Try(() => EpicArt.Load(dirs.Select(d => Path.GetDirectoryName(d)).Distinct(StringComparer.OrdinalIgnoreCase)));
        Program.Try(
            () =>
                EpicArt.Ask(
                    found
                        .Values.Where(e => e.Folder != null && EpicArt.Find(e.App, e.Ns, e.Item) == null)
                        .Select(e => new[] { e.Ns, e.Item })
                        .ToList()
                )
        );

        foreach (var e in found.Values)
        {
            if (e.Folder == null)
                continue;
            var info = EpicArt.Find(e.App, e.Ns, e.Item);
            var from =
                !string.IsNullOrEmpty(e.Name) ? "install record"
                : info != null ? "Epic's list"
                : "folder name";
            if (string.IsNullOrEmpty(e.Name))
                e.Name = info != null ? info.Title : EpicArt.FromFolder(Path.GetFileName(e.Folder.TrimEnd('\\')));
            EpicArt.Log(
                e.Name
                    + "  ("
                    + e.App
                    + "): title from "
                    + from
                    + ", "
                    + (
                        info == null ? "not in Epic's list"
                        : info.Tall != "" ? "has a cover"
                        : info.Wide != "" ? "has a wide picture only"
                        : "has no pictures"
                    )
            );
            bool fortnite = e.App.Equals("Fortnite", StringComparison.OrdinalIgnoreCase);
            // its files are here but the launcher has no record of it: the manifest beside them says how it starts
            if (Installs.Partial(e.App))
                continue; // being downloaded by Netbeast: not ready yet
            if (fortnite && !Fortnite(e.Folder))
            {
                EpicArt.Log("Fortnite: only leftovers in " + e.Folder + ", not installed");
                continue;
            }
            if (!fortnite && string.IsNullOrEmpty(e.Exe))
            {
                var m = EpicManifest.For(e.Folder);
                if (m != null && !m.Complete(e.Folder))
                {
                    EpicArt.Log(e.Name + ": only leftovers in " + e.Folder + ", not installed");
                    EpicLeft[e.App] = e.Folder;
                    continue;
                }
                if (m != null && string.IsNullOrEmpty(e.Version))
                    e.Version = m.Version;
                if (m != null && m.Exe != "")
                {
                    e.Exe = m.Exe;
                    e.Command = m.Command;
                    EpicArt.Log(e.Name + ": the launcher doesn't know it, starts with " + m.Exe);
                }
            }
            games.Add(
                new Game
                {
                    Name = fortnite ? "Fortnite" : e.Name,
                    Store = "Epic",
                    AppId = e.App,
                    Folder = e.Folder,
                    Size = e.Size,
                    EpicExe = e.Exe != null ? Path.Combine(e.Folder, e.Exe) : null,
                    EpicCommand = e.Command,
                    EpicNs = e.Ns,
                    EpicItem = e.Item,
                    EpicVersion = e.Version,
                    EpicFile = e.File,
                    EpicOffline = e.Offline,
                    EpicOwnership = e.Ownership,
                    Target = fortnite ? "com.epicgames.launcher://apps/Fortnite?action=launch&silent=true" : EpicUri(e),
                }
            );
        }
        EpicNote = "Epic: " + games.Count(g => g.Store == "Epic") + " found";
    }

    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> EpicLeft =
        new System.Collections.Concurrent.ConcurrentDictionary<string, string>(); // app -> where its leftovers are

    static bool Fortnite(string folder)
    {
        try
        {
            var d = Path.Combine(folder, "FortniteGame", "Binaries", "Win64");
            return Directory.Exists(d) && Directory.EnumerateFiles(d, "Fortnite*.exe").Any();
        }
        catch
        {
            return true;
        }
    }

    static readonly string[] skipDirs =
    {
        "Windows",
        "$Recycle.Bin",
        "System Volume Information",
        "Recovery",
        "PerfLogs",
        "AppData",
        "node_modules",
    };

    static void Walk(DirectoryInfo dir, int depth, Dictionary<string, EpicApp> found, Func<string, EpicApp> slot)
    {
        if (Directory.Exists(Path.Combine(dir.FullName, "FortniteGame")))
        {
            var e = slot("Fortnite");
            if (e.Folder == null)
                e.Folder = dir.FullName;
            return;
        }
        var store = Path.Combine(dir.FullName, ".egstore");
        if (Directory.Exists(store))
        {
            var file = Directory.GetFiles(store, "*.mancpn").FirstOrDefault();
            if (file != null)
            {
                var t = File.ReadAllText(file);
                var app = Json.Text(t, "AppName");
                if (app != "")
                {
                    var e = slot(app);
                    if (e.Folder == null)
                        e.Folder = dir.FullName;
                    if (e.Ns == null && Json.Text(t, "CatalogNamespace") != "")
                        e.Ns = Json.Text(t, "CatalogNamespace");
                    if (e.Item == null && Json.Text(t, "CatalogItemId") != "")
                        e.Item = Json.Text(t, "CatalogItemId");
                }
            }
            return;
        }
        if (depth >= 5)
            return;
        foreach (var sub in dir.GetDirectories())
        {
            if (skipDirs.Contains(sub.Name, StringComparer.OrdinalIgnoreCase) || (sub.Attributes & FileAttributes.ReparsePoint) != 0)
                continue;
            Program.Try(() => Walk(sub, depth + 1, found, slot));
        }
    }

    // ---------- Heroic Games Launcher (Epic and GOG on Linux) ----------
    static string HeroicFile(params string[] parts)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
        var roots = Program.Linux
            ? new[] { Path.Combine(home, ".config/heroic"), Path.Combine(home, ".var/app/com.heroicgameslauncher.hgl/config/heroic") }
            : new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "heroic") };
        foreach (var root in roots)
        {
            var f = Path.Combine(new[] { root }.Concat(parts).ToArray());
            if (File.Exists(f))
                return f;
        }
        return null;
    }

    static string HeroicLink(string app, string runner)
    {
        return "heroic://launch?appName=" + Uri.EscapeDataString(app) + "&runner=" + runner;
    }

    static string Str(object node, string path)
    {
        var v = Json.At(node, path);
        return v == null ? "" : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
    }

    static bool Flag(object node, string path, bool otherwise)
    {
        var v = Json.At(node, path);
        return v is bool ? (bool)v : otherwise;
    }

    static void HeroicEpic(List<Game> games)
    {
        var file = HeroicFile("legendaryConfig", "legendary", "installed.json");
        if (file == null)
            return;
        var all = Json.Parse(File.ReadAllText(file)) as Dictionary<string, object>; // app name -> install record
        if (all == null)
            return;
        foreach (var entry in all.Values)
        {
            var app = Str(entry, "app_name");
            var dir = Str(entry, "install_path");
            if (app == "" || dir == "" || Flag(entry, "is_dlc", false) || !Directory.Exists(dir))
                continue;
            var title = Str(entry, "title");
            var size = Json.At(entry, "install_size");
            var g = new Game
            {
                Name = title != "" ? title : Path.GetFileName(dir.TrimEnd('/', '\\')),
                Store = "Epic",
                AppId = app,
                Folder = dir,
                Size = size is double ? (long)(double)size : 0,
                Target = HeroicLink(app, "legendary"),
            };
            if (!Program.Linux)
            {
                // what Netbeast needs to start it without any launcher (the same details the Epic launcher's own records hold)
                var exe = Str(entry, "executable");
                if (exe != "")
                    g.EpicExe = Path.Combine(dir, exe.Replace('/', '\\').TrimStart('\\'));
                g.EpicCommand = Str(entry, "launch_parameters");
                g.EpicOffline = Flag(entry, "can_run_offline", true);
                g.EpicOwnership = Flag(entry, "requires_ot", false);
                var meta = HeroicFile("legendaryConfig", "legendary", "metadata", app + ".json");
                if (meta != null)
                    Program.Try(() =>
                    {
                        var m = Json.Parse(File.ReadAllText(meta));
                        g.EpicNs = Str(m, "metadata.namespace");
                        g.EpicItem = Str(m, "metadata.id");
                    });
            }
            games.Add(g);
        }
    }

    static void HeroicGog(List<Game> games)
    {
        var file = HeroicFile("gog_store", "installed.json");
        if (file == null)
            return;
        var list = Json.At(Json.Parse(File.ReadAllText(file)), "installed") as List<object>;
        if (list == null)
            return;
        foreach (var entry in list)
        {
            var app = Str(entry, "appName");
            var dir = Str(entry, "install_path");
            if (app == "" || dir == "" || Flag(entry, "is_dlc", false) || !Directory.Exists(dir))
                continue;
            var g = new Game
            {
                Name = Path.GetFileName(dir.TrimEnd('/', '\\')),
                Store = "GOG",
                AppId = app,
                Folder = dir,
                Target = HeroicLink(app, "gog"),
            };
            Program.Try(() => GogPlayTask(g));
            games.Add(g);
        }
    }

    // GOG games are free of copy protection: their goggame-<id>.info file says which program to run
    static void GogPlayTask(Game g)
    {
        var info = Path.Combine(g.Folder, "goggame-" + g.AppId + ".info");
        if (!File.Exists(info))
            return;
        var json = Json.Parse(File.ReadAllText(info));
        var name = Str(json, "name");
        if (name != "")
            g.Name = name;
        if (Program.Linux)
            return;
        var tasks = (Json.At(json, "playTasks") as List<object> ?? new List<object>())
            .Where(t => Str(t, "type") != "URLTask" && Str(t, "path") != "")
            .ToList();
        var task = tasks.FirstOrDefault(t => Flag(t, "isPrimary", false)) ?? tasks.FirstOrDefault(t => Str(t, "category") == "game");
        if (task == null)
            return;
        var exe = Path.Combine(g.Folder, Str(task, "path").Replace('/', '\\').TrimStart('\\'));
        if (!File.Exists(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return;
        g.DirectExe = exe;
        g.DirectArgs = Str(task, "arguments");
        var wd = Str(task, "workingDir");
        g.DirectDir = wd != "" ? Path.Combine(g.Folder, wd.Replace('/', '\\').TrimStart('\\')) : Path.GetDirectoryName(exe);
    }

    // Amazon Prime Gaming games installed with Heroic. Heroic starts these (they need Amazon's sign-in kit).
    static void HeroicAmazon(List<Game> games)
    {
        var file = HeroicFile("nile_config", "nile", "installed.json");
        if (file == null)
            return;
        var json = File.ReadAllText(file);
        var titles = new Dictionary<string, string>();
        var lib = HeroicFile("nile_config", "nile", "library.json");
        if (lib != null)
            Program.Try(() =>
            {
                var all = Json.Parse(File.ReadAllText(lib)) as List<object>;
                if (all != null)
                    foreach (var entry in all)
                    {
                        var id = Json.At(entry, "product.id") as string;
                        var title = Json.At(entry, "product.title") as string;
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(title))
                            titles[id] = title;
                    }
            });
        var list = Json.Parse(json) as List<object>;
        if (list == null)
            return;
        foreach (var entry in list)
        {
            var id = Str(entry, "id");
            var dir = Str(entry, "path");
            if (id == "" || dir == "" || !Directory.Exists(dir))
                continue;
            string title;
            var size = Json.At(entry, "size");
            games.Add(
                new Game
                {
                    Name = titles.TryGetValue(id, out title) && title != "" ? title : Path.GetFileName(dir.TrimEnd('/', '\\')),
                    Store = "Amazon",
                    AppId = id,
                    Folder = dir,
                    Size = size is double ? (long)(double)size : 0,
                    Target = HeroicLink(id, "nile"),
                }
            );
        }
    }

    // Steam games with no Steam library, copy protection or anti-cheat (the starred ones) can be started from their own program
    static void SteamDirect(List<Game> games)
    {
        var steam = games.Where(g => g.Store == "Steam" && g.NoLauncher && g.Folder != null).ToList();
        if (steam.Count == 0 || SteamRoot == null)
            return;
        var info = SteamInfo.Read(Path.Combine(SteamRoot, "appcache", "appinfo.vdf"), steam.Select(g => g.AppId).ToList());
        foreach (var g in steam)
        {
            SteamInfo.Launch l;
            if (!info.TryGetValue(g.AppId, out l))
                continue; // Steam doesn't say: leave it to Steam
            var exe = Path.Combine(g.Folder, l.Exe);
            if (!File.Exists(exe))
                continue;
            if (launcherSigns.Any(sig => Path.GetFileName(exe).ToLowerInvariant().StartsWith(sig)))
                continue;
            g.DirectExe = exe;
            g.DirectArgs = l.Args;
            g.DirectDir = l.Dir != "" ? Path.Combine(g.Folder, l.Dir) : Path.GetDirectoryName(exe);
        }
    }

    // ---------- Rockstar ----------
    static void Rockstar(List<Game> games)
    {
        var exes = new[]
        {
            "PlayGTAV.exe",
            "GTA5_Enhanced.exe",
            "PlayRDR2.exe",
            "PlayGTAIV.exe",
            "PlayMaxPayne3.exe",
            "PlayLANoire.exe",
            "PlayBully.exe",
            "RDR.exe",
        };
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Rockstar Games"))
        {
            if (k == null)
                return;
            foreach (var sub in k.GetSubKeyNames())
                Program.Try(() =>
                {
                    if (sub == "Launcher" || sub.Contains("Social Club"))
                        return;
                    using (var g = k.OpenSubKey(sub))
                    {
                        var folder = g.GetValue("InstallFolder") as string;
                        if (folder == null || !Directory.Exists(folder))
                            return;
                        var exe = exes.Select(n => Path.Combine(folder, n)).FirstOrDefault(File.Exists);
                        if (exe != null)
                            games.Add(
                                new Game
                                {
                                    Name = sub,
                                    Store = "Rockstar",
                                    Target = exe,
                                    Folder = folder,
                                }
                            );
                    }
                });
        }
    }

    // ---------- GOG ----------
    // Whether any GOG game is installed on this PC (the installers write this registry key, Galaxy or not)
    public static bool HasGogGames()
    {
        if (Program.Linux)
            return false;
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games"))
                return k != null && k.SubKeyCount > 0;
        }
        catch
        {
            return false;
        }
    }

    static void Gog(List<Game> games)
    {
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games"))
        {
            if (k == null)
                return;
            var parents = new HashSet<string>();
            foreach (var id in k.GetSubKeyNames())
                Program.Try(() =>
                {
                    using (var g = k.OpenSubKey(id))
                    {
                        var name = g.GetValue("gameName") as string;
                        var exe = g.GetValue("exe") as string;
                        if (name == null || exe == null || !File.Exists(exe))
                            return;
                        var parent = g.GetValue("dependsOn") as string;
                        if (!string.IsNullOrEmpty(parent))
                        {
                            parents.Add(parent);
                            return;
                        } // add-ons
                        games.Add(
                            new Game
                            {
                                Name = name,
                                Store = "GOG",
                                AppId = id,
                                Target = exe,
                                Args = g.GetValue("launchParam") as string ?? "",
                                Folder = g.GetValue("path") as string,
                                GogVersion = g.GetValue("ver") as string,
                            }
                        );
                    }
                });
            foreach (var g in games)
                if (g.Store == "GOG" && g.AppId != null && parents.Contains(g.AppId))
                    g.GogAddOns = true;
        }
    }

    // The rest of the GOG library: everything the person owns that isn't installed here (needs a GOG sign-in; no Galaxy)
    static void GogOwned(List<Game> games)
    {
        if (!GogAccount.SignedIn)
            return;
        var owned = GogAccount.Owned();
        if (owned.Count == 0)
            return;
        var installed = new HashSet<string>(
            games.Where(g => g.Store == "GOG" && g.AppId != null).Select(g => g.AppId),
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var o in owned)
        {
            if (installed.Contains(o.Id))
                continue;
            games.Add(
                new Game
                {
                    Name = o.Title,
                    Store = "GOG",
                    AppId = o.Id,
                    NotInstalled = true,
                    Target = o.Url,
                }
            );
        }
    }

    // ---------- Ubisoft Connect ----------
    static void Ubisoft(List<Game> games)
    {
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs"))
        {
            if (k == null)
                return;
            foreach (var id in k.GetSubKeyNames())
                Program.Try(() =>
                {
                    using (var g = k.OpenSubKey(id))
                    {
                        var dir = g.GetValue("InstallDir") as string;
                        if (dir == null)
                            return;
                        dir = dir.Replace('/', '\\').TrimEnd('\\');
                        if (!Directory.Exists(dir))
                            return;
                        games.Add(
                            new Game
                            {
                                Name = Path.GetFileName(dir),
                                Store = "Ubisoft",
                                AppId = id,
                                Folder = dir,
                                Target = "uplay://launch/" + id + "/0",
                            }
                        );
                    }
                });
        }
    }

    // ---------- itch.io ----------
    // The itch app installs each game in its own folder under <appdata>/itch/apps (Linux: ~/.config/itch/apps).
    static void Itch(List<Game> games)
    {
        var bases = new List<string>();
        bases.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "itch", "apps")); // Windows Roaming, and Linux ~/.config
        if (Program.Linux)
            bases.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), ".config", "itch", "apps"));
        foreach (var apps in bases)
        {
            if (!Directory.Exists(apps))
                continue;
            foreach (var dir in Directory.GetDirectories(apps))
                Program.Try(() =>
                {
                    var name = Path.GetFileName(dir);
                    if (name.StartsWith("."))
                        return; // itch's own metadata folders
                    var game = new Game
                    {
                        Name = name.Replace('-', ' '),
                        Store = "itch.io",
                        AppId = name,
                        Folder = dir,
                    };
                    game.Target = MainExe(game); // itch games are standalone - run the exe directly
                    if (game.Target != null)
                        games.Add(game);
                });
        }
    }

    // ---------- EA app ----------
    static void Ea(List<Game> games)
    {
        foreach (var root in new[] { @"SOFTWARE\WOW6432Node\EA Games", @"SOFTWARE\WOW6432Node\Electronic Arts" })
            using (var k = Registry.LocalMachine.OpenSubKey(root))
            {
                if (k == null)
                    continue;
                foreach (var name in k.GetSubKeyNames())
                    Program.Try(() =>
                    {
                        if (name.Contains("EA Desktop") || name.Contains("EA app") || name.Contains("Origin"))
                            return;
                        using (var g = k.OpenSubKey(name))
                        {
                            var dir = g.GetValue("Install Dir") as string;
                            if (dir == null || !Directory.Exists(dir))
                                return;
                            var game = new Game
                            {
                                Name = name,
                                Store = "EA",
                                AppId = name,
                                Folder = dir.TrimEnd('\\'),
                            };
                            game.Target = MainExe(game);
                            if (game.Target != null)
                                games.Add(game);
                        }
                    });
            }
    }

    // ---------- Battle.net (found through Windows' list of installed programs) ----------
    static void BattleNet(List<Game> games)
    {
        foreach (
            var root in new[]
            {
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            }
        )
            using (var k = Registry.LocalMachine.OpenSubKey(root))
            {
                if (k == null)
                    continue;
                foreach (var id in k.GetSubKeyNames())
                    Program.Try(() =>
                    {
                        using (var g = k.OpenSubKey(id))
                        {
                            var uninstall = g.GetValue("UninstallString") as string ?? "";
                            var name = g.GetValue("DisplayName") as string;
                            var dir = g.GetValue("InstallLocation") as string;
                            if (name == null || dir == null || name == "Battle.net")
                                return;
                            if (
                                uninstall.IndexOf("Battle.net", StringComparison.OrdinalIgnoreCase) < 0
                                && uninstall.IndexOf("Blizzard Uninstaller", StringComparison.OrdinalIgnoreCase) < 0
                            )
                                return;
                            if (!Directory.Exists(dir))
                                return;
                            var game = new Game
                            {
                                Name = name,
                                Store = "Battle.net",
                                AppId = id,
                                Folder = dir.TrimEnd('\\'),
                            };
                            game.Target = MainExe(game);
                            if (game.Target != null)
                                games.Add(game);
                        }
                    });
            }
    }

    // ---------- Xbox app and Microsoft Store (PC Game Pass and other Windows games) ----------
    // Windows lists every installed app package for the user; games are the ones with a MicrosoftGame.config file
    static void Xbox(List<Game> games)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (
            var k = Registry.CurrentUser.OpenSubKey(
                @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"
            )
        )
        {
            if (k == null)
                return;
            foreach (var full in k.GetSubKeyNames())
                Program.Try(() =>
                {
                    using (var p = k.OpenSubKey(full))
                    {
                        var root = p.GetValue("PackageRootFolder") as string;
                        if (string.IsNullOrEmpty(root))
                            return;
                        var g = XboxGame(full, root, p.GetValue("DisplayName") as string);
                        if (g != null && seen.Add(g.AppId))
                            games.Add(g);
                    }
                });
        }
    }

    // Package full name "Name_Version_Architecture_ResourceId_PublisherId" -> family name "Name_PublisherId"
    public static string FamilyName(string fullName)
    {
        var parts = fullName.Split('_');
        return parts.Length >= 5 ? parts[0] + "_" + parts[parts.Length - 1] : null;
    }

    public static Game XboxGame(string fullName, string root, string displayName)
    {
        var family = FamilyName(fullName);
        if (family == null)
            return null;
        var config = Path.Combine(root, "MicrosoftGame.config");
        if (!File.Exists(config))
            return null; // not a game (or a folder Windows keeps private)
        var xml = System.Xml.Linq.XDocument.Load(config);
        Func<string, System.Xml.Linq.XElement> el = n => xml.Descendants().FirstOrDefault(e => e.Name.LocalName == n);
        Func<System.Xml.Linq.XElement, string, string> at = (e, n) =>
        {
            if (e == null)
                return "";
            var a = e.Attribute(n);
            return a == null ? "" : a.Value;
        };
        var visuals = el("ShellVisuals");
        var name = at(visuals, "DefaultDisplayName");
        if (name == "" || name.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase))
            name = displayName ?? "";
        if (name == "" || name.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase) || name.StartsWith("@"))
            name = at(el("Identity"), "Name");
        if (name == "")
            return null;
        // the app id to start: from the package manifest, else the game's own executable entry
        string app = "";
        var manifest = Path.Combine(root, "AppxManifest.xml");
        if (File.Exists(manifest))
            Program.Try(() =>
            {
                var m = System.Xml.Linq.XDocument.Load(manifest);
                var first = m.Descendants().FirstOrDefault(e => e.Name.LocalName == "Application" && e.Attribute("Id") != null);
                if (first != null)
                    app = first.Attribute("Id").Value;
            });
        var exeEntry = el("Executable");
        if (app == "")
            app = at(exeEntry, "Id");
        if (app == "")
            app = "Game";
        var g = new Game
        {
            Name = name,
            Store = "Xbox",
            AppId = family,
            Folder = root.TrimEnd('\\'),
            Target = "explorer.exe",
            Args = "shell:AppsFolder\\" + family + "!" + app,
        };
        var exeName = at(exeEntry, "Name");
        if (exeName != "")
            g.WatchExe = Path.GetFileName(exeName);
        // the square logo, when the game ships one
        var logo = at(visuals, "Square150x150Logo");
        if (logo == "")
            logo = at(visuals, "StoreLogo");
        if (logo != "")
            g.XboxLogo = Path.Combine(root, logo.Replace('/', '\\'));
        return g;
    }

    // ---------- Added by hand ----------
    static void Added(List<Game> games)
    {
        foreach (var exe in Settings.Added)
            if (File.Exists(exe))
                games.Add(
                    new Game
                    {
                        Name = Path.GetFileNameWithoutExtension(exe),
                        Store = "Added",
                        Target = exe,
                        Folder = Path.GetDirectoryName(exe),
                    }
                );
    }

    // ---------- Star: no sign of a launcher, store library or anti-cheat ----------
    static readonly string[] launcherSigns =
    {
        "steam_api",
        "eossdk",
        "easyanticheat",
        "beservice",
        "beclient",
        "battleye",
        "uplay_",
        "upc_r",
        "socialclub",
        "galaxy.dll",
        "galaxy64.dll",
    };

    static bool RunsAlone(Game g)
    {
        if (g.Store == "Emulators")
            return false;
        if (Program.Linux && g.Store != "Added")
            return false;
        if (g.Store == "GOG")
            return true;
        if (OtherStores.NeedsLauncher(g.Store))
            return false;
        if (
            g.Store == "Rockstar"
            || g.Store == "Ubisoft"
            || g.Store == "EA"
            || g.Store == "Battle.net"
            || g.Store == "Amazon"
            || g.Store == "Xbox"
            || g.Name == "Fortnite"
        )
            return false;
        if (g.Folder == null || !Directory.Exists(g.Folder))
            return false;
        bool exe = false;
        foreach (var f in Directory.EnumerateFiles(g.Folder, "*", SearchOption.AllDirectories))
        {
            var n = Path.GetFileName(f).ToLowerInvariant();
            if (launcherSigns.Any(s => n.StartsWith(s)))
                return false;
            if (n.EndsWith(".exe"))
                exe = true;
        }
        return exe;
    }

    // ---------- Artwork ----------
    static readonly string[] skipExe =
    {
        "setup",
        "unins",
        "crash",
        "redist",
        "anticheat",
        "prereq",
        "helper",
        "report",
        "launcher",
        "vc_",
        "dxsetup",
        "ue4prereq",
        "eac",
    };

    public static string MainExe(Game g)
    {
        if (
            g.Target != null
            && !g.Target.Contains("://")
            && !OtherStores.ThroughLauncher(g)
            && g.Store != "Steam"
            && g.Store != "Epic"
            && File.Exists(g.Target)
            && g.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        )
            return g.Target;
        if (g.Folder == null || !Directory.Exists(g.Folder))
            return null;
        var best = new DirectoryInfo(g.Folder)
            .EnumerateFiles("*.exe", SearchOption.AllDirectories)
            .Where(f => !skipExe.Any(w => f.Name.ToLowerInvariant().Contains(w)))
            .OrderByDescending(f => f.Length)
            .FirstOrDefault();
        return best == null ? null : best.FullName;
    }

    public static void LoadArt(Game g)
    {
        if (g.Store == "Emulators")
        {
            Program.Try(() =>
            {
                var f = Roms.FindCover(g);
                if (f != null)
                    g.Cover = FitCover(f);
            });
            return;
        }
        if (g.Art != null)
            Program.Try(() => g.Cover = AddOns.Cover(g));
        if (g.Store == "Steam")
            Program.Try(() => g.Cover = SteamCover(g.AppId));
        var source =
            g.Cover == null ? null
            : g.Art != null ? "its add-on"
            : "Steam";
        if (g.Store == "Epic")
        {
            Program.Try(() => g.Cover = EpicArt.Cover(g, false));
            if (g.Cover != null)
                source = "Epic";
        }
        if (g.Cover == null)
        {
            Program.Try(() => g.Cover = Igdb.Cover(Regex.Replace(g.Name ?? "", " Launcher$", "")));
            if (g.Cover != null)
                source = "IGDB";
        } // when IGDB is set up in Settings
        if (g.Cover == null && g.Store != "Steam")
        {
            Program.Try(() =>
            {
                var id = EpicArt.SteamId(g.Name);
                if (id != null)
                    g.Cover = SteamCover(id);
            });
            if (g.Cover != null)
                source = "Steam (same title)";
        }
        if (g.Cover == null && g.Store == "Epic")
        {
            Program.Try(() => g.Cover = EpicArt.Cover(g, true));
            if (g.Cover != null)
                source = "Epic (wide picture)";
        }
        EpicArt.Log("cover: " + g.Store + " / " + g.Name + " <- " + (source ?? "none: its icon is shown"));
        if (g.Cover == null && g.XboxLogo != null)
            Program.Try(() =>
            {
                // Windows keeps scaled copies beside the named file: Logo.scale-200.png and so on
                var dir = Path.GetDirectoryName(g.XboxLogo);
                var stem = Path.GetFileNameWithoutExtension(g.XboxLogo);
                var file =
                    File.Exists(g.XboxLogo) ? g.XboxLogo
                    : Directory.Exists(dir)
                        ? Directory.GetFiles(dir, stem + "*.png").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault()
                    : null;
                if (file != null)
                    using (var ms = new MemoryStream(File.ReadAllBytes(file)))
                        g.Logo = new Bitmap(Image.FromStream(ms));
            });
        if (g.Cover == null && g.Logo == null)
            Program.Try(() =>
            {
                var exe = MainExe(g);
                if (exe != null)
                    g.Logo = Native.BigIcon(exe);
            });
    }

    [ThreadStatic]
    public static int Bigger; // couch mode loads its covers larger on its own thread: 2 is twice the size

    public static Image FitCover(string file)
    {
        int CoverW = Library.CoverW * Math.Max(1, Bigger),
            CoverH = Library.CoverH * Math.Max(1, Bigger);
        using (var ms = new MemoryStream(File.ReadAllBytes(file)))
        using (var img = Image.FromStream(ms))
        {
            var bmp = new Bitmap(CoverW, CoverH);
            using (var gr = Graphics.FromImage(bmp))
            {
                gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                gr.Clear(Color.Black);
                // fill the tile, cropping the picture's edges if its shape differs
                float scale = Math.Max((float)CoverW / img.Width, (float)CoverH / img.Height);
                float w = img.Width * scale,
                    h = img.Height * scale;
                gr.DrawImage(img, (CoverW - w) / 2, (CoverH - h) / 2, w, h);
            }
            return bmp;
        }
    }

    static Image SteamCover(string id)
    {
        string file = null;
        if (SteamRoot != null)
        {
            var cache = Path.Combine(SteamRoot, "appcache", "librarycache");
            var flat = Path.Combine(cache, id + "_library_600x900.jpg");
            var nested = Path.Combine(cache, id);
            if (File.Exists(flat))
                file = flat;
            else if (Directory.Exists(nested))
                file =
                    Directory.GetFiles(nested, "library_600x900.jpg", SearchOption.AllDirectories).FirstOrDefault()
                    ?? Directory.GetFiles(nested, "library_capsule.jpg", SearchOption.AllDirectories).FirstOrDefault();
        }
        if (file == null)
        {
            var saved = Path.Combine(Program.DataDir, "covers");
            Directory.CreateDirectory(saved);
            file = Path.Combine(saved, id + ".jpg");
            if (!File.Exists(file))
            {
                byte[] data = null;
                foreach (
                    var url in new[]
                    {
                        "https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/" + id + "/library_600x900.jpg",
                        "https://cdn.cloudflare.steamstatic.com/steam/apps/" + id + "/library_600x900.jpg",
                    }
                )
                {
                    try
                    {
                        data = Web.Bytes(url);
                        break;
                    }
                    catch { }
                }
                if (data == null)
                    return null;
                File.WriteAllBytes(file, data);
            }
        }
        using (var ms = new MemoryStream(File.ReadAllBytes(file)))
        using (var img = Image.FromStream(ms))
        {
            var bmp = new Bitmap(CoverW, CoverH);
            using (var gr = Graphics.FromImage(bmp))
            {
                gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                gr.DrawImage(img, 0, 0, CoverW, CoverH);
            }
            return bmp;
        }
    }
}
