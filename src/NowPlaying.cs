// Netbeast - knowing which game is running, and the "Now playing" banner
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

static class PlayTracker
{
    public static Game Current; // the game being played, or (with none open) the one being started
    public static Game Pending; // started while another game is open, and not open itself yet
    public static volatile Game Shown; // the game your stream and Discord show: only one that's really open
    public static DateTime Started;
    public static volatile bool Detected;
    public static volatile HashSet<string> GameNames = new HashSet<string>(); // program names of the game being played
    public static event Action Changed;
    public static volatile LaunchWait Wait; // launched but not running yet: what it's waiting for, or null
    public static event Action WaitChanged;

    static void SetWait(LaunchWait w)
    {
        var was = Wait;
        if (w == null ? was == null : w.Same(was))
            return;
        Wait = w;
        var c = WaitChanged;
        if (c != null)
            Program.Try(() => c());
    }

    // On its way (or, for one Netbeast can't see, taken at its word): it can be stopped without losing anything
    public static bool Starting(Game g)
    {
        return g != null && (Pending == g || (Current == g && !Detected));
    }

    public static bool On(Game g)
    {
        return g != null && (Current == g || Pending == g);
    }

    public static volatile string ClosedByYou; // key of the game you closed from here: no "it closed by itself" for that one

    // Never mind: not that game after all. False when it isn't being started (any more)
    public static bool Cancel(Game g)
    {
        lock (gate)
        {
            if (starting == null || starting.G != g)
                return false;
            Drop(null);
            PlayHistory.NotPlayed(g);
            if (open.Count == 0)
                Nothing(null);
            else
            {
                Interlocked.Increment(ref session);
                SetWait(null);
            }
            Raise();
            return true;
        }
    }

    public static int Session
    {
        get { return session; }
    }
    static int session;
    static readonly string[] skip = { "setup", "crash", "redist", "unins", "prereq", "helper", "report", "anticheat", "launcher" };

    // One start of a game. Several can be open at once: the last one to open is the one being played, and when it closes it's the one before it again.
    class Play
    {
        public Game G;
        public DateTime Started = DateTime.Now,
            Front,
            Again = DateTime.MinValue;
        public HashSet<string> Names = new HashSet<string>();
        public bool Over,
            Quiet,
            Counted; // its time is in the history already
    }

    // Netbeast is closing with games still open: the time played so far counts. (Opened again, Netbeast finds the game
    // running and counts on from there)
    public static void Quitting()
    {
        List<Play> all;
        lock (gate)
        {
            all = open.Where(p => !p.Over && !p.Counted).ToList();
            foreach (var p in all)
                p.Counted = true;
        }
        foreach (var p in all)
            Program.Try(() => PlayHistory.Finished(p.G, DateTime.Now - p.Started));
    }

    static readonly object gate = new object();
    static readonly List<Play> open = new List<Play>();
    static Play starting;

    public static void Begin(Game g)
    {
        Play p;
        lock (gate)
        {
            Interlocked.Increment(ref session);
            SetWait(null);
            LaunchStop.Forget(g);
            if (ClosedByYou == g.Key)
                ClosedByYou = null;
            PlayHistory.Started(g);
            var same = open.FirstOrDefault(x => x.G.Key == g.Key);
            if (same != null)
            { // it's open already (or closed a second ago): nothing new to wait for
                same.Again = DateTime.UtcNow;
                Drop(null);
                if (open[open.Count - 1] != same)
                {
                    var was = open[open.Count - 1];
                    open.Remove(same);
                    open.Add(same);
                    Leave(was);
                    Swap(was.G, same.G);
                    Take(same);
                }
                Raise();
                return;
            }
            var before = Drop(g);
            p = starting = new Play { G = g };
            Plugins.GameStarted(g); // user-defined game tools (overlays, mappers, recorders\u2026)
            if (open.Count > 0)
                Pending = g; // the game that's open stays the one being played until this one has opened
            else
            {
                Current = g;
                Started = p.Started;
                Detected = false;
                Swap(before, g);
            }
            Raise();
        }
        new Thread(() => Watch(p)) { IsBackground = true }.Start();
    }

