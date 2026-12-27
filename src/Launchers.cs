// Netbeast - closing a game's launcher shortly after the game exits
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

static class LauncherCloser
{
    static readonly List<string> watching = new List<string>();
    static readonly HashSet<string> watched = new HashSet<string>(); // one watch per launcher and game, however often it's started

    // False: this game is watched for this launcher already. (Two watches of one game each took the other for another game using
    // the launcher, and both left it open)
    internal static bool Claim(string store, string game)
    {
        lock (watching)
            return watched.Add(store + "|" + game);
    }

    internal static void Release(string store, string game)
    {
        lock (watching)
            watched.Remove(store + "|" + game);
    }

    static readonly HashSet<string> stopped = new HashSet<string>(); // games whose start you stopped: their launcher isn't waited on

    // You stopped a game before it opened: its launcher isn't kept for it any longer (it was, for a quarter of an hour)
    public static void NeverMind(Game g)
    {
        if (g == null || Program.Linux)
            return;
        lock (watching)
            stopped.Add(g.Key);
        LauncherCheck.Done(g.Store);
    }

    internal static bool Stopped(string game, bool forget)
    {
        lock (watching)
            return forget ? stopped.Remove(game) : stopped.Contains(game);
    }

    static readonly string[] skip = { "setup", "crash", "redist", "unins", "prereq", "helper", "report", "anticheat" };

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr h, int cmd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);

    const int SW_MINIMIZE = 6;

    // the process(es) that own a launcher's window
    static string[] WindowProcs(string store)
    {
        switch (store)
        {
            case "Steam":
                return new[] { "steam" };
            case "Epic":
                return new[] { "EpicGamesLauncher" };
            case "Ubisoft":
                return new[] { "UbisoftConnect", "upc" };
            case "EA":
                return new[] { "EADesktop", "EALauncher" };
            case "Battle.net":
                return new[] { "Battle.net" };
            case "Rockstar":
                return new[] { "Launcher" };
            case "GOG":
                return new[] { "GalaxyClient" };
            default:
                return new string[0];
        }
    }

    // "Show Steam": brings the launcher's window up, to see what it's doing. Steam: its downloads page.
    static DateTime leaveAlone; // asked for, so don't minimize it again

    // It has something to ask (where to install a game): its window stays up
    public static void LetItShow(int minutes)
    {
        leaveAlone = DateTime.UtcNow.AddMinutes(minutes);
    }

    // Down to the taskbar, once: if you bring it back, it stays
    public static void PutAway(string store)
    {
        leaveAlone = DateTime.MinValue;
        if (store == "Steam")
        {
            KeepSteamDown();
            return;
        }
        foreach (var n in WindowProcs(store))
        foreach (var p in Process.GetProcessesByName(n))
        {
            Program.Try(() =>
            {
                var h = p.MainWindowHandle;
                if (h != IntPtr.Zero && IsWindowVisible(h) && !IsIconic(h))
                    ShowWindow(h, 7);
            });
            p.Dispose();
        }
    }

    public static bool CanShow(Game g)
    {
        return !Program.Linux && GameUpdate.Launcher(g) != null && WindowProcs(g.Store).Length > 0;
    }

    public static void ShowIt(Game g)
    {
        ShowIt(g, g.Store);
    }

    public static void ShowIt(Game g, string store)
    {
        leaveAlone = DateTime.UtcNow.AddMinutes(1);
        if (store == "Steam")
        {
            Program.Try(() => Program.Open("steam://open/downloads"));
            return;
        }
        foreach (var n in WindowProcs(store))
        foreach (var p in Process.GetProcessesByName(n))
        {
            var h = IntPtr.Zero;
            Program.Try(() =>
            {
                if (g.Store != "Rockstar" || p.MainModule.FileName.IndexOf("Rockstar", StringComparison.OrdinalIgnoreCase) >= 0)
                    h = p.MainWindowHandle;
            });
            if (h != IntPtr.Zero)
            {
                ShowWindow(h, 9);
                SetForegroundWindow(h);
                return;
            }
        }
        if (store == "Ubisoft")
        {
            Program.Try(() =>
            {
                var exe = StoreIcons.LauncherExe(store);
                if (!string.IsNullOrEmpty(exe))
                    Outside.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
            });
            return;
        } // only its tray icon is showing
        if (store == "Epic")
            Program.Try(() => Program.Open("com.epicgames.launcher://apps")); // only its tray icon is showing
    }

    // Steam has a question for you (a license to agree to, which way to start a game): its window comes to the front. open: Steam's own window if no question is showing
    delegate bool EnumProc(IntPtr h, IntPtr p);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool EnumWindows(EnumProc f, IntPtr p);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);

    internal static List<KeyValuePair<IntPtr, string>> SteamWindows()
    {
        var ids = new HashSet<int>();
        var all = new List<KeyValuePair<IntPtr, string>>();
        foreach (var n in new[] { "steam", "steamwebhelper" })
        foreach (var p in Process.GetProcessesByName(n))
        {
            ids.Add(p.Id);
            p.Dispose();
        }
        EnumWindows(
            (h, x) =>
            {
                int pid;
                GetWindowThreadProcessId(h, out pid);
                if (ids.Contains(pid) && IsWindowVisible(h))
                {
                    var t = new System.Text.StringBuilder(200);
                    GetWindowText(h, t, 200);
                    all.Add(new KeyValuePair<IntPtr, string>(h, t.ToString().Trim()));
                }
                return true;
            },
            IntPtr.Zero
        );
        return all;
    }

    // Steam opens its window for some requests: it goes straight down to the taskbar again, for the first seconds. "Show Steam" ends that
    public static void KeepSteamDown()
    {
        if (Program.Linux)
            return;
        leaveAlone = DateTime.MinValue;
        new Thread(
            () =>
                Program.Try(() =>
                {
                    for (int i = 0; i < 60 && DateTime.UtcNow >= leaveAlone; i++)
                    {
                        foreach (var w in SteamWindows())
                            if ((w.Value == "Steam" || w.Value.StartsWith("Validating")) && !IsIconic(w.Key))
                                ShowWindow(w.Key, 7); // minimized, without taking the keyboard
                        Thread.Sleep(200);
                    }
                })
        )
        {
            IsBackground = true,
        }.Start();
    }

    public static void RaiseSteam()
    {
        RaiseSteam(false);
    }

    public static void RaiseSteam(bool open)
    {
        if (Program.Linux)
            return;
        leaveAlone = DateTime.UtcNow.AddMinutes(1);
        var found = IntPtr.Zero;
        foreach (var w in SteamWindows())
            if (w.Value != "" && w.Value != "Steam" && !w.Value.StartsWith("Friends List") && w.Value != "Special Offers")
            {
                found = w.Key;
                break;
            }
        if (found != IntPtr.Zero)
        {
            ShowWindow(found, IsIconic(found) ? 9 : 5);
            SetForegroundWindow(found);
        }
        else if (open)
            Program.Try(() => Program.Open("steam://open/main"));
    }

    // ---------- opening a launcher out of sight, so it can update its games ----------
    static string[] Procs(string store)
    {
        return store == "Amazon" ? new[] { "Amazon Games UI", "Amazon Games" } : WindowProcs(store);
    }

    static bool Mine(Process p, string store)
    {
        if (store != "Rockstar")
            return true;
        try
        {
            return p.MainModule.FileName.IndexOf("Rockstar", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsOpen(string store)
    {
        if (Program.Linux)
            return false;
        bool on = false;
        foreach (var n in Procs(store))
        foreach (var p in Process.GetProcessesByName(n))
        {
            if (!on && Mine(p, store))
                on = true;
            p.Dispose();
        }
        return on;
    }

    // Background thread. True when it's open (now, or already). Steam, Epic and EA have an option for starting in the tray; the rest are minimized as their window appears.
    public static bool OpenHidden(string store)
    {
        LauncherCheck.Use(store, store == "Steam" ? 3 : 5);
        if (IsOpen(store))
            return true; // (the others need a while to look for updates)
        var exe = StoreIcons.LauncherExe(store);
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            return false;
        var args =
            store == "Steam" || store == "Epic" ? "-silent"
            : store == "EA" ? "--silent"
            : "";
        Outside.Start(
            new ProcessStartInfo(exe, args)
            {
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Minimized,
                WorkingDirectory = Path.GetDirectoryName(exe),
            }
        );
        if (store != "Steam")
            new Thread(
                () =>
                    Program.Try(() =>
                    {
                        for (int i = 0; i < 40; i++)
                        { // ~40 s: they often show a sign-in or "updating" window first
                            Thread.Sleep(1000);
                            if (DateTime.UtcNow < leaveAlone)
                                return;
                            foreach (var n in Procs(store))
                            foreach (var p in Process.GetProcessesByName(n))
                            {
                                Program.Try(() =>
                                {
                                    if (Mine(p, store))
                                    {
                                        var h = p.MainWindowHandle;
                                        if (h != IntPtr.Zero && IsWindowVisible(h) && !IsIconic(h))
                                            ShowWindow(h, SW_MINIMIZE);
                                    }
                                });
                                p.Dispose();
                            }
                        }
                    })
            )
            {
                IsBackground = true,
            }.Start();
        return true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    // Keep a game's launcher out of the way: minimize its window to the taskbar when the game starts.
    // The launcher can take a few seconds to show (and may re-show during sign-in/updates), so nudge it for a short while.
    public static void Minimize(Game g)
    {
        if (Program.Linux || !Settings.MinimizeLaunchers)
            return;
        var names = WindowProcs(g.Store);
        if (names.Length == 0)
            return;
        bool rockstar = g.Store == "Rockstar";
        new Thread(
            () =>
                Program.Try(() =>
                {
                    for (int i = 0; i < 10; i++)
                    { // ~15 s of gentle nudging
                        Thread.Sleep(1500);
                        if (DateTime.UtcNow < leaveAlone)
                            return;
                        foreach (var n in names)
                        foreach (var p in Process.GetProcessesByName(n))
                            Program.Try(() =>
                            {
                                if (
                                    rockstar
                                    && (
                                        p.MainModule == null
                                        || p.MainModule.FileName.IndexOf("Rockstar", StringComparison.OrdinalIgnoreCase) < 0
                                    )
                                )
                                    return;
                                var h = p.MainWindowHandle;
                                if (h != IntPtr.Zero && IsWindowVisible(h) && !IsIconic(h))
                                    ShowWindow(h, SW_MINIMIZE);
                            });
                    }
                })
        )
        {
            IsBackground = true,
        }.Start();
    }

    // ---------- Ubisoft's games on Steam and Epic: they only open once Ubisoft Connect is running ----------
    static readonly string ubisoftFile = Path.Combine(Program.DataDir, "ubisoft-games.txt"); // the ones found, one key per line: known straight away next time, and after Steam's log has moved on
    static readonly Dictionary<string, bool> viaUbisoft = Known();

    static Dictionary<string, bool> Known()
    {
        var d = new Dictionary<string, bool>();
        Program.Try(() =>
        {
            if (File.Exists(ubisoftFile))
                foreach (var k in File.ReadAllLines(ubisoftFile))
                    if (k.Trim() != "")
                        d[k.Trim()] = true;
        });
        return d;
    }

    // Background thread, after each scan. True when the list changed
    public static bool FindUbisoft(List<Game> games)
    {
        if (Program.Linux)
            return false;
        string before,
            now;
        lock (viaUbisoft)
            before = string.Join("\n", viaUbisoft.Where(k => k.Value).Select(k => k.Key).OrderBy(k => k).ToArray());
        foreach (var g in games)
            if (!g.NotInstalled)
                NeedsUbisoft(g);
        lock (viaUbisoft)
            now = string.Join("\n", viaUbisoft.Where(k => k.Value).Select(k => k.Key).OrderBy(k => k).ToArray());
        if (now == before)
            return false;
        Program.Try(() => File.WriteAllText(ubisoftFile, now + "\n"));
        return true;
    }

    public static bool ViaUbisoft(Game g)
    { // known without looking: for the window thread
        bool yes;
        lock (viaUbisoft)
            return g != null && viaUbisoft.TryGetValue(g.Key, out yes) && yes;
    }

    // Ubisoft's own files beside the game, or Steam's log showing it opened Ubisoft Connect for this game before
    internal static bool NeedsUbisoft(Game g)
    {
        if (g == null || (g.Store != "Steam" && g.Store != "Epic"))
            return false;
        bool yes;
        lock (viaUbisoft)
            if (viaUbisoft.TryGetValue(g.Key, out yes))
                return yes;
        yes = false;
        Program.Try(() =>
        {
            if (g.Folder != null && Directory.Exists(g.Folder))
                yes = Directory.EnumerateFiles(g.Folder, "u*", SearchOption.AllDirectories).Any(f => UbisoftFile(Path.GetFileName(f)));
        });
        if (!yes && g.Store == "Steam")
            yes = SteamLog.OpenedUbisoft(g.AppId);
        lock (viaUbisoft)
            viaUbisoft[g.Key] = yes;
        return yes;
    }

    internal static bool UbisoftFile(string name)
    {
        var n = name.ToLowerInvariant();
        return ((n.StartsWith("uplay_r") || n.StartsWith("upc_r")) && n.EndsWith(".dll"))
            || n == "uplayinstaller.exe"
            || n == "ubisoftconnectinstaller.exe"
            || n == "ubisoftgamelauncherinstaller.exe";
    }

    // Opens Ubisoft Connect out of sight and waits until it's up, before its game is started: a game that starts together with it can crash.
    // Background thread. False: you changed your mind meanwhile
    public static bool UbisoftFirst(Game g, Func<bool> still)
    {
        if (Program.Linux || !ViaUbisoft(g))
            return true;
        try
        {
            WatchUbisoft(g);
            if (IsOpen("Ubisoft") || !OpenHidden("Ubisoft"))
                return still();
            int seen = 0;
            for (int i = 0; i < 50; i++)
            { // up to 25 seconds
                Thread.Sleep(500);
                if (!still())
                    return false;
                if (!IsOpen("Ubisoft"))
                {
                    seen = 0;
                    continue;
                }
                seen++;
                if (seen >= 20 || (seen >= 8 && Running("UplayWebCore")))
                    break;
            }
        }
        catch { }
        return still();
    }

    // Closed after the game, like Steam (when that's turned on)
    public static void WatchUbisoft(Game g)
    {
        if (!Program.Linux && ViaUbisoft(g))
            Watch(g, "Ubisoft");
    }

    public static void Watch(Game g)
    {
        Watch(g, g.Store);
    }

    static void Watch(Game g, string store)
    {
        if (Program.Linux || g.Store == "GOG" || g.Store == "Added" || g.Store == "Emulators" || g.Store == "Amazon" || g.Store == "Xbox")
            return; // Windows only
        if (g.Target != null && g.Target.StartsWith("heroic://"))
            return; // Heroic isn't one of the launchers Netbeast closes
        LauncherCheck.Use(store, 1);
        Stopped(g.Key, true); // started (again): what was stopped before doesn't count
        if (!Claim(store, g.Key))
            return;
        var dir = g.Folder;
        var t = new Thread(
            () =>
                Program.Try(() =>
                {
                    try
                    {
                        if (dir == null || !Directory.Exists(dir))
                            return;
                        var names = new DirectoryInfo(dir)
                            .EnumerateFiles("*.exe", SearchOption.AllDirectories)
                            .Select(f => Path.GetFileNameWithoutExtension(f.Name))
                            .Where(n => !skip.Any(x => n.ToLowerInvariant().Contains(x)))
                            .Distinct()
                            .ToArray();
                        if (names.Length == 0)
                            return;
                        Func<bool> running = () => names.Any(n => Process.GetProcessesByName(n).Length > 0);
                        lock (watching)
                            watching.Add(store);
                        try
                        {
                            // wait up to 15 minutes for the game to start (updates, sign-ins)
                            for (int i = 0; !running(); i++)
                            {
                                if (PlayTracker.Wait != null && PlayTracker.Wait.Game == g && PlayTracker.Wait.Busy)
                                    i = 0;
                                if (i > 180)
                                    return;
                                if (Stopped(g.Key, false))
                                {
                                    Log(store + " after " + g.Name + ": you stopped it before it opened");
                                    return;
                                }
                                Thread.Sleep(5000);
                            }
                            // then wait until it has been closed for half a minute (some games close and start again; saves are uploaded)
                            for (int gone = 0; gone < 10; gone++)
                            {
                                Thread.Sleep(3000);
                                if (running())
                                    gone = -1;
                            }
                            // Steam goes on updating other games after you stop playing: it's closed when that's done, not halfway
                            if (store == "Steam" && Settings.AutoClose)
                                for (
                                    int i = 0;
                                    i < 1080 && (running() || GameUpdate.SteamWorking() || SteamDock.InUse || SteamStorePage.InUse);
                                    i++
                                )
                                    Thread.Sleep(10000); // (nor in the middle of a chat)
                            bool others;
                            lock (watching)
                                others = watching.Count(x => x == store) > 1;
                            if (Settings.AutoClose && !others)
                            {
                                int n = Close(store);
                                Thread.Sleep(8000);
                                Log(
                                    store
                                        + " after "
                                        + g.Name
                                        + ": "
                                        + (
                                            n == 0 ? "nothing to close"
                                            : IsOpen(store) ? "asked to close, still open"
                                            : "closed"
                                        )
                                );
                            }
                            else
                                Log(
                                    store
                                        + " after "
                                        + g.Name
                                        + ": left open ("
                                        + (others ? "another game is using it" : "turned off in Settings")
                                        + ")"
                                );
                        }
                        finally
                        {
                            lock (watching)
                                watching.Remove(store);
                        }
                    }
                    finally
                    {
                        Release(store, g.Key);
                    }
                })
        )
        {
            IsBackground = true,
        };
        t.Start();
    }

    internal static void Log(string s)
    {
        Program.Log("launchers.log", DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + s);
    }

    internal static int Close(string store)
    {
        int closed = 0;
        if (store == "Steam")
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
            {
                if (k == null || Convert.ToInt32(k.GetValue("RunningAppID", 0)) != 0)
                    return 0; // another Steam game is running
                if (Process.GetProcessesByName("steam").Length == 0)
                    return 0;
                var exe = k.GetValue("SteamExe") as string;
                if (exe != null)
                {
                    Program.Try(() => Outside.Start(new ProcessStartInfo(exe.Replace('/', '\\'), "-shutdown")));
                    closed = 1;
                }
            }
        }
        else if (store == "Epic")
        {
            foreach (var p in Process.GetProcessesByName("EpicGamesLauncher"))
            {
                Program.Try(p.Kill);
                closed++;
            }
        }
        else if (store == "Ubisoft" || store == "EA" || store == "Battle.net")
        {
            var names =
                store == "Ubisoft" ? new[] { "upc", "UbisoftConnect", "UplayWebCore" }
                : store == "EA" ? new[] { "EADesktop", "EABackgroundService", "EALauncher" }
                : new[] { "Battle.net", "Agent", "Blizzard Battle.net" };
            foreach (var n in names)
            foreach (var p in Process.GetProcessesByName(n))
            {
                Program.Try(p.Kill);
                closed++;
            }
        }
        else if (store == "Rockstar")
        {
            foreach (var p in Process.GetProcessesByName("Launcher"))
                Program.Try(() =>
                {
                    if (p.MainModule.FileName.IndexOf("Rockstar", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        p.Kill();
                        closed++;
                    }
                });
        }
        else if (store == "GOG")
        {
            foreach (var n in new[] { "GalaxyClient", "GalaxyClientService" })
            foreach (var p in Process.GetProcessesByName(n))
            {
                Program.Try(p.Kill);
                closed++;
            }
        }
        return closed;
    }

    public static string[] Stores
    {
        get { return allStores; }
    }

    public static bool Watching(string store)
    {
        lock (watching)
            return watching.Contains(store);
    }

    public static bool AskedFor
    {
        get { return DateTime.UtcNow < leaveAlone; }
    }

    // Its windows: is one on the screen, is one down in the taskbar
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr h, uint cmd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out SteamPlace.RECT r);

    public static void Windows(string store, out bool showing, out bool minimized)
    {
        var ids = new HashSet<int>();
        bool up = false,
            down = false;
        var names = Procs(store)
            .Concat(
                store == "Steam" ? new[] { "steamwebhelper" }
                : store == "Epic" ? new[] { "EpicWebHelper" }
                : store == "Ubisoft" ? new[] { "UplayWebCore" }
                : new string[0]
            );
        foreach (var n in names)
        foreach (var p in Process.GetProcessesByName(n))
        {
            if (Mine(p, store))
                ids.Add(p.Id);
            p.Dispose();
        }
        EnumWindows(
            (h, x) =>
            {
                int pid;
                GetWindowThreadProcessId(h, out pid);
                if (!ids.Contains(pid) || !IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero)
                    return true;
                if (IsIconic(h))
                {
                    down = true;
                    return true;
                }
                SteamPlace.RECT r;
                var t = new System.Text.StringBuilder(20);
                GetWindowText(h, t, 20);
                if (t.Length > 0 && GetWindowRect(h, out r) && r.R - r.L > 120 && r.B - r.T > 120)
                    up = true;
                return true;
            },
            IntPtr.Zero
        );
        showing = up;
        minimized = down;
    }

    static readonly string[] allStores = { "Steam", "Epic", "EA", "Ubisoft", "Battle.net", "Rockstar", "GOG" };

    // Which launchers are open right now (so the button can say what it'll close, or that none are open)
    public static bool AnyOpen()
    {
        if (Program.Linux)
            return false;
        return Running("steam")
            || Running("EpicGamesLauncher")
            || Running("EADesktop")
            || Running("EALauncher")
            || Running("upc")
            || Running("UbisoftConnect")
            || Running("Battle.net")
            || Running("GalaxyClient")
            || Process
                .GetProcessesByName("Launcher")
                .Any(p =>
                {
                    try
                    {
                        return p.MainModule.FileName.IndexOf("Rockstar", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                    catch
                    {
                        return false;
                    }
                });
    }

    static bool Running(string name)
    {
        return Process.GetProcessesByName(name).Length > 0;
    }

    // Closes every open game launcher Netbeast knows. Steam is left running if a Steam game is still open.
    public static int CloseAll()
    {
        if (Program.Linux)
            return 0;
        int n = 0;
        foreach (var store in allStores)
            n += Close(store);
        return n;
    }
}
