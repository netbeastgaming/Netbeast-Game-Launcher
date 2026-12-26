// Netbeast - which library game is running right now, and its frames per second
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

static class FpsWatch
{
    // program name (lower case, no .exe) -> game, for every installed game in the library
    static Dictionary<string, Game> index = new Dictionary<string, Game>();
    static readonly string[] skip =
    {
        "setup",
        "unins",
        "crash",
        "redist",
        "prereq",
        "helper",
        "report",
        "anticheat",
        "launcher",
        "vc_redist",
        "dxsetup",
        "ue4prereq",
        "easyanticheat",
        "battleye",
        "cefprocess",
        "webhelper",
        "updater",
        "unitycrashhandler",
    };

    // The running programs of a game (any library game when g is null), for closing it
    public static List<Process> Processes(Game g, ICollection<string> alsoNames)
    {
        var map = index;
        var found = new List<Process>();
        Process[] all;
        try
        {
            all = Process.GetProcesses();
        }
        catch
        {
            return found;
        }
        foreach (var p in all)
        {
            string name;
            try
            {
                name = p.ProcessName.ToLowerInvariant();
            }
            catch
            {
                p.Dispose();
                continue;
            }
            Game owner;
            bool mine = map.TryGetValue(name, out owner) && (g == null || owner == g || (owner.Name == g.Name));
            if (!mine && alsoNames != null && (alsoNames.Contains(name) || alsoNames.Contains(name + ".exe")))
                mine = true;
            if (mine && p.Id != Process.GetCurrentProcess().Id)
                found.Add(p);
            else
                p.Dispose();
        }
        return found;
    }

    // A game from the library that's running right now (started any way: Netbeast, Steam, a desktop shortcut...), or null
    public static bool Ready
    {
        get { return index.Count > 0; }
    } // the library has been read: before that nobody knows what's a game

    public static Game RunningGame()
    {
        var map = index;
        if (map.Count == 0)
            return null;
        Process[] all;
        try
        {
            all = Process.GetProcesses();
        }
        catch
        {
            return null;
        }
        try
        {
            foreach (var p in all)
            {
                string name;
                try
                {
                    name = p.ProcessName.ToLowerInvariant();
                }
                catch
                {
                    continue;
                }
                Game g;
                if (map.TryGetValue(name, out g))
                    return g;
            }
        }
        finally
        {
            foreach (var p in all)
                p.Dispose();
        }
        return null;
    }

    // The library game whose window is in front, or null
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    public static Game FrontGame()
    {
        if (Program.Linux)
            return null;
        int pid;
        GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        if (pid <= 4)
            return null;
        try
        {
            using (var p = Process.GetProcessById(pid))
            {
                var now = PlayTracker.Current;
                var name = p.ProcessName.ToLowerInvariant();
                Game g;
                if (index.TryGetValue(name, out g))
                    return PlayTracker.FromGame(p, g) ? g : null;
                return now != null && PlayTracker.Detected && PlayTracker.GameNames.Contains(name) ? now : null; // emulators and games you added
            }
        }
        catch
        {
            return null;
        }
    }

    // Built in the background after each library scan
    public static void Build(List<Game> games)
    {
        var map = new Dictionary<string, Game>();
        foreach (var g in games)
        {
            if (g.Store == "Emulators" || g.Folder == null || !Directory.Exists(g.Folder))
                continue; // emulators are matched through Now Playing
            Program.Try(() =>
            {
                foreach (var f in Directory.EnumerateFiles(g.Folder, "*.exe", SearchOption.AllDirectories))
                {
                    var n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    if (skip.Any(s => n.Contains(s)) || map.ContainsKey(n))
                        continue;
                    map[n] = g;
                }
            });
        }
        index = map;
    }

    // Picks the running library game with the highest frame rate.
    // nameOf turns a process id into its program name (null if it has closed).
    public static KeyValuePair<Game, int>? Match(
        Dictionary<int, int> fps,
        Func<int, string> nameOf,
        Game nowPlaying,
        HashSet<string> nowPlayingNames
    )
    {
        Game best = null;
        int bestFps = -1;
        foreach (var kv in fps)
        {
            if (kv.Value <= 0)
                continue;
            var name = nameOf(kv.Key);
            if (name == null)
                continue;
            name = name.ToLowerInvariant();
            Game g = null;
            if (
                nowPlaying != null
                && nowPlayingNames != null
                && (nowPlayingNames.Contains(name) || nowPlayingNames.Contains(name + ".exe"))
            )
                g = nowPlaying;
            else
                index.TryGetValue(name, out g);
            if (g == null)
                continue;
            bool mine = g == nowPlaying,
                had = best != null && best == nowPlaying; // the game you're in, even when another one behind it draws faster
            if ((mine && !had) || (mine == had && kv.Value > bestFps))
            {
                best = g;
                bestFps = kv.Value;
            }
        }
        return best == null ? (KeyValuePair<Game, int>?)null : new KeyValuePair<Game, int>(best, bestFps);
    }

    static string ProcessName(int pid)
    {
        try
        {
            using (var p = Process.GetProcessById(pid))
                return p.ProcessName;
        }
        catch
        {
            return null;
        }
    }

    // Called from the stats thread every couple of seconds
    public static KeyValuePair<Game, int>? Current()
    {
        if (Program.Linux)
            return null;
        return Match(Sensor.Fps(), ProcessName, PlayTracker.Current, PlayTracker.GameNames);
    }
}
