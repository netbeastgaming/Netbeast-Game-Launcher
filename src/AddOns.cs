// Netbeast - add-ons made by other people. Each is a folder in Netbeast's data folder, addons\<name>, with an addon.json that says what it adds: a store with its games,
// items in a game's right-click menu, or something to run when a game starts and ends. How to make one: ADDONS.md.
// An add-on can bring programs of its own, so none does anything until you turn it on. When one of its files changes, it's off again until you say so.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class AddOn
{
    public string Folder = "",
        Name = "",
        Version = "",
        Author = "",
        About = "",
        Site = "",
        Problem = "";

    // The store it adds ("": none): a list in the file itself, or a program that prints one
    public string Store = "",
        StoreRun = "";
    public Color StoreColor = Color.Empty;
    public object StoreGames;
    public string OnStart = "",
        OnEnd = "";

    public class Item
    {
        public string Text = "",
            Open = "",
            Run = "",
            Args = "";
        public string[] Stores = new string[0];
    }

    public List<Item> Menu = new List<Item>();

    public string Id
    {
        get { return Path.GetFileName(Folder); }
    }
    public bool On
    {
        get { return Problem == "" && AddOns.Allowed(this); }
    }
    public bool Runs
    {
        get { return StoreRun != "" || OnStart != "" || OnEnd != "" || Menu.Any(m => m.Run != ""); }
    }

    // In plain words, for before you turn it on
    public string Does
    {
        get
        {
            var l = new List<string>();
            if (Store != "")
                l.Add("Adds the store " + Store);
            if (Menu.Count > 0)
                l.Add("Adds to the right-click menu: " + string.Join(", ", Menu.Select(m => m.Text).ToArray()));
            if (OnStart != "" || OnEnd != "")
                l.Add(
                    "Runs its own program when a game "
                        + (
                            OnStart == "" ? "ends"
                            : OnEnd == "" ? "starts"
                            : "starts and ends"
                        )
                );
            return string.Join(". ", l.ToArray());
        }
    }
}

static class AddOns
{
    public static string Root
    {
        get { return Path.Combine(Program.DataDir, "addons"); }
    }
    static string AllowedFile
    {
        get { return Path.Combine(Program.DataDir, "addons.txt"); }
    }
    static readonly object gate = new object();
    static List<AddOn> all;
    const long MostText = 5000000;
    const int MostGames = 5000;

