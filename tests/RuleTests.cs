// Hot keys, version numbers, and which launchers may be closed while a game runs
using System;
using System.Linq;
using System.Windows.Forms;

static class RuleTests
{
    static Game From(string store)
    {
        return new Game
        {
            Store = store,
            Name = "x",
            Target = "x",
        };
    }

    public static void Run()
    {
        Check.AsWindows();
        Keys();
        Versions();
        Launchers();
        XboxMicrophone();
        GogFriendsList();
        ReviewScores();
        CoversThatMove();
        OneWatchPerGame();
        SpotifyTriedAgain();
        StoppedStartIsNotPlayed();
        KeysInOnePlace();
        FramesKeptReady();
        UndoLastPlay();
        StopRightAway();
        ChatInThePanel();
        PadForThePage();
        BridgeSaysWhatHappened();
        DiscordOnLinux();
        LinuxDisplayAndKeys();
        LinuxOverlayIsMangoHud();
        SaysOnceWhenUpdated();
        TimeToFinish();
        GenresFromSteam();
    }

    static void LinuxDisplayAndKeys()
    {
        string text =
            "Screen 0: minimum 320 x 200, current 4480 x 1440, maximum 16384 x 16384\nHDMI-0 connected 1920x1080+2560+0 (normal left inverted) 527mm x 296mm\n   1920x1080     60.00*+  59.94\nDP-0 connected primary 2560x1440+0+0 (normal left inverted right x axis y axis) 597mm x 336mm\n   2560x1440     59.95 + 143.97*  120.00\n   1920x1080     60.00    59.94    50.00\n   1920x1080i    60.00\n   640x480       59.94\nDP-1 disconnected (normal left inverted right x axis y axis)\n";
        string screen;
        Display.Mode now;
        var rates = new System.Collections.Generic.Dictionary<string, string>();
        var modes = Display.ParseXrandr(text, out screen, out now, rates);
        Check.That(
            "xrandr: the primary screen is the one read, with the mode it is in",
            screen == "DP-0" && now != null && now.ToString() == "2560x1440@144" && rates["*"] == "143.97"
        );
        Check.That(
            "xrandr: modes come largest and fastest first, two rates that round the same count once, interlaced ones are left out",
            string.Join(" ", modes.Select(m => m.ToString()).ToArray())
                == "2560x1440@144 2560x1440@120 2560x1440@60 1920x1080@60 1920x1080@50 640x480@60"
                && rates["2560x1440@60"] == "59.95"
                && rates["1920x1080@60"] == "60.00"
        );
        Check.That(
            "xrandr: with no primary the first connected screen is read; no screen or no xrandr gives nothing",
            Display
                .ParseXrandr(text.Replace(" primary", ""), out screen, out now, new System.Collections.Generic.Dictionary<string, string>())
                .Count == 1
                && screen == "HDMI-0"
                && Display.ParseXrandr(null, out screen, out now, rates).Count == 0
                && screen == null
        );
        Check.That(
            "the search key's X names: letters, digits, Space, F keys; Ctrl, Alt and Shift as X counts them",
            XKeys.Keysym(System.Windows.Forms.Keys.G) == 'g'
                && XKeys.Keysym(System.Windows.Forms.Keys.D7) == '7'
                && XKeys.Keysym(System.Windows.Forms.Keys.Space) == 0x20
                && XKeys.Keysym(System.Windows.Forms.Keys.F5) == 0xFFC2
                && XKeys.Keysym(System.Windows.Forms.Keys.Oem1) == 0
                && XKeys.Modifiers(3) == 12
                && XKeys.Modifiers(6) == 5
        );
    }

    static void LinuxOverlayIsMangoHud()
    {
        bool was = Settings.Overlay;
        Settings.Overlay = false;
        var off = LinuxGames.Hud(new System.Diagnostics.ProcessStartInfo("x"));
        Settings.Overlay = true;
        var on = LinuxGames.Hud(new System.Diagnostics.ProcessStartInfo("x"));
        Settings.Overlay = was;
        Check.That(
            "on Linux the overlay switch asks MangoHud to draw over a game Netbeast starts, and only when it is on",
            !off.EnvironmentVariables.ContainsKey("MANGOHUD") && on.EnvironmentVariables["MANGOHUD"] == "1"
        );
    }

