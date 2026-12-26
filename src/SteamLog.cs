// Netbeast - what Steam is doing with a game it was asked to start, read from Steam's own log files (never written to):
// waiting for you to agree to something, or the game started and quit by itself.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

class SteamLaunch
{
    public string Asking; // the step it's waiting for you in ("ShowEula"), or null
    public DateTime AskingSince,
        EndedAt;
    public bool Agreed; // you agreed to the game's license, and Steam still hasn't gone on
    public bool Ended; // the game started and none of it is running any more
    public int Code; // what it said when it closed: 0 is normal
}

static class SteamLog
{
    // Null: not a Steam game, or no log to read
    public static SteamLaunch Read(Game g, DateTime since)
    {
        if (g.Store != "Steam" || string.IsNullOrEmpty(g.AppId) || Library.SteamRoot == null)
            return null;
        try
        {
            var dir = Path.Combine(Library.SteamRoot, "logs");
            var main = Tail(Path.Combine(dir, "console_log.txt"));
            if (main.Count == 0)
                return null;
            var s = Parse(g.AppId, since, main, new string[0], new string[0]);
            if (s.Asking == "ShowEula" || s.Ended)
                s = Parse(
                    g.AppId,
                    since,
                    main,
                    s.Ended ? new List<string>() : Tail(Path.Combine(dir, "webhelper_js.txt")),
                    s.Ended ? Tail(Path.Combine(dir, "gameprocess_log.txt")) : new List<string>()
                );
            return s;
        }
        catch
        {
            return null;
        }
    }

    // What's added to one of Steam's logs from now on, whole lines only
    internal class Follower
    {
        readonly string file;
        long at;
        string rest = "";

        public Follower(string name)
            : this(Library.SteamRoot ?? "", Path.Combine("logs", name)) { }

        internal Follower(string root, string name)
        {
            file = Path.Combine(root, name);
            try
            {
                at = new FileInfo(file).Length;
            }
            catch { }
        }

        public List<string> More()
        {
            try
            {
                using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (s.Length < at)
                    {
                        at = 0;
                        rest = "";
                    } // Steam began a new file
                    s.Seek(at, SeekOrigin.Begin);
                    var b = new byte[Math.Min(s.Length - at, 16000000)];
                    int n = 0,
                        r;
                    while (n < b.Length && (r = s.Read(b, n, b.Length - n)) > 0)
                        n += r;
                    at += n;
                    var parts = (rest + Encoding.UTF8.GetString(b, 0, n)).Split('\n');
                    rest = parts[parts.Length - 1];
                    return parts.Take(parts.Length - 1).Select(x => x.TrimEnd('\r')).ToList();
                }
            }
            catch
            {
                return new List<string>();
            }
        }
    }

    // Has Steam's log shown this game bringing up Ubisoft Connect?
    public static bool OpenedUbisoft(string id)
    {
        if (string.IsNullOrEmpty(id) || Library.SteamRoot == null)
            return false;
        try
        {
            return OpenedUbisoft(id, Tail(Path.Combine(Library.SteamRoot, "logs", "gameprocess_log.txt")));
        }
        catch
        {
            return false;
        }
    }

    internal static bool OpenedUbisoft(string id, IEnumerable<string> processes)
    {
        return processes.Any(l =>
            l.Contains("AppID " + id + " adding PID") && l.IndexOf("UbisoftGameLauncher", StringComparison.OrdinalIgnoreCase) >= 0
        );
    }

    static List<string> Tail(string file)
    {
        if (!File.Exists(file))
            return new List<string>();
        using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (s.Length > 200000)
                s.Seek(-200000, SeekOrigin.End);
            using (var r = new StreamReader(s, Encoding.UTF8))
                return r.ReadToEnd().Split('\n').Select(x => x.TrimEnd('\r')).ToList();
        }
    }

    internal static bool Time(string line, out DateTime t)
    {
        t = DateTime.MinValue;
        return line.Length > 22
            && line[0] == '['
            && line[20] == ']'
            && DateTime.TryParseExact(
                line.Substring(1, 19),
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out t
            );
    }

    internal static SteamLaunch Parse(
        string id,
        DateTime since,
        IEnumerable<string> console,
        IEnumerable<string> web,
        IEnumerable<string> processes
    )
    {
        var r = new SteamLaunch();
        DateTime t;
        int running = 0;
        bool began = false;
        since = since.AddSeconds(-2);
        const string wait = "waiting for user response to ";
        foreach (var l in console)
        {
            if (!Time(l, out t) || t < since)
                continue;
            if (l.Contains("GameAction [AppID " + id + ",") && l.Contains(": LaunchApp "))
            {
                int i = l.IndexOf(wait, StringComparison.Ordinal);
                if (i < 0)
                    r.Asking = null;
                else
                {
                    r.Asking = l.Substring(i + wait.Length).Split(' ')[0];
                    r.AskingSince = t;
                }
            }
            else if (l.Contains("Game process added : AppID " + id + " "))
            {
                running++;
                began = true;
                r.Asking = null;
            }
            else if (l.Contains("Game process removed: AppID " + id + " "))
            {
                running--;
                r.EndedAt = t;
            }
        }
        r.Ended = began && running <= 0;
        bool asked = false;
        foreach (var l in web)
        {
            if (!Time(l, out t) || t < since)
                continue;
            if (l.Contains("OnGameActionUserRequest: "))
            {
                asked = l.Contains("OnGameActionUserRequest: " + id + " LaunchApp ShowEula");
                if (asked)
                    r.Agreed = false;
            }
            else if (asked && l.Contains("eulas complete"))
                r.Agreed = r.Asking == "ShowEula";
        }
        foreach (var l in processes)
        {
            if (!Time(l, out t) || t < since || !l.Contains("AppID " + id + " no longer tracking"))
                continue;
            int i = l.LastIndexOf("exit code ", StringComparison.Ordinal),
                c;
            if (i > 0 && int.TryParse(l.Substring(i + 10).Trim(), out c) && c != 0)
                r.Code = c;
        }
        return r;
    }
}
