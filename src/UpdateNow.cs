// Netbeast - the Update buttons in "Game updates". Steam and Epic: asked to update the game while they stay in the tray.
// GOG: downloaded and installed by Netbeast itself, no launcher at all. The others take no such request: they're opened out of sight and update their games themselves.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

static class UpdateNow
{
    class Note
    {
        public string Text;
        public bool Bad;
        public DateTime Until;
    }

    static readonly object gate = new object();
    static readonly Dictionary<string, Note> notes = new Dictionary<string, Note>(); // game -> what's being done about it
    static readonly List<Game> steam = new List<Game>(),
        gog = new List<Game>();
    static bool steamOn,
        gogOn;
    static readonly Dictionary<string, LaunchWait> gogState = new Dictionary<string, LaunchWait>();
    public static event Action Installed; // a GOG game was updated: the library should be read again

    static void Say(Game g, string text, bool bad, int minutes)
    {
        lock (gate)
            notes[g.Key] = new Note
            {
                Text = text,
                Bad = bad,
                Until = DateTime.UtcNow.AddMinutes(minutes),
            };
    }

    public static string Said(Game g, out bool bad)
    {
        lock (gate)
        {
            Note n;
            if (notes.TryGetValue(g.Key, out n) && n.Until > DateTime.UtcNow)
            {
                bad = n.Bad;
                return n.Text;
            }
            bad = false;
            return null;
        }
    }

    public static LaunchWait Gog(Game g)
    {
        lock (gate)
        {
            LaunchWait w;
            return gogState.TryGetValue(g.Key, out w) ? w : null;
        }
    }

    public static bool Busy
    {
        get
        {
            lock (gate)
                return gogOn;
        }
    }

    // The Update button
    public static void Start(Game g)
    {
        bool bad;
        if (Said(g, out bad) != null && !bad)
            return; // already asked
        lock (gate)
            if (gogState.ContainsKey(g.Key) || gog.Any(x => x.Key == g.Key) || steam.Any(x => x.Key == g.Key))
                return;
        if (g.Store == "Steam")
        {
            Say(g, "Asking Steam\u2026", false, 4);
            lock (gate)
            {
                steam.Add(g);
                if (steamOn)
                    return;
                steamOn = true;
            }
            Run(AskSteam);
        }
        else if ((Installs.EpicOurs(g) && EpicAccount.SignedIn) || (AmazonGames.Has(g) && AmazonAccount.SignedIn))
            Installs.Renew(g); // Epic's launcher doesn't know it: Netbeast updates it itself
        else if (g.Store == "Epic")
        {
            Say(g, "Asking Epic\u2026", false, 4);
            Run(() => AskEpic(g));
        }
        else if (g.Store == "GOG")
        {
            if (g.GogAddOns)
            {
                Say(g, "It has add-ons, so update it on GOG's page or in GOG Galaxy, to keep them matching.", false, 2);
                Program.Try(() =>
                {
                    if (!LauncherOpened("GOG"))
                        Program.Open("https://www.gog.com/account");
                });
                return;
            }
            Say(g, "Waiting its turn\u2026", false, 600);
            lock (gate)
            {
                gog.Add(g);
                if (gogOn)
                    return;
                gogOn = true;
            }
            Run(DoGog);
        }
        else
            Run(() =>
            {
                if (LauncherCloser.OpenHidden(g.Store))
                    Say(g, GameUpdate.Launcher(g) + " is open and will update it", false, 10);
                else
                    Say(g, "Couldn't find its launcher on this PC", true, 1);
            });
    }

    static bool LauncherOpened(string store)
    {
        var exe = StoreIcons.LauncherExe(store);
        if (string.IsNullOrEmpty(exe))
            return false;
        Outside.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        return true;
    }

