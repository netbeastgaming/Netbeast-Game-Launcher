// Netbeast - the main window: opening, closing, the tray icon, hotkeys and first start
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
{
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F11)
        {
            OpenCouch();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // CPU temperature and FPS: when turned on, Windows asks permission to start the helper once per session,
    // the first time the window is shown. The helper closes by itself when Netbeast closes.
    bool helperAsked;

    void StartHelperIfOn()
    {
        if (!Sensor.Offered || sampleMode || helperAsked)
            return;
        if (Program.Store && !Settings.CpuTemp)
        {
            Settings.CpuTemp = true;
            Settings.Save();
        } // Store edition: the add-on was installed, so it's wanted
        if (!Settings.CpuTemp && Sensor.OldSetupExists)
        {
            Settings.CpuTemp = true;
            Settings.Save();
        } // was on with the older setup
        helperAsked = true;
        // already set up: make sure it's running, no prompt. (Not set up yet: start it once from the bottom bar or Settings \u2192 Performance)
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                Program.Try(() =>
                {
                    if (Sensor.IsSetUp)
                        Sensor.EnsureSilent();
                });
            }
        );
    }

    // If set up, just make sure it's running (no prompt). If not, do the one-time setup: Windows asks permission ONCE,
    // then the helper starts itself automatically at every sign-in from now on.
    void StartHelperNow()
    {
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                if (Sensor.Running)
                    return;
                if (Sensor.IsSetUp)
                {
                    Sensor.EnsureSilent();
                    return;
                }
                try
                {
                    int code = Sensor.Elevated("/setupsensor");
                    if (code == 0)
                    {
                        Settings.CpuTemp = true;
                        Settings.Save();
                        Sensor.EnsureSilent();
                        ui.Post(
                            delegate
                            {
                                status.Text =
                                    "CPU temperature and FPS are set up \u2014 they'll start on their own from now on, no more prompts.";
                            },
                            null
                        );
                    }
                    else
                        ui.Post(
                            delegate
                            {
                                status.Text = "Setup didn't finish. Try again from Settings \u2192 Performance.";
                            },
                            null
                        );
                }
                catch (System.ComponentModel.Win32Exception x)
                {
                    if (x.NativeErrorCode == 1223)
                        ui.Post(
                            delegate
                            {
                                status.Text =
                                    "CPU temperature and FPS are off \u2014 permission wasn't given. Settings \u2192 Performance can set them up.";
                            },
                            null
                        );
                }
                catch { }
            }
        );
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        Discord.WindowOpen(Visible);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (Intro != null)
            BeginInvoke((Action)TakeOver); // once everything below is in place
        Sfx.Hook(this); // menu sounds for the buttons (game tiles get theirs as they're added)
        if (Settings.PlayerOpen && !Settings.Minimal)
            ShowPlayer(true);
        bool friendsStart = Settings.FriendsOpen; // the friends list always opens with Netbeast
        if (!friendsStart)
            Program.Try(() => friendsStart = SteamFriends.Ready); // (not for someone who hasn't set up Steam friends)
        if (friendsStart && !Settings.Minimal)
            ShowFriends(true);
        if (LinuxApp.File != null)
            LinuxApp.Menu(this);
        if (!sampleMode)
        {
            // after an update: say so once, when the window is on screen (not while Netbeast sits by the clock)
            var told = new System.Windows.Forms.Timer { Interval = 3000 };
            told.Tick += delegate
            {
                if (IsDisposed)
                    told.Dispose();
                else if (Visible && WindowState != FormWindowState.Minimized && Intro == null)
                {
                    told.Dispose();
                    Program.Try(() => UpdatePopup.AfterUpdate(this));
                }
            };
            told.Start();
            var going = new System.Windows.Forms.Timer { Interval = 8000 };
            going.Tick += delegate
            {
                going.Dispose();
                if (!Program.Store)
                    GoBack.Started();
            };
            going.Start();
        } // this version starts fine
        ShowMini();
        if (Settings.Minimal)
            ApplyMinimal();
        ApplyVoice(false);
        if (!sampleMode && !Program.Store)
            Defender.OfferOnce(this); // first run: offer a Windows Defender exclusion
        StartHelperIfOn();
        if (Settings.FirstRun && !sampleMode && !startHidden)
            BeginInvoke((Action)ShowFirstRunSetup);
    }

    // The one-time welcome checklist shown on the very first launch. Every step is optional; there's a Skip button.
    void ShowFirstRunSetup()
    {
        Settings.FirstRun = false; // only ever once
        Program.Try(
            () =>
                SetupWindow.Open(
                    this,
                    () =>
                    {
                        PartsChanged(); // what was picked shows behind the window already
                        return SetupSteps();
                    }
                )
        );
    }

    List<SetupStep> SetupSteps()
    {
        var steps = new List<SetupStep>
        {
            new SetupStep
            {
                Icon = "\uD83D\uDD0D",
                Title = "Scan your game library",
                Desc = "Find games from Steam, Epic, GOG, Xbox and more.",
                Button = "Scan now",
                Do = () => Rescan(true),
            },
            new SetupStep
            {
                Icon = "\uD83C\uDF21",
                Title = "CPU temperature & game FPS",
                Desc = "Turn on the optional helper to see temps and in-game FPS.",
                Button = "Set up",
                Do = () =>
                {
                    SettingsWindow.NextPage = "Performance";
                    OpenSettings();
                },
            },
            new SetupStep
            {
                Icon = "\uD83D\uDD79",
                Title = "Connect GOG (optional)",
                Desc = "Show your full GOG library \u2014 no Galaxy needed.",
                Button = "Open",
                Do = () =>
                {
                    SettingsWindow.NextPage = "Games";
                    OpenSettings();
                },
            },
            new SetupStep
            {
                Icon = "\uD83D\uDCE1",
                Title = "Streaming (optional)",
                Desc = "Hook up Twitch/YouTube/Kick for streamer mode.",
                Button = "Open",
                Do = () =>
                {
                    SettingsWindow.NextPage = "Streaming";
                    OpenSettings();
                },
            },
            new SetupStep
            {
                Icon = "\uD83C\uDFA8",
                Title = "Pick a theme",
                Desc = "Make Netbeast yours with a color theme.",
                Button = "Choose",
                Do = () =>
                {
                    SettingsWindow.NextPage = "Appearance";
                    OpenSettings();
                },
            },
        };
        steps.Add(
            new SetupStep
            {
                Icon = "\uD83E\uDDE9",
                Title = "Extras (optional)",
                Desc = Program.Linux
                    ? "Review scores on covers, game news and more, each with its own switch."
                    : "Review scores on covers, covers that move, closing launchers after you play.",
                Button = "Open",
                Do = () =>
                {
                    SettingsWindow.NextPage = "Plugins";
                    OpenSettings();
                },
            }
        );
        if (Program.Store)
            steps.RemoveAt(1);
        if (LinuxApp.File != null)
            steps.Add(
                new SetupStep
                {
                    Icon = "\uD83D\uDCCC",
                    Title = "Add to your app menu",
                    Desc = "Moved this file later? Just open it once.",
                    Button = "Add",
                    Do = () => LinuxApp.AddToMenu(this),
                }
            );
        if (Program.Linux)
        {
            steps.RemoveRange(1, 2);
            steps[0].Desc = "From Steam, Epic, GOG, Heroic, itch.io and your emulators.";
        } // (those two are for Windows)
        if (!Parts.Shown("streaming"))
            steps.RemoveAll(x => x.Title == "Streaming (optional)");
        return steps;
    }

    // A second launch (from the taskbar's right-click menu) leaves a note of what to open
    static string TakeCommand()
    {
        var file = Path.Combine(Program.DataDir, "command.txt");
        string cmd = null;
        Program.Try(() =>
        {
            if (File.Exists(file))
            {
                cmd = File.ReadAllText(file).Trim();
                File.Delete(file);
            }
        });
        return cmd;
    }

    void RunCommand(string cmd)
    {
        if (cmd == "/settings")
            OpenSettings();
        else if (cmd == "/upcoming")
            UpcomingWindow.Open(this);
        else if (cmd == "/tools")
            ToolsWindow.Open(this, games.Where(g => !Settings.Hidden.Contains(g.Store)).ToList());
        else if (cmd == "/rescan")
            Rescan(true, true);
    }

    // The right-click menu on Netbeast's taskbar button (Windows' jump list). Set up through Windows' own shell classes,
    // loaded only on Windows so Netbeast still builds and runs without them.
    static void SetJumpList()
    {
        if (Program.Linux)
            return;
        Program.Try(() =>
        {
            var asm = System.Reflection.Assembly.Load(
                "PresentationFramework, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35"
            );
            var listType = asm.GetType("System.Windows.Shell.JumpList");
            var taskType = asm.GetType("System.Windows.Shell.JumpTask");
            var list = Activator.CreateInstance(listType);
            var items = listType.GetProperty("JumpItems").GetValue(list, null) as System.Collections.IList;
            foreach (var t in new[] { new[] { "Settings", "/settings", "Open Netbeast's settings" } })
            {
                var task = Activator.CreateInstance(taskType);
                taskType.GetProperty("Title").SetValue(task, t[0], null);
                taskType.GetProperty("Arguments").SetValue(task, t[1], null);
                taskType.GetProperty("Description").SetValue(task, t[2], null);
                taskType.GetProperty("ApplicationPath").SetValue(task, Updater.ExePath, null);
                taskType.GetProperty("IconResourcePath").SetValue(task, Updater.ExePath, null);
                items.Add(task);
            }
            listType.GetProperty("ShowRecentCategory").SetValue(list, false, null);
            listType.GetMethod("Apply").Invoke(list, null);
        });
    }

    void BuildTray()
    {
        tray.Icon = Icon ?? SystemIcons.Application;
        tray.ContextMenuStrip = new ContextMenuStrip { Renderer = new DarkMenu() };
        tray.ContextMenuStrip.Items.Add(
            "Open Netbeast",
            null,
            delegate
            {
                ShowFromTray();
            }
        );
        tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        tray.ContextMenuStrip.Items.Add(
            "\u2699  Settings",
            null,
            delegate
            {
                ShowFromTray();
                OpenSettings();
            }
        );
        tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        tray.ContextMenuStrip.Items.Add(
            "Exit",
            null,
            delegate
            {
                exiting = true;
                Close();
            }
        );
        foreach (ToolStripItem i in tray.ContextMenuStrip.Items)
            i.ForeColor = Color.White;
        SetJumpList();
        tray.MouseClick += (o, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowFromTray();
        };
        tray.BalloonTipClicked += delegate
        {
            ShowFromTray();
        };
        tray.Visible = true;
    }

    // The window appears behind the intro and the intro dissolves into it: 0.3 seconds by the clock, however busy the PC is
    void TakeOver()
    {
        var intro = Intro;
        Intro = null;
        if (Program.Linux)
        {
            Program.Try(intro.Finish);
            Activate();
            return;
        }
        double target = Settings.Transparent ? Math.Max(50, Math.Min(100, Settings.OpacityLevel)) / 100.0 : 1.0;
        Stopwatch clock = null;
        var fade = new System.Windows.Forms.Timer { Interval = 15 };
        fade.Tick += delegate
        { // (ticks come only after the window has been drawn)
            if (clock == null)
                clock = Stopwatch.StartNew();
            double t = clock.Elapsed.TotalSeconds,
                up = Math.Min(1, t / 0.14),
                away = Math.Min(1, Math.Max(0, (t - 0.1) / 0.2));
            Program.Try(() =>
            {
                Opacity = target * up;
                if (!intro.IsDisposed)
                    intro.Opacity = 1 - away;
            });
            if (away < 1)
                return;
            fade.Stop();
            fade.Dispose();
            Program.Try(intro.Finish);
            Program.Try(() => Native.ApplyOpacity(this));
            Activate();
        };
        fade.Start();
    }

    // ---------- window life ----------
    protected override void SetVisibleCore(bool value)
    {
        if (firstShow)
        {
            firstShow = false;
            if (startHidden)
            {
                if (!IsHandleCreated)
                    CreateHandle();
                value = false;
            }
            else if (Intro != null && !Program.Linux && value)
                Program.Try(() => Opacity = 0); // start invisible, until TakeOver
        }
        base.SetVisibleCore(value);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!Program.Linux && !sampleMode)
        {
            Program.Try(() => wmTaskbarCreated = RegisterWindowMessage("TaskbarCreated"));
            RegisterQuickHotkey();
            RegisterClipKey();
            Clips.KeyChanged -= RegisterClipKey;
            Clips.KeyChanged += RegisterClipKey;
            XboxMic.KeyChanged -= RegisterClipKey;
            XboxMic.KeyChanged += RegisterClipKey;
            XboxMic.WantSettings = page =>
            {
                SettingsWindow.NextPage = page;
                OpenSettings();
            };
        } // tray re-add message + global quick-launch hotkey
        if (statsTimer.Enabled)
            return; // only once
        statsTimer.Start();
        ReadStats();
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                var s = SystemInfo.Specs();
                ui.Post(
                    delegate
                    {
                        monitor.SetSpecs(s);
                    },
                    null
                );
            }
        );
        weather.RefreshWeather();
        if (Settings.ShowNews && !Settings.Minimal)
            ticker.Start();
        Rescan();
        if (!sampleMode)
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    LauncherCheck.Start();
                    Thread.Sleep(8000);
                    Program.Try(Installs.GoOn);
                }
            ); // installs that weren't finished last time
        if (JustUpdated)
            tray.ShowBalloonTip(4000, Program.AppName + " updated", "You're now on version " + Program.Version + ".", ToolTipIcon.Info);
        if (!sampleMode)
            new Thread(() =>
            {
                // the upcoming games list: refresh it in the background when it's more than 6 hours old
                while (true)
                {
                    Thread.Sleep(20000);
                    Upcoming.Refresh();
                    Program.Try(() => GameNews.Refresh(games.ToList()));
                    Thread.Sleep(1800000);
                }
            })
            {
                IsBackground = true,
            }.Start();
        if (!sampleMode)
            new Thread(() =>
            {
                // look shortly after start, then every hour while Netbeast stays open
                Thread.Sleep(JustUpdated ? 60000 : 5000);
                while (true)
                {
                    if (Settings.CheckUpdates && !Program.Store)
                    {
                        Updater.Release r = null;
                        try
                        {
                            r = Updater.CheckNewer();
                        }
                        catch { }
                        if (r != null && r.Version != Settings.SkipVersion)
                            ui.Post(
                                delegate
                                {
                                    ShowUpdate(r);
                                },
                                null
                            );
                    }
                    Thread.Sleep(3600000);
                }
            })
            {
                IsBackground = true,
            }.Start();
        var listener = new Thread(() =>
        {
            while (true)
            {
                wake.WaitOne();
                ui.Post(
                    delegate
                    {
                        ShowFromTray();
                        RunCommand(TakeCommand());
                    },
                    null
                );
            }
        })
        {
            IsBackground = true,
        };
        listener.Start();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int RegisterWindowMessage(string msg);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mod, uint vk);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    int wmTaskbarCreated; // set on Windows in OnHandleCreated (calling user32 at type-init would crash the Linux build)

    bool hotkeyOn;

    static void QLog(string s)
    {
        Program.Log("quicklaunch.log", DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s);
    }

    public static string QuickKey = ""; // the search key that Windows gave Netbeast ("": none of them was free)

    // Register the global quick-launch hotkey. Ctrl+Alt+Space is first choice, but other apps may own it, so fall back.
    string quickFor; // the key from Settings that the search key was last asked for with

    void RegisterQuickHotkey()
    {
        if (sampleMode || !IsHandleCreated || (hotkeyOn && quickFor == Settings.QuickKey))
            return;
        if (Program.Linux && !XKeys.Possible)
            return; // a Wayland desktop doesn't let apps have a key that works anywhere
        if (hotkeyOn && !Program.Linux)
            Program.Try(() => UnregisterHotKey(Handle, HOTKEY_QUICK));
        hotkeyOn = false;
        QuickKey = "";
        quickFor = Settings.QuickKey;
        var combos = new List<object[]>
        {
            new object[] { MOD_CONTROL | MOD_ALT, VK_SPACE, "Ctrl+Alt+Space" },
            new object[] { MOD_CONTROL | MOD_SHIFT, VK_SPACE, "Ctrl+Shift+Space" },
            new object[] { MOD_CONTROL | MOD_ALT, (uint)0x47, "Ctrl+Alt+G" },
        };
        uint mod,
            vk;
        if (HotKeys.Parse(Settings.QuickKey, out mod, out vk))
            combos.Insert(0, new object[] { mod, vk, Settings.QuickKey }); // the one you picked first; Netbeast's own after it, in case another app has it
        foreach (var c in combos)
        {
            bool ok = false;
            int err = 0;
            Program.Try(() =>
            {
                if (Program.Linux)
                {
                    ok = XKeys.Take(
                        (uint)c[0],
                        (uint)c[1],
                        () =>
                            ui.Post(
                                delegate
                                {
                                    QuickPressed();
                                },
                                null
                            )
                    );
                    return;
                }
                ok = RegisterHotKey(Handle, HOTKEY_QUICK, (uint)c[0], (uint)c[1]);
                err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            });
            QLog("RegisterHotKey " + c[2] + " -> " + (ok ? "OK" : "FAILED (err " + err + ")"));
            if (ok)
            {
                hotkeyOn = true;
                QuickKey = (string)c[2];
                break;
            }
        }
        if (!hotkeyOn)
            QLog("no global hotkey could be registered (all combos in use by other apps)");
    }

    // The search key was pressed, anywhere: the search box opens, or closes when it's open
    void QuickPressed()
    {
        if (!IsDisposed)
            Program.Try(() => QuickLaunch.Toggle(games, g => Play(g)));
    }

    void RegisterClipKey()
    {
        if (sampleMode || !IsHandleCreated)
            return;
        RegisterQuickHotkey(); // (only when the search key was changed)
        if (Program.Linux)
            return; // the other keys are for things only Windows has
        uint mod,
            vk;
        if (clipKeyOn)
            Program.Try(() => UnregisterHotKey(Handle, HOTKEY_CLIP));
        if (voiceKeyOn)
            Program.Try(() => UnregisterHotKey(Handle, HOTKEY_VOICE));
        if (xboxKeyOn)
            Program.Try(() => UnregisterHotKey(Handle, HOTKEY_XBOXMIC));
        clipKeyOn = voiceKeyOn = xboxKeyOn = Clips.KeyTaken = Voice.KeyTaken = XboxMic.KeyTaken = false;
        if (XboxMic.Running && HotKeys.Parse(Settings.XboxMuteKey, out mod, out vk)) // only while Xbox bridge is open
        {
            uint a = mod,
                b = vk;
            Program.Try(() => xboxKeyOn = RegisterHotKey(Handle, HOTKEY_XBOXMIC, a | 0x4000, b));
            XboxMic.KeyTaken = !xboxKeyOn;
        }
        if (Settings.ClipOn && HotKeys.Parse(Settings.ClipKey, out mod, out vk))
        {
            uint a = mod,
                b = vk;
            Program.Try(() => clipKeyOn = RegisterHotKey(Handle, HOTKEY_CLIP, a | 0x4000, b));
            Clips.KeyTaken = !clipKeyOn;
        } // 0x4000: holding it down counts once
        if (HotKeys.Parse(Settings.VoiceKey, out mod, out vk))
        {
            uint a = mod,
                b = vk;
            Program.Try(() => voiceKeyOn = RegisterHotKey(Handle, HOTKEY_VOICE, a | 0x4000, b));
            Voice.KeyTaken = !voiceKeyOn;
        }
    }

    // The voice key: off when it's listening, on when it isn't
    void SwitchVoice()
    {
        if (Settings.Minimal)
        {
            ClipNote.Pop("Voice commands", "They\u2019re off in minimal mode.");
            return;
        }
        Settings.VoiceCommands = !Settings.VoiceCommands;
        Settings.Save();
        ApplyVoice(false);
        ClipNote.Pop(
            Settings.VoiceCommands ? "Voice commands on" : "Voice commands off",
            Settings.VoiceCommands
                ? "Say " + (Settings.VoiceWake ? "\u201CNetbeast, open\u201D" : "\u201COpen\u201D") + " and a game\u2019s name."
                : "Press " + Settings.VoiceKey + " to turn them on again."
        );
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_VOICE)
            Program.Try(SwitchVoice);
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_XBOXMIC)
        {
            int held = (int)((m.LParam.ToInt64() >> 16) & 0xFFFF); // which key it was
            Program.Try(() =>
            {
                if (Settings.XboxHoldToTalk)
                {
                    XboxMic.Hold(held); // on while the key is down
                    return;
                }
                var muted = XboxMic.Switch();
                if (muted != null)
                    ClipNote.Pop("Xbox bridge", muted.Value ? "Muted" : "Your microphone is on");
            });
        }
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_CLIP)
            Clips.Take(
                (title, text) =>
                    ui.Post(
                        delegate
                        {
                            if (!IsDisposed)
                                ClipNote.Pop(title, text);
                        },
                        null
                    )
            );
        // Windows re-creates the notification area (Explorer restart, etc.) and drops our tray icon - put it back.
        if (wmTaskbarCreated != 0 && m.Msg == wmTaskbarCreated)
            Program.Try(() =>
            {
                tray.Visible = false;
                tray.Visible = true;
            });
        // global quick-launch hotkey (Ctrl+Alt+Space): pop the search box from anywhere
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_QUICK)
            QuickPressed();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Program.Try(() => Displays.Remember(this));
        if (e.CloseReason == CloseReason.UserClosing && !exiting)
        {
            e.Cancel = true;
            Hide();
            if (!toldAboutTray)
            {
                toldAboutTray = true;
                tray.ShowBalloonTip(
                    3000,
                    "Netbeast is still running",
                    "Click the icon here to open it. Right-click it to exit.",
                    ToolTipIcon.Info
                );
            }
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        hoverWait.Stop();
        HoverCard.HideNow();
        PlayTracker.Quitting();
        if (hotkeyOn)
            Program.Try(() => UnregisterHotKey(Handle, HOTKEY_QUICK));
        if (clipKeyOn)
            Program.Try(() => UnregisterHotKey(Handle, HOTKEY_CLIP));
        if (voiceKeyOn)
            Program.Try(() => UnregisterHotKey(Handle, HOTKEY_VOICE));
        Overlay.Close();
        if (Sensor.Offered)
        {
            Sensor.WantFps(false);
            Sensor.StopLocalFps();
            Sensor.RequestStop();
        }
        Voice.Quit();
        DiscordLink.Quit();
        tray.Visible = false;
        tray.Dispose();
        statsTimer.Dispose();
        base.OnFormClosed(e);
    }

    void ShowFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
        StartHelperIfOn();
    }
}