    // ---------- reading them ----------
    public static List<AddOn> All()
    {
        lock (gate)
        {
            if (all != null)
                return all;
            var l = new List<AddOn>();
            Program.Try(() =>
            {
                if (!Directory.Exists(Root))
                    return;
                foreach (var d in Directory.GetDirectories(Root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    if (File.Exists(Path.Combine(d, "addon.json")))
                        l.Add(Read(d));
            });
            foreach (
                var twice in l.Where(a => a.Store != "").GroupBy(a => a.Store, StringComparer.OrdinalIgnoreCase).SelectMany(g => g.Skip(1))
            )
                twice.Problem = "Another add-on already has a store called " + twice.Store + ".";
            return all = l;
        }
    }

    public static void Again()
    {
        lock (gate)
        {
            all = null;
            prints.Clear();
        }
    }

    static string Text(object o, string key, int most = 200)
    {
        var s = Regex.Replace(Json.At(o, key) as string ?? "", @"[\x00-\x1F]+", " ").Trim();
        return s.Length > most ? s.Substring(0, most) : s;
    }

    internal static AddOn Read(string folder)
    {
        var a = new AddOn { Folder = folder, Name = Path.GetFileName(folder) };
        try
        {
            var j = Json.Parse(File.ReadAllText(Path.Combine(folder, "addon.json")).TrimStart('\uFEFF'));
            if (Text(j, "name") == "")
                throw new Exception("addon.json has no \"name\".");
            a.Name = Text(j, "name", 60);
            a.Version = Text(j, "version", 20);
            a.Author = Text(j, "author", 60);
            a.About = Text(j, "description", 300);
            a.Site = Text(j, "website");
            if (!Regex.IsMatch(a.Site, "^https?://", RegexOptions.IgnoreCase))
                a.Site = "";
            a.Store = Text(j, "store.name", 30);
            if (a.Store != "")
            {
                if (BuiltIn.Contains(a.Store, StringComparer.OrdinalIgnoreCase))
                    throw new Exception("Netbeast already has a store called " + a.Store + ".");
                a.StoreRun = Own(a, Text(j, "store.run"));
                a.StoreGames = Json.At(j, "store.games");
                if (a.StoreRun == "" && a.StoreGames == null)
                    throw new Exception("The store needs \"games\" or \"run\".");
                a.StoreColor = Colour(Text(j, "store.color"));
            }
            foreach (var m in Json.At(j, "menu") as List<object> ?? new List<object>())
            {
                var i = new AddOn.Item
                {
                    Text = Text(m, "text", 60),
                    Open = Text(m, "open", 1000),
                    Run = Own(a, Text(m, "run")),
                    Args = Text(m, "args", 1000),
                };
                i.Stores = (Json.At(m, "stores") as List<object> ?? new List<object>()).OfType<string>().ToArray();
                if (i.Text == "" || (i.Open == "") == (i.Run == ""))
                    throw new Exception("Each menu item needs \"text\", and \"open\" or \"run\".");
                if (i.Open != "" && !SafeLink(i.Open))
                    throw new Exception("\"" + i.Text + "\" opens something that isn't a link.");
                a.Menu.Add(i);
                if (a.Menu.Count >= 10)
                    break;
            }
            a.OnStart = Own(a, Text(j, "events.started"));
            a.OnEnd = Own(a, Text(j, "events.ended"));
            if (a.Does == "")
                throw new Exception("It doesn't add anything.");
        }
        catch (FormatException)
        {
            a.Problem = "addon.json isn't valid JSON.";
        }
        catch (Exception x)
        {
            a.Problem = x.Message;
        }
        return a;
    }

    static readonly string[] BuiltIn =
    {
        "All",
        "Favorites",
        "Added",
        "Steam",
        "Epic",
        "Xbox",
        "Rockstar",
        "GOG",
        "Ubisoft",
        "EA",
        "Battle.net",
        "Amazon",
        "itch.io",
        "Emulators",
    };

    static Color Colour(string s)
    {
        int v;
        return
            Regex.IsMatch(s, "^#[0-9A-Fa-f]{6}$")
            && int.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)
            ? Color.FromArgb(v >> 16 & 255, v >> 8 & 255, v & 255)
            : Color.Empty;
    }

    // One of the add-on's own files. Nothing outside its folder
    static string Own(AddOn a, string name)
    {
        if (name == "")
            return "";
        var root = Path.GetFullPath(a.Folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        string f;
        try
        {
            f = Path.GetFullPath(
                Path.Combine(a.Folder, name.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar))
            );
        }
        catch
        {
            throw new Exception("\"" + name + "\" isn't a file name.");
        }
        if (!f.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(f))
            throw new Exception("\"" + name + "\" isn't in the add-on's folder.");
        return f;
    }

    // Web pages and launchers' links. Not files, and nothing that runs text
    internal static bool SafeLink(string s)
    {
        var m = Regex.Match(s, "^([a-z][a-z0-9+.-]+):", RegexOptions.IgnoreCase);
        return m.Success
            && !new[] { "file", "javascript", "data", "vbscript", "shell", "ms-msdt", "search-ms", "ms-settings" }.Contains(
                m.Groups[1].Value.ToLowerInvariant()
            );
    }

    // ---------- which ones you turned on ----------
    static readonly Dictionary<string, string> prints = new Dictionary<string, string>();

    // One checksum over every file it has
    internal static string Print(AddOn a)
    {
        lock (gate)
        {
            string p;
            if (prints.TryGetValue(a.Folder, out p))
                return p;
            using (var sha = SHA256.Create())
            {
                var t = new StringBuilder();
                foreach (var f in Directory.GetFiles(a.Folder, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
                {
                    if (f.StartsWith(Path.Combine(a.Folder, "data") + Path.DirectorySeparatorChar))
                        continue; // what it writes itself
                    using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        t.Append(f.Substring(a.Folder.Length)).Append(' ').Append(Convert.ToBase64String(sha.ComputeHash(s))).Append('\n');
                }
                return prints[a.Folder] = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(t.ToString()))).Replace("-", "");
            }
        }
    }

    static Dictionary<string, string> Approved()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Program.Try(() =>
        {
            if (File.Exists(AllowedFile))
                foreach (var l in File.ReadAllLines(AllowedFile))
                {
                    var p = l.Split('\t');
                    if (p.Length == 2)
                        d[p[0]] = p[1];
                }
        });
        return d;
    }

