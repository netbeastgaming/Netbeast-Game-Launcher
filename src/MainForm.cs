// Netbeast - main window
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class MainForm : Form
{
    static readonly string[] stores = new[] { "All", "Favorites" }.Concat(Library.Launchers).Concat(new[] { "Added" }).ToArray();

    readonly SynchronizationContext ui = Program.Ui ?? new WindowsFormsSynchronizationContext();
    readonly EventWaitHandle wake;
    readonly bool startHidden;
    bool firstShow = true,
        exiting,
        toldAboutTray;
    public bool JustUpdated;
    public Intro Intro; // still on screen, over this window, when it opens right after the intro

    List<Game> games = new List<Game>();
    string filter = "All";
    string driveFilter; // show only games on this drive
    string genreFilter; // show only games of this genre (View menu)

    // controller
    readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 16 };
    Pad padBefore;
    int padRepeat;
    int selected = -1;
    bool padUsed,
        searchByPad;
    ContextMenuStrip padMenu;
    string driveSignature;
    bool scanning,
        sampleMode;
    int scanRound;

    readonly Dictionary<string, Button> tabs = new Dictionary<string, Button>();
    readonly Dictionary<string, int> counts = new Dictionary<string, int>();
    readonly GameGrid grid = new GameGrid();
    Panel recentWrap;
    FlowLayoutPanel recentFlow;
    readonly TextBox search = new TextBox
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        Font = Theme.Font(12),
    };
    readonly Label status = new Label
    {
        Dock = DockStyle.Bottom,
        Height = 30,
        ForeColor = Theme.Dim,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(22, 0, 0, 0),
    };

    // the summary bar under the games: the persistent "N games · …" line; the status line (bottom bar) is only for one-off task messages
    readonly Label summaryBar = new Label
    {
        Dock = DockStyle.Bottom,
        Height = 30,
        ForeColor = Theme.Dim,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(22, 0, 0, 0),
    };

    // the running game's FPS, shown in the sidebar under the star legend (moved here from the bottom bar)
    readonly FpsLine sideFps = new FpsLine
    {
        Dock = DockStyle.Bottom,
        Height = 26,
        Font = Theme.Font(9f, FontStyle.Bold),
        Visible = false,
    };
    DateTime statusStamp; // when the status text last changed, so a finished task's message can time out
    string voicePrompt = ""; // the "Listening…" prompt text, which stays while voice is actually listening
    readonly System.Windows.Forms.Timer statusRevert = new System.Windows.Forms.Timer { Interval = 1000 };
    readonly Label empty = new Label
    {
        Dock = DockStyle.Fill,
        ForeColor = Theme.Dim,
        TextAlign = ContentAlignment.MiddleCenter,
        Font = Theme.Font(12),
        Visible = false,
    };
    readonly MonitorBar monitor = new MonitorBar();
    readonly WeatherCard weather = new WeatherCard();
    readonly NewsTicker ticker = new NewsTicker();
    readonly NowPlayingBar nowPlaying = new NowPlayingBar();
    readonly NotifyIcon tray = new NotifyIcon { Text = Program.AppName };
    readonly HoverTips tips = new HoverTips();

    // the hover card: details + achievements after the mouse rests on a game for a moment
    readonly System.Windows.Forms.Timer hoverWait = new System.Windows.Forms.Timer { Interval = 550 };
    GameTile hoverTile;
    readonly System.Windows.Forms.Timer statsTimer = new System.Windows.Forms.Timer { Interval = 2000 };
    Snapshot lastSnap = new Snapshot(); // latest CPU/GPU readings, also fed to the in-game overlay
    int statsBusy;

    public MainForm(bool hidden, EventWaitHandle wakeHandle)
    {
        startHidden = hidden;
        wake = wakeHandle;
        Text = TitleText();
        Size = new Size(1200, 820);
        MinimumSize = new Size(940, 680);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        DoubleBuffered = true;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
        Native.BlackTitleBar(this);

        GameTile.ListMode = Settings.ListView;
        monitor.SettingsClicked += () =>
        {
            Sfx.Select();
            OpenSettings();
        };
        monitor.FriendsClicked += () =>
        {
            Sfx.Select();
            SwitchFriends();
        };
        monitor.CloseLaunchersClicked += CloseLaunchers;
        monitor.StreamerClicked += () =>
        {
            Sfx.Select();
            var lost = StreamHealth.NeedReconnecting();
            if (lost.Count > 0)
            {
                Reconnect(lost[0]);
                return;
            }
            SettingsWindow.NextPage = "Streaming";
            OpenSettings();
            ShowStreamBadge();
        };
        monitor.DiscordClicked += () =>
        {
            Sfx.Select();
            DiscordChat.Toggle();
        };
        Docking.Can = () => !IsDisposed && Visible && !Settings.Minimal && contentPanel != null;
        Docking.In = c =>
        {
            c.VisibleChanged -= DockCover;
            c.VisibleChanged += DockCover;
            contentPanel.Controls.Add(c);
            c.BringToFront();
            CoverGames();
        };
        Docking.MakeRoom = () =>
        {
            if (Settings.Minimal)
            {
                Settings.Minimal = false;
                Settings.Save();
                ApplyMinimal();
            }
            ShowFromTray();
        };
        monitor.DiscordMenu += at =>
        {
            var m = new ContextMenuStrip { Renderer = new DarkMenu() };
            if (DiscordChat.Docked)
                m.Items.Add(
                    "Hide Discord (stays connected)",
                    null,
                    delegate
                    {
                        DiscordChat.Hide();
                    }
                );
            else
                m.Items.Add(
                    "Open Discord",
                    null,
                    delegate
                    {
                        DiscordChat.Open();
                    }
                );
            if (DiscordChat.Running)
                m.Items.Add(
                    Settings.DiscordDocked ? "Undock Discord to its own window" : "Dock Discord in the main window",
                    null,
                    delegate
                    {
                        DiscordChat.Undock(Settings.DiscordDocked);
                    }
                );
            if (DiscordChat.Running)
                m.Items.Add(
                    "Close Discord completely (leaves calls)",
                    null,
                    delegate
                    {
                        DiscordChat.Quit();
                    }
                );
            if (DiscordChat.UsedBefore)
                m.Items.Add(
                    "Sign out of Discord in Netbeast",
                    null,
                    delegate
                    {
                        DiscordLeave.SignOut(this);
                    }
                );
            m.Closed += delegate
            {
                BeginInvoke((Action)(() => m.Dispose()));
            };
            m.Show(monitor, at);
        };
        GameNews.Changed += () => Program.Try(() => BeginInvoke((Action)NewsChanged));
        // covers that move: the part that reads them lives in this window, and they rest while a game runs or Netbeast isn't in use
        MovingCovers.Host = this;
        var coverRest = new System.Windows.Forms.Timer { Interval = 1000 };
        coverRest.Tick += delegate
        {
            MovingCovers.Rest =
                !Settings.MovingCovers
                || PlayTracker.Detected
                || !Visible
                || WindowState == FormWindowState.Minimized
                || Settings.Minimal
                || Form.ActiveForm == null;
        };
        coverRest.Start();
        Disposed += delegate
        {
            coverRest.Dispose();
        };
        MovingCovers.Ready += key =>
            Program.Try(
                () =>
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                foreach (Control c in grid.Controls)
                                {
                                    var t = c as GameTile;
                                    if (t != null && t.Game.Key == key)
                                        t.CoverArrived();
                                }
                            }
                        )
                    )
            );
        // genres as they come in: the list is made again only while it's filtered by one
        Genres.Changed += () =>
            Program.Try(
                () =>
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (genreFilter != null)
                                    ShowGames();
                            }
                        )
                    )
            );
        // review scores as they come in: only the covers are drawn again
        Reviews.Changed += () =>
            Program.Try(
                () =>
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                foreach (Control c in grid.Controls)
                                    if (c is GameTile)
                                        c.Invalidate();
                            }
                        )
                    )
            );
        StoreIcons.DiscordArrived += () =>
            Program.Try(
                () =>
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (!IsDisposed)
                                    Invalidate(true);
                            }
                        )
                    )
            );
        DiscordChat.Changed += () =>
        {
            if (IsDisposed)
                return;
            monitor.DiscordOn = DiscordChat.Running;
            monitor.DiscordUnread = DiscordChat.Unread;
            monitor.Invalidate();
        };
        monitor.SettingsHover += name =>
        {
            if (name != null && name.IndexOf('\n') < 0)
                Sfx.Hover();
        };
        grid.ControlAdded += (o, e) =>
        {
            var tile = e.Control;
            tile.MouseEnter += delegate
            {
                Sfx.Hover();
            };
        };
        monitor.CpuTempClicked += () =>
        {
            status.Text = "Starting the CPU temperature helper\u2026";
            StartHelperNow();
        };
        if (!sampleMode && !Program.Linux)
            OnAir.Start(ui);
        if (!sampleMode && !Program.Linux)
            PlayTracker.FollowFront(); // with several games open: the one you're in
        // Streamer mode: notice games started outside Netbeast too, and show Just Chatting while nothing is running
        if (!sampleMode)
            new Thread(() =>
            {
                Thread.Sleep(15000); // let the library load first
                bool idleSet = false;
                while (true)
                {
                    Program.Try(() =>
                    {
                        if (!Settings.StreamerMode)
                        {
                            idleSet = false;
                            return;
                        }
                        if (Settings.StreamTikTok)
                            SELiveTikTok.Learn(PlayTracker.Shown, StreamerMode.IdleCategory); // remember TikTok categories you pick in SE.Live
                        if (PlayTracker.Current != null)
                        {
                            if (PlayTracker.Shown != null)
                                idleSet = true;
                            return;
                        }
                        var g = FpsWatch.RunningGame();
                        if (g != null)
                            ui.Post(
                                delegate
                                {
                                    if (PlayTracker.Current == null)
                                        PlayTracker.Begin(g);
                                },
                                null
                            ); // switches the category to it
                        else if (!idleSet)
                        {
                            StreamerMode.EnsureIdle();
                            idleSet = true;
                        }
                    });
                    Thread.Sleep(8000);
                }
            })
            {
                IsBackground = true,
            }.Start();
        StoreSaves.Said += s =>
        {
            if (s != "")
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    status.Text = s;
                                }
                            )
                        )
                );
        };
        StreamerMode.Status += msg =>
            Program.Try(
                () =>
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (!Settings.StreamerMode)
                                    return;
                                lastStreamerMsg = System.Text.RegularExpressions.Regex.Replace(msg, "^Streamer mode\\s*[:\u2014-]\\s*", "");
                                streamNote = "Last change: " + lastStreamerMsg;
                                ShowStreamBadge();
                            }
                        )
                    )
            );
        // streamer mode: are the connected platforms still signed in?
        StreamHealth.Changed += () => Program.Try(() => BeginInvoke((Action)StreamChecked));
        var checkTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        checkTimer.Tick += delegate
        {
            if (sampleMode)
                return;
            StreamHealth.RunIfDue();
            StreamerMode.LookAgainIfDue();
            if (askReconnect)
                AskReconnect();
            CloudSave.PushSoon();
            WeeklyWrapped();
        };
        checkTimer.Start();
        // the status line is shown in the bottom bar (left of the Close-launchers icon); this label is just its off-screen text holder
        status.TextChanged += delegate
        {
            statusStamp = DateTime.UtcNow;
            monitor.SetStatus(status.Text);
        };
        statusRevert.Tick += delegate
        {
            // clear a finished task's message to blank; keep the voice "Listening…" prompt only while it's actually the text showing
            if ((DateTime.UtcNow - statusStamp).TotalSeconds < 5)
                return;
            if (Voice.Listening && status.Text == voicePrompt)
                return;
            if (status.Text != "")
                status.Text = "";
        };
        statusRevert.Start();
        Disposed += delegate
        {
            statusRevert.Dispose();
        };
        var side = BuildSidebar();
        var top = BuildTopBar();
        var content = contentPanel = new Panel { Dock = DockStyle.Fill };
        // "Jump back in" strip: a short row of your most recently played games, above the full library
        recentWrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 0,
            Visible = false,
            BackColor = Theme.Bg,
        };
        recentFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(16, 0, 0, 0),
            BackColor = Theme.Bg,
        };
        recentFlow.Resize += delegate
        {
            FitRecent();
        };
        recentWrap.Controls.Add(recentFlow);
        content.Controls.Add(grid);
        content.Controls.Add(recentWrap);
        content.Controls.Add(empty);
        content.Controls.Add(summaryBar);
        content.Controls.Add(nowPlaying); // summaryBar under the games; the status line is in the bottom monitor bar
        content.Layout += delegate
        {
            CoverGames();
        };
        // docked controls are laid out from the last added to the first
        Controls.Add(content);
        Controls.Add(top);
        Controls.Add(side);
        Controls.Add(ticker);
        Controls.Add(monitor);
        ticker.Visible = Settings.ShowNews;
        StartPosition = FormStartPosition.Manual;
        Program.Try(() => Displays.Place(this));

        BuildTray();
        PlayTracker.Changed += () =>
            ui.Post(
                delegate
                {
                    PlayChanged();
                },
                null
            );
        PlayTracker.WaitChanged += () =>
            ui.Post(
                delegate
                {
                    WaitChanged();
                },
                null
            );
        statsTimer.Tick += delegate
        {
            ReadStats();
        };
        hoverWait.Tick += delegate
        {
            hoverWait.Stop();
            var t = hoverTile;
            if (t == null || t.IsDisposed || !t.Visible || !HoverTips.On(t))
                return;
            if (!t.RectangleToScreen(t.ClientRectangle).Contains(Cursor.Position))
                return;
            if (t.ContextMenuStrip != null && t.ContextMenuStrip.Visible)
                return;
            HoverCard.Show(t, t.Game, TipFor(t.Game), g => AchievementsWindow.Open(this, g));
        };
        var fpsTimer = new System.Windows.Forms.Timer { Interval = 200 };
        int gameCheckAt = 0;
        bool outsideGame = false;
        int fpsBusy = 0;
        fpsTimer.Tick += delegate
        {
            UiWatch.Paused = !Visible || WindowState == FormWindowState.Minimized;
            if (badgeShown != Settings.StreamerMode)
                StreamerSwitched(); // switched on or off in Settings
            if (Program.Linux || sampleMode)
                return;
            // normally we stop polling when Netbeast isn't on screen (saves CPU) - but the in-game overlay needs
            // FPS/temp WHILE you're in the game (Netbeast minimized or behind it), so keep polling when it's on.
            bool unseen = (!Visible || WindowState == FormWindowState.Minimized) && !Settings.Overlay;
            if (unseen && !PlayTracker.Detected)
                return; // (a running game: once a second, for its performance report)
            // poll fast only while a game is on; idle polling is 1/s to save CPU (FPS appears within ~1s of a game starting)
            bool likelyGame = PlayTracker.Current != null || outsideGame;
            int pace = likelyGame && !unseen ? 200 : 1000;
            if (fpsTimer.Interval != pace)
                fpsTimer.Interval = pace;
            if (Interlocked.Exchange(ref fpsBusy, 1) == 1)
                return;
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    try
                    {
                        // count frames only while a game is running (also one started outside Netbeast, checked every few seconds)
                        if (PlayTracker.Current == null && Environment.TickCount - gameCheckAt >= 0)
                        {
                            gameCheckAt = Environment.TickCount + 4000;
                            outsideGame = FpsWatch.RunningGame() != null;
                        }
                        bool gameOn = PlayTracker.Current != null || outsideGame;
                        if (Sensor.Offered)
                            Sensor.WantFps(gameOn);
                        if (!gameOn)
                        {
                            SideFps(-1, null, null);
                            fpsBusy = 0;
                            return;
                        }
                        var playing = FpsWatch.Current();
                        if (playing.HasValue)
                            PerfReport.AddFps(playing.Value.Key, playing.Value.Value);
                        string noFps =
                            Sensor.Offered && !playing.HasValue && PlayTracker.Current != null && PlayTracker.Detected && !Sensor.Running
                                ? PlayTracker.Current.Name
                                : null;
                        SideFps(playing.HasValue ? playing.Value.Value : -1, playing.HasValue ? playing.Value.Key.Name : null, noFps);
                    }
                    catch { }
                    fpsBusy = 0;
                }
            );
        };
        fpsTimer.Start();
        padTimer.Tick += delegate
        {
            Program.Try(PollPad);
        };
        padTimer.Start();
        var driveTimer = new System.Windows.Forms.Timer { Interval = 8000 };
        driveTimer.Tick += delegate
        {
            WatchDrives();
            LookAround(false);
        };
        SteamFriends.KeyChanged += () =>
            ui.Post(
                delegate
                {
                    if (IsDisposed)
                        return;
                    OwnedChanged();
                    if (!SteamFriends.Ready)
                        ShowGames();
                    LookAround(true);
                },
                null
            );
        UpdateNow.Installed += () =>
            ui.Post(
                delegate
                {
                    if (!IsDisposed && !UpdateNow.Busy)
                        Rescan();
                },
                null
            );
        StoreOwned.Changed += () =>
            ui.Post(
                delegate
                {
                    if (IsDisposed || scanning || sampleMode)
                        return;
                    OwnedChanged();
                    if (filter == "owned")
                        ShowGames();
                },
                null
            );
        Installs.Changed += j =>
            ui.Post(
                delegate
                {
                    InstallChanged(j);
                },
                null
            );
        LauncherCheck.Startup += s =>
            ui.Post(
                delegate
                {
                    if (!IsDisposed)
                        Program.Try(
                            () =>
                                tray.ShowBalloonTip(
                                    9000,
                                    LauncherStartup.Title(s) + " starts with Windows",
                                    "So Netbeast leaves it open. To have it closed when nothing needs it: turn on \u201CAlso close launchers that start with Windows\u201D in Settings \u2192 Games.",
                                    ToolTipIcon.Info
                                )
                        );
                },
                null
            );
        InstallWatch.Said += (g, t) =>
            ui.Post(
                delegate
                {
                    if (IsDisposed)
                        return;
                    if (t != null)
                        status.Text = t;
                    else
                        Rescan();
                },
                null
            );
        GameUpdates.Changed += () =>
            ui.Post(
                delegate
                {
                    UpdatesChanged();
                },
                null
            );
        PerfReport.Finished += (s, usual) =>
            ui.Post(
                delegate
                {
                    if (!IsDisposed)
                        PerfNotice.Show(
                            s,
                            usual,
                            this,
                            () =>
                            {
                                ShowFromTray();
                                StatsWindow.Open(this, AllOwned(), true);
                            }
                        );
                },
                null
            );
        driveTimer.Start();
        // a holiday may begin or end while Netbeast is open: check now and then and dress up or change back
        var holidayTimer = new System.Windows.Forms.Timer { Interval = 60 * 60 * 1000 };
        holidayTimer.Tick += delegate
        {
            CheckHoliday();
        };
        holidayTimer.Start();
        summaryBar.Click += delegate
        {
            if (driveFilter != null || genreFilter != null)
            {
                driveFilter = null;
                genreFilter = null;
                ShowGames();
            }
        };
    }

    // ---------- view: grid or list, and full screen ----------
    Button viewButton,
        playerButton,
        voiceButton,
        minimalButton,
        minSettingsButton,
        minCloseButton;

    Control player,
        mini;

    Panel miniHolder,
        sidePanel;
    const int WM_HOTKEY = 0x0312,
        HOTKEY_QUICK = 0xB1D;
    const uint MOD_ALT = 1,
        MOD_CONTROL = 2,
        MOD_SHIFT = 4,
        VK_SPACE = 0x20;

    // The clip button's key: only taken from other apps while it's turned on
    const int HOTKEY_CLIP = 0xB1E,
        HOTKEY_VOICE = 0xB1F,
        HOTKEY_XBOXMIC = 0xB20;
    bool xboxKeyOn,
        clipKeyOn,
        voiceKeyOn;

    // ---------- stats ----------
    void ReadStats()
    {
        if ((!Visible || WindowState == FormWindowState.Minimized) && !Settings.Overlay && !PlayTracker.Detected)
            return; // nobody sees the gauges; the in-game overlay and the performance report still need the readings
        if (Interlocked.Exchange(ref statsBusy, 1) == 1)
            return;
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                Snapshot s = null;
                try
                {
                    s = SystemInfo.Read();
                }
                catch { }
                Program.Try(() => PerfReport.Add(s));
                ui.Post(
                    delegate
                    {
                        statsBusy = 0;
                        if (s != null)
                        {
                            lastSnap = s;
                            monitor.Display(s);
                        }
                    },
                    null
                );
            }
        );
    }

    int shownCount,
        matchCount;

    // how many games were updated lately, on the menu row; and the dots on the tiles
    Button updatesMenu,
        ownedMenu;
    const int OwnedShown = 150; // at once: more covers than this and scrolling gets heavy. Searching finds the rest

    int lookAt = Environment.TickCount,
        quickLookAt = Environment.TickCount;
}
