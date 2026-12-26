// Netbeast - games from the smaller stores and launchers: Riot Games, HoYoPlay, Minecraft launchers, Roblox, Meta Quest (PC), Humble, Game Jolt, IndieGala, Google Play Games, STOVE,
// Viveport, Big Fish, Legacy Games, LoadingBay, Robot Cache and Hikari Field. Only what's installed on this PC is read, from the notes each of them leaves in Windows. Nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

static class OtherStores
{
    static readonly KeyValuePair<string, Action<List<Game>>>[] all =
    {
        One("Riot Games", Riot),
        One("HoYoPlay", Hoyo),
        One("Minecraft", Minecraft),
        One("Roblox", Roblox),
        One("Meta Quest", Meta),
        One("Humble", Humble),
        One("Game Jolt", Jolt),
        One("IndieGala", Gala),
        One("Google Play", GooglePlay),
        One("STOVE", Stove),
        One("Viveport", Vive),
        One("Big Fish", BigFish),
        One("Legacy Games", Legacy),
        One("LoadingBay", Loading),
        One("Robot Cache", Robot),
        One("Hikari Field", Hikari),
    };

    static KeyValuePair<string, Action<List<Game>>> One(string s, Action<List<Game>> a)
    {
        return new KeyValuePair<string, Action<List<Game>>>(s, a);
    }

    public static readonly string[] Names = all.Select(x => x.Key).ToArray();
    static volatile HashSet<string> found = new HashSet<string>();

    public static bool Is(string store)
    {
        return Array.IndexOf(Names, store) >= 0;
    }

    // The switches in Settings: only for the ones on this PC (or switched off), so the list stays short
    public static bool Show(string store)
    {
        return !Is(store) || found.Contains(store) || Settings.Hidden.Contains(store);
    }

    // Started by their own launcher, or in need of its program in the background
    public static bool NeedsLauncher(string store)
    {
        return store == "Riot Games"
            || store == "Minecraft"
            || store == "Roblox"
            || store == "Meta Quest"
            || store == "Google Play"
            || store == "STOVE"
            || store == "Viveport"
            || store == "LoadingBay"
            || store == "Robot Cache";
    }

    // Its Target is the launcher's program, not the game's
    public static bool ThroughLauncher(Game g)
    {
        return g.Store == "Riot Games";
    }

    public static void Read(List<Game> games)
    {
        var now = new HashSet<string>();
        foreach (var s in all)
        {
            var l = new List<Game>();
            try
            {
                s.Value(l);
            }
            catch (Exception x)
            {
                Program.Log("library.log", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s.Key + ": " + x.Message);
            }
            foreach (var g in l)
            {
                g.Store = s.Key;
                g.Name = Tidy(g.Name);
            }
            l.RemoveAll(g => g.Name == "" || !Library.Here(g) || Twice(g, games));
            if (l.Count == 0)
                continue;
            now.Add(s.Key);
            if (!Settings.Hidden.Contains(s.Key))
                games.AddRange(l);
        }
        found = now;
    }

    // Riot's and HoYoPlay's games are in the Epic store too: one you got there is already listed. For the others, only the very same folder counts
    internal static bool Twice(Game g, List<Game> have)
    {
        Func<string, string> key = n => Regex.Replace((n ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
        bool one = g.Store == "Riot Games" || g.Store == "HoYoPlay";
        return have.Any(h =>
            !h.NotInstalled
            && (
                (one && key(h.Name) == key(g.Name))
                || (
                    g.Folder != null && h.Folder != null && h.Folder.TrimEnd('\\', '/').Equals(g.Folder, StringComparison.OrdinalIgnoreCase)
                )
            )
        );
    }

    // ---------- helpers ----------
    static string P(string p)
    {
        return (p ?? "").Trim().Trim('"').Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
    }

    static string At(params string[] parts)
    {
        return Path.Combine(parts.Select(P).ToArray());
    }

    static string Roaming
    {
        get { return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); }
    }
    static string Local
    {
        get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
    }
    static string Home
    {
        get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
    }

    static string Tidy(string n)
    {
        return Regex.Replace(Regex.Replace(n ?? "", "[\u00AE\u2122\u00A9]", ""), @"\s+", " ").Trim();
    }

    static object Read(string file)
    {
        if (!File.Exists(file))
            return null;
        using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var r = new StreamReader(s))
            return Json.Parse(r.ReadToEnd());
    }

