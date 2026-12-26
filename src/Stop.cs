// Netbeast - stopping a game that was just launched. Its launcher may only open it later (syncing saves, updating), so for a while after
// "Stop" the game is closed again as soon as it shows up. Only programs that really run from that game's own folder are touched.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;

static class LaunchStop
{
    static readonly object gate = new object();
    static readonly Dictionary<string, object> watching = new Dictionary<string, object>();
    static readonly string[] never = { "setup", "redist", "unins", "prereq" };
    internal static int Seconds = 60;

    // It's being started again (on purpose, this time)
    public static void Forget(Game g)
    {
        lock (gate)
            watching.Remove(g.Key);
    }

    // said: what happened, on a background thread; null when it never opened
    public static void Watch(Game g, Action<bool> closed)
    {
        var me = new object();
        lock (gate)
            watching[g.Key] = me;
        new Thread(
            () =>
                Program.Try(() =>
                {
                    var names = Names(g);
                    if (names.Count == 0)
                    {
                        closed(false);
                        return;
                    }
                    DateTime began = DateTime.UtcNow,
                        until = began.AddSeconds(Seconds);
                    bool did = false;
                    while (DateTime.UtcNow < until)
                    {
                        lock (gate)
                        {
                            object now;
                            if (!watching.TryGetValue(g.Key, out now) || now != me)
                                return;
                        }
                        bool hit = false;
                        foreach (var p in Process.GetProcesses())
                        {
                            try
                            {
                                if (names.Contains(p.ProcessName.ToLowerInvariant()) && Ours(p, g))
                                {
                                    hit = true;
                                    p.Kill();
                                }
                            }
                            catch { }
                            finally
                            {
                                p.Dispose();
                            }
                        }
                        if (hit && !did)
                        {
                            did = true;
                            until = DateTime.UtcNow.AddSeconds(10);
                        } // some start a second program: a little longer
                        else if (!did && (DateTime.UtcNow - began).TotalMinutes < 20)
                        {
                            var w = GameUpdate.Check(g);
                            if (w != null && w.What == LaunchWait.Kind.Updating)
                                until = DateTime.UtcNow.AddSeconds(Seconds);
                        }
                        Thread.Sleep(did ? 500 : 1000);
                    }
                    lock (gate)
                    {
                        object now;
                        if (watching.TryGetValue(g.Key, out now) && now == me)
                            watching.Remove(g.Key);
                    }
                    closed(did);
                })
        )
        {
            IsBackground = true,
        }.Start();
    }

    static HashSet<string> Names(Game g)
    {
        var files = new List<string>();
        if (!string.IsNullOrEmpty(g.WatchExe))
            files.Add(g.WatchExe);
        else if (g.Folder != null && Directory.Exists(g.Folder))
        {
            Program.Try(() => files.AddRange(Directory.EnumerateFiles(g.Folder, "*.exe", SearchOption.AllDirectories)));
            if (Program.Linux)
                Program.Try(
                    () => files.AddRange(Directory.EnumerateFiles(g.Folder).Where(f => Path.GetExtension(f) == "" || f.EndsWith(".x86_64")))
                );
        }
        else if (g.Target != null && File.Exists(g.Target))
            files.Add(g.Target);
        var lo = LaunchOpts.Get(g);
        if (lo != null && !string.IsNullOrEmpty(lo.Exe))
            files.Add(lo.Exe);
        var names = new HashSet<string>();
        foreach (var f in files)
        {
            var n = Path.GetFileName(f).ToLowerInvariant();
            if (never.Any(n.Contains))
                continue;
            foreach (var x in new[] { n, Path.GetFileNameWithoutExtension(n) })
                names.Add(Program.Linux && x.Length > 15 ? x.Substring(0, 15) : x);
        }
        return names;
    }

    // From this game's own folder. A program that won't say where it runs from is left alone here.
    static bool Ours(Process p, Game g)
    {
        if (Program.Linux)
            return true;
        string path = null;
        try
        {
            path = p.MainModule.FileName.ToLowerInvariant();
        }
        catch { }
        if (string.IsNullOrEmpty(path))
            return false;
        var lo = LaunchOpts.Get(g);
        if (lo != null && !string.IsNullOrEmpty(lo.Exe) && path == lo.Exe.ToLowerInvariant())
            return true;
        if (!string.IsNullOrEmpty(g.Folder))
            return path.StartsWith(g.Folder.TrimEnd('\\').ToLowerInvariant() + "\\");
        return PlayTracker.FromGame(p, g);
    }

    // The red stop button, drawn on covers, rows and the "Jump back in" card
    public static void Draw(Graphics g, float cx, float cy, float r, bool hot)
    {
        using (var glow = new SolidBrush(Color.FromArgb(hot ? 110 : 70, 220, 50, 60)))
            g.FillEllipse(glow, cx - r * 1.27f, cy - r * 1.27f, r * 2.54f, r * 2.54f);
        using (var b = new SolidBrush(hot ? Color.FromArgb(240, 70, 80) : Color.FromArgb(215, 50, 62)))
            g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
        float s = r * 0.36f;
        g.FillRectangle(Brushes.White, cx - s, cy - s, s * 2, s * 2);
    }
}