    public static bool Allowed(AddOn a)
    {
        string p;
        try
        {
            return Approved().TryGetValue(a.Id, out p) && p == Print(a);
        }
        catch
        {
            return false;
        }
    }

    // It was on, but isn't the same as then
    public static bool Changed(AddOn a)
    {
        string p;
        try
        {
            return Approved().TryGetValue(a.Id, out p) && p != Print(a);
        }
        catch
        {
            return false;
        }
    }

    public static void Allow(AddOn a, bool on)
    {
        lock (gate)
        {
            prints.Remove(a.Folder);
            var d = Approved();
            if (on)
                d[a.Id] = Print(a);
            else
                d.Remove(a.Id);
            Directory.CreateDirectory(Program.DataDir);
            File.WriteAllLines(AllowedFile, d.Select(x => x.Key + "\t" + x.Value).ToArray());
        }
    }

    static List<AddOn> Active
    {
        get { return All().Where(a => a.On).ToList(); }
    }

    // ---------- its store ----------
    public static string[] Stores()
    {
        try
        {
            return Active.Where(a => a.Store != "").Select(a => a.Store).ToArray();
        }
        catch
        {
            return new string[0];
        }
    }

    public static Color ColorOf(string store)
    {
        var a = All().FirstOrDefault(x => x.Store.Equals(store, StringComparison.OrdinalIgnoreCase));
        return a == null ? Color.Empty : a.StoreColor;
    }

    public static void Games(List<Game> games)
    {
        foreach (var a in Active.Where(x => x.Store != ""))
        {
            if (Settings.Hidden.Contains(a.Store))
                continue;
            try
            {
                games.AddRange(List(a));
            }
            catch (Exception x)
            {
                Log(a, x.Message);
            }
        }
    }

    internal static List<Game> List(AddOn a)
    {
        object l = a.StoreGames;
        if (a.StoreRun != "")
        {
            var t = Ask(a, a.StoreRun, "games", 30000).TrimStart('\uFEFF').Trim();
            object j;
            try
            {
                j = Json.Parse(t);
            }
            catch
            {
                throw new Exception("its answer isn't valid JSON");
            }
            l = j as List<object> ?? Json.At(j, "games");
        }
        var o = new List<Game>();
        var seen = new HashSet<string>();
        foreach (var e in l as List<object> ?? new List<object>())
        {
            if (o.Count >= MostGames)
                break;
            var g = One(a, e);
            if (g != null && seen.Add(g.Key))
                o.Add(g);
        }
        Log(a, o.Count + " games");
        return o;
    }

    static Game One(AddOn a, object e)
    {
        var name = Text(e, "name");
        if (name == "")
            return null;
        var id = Text(e, "id");
        var link = Text(e, "link", 2000);
        var folder = Slash(Text(e, "folder", 1000));
        var exe = Slash(Text(e, "exe", 1000));
        var g = new Game
        {
            Store = a.Store,
            Name = name,
            AppId = id != "" ? id : name.ToLowerInvariant(),
            Args = Text(e, "args", 2000),
            Folder = folder == "" ? null : folder.TrimEnd('\\', '/'),
        };
        var size = Json.At(e, "size");
        if (size is double && (double)size > 0)
            g.Size = (long)(double)size;
        var there = Json.At(e, "installed");
        g.NotInstalled = there is bool && !(bool)there;
        if (exe != "")
        {
            if (!Path.IsPathRooted(exe))
            {
                if (folder == "")
                    return null;
                exe = Path.Combine(folder, exe);
            }
            if (!File.Exists(exe))
                return null;
            g.Target = exe;
            if (g.Folder == null)
                g.Folder = Path.GetDirectoryName(exe);
        }
        else if (link != "" && SafeLink(link))
            g.Target = link;
        else
            return null;
        var art = Text(e, "cover", 2000);
        if (Regex.IsMatch(art, "^https://", RegexOptions.IgnoreCase))
            g.Art = art;
        else if (art != "")
            Program.Try(() => g.Art = Own(a, art));
        return g;
    }