    static void SaysOnceWhenUpdated()
    {
        Check.That(
            "after an update it says so: a newer version than the last one seen, or an install from before Netbeast kept track",
            UpdatePopup.IsNewer("1.5.3", "1.5.4", false)
                && UpdatePopup.IsNewer("", "1.5.4", false)
                && UpdatePopup.IsNewer("1.5.9", "1.5.10", false)
        );
        Check.That(
            "never on the very first start, the same version again, or after going back to an older one",
            !UpdatePopup.IsNewer("", "1.5.4", true)
                && !UpdatePopup.IsNewer("1.5.4", "1.5.4", false)
                && !UpdatePopup.IsNewer("1.5.4", "1.5.3", false)
                && !UpdatePopup.IsNewer("junk", "1.5.4", false)
        );
        Check.That(
            "the page it opens is that version's release",
            UpdatePopup.ReleasePage("1.5.4") == "https://github.com/netbeastgaming/Netbeast-Game-Launcher/releases/tag/V1.5.4"
        );
    }

    static void TimeToFinish()
    {
        var g = new IgdbGame();
        Igdb.ReadTime("[{\"id\":7,\"normally\":43200,\"completely\":136800}]", g);
        Check.That(
            "how long a game takes: IGDB's seconds become hours, the main story and everything",
            g.MainHours == 12 && g.FullHours == 38 && Igdb.TimeLine(g) == "Time to finish:  about 12 hours (38 hours for everything)"
        );
        Check.That(
            "only one time known, or both the same: said once; a very short game is an hour",
            Igdb.TimeLine(new IgdbGame { MainHours = 9.6, FullHours = 10.2 }) == "Time to finish:  about 10 hours"
                && Igdb.TimeLine(new IgdbGame { FullHours = 20 }) == "Time to finish:  about 20 hours for everything"
                && Igdb.TimeLine(new IgdbGame { MainHours = 0.3 }) == "Time to finish:  about 1 hour"
        );
        var none = new IgdbGame();
        Igdb.ReadTime("[]", none);
        Check.That("nothing known: no line at all", Igdb.TimeLine(none) == null);
    }

    static void GenresFromSteam()
    {
        string json =
            "{\"730\":{\"success\":true,\"data\":{\"genres\":[{\"id\":\"1\",\"description\":\"Action\"},{\"id\":\"37\",\"description\":\"Free To Play\"},{\"id\":\"3\",\"description\":\"RPG\"},{\"id\":\"23\",\"description\":\"Indie\"},{\"id\":\"1\",\"description\":\"Action\"}]}}}";
        var found = Genres.Read(json, "730");
        Check.That(
            "genres: Steam's list for the game, each once, without the labels that say how it's sold",
            found != null && string.Join("|", found.ToArray()) == "Action|RPG"
        );
        Check.That(
            "a game Steam has nothing on has no genres; an answer about another game, or no answer, isn't one",
            Genres.Read("{\"5\":{\"success\":false}}", "5").Count == 0
                && Genres.Read(json, "731") == null
                && Genres.Read("[]", "730") == null
        );
    }

    static void DiscordOnLinux()
    {
        var all = Discord.LinuxSockets("/run/user/1000", "/var/tmp");
        Check.That(
            "Discord on Linux is looked for in the run folder first, then its Flatpak and Snap folders, then the temporary folders",
            all[0] == "/run/user/1000/discord-ipc-0"
                && all[9] == "/run/user/1000/discord-ipc-9"
                && all[10] == "/run/user/1000/app/com.discordapp.Discord/discord-ipc-0"
                && all[20] == "/run/user/1000/snap.discord/discord-ipc-0"
                && all[30] == "/var/tmp/discord-ipc-0"
                && all[40] == "/tmp/discord-ipc-0"
                && all.Count == 50
        );
        Check.That(
            "without a run folder only the temporary folder is tried, each place once",
            Discord.LinuxSockets(null, "/tmp").Count == 10 && Discord.LinuxSockets("", "")[0] == "/tmp/discord-ipc-0"
        );
    }

