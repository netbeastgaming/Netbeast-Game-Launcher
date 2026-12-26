// Netbeast - installing games from Netbeast. Epic and Amazon: downloaded by Netbeast itself (EpicDownload.cs, Amazon.cs), no launcher at all. Steam: Steam downloads it, hidden, and Netbeast shows how far it is.
// The others can only be installed from their own window: it's put away once the download has begun (InstallWatch). What's going on is kept in installs.txt, so it goes on after a restart.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

class Install
{
    public enum State
    {
        Waiting,
        Working,
        Paused,
        Failed,
        Done,
    }

    public Game Game;
    public string Folder = "";
    public bool Voices,
        Update,
        Launcher,
        Passive; // Passive: found in Steam, only watched. Update: the game is here already (a newer version, or a repair). Launcher: only its own launcher can install it
    public volatile State Now = State.Waiting;
    public volatile string Note = "";
    public volatile int Percent = -1;
    public long Got,
        Total,
        Speed;
    internal volatile bool Stop,
        Dropped;
    public bool Move;
    public string From = ""; // Move: the game goes from From to Folder (GameMove.cs)
    public List<EpicAddon> Addons = new List<EpicAddon>();
    public bool AddonsOnly; // Epic add-ons that come along. AddonsOnly: the game itself is done
    internal volatile bool Requeue; // stopped only to let another one go first
    public string Mark
    {
        get
        {
            return Path.Combine(
                Program.DataDir,
                "installs",
                "moving-" + Regex.Replace(Game.Store + "-" + Game.AppId, "[^A-Za-z0-9_-]", "_")
            );
        }
    }
    public bool Steam
    {
        get { return Game.Store == "Steam" && !Move; }
    } // downloaded by Steam. The others take turns in Netbeast's own line
    public bool CanDrop
    {
        get { return !Update && !Dropped && Now != State.Done && !(Move && File.Exists(Mark)); }
    }
    public string Word
    {
        get
        {
            return Dropped ? "CANCELLING"
                : Now == State.Paused ? "PAUSED"
                : Now == State.Failed ? "NEEDS YOU"
                : Now == State.Waiting ? "WAITING"
                : (
                    Move ? "MOVING"
                    : Update ? "UPDATING"
                    : "INSTALLING"
                ) + (Percent >= 0 ? " " + Percent + "%" : "");
        }
    }
    public string Line
    {
        get
        {
            if (Dropped)
                return Note;
            if (Now == State.Paused)
                return "Paused" + (Total > 0 ? " at " + Percent + "%" : "") + ".";
            if (Now != State.Working)
                return Note;
            var s = Note;
            if (Total > 0)
                s += "  \u00B7  " + (Got > 0 ? Storage.Size(Got) : "0 MB") + " of " + Storage.Size(Total);
            if (Speed > 100000)
            {
                s += "  \u00B7  " + Storage.Size(Speed) + "/s";
                long left = (Total - Got) / Speed;
                if (Total > Got && left < 360000)
                    s +=
                        "  \u00B7  about "
                        + (
                            left >= 3600 ? left / 3600 + " h " + left % 3600 / 60 + " min"
                            : left >= 60 ? left / 60 + " min"
                            : "a minute"
                        )
                        + " left";
            }
            return s;
        }
    }
}

class EpicAddon
{
    public string App = "",
        Ns = "",
        Item = "",
        Name = "";

    public Game AsGame()
    {
        return new Game
        {
            Store = "Epic",
            AppId = App,
            EpicNs = Ns,
            EpicItem = Item,
            Name = Name,
        };
    }

    static string C(string s)
    {
        return Regex.Replace(s ?? "", "[\\|;\t\r\n]", " ").Trim();
    }

    public static string Text(IEnumerable<EpicAddon> l)
    {
        return string.Join(";", l.Select(a => C(a.App) + "|" + C(a.Ns) + "|" + C(a.Item) + "|" + C(a.Name)).ToArray());
    }

    public static List<EpicAddon> Parse(string s)
    {
        return (s ?? "")
            .Split(';')
            .Select(x => x.Split('|'))
            .Where(p => p.Length == 4 && p[0].Trim() != "")
            .Select(p => new EpicAddon
            {
                App = p[0].Trim(),
                Ns = p[1],
                Item = p[2],
                Name = p[3].Trim(),
            })
            .ToList();
    }
}

static class Installs
{
    static readonly object gate = new object();
    static List<Install> all;
    static bool running;
    static readonly string file = Path.Combine(Program.DataDir, "installs.txt");
    public static event Action<Install> Changed; // about once a second while something is going on, from another thread

    [DllImport("kernel32.dll")]
    static extern uint SetThreadExecutionState(uint f);

    static List<Install> All()
    { // inside gate
        if (all != null)
            return all;
        all = new List<Install>();
        Program.Try(() =>
        {
            if (File.Exists(file))
                foreach (var l in File.ReadAllLines(file))
                {
                    var p = l.Split('\t');
                    if (p.Length < 9)
                        continue;
                    all.Add(
                        new Install
                        {
                            Game = new Game
                            {
                                Store = p[0],
                                AppId = p[1],
                                Name = p[2],
                                EpicNs = p[3],
                                EpicItem = p[4],
                                NotInstalled = p[8] != "1" && !(p.Length > 10 && p[10] == "1"),
                                Target = p.Length > 9 ? p[9] : null,
                                Folder = p.Length > 11 && p[11] != "" ? p[11] : p[5],
                            },
                            Move = p.Length > 10 && p[10] == "1",
                            From = p.Length > 11 ? p[11] : "",
                            AddonsOnly = p.Length > 12 && p[12] == "1",
                            Addons = p.Length > 13 ? EpicAddon.Parse(p[13]) : new List<EpicAddon>(),
                            Folder = p[5],
                            Voices = p[6] == "1",
                            Now = p[7] == "1" ? Install.State.Paused : Install.State.Waiting,
                            Update = p[8] == "1",
                            Note = "Waiting its turn",
                        }
                    );
                }
        });
        return all;
    }

