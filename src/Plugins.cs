// Netbeast - plugin manager: a module hub (turn Netbeast's own features on and off in one place) and
// game-event tools (run your own programs when a game starts or stops - a general version of the
// AntiMicroX / HID polling hooks). Tools are stored in plugins.txt (tab-separated, one per line).
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

// One user-defined tool that runs around a game.
class GameTool
{
    public bool Enabled = true;
    public string Name = "",
        Path = "",
        Args = "",
        Dir = "",
        GameKey = ""; // GameKey "" = every game
    public bool OnStart = true,
        OnStop = false,
        KillOnStop = false;

    public bool Applies(Game g)
    {
        return g != null && (GameKey == "" || GameKey == g.Key);
    }
}

static class Plugins
{
    static readonly string File = System.IO.Path.Combine(Program.DataDir, "plugins.txt");
    static List<GameTool> tools;

    // programs started for a game that should be closed when it ends (keyed by game key)
    static readonly Dictionary<string, List<Process>> running = new Dictionary<string, List<Process>>();

    static string Un(string s)
    {
        return (s ?? "").Replace("\\\\", "\\");
    }

    public static List<GameTool> All()
    {
        if (tools != null)
            return tools;
        tools = new List<GameTool>();
        try
        {
            if (System.IO.File.Exists(File))
                foreach (var line in System.IO.File.ReadAllLines(File))
                {
                    var p = line.Split('\t');
                    if (p.Length < 9 || p[1] == "")
                        continue;
                    tools.Add(
                        new GameTool
                        {
                            Enabled = p[0] == "1",
                            Name = Un(p[1]),
                            Path = Un(p[2]),
                            Args = Un(p[3]),
                            Dir = Un(p[4]),
                            OnStart = p[5] == "1",
                            OnStop = p[6] == "1",
                            KillOnStop = p[7] == "1",
                            GameKey = Un(p[8]),
                        }
                    );
                }
        }
        catch { }
        return tools;
    }

    // ---------- the runner (called by NowPlaying when a game starts / stops) ----------
    public static void GameStarted(Game g)
    {
        AddOns.GameStarted(g);
        if (Program.Linux || g == null)
            return;
        foreach (var t in All().Where(t => t.Enabled && t.OnStart && t.Applies(g)).ToList())
            Launch(t, g, t.KillOnStop);
    }

    public static void GameEnded(Game g)
    {
        AddOns.GameEnded(g);
        if (Program.Linux || g == null)
            return;
        List<Process> started = null;
        lock (running)
        {
            running.TryGetValue(g.Key, out started);
            running.Remove(g.Key);
        }
        if (started != null) // close the programs we opened with the game
            foreach (var p in started)
                Program.Try(() =>
                {
                    try
                    {
                        if (!p.HasExited)
                            p.Kill();
                    }
                    finally
                    {
                        p.Dispose();
                    }
                });
        foreach (var t in All().Where(t => t.Enabled && t.OnStop && t.Applies(g)).ToList())
            Launch(t, g, false);
    }

    static void Launch(GameTool t, Game g, bool track)
    {
        if (string.IsNullOrEmpty(t.Path))
            return;
        Program.Try(() =>
        {
            var psi = new ProcessStartInfo(t.Path, t.Args ?? "") { UseShellExecute = false };
            if (!string.IsNullOrEmpty(t.Dir))
                psi.WorkingDirectory = t.Dir;
            else
                Program.Try(() => psi.WorkingDirectory = System.IO.Path.GetDirectoryName(t.Path));
            var p = Outside.Start(psi);
            if (p == null)
                return;
            if (track)
            {
                lock (running)
                {
                    List<Process> l;
                    if (!running.TryGetValue(g.Key, out l))
                        running[g.Key] = l = new List<Process>();
                    l.Add(p);
                }
            }
            else
                p.Dispose();
        });
    }
}
