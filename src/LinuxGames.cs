// Netbeast on Linux - Epic and GOG games installed and started by Netbeast itself. Windows games run through Proton (the one that comes with Steam, or GE-Proton),
// umu-launcher or Wine, whichever is here. Every game gets a Windows folder of its own, so one can't upset another. GOG's own Linux versions run as they are.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// What runs Windows programs
class LinuxRunner
{
    public string Name = "",
        File = "",
        Runtime = ""; // Runtime: the Steam box Proton wants to run in ("": none)
    public string Kind
    {
        get
        {
            return Path.GetFileName(File) == "proton" ? "proton"
                : Path.GetFileName(File) == "umu-run" ? "umu"
                : "wine";
        }
    }

    static string Home
    {
        get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
    }

    static string InPath(string name)
    {
        return (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(':')
            .Concat(new[] { Path.Combine(Home, ".local/bin"), "/usr/lib/wine" })
            .Where(d => d != "")
            .Select(d => Path.Combine(d, name))
            .FirstOrDefault(System.IO.File.Exists);
    }

    static IEnumerable<string> SteamRoots()
    {
        return new[] { ".local/share/Steam", ".steam/steam", ".steam/root", ".var/app/com.valvesoftware.Steam/.local/share/Steam" }
            .Select(p => Path.Combine(Home, p))
            .Where(Directory.Exists);
    }

    static List<string> Commons()
    {
        var o = new List<string>();
        foreach (var root in SteamRoots())
        {
            o.Add(Path.Combine(root, "steamapps/common"));
            var vdf = Path.Combine(root, "steamapps/libraryfolders.vdf");
            Program.Try(() =>
            {
                if (System.IO.File.Exists(vdf))
                    foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        o.Add(Path.Combine(m.Groups[1].Value, "steamapps/common"));
            });
        }
        return o.Where(Directory.Exists).Distinct().ToList();
    }

    // Best first: GE-Proton and other Protons you added, Steam's own from new to old, umu, Wine
    public static List<LinuxRunner> All()
    {
        var o = new List<LinuxRunner>();
        var commons = Commons();
        var seen = new HashSet<string>();
        Action<string> proton = dir =>
            Program.Try(() =>
            {
                var f = Path.Combine(dir, "proton");
                if (System.IO.File.Exists(f) && seen.Add(Path.GetFileName(dir)))
                    o.Add(
                        new LinuxRunner
                        {
                            Name = Path.GetFileName(dir),
                            File = f,
                            Runtime = Box(dir, commons),
                        }
                    );
            });
        foreach (var tools in SteamRoots().Select(r => Path.Combine(r, "compatibilitytools.d")).Where(Directory.Exists))
        foreach (var d in Directory.GetDirectories(tools).OrderByDescending(d => Number(d)))
            proton(d);
        foreach (
            var d in commons
                .SelectMany(c => Directory.GetDirectories(c, "Proton*"))
                .OrderByDescending(d => Path.GetFileName(d).Contains("Experimental") ? 1e9 : Number(d))
        )
            proton(d);
        var umu = InPath("umu-run");
        if (umu != null)
            o.Add(new LinuxRunner { Name = "umu-launcher", File = umu });
        var wine = InPath("wine") ?? InPath("wine64");
        if (wine != null)
            o.Add(new LinuxRunner { Name = "Wine", File = wine });
        return o;
    }

    static double Number(string dir)
    {
        double n = 0;
        foreach (Match m in Regex.Matches(Path.GetFileName(dir), "\\d+"))
        {
            double v;
            double.TryParse(m.Value, out v);
            n = n * 1000 + Math.Min(v, 999);
        }
        return n;
    }

    // Proton says which box it needs; Steam's notes say where that is
    static string Box(string dir, List<string> commons)
    {
        var note = Path.Combine(dir, "toolmanifest.vdf");
        if (!System.IO.File.Exists(note))
            return "";
        var id = Regex.Match(System.IO.File.ReadAllText(note), "\"require_tool_appid\"\\s+\"(\\d+)\"").Groups[1].Value;
        if (id == "")
            return "";
        foreach (var c in commons)
        {
            var acf = Path.Combine(Path.GetDirectoryName(c), "appmanifest_" + id + ".acf");
            if (!System.IO.File.Exists(acf))
                continue;
            var name = Regex.Match(System.IO.File.ReadAllText(acf), "\"installdir\"\\s+\"([^\"]+)\"").Groups[1].Value;
            var f = Path.Combine(c, name, "_v2-entry-point");
            if (name != "" && System.IO.File.Exists(f))
                return f;
        }
        return "";
    }

    // The one picked in Settings, or the best one here. Null: none
    public static LinuxRunner Pick()
    {
        var all = All();
        return all.FirstOrDefault(r => r.Name == Settings.LinuxRunner) ?? all.FirstOrDefault();
    }

    public const string Missing =
        "Netbeast needs something to run Windows games with. Install Proton in Steam (Library \u2192 Tools \u2192 Proton Experimental), or Wine from your system\u2019s app store.";

    static string Q(string s)
    {
        return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    // args: as they'd be on Windows
    public ProcessStartInfo Command(string exe, string args, string folder, string prefix, string store)
    {
        Directory.CreateDirectory(prefix);
        var a = Q(exe) + (string.IsNullOrEmpty(args) ? "" : " " + args);
        ProcessStartInfo p;
        if (Kind == "proton")
        {
            p =
                Runtime != ""
                    ? new ProcessStartInfo(Runtime, "--verb=waitforexitandrun -- " + Q(File) + " waitforexitandrun " + a)
                    : new ProcessStartInfo(File, "waitforexitandrun " + a);
            var e = p.EnvironmentVariables;
            e["STEAM_COMPAT_DATA_PATH"] = prefix;
            e["STEAM_COMPAT_CLIENT_INSTALL_PATH"] = SteamRoots().FirstOrDefault() ?? "";
            e["STEAM_COMPAT_INSTALL_PATH"] = folder;
            e["SteamAppId"] = e["SteamGameId"] = "0";
        }
        else
        {
            p = new ProcessStartInfo(File, a);
            p.EnvironmentVariables["WINEPREFIX"] = prefix;
            if (Kind == "umu")
            {
                p.EnvironmentVariables["GAMEID"] = "umu-default";
                p.EnvironmentVariables["STORE"] =
                    store == "Epic" ? "egs"
                    : store == "GOG" ? "gog"
                    : "none";
            }
            else
            {
                p.EnvironmentVariables["WINEDEBUG"] = "-all";
                p.EnvironmentVariables.Remove("TMPDIR"); /* Debian's and Ubuntu's Wine 9 crashes when it is set */
                p.EnvironmentVariables["WINEDLLOVERRIDES"] = "winemenubuilder.exe=d";
            }
        }
        foreach (var v in new[] { "APPDIR", "APPIMAGE", "ARGV0", "OWD" })
            if (p.EnvironmentVariables.ContainsKey(v))
                p.EnvironmentVariables.Remove(v);
        p.UseShellExecute = false;
        return p;
    }
}

static class LinuxGames
{
    static string Dir
    {
        get { return Path.Combine(Program.DataDir, "linux-games"); }
    }

    static string Clean(string s)
    {
        return Regex.Replace(s ?? "", "[^A-Za-z0-9_-]", "_");
    }

    static string Note(Game g)
    {
        return Path.Combine(Dir, Clean(g.Store) + "-" + Clean(g.AppId) + ".txt");
    }

    public static string Prefix(Game g)
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "netbeast",
            "windows",
            Clean(g.Store) + "-" + Clean(g.AppId)
        );
    }