    static void BridgeSaysWhatHappened()
    {
        Check.That(
            "a link that was up and went is said as disconnected, whatever way it went",
            XboxMic.TroubleAfter("link disconnected", true, null) == "dropped"
                && XboxMic.TroubleAfter("link closed", true, null) == "dropped"
                && XboxMic.TroubleAfter("link failed", true, null) == "dropped"
        );
        Check.That(
            "one that never came up is blocked, and connecting says nothing new",
            XboxMic.TroubleAfter("link failed", false, null) == "no link"
                && XboxMic.TroubleAfter("link connecting", false, "stuck") == "stuck"
        );
        Check.That(
            "connected, or trying again after a drop, there's nothing to say",
            XboxMic.TroubleAfter("link connected", false, "dropped") == null
                && XboxMic.TroubleAfter("link connecting", false, "dropped") == null
        );
        Check.That(
            "a link that dropped by itself is tried again only when that's ticked",
            XboxMic.RetryAfter("link disconnected", true, true)
                && XboxMic.RetryAfter("link failed", true, true)
                && !XboxMic.RetryAfter("link disconnected", true, false)
        );
        Check.That(
            "one you ended, or that never came up, is left alone",
            !XboxMic.RetryAfter("link closed", true, true) && !XboxMic.RetryAfter("link failed", false, true)
        );
        Check.That(
            "three tries, each waiting longer, then no more",
            XboxMic.RetryWait(0) == 8000 && XboxMic.RetryWait(1) == 30000 && XboxMic.RetryWait(2) == 60000 && XboxMic.RetryWait(3) < 0
        );
        Check.That(
            "how long a link lasted reads as a person would say it",
            XboxMic.Lasted(TimeSpan.FromSeconds(40)) == "40 s"
                && XboxMic.Lasted(TimeSpan.FromMinutes(14.5)) == "14 min"
                && XboxMic.Lasted(TimeSpan.FromMinutes(125)) == "2 h 5 min"
        );
        Check.That(
            "the processor share is of all cores, as Task Manager shows it",
            XboxMic.Share(12, 60, 16) == "1.3%" && XboxMic.Share(5, 0, 8) == "0.0%" && XboxMic.Share(999, 10, 2) == "100.0%"
        );
        var all = new System.Collections.Generic.List<MemoryUse.Proc>
        {
            new MemoryUse.Proc
            {
                Id = 10,
                Parent = 1,
                Busy = 20000000,
            },
            new MemoryUse.Proc
            {
                Id = 11,
                Parent = 10,
                Busy = 10000000,
            },
            new MemoryUse.Proc
            {
                Id = 12,
                Parent = 3,
                Busy = 990000000,
            },
        };
        Check.That("a page's processor time is its browser's and that one's helpers, nobody else's", MemoryUse.PageSeconds(all, 10) == 3);
    }

    static void PadForThePage()
    {
        Check.That(
            "the controller is told to the Xbox page in the order a page knows: A first, the Xbox button last",
            Gamepad.WireOf(0x1000, 0, 0, 0, 0, 0, 0) == "pad:1,0,0,0,0,0,0"
                && Gamepad.WireOf(0x0400, 0, 0, 0, 0, 0, 0) == "pad:65536,0,0,0,0,0,0"
        );
        Check.That(
            "triggers count as pressed from a light pull, and keep how far they're pulled",
            Gamepad.WireOf(0, 29, 255, 0, 0, 0, 0) == "pad:128,29,255,0,0,0,0"
        );
        Check.That(
            "stick up is below zero for a page, left stays left",
            Gamepad.WireOf(0, 0, 0, -32768, 32767, 0, -100) == "pad:0,0,0,-32768,-32767,0,100"
        );
        Check.That(
            "d-pad, shoulders, sticks pressed, View and Menu each have their place",
            Gamepad.WireOf(0x0001 | 0x0008 | 0x0100 | 0x0200 | 0x0040 | 0x0080 | 0x0020 | 0x0010, 0, 0, 0, 0, 0, 0)
                == "pad:" + (1 << 12 | 1 << 15 | 1 << 4 | 1 << 5 | 1 << 10 | 1 << 11 | 1 << 8 | 1 << 9) + ",0,0,0,0,0,0"
        );
    }