    static string Slash(string p)
    {
        return p.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
    }

    // The cover it gave: a picture of its own, or one on the web
    public static Image Cover(Game g)
    {
        if (string.IsNullOrEmpty(g.Art))
            return null;
        if (!g.Art.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return File.Exists(g.Art) ? Library.FitCover(g.Art) : null;
        var tmp = Path.GetTempFileName();
        try
        {
            var b = Web.Bytes(g.Art);
            if (b.Length > 20000000)
                return null;
            File.WriteAllBytes(tmp, b);
            return Library.FitCover(tmp);
        }
        finally
        {
            Program.Try(() => File.Delete(tmp));
        }
    }

    // ---------- its programs ----------
    static ProcessStartInfo How(AddOn a, string file, string args)
    {
        lock (gate)
            prints.Remove(a.Folder);
        if (!Allowed(a))
            throw new Exception("its files changed since you turned it on"); // looked at again right before anything runs
        var kind = Path.GetExtension(file).ToLowerInvariant();
        string q = "\"" + file + "\"";
        ProcessStartInfo p;
        if (kind == ".ps1")
            p = new ProcessStartInfo(
                Program.Linux ? "pwsh" : "powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File " + q + " " + args
            );
        else if (kind == ".py")
            p = new ProcessStartInfo(Program.Linux ? "python3" : "py", q + " " + args);
        else if (kind == ".sh")
            p = new ProcessStartInfo("sh", q + " " + args);
        else if (kind == ".bat" || kind == ".cmd")
            p = new ProcessStartInfo("cmd.exe", "/c \"" + q + " " + args + "\"");
        else
            p = new ProcessStartInfo(file, args);
        p.UseShellExecute = false;
        p.CreateNoWindow = true;
        p.WorkingDirectory = a.Folder;
        p.EnvironmentVariables["NETBEAST_VERSION"] = Program.Version;
        return p;
    }

    static void About(ProcessStartInfo p, Game g)
    {
        p.EnvironmentVariables["GAME_NAME"] = g.Name ?? "";
        p.EnvironmentVariables["GAME_STORE"] = g.Store ?? "";
        p.EnvironmentVariables["GAME_ID"] = g.AppId ?? "";
        p.EnvironmentVariables["GAME_FOLDER"] = g.Folder ?? "";
    }

    // Runs it and gives what it printed
    static string Ask(AddOn a, string file, string args, int ms)
    {
        var how = How(a, file, args);
        how.RedirectStandardOutput = true;
        how.StandardOutputEncoding = Encoding.UTF8;
        using (var p = Process.Start(how))
        {
            var t = new StringBuilder();
            bool much = false;
            var read = new Thread(
                () =>
                    Program.Try(() =>
                    {
                        var b = new char[8192];
                        int n;
                        while ((n = p.StandardOutput.Read(b, 0, b.Length)) > 0)
                        {
                            if (t.Length + n > MostText)
                            {
                                much = true;
                                break;
                            }
                            t.Append(b, 0, n);
                        }
                    })
            )
            {
                IsBackground = true,
            };
            read.Start();
            bool done = read.Join(ms);
            if (!done || much)
            {
                Program.Try(p.Kill);
                throw new Exception(much ? "it printed too much" : "it didn't answer within " + ms / 1000 + " seconds");
            }
            if (!p.WaitForExit(3000))
                Program.Try(p.Kill);
            else if (p.ExitCode != 0)
                throw new Exception("it stopped with error " + p.ExitCode);
            return t.ToString();
        }
    }

    static void Start(AddOn a, string file, string args, Game g)
    {
        try
        {
            var p = How(a, file, args);
            About(p, g);
            using (Process.Start(p)) { }
        }
        catch (Exception x)
        {
            Log(a, Path.GetFileName(file) + ": " + x.Message);
        }
    }

    public static void GameStarted(Game g)
    {
        if (g != null)
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Program.Try(() =>
                    {
                        foreach (var a in Active.Where(x => x.OnStart != ""))
                            Start(a, a.OnStart, "started", g);
                    });
                }
            );
    }

    public static void GameEnded(Game g)
    {
        if (g != null)
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Program.Try(() =>
                    {
                        foreach (var a in Active.Where(x => x.OnEnd != ""))
                            Start(a, a.OnEnd, "ended", g);
                    });
                }
            );
    }

    // ---------- its menu items ----------
    public static List<KeyValuePair<AddOn, AddOn.Item>> MenuFor(Game g)
    {
        var o = new List<KeyValuePair<AddOn, AddOn.Item>>();
        Program.Try(() =>
        {
            foreach (var a in Active)
            foreach (var i in a.Menu)
                if (i.Stores.Length == 0 || i.Stores.Contains(g.Store, StringComparer.OrdinalIgnoreCase))
                    o.Add(new KeyValuePair<AddOn, AddOn.Item>(a, i));
        });
        return o;
    }

    // {name} {store} {id} {folder}, made safe for a link or for a command line
    internal static string Fill(string t, Game g, bool link)
    {
        Func<string, string> safe = s => link ? Uri.EscapeDataString(s ?? "") : (s ?? "").Replace("\"", "").TrimEnd('\\');
        return Regex.Replace(
            t,
            @"\{(name|store|id|folder)\}",
            m =>
                safe(
                    m.Value == "{name}" ? g.Name
                    : m.Value == "{store}" ? g.Store
                    : m.Value == "{id}" ? g.AppId
                    : g.Folder
                )
        );
    }

    public static void Click(AddOn a, AddOn.Item i, Game g)
    {
        if (!a.On)
            return;
        if (i.Open != "")
        {
            var l = Fill(i.Open, g, true);
            if (SafeLink(l))
                Program.Try(() => Program.Open(l));
        }
        else
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Start(a, i.Run, Fill(i.Args, g, false), g);
                }
            );
    }

    // ---------- adding and removing ----------
    // From a .zip with addon.json at the top, or in its one folder. Replaces the same add-on; it's off until you turn it on
    public static AddOn Install(string zip)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "netbeast-addon-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var z = ZipFile.OpenRead(zip))
            {
                var e = z.Entries.Where(x => Path.GetFileName(x.FullName) == "addon.json").OrderBy(x => x.FullName.Length).FirstOrDefault();
                if (e == null)
                    throw new Exception("There\u2019s no addon.json in that file, so it isn\u2019t a Netbeast add-on.");
                var top = e.FullName.Substring(0, e.FullName.Length - "addon.json".Length);
                if (z.Entries.Count > 5000 || z.Entries.Sum(x => x.Length) > 300L << 20)
                    throw new Exception("That add-on is too big.");
                var root = Path.GetFullPath(tmp) + Path.DirectorySeparatorChar;
                foreach (var x in z.Entries.Where(x => x.FullName.StartsWith(top) && !x.FullName.EndsWith("/")))
                {
                    var to = Path.GetFullPath(
                        Path.Combine(tmp, x.FullName.Substring(top.Length).Replace('/', Path.DirectorySeparatorChar))
                    );
                    if (!to.StartsWith(root))
                        throw new Exception("That file tries to write outside its own folder, so it wasn\u2019t added.");
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    x.ExtractToFile(to);
                }
            }
            var a = Read(tmp);
            if (a.Problem != "")
                throw new Exception(a.Problem);
            var id = Regex.Replace(a.Name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (id == "")
                id = "addon";
            var place = Path.Combine(Root, id);
            Directory.CreateDirectory(Root);
            if (Directory.Exists(place))
            {
                var had = Read(place);
                Allow(had, false);
                Directory.Delete(place, true);
            }
            Copy(tmp, place);
            Again();
            return All().First(x => x.Id == id);
        }
        finally
        {
            Program.Try(() =>
            {
                if (Directory.Exists(tmp))
                    Directory.Delete(tmp, true);
            });
        }
    }

    static void Copy(string from, string to)
    {
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var t = to + f.Substring(from.Length);
            Directory.CreateDirectory(Path.GetDirectoryName(t));
            File.Copy(f, t);
        }
    }

    public static void Remove(AddOn a)
    {
        Allow(a, false);
        var root = Path.GetFullPath(Root) + Path.DirectorySeparatorChar;
        if (Path.GetFullPath(a.Folder).StartsWith(root) && Directory.Exists(a.Folder))
            Directory.Delete(a.Folder, true);
        Again();
    }

    static void Log(AddOn a, string s)
    {
        Program.Log("addons.log", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + a.Name + ": " + s);
    }
}