    // Where games go unless you pick another folder
    public static string Home
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games"); }
    }

    static string[] ReadNote(string f)
    {
        try
        {
            var p = File.ReadAllText(f).Split('\t');
            return p.Length >= 7 ? p : null;
        }
        catch
        {
            return null;
        }
    } // store, id, folder, name, namespace, item, version

    public static bool Has(Game g)
    {
        return Program.Linux && g != null && !g.NotInstalled && g.AppId != null && File.Exists(Note(g));
    }

    public static void Keep(Game g, string folder, string version)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(
            Note(g),
            string.Join(
                "\t",
                new[] { g.Store, g.AppId, folder, g.Name, g.EpicNs, g.EpicItem, version }
                    .Select(x => Regex.Replace(x ?? "", "[\t\r\n]", " "))
                    .ToArray()
            )
        );
    }

    public static void Gone(Game g)
    {
        Program.Try(() => File.Delete(Note(g)));
    }

    // Windows doesn't mind capitals in names; here they have to match. The real path, or null
    public static string Real(string folder, string part)
    {
        if (string.IsNullOrEmpty(part))
            return null;
        var at = folder;
        foreach (var p in part.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (p == ".")
                continue;
            if (p == ".." || !Directory.Exists(at))
                return null;
            var exact = Path.Combine(at, p);
            if (!File.Exists(exact) && !Directory.Exists(exact))
            {
                exact = Directory
                    .GetFileSystemEntries(at)
                    .FirstOrDefault(e => Path.GetFileName(e).Equals(p, StringComparison.OrdinalIgnoreCase));
                if (exact == null)
                    return null;
            }
            at = exact;
        }
        return at;
    }

    public static void Read(List<Game> games)
    {
        if (!Directory.Exists(Dir))
            return;
        foreach (var f in Directory.GetFiles(Dir, "*.txt"))
            Program.Try(() =>
            {
                var p = ReadNote(f);
                if (p == null || !Directory.Exists(p[2]) || games.Any(x => x.Store == p[0] && x.AppId == p[1]))
                    return;
                var g = new Game
                {
                    Store = p[0],
                    AppId = p[1],
                    Folder = p[2],
                    Name = p[3],
                    EpicNs = p[4],
                    EpicItem = p[5],
                };
                if (g.Store == "Epic")
                {
                    var m = EpicManifest.For(g.Folder);
                    if (m == null)
                        return;
                    var exe = Real(g.Folder, m.Exe);
                    if (exe == null)
                        return;
                    g.EpicExe = exe;
                    g.EpicCommand = m.Command;
                    g.EpicVersion = m.Version;
                    g.Target = exe;
                    g.EpicOffline = true;
                }
                else
                {
                    if (!Gog(g))
                        return;
                    g.GogVersion = p[6];
                    g.Target = g.DirectExe;
                }
                games.Add(g);
            });
    }

    // GOG's Linux versions start with start.sh. For Windows ones, goggame-<id>.info says which program it is
    static bool Gog(Game g)
    {
        var sh = Path.Combine(g.Folder, "start.sh");
        if (File.Exists(sh))
        {
            g.DirectExe = sh;
            g.DirectDir = g.Folder;
            return true;
        }
        var info = Path.Combine(g.Folder, "goggame-" + g.AppId + ".info");
        if (!File.Exists(info))
            info = Directory.GetFiles(g.Folder, "goggame-*.info").FirstOrDefault();
        if (info == null)
            return false;
        var tasks = (Json.At(Json.Parse(File.ReadAllText(info)), "playTasks") as List<object> ?? new List<object>())
            .Where(t => Json.At(t, "type") as string != "URLTask" && !string.IsNullOrEmpty(Json.At(t, "path") as string))
            .ToList();
        var task =
            tasks.FirstOrDefault(t => Json.At(t, "isPrimary") as bool? == true)
            ?? tasks.FirstOrDefault(t => Json.At(t, "category") as string == "game");
        if (task == null)
            return false;
        var exe = Real(g.Folder, Json.At(task, "path") as string);
        if (exe == null || !File.Exists(exe))
            return false;
        g.DirectExe = exe;
        g.DirectArgs = Json.At(task, "arguments") as string ?? "";
        g.DirectDir = Real(g.Folder, Json.At(task, "workingDir") as string) ?? Path.GetDirectoryName(exe);
        return true;
    }

    // The in-game overlay on Linux is MangoHud's, when it's installed: this asks it to draw over a game Netbeast starts.
    // (It draws over Vulkan games, which is what Proton makes of Windows games. Without MangoHud the setting does nothing.)
    internal static ProcessStartInfo Hud(ProcessStartInfo p)
    {
        if (Settings.Overlay)
            p.EnvironmentVariables["MANGOHUD"] = "1";
        return p;
    }

    // Background thread. Starts it, or says why not
    public static void Start(Game g, string more)
    {
        if (g.Store == "GOG" && g.DirectExe.EndsWith(".sh"))
        {
            Process
                .Start(
                    Hud(
                        new ProcessStartInfo("sh", "\"" + g.DirectExe + "\" " + more)
                        {
                            UseShellExecute = false,
                            WorkingDirectory = g.DirectDir,
                        }
                    )
                )
                .Dispose();
            return;
        }
        var run = LinuxRunner.Pick();
        if (run == null)
            throw new Exception(LinuxRunner.Missing);
        string exe = g.DirectExe,
            args = g.DirectArgs,
            at = g.DirectDir;
        if (g.Store == "Epic")
        {
            string why;
            EpicAccount.Rules(g);
            var how = EpicLaunch.Prepare(g, out why);
            if (how == null)
                throw new Exception(why ?? "Epic didn\u2019t let it start.");
            exe = how.FileName;
            args = how.Arguments;
            at = how.WorkingDirectory;
        }
        var p = run.Command(exe, (args + " " + more).Trim(), g.Folder, Prefix(g), g.Store);
        p.WorkingDirectory = at;
        Program.Log("linux.log", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + g.Name + " with " + run.Name);
        Process.Start(Hud(p)).Dispose();
    }

    // Runs GOG's installer without its windows. Gives its exit code
    public static int Install(Game g, string installer, string dir)
    {
        ProcessStartInfo p;
        Directory.CreateDirectory(dir);
        if (installer.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
            p = new ProcessStartInfo(
                "sh",
                "\"" + installer + "\" -- --i-agree-to-all-licenses --noreadme --nooptions --noprompt --destination \"" + dir + "\""
            )
            {
                UseShellExecute = false,
            };
        else
        {
            var run = LinuxRunner.Pick();
            if (run == null)
                throw new Exception(LinuxRunner.Missing);
            p = run.Command(
                installer,
                "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- \"/DIR=" + Windows(dir) + "\"",
                dir,
                Prefix(g),
                "GOG"
            );
        }
        p.WorkingDirectory = Path.GetDirectoryName(installer);
        using (var x = Process.Start(p))
        {
            x.WaitForExit();
            return x.ExitCode;
        }
    }

    // A path the way a Windows program sees it: the whole Linux disk is its Z: drive. (Doubled, because a quoted option is read that way)
    public static string Windows(string path)
    {
        return "Z:" + path.Replace("/", "\\\\");
    }

    // Takes a game away again: its files as listed by Epic, or GOG's whole folder
    public static bool Uninstall(Game g)
    {
        if (!Has(g))
            return false;
        if (g.Store == "GOG")
        {
            var d = Path.GetFullPath(g.Folder).TrimEnd('/');
            if (
                d.Split('/').Length < 4
                || d == Home
                || Directory.GetFiles(d, "goggame-*").Length + (File.Exists(d + "/start.sh") ? 1 : 0) == 0
            )
                return false;
            Directory.Delete(d, true);
        }
        Gone(g);
        return true;
    }
}
