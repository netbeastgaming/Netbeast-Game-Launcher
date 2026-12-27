// Netbeast - the main window: starting, stopping and closing games
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
{
    // Closes a game (the one running, when g is null): asked to quit first, as if you closed its window; stopped after 10 seconds if still running
    // "Close game launchers" button: shuts down every open launcher (Steam, Epic, EA, Ubisoft, Battle.net, Rockstar, GOG)
    void CloseLaunchers()
    {
        Sfx.Select();
        if (!LauncherCloser.AnyOpen())
        {
            status.Text = "No game launchers are open.";
            return;
        }
        if (
            MessageBox.Show(
                this,
                "Close all open game launchers (Steam, Epic, EA, Ubisoft, Battle.net, Rockstar and GOG)?\n\nAny downloads or updates in progress will be interrupted. Steam stays open if a Steam game is still running.",
                "Close game launchers",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            ) != DialogResult.Yes
        )
            return;
        status.Text = "Closing game launchers\u2026";
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                int n = LauncherCloser.CloseAll();
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                    status.Text =
                                        n == 0 ? "No launchers were closed."
                                        : n == 1 ? "Closed 1 launcher."
                                        : "Closed " + n + " launchers."
                            )
                        )
                );
            }
        );
    }

    void CloseGame(Game g)
    {
        CloseGame(g, true);
    }

    void CloseGame(Game g, bool voice)
    {
        var mic = voice ? "\uD83C\uDFA4 " : "";
        var target = g ?? PlayTracker.Current ?? FpsWatch.RunningGame();
        if (target == null)
        {
            status.Text = mic + "No game is running";
            return;
        }
        var procs = FpsWatch.Processes(
            target,
            PlayTracker.Current != null && PlayTracker.Current.Name == target.Name ? PlayTracker.GameNames : null
        );
        foreach (var p in procs.Where(p => !PlayTracker.FromGame(p, target)).ToList())
        {
            procs.Remove(p);
            p.Dispose();
        } // (only shares a name with it)
        if (procs.Count == 0)
        {
            status.Text = mic + target.Name + " isn't running";
            return;
        }
        status.Text = mic + "Closing " + target.Name + "\u2026";
        PlayTracker.ClosedByYou = target.Key;
        if (voice && !Visible)
            Program.Try(() => tray.ShowBalloonTip(2500, "Closing " + target.Name, "You asked for it by voice.", ToolTipIcon.Info));
        foreach (var p in procs)
        {
            var q = p;
            Program.Try(() => q.CloseMainWindow());
        }
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                var until = DateTime.Now.AddSeconds(10);
                while (
                    DateTime.Now < until
                    && procs.Any(p =>
                    {
                        try
                        {
                            return !p.HasExited;
                        }
                        catch
                        {
                            return false;
                        }
                    })
                )
                    Thread.Sleep(250);
                foreach (var p in procs)
                {
                    Program.Try(() =>
                    {
                        if (!p.HasExited)
                            p.Kill();
                    });
                    p.Dispose();
                }
            }
        );
    }

    // the game's own arguments plus any custom extra arguments the user set (when no alternate program is configured)
    static string ArgsFor(Game g)
    {
        var lo = LaunchOpts.Get(g);
        var extra = lo != null && string.IsNullOrEmpty(lo.Exe) ? (lo.Args ?? "").Trim() : "";
        var baseArgs = g.Args ?? "";
        return string.IsNullOrEmpty(extra) ? baseArgs : (baseArgs + " " + extra).Trim();
    }

    // A click on a cover: plays the game, or stops it when it's on its way or open. (A double-click must not start it and stop it again.)
    DateTime playedAt = DateTime.MinValue,
        clickedAt = DateTime.MinValue;

    // The second half of a double-click on Play, which must not stop the game again: it comes within about half a second of the
    // first click, or (when starting kept the window busy) straight after the window answers again. A click after that is meant.
    internal static bool StrayClick(double sinceClick, double sinceStarted)
    {
        return sinceClick < 600 || sinceStarted < 300;
    }

    void PlayOrStop(Game g)
    {
        PlayOrStop(g, false);
    }

    void PlayOrStop(Game g, bool sure)
    {
        if (!PlayTracker.On(g))
        {
            clickedAt = DateTime.UtcNow;
            Play(g);
            playedAt = DateTime.UtcNow;
            return;
        }
        var t = DateTime.UtcNow;
        if (!sure && StrayClick((t - clickedAt).TotalMilliseconds, (t - playedAt).TotalMilliseconds))
            return;
        hoverWait.Stop();
        HoverCard.HideNow();
        if (PlayTracker.Starting(g) && StopLaunch(g))
            return;
        if (
            MessageBox.Show(
                this,
                "Close " + g.Name + "?\n\nAnything you haven't saved in the game will be lost.",
                "Close game",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2
            ) == DialogResult.Yes
        )
            CloseGame(g, false);
    }

    // Never mind: the game that's being started. Closed again if it still shows up. False when it's already open.
    public bool StopLaunch(Game g)
    {
        if (!PlayTracker.Cancel(g))
            return false;
        Sfx.Select();
        status.Text = "Stopped " + g.Name + ".";
        LauncherCloser.NeverMind(g); // its launcher goes too, when nothing else needs it
        LaunchStop.Watch(
            g,
            closed =>
            {
                if (closed)
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (!PlayTracker.On(g))
                                            status.Text = g.Name + " opened anyway, so Netbeast closed it.";
                                    }
                                )
                            )
                    );
            }
        );
        return true;
    }

    public void PlayNow(Game g)
    {
        if (!PlayTracker.On(g))
            Play(g);
    }

    // Once a second while something installs
    void InstallChanged(Install j)
    {
        if (IsDisposed)
            return;
        bool done = j.Now == Install.State.Done;
        foreach (var c in grid.Controls)
        {
            var t = c as GameTile;
            if (t != null && t.Game.Key == j.Game.Key)
                t.Invalidate();
        }
        if (j.Now == Install.State.Failed)
            status.Text = j.Game.Name + ": " + j.Note;
        if (!done || j.Dropped)
        {
            if (done)
            {
                status.Text = (j.Move ? "Cancelled moving " : "Cancelled installing ") + j.Game.Name + ".";
                Rescan(true);
            }
            return;
        }
        if (j.Percent != 100)
        {
            Rescan(true);
            return;
        }
        var what =
            j.Game.Name
            + (
                j.Move ? " is moved"
                : j.Update ? " is up to date"
                : " is installed"
            );
        status.Text = what + ".";
        if (!Visible || WindowState == FormWindowState.Minimized || LaunchNotice.Hidden(this))
            Program.Try(() => tray.ShowBalloonTip(6000, what, "You can play it from Netbeast.", ToolTipIcon.Info));
        Rescan(true);
    }

    void Play(Game g)
    {
        hoverWait.Stop();
        HoverCard.HideNow();
        var coming = Installs.For(g);
        if (coming != null && !Installs.Untouched(coming))
        {
            Sfx.Select();
            if (InstallWindow.Open(this, g))
                AskLauncher(g);
            return;
        } // on its way: how far it is
        if (
            g.NotInstalled
            && (!Program.Linux || g.Store == "Epic")
            && (
                (g.Store == "Epic" && EpicAccount.SignedIn && !string.IsNullOrEmpty(g.EpicNs))
                || (g.Store == "Amazon" && AmazonAccount.SignedIn)
                || (g.Store == "Steam" && Library.SteamRoot != null && StoreIcons.LauncherExe("Steam") != null)
            )
        )
        { // from Netbeast itself
            Sfx.Select();
            if (InstallWindow.Open(this, g))
                AskLauncher(g);
            return;
        }
        if (g.NotInstalled && g.Store != "GOG")
        {
            AskLauncher(g);
            return;
        }
        if (g.NotInstalled)
        { // owned on GOG but not installed here: download and install it right inside Netbeast (DRM-free, no Galaxy)
            Sfx.Select();
            if (GogAccount.SignedIn)
            {
                if (GogInstallWindow.Open(this, g))
                {
                    status.Text = g.Name + " installed.";
                    Rescan(true);
                }
                return;
            }
            Program.Try(() => Program.Open(g.Target)); // not signed in: fall back to the GOG page
            status.Text = "Opening " + g.Name + " on GOG\u2026";
            return;
        }
        Sfx.Launch();
        using (var a = new LaunchAnimation(g))
            a.ShowDialog(this);
        // custom launch: run an alternate program (mod loader / config tool / different exe) in place of the game
        var lo = LaunchOpts.Get(g);
        if (!Program.Linux && lo != null && !string.IsNullOrEmpty(lo.Exe) && File.Exists(lo.Exe))
        {
            try
            {
                var wd = !string.IsNullOrEmpty(lo.Dir) && Directory.Exists(lo.Dir) ? lo.Dir : Path.GetDirectoryName(lo.Exe);
                Outside.Start(new ProcessStartInfo(lo.Exe, lo.Args ?? "") { UseShellExecute = true, WorkingDirectory = wd ?? "" });
                status.Text = "Started " + g.Name + " (custom)";
                PlayTracker.Begin(g);
                return;
            }
            catch (Exception x)
            {
                status.Text = "Couldn't run the custom program: " + x.Message;
                return;
            }
        }
        if (LinuxGames.Has(g))
        { // installed by Netbeast on Linux: through Proton or Wine
            status.Text = "Starting " + g.Name + "\u2026 (the first time takes longer)";
            PlayTracker.Begin(g);
            var more = lo != null && string.IsNullOrEmpty(lo.Exe) ? lo.Args ?? "" : "";
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    string bad = null;
                    try
                    {
                        LinuxGames.Start(g, more);
                    }
                    catch (Exception x)
                    {
                        bad = x.Message;
                    }
                    ui.Post(
                        delegate
                        {
                            if (IsDisposed)
                                return;
                            if (bad == null)
                            {
                                status.Text = "Started " + g.Name;
                                return;
                            }
                            PlayTracker.Cancel(g);
                            status.Text = g.Name + " didn\u2019t start.";
                            MessageBox.Show(this, bad, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        },
                        null
                    );
                }
            );
            return;
        }
        if (EpicLaunch.CanTry(g))
        {
            PlayEpic(g);
            return;
        }
        if (g.Store == "GOG" && g.DirectExe != null && File.Exists(g.DirectExe) && StoreSaves.On(g))
        {
            SavesFirst(
                g,
                () =>
                {
                    if (!PlayDirect(g))
                        PlayByLauncher(g);
                }
            );
            return;
        }
        if (PlayDirect(g))
            return;
        PlayByLauncher(g);
    }

    // Its save from the store's cloud first, when that's turned on
    readonly HashSet<string> fetching = new HashSet<string>();

    bool SavesReady(Game g)
    { // (in the background)
        return StoreSaves.Before(
            g,
            (x, here, cloud) =>
            {
                var p = StoreSaves.Pick.Cancel;
                ui.Send(
                    delegate
                    {
                        if (!IsDisposed)
                            p = StoreSaveAsk.Ask(this, x, here, cloud);
                    },
                    null
                );
                return p;
            }
        );
    }

    void SavesFirst(Game g, Action go)
    {
        if (!fetching.Add(g.Key))
            return; // pressed Play again while it's busy
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                bool ok = true;
                try
                {
                    ok = SavesReady(g);
                }
                catch { }
                ui.Post(
                    delegate
                    {
                        fetching.Remove(g.Key);
                        if (IsDisposed)
                            return;
                        if (ok)
                            go();
                        else
                            status.Text = g.Name + " wasn\u2019t started.";
                    },
                    null
                );
            }
        );
    }

    void PlayByLauncher(Game g)
    {
        if (g.Store == "Steam" && LauncherCloser.ViaUbisoft(g) && !LauncherCloser.IsOpen("Ubisoft"))
        { // one of Ubisoft's: Ubisoft Connect first, then Steam
            status.Text = "Opening Ubisoft Connect for " + g.Name + "\u2026";
            PlayTracker.Begin(g);
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    string problem = null;
                    if (!LauncherCloser.UbisoftFirst(g, () => PlayTracker.On(g)))
                        return;
                    try
                    {
                        AskSteam(g);
                        LauncherCloser.Watch(g);
                        LauncherCloser.Minimize(g);
                    }
                    catch (Exception x)
                    {
                        problem = x.Message;
                    }
                    ui.Post(
                        delegate
                        {
                            if (problem == null)
                                status.Text = "Started " + g.Name;
                            else
                            {
                                PlayTracker.Cancel(g);
                                MessageBox.Show(this, problem, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        },
                        null
                    );
                }
            );
            return;
        }
        try
        {
            var dir = File.Exists(g.Target) ? Path.GetDirectoryName(g.Target) : null;
            if (Program.Linux)
            {
                if (g.Target.Contains("://"))
                    Program.Open(g.Target); // steam:// and heroic:// links
                else if (g.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) // Windows game added by hand
                    Process.Start(
                        new ProcessStartInfo("wine", "\"" + g.Target + "\" " + ArgsFor(g))
                        {
                            UseShellExecute = false,
                            WorkingDirectory = dir ?? "",
                        }
                    );
                else
                    Process.Start(new ProcessStartInfo(g.Target, ArgsFor(g)) { UseShellExecute = false, WorkingDirectory = dir ?? "" });
            }
            else
            {
                var p = new ProcessStartInfo(g.Target, ArgsFor(g)) { UseShellExecute = true };
                if (dir != null)
                    p.WorkingDirectory = dir;
                Outside.Start(p);
            }
            status.Text = "Started " + g.Name;
            PlayTracker.Begin(g);
            LauncherCloser.Watch(g);
            LauncherCloser.WatchUbisoft(g);
            LauncherCloser.Minimize(g);
        }
        catch (Exception x)
        {
            MessageBox.Show(this, x.Message, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // launched, but its launcher is updating it (or it's slow to open): say so
    void WaitChanged()
    {
        if (IsDisposed)
            return;
        var w = PlayTracker.Wait;
        LaunchNotice.Sync(PlayTracker.Session, w, this);
        if (w != null && w.What == LaunchWait.Kind.GaveUp)
            status.Text = w.Game.Name + " hasn't opened. " + w.Text;
        if (w != null && w.What == LaunchWait.Kind.Quit)
            status.Text = w.Game.Name + " closed by itself. " + w.Text;
        var g = PlayTracker.Current;
        if (g == null)
            return;
        nowPlaying.Invalidate();
        var tip =
            Program.AppName
            + " \u2014 "
            + (
                w != null && w.Busy
                    ? w.Word.ToLowerInvariant() + ": " + w.Game.Name
                    : (PlayTracker.Detected ? "playing " : "starting ") + g.Name
            );
        tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "..." : tip;
        foreach (var c in grid.Controls.Cast<Control>().Concat(recentFlow != null ? recentFlow.Controls.Cast<Control>() : new Control[0]))
        {
            var t = c as GameTile;
            if (t == null || t.Game == g || t.Game == PlayTracker.Pending || (w != null && t.Game == w.Game))
                c.Invalidate();
        }
    }

    Game heroSkips;

    void PlayChanged()
    {
        if (IsDisposed)
            return;
        var g = PlayTracker.Current;
        nowPlaying.Refresh2();
        Text = Program.AppName + " " + Program.Version + (g != null ? "  \u2014  Playing " + g.Name : "");
        var tip = g != null ? Program.AppName + " \u2014 playing " + g.Name : Program.AppName;
        tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "..." : tip;
        foreach (Control c in grid.Controls)
        {
            c.Invalidate();
            var t = c as GameTile;
            if (t != null && (!Settings.HoverCard || Settings.Minimal))
                tips.SetToolTip(t, TipFor(t.Game));
        }
        if (heroSkips != PlayTracker.Current && recentFlow != null)
            FillRecent();
        if (recentFlow != null)
            foreach (Control c in recentFlow.Controls)
                c.Invalidate(); // the "Jump back in" strip shows the same badge
    }

    // Starts an Epic game straight from its program file; falls back to the Epic launcher if that's not possible
    // Starts the game's own program when Netbeast knows it (GOG games from Heroic, starred Steam games)
    bool PlayDirect(Game g)
    {
        if (Program.Linux || g.DirectExe == null || !File.Exists(g.DirectExe))
            return false;
        if (g.Store == "Steam" && !Settings.SteamDirect)
            return false;
        try
        {
            var lo = LaunchOpts.Get(g);
            var da = (g.DirectArgs ?? "");
            if (lo != null && string.IsNullOrEmpty(lo.Exe) && !string.IsNullOrEmpty(lo.Args))
                da = (da + " " + lo.Args).Trim(); // custom extra arguments
            var p = new ProcessStartInfo(g.DirectExe, da)
            {
                UseShellExecute = false,
                WorkingDirectory = g.DirectDir != null && Directory.Exists(g.DirectDir) ? g.DirectDir : Path.GetDirectoryName(g.DirectExe),
            };
            if (g.Store == "Amazon")
                AmazonGames.Around(p, g);
            if (g.Store == "Steam")
                p.EnvironmentVariables["SteamAppId"] = g.AppId; // lets a game that does look for Steam find its own entry
            Outside.Start(p);
        }
        catch
        {
            return false;
        } // fall back to the launcher
        status.Text =
            "Started "
            + g.Name
            + (
                g.Store == "Steam" ? " without Steam"
                : g.Target != null && g.Target.StartsWith("heroic://") ? " without a launcher"
                : ""
            );
        PlayTracker.Begin(g);
        StoreSaves.Started(g);
        return true;
    }

    void PlayEpic(Game g)
    {
        if (StoreSaves.On(g))
            SavesFirst(g, () => StartEpic(g));
        else
            StartEpic(g);
    }

    void StartEpic(Game g)
    {
        status.Text = "Starting " + g.Name + " without the Epic launcher\u2026";
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                string reason = null;
                ProcessStartInfo start = null;
                LauncherCloser.UbisoftFirst(g, () => true); // (one of Ubisoft's games: Ubisoft Connect goes first)
                try
                {
                    start = EpicLaunch.Prepare(g, out reason);
                }
                catch (Exception x)
                {
                    reason = x.Message;
                }
                ui.Post(
                    delegate
                    {
                        if (start != null)
                        {
                            try
                            {
                                Outside.Start(start);
                                status.Text = "Started " + g.Name + " without the Epic launcher";
                                PlayTracker.Begin(g);
                                StoreSaves.Started(g);
                                return;
                            }
                            catch (Exception x)
                            {
                                reason = x.Message;
                            }
                        }
                        try
                        {
                            // Epic has no record of this game, so it opens its install window: nothing is starting, and that window has to stay up
                            if (
                                !g.Target.StartsWith("heroic://")
                                && string.IsNullOrEmpty(g.EpicFile)
                                && !g.AppId.Equals("Fortnite", StringComparison.OrdinalIgnoreCase)
                            )
                            {
                                LauncherCloser.LetItShow(15);
                                Outside.Start(new ProcessStartInfo(g.Target) { UseShellExecute = true });
                                status.Text =
                                    "Epic doesn\u2019t know "
                                    + g.Name
                                    + " is on this PC. To keep its files, choose "
                                    + (Path.GetDirectoryName((g.Folder ?? "").TrimEnd('\\')) ?? "its folder")
                                    + " as the place to install."
                                    + (reason != null ? " (" + reason + ")" : "");
                                return;
                            }
                            Outside.Start(new ProcessStartInfo(g.Target) { UseShellExecute = true });
                            status.Text =
                                "Started "
                                + g.Name
                                + (g.Target.StartsWith("heroic://") ? " through Heroic" : " with the Epic launcher")
                                + (reason != null ? " \u2014 " + reason : "");
                            PlayTracker.Begin(g);
                            LauncherCloser.Watch(g);
                            LauncherCloser.Minimize(g);
                        }
                        catch (Exception x)
                        {
                            MessageBox.Show(this, x.Message, "Couldn't start " + g.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    },
                    null
                );
            }
        );
    }
}
