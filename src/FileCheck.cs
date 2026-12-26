// Netbeast - "Check its files" for a Steam game: Steam compares the game's files with its own and downloads the damaged ones again. Steam's
// window stays minimized meanwhile, and Netbeast says when it's done and what was found (read from Steam's own log).
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;

class FileCheckState
{
    public bool Began,
        Looked,
        Done,
        Failed;
    public int Damaged = -1,
        Files;
}

static class FileCheck
{
    static readonly HashSet<string> on = new HashSet<string>();
    public static bool Any
    {
        get
        {
            lock (on)
                return on.Count > 0;
        }
    }

    // say: on a background thread, each time there's something new. launch: stands for this message (the result is a new one, so it shows even if you hid the first)
    public static void Start(Game g, Action<object, LaunchWait> say)
    {
        if (string.IsNullOrEmpty(g.AppId))
            return;
        lock (on)
            if (!on.Add(g.Key))
                return;
        new Thread(() =>
        {
            var me = new object();
            int code = -1,
                found = 0,
                files = 0;
            try
            {
                say(me, new LaunchWait { Game = g, What = LaunchWait.Kind.Checking });
                if (UpdateNow.SteamReady())
                {
                    var since = DateTime.Now;
                    var s = new FileCheckState();
                    var log = new SteamLog.Follower("content_log.txt");
                    Program.Open("steam://validate/" + g.AppId);
                    LauncherCloser.KeepSteamDown();
                    int told = 0;
                    for (int i = 0; i < 5400; i++)
                    { // up to 3 hours: a big game with a lot to download again
                        Thread.Sleep(2000);
                        Feed(s, g.AppId, since, log.More());
                        if (!s.Began && i > 60)
                            break; // Steam never took it up
                        if (s.Damaged > 0 && told != s.Damaged)
                        {
                            told = s.Damaged;
                            say(
                                me,
                                new LaunchWait
                                {
                                    Game = g,
                                    What = LaunchWait.Kind.Checking,
                                    Damaged = told,
                                }
                            );
                        }
                        if (s.Done)
                        {
                            code = s.Failed ? -1 : 0;
                            found = Math.Max(0, s.Damaged);
                            files = s.Files;
                            break;
                        }
                    }
                }
            }
            catch (Exception x)
            {
                UpdateNow.Log("checking " + g.Name + ": " + x.Message);
            }
            lock (on)
                on.Remove(g.Key);
            UpdateNow.Log("checked " + g.Name + ": " + (code != 0 ? "didn't finish" : found + " of " + files + " files replaced"));
            Program.Try(
                () =>
                    say(
                        new object(),
                        new LaunchWait
                        {
                            Game = g,
                            What = LaunchWait.Kind.Checked,
                            Code = code,
                            Damaged = found,
                            Files = files,
                        }
                    )
            );
        })
        {
            IsBackground = true,
        }.Start();
    }

    static void Feed(FileCheckState r, string id, DateTime since, IEnumerable<string> content)
    {
        DateTime t;
        since = since.AddSeconds(-2);
        foreach (var l in content)
        {
            if (!SteamLog.Time(l, out t) || t < since)
                continue;
            if (l.Contains("Start validating appID " + id + " "))
            {
                r.Began = true;
                r.Looked = r.Done = r.Failed = false;
                r.Damaged = -1;
                r.Files = 0;
                continue;
            }
            if (!r.Began || r.Done)
                continue;
            if (l.Contains("AppID " + id + " App update changed") && l.Contains("Verifying Installed"))
                r.Looked = true;
            var m = Regex.Match(l, "Validation: full scan in .* found (\\d+)/(\\d+) mismatching files");
            if (m.Success && r.Damaged < 0)
            {
                r.Damaged = int.Parse(m.Groups[1].Value);
                r.Files = int.Parse(m.Groups[2].Value);
            }
            if (l.Contains("AppID " + id + " scheduler finished : removed from schedule"))
            {
                r.Done = true;
                r.Failed = !l.Contains("result No Error") || (r.Damaged < 0 && !r.Looked);
            } // no scan line: nothing was wrong      // ("staying in schedule": only paused, while you play)
        }
    }
}