    static void ChatInThePanel()
    {
        Check.That(
            "Steam's web chat is shown smaller in the narrow friends panel, so all of it fits",
            Math.Abs(SteamBrowser.Zoom(364, true) - 364 / 460.0) < 0.001 && SteamBrowser.Zoom(200, true) == 0.6
        );
        Check.That(
            "the friends panel is wide enough for Steam's chat window while a chat is open (Steam won't go under 400)",
            FriendsPanel.WidthFor(400, 16) == 416 && FriendsPanel.WidthFor(300, 16) == 380 && FriendsPanel.WidthFor(5000, 16) == 716
        );
        Check.That(
            "and at its own size in a wide place, or in a window",
            SteamBrowser.Zoom(600, true) == 1 && SteamBrowser.Zoom(364, false) == 1 && SteamBrowser.Zoom(0, true) == 1
        );
    }

    static void StopRightAway()
    {
        Check.That(
            "the second half of a double-click on Play doesn't stop the game",
            MainForm.StrayClick(300, 280) && MainForm.StrayClick(2500, 20)
        );
        Check.That(
            "a click after that does, also when starting kept the window busy for a while",
            !MainForm.StrayClick(700, 650) && !MainForm.StrayClick(2600, 400)
        );
    }

    static void UndoLastPlay()
    {
        var old = new DateTime(2022, 11, 15, 20, 0, 0);
        var g = new Game
        {
            Store = "Steam",
            AppId = "t-undo",
            Name = "Undo me",
            LastPlayed = old,
        };
        Check.That("nothing to undo for a game that wasn't played from here", !PlayHistory.CanUndo(g) && !PlayHistory.UndoLast(g));
        PlayHistory.Started(g);
        PlayHistory.Opened(g);
        PlayHistory.Finished(g, TimeSpan.FromMinutes(12));
        var day = PlayHistory.DaysFrom(DateTime.Today);
        Check.That(
            "played: counted, and it can be undone",
            g.LastPlayed.Value > old && g.OwnMinutes >= 12 && PlayHistory.CanUndo(g) && day[DateTime.Today] >= 12
        );
        var last = PlayHistory.LastPlay(g);
        Check.That("what would be undone is known: the minutes and the date before", Math.Abs(last.Item2 - 12) < 0.01 && last.Item3 == old);
        double dayBefore = day[DateTime.Today];
        Check.That(
            "undone: the date is as before and the minutes are off the count",
            PlayHistory.UndoLast(g)
                && g.LastPlayed == old
                && g.OwnMinutes < 0.01
                && Math.Abs(PlayHistory.DaysFrom(DateTime.Today)[DateTime.Today] - (dayBefore - 12)) < 0.01
        );
        Check.That("only once", !PlayHistory.CanUndo(g) && !PlayHistory.UndoLast(g));
        Check.That(
            "the launcher's date for that play isn't shown either, an older or a later one is",
            PlayHistory.Undone(g.Key, DateTime.Now.AddMinutes(2))
                && !PlayHistory.Undone(g.Key, DateTime.Now.AddHours(1))
                && !PlayHistory.Undone("Steam:other", DateTime.Now)
        );
        g.LastPlayed = DateTime.Now; // what Steam says after a rescan
        PlayHistory.Apply(new[] { g });
        Check.That("also after the library is read again", g.LastPlayed == old);
        var never = new Game
        {
            Store = "Steam",
            AppId = "t-undo2",
            Name = "Undo me too",
        };
        PlayHistory.Started(never);
        PlayHistory.Opened(never);
        PlayHistory.Finished(never, TimeSpan.FromSeconds(15));
        Check.That("one never played before goes back to never played", PlayHistory.UndoLast(never) && never.LastPlayed == null);
        never.LastPlayed = DateTime.Now;
        PlayHistory.Apply(new[] { never });
        Check.That("and stays that way", never.LastPlayed == null);
        PlayHistory.Started(never);
        PlayHistory.Opened(never);
        PlayHistory.Finished(never, TimeSpan.FromMinutes(3));
        Check.That("played again after that: it counts again", never.LastPlayed != null && PlayHistory.CanUndo(never));
        uint mod,
            vk;
        Check.That(
            "the search key can be one of your own",
            HotKeys.Parse("Ctrl+Shift+Space", out mod, out vk) && mod == 6 && vk == 0x20 && !HotKeys.Parse("", out mod, out vk)
        );
    }