    static void Run(Action a)
    {
        new Thread(() =>
        {
            try
            {
                a();
            }
            catch (Exception x)
            {
                Log(x.Message);
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    internal static void Log(string s)
    {
        Program.Log("updates.log", DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + s);
    }

    // ---------- Steam: its own "check this game's files" link, which brings the game up to date without starting it ----------
    static void AskSteam()
    {
        try
        {
            bool was = LauncherCloser.IsOpen("Steam"),
                open = LauncherCloser.OpenHidden("Steam");
            if (open)
                open = SignedIn(was);
            while (true)
            {
                Game g;
                lock (gate)
                {
                    if (steam.Count == 0)
                    {
                        steamOn = false;
                        return;
                    }
                    g = steam[0];
                    steam.RemoveAt(0);
                }
                if (!open)
                {
                    Say(g, "Open Steam and sign in, then try again", true, 1);
                    continue;
                }
                var w = GameUpdate.Check(g);
                if (w != null && w.What == LaunchWait.Kind.Updating)
                {
                    Say(g, "", false, 0);
                    continue;
                } // started by itself meanwhile
                Program.Open("steam://validate/" + g.AppId);
                LauncherCloser.KeepSteamDown();
                Log("Steam asked: " + g.Name);
                Say(g, "Steam is checking its files\u2026", false, 10);
                Thread.Sleep(4000);
            }
        }
        catch (Exception x)
        {
            Log("Steam: " + x.Message);
            lock (gate)
            {
                steam.Clear();
                steamOn = false;
            }
        }
    }

    // Open (out of sight) and signed in. Background thread
    public static bool SteamReady()
    {
        bool was = LauncherCloser.IsOpen("Steam");
        return LauncherCloser.OpenHidden("Steam") && SignedIn(was);
    }

    // Steam says who's signed in once it's ready to take requests. Up to 2 minutes
    static bool SignedIn(bool was)
    {
        if (Program.Linux)
            return true;
        for (int i = 0; i < 60; i++)
        {
            Thread.Sleep(was && i == 0 ? 0 : 2000);
            bool on = false;
            Program.Try(() =>
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess"))
                    on = k != null && Convert.ToInt64(k.GetValue("ActiveUser", 0)) != 0;
            });
            if (on && LauncherCloser.IsOpen("Steam"))
            {
                if (!was)
                    Thread.Sleep(6000);
                return true;
            }
        }
        return false;
    }

    // ---------- Epic: its documented "check for updates" request ----------
    internal static string EpicLink(Game g)
    {
        return (g.Target ?? "").Replace("action=launch", "action=updatecheck");
    }

    static readonly object epicGate = new object();

    static void AskEpic(Game g)
    {
        lock (epicGate)
        { // one at a time
            bool was = LauncherCloser.IsOpen("Epic");
            if (!LauncherCloser.OpenHidden("Epic"))
            {
                Say(g, "Couldn't find the Epic launcher on this PC", true, 1);
                return;
            }
            if (!was)
                Thread.Sleep(20000);
            var link = EpicLink(g);
            if (!link.StartsWith("com.epicgames.launcher://") || !link.Contains("updatecheck"))
            {
                Say(g, "Epic is open and will update it", false, 10);
                return;
            }
            Program.Open(link);
            Log("Epic asked: " + g.Name);
            Say(g, "Epic is checking for the update\u2026", false, 10);
            Thread.Sleep(3000);
        }
    }

    // ---------- GOG: the newer installer, run over the game ----------
    static string Folder(Game g)
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Netbeast", "Updates", g.AppId);
    }

    static void Set(Game g, int percent, long got, long total)
    {
        lock (gate)
            gogState[g.Key] = new LaunchWait
            {
                Game = g,
                What = LaunchWait.Kind.Updating,
                Percent = percent,
                Got = got,
                Total = total,
            };
    }

    internal static Func<string, GogInstaller> Ask = GogAccount.Installer;
    internal static Func<string, string> Link = GogAccount.Secure;
    internal static Func<string, string, int> RunSetup = GogDownload.Install; // swappable for tests

    // What Netbeast updated each GOG game to: not offered again, even if the game writes its version down differently
    static readonly string doneFile = Path.Combine(Program.DataDir, "gog-updated.txt");

    internal static bool Did(string id, string version)
    {
        try
        {
            return File.Exists(doneFile) && File.ReadAllLines(doneFile).Contains(id + "\t" + version);
        }
        catch
        {
            return false;
        }
    }

    // Downloads left behind when Netbeast was closed in the middle of one
    public static void Tidy()
    {
        if (Program.Linux || Busy)
            return;
        var all = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Netbeast", "Updates");
        if (!Directory.Exists(all))
            return;
        foreach (var d in Directory.GetDirectories(all))
            Program.Try(() =>
            {
                if (!Directory.GetFiles(d).Any(f => File.GetLastWriteTimeUtc(f) > DateTime.UtcNow.AddHours(-12)))
                    Directory.Delete(d, true);
            });
    }

    static void DoGog()
    {
        while (true)
        {
            Game g;
            lock (gate)
            {
                if (gog.Count == 0)
                {
                    gogOn = false;
                    return;
                }
                g = gog[0];
                gog.RemoveAt(0);
                notes.Remove(g.Key);
                gogState[g.Key] = new LaunchWait { Game = g, What = LaunchWait.Kind.Updating };
            }
            var dir = Folder(g);
            bool ok = false;
            try
            {
                if (string.IsNullOrEmpty(g.Folder) || !Directory.Exists(g.Folder))
                    throw new Exception("its folder is missing");
                Set(g, 0, 0, 0);
                var inst = Ask(g.AppId);
                if (inst == null)
                    throw new Exception("GOG has no download for it");
                Room(dir, inst.TotalSize);
                Room(g.Folder, inst.TotalSize);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                long total = Math.Max(1, inst.TotalSize),
                    before = 0;
                string exe = null;
                foreach (var f in inst.Files)
                {
                    var url = Link(f.DownlinkApi);
                    if (string.IsNullOrEmpty(url))
                        throw new Exception("GOG didn't share the download");
                    long b = before;
                    int said = Environment.TickCount;
                    var path = GogDownload.Download(
                        url,
                        dir,
                        (d, t) =>
                        {
                            if (Environment.TickCount - said < 500)
                                return;
                            said = Environment.TickCount;
                            Set(g, (int)Math.Min(99, (b + d) * 100 / total), Math.Min(total, b + d), total);
                        },
                        null
                    );
                    var size = new FileInfo(path).Length;
                    if (f.Size > 0 && size < f.Size * 0.98)
                        throw new Exception("the download was cut short");
                    before += f.Size;
                    if (exe == null && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        exe = path;
                }
                if (exe == null)
                    throw new Exception("the download had no installer in it");
                if (FpsWatch.Processes(g, null).Count > 0)
                    throw new Exception("close the game first");
                Set(g, -1, 0, 0);
                Say(g, "Installing\u2026 (Windows may ask for permission)", false, 120);
                int code = RunSetup(exe, g.Folder.TrimEnd('\\', '/'));
                if (code != 0)
                    throw new Exception("its installer stopped (" + code + ")");
                GameUpdates.Updated(g, inst.Version);
                ok = true;
                Program.Try(() =>
                {
                    Directory.CreateDirectory(Program.DataDir);
                    File.AppendAllText(doneFile, g.AppId + "\t" + inst.Version + Environment.NewLine);
                });
                Log("GOG updated: " + g.Name + " to " + inst.Version);
                lock (gate)
                    notes.Remove(g.Key);
            }
            catch (Win32Exception)
            {
                Say(g, "Windows wasn't given permission to install it", true, 2);
            }
            catch (Exception x)
            {
                Log("GOG " + g.Name + ": " + x.Message);
                Say(g, "Couldn't update: " + x.Message, true, 2);
            }
            lock (gate)
                gogState.Remove(g.Key);
            Program.Try(() =>
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            });
            if (ok)
            {
                var c = Installed;
                if (c != null)
                    Program.Try(() => c());
            }
        }
    }

    static void Room(string folder, long need)
    {
        long free = long.MaxValue;
        Program.Try(() => free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))).AvailableFreeSpace);
        if (free < need + 1073741824L)
            throw new Exception("not enough free space on " + Path.GetPathRoot(folder).TrimEnd('\\'));
    }
}

