// Netbeast - keeping downloads out of the way: a speed limit for all of Netbeast's own downloads together, and waiting while you play or stream.
// (Steam downloads its games itself, and has the same settings of its own.)
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class Traffic
{
    static readonly object gate = new object();
    static long due;
    static int lookedAt = Environment.TickCount - 60000;
    static volatile string hold;

    // Why downloads wait right now, or null. Looked up every 5 seconds at most
    public static string Hold
    {
        get
        {
            if (Environment.TickCount - lookedAt < 5000)
                return hold;
            lookedAt = Environment.TickCount;
            try
            {
                hold =
                    Settings.HoldPlaying && PlayTracker.Current != null && PlayTracker.Detected ? "Waiting while you play"
                    : Settings.HoldStreaming && Streaming() ? "Waiting while you stream"
                    : null;
            }
            catch
            {
                hold = null;
            }
            return hold;
        }
    }

    public static void LookAgain()
    {
        lookedAt = Environment.TickCount - 60000;
    }

    // Waits until nothing's in the way. False: stopped meanwhile
    public static bool Rest(Func<bool> stop, Action<string> say)
    {
        var h = Hold;
        if (h == null)
            return !stop();
        if (say != null)
            say(h);
        while (Hold != null)
        {
            if (stop())
                return false;
            Thread.Sleep(500);
        }
        if (say != null)
            say(null);
        return !stop();
    }

    // Called for every bit that came in: sleeps as long as the limit asks for
    public static void Take(int bytes)
    {
        long limit = Settings.DownloadLimit * 1048576L;
        if (limit <= 0)
            return;
        long wait;
        lock (gate)
        {
            long now = DateTime.UtcNow.Ticks;
            if (due < now)
                due = now;
            due += (long)(bytes * (double)TimeSpan.TicksPerSecond / limit);
            wait = due - now;
        }
        if (wait > 0)
            Thread.Sleep((int)Math.Min(10000, wait / TimeSpan.TicksPerMillisecond));
    }

    // OBS open isn't streaming yet: its own log says when it goes live. The other apps don't say, so for those being open counts
    internal static bool Streaming()
    {
        bool obs = false,
            other = false;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                var n = p.ProcessName;
                if (
                    n.Equals("obs64", StringComparison.OrdinalIgnoreCase)
                    || n.Equals("obs32", StringComparison.OrdinalIgnoreCase)
                    || n.Equals("obs", StringComparison.OrdinalIgnoreCase)
                )
                    obs = true;
                else if (OnAir.IsStreamingApp(n))
                    other = true;
            }
            catch { }
            p.Dispose();
        }
        return other
            || (obs && ObsLive(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio", "logs")));
    }

    static string obsFile;
    static long obsAt;
    static bool obsLive;

    internal static bool ObsLive(string logs)
    {
        if (!Directory.Exists(logs))
            return false;
        var f = new DirectoryInfo(logs)
            .GetFiles("*.txt")
            .OrderByDescending(x => x.CreationTimeUtc)
            .ThenByDescending(x => x.Name)
            .FirstOrDefault();
        if (f == null)
            return false;
        if (obsFile != f.FullName)
        {
            obsFile = f.FullName;
            obsAt = 0;
            obsLive = false;
        }
        using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (s.Length < obsAt)
            {
                obsAt = 0;
                obsLive = false;
            }
            s.Position = obsAt;
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                var t = r.ReadToEnd();
                int cut = t.LastIndexOf('\n') + 1;
                t = t.Substring(0, cut);
                obsAt += Encoding.UTF8.GetByteCount(t); // only what's new, and only whole lines
                foreach (var l in t.Split('\n'))
                    if (l.Contains("==== Streaming Start"))
                        obsLive = true;
                    else if (l.Contains("==== Streaming Stop"))
                        obsLive = false;
            }
        }
        return obsLive;
    }
}