    // Stops waiting for the game that was being started
    static Game Drop(Game next)
    {
        var p = starting;
        if (p == null)
            return null;
        starting = null;
        Pending = null;
        p.Over = true;
        Plugins.GameEnded(p.G);
        if (open.Count == 0 && next == null)
            Swap(p.G, null);
        return p.G;
    }

    // Controller mapping and screen mode: from one game's to another's (null: none)
    static void Swap(Game from, Game to)
    {
        if (from == null && to == null)
            return;
        if (to != null && AntiMicro.ProfileFor(to) != null)
            AntiMicro.GameStarted(to);
        else if (from != null)
            AntiMicro.GameEnded(from);
        if (from != null && (to == null || !string.IsNullOrEmpty(Settings.DisplayProfile(to)) || !open.Any(x => x.G == from)))
            Display.GameEnded(from);
        if (to != null)
            Display.GameStarted(to);
    }

    static void Tell(Game g)
    {
        if (Shown == g)
            return;
        Shown = g;
        if (g != null)
        {
            StreamerMode.GameStarted(g);
            Discord.Playing(g);
        }
        else
        {
            StreamerMode.GameEnded();
            Discord.Again();
        }
    } // stream title and category, and "Playing <game>" on Discord

    // This open game is the one being played now
    static void Take(Play p)
    {
        if (starting != null)
            Pending = starting.G;
        Current = p.G;
        Started = p.Started;
        p.Front = DateTime.Now;
        Detected = true;
        GameNames = p.Names;
        PerfReport.Begin(p.G);
        Tell(p.G);
    }

    static void Leave(Play p)
    {
        PerfReport.End(p.G, DateTime.Now - p.Front);
    }

    // The game has really opened
    static bool Opened(Play p)
    {
        lock (gate)
        {
            if (p.Over)
                return false;
            if (starting == p)
            {
                starting = null;
                Pending = null;
                SetWait(null);
            }
            else if (starting != null)
                Pending = starting.G;
            else
                SetWait(null);
            PlayHistory.Opened(p.G);
            var was = open.LastOrDefault();
            open.Add(p);
            if (was != null)
            {
                Leave(was);
                Swap(was.G, p.G);
            }
            Take(p);
            if (!p.Quiet)
                Discord.Announce(p.G, true); // post "Now playing" to a Discord channel via webhook, if enabled (works without the Discord app)
            Raise();
            return true;
        }
    }

    // It closed: back to the game that's still open, or to the one being started, or to nothing
    static void Closed(Play p)
    {
        lock (gate)
        {
            if (p.Over)
                return;
            p.Over = true;
            bool front = open.Count > 0 && open[open.Count - 1] == p;
            open.Remove(p);
            Plugins.GameEnded(p.G);
            if (!front)
            {
                Raise();
                return;
            }
            var next = open.LastOrDefault();
            if (next != null)
            {
                Swap(p.G, next.G);
                Take(next);
            }
            else if (starting != null)
            {
                Swap(p.G, starting.G);
                Pending = null;
                Current = starting.G;
                Started = starting.Started;
                Detected = false;
                GameNames = starting.Names;
                Tell(null);
            }
            else
                Nothing(p.G);
            Raise();
        }
    }

    // ---------- which of the open games you're really in: the one whose window is in front ----------
    internal static Func<Game> InFront = FpsWatch.FrontGame;
    internal static int FrontSeconds = 10; // (swappable for tests)

    // You're in a game right now (and not in Netbeast): snow, headlines and the banner's glow rest, so the game gets the whole graphics card
    internal static volatile bool GameInFront;
    public static bool Resting
    {
        get { return GameInFront && Form.ActiveForm == null; }
    }