    static void Save()
    {
        string[] l;
        lock (gate)
            l = All()
                .Where(j => j.Now != Install.State.Done && !j.Passive)
                .Select(j =>
                    string.Join(
                        "\t",
                        new[]
                        {
                            j.Game.Store,
                            j.Game.AppId,
                            j.Game.Name,
                            j.Game.EpicNs,
                            j.Game.EpicItem,
                            j.Folder,
                            j.Voices ? "1" : "0",
                            j.Now == Install.State.Paused || j.Now == Install.State.Failed ? "1" : "0",
                            j.Update ? "1" : "0",
                            j.Game.Target,
                            j.Move ? "1" : "0",
                            j.From,
                            j.AddonsOnly ? "1" : "0",
                            EpicAddon.Text(j.Addons),
                        }
                            .Select(s => Regex.Replace(s ?? "", "[\t\r\n]", " "))
                            .ToArray()
                    )
                )
                .ToArray();
        Program.Try(() =>
        {
            if (l.Length == 0)
                File.Delete(file);
            else
                File.WriteAllLines(file, l);
        });
    }

    static void Tell(Install j)
    {
        var c = Changed;
        if (c != null)
            Program.Try(() => c(j));
    }

    internal static void Log(string s)
    {
        UpdateNow.Log("install: " + s);
    }

    public static Install For(Game g)
    {
        if (g == null)
            return null;
        lock (gate)
            return All().FirstOrDefault(j => j.Now != Install.State.Done && j.Game.Key == g.Key);
    }

    public static List<Install> List()
    {
        lock (gate)
            return All().Where(j => j.Now != Install.State.Done).ToList();
    }

    // Half there: not to be shown as installed yet
    public static bool Partial(string app)
    {
        lock (gate)
            return All()
                .Any(j =>
                    !j.Update
                    && !j.Move
                    && j.Now != Install.State.Done
                    && j.Game.Store == "Epic"
                    && string.Equals(j.Game.AppId, app, StringComparison.OrdinalIgnoreCase)
                );
    }

    // When Netbeast opens: goes on with what wasn't finished
    public static void GoOn()
    {
        List<Install> l;
        lock (gate)
            l = All().ToList();
        if (l.Count == 0)
            return;
        foreach (var j in l)
            if (j.Steam && j.Now == Install.State.Waiting && FindLib(j.Game.AppId) != null)
                Start(j);
        Pump();
    }

    public static void Add(Install j)
    {
        lock (gate)
        {
            if (For(j.Game) != null)
                return;
            All().RemoveAll(x => x.Game.Key == j.Game.Key);
            All().Add(j);
        }
        j.Now = Install.State.Waiting;
        j.Note = "Waiting its turn";
        Save();
        Log("asked: " + j.Game.Store + " " + j.Game.Name + " to " + j.Folder);
        Tell(j);
        if (j.Steam)
            Start(j);
        else
            Pump();
    }

    // An update that hasn't touched the game yet: it can still be played
    public static bool Untouched(Install j)
    {
        if (j != null && j.Move)
            return j.Now != Install.State.Working && !GameMove.Begun(j);
        return j != null && j.Update && !j.Steam && j.Now != Install.State.Working && !File.Exists(Path.Combine(Dir(j.Game), "done.txt"));
    }

    // One place up in the line. Ahead of the one that's busy: that one waits its turn again
    public static void Up(Install j)
    {
        Swap(j, -1);
    }

    public static void Down(Install j)
    {
        Swap(j, 1);
    }

    public static int Place(Install j, out int of)
    {
        lock (gate)
        {
            var q = Line();
            of = q.Count;
            return q.IndexOf(j);
        }
    }

    static List<Install> Line()
    {
        return All().Where(x => !x.Steam && x.Now != Install.State.Done && !x.Dropped).ToList();
    }

    static void Swap(Install j, int by)
    {
        Install first,
            second;
        lock (gate)
        {
            var q = Line();
            int i = q.IndexOf(j),
                k = i + by;
            if (i < 0 || k < 0 || k >= q.Count)
                return;
            first = by < 0 ? j : q[k];
            second = by < 0 ? q[k] : j; // first: ahead from now on
            int a = All().IndexOf(first),
                b = All().IndexOf(second);
            All()[a] = second;
            All()[b] = first;
            if (second.Now == Install.State.Working && first.Now == Install.State.Waiting)
            {
                second.Requeue = true;
                second.Stop = true;
            }
        }
        Save();
        Tell(first);
        Tell(second);
    }

    public static void Pause(Install j)
    {
        if (j.Steam || (j.Now != Install.State.Working && j.Now != Install.State.Waiting))
            return;
        j.Stop = true;
        if (j.Now == Install.State.Waiting)
        {
            j.Now = Install.State.Paused;
            Save();
        }
        Tell(j);
    }

    public static void Resume(Install j)
    {
        if (j.Now != Install.State.Paused && j.Now != Install.State.Failed)
            return;
        j.Stop = false;
        j.Now = Install.State.Waiting;
        j.Note = "Waiting its turn";
        Save();
        Tell(j);
        if (j.Steam)
            Start(j);
        else
            Pump();
    }