    static void KeysInOnePlace()
    {
        var all = new[]
        {
            new[] { "search", "Ctrl+Alt+Space" },
            new[] { "clip", "Ctrl+Alt+K" },
            new[] { "voice commands", "ctrl+alt+k" },
            new[] { "Xbox bridge", "" },
        };
        Check.That(
            "two things on the same key are noticed",
            HotKeys.SameAs("Ctrl+Alt+K", "clip", all) == "voice commands" && HotKeys.SameAs("ctrl+alt+k", "voice commands", all) == "clip"
        );
        Check.That(
            "a key of its own, or no key, is fine",
            HotKeys.SameAs("Ctrl+Alt+Space", "search", all) == null
                && HotKeys.SameAs("", "Xbox bridge", all) == null
                && HotKeys.SameAs("F9", "Xbox bridge", all) == null
        );
    }

    static void FramesKeptReady()
    {
        var file = System.IO.Path.Combine(Program.DataDir, "ready.nbm");
        var jpgs = new System.Collections.Generic.List<byte[]>();
        for (int i = 0; i < 3; i++)
            using (var b = new System.Drawing.Bitmap(24, 36))
            using (var m = new System.IO.MemoryStream())
            {
                b.Save(m, System.Drawing.Imaging.ImageFormat.Jpeg);
                jpgs.Add(m.ToArray());
            }
        MovingCovers.WriteFrames(file, jpgs, new System.Collections.Generic.List<int> { 100, 100, 100 });
        long before = MovingCovers.Held;
        var c = new MovingCover(file);
        c.Load();
        c.Frame(20, 30);
        bool stepped = c.Step(0);
        var one = c.Frame(20, 30);
        Check.That("a moving cover's frame is made at its tile's size", stepped && one != null && one.Width == 20 && one.Height == 30);
        c.Step(100);
        c.Frame(20, 30);
        c.Step(200);
        c.Frame(20, 30);
        Check.That("each frame is kept ready once it has been shown", c.ReadyCount == 3 && MovingCovers.Held - before == 3 * 4L * 20 * 30);
        c.Step(300);
        Check.That("the next round takes them as they are", c.Frame(20, 30) == one);
        c.Frame(40, 60);
        c.Step(400);
        var big = c.Frame(40, 60);
        Check.That(
            "a tile of another size starts over at that size",
            big.Width == 40 && c.ReadyCount == 1 && MovingCovers.Held - before == 4L * 40 * 60
        );
        c.Close();
        Check.That("closed: the room is given back", c.ReadyCount == 0 && MovingCovers.Held == before);
        Check.That(
            "no room left: frames are made as they come, as before",
            !MovingCovers.Take(MovingCovers.Budget + 1) && MovingCovers.Held == before
        );
    }

    static void SpotifyTriedAgain()
    {
        Check.That(
            "the Spotify player is asked for again when Spotify's server doesn't give it",
            SpotifyRetry.Failed(504, "https://open.spotify.com/embed/playlist/abc?theme=0")
                && SpotifyRetry.Failed(429, "https://open.spotify.com/embed/track/abc")
        );
        Check.That(
            "not for a song or picture inside it, another site, or an answer that's fine",
            !SpotifyRetry.Failed(504, "https://open.spotify.com/embed/playlist/abc/more")
                && !SpotifyRetry.Failed(504, "https://example.com/embed/playlist/abc")
                && !SpotifyRetry.Failed(200, "https://open.spotify.com/embed/playlist/abc")
                && !SpotifyRetry.Failed(404, "https://open.spotify.com/embed/playlist/abc")
                && !SpotifyRetry.Failed(504, null)
        );
        Check.That(
            "after 5, 15 and 30 seconds, then once a minute",
            SpotifyRetry.Wait(0) == 5
                && SpotifyRetry.Wait(1) == 15
                && SpotifyRetry.Wait(2) == 30
                && SpotifyRetry.Wait(3) == 60
                && SpotifyRetry.Wait(40) == 60
        );
    }