// Is there a newer version? For stores that don't leave the answer on this PC.
static class NewerVersion
{
    // "1.0.7", "2.0.0.15", "1.32 (gog-5)": the numbers in front. Null when it doesn't start like a version, so nothing is guessed
    static int[] Parts(string v)
    {
        var m = Regex.Match(v ?? "", @"^\s*v?\.?(\d+(?:\.\d+)+)", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        var o = new List<int>();
        foreach (var p in m.Groups[1].Value.Split('.'))
        {
            int n;
            if (!int.TryParse(p, out n))
                return null;
            o.Add(n);
        }
        return o.ToArray();
    }

    public static bool Newer(string there, string here)
    {
        int[] a = Parts(there),
            b = Parts(here);
        if (a == null || b == null)
            return false;
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            int x = i < a.Length ? a[i] : 0,
                y = i < b.Length ? b[i] : 0;
            if (x != y)
                return x > y;
        }
        return false;
    }

    // Battle.net games: .build.info in the game's folder says what's installed; Blizzard's version server says what's newest
    static string VersionUrl = "https://us.version.battle.net/v2/products/"; // swappable for tests

    static List<Dictionary<string, string>> Table(string text)
    {
        var o = new List<Dictionary<string, string>>();
        string[] head = null;
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.TrimEnd('\r');
            if (l.Trim() == "" || l.StartsWith("#"))
                continue;
            var c = l.Split('|');
            if (head == null)
            {
                head = c.Select(h => h.Split('!')[0].Trim()).ToArray();
                continue;
            }
            var d = new Dictionary<string, string>();
            for (int i = 0; i < head.Length && i < c.Length; i++)
                d[head[i]] = c[i].Trim();
            o.Add(d);
        }
        return o;
    }

    static string At(Dictionary<string, string> d, string k)
    {
        string v;
        return d.TryGetValue(k, out v) ? v : "";
    }

    public static bool BattleNet(Game g)
    {
        var f = Path.Combine(g.Folder ?? "", ".build.info");
        if (!File.Exists(f))
            return false;
        foreach (var here in Table(File.ReadAllText(f)))
        {
            var product = At(here, "Product");
            var region = At(here, "Branch");
            if (At(here, "Active") != "1" || !Regex.IsMatch(product, "^[a-z0-9_]+$") || region == "cn")
                continue;
            var there = Table(Web.Get(VersionUrl + product + "/versions")).FirstOrDefault(r => At(r, "Region") == region);
            if (there == null)
                continue;
            if (Newer(At(there, "VersionsName"), At(here, "Version")))
                return true;
        }
        return false;
    }

    public static bool Gog(Game g)
    {
        if (string.IsNullOrEmpty(g.GogVersion) || string.IsNullOrEmpty(g.AppId))
            return false;
        var i = UpdateNow.Ask(g.AppId);
        return i != null && !UpdateNow.Did(g.AppId, i.Version) && Newer(i.Version, g.GogVersion);
    }
}
