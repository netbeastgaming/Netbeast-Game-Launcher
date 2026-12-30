// Netbeast - settings page
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class SettingsWindow : Form
{
    readonly Label city = new Label
    {
        AutoSize = true,
        ForeColor = Color.White,
        Font = Theme.Font(11, FontStyle.Bold),
    };
    readonly Action cityChanged,
        newsChanged,
        displayChanged;
    bool launchersChanged;

    SettingsWindow(Action onCityChanged, Action onNewsChanged = null, Action onDisplayChanged = null)
    {
        cityChanged = onCityChanged;
        newsChanged = onNewsChanged;
        displayChanged = onDisplayChanged;
        Text = "Netbeast settings";
        ClientSize = new Size(Nav + 548, 700);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
        Native.BlackTitleBar(this);

        // Theme
        var theme = Section("\uD83C\uDFA8  Theme", 104);
        theme.Controls.Add(Note("Current theme", 16, 42));
        var holiday = Themes.ActiveHoliday();
        theme.Controls.Add(
            new Label
            {
                Text =
                    holiday != null
                        ? holiday.Emoji + " " + holiday.Name + " theme"
                        : Settings.Theme + (Settings.Accent != "" ? " with a custom accent" : ""),
                AutoSize = false,
                AutoEllipsis = true,
                Size = new Size(264, 24),
                Location = new Point(16, 62),
                ForeColor = Color.White,
                Font = Theme.Font(11, FontStyle.Bold),
            }
        );
        var themes = Theme.FlatButton("Open theme manager\u2026", 168, 36);
        themes.TextAlign = ContentAlignment.MiddleCenter;
        themes.Padding = Padding.Empty;
        themes.BackColor = Theme.Accent;
        themes.Location = new Point(292, 46);
        themes.Click += delegate
        {
            if (ThemeWindow.Open(this))
                Program.Restart();
        };
        theme.Controls.Add(themes);
        // (Holiday themes on/off lives in Settings -> Plugins now, with the other feature toggles)
        Page("Appearance", theme);

        // Weather
        var weather = Section("\u2600  Weather", 112);
        weather.Controls.Add(Note("Location", 16, 44));
        city.Location = new Point(16, 66);
        ShowCity();
        var change = Theme.FlatButton("Change location\u2026", 168, 36);
        change.TextAlign = ContentAlignment.MiddleCenter;
        change.Padding = Padding.Empty;
        change.BackColor = Theme.Accent;
        change.Location = new Point(292, 50);
        change.Click += delegate
        {
            var pick = CityPicker.Pick(this);
            if (pick == null)
                return;
            Settings.City = pick;
            Settings.Save();
            ShowCity();
            if (cityChanged != null)
                cityChanged();
        };
        weather.Controls.Add(city);
        weather.Controls.Add(change);
        Page("Appearance", weather);

        // Game launchers
        var shownStores = Library.Launchers.Where(OtherStores.Show).ToArray();
        var launchers = Section("\uD83D\uDDC2  Game launchers", 78 + (shownStores.Length + 1) / 2 * 34 + 42 + (Program.Linux ? 110 : 236));
        launchers.Controls.Add(Note("Turn a launcher off to hide its games from Netbeast.", 16, 40));
        launchers.Controls.Add(
            Note(
                Program.Linux
                    ? "Sign in to Epic and GOG below to install their games. The ones you have in the Heroic Games Launcher are found too."
                    : "Smaller ones, like Riot Games and HoYoPlay, are listed once you have games there. Games installed with Heroic are found too.",
                16,
                78 + (shownStores.Length + 1) / 2 * 34,
                450
            )
        );
        for (int i = 0; i < shownStores.Length; i++)
        {
            var store = shownStores[i];
            int x = 16 + (i % 2) * 230,
                y = 70 + (i / 2) * 34;
            var dot = new Label
            {
                Text = "\u25CF",
                AutoSize = true,
                Location = new Point(x, y + 1),
                ForeColor = Theme.StoreColor(store),
                Font = Theme.Font(12),
            };
            var box = new CheckBox
            {
                Text =
                    store == "Ubisoft" ? "Ubisoft Connect"
                    : store == "EA" ? "EA app"
                    : store == "Emulators" ? "Emulators & ROMs"
                    : store == "Amazon" ? (Program.Linux ? "Amazon (via Heroic)" : "Amazon")
                    : store == "Xbox" ? "Xbox / MS Store"
                    : store,
                Checked = !Settings.Hidden.Contains(store),
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(x + 20, y + 2),
                ForeColor = Color.White,
                Font = Theme.Font(10.5f),
                Cursor = Cursors.Hand,
            };
            box.CheckedChanged += delegate
            {
                if (box.Checked)
                    Settings.Hidden.Remove(store);
                else
                    Settings.Hidden.Add(store);
                Settings.Save();
                launchersChanged = true;
            };
            launchers.Controls.Add(dot);
            launchers.Controls.Add(box);
        }
        int at = 78 + (shownStores.Length + 1) / 2 * 34 + 48; // below that: what Netbeast does with their windows
        var minLaunch = Check("Minimize the launcher to the taskbar when a game starts", Settings.MinimizeLaunchers && !Program.Linux, at);
        minLaunch.Enabled = !Program.Linux;
        minLaunch.CheckedChanged += delegate
        {
            Settings.MinimizeLaunchers = minLaunch.Checked;
            Settings.Save();
        };
        launchers.Controls.Add(minLaunch);
        launchers.Controls.Add(
            Note(
                Program.Linux
                    ? "Available on Windows only."
                    : "When you start a game that opens its store launcher (Steam, Epic, Ubisoft, EA, Battle.net, Rockstar, GOG), Netbeast tucks the launcher window out of the way \u2014 it keeps running.",
                38,
                at + 24,
                440
            )
        );
        launchers.Controls[launchers.Controls.Count - 1].Height = 50;
        launchers.Controls.Add(
            Note(Program.Linux ? "" : "\u201CClose launchers after playing\u201D is in Settings \u2192 Plugins.", 16, at + 76)
        );
        if (!Program.Linux)
        {
            var closeAll = Check("Also close launchers that start with Windows", Settings.CloseStartupLaunchers, at + 106);
            launchers.Controls.Add(closeAll);
            closeAll.CheckedChanged += delegate
            {
                Settings.CloseStartupLaunchers = closeAll.Checked;
                Settings.Save();
            };
            var why = Note(
                "Netbeast closes launchers when nothing needs them, but leaves these open, because it looks like you want them running. With this on, they\u2019re closed after 2 minutes too. "
                    + "They still start with Windows, and open again when a game needs them. While Steam is closed, friends see you as offline.",
                38,
                at + 130,
                440
            );
            why.Height = 72;
            launchers.Controls.Add(why);
            var now = Note("", 38, at + 202, 440);
            launchers.Controls.Add(now);
            Program.Try(() =>
            {
                var l = LauncherStartup.List();
                now.Text =
                    l.Count == 0
                        ? "None of your launchers start with Windows."
                        : "Starts with Windows: " + string.Join(", ", l.ToArray()) + ".";
            });
        }
        Page("Games", launchers);

        // Controller
        var pad = Section("\uD83C\uDFAE  Controller", 120);
        pad.Controls.Add(Note("Turn controller navigation on or off in Settings \u2192 Plugins.", 16, 42));
        pad.Controls.Add(
            Note(
                "D-pad or stick to move, A to play, X for options, LB / RB to switch stores, Y to search, B to go back, Start for Settings. "
                    + "Netbeast only listens when it's the window in front, so it won't react while you're playing.",
                16,
                66,
                450
            )
        );
        pad.Controls[pad.Controls.Count - 1].Height = 50;
        Page("Controller", pad);

        // Keyboard & mouse mapping with AntiMicroX
        var am = Section("\u2328  Keyboard & mouse mapping", 232);
        var amUse = Check("Use AntiMicroX controller mapping", Settings.UseAntiMicro, 40);
        var amState = new Label
        {
            AutoSize = true,
            Location = new Point(16, 74),
            ForeColor = Color.White,
            Font = Theme.Font(10.5f, FontStyle.Bold),
        };
        bool amHere = AntiMicro.Installed;
        amState.Text = amHere ? "\u2714 AntiMicroX is installed" : "AntiMicroX isn't installed";
        var amNote = Note(
            "AntiMicroX (free, open source) turns controller buttons and sticks into keyboard keys and mouse moves, for games without controller support. "
                + "Make a profile in AntiMicroX, then right-click a game in Netbeast \u2192 Controller mapping to give it that profile: it loads when the game starts and unloads when it closes.",
            16,
            98,
            450
        );
        amNote.Height = 82;
        var amOpen = Theme.FlatButton(amHere ? "Open AntiMicroX" : "Get AntiMicroX", 150, 34);
        amOpen.TextAlign = ContentAlignment.MiddleCenter;
        amOpen.Padding = Padding.Empty;
        amOpen.BackColor = Theme.Accent;
        amOpen.Location = new Point(16, 182);
        amOpen.Click += delegate
        {
            Program.Try(() =>
            {
                if (AntiMicro.Installed)
                    AntiMicro.OpenApp();
                else
                    Program.Open(AntiMicro.Releases);
            });
        };
        var amCount = Note(
            Settings.Profiles.Count == 0
                ? "No games have a profile yet."
                : Settings.Profiles.Count + (Settings.Profiles.Count == 1 ? " game has" : " games have") + " a profile.",
            180,
            190,
            280
        );
        Action amShow = () =>
        {
            bool on = amUse.Checked;
            amState.Enabled = amNote.Enabled = amOpen.Enabled = amCount.Enabled = on;
            amState.ForeColor = on ? Color.White : Theme.Dim;
        };
        amUse.CheckedChanged += delegate
        {
            Settings.UseAntiMicro = amUse.Checked;
            Settings.Save();
            amShow();
        };
        amShow();
        am.Controls.Add(amUse);
        am.Controls.Add(amState);
        am.Controls.Add(amNote);
        am.Controls.Add(amOpen);
        am.Controls.Add(amCount);
        Page("Controller", am);

        // Polling rate. Linux: measure it. Windows: measure it here, change it with HIDUSBF
        if (Program.Linux)
        {
            var rate = Section("\uD83C\uDFAE  Polling rate", 118);
            var what = Note("See how many times a second your controller reports to the PC.", 16, 42, 450);
            what.Height = 22;
            var testIt = Theme.FlatButton("Test polling rate", 150, 34);
            testIt.TextAlign = ContentAlignment.MiddleCenter;
            testIt.Padding = Padding.Empty;
            testIt.BackColor = Theme.Accent;
            testIt.Location = new Point(16, 68);
            testIt.Click += delegate
            {
                PollingTester.Open(this);
            };
            rate.Controls.Add(what);
            rate.Controls.Add(testIt);
            Page("Controller", rate);
        }
        else
        {
            var oc = Section("\uD83D\uDE80  Polling rate overclock", 266);
            var ocState = new Label
            {
                AutoSize = true,
                Location = new Point(16, 42),
                ForeColor = Color.White,
                Font = Theme.Font(10.5f, FontStyle.Bold),
            };
            Action showOc = () => ocState.Text = HidUsbf.Installed ? "\u2714 HIDUSBF is installed" : "HIDUSBF isn't installed";
            showOc();
            var ocNote = Note(
                "Raising a USB controller's polling rate (for example from 125 to 1000 updates a second) is done by HIDUSBF, a free tool by LordOfMice that you download and run yourself. "
                    + "It works with PlayStation, Switch Pro and most other USB controllers, but not Xbox controllers, which use Microsoft's own driver. "
                    + "Its newest drivers are signed by Microsoft; its \u201Cpatching\u201D versions need Windows' Memory Integrity turned off. Some anti-cheat systems dislike changed drivers, so check before playing those games.",
                16,
                66,
                450
            );
            ocNote.Height = 120;
            var test = Theme.FlatButton("Test polling rate", 150, 34);
            var get = Theme.FlatButton("Get HIDUSBF", 120, 34);
            var setup = Theme.FlatButton("Open HIDUSBF setup\u2026", 170, 34);
            foreach (var b in new[] { test, get, setup })
            {
                b.TextAlign = ContentAlignment.MiddleCenter;
                b.Padding = Padding.Empty;
                b.BackColor = Theme.PanelHi;
            }
            test.BackColor = Theme.Accent;
            test.Location = new Point(16, 194);
            get.Location = new Point(172, 194);
            setup.Location = new Point(298, 194);
            test.Click += delegate
            {
                PollingTester.Open(this);
            };
            get.Click += delegate
            {
                Program.Try(() => Program.Open(HidUsbf.Page));
            };
            setup.Click += delegate
            {
                HidUsbf.OpenSetup(this);
                showOc();
            };
            oc.Controls.Add(ocState);
            oc.Controls.Add(ocNote);
            oc.Controls.Add(test);
            oc.Controls.Add(get);
            oc.Controls.Add(setup);
            oc.Controls.Add(Note("Test first, change the rate in HIDUSBF, then test again to see the difference.", 16, 236, 450));
            Page("Controller", oc);
        }

        // CPU temperature (Windows)
        if (Sensor.Offered || Program.Store)
            Page("Performance", HelperSection());

        // Performance
        var perf = Section("\u26A1  Performance", 132);
        perf.Controls.Add(Note("Game priority", 16, 42));
        var priority = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            Location = new Point(16, 62),
            Width = 240,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            Font = Theme.Font(10.5f),
        };
        priority.Items.Add(new Place { Label = "Normal (Windows decides)", Value = "Normal" });
        priority.Items.Add(new Place { Label = "Above normal", Value = "AboveNormal" });
        priority.Items.Add(new Place { Label = "High", Value = "High" });
        foreach (Place p in priority.Items)
            if (p.Value == Settings.Priority)
                priority.SelectedItem = p;
        if (priority.SelectedIndex < 0)
            priority.SelectedIndex = 0;
        priority.SelectedIndexChanged += delegate
        {
            var p = priority.SelectedItem as Place;
            if (p != null)
            {
                Settings.Priority = p.Value;
                Settings.Save();
            }
        };
        priority.Enabled = !Program.Linux;
        perf.Controls.Add(priority);
        var priorityNote = Note("", 16, 94, 450);
        perf.Controls.Add(priorityNote);
        Action sayPriority = () =>
        {
            bool high = Settings.Priority == "High" && !Program.Linux;
            priorityNote.ForeColor = high ? Color.FromArgb(240, 200, 90) : Theme.Dim;
            priorityNote.Text =
                Program.Linux ? "Available on Windows only."
                : high
                    ? "\u201CHigh\u201D can cause mouse, keyboard or controller lag in some games, and slows other apps down while you play. If a game feels laggy, choose Normal and restart the game."
                : "Above normal and High give games you start from Netbeast more of your CPU's time. Some games with anti-cheat don't allow it and are left as they are.";
        };
        sayPriority();
        priority.SelectedIndexChanged += delegate
        {
            sayPriority();
        };
        perf.Controls[perf.Controls.Count - 1].Height = 50;
        perf.Height = Math.Max(perf.Height, 152);
        Page("Performance", perf);

        // Plugins (the module hub: Netbeast's own features, on/off in one place)
        Page("Plugins", PluginsSection());
        Page("Plugins", AddOnsSection());

        // Steam (Windows): starred games straight from their own program
        if (!Program.Linux)
        {
            var steamBox = Section("\uD83D\uDCA8  Steam", 132);
            var steamDirect = Check("Start \u2605 Steam games without Steam", Settings.SteamDirect, 42);
            steamDirect.CheckedChanged += delegate
            {
                Settings.SteamDirect = steamDirect.Checked;
                Settings.Save();
            };
            steamBox.Controls.Add(steamDirect);
            var steamNote = Note(
                "Games marked \u2605 have no Steam copy protection, so they can run on their own. Steam's overlay, cloud saves and achievements aren't used for those sessions. Every other Steam game still opens through Steam.",
                38,
                68,
                440
            );
            steamNote.Height = 52;
            steamBox.Controls.Add(steamNote);
            Page("Games", steamBox);
        }

        // Epic Games (Windows)
        if (Program.Linux)
            Page("Games", LinuxSection());
        Page("Games", EpicSection());

        // GOG (Windows): the whole owned library via sign-in, no Galaxy needed
        Page("Games", GogSection());
        if (!Program.Linux)
        {
            Page("Games", OwnedSection("Amazon", "Amazon"));
            Page("Games", OwnedSection("EA", "EA"));
            Page("Games", OwnedSection("Ubisoft", "Ubisoft"));
        }

        // IGDB: game details and cover art
        // Hover card: details and achievements when the mouse rests on a game
        var hoverBox = Section("\uD83C\uDFC6  Achievements", 108);
        hoverBox.Controls.Add(
            Note(
                "Rest the mouse on a game to see its details. Steam games also show your progress, latest unlocks and what to get next. Click the card for the full list.",
                16,
                44,
                450
            )
        );
        hoverBox.Controls.Add(Note("Turn hover info cards on or off in Settings \u2192 Plugins.", 16, 80));
        Page("Games", hoverBox);

        Page("Games", IgdbSection());

        // Emulators
        var emus = Section("\uD83D\uDD79  Emulators & ROMs", 112);
        var emuNote = Note("", 16, 44, 260);
        emuNote.Height = 40;
        Action showEmus = () =>
            emuNote.Text =
                Settings.Emulators.Count == 0
                    ? "Add your emulators and ROM folders to show those games in your library."
                    : Settings.Emulators.Count
                        + (Settings.Emulators.Count == 1 ? " system set up: " : " systems set up: ")
                        + string.Join(", ", Settings.Emulators.Select(x => x.Name).ToArray());
        showEmus();
        var manage = Theme.FlatButton("Manage emulators\u2026", 168, 36);
        manage.TextAlign = ContentAlignment.MiddleCenter;
        manage.Padding = Padding.Empty;
        manage.BackColor = Theme.Accent;
        manage.Location = new Point(292, 44);
        manage.Click += delegate
        {
            if (EmulatorsWindow.Open(this))
            {
                launchersChanged = true;
                showEmus();
            }
        };
        emus.Controls.Add(emuNote);
        emus.Controls.Add(manage);
        Page("Games", emus);

        // Startup
        var startup = Section("\u23FB  Startup", 112);
        var autoStart = Check(Program.Linux ? "Start when I log in" : "Start with Windows", Startup.IsOn(), 44);
        var startNote = Note("", 38, 70, 440);
        bool settingStart = false;
        var useThis = new LinkLabel
        {
            Text = "Use this copy",
            AutoSize = true,
            Location = new Point(300, 47),
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
        };
        Action showStart = () =>
        {
            var other = autoStart.Checked ? Startup.OtherCopy() : null;
            useThis.Visible = other != null;
            startNote.Text =
                other != null ? "Windows opens the copy at " + other + ". Click \u201CUse this copy\u201D to open this one instead."
                : Program.Linux ? "Opens Netbeast quietly in the tray when you log in."
                : Startup.Blocked ? "It was turned off in Windows. Turn it on again in Windows Settings \u2192 Apps \u2192 Startup."
                : "Opens Netbeast quietly in the tray (by the clock) when you sign in to Windows.";
        };
        autoStart.CheckedChanged += delegate
        {
            if (settingStart)
                return;
            Startup.Set(autoStart.Checked);
            settingStart = true;
            if (Program.Store)
                autoStart.Checked = Startup.IsOn(); // Windows has the last word
            settingStart = false;
            showStart();
        };
        useThis.LinkClicked += delegate
        {
            Startup.Set(true);
            showStart();
        };
        showStart();
        startup.Controls.Add(autoStart);
        startup.Controls.Add(useThis);
        startup.Controls.Add(startNote);
        Page("General", startup);

        // Language
        var tongue = Section("\uD83C\uDF10  Language", 124);
        var tongues = Lang.All();
        var talk = new ComboBox
        {
            Location = new Point(16, 44),
            Width = 260,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
        };
        talk.Items.Add(Program.Linux ? "Same as the system" : "Same as Windows");
        foreach (var t in tongues)
            talk.Items.Add(t.Value);
        talk.SelectedIndex = tongues.FindIndex(t => t.Key == Settings.Language) + 1;
        var talkNote = Note(
            "Netbeast restarts to change its language. Parts that aren\u2019t translated yet stay in English.",
            16,
            78,
            448
        );
        tongue.Controls.Add(talk);
        tongue.Controls.Add(talkNote);
        talk.SelectionChangeCommitted += delegate
        {
            var to = talk.SelectedIndex <= 0 ? "" : tongues[talk.SelectedIndex - 1].Key;
            if (to == Settings.Language)
                return;
            var was = Lang.Code;
            Settings.Language = to;
            Settings.Save();
            Lang.Begin();
            if (Lang.Code != was)
                Program.Restart();
        };
        Page("General", tongue);

        if (!Program.Linux)
            Page("General", DiscordSection());

        // Sounds
        var sounds = Section("\uD83D\uDD0A  Sounds", 146);
        var sfx = Check("Play sound effects when choosing things in menus", Settings.MenuSounds, 44);
        sfx.CheckedChanged += delegate
        {
            Settings.MenuSounds = sfx.Checked;
            Settings.Save();
        };
        sounds.Controls.Add(sfx);
        sounds.Controls.Add(Note("Short clicks and ticks for buttons, menus and the controller. Untick to mute them.", 38, 70, 430));
        var introOn = Check("Play the intro's sound when Netbeast opens", Settings.IntroSound, 108);
        introOn.CheckedChanged += delegate
        {
            Settings.IntroSound = introOn.Checked;
            Settings.Save();
        };
        sounds.Controls.Add(introOn);
        Page("General", sounds);

        // Spotify player (Windows)
        if (!Program.Linux)
        {
            var sp = Section("\u266B  Spotify player", 108);
            var miniOn = Check("Show the mini Spotify player above the weather", Settings.MiniPlayer, 44);
            miniOn.CheckedChanged += delegate
            {
                Settings.MiniPlayer = miniOn.Checked;
                Settings.Save();
            };
            var spNote = Note(
                "The \u266B button at the top opens the big player. Both play the same song, playlist or album.",
                38,
                72,
                430
            );
            sp.Controls.Add(miniOn);
            sp.Controls.Add(spNote);
            Page("General", sp);
        }

        // Voice commands (Windows)
        if (!Program.Linux)
        {
            var voice = Section("\uD83C\uDFA4  Voice commands", 512);
            voice.Controls.Add(Note("Turn voice commands on or off in Settings \u2192 Plugins.", 16, 42));
            var wake = Check("Only when I say \u201CNetbeast\u201D first", Settings.VoiceWake, 70);
            var voiceNote = Note(
                "Say \u201CNetbeast, open Fortnite\u201D or \u201CNetbeast, close the game\u201D. You can also control the Spotify player: \u201Cskip song\u201D, \u201Cprevious song\u201D, \u201Cpause music\u201D or \u201Cplay music\u201D. Uses Windows\u2019 own speech recognition, on this PC: nothing you say is recorded or sent anywhere. A closed game gets 10 seconds to save and quit before it\u2019s stopped.",
                38,
                100,
                430
            );
            voiceNote.Height = 94;
            wake.CheckedChanged += delegate
            {
                Settings.VoiceWake = wake.Checked;
                Settings.Save();
            };
            voice.Controls.Add(wake);
            voice.Controls.Add(voiceNote);

            // Microphone picker
            voice.Controls.Add(
                new Label
                {
                    Text = "Microphone",
                    Location = new Point(16, 208),
                    AutoSize = true,
                    ForeColor = Color.White,
                    Font = Theme.Font(9, FontStyle.Bold),
                }
            );
            var mic = new ComboBox
            {
                Location = new Point(18, 230),
                Width = 440,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Theme.Panel,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = Theme.Font(10),
            };
            var micDevices = Mic.Devices();
            mic.Items.Add("System default microphone");
            foreach (var d in micDevices)
                mic.Items.Add(d);
            int micSel = micDevices.FindIndex(d => string.Equals(d, Settings.VoiceDevice, StringComparison.OrdinalIgnoreCase));
            mic.SelectedIndex = micSel >= 0 ? micSel + 1 : 0;
            mic.SelectedIndexChanged += delegate
            {
                Settings.VoiceDevice =
                    (mic.SelectedIndex >= 1 && mic.SelectedIndex - 1 < micDevices.Count) ? micDevices[mic.SelectedIndex - 1] : "";
                Settings.Save(); // voice restarts on the new device when this window closes
            };
            voice.Controls.Add(mic);
            voice.Controls.Add(
                Note(
                    Program.Linux
                        ? ""
                        : (
                            micDevices.Count == 0
                                ? "No microphones detected."
                                : "Tip: pick your real mic, not a virtual \u201Cmix\u201D device \u2014 those carry game audio and cause stray commands."
                        ),
                    18,
                    260,
                    448
                )
            );

            // Stray-command controls
            var games = Check("Let voice open and close games", Settings.VoiceGames, 300);
            games.CheckedChanged += delegate
            {
                Settings.VoiceGames = games.Checked;
                Settings.Save();
            };
            voice.Controls.Add(games);
            voice.Controls.Add(Note("Turn this off for music-only control \u2014 no game can be launched by voice.", 38, 326));
            var ask = Check("Count down before opening a game", Settings.VoiceConfirmOpen, 356);
            ask.CheckedChanged += delegate
            {
                Settings.VoiceConfirmOpen = ask.Checked;
                Settings.Save();
            };
            ask.Enabled = games.Checked;
            games.CheckedChanged += delegate
            {
                ask.Enabled = games.Checked;
            };
            voice.Controls.Add(ask);
            voice.Controls.Add(Note("The game opens after 7 seconds unless you click Cancel.", 38, 382));

            voice.Controls.Add(
                new Label
                {
                    Text = "Sensitivity",
                    Location = new Point(16, 412),
                    AutoSize = true,
                    ForeColor = Color.White,
                    Font = Theme.Font(9, FontStyle.Bold),
                }
            );
            var strict = new ComboBox
            {
                Location = new Point(18, 434),
                Width = 260,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Theme.Panel,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = Theme.Font(10),
            };
            strict.Items.AddRange(new object[] { "Relaxed \u2014 easiest to trigger", "Balanced", "Strict \u2014 fewest stray commands" });
            strict.SelectedIndex = Math.Max(0, Math.Min(2, Settings.VoiceStrictness));
            strict.SelectedIndexChanged += delegate
            {
                Settings.VoiceStrictness = strict.SelectedIndex;
                Settings.Save();
            };
            voice.Controls.Add(strict);
            voice.Controls.Add(Note("The key that turns voice commands off and on is in Settings \u2192 Hotkeys.", 16, 474, 448));
            Page("General", voice);
        }

        // (Game news on/off lives in Settings -> Plugins now, with the other feature toggles)

        // See-through windows
        var glass = Section("\u25D0  Transparency", 140);
        var see = Check("Make Netbeast's windows see-through", Settings.Transparent, 42);
        var level = new TrackBar
        {
            Minimum = 50,
            Maximum = 95,
            TickFrequency = 5,
            SmallChange = 1,
            LargeChange = 5,
            Value = Math.Max(50, Math.Min(95, Settings.OpacityLevel)),
            Location = new Point(34, 70),
            Width = 300,
            BackColor = Theme.Panel,
            AutoSize = false,
            Height = 32,
        };
        var levelText = Note("", 344, 76, 130);
        Action showLevel = () =>
        {
            levelText.Text = "Opacity " + level.Value + "%";
            level.Enabled = see.Checked;
        };
        showLevel();
        see.CheckedChanged += delegate
        {
            Settings.Transparent = see.Checked;
            Settings.Save();
            showLevel();
            Native.ApplyOpacityToAll();
        };
        level.ValueChanged += delegate
        {
            Settings.OpacityLevel = level.Value;
            showLevel();
            if (Settings.Transparent)
                Native.ApplyOpacityToAll();
        };
        level.MouseUp += delegate
        {
            Settings.Save();
        };
        level.KeyUp += delegate
        {
            Settings.Save();
        };
        glass.Controls.Add(see);
        glass.Controls.Add(level);
        glass.Controls.Add(levelText);
        glass.Controls.Add(Note("Lower is more see-through. Applies to every Netbeast window straight away.", 38, 106, 440));
        Page("Appearance", glass);

        // Displays
        var screens = Screen.AllScreens;
        var display = Section("\uD83D\uDDA5  Display", 120);
        display.Controls.Add(Note("Open Netbeast on", 16, 42));
        var displayPick = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            Location = new Point(16, 62),
            Width = 330,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            Font = Theme.Font(10.5f),
        };
        displayPick.Items.Add(new Place { Label = "Main display", Value = Displays.Main });
        for (int i = 0; i < screens.Length; i++)
            displayPick.Items.Add(new Place { Label = Displays.Describe(screens[i], i), Value = screens[i].DeviceName });
        displayPick.Items.Add(new Place { Label = "Wherever I last left it", Value = Displays.Last });
        foreach (Place p in displayPick.Items)
            if (p.Value == Settings.Monitor)
                displayPick.SelectedItem = p;
        if (displayPick.SelectedIndex < 0)
            displayPick.SelectedIndex = 0;
        displayPick.SelectedIndexChanged += delegate
        {
            var p = displayPick.SelectedItem as Place;
            if (p == null || p.Value == Settings.Monitor)
                return;
            Settings.Monitor = p.Value;
            Settings.Save();
            if (displayChanged != null)
                displayChanged();
        };
        display.Controls.Add(displayPick);
        display.Controls.Add(
            Note(
                screens.Length > 1
                    ? screens.Length + " displays connected. Changing this moves Netbeast there now."
                    : "Only one display is connected right now.",
                16,
                94,
                440
            )
        );
        Page("General", display);

        // Updates
        var updates = Section("\u2B07  Updates", 176);
        updates.Controls.Add(
            new Label
            {
                Text = "You have version " + Program.Version,
                AutoSize = true,
                Location = new Point(16, 42),
                ForeColor = Color.White,
                Font = Theme.Font(10.5f, FontStyle.Bold),
            }
        );
        var updateNote = Note(
            Program.Store ? "The Microsoft Store keeps Netbeast up to date by itself." : "Check GitHub for a newer version of Netbeast.",
            16,
            66,
            260
        );
        updateNote.Height = 40;
        var updateButton = Theme.FlatButton(Program.Store ? "Open the Store" : "Check for updates", 168, 36);
        updateButton.TextAlign = ContentAlignment.MiddleCenter;
        updateButton.Padding = Padding.Empty;
        updateButton.BackColor = Theme.Accent;
        updateButton.Location = new Point(292, 44);
        Updater.Release found = null;
        updateButton.Click += delegate
        {
            if (Program.Store)
            {
                Program.Try(() => Program.Open("ms-windows-store://downloadsandupdates"));
                return;
            }
            updateButton.Enabled = false;
            if (found == null)
            {
                updateNote.Text = "Checking...";
                System.Threading.ThreadPool.QueueUserWorkItem(
                    delegate
                    {
                        Updater.Release r = null;
                        string error = null;
                        try
                        {
                            r = Updater.CheckNewer();
                        }
                        catch (Exception x)
                        {
                            error = x.Message;
                        }
                        Program.Try(
                            () =>
                                BeginInvoke(
                                    (Action)(
                                        () =>
                                        {
                                            updateButton.Enabled = true;
                                            if (error != null)
                                                updateNote.Text = "Couldn't check: " + error;
                                            else if (r == null)
                                                updateNote.Text = "You're up to date.";
                                            else
                                            {
                                                found = r;
                                                updateNote.Text = "Version " + r.Version + " is available.";
                                                updateButton.Text = "Download and install";
                                            }
                                        }
                                    )
                                )
                        );
                    }
                );
            }
            else
            {
                updateNote.Text = "Downloading...";
                Updater.Download(
                    found,
                    pct => updateNote.Text = "Downloading... " + Math.Max(0, pct) + "%",
                    (error, file) =>
                    {
                        if (error != null)
                        {
                            updateButton.Enabled = true;
                            updateNote.Text = "Download failed: " + error.Message;
                            return;
                        }
                        updateNote.Text = "Installing and restarting...";
                        try
                        {
                            Updater.Install(file);
                        }
                        catch (Exception x)
                        {
                            updateButton.Enabled = true;
                            updateNote.Text =
                                "Couldn't install: "
                                + x.Message
                                + (Program.Linux ? "" : " Try moving Netbeast to a folder like C:\\Netbeast.");
                        }
                    }
                );
            }
        };
        var autoCheck = Check("Check for updates when Netbeast starts", Settings.CheckUpdates, 112);
        autoCheck.CheckedChanged += delegate
        {
            Settings.CheckUpdates = autoCheck.Checked;
            Settings.Save();
        };
        // a bad update: back to the version before
        var back = new LinkLabel
        {
            Text = "Go back to the version before\u2026",
            AutoSize = true,
            Location = new Point(17, 142),
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
            DisabledLinkColor = Theme.Dim,
            Font = Theme.Font(9),
        };
        back.LinkClicked += delegate
        {
            back.Enabled = updateButton.Enabled = false;
            updateNote.Text = "Looking for the version before\u2026";
            Action<string> stop = text =>
            {
                back.Enabled = updateButton.Enabled = true;
                updateNote.Text = text;
            };
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Updater.Release r = null;
                    string error = null;
                    try
                    {
                        r = GoBack.Find();
                    }
                    catch (Exception x)
                    {
                        error = x.Message;
                    }
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (error != null)
                                        {
                                            stop("Couldn't look: " + error);
                                            return;
                                        }
                                        if (r == null)
                                        {
                                            stop("There's no earlier version to go back to.");
                                            return;
                                        }
                                        if (!GoBack.Ask(this, r.Version))
                                        {
                                            stop("You're still on " + Program.Version + ".");
                                            return;
                                        }
                                        updateNote.Text = "Going back to " + r.Version + "\u2026";
                                        GoBack.To(
                                            r,
                                            pct => updateNote.Text = "Downloading... " + Math.Max(0, pct) + "%",
                                            problem =>
                                            {
                                                if (problem != null)
                                                    stop(problem);
                                            }
                                        );
                                    }
                                )
                            )
                    );
                }
            );
        };
        if (!Program.Store)
        {
            updates.Controls.Add(back);
            updates.Controls.Add(autoCheck);
        }
        else
            updates.Height = 112;
        updates.Controls.Add(updateNote);
        updates.Controls.Add(updateButton);
        Page("General", updates);

        Page("General", CloudSection());
        Page("General", CrashSection());

        // Reset to default
        var reset = Section("\u21BA  Reset", 146);
        reset.Controls.Add(
            Note(
                "Puts every setting back the way it was when Netbeast was first installed, then restarts Netbeast. Your favourites, the games you added, your connected accounts, save backups and play history are kept.",
                16,
                42,
                450
            )
        );
        reset.Controls[reset.Controls.Count - 1].Height = 54;
        var resetButton = Theme.FlatButton("Reset to default\u2026", 170, 32);
        resetButton.TextAlign = ContentAlignment.MiddleCenter;
        resetButton.Padding = Padding.Empty;
        resetButton.BackColor = Color.FromArgb(150, 40, 55);
        resetButton.Location = new Point(16, 100);
        resetButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 50, 70);
        resetButton.Click += delegate
        {
            if (
                MessageBox.Show(
                    this,
                    "Reset all settings to their defaults?\n\nNetbeast will restart. Your favourites, added games, connected accounts, save backups and play history stay as they are."
                        + (
                            CloudSave.On
                                ? "\n\nCloud save is turned off on this PC too, so it doesn\u2019t bring the old settings back."
                                : ""
                        ),
                    "Reset to default",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2
                ) != DialogResult.Yes
            )
                return;
            Settings.ResetToDefault();
            Startup.Set(false); // "Start with Windows" is off by default
            Program.Restart();
        };
        reset.Controls.Add(resetButton);
        Page("General", reset);

        // My channels
        var channels = Section("\uD83D\uDCFA  My channels", 166);
        channels.Controls.Add(
            new StreamLink("twitch.tv/netbeast", "Watch me live \u2014 click to open", "https://www.twitch.tv/netbeast", false)
            {
                Location = new Point(14, 42),
            }
        );
        channels.Controls.Add(
            new StreamLink("discord.gg/TypHTbM", "Join my Discord \u2014 click to open", "https://discord.gg/TypHTbM", true)
            {
                Location = new Point(14, 102),
            }
        );
        Page("Streaming", StreamerSection());
        if (!Program.Linux)
            Page("Streaming", ClipSection());
        if (!Program.Linux)
            Page("Hotkeys", HotkeysSection());
        Page("About", channels);

        // About
        var about = Section("\u2139  About", 110);
        about.Controls.Add(Note(Program.AppName + " " + Program.Version + (Program.Linux ? " \u00B7 Linux" : " \u00B7 Windows"), 16, 44));
        var link = new LinkLabel
        {
            Text = "github.com/netbeastgaming/Netbeast-Game-Launcher",
            AutoSize = true,
            Location = new Point(16, 62),
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
        };
        link.LinkClicked += delegate
        {
            Program.Try(() => Program.Open("https://github.com/netbeastgaming/Netbeast-Game-Launcher"));
        };
        about.Controls.Add(link);
        // One quiet ask, where people look for the version: the Store edition's own rating page, or a word about a star on GitHub
        // (the link above already goes there)
        if (Program.Store)
        {
            var rate = new LinkLabel
            {
                Text = "Rate Netbeast in the Microsoft Store",
                AutoSize = true,
                Location = new Point(16, 84),
                LinkColor = Theme.Cyan,
                ActiveLinkColor = Color.White,
            };
            rate.LinkClicked += delegate
            {
                Program.Try(() => Program.Open(Program.RateLink));
            };
            about.Controls.Add(rate);
        }
        else
            about.Controls.Add(Note("Like Netbeast? A star on GitHub helps others find it.", 16, 84));
        Page("About", about);

        var bottom = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 60,
            Padding = new Padding(24, 10, 24, 14),
        };
        var done = Theme.FlatButton("Done", 120, 36);
        done.TextAlign = ContentAlignment.MiddleCenter;
        done.Padding = Padding.Empty;
        done.BackColor = Theme.PanelHi;
        done.Dock = DockStyle.Right;
        done.DialogResult = DialogResult.OK;
        bottom.Controls.Add(done);
        AcceptButton = done;
        CancelButton = done;
        pages["Games"].Controls.SetChildIndex(launchers, 2); // which launchers to show comes first
        pages["Performance"].Controls.SetChildIndex(perf, 2);
        var content = new Panel { Dock = DockStyle.Fill };
        foreach (var page in pages)
            content.Controls.Add(page.Value);
        content.Controls.Add(noMatch);
        Controls.Add(content);
        Controls.Add(bottom);
        Controls.Add(BuildNav());
        ShowPage(pages.ContainsKey(lastPage) ? lastPage : "General");
        Sfx.Hook(this);
    }

    // ---------- pages: a list of categories on the left, one page of sections on the right ----------
    const int Nav = 196;
    static string lastPage = "General"; // reopening Settings goes back to the page you were on
    public static string ReconnectOnOpen; // a platform to start connecting as soon as the window is open
    public static string NextPage
    {
        set { lastPage = value; }
    }
    static readonly string[][] Categories =
    {
        new[] { "General", "\u2699", "Startup, display and updates" },
        new[] { "Appearance", "\uD83C\uDFA8", "Theme, weather and transparency" },
        new[] { "Games", "\uD83C\uDFAE", "Launchers, Epic, emulators" },
        new[] { "Performance", "\u26A1", Program.Store ? "Game priority" : "Game priority and CPU temperature" },
        new[] { "Plugins", "\uD83E\uDDE9", "Turn Netbeast's features on and off" },
        new[] { "Controller", "\uD83D\uDD79", "Use a gamepad in Netbeast" },
        new[] { "Hotkeys", "\u2328", "Keys that work anywhere, also in a game" },
        new[] { "Streaming", "\uD83D\uDCFA", "Streamer mode: your stream category follows your games" },
        new[] { "About", "\u2139", "Version and my channels" },
    };
    readonly System.Collections.Generic.Dictionary<string, FlowLayoutPanel> pages = new System.Collections.Generic.Dictionary<
        string,
        FlowLayoutPanel
    >();
    readonly System.Collections.Generic.Dictionary<string, Button> navButtons = new System.Collections.Generic.Dictionary<string, Button>();

    void Page(string name, Control section)
    {
        FlowLayoutPanel page;
        if (!pages.TryGetValue(name, out page))
        {
            page = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(24, 20, 24, 10),
                AutoScroll = true,
                Visible = false,
            };
            var info = Categories.First(c => c[0] == name);
            page.Controls.Add(
                new Label
                {
                    Text = name,
                    AutoSize = true,
                    Font = Theme.Font(20, FontStyle.Bold),
                    Margin = new Padding(0, 0, 0, 2),
                }
            );
            page.Controls.Add(
                new Label
                {
                    Text = info[2],
                    AutoSize = true,
                    ForeColor = Theme.Dim,
                    Font = Theme.Font(10),
                    Margin = new Padding(2, 0, 0, 16),
                }
            );
            pages[name] = page;
        }
        page.Controls.Add(section);
    }

    Control BuildNav()
    {
        var nav = new Panel
        {
            Dock = DockStyle.Left,
            Width = Nav,
            BackColor = Theme.Panel,
            Padding = new Padding(12, 20, 12, 12),
        };
        var title = new Label
        {
            Text = "Settings",
            Location = new Point(18, 18),
            AutoSize = true,
            Font = Theme.Font(14, FontStyle.Bold),
            ForeColor = Color.White,
        };
        nav.Controls.Add(title);
        // search: shows only the settings that mention what you type
        var searchBox = new Card
        {
            Location = new Point(12, 56),
            Size = new Size(Nav - 24, 32),
            BackColor = Theme.PanelHi,
            Padding = new Padding(8, 6, 6, 2),
        };
        var search = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            Font = Theme.Font(10),
        };
        Theme.Placeholder(search, "Search settings");
        searchBox.Controls.Add(search);
        nav.Controls.Add(searchBox);
        search.TextChanged += delegate
        {
            Filter(search.Text);
        };
        search.KeyDown += (o, e) =>
        {
            if (e.KeyCode == Keys.Escape && search.Text != "")
            {
                search.Text = "";
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
        };
        int y = 100;
        foreach (var c in Categories)
        {
            if (!pages.ContainsKey(c[0]))
                continue;
            string name = c[0];
            var b = Theme.MenuButton(c[1] + "  " + name, Nav - 24, 40);
            b.Location = new Point(12, y);
            b.Font = Theme.Font(10.5f);
            b.Click += delegate
            {
                ShowPage(name);
            };
            nav.Controls.Add(b);
            navButtons[name] = b;
            y += 46;
        }
        return nav;
    }

    // ---------- search ----------
    readonly Label noMatch = new Label
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Theme.Dim,
        Font = Theme.Font(11),
        Visible = false,
    };
    string filter = "";

    static string AllText(Control c)
    {
        var b = new System.Text.StringBuilder(c.Text ?? "");
        var combo = c as ComboBox;
        if (combo != null && combo.Items.Count <= 60)
            foreach (var item in combo.Items)
                b.Append(' ').Append(item);
        foreach (Control child in c.Controls)
            b.Append(' ').Append(AllText(child));
        return b.ToString();
    }

    internal static bool Matches(string text, string query)
    {
        var t = (text ?? "").ToLowerInvariant();
        return query.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(w => t.Contains(w));
    }

    void Filter(string query)
    {
        filter = (query ?? "").Trim();
        string first = null;
        foreach (var p in pages)
        {
            var info = Categories.First(c => c[0] == p.Key);
            bool wholePage = filter != "" && Matches(p.Key + " " + info[2], filter); // "streaming", "controller"...: the whole page
            bool any = false;
            for (int i = 2; i < p.Value.Controls.Count; i++)
            { // the first two are the page's title and description
                var section = p.Value.Controls[i];
                bool show = filter == "" || wholePage || Matches(AllText(section), filter);
                section.Visible = show;
                any |= show;
            }
            if (navButtons.ContainsKey(p.Key))
                navButtons[p.Key].Visible = filter == "" || any;
            if (any && first == null)
                first = p.Key;
        }
        // the nav buttons close up around the hidden ones
        int y = 100;
        foreach (var c in Categories)
        {
            Button b;
            if (navButtons.TryGetValue(c[0], out b) && b.Visible)
            {
                b.Top = y;
                y += 46;
            }
        }
        noMatch.Text = "No settings match \u201C" + filter + "\u201D";
        noMatch.Visible = filter != "" && first == null;
        if (noMatch.Visible)
        {
            foreach (var p in pages)
                p.Value.Visible = false;
            noMatch.BringToFront();
            return;
        }
        if (filter == "")
        {
            ShowPage(lastPage);
            return;
        }
        bool currentHas = pages.ContainsKey(lastPage) && navButtons.ContainsKey(lastPage) && navButtons[lastPage].Visible;
        ShowPage(currentHas ? lastPage : first);
    }

    void ShowPage(string name)
    {
        lastPage = name;
        noMatch.Visible = false;
        if (name == "Hotkeys" && hotkeysSay != null)
            hotkeysSay();
        foreach (var p in pages)
            p.Value.Visible = p.Key == name;
        foreach (var b in navButtons)
        {
            bool on = b.Key == name;
            b.Value.BackColor = on ? Theme.Accent : Theme.Panel;
            b.Value.Font = Theme.Font(10.5f, on ? FontStyle.Bold : FontStyle.Regular);
        }
    }

    // Cloud save: a folder that OneDrive, Dropbox, Google Drive or similar keeps the same on every PC
    static List<string[]> drivesFound;
    static bool? helperSetUp;

    // Finds something out in the background and hands it to the window, if it's still open
    void Later<T>(Func<T> find, Action<T> then)
    {
        Action go = () =>
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    T got;
                    try
                    {
                        got = find();
                    }
                    catch
                    {
                        return;
                    }
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (!IsDisposed)
                                            Program.Try(() => then(got));
                                    }
                                )
                            )
                    );
                }
            );
        if (IsHandleCreated)
            go();
        else
        {
            EventHandler once = null;
            once = delegate
            {
                HandleCreated -= once;
                go();
            };
            HandleCreated += once;
        }
    }

    void ShowCity()
    {
        if (string.IsNullOrEmpty(Settings.City))
        {
            city.Text = "No city chosen yet";
            return;
        }
        if (OnAir.Private)
        {
            city.Text = OnAir.Instead;
            return;
        }
        var c = Settings.City;
        int bar = c.IndexOf('|');
        city.Text = bar > 0 ? c.Substring(0, bar) : c;
    }

    // A small dark box asking for one line of text; null when cancelled
    internal static string PromptFor(IWin32Window owner, string title, string text, string value)
    {
        using (
            var f = new Form
            {
                Text = title,
                ClientSize = new Size(460, 190),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                BackColor = Theme.Bg,
                ForeColor = Color.White,
                Font = Theme.Font(10),
            }
        )
        {
            Native.BlackTitleBar(f);
            f.Controls.Add(
                new Label
                {
                    Text = text,
                    Location = new Point(20, 16),
                    Size = new Size(420, 76),
                    ForeColor = Color.Gainsboro,
                }
            );
            var box = new TextBox
            {
                Text = value,
                Location = new Point(20, 98),
                Width = 420,
                BackColor = Theme.PanelHi,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
            };
            f.Controls.Add(box);
            var ok = Theme.FlatButton("OK", 100, 34);
            ok.TextAlign = ContentAlignment.MiddleCenter;
            ok.Padding = Padding.Empty;
            ok.BackColor = Theme.Accent;
            ok.Location = new Point(226, 140);
            ok.DialogResult = DialogResult.OK;
            var cancel = Theme.FlatButton("Cancel", 100, 34);
            cancel.TextAlign = ContentAlignment.MiddleCenter;
            cancel.Padding = Padding.Empty;
            cancel.BackColor = Theme.PanelHi;
            cancel.Location = new Point(340, 140);
            cancel.DialogResult = DialogResult.Cancel;
            f.Controls.Add(ok);
            f.Controls.Add(cancel);
            f.AcceptButton = ok;
            f.CancelButton = cancel;
            return f.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
        }
    }

    Action hotkeysSay; // what the Hotkeys page says about each key, again (something may have changed on another page)

    // Every key that works anywhere, in one place
    Control HotkeysSection()
    {
        var box = Section("\u2328  Hotkeys", 470);
        box.Controls.Add(Note("Click a box and press the keys you want. They work in games too. Backspace: no key.", 16, 42, 448));
        var says = new System.Collections.Generic.List<Action>();
        Action all = () =>
        {
            foreach (var a in says)
                a();
        };
        int y = 80;
        // name, the key now, may be empty, what to do with a new key, what's wrong with it (or ""), a line about it
        Action<string, Func<string>, bool, Action<string>, Func<string>, string> row = (name, now, empty, pick, wrong, about) =>
        {
            box.Controls.Add(
                new Label
                {
                    Text = name,
                    Location = new Point(16, y),
                    AutoSize = true,
                    ForeColor = Color.White,
                    Font = Theme.Font(9, FontStyle.Bold),
                }
            );
            var warn = new Label
            {
                Location = new Point(208, y + 26),
                Size = new Size(260, 20),
                ForeColor = Color.FromArgb(255, 190, 120),
                Font = Theme.Font(9),
            };
            var key = new KeyBox(now(), empty) { Location = new Point(18, y + 22), Width = 180 };
            key.Picked += n =>
            {
                pick(n);
                all();
            };
            box.Controls.Add(key);
            box.Controls.Add(warn);
            says.Add(() => warn.Text = wrong());
            box.Controls.Add(Note(about, 16, y + 50, 448));
            y += 96;
        };
        Func<string, string, string> twice = (mine, what) =>
        {
            var other = HotKeys.SameAs(
                mine,
                what,
                new[]
                {
                    new[] { "search", MainForm.QuickKey },
                    new[] { "clip", Settings.ClipOn ? Settings.ClipKey : "" },
                    new[] { "voice commands", Settings.VoiceKey },
                    new[] { "Xbox bridge", Settings.XboxMuteKey },
                }
            );
            return other == null ? null
                : other == "search" ? "Also the search key."
                : other == "clip" ? "Also the clip key."
                : other == "voice commands" ? "Also the voice commands key."
                : "Also the Xbox bridge key.";
        };
        const string taken = "Another app uses that key. Pick another.";
        row(
            "Search for a game",
            () => Settings.QuickKey,
            true,
            n =>
            {
                Settings.QuickKey = n;
                Settings.Save();
                Clips.Tell();
            },
            () =>
                MainForm.QuickKey == "" ? "Other apps use this key, and the ones Netbeast tries."
                : Settings.QuickKey == "" ? "Netbeast picked " + MainForm.QuickKey + "."
                : twice(Settings.QuickKey, "search")
                    ?? (
                        string.Equals(MainForm.QuickKey, Settings.QuickKey, StringComparison.OrdinalIgnoreCase)
                            ? ""
                            : "Another app uses that key. Using " + MainForm.QuickKey + "."
                    ),
            "Opens a small search box over whatever you\u2019re doing. No key set: Netbeast picks one that\u2019s free."
        );
        row(
            "Keep the moment (clip)",
            () => Settings.ClipKey,
            false,
            n =>
            {
                Settings.ClipKey = n;
                Settings.Save();
                Clips.Tell();
            },
            () =>
                !Settings.ClipOn
                    ? "Off: turn it on in Settings \u2192 Streaming."
                    : twice(Settings.ClipKey, "clip") ?? (Clips.KeyTaken ? taken : ""),
            "Keeps what just happened in your game, as a clip or a marked spot."
        );
        row(
            "Voice commands off and on",
            () => Settings.VoiceKey,
            true,
            n =>
            {
                Settings.VoiceKey = n;
                Settings.Save();
                Clips.Tell();
            },
            () => twice(Settings.VoiceKey, "voice commands") ?? (Settings.VoiceKey != "" && Voice.KeyTaken ? taken : ""),
            "Stops Netbeast listening, and starts it again."
        );
        row(
            "Xbox bridge microphone",
            () => Settings.XboxMuteKey,
            true,
            n => XboxMic.SetKey(n),
            () => twice(Settings.XboxMuteKey, "Xbox bridge") ?? (Settings.XboxMuteKey != "" && XboxMic.KeyTaken ? taken : ""),
            "Mutes and unmutes your microphone on the Xbox, or is the key you hold to talk. Which of the two: \u201CHold to talk\u201D in the Xbox bridge."
        );
        all();
        hotkeysSay = all;
        return box;
    }

    static Panel Section(string title, int height)
    {
        var p = new Card
        {
            Width = 480,
            Height = height,
            BackColor = Theme.Panel,
            Margin = new Padding(0, 0, 0, 12),
        };
        p.Controls.Add(
            new Label
            {
                Text = title,
                UseMnemonic = false,
                AutoSize = true,
                Location = new Point(14, 12),
                Font = Theme.Font(11, FontStyle.Bold),
                ForeColor = Color.White,
            }
        );
        return p;
    }

    static Label Note(string text, int x, int y, int width = 0)
    {
        var l = new Label
        {
            Text = text,
            Location = new Point(x, y),
            ForeColor = Theme.Dim,
            Font = Theme.Font(9),
        };
        if (width > 0)
        {
            l.Size = new Size(width, 34);
        }
        else
            l.AutoSize = true;
        return l;
    }

    static CheckBox Check(string text, bool on, int y)
    {
        return new CheckBox
        {
            Text = text,
            Checked = on,
            AutoSize = true,
            Location = new Point(16, y),
            ForeColor = Color.White,
            Font = Theme.Font(10.5f),
            Cursor = Cursors.Hand,
        };
    }

    public static void Open(
        IWin32Window owner,
        Action onCityChanged,
        Action onLaunchersChanged,
        Action onNewsChanged = null,
        Action onDisplayChanged = null
    )
    {
        using (var f = new SettingsWindow(onCityChanged, onNewsChanged, onDisplayChanged))
        {
            f.ShowDialog(owner);
            if (f.launchersChanged && onLaunchersChanged != null)
                onLaunchersChanged();
        }
    }
}