    static void StoppedStartIsNotPlayed()
    {
        var old = new DateTime(2026, 3, 1, 12, 0, 0);
        var g = new Game
        {
            Store = "Steam",
            AppId = "t-notplayed",
            Name = "Not played",
            LastPlayed = old,
        };
        PlayHistory.Started(g);
        PlayHistory.Started(g); // Play pressed twice
        Check.That("a game that's on its way counts as played now", g.LastPlayed.Value > old);
        PlayHistory.NotPlayed(g);
        Check.That("stopped before it opened: when it was last played is as before, also after pressing Play twice", g.LastPlayed == old);
        var fresh = new Game
        {
            Store = "Steam",
            AppId = "t-notplayed2",
            Name = "Never played",
        };
        PlayHistory.Started(fresh);
        PlayHistory.NotPlayed(fresh);
        Check.That("and one never played stays never played", fresh.LastPlayed == null);
        PlayHistory.Apply(new[] { fresh });
        Check.That("also after the library is read again", fresh.LastPlayed == null);
        PlayHistory.Started(g);
        PlayHistory.Opened(g);
        PlayHistory.NotPlayed(g);
        Check.That("once it has opened, it was played", g.LastPlayed.Value > old);
        Check.That("launchers that start with Windows are closed too, unless you turn that off", Settings.CloseStartupLaunchers);
    }

    static void OneWatchPerGame()
    {
        Check.That(
            "a launcher is watched once for a game, however often the game is started",
            LauncherCloser.Claim("Steam", "steam:1") && !LauncherCloser.Claim("Steam", "steam:1")
        );
        Check.That(
            "another game, or another launcher, is a watch of its own",
            LauncherCloser.Claim("Steam", "steam:2") && LauncherCloser.Claim("Ubisoft", "steam:1")
        );
        LauncherCloser.Release("Steam", "steam:1");
        Check.That("and again once the first watch is over", LauncherCloser.Claim("Steam", "steam:1"));
        foreach (var k in new[] { "steam:1", "steam:2" })
            LauncherCloser.Release("Steam", k);
        LauncherCloser.Release("Ubisoft", "steam:1");
        Check.That("a game nobody stopped isn't taken for stopped", !LauncherCloser.Stopped("steam:9", false));
    }