    // Gives up: what was downloaded is deleted. (Steam has to be closed for that, for a moment)
    public static void Drop(Install j)
    {
        if (!j.CanDrop)
            return;
        j.Dropped = j.Stop = true;
        j.Note = "Cancelling";
        Tell(j);
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                for (int i = 0; i < 300 && j.Now == Install.State.Working; i++)
                    Thread.Sleep(100);
                if (j.Steam)
                    try
                    {
                        Undo(j);
                    }
                    catch (Exception x)
                    {
                        j.Dropped = j.Stop = false;
                        j.Note = x.Message;
                        j.Now = Install.State.Failed;
                        Save();
                        Tell(j);
                        return;
                    }
                else if (j.Move)
                    GameMove.Undo(j);
                else
                    Program.Try(() =>
                    {
                        var p = Kept(j.Game);
                        var log = Path.Combine(Dir(j.Game), "done.txt");
                        if (p != null && File.Exists(log))
                        {
                            var right = new HashSet<int>(Before(log));
                            Remove(
                                j.Folder,
                                p.Files.Where((f, i) => !right.Contains(i))
                                    .SelectMany(f => j.Game.Store == "Amazon" ? new[] { f.Name, f.Name + ".nbpart" } : new[] { f.Name })
                            );
                        }
                    });
                Forget(j);
                lock (gate)
                    All().Remove(j);
                Save();
                Log("given up: " + j.Game.Name);
                j.Now = Install.State.Done;
                Tell(j);
                Pump();
            }
        );
    }

    // the files that were right before anything was downloaded: written first in the log
    static IEnumerable<int> Before(string log)
    {
        foreach (var l in File.ReadLines(log).Skip(1))
        {
            int n;
            if (l.StartsWith("F ") && int.TryParse(l.Substring(2), out n))
                yield return n;
            else
                yield break;
        }
    }

    // Deletes exactly these files, and the folders that end up empty
    static void Remove(string folder, IEnumerable<string> names)
    {
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in names)
            Program.Try(() =>
            {
                var f = Path.GetFullPath(Path.Combine(folder, n.Replace('/', Path.DirectorySeparatorChar)));
                if (!f.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    return;
                for (var d = Path.GetDirectoryName(f); d.Length >= root.Length - 1; d = Path.GetDirectoryName(d))
                    dirs.Add(d);
                if (File.Exists(f))
                {
                    File.SetAttributes(f, FileAttributes.Normal);
                    File.Delete(f);
                }
            });
        foreach (var d in dirs.OrderByDescending(d => d.Length))
            Program.Try(() =>
            {
                if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any())
                    Directory.Delete(d);
            });
    }

    // ---------- Epic ----------
    static string Dir(Game g)
    {
        return Path.Combine(Program.DataDir, "installs", Regex.Replace(g.AppId, "[^A-Za-z0-9_-]", "_"));
    }

    static EpicPlan Kept(Game g)
    {
        try
        {
            var f = Path.Combine(Dir(g), "list");
            return File.Exists(f) ? EpicPlan.Read(File.ReadAllBytes(f)) : null;
        }
        catch
        {
            return null;
        }
    }

    static void Forget(Install j)
    {
        if (!j.Steam)
            Program.Try(() =>
            {
                if (Directory.Exists(Dir(j.Game)))
                    Directory.Delete(Dir(j.Game), true);
            });
    }

    internal static Func<Game, List<string>, byte[]> Ask = (g, bases) =>
    {
        if (g.Store == "Amazon")
        {
            string v;
            var u = AmazonAccount.Download(g, out v);
            bases.Add(u);
            bases.Add(v);
            return Web.Bytes(AmazonDownload.Join(u, "/manifest.proto"));
        }
        var by = EpicAccount.ManagedBy(g);
        if (by != "")
            throw new NotSupportedException("This game installs with " + by + ".");
        return EpicAccount.FileList(g.EpicNs, g.EpicItem, g.AppId, bases);
    }; // swappable for tests

    // Epic's list of the game's files, kept for the download. Background thread
    public static EpicPlan Prepare(Game g)
    {
        var had = Kept(g);
        var bases = new List<string>();
        byte[] b;
        var log = Path.Combine(Dir(g), "done.txt");
        var servers = Path.Combine(Dir(g), "servers");
        if (g.AppId.Equals("Fortnite", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Fortnite only installs with Epic's own launcher.");
        try
        {
            b = Ask(g, bases);
        }
        catch (Exception x)
        {
            if (x is NotSupportedException || had == null || !File.Exists(log) || !File.Exists(servers))
                throw;
            return had;
        } // offline: goes on with what it knew
        Directory.CreateDirectory(Dir(g));
        File.WriteAllLines(servers, bases.ToArray());
        if (had != null && File.Exists(log) && g.Store != "Amazon")
            return had; // halfway: this version is finished first
        var p = EpicPlan.Read(b);
        File.WriteAllBytes(Path.Combine(Dir(g), "list"), b);
        return p;
    }

    static void Pump()
    {
        lock (gate)
        {
            if (running || !All().Any(j => !j.Steam && j.Now == Install.State.Waiting))
                return;
            running = true;
        }
        new Thread(() =>
        {
            while (true)
            {
                List<Install> line;
                lock (gate)
                {
                    line = All().Where(x => !x.Steam && x.Now == Install.State.Waiting).ToList();
                    if (line.Count == 0)
                    {
                        running = false;
                        return;
                    }
                }
                var j = line.FirstOrDefault(x => !(x.Update || x.Move) || !Playing(x.Game));
                if (j == null)
                {
                    foreach (var x in line)
                        x.Note = "Waiting until you stop playing";
                    Thread.Sleep(15000);
                    continue;
                } // you're playing the one that's left
                lock (gate)
                {
                    if (j.Now != Install.State.Waiting)
                        continue;
                    j.Now = Install.State.Working;
                    j.Requeue = false;
                    j.Stop = j.Dropped;
                }
                if (j.Move)
                    Moving(j);
                else
                    Epic(j);
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    static bool Playing(Game g)
    {
        try
        {
            return (PlayTracker.Current != null && PlayTracker.Current.Key == g.Key)
                || (PlayTracker.Pending != null && PlayTracker.Pending.Key == g.Key)
                || FpsWatch.Processes(g, null).Count > 0;
        }
        catch
        {
            return false;
        }
    }

    static void Moving(Install j)
    {
        var over = new ManualResetEvent(false);
        long before = 0;
        var last = new Queue<long>();
        var watch = new Thread(() =>
        {
            int n = 0;
            while (!over.WaitOne(1000))
                Program.Try(() =>
                {
                    if (n++ % 30 == 0)
                        SetThreadExecutionState(1);
                    before = Interlocked.Read(ref j.Got);
                    last.Enqueue(before);
                    while (last.Count > 8)
                        last.Dequeue();
                    j.Speed = last.Count > 1 ? Math.Max(0, (before - last.Peek()) / (last.Count - 1)) : 0;
                    j.Percent = j.Total > 0 ? (int)Math.Min(99, before * 100 / j.Total) : -1;
                    Tell(j);
                });
        })
        {
            IsBackground = true,
        };
        try
        {
            j.Note = "Looking at the game";
            j.Percent = -1;
            Tell(j);
            if (Playing(j.Game))
                throw new Exception("Close the game first, then press Resume.");
            watch.Start();
            if (!GameMove.Run(j, () => j.Stop, s => j.Note = s))
            {
                j.Now = j.Requeue && !j.Dropped ? Install.State.Waiting : Install.State.Paused;
                if (j.Requeue)
                    j.Note = "Waiting its turn";
                return;
            }
            if (j.Game.Store == "Amazon")
                AmazonGames.Moved(j.Game, j.Folder);
            Program.Try(() => File.Delete(j.Mark));
            j.Percent = 100;
            j.Now = Install.State.Done;
            Log("moved: " + j.Game.Name + " to " + j.Folder);
        }
        catch (UnauthorizedAccessException)
        {
            j.Note = "Windows doesn't let Netbeast write to " + j.Folder + ". Pick another place.";
            j.Now = Install.State.Failed;
        }
        catch (Exception x)
        {
            j.Note = x.Message;
            j.Now = Install.State.Failed;
        }
        finally
        {
            over.Set();
            j.Speed = 0;
            if (j.Now == Install.State.Failed)
                Log("stopped moving: " + j.Game.Name + ": " + j.Note);
            if (!j.Dropped)
            {
                Save();
                Tell(j);
            }
        }
    }

    static void Epic(Install j)
    {
        Fetch d = null;
        bool amazon = j.Game.Store == "Amazon";
        string part = "";
        var g = j.Game;
        var over = new ManualResetEvent(false);
        var watch = new Thread(() =>
        {
            var last = new Queue<long>();
            int n = 0;
            while (!over.WaitOne(1000))
                Program.Try(() =>
                {
                    if (n++ % 30 == 0 && !Program.Linux)
                        SetThreadExecutionState(1); // the PC doesn't go to sleep halfway
                    var x = d;
                    if (x == null)
                        return;
                    long now = Interlocked.Read(ref x.Wire);
                    last.Enqueue(now);
                    while (last.Count > 8)
                        last.Dequeue();
                    j.Speed = x.Phase == "Downloading" && last.Count > 1 ? (now - last.Peek()) / (last.Count - 1) : 0;
                    j.Total = x.Total;
                    j.Got = x.Phase == "Checking the files" ? x.Checked : Interlocked.Read(ref x.Got);
                    j.Percent = j.Total > 0 ? (int)Math.Min(j.Phase100(x), j.Got * 100 / j.Total) : 0;
                    j.Note = part + (x.Held ?? (x.Offline ? "Waiting for the internet" : x.Phase));
                    if (x.Held != null)
                        j.Speed = 0;
                    Tell(j);
                });
        })
        {
            IsBackground = true,
        };
        try
        {
            j.Note = "Asking " + (amazon ? "Amazon" : "Epic") + " for the files";
            j.Percent = -1;
            Tell(j);
            watch.Start();
            if (j.Update && Playing(g))
                throw new Exception("Close the game first, then press Resume.");
            Func<Game, EpicPlan, bool> fetch = (what, plan) =>
            {
                Directory.CreateDirectory(j.Folder);
                var servers = File.ReadAllLines(Path.Combine(Dir(what), "servers")).ToList();
                var log = Path.Combine(Dir(what), "done.txt");
                if (amazon)
                    d = new AmazonDownload(
                        plan,
                        j.Folder,
                        log,
                        servers[0],
                        servers.Count > 1 ? servers[1] : "",
                        () =>
                        {
                            string v;
                            return AmazonAccount.Download(what, out v);
                        },
                        () => j.Stop
                    );
                else
                    d = new EpicDownload(plan, j.Folder, log, servers, j.Voices, () => j.Stop);
                if (d.Run())
                    return true;
                j.Now = j.Requeue && !j.Dropped ? Install.State.Waiting : Install.State.Paused;
                if (j.Requeue)
                    j.Note = "Waiting its turn";
                return false;
            };
            if (!j.AddonsOnly)
            {
                var p = Prepare(g);
                var was = EpicManifest.For(j.Folder);
                if (!fetch(g, p))
                    return;
                if (amazon)
                {
                    var v = File.ReadAllLines(Path.Combine(Dir(g), "servers"));
                    if (j.Update)
                        Program.Try(() =>
                        {
                            var now = new HashSet<string>(p.Files.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
                            Remove(j.Folder, AmazonGames.Names(g).Where(n => !now.Contains(n)));
                        }); // files the old version had
                    AmazonGames.Installed(g, j.Folder, v.Length > 1 ? v[1] : "", File.ReadAllBytes(Path.Combine(Dir(g), "list")));
                    Forget(j);
                    Log("done: " + g.Name);
                    if (!j.Update)
                        AmazonGames.Extras(g, j.Folder);
                    j.Percent = 100;
                    j.Now = Install.State.Done;
                    return;
                }
                Finish(j, p, was);
                if (Program.Linux)
                    LinuxGames.Keep(g, j.Folder, p.Version);
                Forget(j);
                Log("done: " + g.Name + " " + p.Version);
                if (!string.IsNullOrEmpty(p.PrereqPath))
                    Extras(j, p);
                if (j.Addons.Count > 0)
                {
                    j.AddonsOnly = j.Update = true;
                    Save();
                } // the game can't be given up anymore: from here on it's there
            }
            for (int n = 1, all = j.Addons.Count; j.Addons.Count > 0; n++)
            {
                var a = j.Addons[0];
                d = null;
                part = (all > 1 ? "Add-on " + n + " of " + all : "Add-on") + ": " + a.Name + "  \u00B7  ";
                j.Note = part + "Asking Epic for the files";
                j.Percent = -1;
                j.Total = 0;
                Tell(j);
                var ag = a.AsGame();
                EpicPlan p;
                try
                {
                    p = Prepare(ag);
                }
                catch (NotSupportedException x)
                {
                    Log("add-on " + a.Name + " for " + g.Name + ": " + x.Message);
                    Forget(new Install { Game = ag });
                    j.Addons.RemoveAt(0);
                    Save();
                    continue;
                } // nothing to download for this one: owning it is enough
                if (!fetch(ag, p))
                    return;
                Keep(j.Folder, a, p);
                Forget(new Install { Game = ag });
                Log("done: add-on " + a.Name + " for " + g.Name);
                j.Addons.RemoveAt(0);
                Save();
            }
            j.Percent = 100;
            j.Now = Install.State.Done;
        }
        catch (UnauthorizedAccessException)
        {
            j.Note = "Windows doesn't let Netbeast write to " + j.Folder + ". Pick another place.";
            j.Now = Install.State.Failed;
        }
        catch (Exception x)
        {
            j.Note = x.Message;
            j.Launcher = x is NotSupportedException;
            j.Now = Install.State.Failed;
        }
        finally
        {
            over.Set();
            j.Speed = 0;
            if (j.Now == Install.State.Failed)
                Log("stopped: " + g.Name + ": " + j.Note);
            if (!j.Dropped)
            {
                Save();
                Tell(j);
            }
        }
    }

    static int Phase100(this Install j, Fetch x)
    {
        return x.Phase == "Downloading" ? 99 : 100;
    }

    // Files the old version had and this one doesn't are removed, and Epic's own notes are left in the folder: that's how it's found from now on
    static void Finish(Install j, EpicPlan p, EpicManifest was)
    {
        var store = Path.Combine(j.Folder, ".egstore");
        Directory.CreateDirectory(store);
        if (was != null)
            Program.Try(() =>
            {
                var now = new HashSet<string>(p.Files.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
                Remove(j.Folder, EpicPlan.Read(File.ReadAllBytes(was.Path)).Files.Select(f => f.Name).Where(n => !now.Contains(n)));
            });
        var note = Directory
            .GetFiles(store, "*.mancpn")
            .FirstOrDefault(f => Json.Text(File.ReadAllText(f), "AppName").Equals(j.Game.AppId, StringComparison.OrdinalIgnoreCase));
        var stem = note != null ? Path.GetFileNameWithoutExtension(note) : Guid.NewGuid().ToString("N").ToUpperInvariant();
        var list = Path.Combine(store, stem + ".manifest");
        File.Copy(Path.Combine(Dir(j.Game), "list"), list, true);
        File.SetLastWriteTimeUtc(list, DateTime.UtcNow);
        Func<string, string> q = s => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        File.WriteAllText(
            Path.Combine(store, stem + ".mancpn"),
            "{\n\t\"FormatVersion\": 0,\n\t\"AppName\": "
                + q(j.Game.AppId)
                + ",\n\t\"CatalogItemId\": "
                + q(j.Game.EpicItem)
                + ",\n\t\"CatalogNamespace\": "
                + q(j.Game.EpicNs)
                + "\n}"
        );
    }

    // Add-ons keep their own list beside the game's (".addon"): that's how they're known, updated and uninstalled
    static void Keep(string folder, EpicAddon a, EpicPlan p)
    {
        var store = Path.Combine(folder, ".egstore");
        Directory.CreateDirectory(store);
        var f = Path.Combine(store, Regex.Replace(a.App, "[^A-Za-z0-9_-]", "_") + ".addon");
        if (File.Exists(f))
            Program.Try(() =>
            {
                var now = new HashSet<string>(p.Files.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
                var game = EpicManifest.For(folder);
                if (game != null)
                    foreach (var x in EpicPlan.Read(File.ReadAllBytes(game.Path)).Files)
                        now.Add(x.Name);
                Remove(folder, EpicPlan.Read(File.ReadAllBytes(f)).Files.Select(x => x.Name).Where(x => !now.Contains(x)));
            });
        File.Copy(Path.Combine(Dir(a.AsGame()), "list"), f, true);
        File.WriteAllText(f + ".txt", EpicAddon.Text(new List<EpicAddon> { a }));
    }

    public static List<EpicAddon> AddonsIn(string folder)
    {
        var o = new List<EpicAddon>();
        Program.Try(() =>
        {
            var store = Path.Combine(folder ?? "", ".egstore");
            if (Directory.Exists(store))
                foreach (var f in Directory.GetFiles(store, "*.addon.txt"))
                    o.AddRange(EpicAddon.Parse(File.ReadAllText(f)));
        });
        return o;
    }

    public static void GetAddons(Game g, List<EpicAddon> which)
    {
        Add(
            new Install
            {
                Game = g,
                Folder = g.Folder,
                Update = true,
                AddonsOnly = true,
                Addons = which,
            }
        );
    }

    // Windows parts some games need (like Visual C++): their own setup, once, and not in the middle of another game
    static void Extras(Install j, EpicPlan p)
    {
        if (Program.Linux)
            return;
        var exe = Path.GetFullPath(Path.Combine(j.Folder, p.PrereqPath.Replace('/', '\\')));
        var done = Path.Combine(Program.DataDir, "epic-extras.txt");
        var id = p.PrereqIds.Count > 0 ? string.Join(",", p.PrereqIds.ToArray()) : p.PrereqPath;
        if (!exe.StartsWith(Path.GetFullPath(j.Folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
            return;
        new Thread(
            () =>
                Program.Try(() =>
                {
                    if (File.Exists(done) && File.ReadAllLines(done).Contains(id))
                        return;
                    while (PlayTracker.Current != null)
                        Thread.Sleep(10000);
                    Log("extras for " + j.Game.Name + ": " + Path.GetFileName(exe));
                    using (
                        var x = Outside.Start(
                            new ProcessStartInfo(exe, p.PrereqArgs)
                            {
                                UseShellExecute = true,
                                WorkingDirectory = Path.GetDirectoryName(exe),
                            },
                            true
                        )
                    )
                        if (x != null && x.WaitForExit(600000) && (x.ExitCode == 0 || x.ExitCode == 1638 || x.ExitCode == 3010))
                            File.AppendAllText(done, id + Environment.NewLine);
                })
        )
        {
            IsBackground = true,
        }.Start();
    }

    // Can Netbeast itself look after this installed game? (Epic's launcher has no record of it)
    public static bool Ours(Game g)
    {
        return AmazonGames.Has(g) || EpicOurs(g);
    }

    public static bool EpicOurs(Game g)
    {
        return (!Program.Linux || LinuxGames.Has(g))
            && g.Store == "Epic"
            && !g.NotInstalled
            && string.IsNullOrEmpty(g.EpicFile)
            && !(g.Target ?? "").StartsWith("heroic://")
            && g.Folder != null
            && !string.IsNullOrEmpty(g.EpicNs)
            && !string.IsNullOrEmpty(g.EpicItem)
            && !g.AppId.Equals("Fortnite", StringComparison.OrdinalIgnoreCase);
    }

    // Brings it up to date, or repairs it: every file is compared with Epic's list, and only what's different is downloaded
    public static void Renew(Game g)
    {
        Add(
            new Install
            {
                Game = g,
                Folder = g.Folder,
                Update = true,
                Addons = g.Store == "Epic" ? AddonsIn(g.Folder) : new List<EpicAddon>(),
            }
        );
    }

    public static bool Uninstall(Game g)
    {
        if (Program.Linux && g.Store == "GOG")
            return LinuxGames.Uninstall(g);
        if (g.Store == "Amazon")
        {
            Remove(g.Folder, AmazonGames.Names(g));
            AmazonGames.Gone(g);
            Log("removed: " + g.Name);
            return true;
        }
        var m = EpicManifest.For(g.Folder);
        if (m == null)
            return false;
        var names = EpicPlan.Read(File.ReadAllBytes(m.Path)).Files.Select(f => f.Name).ToList();
        if (names.Count == 0)
            return false;
        foreach (var a in Directory.GetFiles(Path.Combine(g.Folder, ".egstore"), "*.addon"))
            Program.Try(() => names.AddRange(EpicPlan.Read(File.ReadAllBytes(a)).Files.Select(f => f.Name)));
        var store = Path.Combine(g.Folder, ".egstore");
        Remove(
            g.Folder,
            names.Concat(
                Directory.GetFiles(store, "*", SearchOption.AllDirectories).Select(f => f.Substring(g.Folder.TrimEnd('\\', '/').Length + 1))
            )
        );
        if (Program.Linux)
            LinuxGames.Gone(g);
        Log("removed: " + g.Name);
        return true;
    }

    // ---------- Steam ----------
    static void Start(Install j)
    {
        j.Now = Install.State.Working;
        new Thread(() =>
        {
            try
            {
                Steam(j);
            }
            catch (Exception x)
            {
                j.Note = x.Message;
                j.Now = Install.State.Failed;
            }
            if (j.Now == Install.State.Failed)
                Log("stopped: " + j.Game.Name + ": " + j.Note);
            if (j.Dropped)
            {
                if (j.Now == Install.State.Working)
                    j.Now = Install.State.Paused;
                return;
            }
            Save();
            Tell(j);
        })
        {
            IsBackground = true,
        }.Start();
    }

    internal static string Read(string f)
    {
        try
        {
            using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(s))
                return r.ReadToEnd();
        }
        catch
        {
            return "";
        }
    }

    // Steam's note about a game it has to fetch: it picks it up when it opens, just like after "Install" in its own window
    internal static string Note(string id, string name, string dir)
    {
        Func<string, string> q = s => "\"" + s.Replace("\\", "").Replace("\"", "'") + "\"";
        return "\"AppState\"\n{\n\t\"appid\"\t\t"
            + q(id)
            + "\n\t\"Universe\"\t\t\"1\"\n\t\"name\"\t\t"
            + q(name)
            + "\n\t\"StateFlags\"\t\t\"1026\"\n\t\"installdir\"\t\t"
            + q(dir)
            + "\n\t\"LastUpdated\"\t\t\"0\"\n\t\"SizeOnDisk\"\t\t\"0\"\n\t\"buildid\"\t\t\"0\"\n\t\"BytesToDownload\"\t\t\"0\"\n\t\"BytesDownloaded\"\t\t\"0\"\n\t\"AutoUpdateBehavior\"\t\t\"0\"\n}\n";
    }

    internal static bool SteamPlaying()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                return k != null && Convert.ToInt32(k.GetValue("RunningAppID", 0)) != 0;
        }
        catch
        {
            return false;
        }
    }

    internal static bool CloseSteam()
    {
        Outside.Start(new ProcessStartInfo(StoreIcons.LauncherExe("Steam"), "-shutdown") { UseShellExecute = true });
        for (int i = 0; i < 90 && LauncherCloser.IsOpen("Steam"); i++)
            Thread.Sleep(1000);
        if (LauncherCloser.IsOpen("Steam"))
            return false;
        Thread.Sleep(1500);
        return true;
    }

    public static bool SteamBusy(Install j)
    {
        return j.Steam && SteamPlaying();
    }

    // Takes back a game Steam was still fetching: its note and what was downloaded. A game that's fully here is never touched
    static void Undo(Install j)
    {
        var lib = FindLib(j.Game.AppId);
        if (lib == null)
            return;
        var note = Path.Combine(lib, "steamapps", "appmanifest_" + j.Game.AppId + ".acf");
        Func<bool> here = () =>
        {
            var t = Read(note);
            return t == "" || ((int)GameUpdate.Number(t, "StateFlags") & 4) != 0 || GameUpdate.Number(t, "SizeOnDisk") > 0;
        };
        if (here())
            return;
        if (SteamPlaying())
            throw new Exception("Close the Steam game you're playing first: Steam has to restart to cancel this.");
        bool open = LauncherCloser.IsOpen("Steam");
        if (open && !CloseSteam())
            throw new Exception("Steam didn't close, so this couldn't be cancelled. Close Steam yourself, then cancel again.");
        try
        {
            if (!here())
                Clear(lib, j.Game.AppId, note);
        }
        finally
        {
            if (open)
            {
                LauncherCloser.OpenHidden("Steam");
                LauncherCloser.KeepSteamDown();
            }
        }
    }

    internal static void Clear(string lib, string id, string note)
    {
        if (!Regex.IsMatch(id, "^[0-9]+$"))
            return;
        var apps = Path.Combine(lib, "steamapps");
        var dir = GameUpdate.Text(Read(note), "installdir");
        File.Delete(note);
        var down = Path.Combine(apps, "downloading");
        Program.Try(() =>
        {
            var d = Path.Combine(down, id);
            if (Directory.Exists(d))
                Directory.Delete(d, true);
        });
        if (Directory.Exists(down))
            foreach (var f in Directory.GetFiles(down, "state_" + id + "_*"))
                Program.Try(() => File.Delete(f));
        if (dir != "" && dir.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && dir.Trim('.', ' ') != "")
            Program.Try(() =>
            {
                var d = Path.Combine(apps, "common", dir);
                if (Directory.Exists(d) && !Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any())
                    Directory.Delete(d, true);
            }); // only if there's nothing in it
    }

    // The library folder a game was put in, from Steam's notes
    static string FindLib(string id)
    {
        return GameUpdate.SteamLibs().FirstOrDefault(l => File.Exists(Path.Combine(l, "steamapps", "appmanifest_" + id + ".acf")));
    }

    static void Steam(Install j)
    {
        var g = j.Game;
        string dir;
        long size;
        j.Note = "Getting Steam ready";
        j.Percent = -1;
        Tell(j);
        var lib = FindLib(g.AppId);
        bool wrote = false;
        if (lib == null)
        {
            if (j.Folder == "" || !Directory.Exists(j.Folder))
                throw new Exception("Steam's folder on that drive is missing.");
            lib = j.Folder;
            if (!SteamInfo.Install(Path.Combine(Library.SteamRoot, "appcache", "appinfo.vdf"), g.AppId, out dir, out size))
            {
                j.Launcher = true;
                throw new Exception("Steam hasn't told this PC enough about this game yet. Install it once from Steam's own window.");
            }
            if (SteamPlaying())
                throw new Exception("Close the Steam game you're playing first: Steam has to restart.");
            if (LauncherCloser.IsOpen("Steam"))
            {
                j.Note = "Restarting Steam out of sight";
                Tell(j);
                if (!CloseSteam())
                    throw new Exception("Steam didn't close. Close it yourself, then press Resume.");
                if (j.Stop)
                {
                    UpdateNow.SteamReady();
                    LauncherCloser.KeepSteamDown();
                    return;
                }
            }
            var apps = Path.Combine(lib, "steamapps");
            Directory.CreateDirectory(Path.Combine(apps, "common"));
            File.WriteAllText(Path.Combine(apps, "appmanifest_" + g.AppId + ".acf"), Note(g.AppId, g.Name, dir), new UTF8Encoding(false));
            wrote = true;
        }
        var note = Path.Combine(lib, "steamapps", "appmanifest_" + g.AppId + ".acf");
        bool asked = false,
            moved = false;
        int quiet = 0,
            gone = 0;
        long had = 0;
        var last = new Queue<long>();
        j.Folder = lib;
        Save();
        if (!j.Passive && !UpdateNow.SteamReady())
            throw new Exception("Open Steam and sign in, then press Resume.");
        if (!j.Passive)
            LauncherCloser.KeepSteamDown();
        while (!j.Stop)
        {
            var t = Read(note);
            if (t == "")
            {
                if (++gone > 5)
                {
                    if (j.Passive)
                    {
                        lock (gate)
                            All().Remove(j);
                        j.Now = Install.State.Done;
                        return;
                    }
                    j.Launcher = true;
                    throw new Exception(
                        moved ? "Steam stopped installing it." : "Steam didn't accept it. Install it from Steam's own window instead."
                    );
                }
                Thread.Sleep(1000);
                continue;
            }
            gone = 0;
            int flags = (int)GameUpdate.Number(t, "StateFlags");
            long total = GameUpdate.Number(t, "BytesToDownload"),
                got = Math.Min(total, GameUpdate.Number(t, "BytesDownloaded"));
            if (flags == 4)
            {
                j.Percent = 100;
                j.Now = Install.State.Done;
                Log("done: " + g.Name);
                return;
            }
            var w = GameUpdate.SteamState(g, t, false);
            bool open = LauncherCloser.IsOpen("Steam"),
                on = open && w != null && w.What == LaunchWait.Kind.Updating && total > 0;
            if (on)
                moved = true;
            if (got != had)
            {
                had = got;
                quiet = 0;
            }
            else
                quiet++;
            last.Enqueue(got);
            while (last.Count > 10)
                last.Dequeue();
            j.Got = got;
            j.Total = total;
            j.Speed = on && quiet < 15 && got < total ? Math.Max(0, (got - last.Peek()) / Math.Max(1, (last.Count - 1) * 2)) : 0;
            j.Percent = w != null && moved ? w.Percent : -1;
            j.Note =
                !open ? "Steam is closed. It goes on when Steam is open"
                : !moved ? "Waiting for Steam to start the download"
                : total > 0 && got >= total ? "Steam is putting the files in place"
                : quiet > 30 ? "Steam has paused it"
                : "Steam is downloading";
            Tell(j);
            if (!j.Passive && !moved && open && !asked && quiet >= 15)
            {
                asked = true;
                quiet = 0;
                Program.Open("steam://validate/" + g.AppId);
                LauncherCloser.KeepSteamDown();
            } // a nudge: "check this game's files" makes it start
            if (!j.Passive && !moved && open && asked && quiet > 60)
            {
                if (wrote && Read(note).Contains("\"buildid\"\t\t\"0\""))
                    Program.Try(() =>
                    {
                        if (GameUpdate.Number(Read(note), "SizeOnDisk") == 0)
                            File.Delete(note);
                    });
                j.Launcher = true;
                throw new Exception("Steam didn't start the download. Install it from Steam's own window instead.");
            }
            Thread.Sleep(2000);
        }
    }

    public static void Forget(Game g)
    {
        var j = For(g);
        if (j == null)
            return;
        lock (gate)
            All().Remove(j);
        Save();
        j.Dropped = true;
        j.Now = Install.State.Done;
        Tell(j);
    } // on to Steam's own window: nothing to take back

    // Found by the library: Steam is fetching a game for the first time (also when you started it in Steam itself)
    public static void Seen(Game g)
    {
        lock (gate)
            if (For(g) != null)
                return;
        Add(
            new Install
            {
                Game = g.Bare(),
                Folder = "",
                Passive = true,
            }
        );
    }
}

// The launchers that only install games from their own window (EA, Ubisoft; Epic and Steam when nothing else works): you press Install there, and once it's downloading the window goes out of the way.
static class InstallWatch
{
    [DllImport("kernel32.dll")]
    static extern IntPtr OpenProcess(uint a, bool b, int id);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);

    [DllImport("kernel32.dll")]
    static extern bool GetProcessIoCounters(IntPtr h, out IO c);

    [StructLayout(LayoutKind.Sequential)]
    struct IO
    {
        public ulong a,
            b,
            c,
            d,
            Write,
            f;
    }

    static readonly HashSet<string> on = new HashSet<string>();
    public static event Action<Game, string> Said; // a line for the status bar; null: the library should be read again

    public static bool On(string store)
    {
        lock (on)
            return on.Any(k => k.StartsWith(store + ":"));
    }

    static string[] Procs(string store)
    {
        return store == "Battle.net" ? new[] { "Battle.net", "Agent" }
            : store == "GOG" ? new[] { "GalaxyClient" }
            : store == "Rockstar" ? new[] { "RockstarService" }
            : store == "EA" ? new[] { "EABackgroundService", "EADesktop" }
            : store == "Ubisoft" ? new[] { "upc", "UbisoftConnect", "UplayService" }
            : store == "Epic" ? new[] { "EpicGamesLauncher" }
            : new[] { "steam" };
    }

    // What its programs have written so far. -1: Windows doesn't say
    internal static long Written(string store)
    {
        long sum = -1;
        foreach (var n in Procs(store))
        foreach (var p in Process.GetProcessesByName(n))
        {
            var h = OpenProcess(0x1000, false, p.Id);
            IO c;
            if (h != IntPtr.Zero)
            {
                if (GetProcessIoCounters(h, out c))
                    sum = Math.Max(0, sum) + (long)c.Write;
                CloseHandle(h);
            }
            p.Dispose();
        }
        return sum;
    }

    static long Free()
    {
        long f = 0;
        foreach (var d in Storage.Drives())
            Program.Try(() => f += d.AvailableFreeSpace);
        return f;
    }

    // Has the launcher written down that it's installing this game? Null: this one doesn't write it down
    static bool? Noted(Game g)
    {
        try
        {
            if (g.Store == "Ubisoft")
            {
                var id = Regex.Match(g.Target ?? "", @"(\d+)").Value;
                if (id == "")
                    return null;
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\" + id))
                    return k != null;
            }
            if (g.Store == "Steam")
                return GameUpdate.SteamLibs().Any(l => File.Exists(Path.Combine(l, "steamapps", "appmanifest_" + g.AppId + ".acf")));
            if (g.Store == "Epic")
            {
                var d = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    @"Epic\EpicGamesLauncher\Data\Manifests"
                );
                return Directory.Exists(d)
                    && Directory
                        .GetFiles(d, "*.item")
                        .Any(f => File.ReadAllText(f).IndexOf("\"" + g.AppId + "\"", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }
        catch { }
        return null;
    }

    // Is it downloading? Steady writing: 6 of the last 8 seconds, and more than a launcher updating itself would need when it can't be told apart
    internal static bool Steady(List<long> written, bool? noted)
    {
        int n = written.Count;
        if (n < 9 || noted == false)
            return false;
        int busy = 0;
        for (int i = n - 8; i < n; i++)
            if (written[i] - written[i - 1] > 700000)
                busy++;
        return busy >= 6 && written[n - 1] - written[0] > (noted == true ? 15000000L : 400000000L);
    }

    public static void Begin(Game g)
    {
        if (Program.Linux)
            return;
        lock (on)
            if (!on.Add(g.Key))
                return;
        new Thread(() =>
        {
            try
            {
                Watch(g);
            }
            catch { }
            finally
            {
                lock (on)
                    on.Remove(g.Key);
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    static void Watch(Game g)
    {
        var list = new List<long>();
        long free = Free();
        bool down = false;
        int still = 0;
        var until = DateTime.UtcNow.AddMinutes(20);
        var name = GameUpdate.Launcher(g);
        while (DateTime.UtcNow < until)
        {
            Thread.Sleep(1000);
            long w = Written(g.Store);
            list.Add(w >= 0 ? w : Math.Max(0, free - Free()));
            if (list.Count > 4000)
                list.RemoveRange(1, 1000);
            if (!down)
            {
                if (list.Count % 3 != 0 || !Steady(list, Noted(g)))
                    continue;
                down = true;
                until = DateTime.UtcNow.AddHours(12);
                LauncherCloser.PutAway(g.Store);
                Installs.Log(g.Store + " is downloading " + g.Name + ": minimized");
                Say(g, name + " is downloading " + g.Name + ". Netbeast minimized its window.");
                continue;
            }
            int n = list.Count;
            still = n > 1 && list[n - 1] - list[n - 2] > 300000 ? 0 : still + 1;
            if (still == 45 || (still > 0 && still % 600 == 0))
                Say(g, null); // quiet for a while: probably finished. The library checks for itself
            if (still > 3600 || (still > 60 && !LauncherCloser.IsOpen(g.Store)))
                return;
        }
    }

    static void Say(Game g, string s)
    {
        var c = Said;
        if (c != null)
            Program.Try(() => c(g, s));
    }
}