    public static void FollowFront()
    {
        new Thread(() =>
        {
            Game last = null;
            var since = DateTime.UtcNow;
            while (true)
            {
                Thread.Sleep(2000);
                Program.Try(() =>
                {
                    bool any;
                    lock (gate)
                        any = open.Count > 0;
                    if (!any)
                        GameInFront = false;
                    if (!any && !Settings.StreamerMode)
                    {
                        last = null;
                        return;
                    }
                    var g = InFront();
                    GameInFront = any && g != null;
                    if (g == null)
                        return; // a browser, Discord, the desktop: you're still playing the same game
                    if (last == null || last.Key != g.Key)
                    {
                        last = g;
                        since = DateTime.UtcNow;
                        return;
                    }
                    if ((DateTime.UtcNow - since).TotalSeconds >= FrontSeconds)
                        Front(g);
                });
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    static void Front(Game g)
    {
        lock (gate)
        {
            var top = open.LastOrDefault();
            if (top != null && top.G.Key == g.Key)
                return;
            if (starting != null && starting.G.Key == g.Key)
                return; // (it's about to be seen anyway)
            var p = open.FirstOrDefault(x => x.G.Key == g.Key);
            if (p != null)
            {
                Leave(top);
                open.Remove(p);
                open.Add(p);
                Swap(top.G, p.G);
                Take(p);
                Raise();
                return;
            }
        }
        Begin(g); // opened some other way (Steam, a shortcut): taken on from here
    }

    static void Nothing(Game was)
    {
        Interlocked.Increment(ref session);
        Current = null;
        Pending = null;
        Detected = false;
        SetWait(null);
        Swap(was, null);
        Tell(null);
    }

    // The banner was closed by hand
    public static void End()
    {
        lock (gate)
        {
            var was = Current;
            if (open.Count > 0)
                Leave(open[open.Count - 1]);
            foreach (var p in open)
            {
                p.Over = true;
                Plugins.GameEnded(p.G);
            }
            open.Clear();
            if (starting != null)
            {
                starting.Over = true;
                Plugins.GameEnded(starting.G);
                starting = null;
            }
            Nothing(was);
            Raise();
        }
    }

    static void Raise()
    {
        var c = Changed;
        if (c != null)
            Program.Try(() => c());
    }

    // Program names that would show the game is running
    static HashSet<string> Names(Game g)
    {
        var names = new HashSet<string>();
        Action<string> add = n =>
        {
            n = n.ToLowerInvariant();
            if (Program.Linux && n.Length > 15)
                n = n.Substring(0, 15); // Linux shortens process names
            names.Add(n);
        };
        Program.Try(() =>
        {
            var files = new List<string>();
            if (!string.IsNullOrEmpty(g.WatchExe))
                files.Add(g.WatchExe); // emulators: watch the emulator
            else if (g.Folder != null && Directory.Exists(g.Folder))
            {
                files.AddRange(Directory.EnumerateFiles(g.Folder, "*.exe", SearchOption.AllDirectories));
                if (Program.Linux)
                    files.AddRange(Directory.EnumerateFiles(g.Folder).Where(f => Path.GetExtension(f) == "" || f.EndsWith(".x86_64")));
            }
            else if (g.Target != null && File.Exists(g.Target))
                files.Add(g.Target);
            foreach (var f in files)
            {
                var name = Path.GetFileName(f);
                if (skip.Any(s => name.ToLowerInvariant().Contains(s)))
                    continue;
                add(Path.GetFileNameWithoutExtension(name));
                add(name);
            }
        });
        return names;
    }

    static readonly HashSet<int> boosted = new HashSet<int>();

    // True if any of the game's programs is running; also raises their priority if that's turned on
    static bool Running(Game g, HashSet<string> names)
    {
        if (names.Count == 0)
            return false;
        bool found = false;
        foreach (var p in Process.GetProcesses())
        {
            string n = null;
            try
            {
                n = p.ProcessName.ToLowerInvariant();
            }
            catch { }
            if (n != null && names.Contains(n) && FromGame(p, g))
            {
                found = true;
                Boost(p);
            }
            p.Dispose();
        }
        return found;
    }

    // A process whose name matches a game exe only counts if it actually runs from that game's folder.
    // This stops an unrelated or background process that merely shares a name from leaving the "now playing"
    // badge stuck on after the game has closed. If the path can't be read (access denied), trust the name.
    internal static bool FromGame(Process p, Game g)
    {
        if (Program.Linux)
            return true;
        try
        {
            string path = null;
            try
            {
                if (p.MainModule != null)
                    path = p.MainModule.FileName;
            }
            catch { }
            if (string.IsNullOrEmpty(path))
                return true; // can't see it: fall back to the name match
            path = path.ToLowerInvariant();
            if (!string.IsNullOrEmpty(g.Folder))
                return path.StartsWith(g.Folder.ToLowerInvariant());
            if (!string.IsNullOrEmpty(g.WatchExe))
                return path.EndsWith("\\" + g.WatchExe.ToLowerInvariant()) || path.Contains(g.WatchExe.ToLowerInvariant());
            if (!string.IsNullOrEmpty(g.Target))
                return path == g.Target.ToLowerInvariant();
            return true;
        }
        catch
        {
            return true;
        }
    }

    static void Boost(Process p)
    {
        if (Program.Linux || Settings.Priority == "Normal")
            return;
        lock (boosted)
        {
            if (boosted.Contains(p.Id))
                return;
            boosted.Add(p.Id);
        }
        // some games (often ones with anti-cheat) don't allow this; they're simply left as they are
        Program.Try(() => p.PriorityClass = Settings.Priority == "High" ? ProcessPriorityClass.High : ProcessPriorityClass.AboveNormal);
    }

    static void Watch(Play p)
    {
        try
        {
            var g = p.G;
            var names = p.Names = Names(g);
            lock (gate)
            {
                if (p.Over)
                    return;
                if (open.Count == 0)
                {
                    GameNames = names;
                    if (names.Count == 0)
                        Tell(g);
                }
            } // a game Netbeast has no way of seeing: taken at its word
            // wait up to 3 minutes for the game to start (sign-ins, first-time setup), and for as long as its launcher is updating it
            DateTime began = DateTime.UtcNow,
                quiet = began;
            DateTime? done = null;
            bool updated = false,
                again = false,
                raised = false,
                quit = false;
            int code = 0;
            while (!Running(g, names))
            {
                if (p.Over)
                    return;
                var now = DateTime.UtcNow;
                var w = GameUpdate.Check(g);
                if (w != null && w.What == LaunchWait.Kind.Updating)
                {
                    updated = true;
                    done = null;
                    quiet = now;
                }
                else if (w != null)
                {
                    if ((now - began).TotalMinutes < 20)
                        quiet = now;
                } // waiting its turn
                else if (updated && done == null)
                {
                    done = quiet = now;
                    names = p.Names = Names(g);
                    lock (gate)
                        if (Current == g)
                            GameNames = names;
                } // (an update can bring new program files)
                var steam = w == null || !w.Busy ? SteamLog.Read(g, p.Started) : null;
                if (steam != null && steam.Ended && (DateTime.Now - steam.EndedAt).TotalSeconds > 15)
                {
                    quit = true;
                    code = steam.Code;
                    break;
                } // Steam did start it, and it's gone
                if (steam != null && steam.Asking != null && (DateTime.Now - steam.AskingSince).TotalSeconds > 4)
                {
                    if (steam.Agreed)
                    {
                        if (!again)
                        {
                            again = true;
                            quiet = now;
                            Program.Try(() => MainForm.AskSteam(g));
                        }
                    } // you agreed, but Steam forgets to go on: ask it again, once
                    else
                    {
                        w = new LaunchWait { Game = g, What = LaunchWait.Kind.Asking };
                        if ((now - began).TotalMinutes < 20)
                            quiet = now;
                        if (!raised)
                        {
                            raised = true;
                            Program.Try(LauncherCloser.RaiseSteam);
                        }
                    }
                }
                if ((now - quiet).TotalMinutes > Patience)
                    break;
                if (w == null && done != null)
                    w = new LaunchWait { Game = g, What = LaunchWait.Kind.Done };
                else if (w == null && names.Count > 0 && (now - began).TotalSeconds > 25)
                    w = new LaunchWait { Game = g, What = LaunchWait.Kind.Slow };
                lock (gate)
                {
                    if (p.Over)
                        return;
                    if (w == null || !w.Busy || (now - began).TotalSeconds > 3)
                        SetWait(w);
                }
                Thread.Sleep(2000);
            }
            if (!Running(g, names))
            { // never saw it start: whatever was open before stays as it was
                lock (gate)
                {
                    if (p.Over)
                        return;
                    if (!quit && names.Count > 0)
                        PlayHistory.NotPlayed(g); // it never opened, so it wasn't played
                    Drop(null);
                    if (open.Count == 0)
                        Nothing(null);
                    else
                    {
                        Interlocked.Increment(ref session);
                        SetWait(null);
                    }
                    Raise();
                    if (names.Count > 0)
                        SetWait(
                            new LaunchWait
                            {
                                Game = g,
                                What = quit ? LaunchWait.Kind.Quit : LaunchWait.Kind.GaveUp,
                                Code = code,
                            }
                        );
                }
                return;
            }
            if (updated)
                p.Started = DateTime.Now; // the update isn't time played
            if (!Opened(p))
                return;
            Follow(p, names);
        }
        catch { }
    }

    // An open game, until it has been closed for about 4 seconds (or 3 minutes, when Play was pressed again: it may be on its way back)
    static void Follow(Play p, HashSet<string> names)
    {
        try
        {
            var g = p.G;
            var seen = DateTime.Now;
            for (int gone = 0; !p.Over && (gone < 2 || (DateTime.UtcNow - p.Again).TotalMinutes < Patience); )
            {
                Thread.Sleep(2000);
                if (Running(g, names))
                {
                    gone = 0;
                    seen = DateTime.Now;
                    p.Again = DateTime.MinValue;
                }
                else
                    gone++;
            }
            lock (gate)
                if (!p.Over && open.LastOrDefault() == p)
                    PerfReport.End(g, seen - p.Front);
            bool counted;
            lock (gate)
            {
                counted = p.Counted;
                p.Counted = true;
            }
            if (!counted)
                PlayHistory.Finished(g, seen - p.Started); // record time played, even if the banner was closed early
            bool byHand = p.Over;
            Closed(p);
            if (!byHand && ClosedByYou != g.Key && (seen - p.Started).TotalSeconds < 90)
                Program.Try(() =>
                { // open for a moment and closed with an error: say so
                    var s = SteamLog.Read(g, p.Started);
                    if (s != null && s.Ended && s.Code != 0)
                        lock (gate)
                            if (open.Count == 0 && starting == null)
                                SetWait(
                                    new LaunchWait
                                    {
                                        Game = g,
                                        What = LaunchWait.Kind.Quit,
                                        Code = s.Code,
                                    }
                                );
                });
            // some games start, hand over to their launcher and start again: one that closed this soon is looked for a little longer
            if (!byHand && (seen - p.Started).TotalMinutes < 2)
                for (int i = 0; i < Restart; i++)
                {
                    Thread.Sleep(2000);
                    lock (gate)
                        if (open.Any(x => x.G.Key == g.Key) || (starting != null && starting.G.Key == g.Key))
                            return;
                    if (Running(g, names))
                    {
                        var back = new Play
                        {
                            G = g,
                            Names = names,
                            Quiet = true,
                        };
                        if (Opened(back))
                            Follow(back, names);
                        return;
                    }
                }
            Discord.Announce(g, false); // post "Finished playing" to the Discord channel, if that's on
            StoreSaves.After(g); // its save to Epic's or GOG's cloud, when that's turned on
            Saves.AfterPlaying(g); // back up its saves, when that's turned on
        }
        catch { }
    }

    internal static int Restart = 45; // how often to look for a game that closed right after opening, every 2 seconds
    internal static double Patience = 3; // minutes to wait for a game to open
}

class NowPlayingBar : Control
{
    readonly System.Windows.Forms.Timer pulse = new System.Windows.Forms.Timer { Interval = 50 };
    RectangleF closeBox;
    bool overClose;

    public NowPlayingBar()
    {
        Dock = DockStyle.Top;
        Height = 84;
        DoubleBuffered = true;
        Visible = false;
        Padding = new Padding(22, 8, 22, 6);
        SetStyle(ControlStyles.ResizeRedraw, true);
        pulse.Tick += delegate
        {
            int want = PlayTracker.Resting ? 1000 : 50;
            if (pulse.Interval != want)
                pulse.Interval = want;
            Invalidate();
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            pulse.Dispose();
        base.Dispose(disposing);
    }

    public void Refresh2()
    {
        Visible = PlayTracker.Current != null;
        if (Visible)
            pulse.Start();
        else
            pulse.Stop();
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool over = closeBox.Contains(e.Location);
        if (over != overClose)
        {
            overClose = over;
            Cursor = over ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (closeBox.Contains(e.Location))
            PlayTracker.End();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Draw(e.Graphics);
        }
        catch { }
    }

    void Draw(Graphics g)
    {
        var game = PlayTracker.Current;
        var wait = PlayTracker.Wait;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Theme.Bg);
        if (game == null)
            return;
        var card = new RectangleF(22, 8, Width - 44, Height - 16);
        using (var shape = Theme.Round(card, 12))
        {
            using (var back = new LinearGradientBrush(card, Color.FromArgb(28, 70, 52), Color.FromArgb(30, 26, 60), 0f))
                g.FillPath(back, shape);
            using (var pen = new Pen(Color.FromArgb(120, 60, 220, 130)))
                g.DrawPath(pen, shape);
        }
        // cover thumbnail
        var thumb = new RectangleF(card.X + 10, card.Y + 6, 39, card.Height - 12);
        using (var p = Theme.Round(thumb, 6))
        {
            g.SetClip(p);
            if (game.Cover != null)
                g.DrawImage(game.Cover, thumb);
            else
            {
                using (var b = new LinearGradientBrush(thumb, Theme.StoreColor(game.Store), Theme.Panel, 90f))
                    g.FillRectangle(b, thumb);
                if (game.Logo != null)
                    g.DrawImage(game.Logo, thumb.X + 4, thumb.Y + thumb.Height / 2 - 15, 31, 31);
                else
                    using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(game.Name.Substring(0, 1).ToUpper(), Theme.Font(14, FontStyle.Bold), Brushes.White, thumb, mid);
            }
            g.ResetClip();
        }
        // pulsing "now playing"
        float x = thumb.Right + 16;
        double wave = (Math.Sin(Environment.TickCount / 180.0) + 1) / 2;
        var green = Color.FromArgb(70, 230, 140);
        using (var glow = new SolidBrush(Color.FromArgb((int)(60 + 80 * wave), green)))
            g.FillEllipse(glow, x - 3, card.Y + 13, 14, 14);
        using (var dot = new SolidBrush(green))
            g.FillEllipse(dot, x + 1, card.Y + 17, 6, 6);
        using (var b = new SolidBrush(green))
            g.DrawString(
                Lang.T(
                    PlayTracker.Detected ? "NOW PLAYING"
                    : wait != null ? wait.Word
                    : "STARTING\u2026"
                ),
                Theme.Font(8.5f, FontStyle.Bold),
                b,
                x + 14,
                card.Y + 11
            );
        using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString(
                game.Name,
                Theme.Font(14, FontStyle.Bold),
                Brushes.White,
                new RectangleF(x - 2, card.Y + 28, card.Right - x - 240, 28),
                fmt
            );

        // right side: time played, store, close
        var span = DateTime.Now - PlayTracker.Started;
        string time =
            span.TotalHours >= 1
                ? (int)span.TotalHours + "h " + span.Minutes + "m"
                : span.Minutes + "m " + span.Seconds.ToString("00") + "s";
        using (var right = new StringFormat { Alignment = StringAlignment.Far })
        {
            using (var dim = new SolidBrush(Color.FromArgb(200, 210, 225)))
                g.DrawString(
                    Lang.T(PlayTracker.Detected ? "Playing for" : "Launched"),
                    Theme.Font(8.5f),
                    dim,
                    card.Right - 52,
                    card.Y + 14,
                    right
                );
            g.DrawString(time, Theme.Font(13, FontStyle.Bold), Brushes.White, card.Right - 52, card.Y + 30, right);
        }
        closeBox = new RectangleF(card.Right - 40, card.Y + card.Height / 2 - 14, 28, 28);
        using (var b = new SolidBrush(overClose ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(30, 255, 255, 255)))
            g.FillEllipse(b, closeBox);
        using (var pen = new Pen(Color.White, 2))
        {
            g.DrawLine(pen, closeBox.X + 9, closeBox.Y + 9, closeBox.Right - 9, closeBox.Bottom - 9);
            g.DrawLine(pen, closeBox.Right - 9, closeBox.Y + 9, closeBox.X + 9, closeBox.Bottom - 9);
        }
    }
}