    static void CoversThatMove()
    {
        Func<string, string, string, string> item = (url, mime, more) =>
            "{\"id\":1,\"score\":SCORE,\"mime\":\"" + mime + "\",\"url\":\"" + url + "\"" + more + "}";
        var json =
            "{\"success\":true,\"data\":["
            + item("https://cdn2.steamgriddb.com/grid/low.webp", "image/webp", "").Replace("SCORE", "1")
            + ","
            + item("https://cdn2.steamgriddb.com/grid/flashing.webp", "image/webp", ",\"epilepsy\":true").Replace("SCORE", "9")
            + ","
            + item("https://cdn2.steamgriddb.com/grid/rude.webp", "image/webp", ",\"nsfw\":true").Replace("SCORE", "8")
            + ","
            + item("https://elsewhere.example/grid/other.webp", "image/webp", "").Replace("SCORE", "7")
            + ","
            + item("http://cdn2.steamgriddb.com/grid/plain.webp", "image/webp", "").Replace("SCORE", "7")
            + ","
            + item("https://cdn2.steamgriddb.com/grid/video.mp4", "video/mp4", "").Replace("SCORE", "6")
            + ","
            + item("https://cdn2.steamgriddb.com/grid/best.png", "image/png", ",\"nsfw\":false,\"epilepsy\":false").Replace("SCORE", "5")
            + "]}";
        Check.That(
            "covers that move: the best one that's fit to show",
            MovingCovers.Pick(json) == "https://cdn2.steamgriddb.com/grid/best.png"
        );
        Check.That(
            "none, an error, junk: no cover",
            MovingCovers.Pick("{\"success\":true,\"data\":[]}") == null
                && MovingCovers.Pick("{\"success\":false,\"errors\":[\"Game not found\"]}") == null
                && MovingCovers.Pick("<html>") == null
        );
        var file = System.IO.Path.Combine(Program.DataDir, "test.nbm");
        var frames = new System.Collections.Generic.List<byte[]> { new byte[300], new byte[400], new byte[500] };
        frames[1][7] = 42;
        MovingCovers.WriteFrames(file, frames, new System.Collections.Generic.List<int> { 100, 50, 200 });
        System.Collections.Generic.List<byte[]> back;
        System.Collections.Generic.List<int> ms;
        Check.That(
            "its frames come back from the file as they went in",
            MovingCovers.ReadFrames(file, out back, out ms) && back.Count == 3 && back[1].Length == 400 && back[1][7] == 42 && ms[2] == 200
        );
        System.IO.File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
        Check.That("a damaged file isn't played", !MovingCovers.ReadFrames(file, out back, out ms));
        var ends = new[] { 100, 150, 350 };
        Check.That(
            "which frame shows when, round after round",
            MovingCover.IndexAt(ends, 0) == 0
                && MovingCover.IndexAt(ends, 99) == 0
                && MovingCover.IndexAt(ends, 100) == 1
                && MovingCover.IndexAt(ends, 349) == 2
                && MovingCover.IndexAt(ends, 350) == 0
                && MovingCover.IndexAt(ends, 800) == 0 + 1
        );
        Check.That(
            "off until it's turned on, and nothing without a key",
            !Settings.MovingCovers && MovingCovers.For(From("Steam"), null) == null
        );
    }

    static void ReviewScores()
    {
        Check.That(
            "Steam's answer becomes a percentage",
            Reviews.Read(
                "{\"success\":1,\"query_summary\":{\"review_score\":8,\"total_positive\":870,\"total_negative\":130,\"total_reviews\":1000}}"
            ) == 87
        );
        Check.That(
            "a handful of reviews says nothing",
            Reviews.Read("{\"query_summary\":{\"total_positive\":4,\"total_reviews\":5}}") == -1
        );
        Check.That(
            "no reviews, junk and nothing: no score",
            Reviews.Read("{\"query_summary\":{\"total_positive\":0,\"total_reviews\":0}}") == -1
                && Reviews.Read("<html>") == -1
                && Reviews.Read(null) == -1
        );
        Check.That("numbers that can't be right: no score", Reviews.Read("{\"total_positive\":50,\"total_reviews\":20}") == -1);
        Check.That("a game nobody was asked about has no score", Reviews.For(From("Steam")) == null);
    }

    static void GogFriendsList()
    {
        const string list =
            "{\"items\":[{\"user_id\":\"48628349957132247\",\"username\":\"zed\",\"is_employee\":false,\"images\":{\"medium\":\"https://images.gog.com/a_avm.jpg\"}},"
            + "{\"user_id\":48628349957132249,\"username\":\"Amy\",\"images\":{\"medium\":\"http://plain.example/a.jpg\"}},"
            + "{\"user_id\":\"48628349957132251\",\"username\":\"bob\"},{\"user_id\":\"x\",\"username\":\"bad\"},{\"username\":\"nobody\"}]}";
        var all = GogAccount.ReadFriends(list, "{\"total_count\":1,\"items\":[{\"user_id\":48628349957132251,\"client_id\":\"c\"}]}");
        Check.That(
            "GOG friends: the three real ones, the one online first, then by name",
            string.Join(",", all.Select(f => f.Name)) == "bob,Amy,zed"
        );
        Check.That("a long id is kept exactly, also when GOG sends it as a number", all[1].Id == "48628349957132249");
        Check.That("who is online", all[0].Online && all[0].Status == "Online" && !all[1].Online && all[1].Status == "Offline");
        Check.That("pictures only from https", all[2].AvatarUrl == "https://images.gog.com/a_avm.jpg" && all[1].AvatarUrl == null);
        var unknown = GogAccount.ReadFriends(list, null);
        Check.That(
            "no answer about who's online: nobody is called offline",
            unknown.Count == 3 && unknown.All(f => f.NoStatus && f.Status == "")
        );
        Check.That("an empty list is a list", GogAccount.ReadFriends("{\"items\":[]}", null).Count == 0);
    }