    // One value; capitals don't matter
    static object V(object o, string key)
    {
        var d = o as Dictionary<string, object>;
        if (d == null)
            return null;
        object v;
        if (d.TryGetValue(key, out v))
            return v;
        return d.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
    }

    static string T(object o, string key)
    {
        var v = V(o, key);
        return v is double ? ((double)v).ToString("0", System.Globalization.CultureInfo.InvariantCulture) : v as string ?? "";
    }

    static IEnumerable<object> L(object o)
    {
        return o as List<object> ?? new List<object>();
    }

    static void Keys(RegistryHive hive, string path, Action<string, RegistryKey> each)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            Program.Try(() =>
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var k = root.OpenSubKey(path))
                    if (k != null)
                        foreach (var n in k.GetSubKeyNames())
                            if (seen.Add(n))
                                Program.Try(() =>
                                {
                                    using (var x = k.OpenSubKey(n))
                                        if (x != null)
                                            each(n, x);
                                });
            });
    }

    static string S(RegistryKey k, string name)
    {
        return (k.GetValue(name) as string ?? "").Trim();
    }

    // The program a kind of link opens
    static string Opens(string link)
    {
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            string cmd = null;
            Program.Try(() =>
            {
                using (var k = root.OpenSubKey(@"Software\Classes\" + link + @"\shell\open\command"))
                    if (k != null)
                        cmd = k.GetValue("") as string;
            });
            if (string.IsNullOrEmpty(cmd))
                continue;
            var m = Regex.Match(cmd, "^\\s*(?:\"([^\"]+)\"|(\\S+))");
            var f = P(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
            if (File.Exists(f))
                return f;
        }
        return null;
    }

    static readonly string[] notGames = { "unins", "setup", "unity", "crash", "launcher", "redist", "helper", "report", "dxsetup", "vc_" };

    static string Exe(string folder, bool deep)
    {
        if (!Directory.Exists(folder))
            return null;
        var f = new DirectoryInfo(folder)
            .GetFiles("*.exe", deep ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .Where(x => !notGames.Any(n => x.Name.ToLowerInvariant().Contains(n)))
            .OrderByDescending(x => x.Length)
            .FirstOrDefault();
        return f == null ? null : f.FullName;
    }

    // A name for a game whose launcher doesn't write one down: what its program says it is, else the file's own name ("BeatSaber" -> "Beat Saber")
    internal static string Spaced(string n)
    {
        n = Regex.Replace((n ?? "").Replace('_', ' ').Replace('-', ' '), "(?<=[a-z])(?=[A-Z])|(?<=[A-Za-z])(?=[0-9])", " ");
        return Regex.Replace(n, @"\s+", " ").Trim();
    }

    static string NameOf(string exe, string other)
    {
        string n = "";
        Program.Try(() =>
        {
            if (exe != null && File.Exists(exe))
                n = (FileVersionInfo.GetVersionInfo(exe).ProductName ?? "").Trim();
        });
        if (n.Length < 3 || Regex.IsMatch(n, "^(unity|unreal|ue4|ue5|bootstrap|electron|game|shipping)", RegexOptions.IgnoreCase))
            n = Spaced(other);
        return n;
    }

    static void Add(List<Game> o, string id, string name, string folder, string target, string args = "", string watch = null)
    {
        if (!string.IsNullOrEmpty(target))
            o.Add(
                new Game
                {
                    AppId = id,
                    Name = name,
                    Folder = string.IsNullOrEmpty(folder) ? null : folder.TrimEnd('\\', '/'),
                    Target = target,
                    Args = args ?? "",
                    WatchExe = watch,
                }
            );
    }

    // ---------- one by one ----------
    static void Riot(List<Game> o)
    {
        var client = Opens("riotclient");
        if (client == null)
            Program.Try(() =>
            {
                var j = Read(
                    At(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games", "RiotClientInstalls.json")
                );
                foreach (var k in new[] { "rc_live", "rc_default" })
                    if (client == null && File.Exists(P(T(j, k))))
                        client = P(T(j, k));
            });
        if (client == null)
            return;
        var names = new Dictionary<string, string>
        {
            { "league_of_legends", "League of Legends" },
            { "valorant", "VALORANT" },
            { "bacon", "Legends of Runeterra" },
            { "lion", "2XKO" },
        };
        Keys(
            RegistryHive.CurrentUser,
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall",
            (key, k) =>
            {
                var m = Regex.Match(key, @"^Riot Game ([A-Za-z0-9_]+)\.live$", RegexOptions.IgnoreCase);
                var dir = P(S(k, "InstallLocation"));
                if (!m.Success || !Directory.Exists(dir))
                    return;
                var id = m.Groups[1].Value;
                string n;
                Add(
                    o,
                    id,
                    names.TryGetValue(id, out n) ? n : S(k, "DisplayName"),
                    dir,
                    client,
                    "--launch-product=" + id + " --launch-patchline=live"
                );
            }
        );
    }

    static void Hoyo(List<Game> o)
    {
        var names = new Dictionary<string, string>
        {
            { "hk4e", "Genshin Impact" },
            { "bh3", "Honkai Impact 3rd" },
            { "hkrpg", "Honkai: Star Rail" },
            { "nap", "Zenless Zone Zero" },
        };
        foreach (var root in new[] { @"Software\Cognosphere\HYP", @"Software\miHoYo\HYP" })
            Keys(
                RegistryHive.CurrentUser,
                root,
                (version, v) =>
                {
                    if (!Regex.IsMatch(version, @"^\d+_\d+$"))
                        return;
                    foreach (var sub in v.GetSubKeyNames())
                        Program.Try(() =>
                        {
                            using (var k = v.OpenSubKey(sub))
                            {
                                var id = S(k, "GameBiz");
                                var dir = P(S(k, "GameInstallPath"));
                                if (id == "" || o.Any(g => g.AppId == id))
                                    return;
                                var exe = Exe(dir, false);
                                string n;
                                Add(
                                    o,
                                    id,
                                    names.TryGetValue(id.Split('_')[0], out n) ? n : NameOf(exe, Path.GetFileNameWithoutExtension(exe)),
                                    dir,
                                    exe
                                );
                            }
                        });
                }
            );
    }

    // Worlds and packs of the free Minecraft launchers: each is a game of its own. (Minecraft itself comes with the Xbox games)
    static void Minecraft(List<Game> o)
    {
        Func<string, string, string> cfg = (file, key) =>
        {
            try
            {
                var l = File.ReadAllLines(file).FirstOrDefault(x => x.StartsWith(key + "="));
                return l == null ? "" : l.Substring(key.Length + 1).Trim().Trim('"').Replace("\\\\", "\\");
            }
            catch
            {
                return "";
            }
        };
        Action<string, string, string, string> multi = (exe, data, conf, by) =>
        {
            if (exe == null || !File.Exists(exe))
                return;
            var where = cfg(Path.Combine(data, conf), "InstanceDir");
            var root = Path.GetFullPath(Path.Combine(data, P(where == "" ? "instances" : where)));
            if (!Directory.Exists(root))
                return;
            foreach (var d in Directory.GetDirectories(root))
            {
                var f = Path.Combine(d, "instance.cfg");
                if (!File.Exists(f))
                    continue;
                var n = cfg(f, "name");
                var id = Path.GetFileName(d);
                Add(o, by + "/" + id, "Minecraft: " + (n == "" ? id : n), null, exe, "--launch \"" + id + "\"", "javaw.exe");
            }
        };
        Func<string[], string> first = l => l.FirstOrDefault(File.Exists);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Program.Try(() =>
        {
            var e =
                first(new[] { At(Local, "Programs", "PrismLauncher", "prismlauncher.exe"), At(pf, "PrismLauncher", "prismlauncher.exe") })
                ?? Opens("prismlauncher");
            if (e != null)
                multi(
                    e,
                    File.Exists(At(Path.GetDirectoryName(e), "portable.txt")) ? Path.GetDirectoryName(e) : At(Roaming, "PrismLauncher"),
                    "prismlauncher.cfg",
                    "prism"
                );
        });
        Program.Try(() =>
        {
            var e = first(new[] { At(Local, "Programs", "PolyMC", "polymc.exe"), At(pf, "PolyMC", "polymc.exe") });
            if (e != null)
                multi(
                    e,
                    File.Exists(At(Path.GetDirectoryName(e), "portable.txt")) ? Path.GetDirectoryName(e) : At(Roaming, "PolyMC"),
                    "polymc.cfg",
                    "polymc"
                );
        });
        Program.Try(() =>
        {
            var e = first(
                new[]
                {
                    "C:\\MultiMC",
                    At(Home, "MultiMC"),
                    At(Home, "Desktop", "MultiMC"),
                    At(Home, "Documents", "MultiMC"),
                    At(Home, "Downloads", "MultiMC"),
                }
                    .Select(d => At(d, "MultiMC.exe"))
                    .ToArray()
            );
            if (e != null)
                multi(e, Path.GetDirectoryName(e), "multimc.cfg", "multimc");
        });
        Program.Try(() =>
        {
            var e = first(
                new[]
                {
                    At(Roaming, "ATLauncher", "ATLauncher.exe"),
                    At(pf, "ATLauncher", "ATLauncher.exe"),
                    "C:\\ATLauncher\\ATLauncher.exe",
                }
            );
            if (e == null)
                return;
            var root = At(Path.GetDirectoryName(e), "instances");
            if (Directory.Exists(root))
                foreach (var d in Directory.GetDirectories(root))
                    Program.Try(() =>
                    {
                        var j = Read(Path.Combine(d, "instance.json"));
                        if (j == null)
                            return;
                        var n = T(V(j, "launcher"), "name");
                        var id = Path.GetFileName(d);
                        Add(o, "atl/" + id, "Minecraft: " + (n == "" ? id : n), null, e, "-launch " + id, "javaw.exe");
                    });
        });
    }

    static void Roblox(List<Game> o)
    {
        var e = Opens("roblox-player");
        if (e != null && Path.GetFileName(e).StartsWith("RobloxPlayer", StringComparison.OrdinalIgnoreCase))
        {
            var play = At(Path.GetDirectoryName(e), "RobloxPlayerBeta.exe");
            Add(o, "roblox", "Roblox", null, File.Exists(play) ? play : e, "", "RobloxPlayerBeta.exe");
        }
    }

    static void Meta(List<Game> o)
    {
        Keys(
            RegistryHive.CurrentUser,
            @"Software\Oculus VR, LLC\Oculus\Libraries",
            (id, k) =>
            {
                var root = P(S(k, "OriginalPath"));
                if (root == "" || !Directory.Exists(root))
                    root = P(S(k, "Path"));
                var notes = Path.Combine(root, "Manifests");
                if (!Directory.Exists(notes))
                    return;
                foreach (var f in Directory.GetFiles(notes, "*.json"))
                    if (!f.EndsWith("_assets.json", StringComparison.OrdinalIgnoreCase))
                        Program.Try(() =>
                        {
                            var j = Read(f);
                            var app = T(j, "appId");
                            var name = T(j, "canonicalName");
                            var file = T(j, "launchFile");
                            if (
                                app == ""
                                || name == ""
                                || file == ""
                                || V(j, "thirdParty") as bool? == true
                                || V(j, "isCore") as bool? == true
                            )
                                return;
                            var dir = At(root, "Software", name);
                            var exe = Path.GetFullPath(At(dir, file));
                            if (File.Exists(exe) && !o.Any(g => g.AppId == app))
                                Add(o, app, NameOf(exe, Path.GetFileNameWithoutExtension(exe)), dir, exe, T(j, "launchParameters"));
                        });
            }
        );
    }

    static void Humble(List<Game> o)
    {
        foreach (var e in L(V(Read(At(Roaming, "Humble App", "config.json")), "game-collection-4")))
            Program.Try(() =>
            {
                var st = T(e, "status");
                var run = T(e, "executablePath");
                if ((st != "downloaded" && st != "installed") || run == "")
                    return;
                var dir = T(e, "filePath") != "" ? P(T(e, "filePath")) : At(T(e, "downloadFilePath"), T(e, "machineName"));
                var exe = At(dir, run);
                if (File.Exists(exe))
                    Add(o, T(e, "machineName"), T(e, "gameName"), dir, exe);
            });
    }

    static void Jolt(List<Game> o)
    {
        var data = At(Local, "game-jolt-client", "User Data", "Default");
        var names = V(Read(Path.Combine(data, "games.wttf")), "objects");
        var packs = V(Read(Path.Combine(data, "packages.wttf")), "objects") as Dictionary<string, object>;
        if (packs == null)
            return;
        foreach (var p in packs.Values)
            Program.Try(() =>
            {
                var dir = P(T(p, "install_dir"));
                var id = T(p, "game_id");
                if (dir == "" || id == "" || o.Any(g => g.AppId == id))
                    return;
                string exe = null;
                foreach (
                    var l in L(V(p, "launch_options"))
                        .Where(x => T(x, "os").Contains("windows"))
                        .OrderByDescending(x => T(x, "os").Contains("64"))
                )
                {
                    var f = At(dir, "data", T(l, "executable_path"));
                    if (T(l, "executable_path") != "" && File.Exists(f))
                    {
                        exe = f;
                        break;
                    }
                }
                if (exe == null)
                    Program.Try(() =>
                    {
                        var m = Read(Path.Combine(dir, ".manifest"));
                        var run = T(V(m, "launchOptions"), "executable");
                        var f = At(dir, T(V(m, "gameInfo"), "dir"), run);
                        if (run != "" && File.Exists(f))
                            exe = f;
                    });
                if (exe == null)
                    return;
                var n = T(V(names, id), "title");
                Add(o, id, n == "" ? T(p, "title") : n, dir, exe);
            });
    }

    static void Gala(List<Game> o)
    {
        foreach (var e in L(Read(At(Roaming, "IGClient", "storage", "installed.json"))))
            Program.Try(() =>
            {
                var item = V(V(e, "target"), "item_data");
                var game = V(V(e, "target"), "game_data");
                var path = V(e, "path") as string ?? L(V(e, "path")).FirstOrDefault() as string;
                if (string.IsNullOrEmpty(path) || T(item, "slugged_name") == "")
                    return;
                var dir = At(path, T(item, "slugged_name"));
                var run = T(game, "exe_path");
                var exe = run != "" && File.Exists(At(dir, run)) ? At(dir, run) : Exe(dir, true);
                Add(o, T(item, "id_key_name"), T(item, "name"), dir, exe, V(game, "args") as string);
            });
    }

    // Android games in Google's own app: it puts one shortcut for each in the Start menu
    static void GooglePlay(List<Game> o)
    {
        var dir = At(Roaming, "Microsoft", "Windows", "Start Menu", "Programs", "Google Play Games");
        if (!Directory.Exists(dir))
            return;
        foreach (var f in Directory.GetFiles(dir, "*.lnk"))
            Program.Try(() =>
            {
                var b = File.ReadAllBytes(f);
                var m = Regex.Match(
                    Encoding.ASCII.GetString(b).Replace("\0", ""),
                    @"googleplaygames://launch/\?id=([A-Za-z0-9_.]+)(?:&lid=\d+)?(?:&pid=\d+)?"
                );
                if (m.Success && !o.Any(g => g.AppId == m.Groups[1].Value))
                    Add(o, m.Groups[1].Value, Path.GetFileNameWithoutExtension(f), null, m.Value, "", "crosvm.exe");
            });
    }

    static void Stove(List<Game> o)
    {
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            Keys(
                hive,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                (key, k) =>
                {
                    if (
                        !key.StartsWith("Stove", StringComparison.OrdinalIgnoreCase)
                        || key.Equals("StoveLauncher", StringComparison.OrdinalIgnoreCase)
                        || S(k, "DisplayName") == ""
                    )
                        return;
                    var exe = P(Regex.Replace(S(k, "DisplayIcon"), @",-?\d+$", ""));
                    if (!File.Exists(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        return;
                    var m = Regex.Match(key, "^Stove App (.+)$", RegexOptions.IgnoreCase);
                    Add(
                        o,
                        m.Success ? m.Groups[1].Value : key,
                        S(k, "DisplayName"),
                        Path.GetDirectoryName(exe),
                        m.Success ? "sgup://run/" + Uri.EscapeDataString(m.Groups[1].Value) : exe
                    );
                }
            );
    }

    static void Vive(List<Game> o)
    {
        foreach (var e in L(Read(At(Local, "HTC", "Viveport", "installed_apps.json"))))
        {
            var id = T(e, "appId");
            var dir = P(T(e, "path"));
            if (File.Exists(dir))
                dir = Path.GetDirectoryName(dir);
            if (id != "" && Directory.Exists(dir))
                Add(o, id, T(e, "title"), dir, "vive://runapp/" + Uri.EscapeDataString(id));
        }
    }

    static void BigFish(List<Game> o)
    {
        Action<string, RegistryKey> each = (id, k) =>
        {
            var said = P(S(k, "ExecutablePath"));
            if (!File.Exists(said) || o.Any(g => g.AppId == id))
                return;
            var dir = Path.GetDirectoryName(said);
            var others = Directory
                .GetFiles(dir, "*.exe")
                .Where(f =>
                    !f.Equals(said, StringComparison.OrdinalIgnoreCase)
                    && !Path.GetFileName(f).Equals("uninstall.exe", StringComparison.OrdinalIgnoreCase)
                )
                .ToArray();
            Add(o, id, S(k, "Name"), dir, others.Length == 1 ? others[0] : said);
        }; // the one it names is a wrapper; the game is beside it
        Keys(RegistryHive.LocalMachine, @"SOFTWARE\Big Fish Games\Persistence\GameDB", each);
        Keys(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Big Fish Games\Persistence\GameDB", each);
    }

    static void Legacy(List<Game> o)
    {
        Keys(
            RegistryHive.CurrentUser,
            @"Software\Legacy Games",
            (key, k) =>
            {
                var dir = P(S(k, "InstDir"));
                var run = S(k, "GameExe");
                if (dir == "" || run == "")
                    return;
                var exe = At(dir, run);
                if (File.Exists(exe))
                    Add(
                        o,
                        S(k, "InstallerUUID") == "" ? key : S(k, "InstallerUUID"),
                        S(k, "ProductName") == "" ? key : S(k, "ProductName"),
                        dir,
                        exe
                    );
            }
        );
    }

    static void Loading(List<Game> o)
    {
        Keys(
            RegistryHive.CurrentUser,
            @"Software\LoadingBay\LoadingBayInstaller\game",
            (id, k) =>
            {
                var dir = P(S(k, "InstallPath")).TrimEnd('\\', '/');
                if (Directory.Exists(dir))
                    Add(o, id, Spaced(Path.GetFileName(dir)), dir, "loadingbay://mygame/?gameId=" + Uri.EscapeDataString(id));
            }
        );
    }

    static void Robot(List<Game> o)
    {
        foreach (
            var lib in L(V(Read(At(Local, "RobotCache", "RobotCacheClient", "config", "appConfig.json")), "libraries"))
                .Select(x => P(x as string))
                .Where(x => x != "")
        )
        {
            var notes = At(lib, "rcdata", "games");
            if (Directory.Exists(notes))
                foreach (var d in Directory.GetDirectories(notes))
                    Program.Try(() =>
                    {
                        var j = Read(Path.Combine(d, "stateInfo.json"));
                        if (T(V(j, "State"), "currentState") != "6")
                            return;
                        var run = L(V(j, "Execution")).ToList();
                        var path = run.Select(x => T(x, "path")).FirstOrDefault(x => x != "") ?? "";
                        var title = run.Select(x => T(x, "title")).FirstOrDefault(x => x != "") ?? "";
                        if (path == "" || title == "")
                            return;
                        Add(
                            o,
                            T(j, "gameId"),
                            title,
                            At(lib, "library", path.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries)[0]),
                            "robotcache://rungameid/" + T(j, "gameId")
                        );
                    });
        }
    }

    static void Hikari(List<Game> o)
    {
        var l = V(Read(At(Roaming, "hikari-field-client", "installs.json")), "installs") as Dictionary<string, object>;
        if (l != null)
            foreach (var e in l)
                Program.Try(() =>
                {
                    var dir = P(T(e.Value, "installed_path"));
                    var run = T(e.Value, "exec_file");
                    var exe = run != "" && File.Exists(At(dir, run)) ? At(dir, run) : Exe(dir, true);
                    if (exe != null)
                        Add(o, e.Key, NameOf(exe, e.Key), dir, exe);
                });
    }
}