    static void XboxMicrophone()
    {
        Check.That(
            "Xbox's pages may use the microphone",
            XboxMic.IsXbox("https://www.xbox.com/remoteplay") && XboxMic.IsXbox("https://xbox.com/play")
        );
        foreach (var other in new[] { "http://www.xbox.com/", "https://evilxbox.example/", "https://xbox.com.evil.example/" })
            Check.That("but not " + other, !XboxMic.IsXbox(other));
        Check.That("nothing open: nothing to mute", XboxMic.Switch() == null);
        XboxMic.Hold(0x56);
        Check.That("nothing open: holding the talk key does nothing", !XboxMic.Muted && !XboxMic.Live);
        Check.That(
            "Remote Play turned off on the console is explained",
            XboxMic.Help(XboxMic.Reason("{\"state\":\"Failed\",\"code\":\"ConsoleStreamingDisabled\"}")).Contains("Enable remote features")
        );
        Check.That("going well isn't a problem", XboxMic.Reason("{\"state\":\"Provisioning\"}") == "");
    }

    static void Keys()
    {
        uint mods,
            key;
        Check.That("Ctrl+Alt+V", HotKeys.Parse("Ctrl+Alt+V", out mods, out key) && mods == 3 && key == 0x56);
        Check.That("Ctrl+Shift+F9", HotKeys.Parse("Ctrl+Shift+F9", out mods, out key) && mods == 6 && key == 0x78);
        Check.That("F10 alone", HotKeys.Parse("F10", out mods, out key) && mods == 0 && key == 0x79);
        foreach (var wrong in new[] { "", "V", "Shift+V", "Ctrl+", "Ctrl+Alt+V+B", "junk", "12" })
            Check.That("not a hot key: \"" + wrong + "\"", !HotKeys.Parse(wrong, out mods, out key));
        foreach (
            var k in new[]
            {
                System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Alt | System.Windows.Forms.Keys.V,
                System.Windows.Forms.Keys.F8,
                System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.D3,
                System.Windows.Forms.Keys.Pause,
            }
        )
        {
            var name = HotKeys.Name(k);
            Check.That(
                name + " reads back as itself",
                HotKeys.Parse(name, out mods, out key) && key == (uint)(k & System.Windows.Forms.Keys.KeyCode)
            );
        }
    }

    static void Versions()
    {
        var read = typeof(Updater).GetMethods(
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public
        );
        var parse = read.First(m =>
            m.ReturnType == typeof(Version) && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string)
        );
        var all = new[] { "V1.3", "V1.4", "V1.4.1", "V1.4.2", "V1.4.10", "V1.5", "V1.5.1", "V1.10" };
        var v = all.Select(x => (Version)parse.Invoke(null, new object[] { x })).ToArray();
        for (int i = 1; i < v.Length; i++)
            Check.That(all[i] + " is newer than " + all[i - 1], v[i] > v[i - 1]);
    }

    static void Launchers()
    {
        Check.That("an Epic game: Steam may close", !LauncherCheck.For("Steam", From("Epic")));
        Check.That("an Epic game keeps Epic", LauncherCheck.For("Epic", From("Epic")));
        Check.That("a Steam game keeps Steam", LauncherCheck.For("Steam", From("Steam")));
        Check.That("a Steam game: Epic may close", !LauncherCheck.For("Epic", From("Steam")));
        foreach (var s in new[] { "EA", "Rockstar", "Ubisoft", "Battle.net", "GOG" })
            Check.That("a Steam game keeps " + s + ", which it may need", LauncherCheck.For(s, From("Steam")));
        Check.That("no game: nothing is kept", !LauncherCheck.For("Steam", null));
    }
}
