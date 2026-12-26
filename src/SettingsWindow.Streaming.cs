// Netbeast - settings: streamer mode, OBS and clips
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class SettingsWindow
{
    Control StreamerSection()
    {
        var box = Section("\uD83D\uDCFA  Streamer mode", 600);
        var pointer = Note(
            Parts.Shown("streaming")
                ? "Turn streamer mode on or off with the button next to the search bar."
                : "Its button is hidden. Turn Streaming on in Settings \u2192 Plugins to see it.",
            16,
            42
        );
        box.Controls.Add(pointer);
        var intro = Note(
            "When you start a game from Netbeast, your stream's category switches to that game automatically. When the game closes, it switches to the category you pick below.",
            38,
            66,
            430
        );
        intro.Height = 54;
        box.Controls.Add(intro);

        // platforms
        box.Controls.Add(
            new Label
            {
                Text = "Platforms",
                AutoSize = true,
                Location = new Point(16, 124),
                ForeColor = Theme.Dim,
                Font = Theme.Font(9, FontStyle.Bold),
            }
        );
        var test = Theme.FlatButton("Test connections", 126, 26);
        test.TextAlign = ContentAlignment.MiddleCenter;
        test.Padding = Padding.Empty;
        test.BackColor = Theme.PanelHi;
        test.Location = new Point(330, 118);
        var testNote = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            Size = new Size(232, 18),
            Location = new Point(92, 124),
            ForeColor = Theme.Dim,
            Font = Theme.Font(9),
            UseMnemonic = false,
        };
        box.Controls.Add(test);
        box.Controls.Add(testNote);
        var rows = new List<Action>();
        var health = new HoverTips();
        box.Disposed += delegate
        {
            health.Dispose();
        };
        int y = 152;
        Func<string, bool, Action<bool>, Func<bool>, Func<string>, Action, Action, int> row = (
            name,
            ticked,
            tick,
            connected,
            who,
            connect,
            disconnect
        ) =>
        {
            var cb = new CheckBox
            {
                Text = name,
                Checked = ticked,
                AutoSize = true,
                Location = new Point(16, y + 4),
                ForeColor = Color.White,
                Font = Theme.Font(10.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            cb.CheckedChanged += delegate
            {
                tick(cb.Checked);
                Settings.Save();
            };
            var st = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Size = new Size(222, 20),
                Location = new Point(120, y + 7),
                ForeColor = Theme.Dim,
                UseMnemonic = false,
            };
            var b = Theme.FlatButton("", 110, 30);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.Location = new Point(346, y);
            Action show = () =>
            {
                bool c = connected(),
                    lost = StreamHealth.IsLost(name);
                var r = StreamHealth.Last(name);
                bool ok = c && r != null && r.State == StreamHealth.State.Ok,
                    unsure = c && r != null && r.State == StreamHealth.State.Unknown;
                st.Text =
                    lost ? "\u26A0 Signed out \u2014 reconnect it"
                    : !c ? "Not connected"
                    : unsure ? "? Couldn\u2019t test it just now"
                    : "\u2714 " + who() + (ok ? " \u2014 working" : "");
                st.ForeColor =
                    lost || unsure ? Color.FromArgb(255, 190, 120)
                    : ok ? Color.FromArgb(90, 220, 140)
                    : Theme.Dim;
                health.SetToolTip(
                    st,
                    unsure ? (r.Note.StartsWith(name) ? "" : name + " ") + r.Note.TrimEnd('.') + ". You\u2019re still signed in." : ""
                );
                b.Text =
                    c ? "Disconnect"
                    : lost ? "Reconnect"
                    : "Connect\u2026";
                b.BackColor = c ? Theme.PanelHi : Theme.Accent;
            };
            show();
            rows.Add(show);
            if (ReconnectOnOpen == name)
            {
                ReconnectOnOpen = null;
                Shown += delegate
                {
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (!connected())
                                    b.PerformClick();
                            }
                        )
                    );
                };
            }
            b.Click += delegate
            {
                if (connected())
                {
                    disconnect();
                    StreamHealth.Forget(name);
                }
                else
                {
                    connect();
                    if (connected())
                    {
                        StreamHealth.Forget(name);
                        cb.Checked = true;
                        StreamerMode.EnsureIdle();
                    }
                }
                show();
            };
            box.Controls.Add(cb);
            box.Controls.Add(st);
            box.Controls.Add(b);
            y += 38;
            return y;
        };
        row(
            "Twitch",
            Settings.StreamTwitch,
            v => Settings.StreamTwitch = v,
            () => TwitchStream.Connected,
            () => TwitchStream.Login,
            () => ConnectPlatform("Twitch"),
            TwitchStream.Disconnect
        );
        row(
            "Kick",
            Settings.StreamKick,
            v => Settings.StreamKick = v,
            () => KickStream.Connected,
            () => KickStream.Login,
            () => ConnectPlatform("Kick"),
            KickStream.Disconnect
        );
        row(
            "Rumble",
            Settings.StreamRumble,
            v => Settings.StreamRumble = v,
            () => RumbleStream.Connected,
            () => RumbleStream.Login,
            () => RumbleConnect.Run(this),
            RumbleStream.Disconnect
        );
        { // TikTok goes through StreamElements SE.Live (no sign-in here)
            var cb = new CheckBox
            {
                Text = "TikTok",
                Checked = Settings.StreamTikTok,
                AutoSize = true,
                Location = new Point(16, y + 4),
                ForeColor = Color.White,
                Font = Theme.Font(10.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            cb.CheckedChanged += delegate
            {
                Settings.StreamTikTok = cb.Checked;
                Settings.Save();
            };
            bool found = !Program.Linux && SELiveTikTok.Found;
            var st = new Label
            {
                AutoSize = true,
                Location = new Point(120, y + 7),
                ForeColor = found ? Theme.Dim : Color.FromArgb(255, 190, 120),
                UseMnemonic = false,
                Text = found ? "\u2714 through StreamElements SE.Live" : "\u2013 StreamElements SE.Live needs to be installed",
            };
            box.Controls.Add(cb);
            box.Controls.Add(st);
            if (!found)
            {
                var get = new LinkLabel
                {
                    Text = "Get StreamElements SE.Live",
                    AutoSize = true,
                    Location = new Point(132, y + 29),
                    LinkColor = Theme.Cyan,
                    ActiveLinkColor = Color.White,
                };
                get.LinkClicked += delegate
                {
                    Program.Try(() => Program.Open("https://streamelements.com/obslive"));
                };
                box.Controls.Add(get);
                y += 22;
            }
            y += 38;
        }
        row(
            "YouTube",
            Settings.StreamYouTube,
            v => Settings.StreamYouTube = v,
            () => YouTubeStream.Connected,
            () => YouTubeStream.Login,
            () => ConnectPlatform("YouTube"),
            YouTubeStream.Disconnect
        );
        box.Controls.Add(
            Note(
                "YouTube has no per-game categories that other apps can set, so there it switches between Gaming and the closest YouTube category.",
                16,
                y + 2,
                440
            )
        );
        y += 40;
        var tiktokNote = Note(
            "TikTok: Netbeast sets the category in SE.Live for your next Go Live. The first time you play a game, pick its TikTok category in SE.Live and Netbeast remembers it.",
            16,
            y - 2,
            440
        );
        tiktokNote.Height = 52;
        box.Controls.Add(tiktokNote);
        y += 56;

        // testing the connections (nothing on the stream is changed)
        Action showTest = () =>
        {
            foreach (var r in rows)
                r();
            test.Text = StreamHealth.Checking ? "Testing\u2026" : "Test connections";
            var on = StreamHealth.Platforms.Where(p => StreamHealth.Connected(p) || StreamHealth.IsLost(p)).ToList();
            var lost = on.Where(StreamHealth.IsLost).ToList();
            var tested = on.Select(StreamHealth.Last).Where(r => r != null).ToList();
            testNote.Text =
                StreamHealth.Checking ? "Asking each platform\u2026"
                : on.Count == 0 ? "Connect a platform first"
                : lost.Count > 0 ? StreamHealth.Names(lost) + (lost.Count == 1 ? " needs reconnecting" : " need reconnecting")
                : tested.Count < on.Count ? ""
                : tested.Any(r => r.State == StreamHealth.State.Unknown) ? "Some couldn\u2019t be tested \u2014 try again"
                : "All working (tested " + tested.Min(r => r.At).ToShortTimeString() + ")";
            testNote.ForeColor = lost.Count > 0 ? Color.FromArgb(255, 190, 120) : Theme.Dim;
        };
        Action checkedNow = () =>
            Program.Try(
                () =>
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (!box.IsDisposed)
                                    showTest();
                            }
                        )
                    )
            );
        StreamHealth.Changed += checkedNow;
        box.Disposed += delegate
        {
            StreamHealth.Changed -= checkedNow;
        };
        test.Click += delegate
        {
            StreamHealth.Run();
            showTest();
        };
        showTest();

        // category when not playing
        box.Controls.Add(
            new Label
            {
                Text = "What category do you want your stream in after the game closes?",
                UseMnemonic = false,
                AutoSize = true,
                Location = new Point(16, y),
                ForeColor = Color.White,
            }
        );
        var cat = new ComboBox
        {
            Location = new Point(16, y + 22),
            Width = 300,
            DropDownStyle = ComboBoxStyle.DropDown,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
        };
        cat.Items.AddRange(StreamerMode.IdleCategories);
        cat.Text = StreamerMode.IdleCategory;
        cat.TextChanged += delegate
        {
            Settings.StreamIdleCategory = cat.Text.Trim();
            Settings.Save();
        };
        box.Controls.Add(cat);
        var catNote = Note(
            TwitchStream.Connected ? "Twitch's categories: type to search." : "Connect Twitch to list all of its categories.",
            326,
            y + 22,
            140
        );
        catNote.Height = 36;
        box.Controls.Add(catNote);
        // with Twitch connected, the list comes from Twitch itself: its most watched categories, then a search as you type
        var searchTimer = new Timer { Interval = 450 };
        int searchRound = 0;
        Action<string> fill = query =>
        {
            if (!TwitchStream.Connected)
                return;
            int mine = ++searchRound;
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    System.Collections.Generic.List<string> names = null;
                    try
                    {
                        names = TwitchStream.CategoryNames(query);
                    }
                    catch { }
                    if (names == null || names.Count == 0)
                        return;
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (mine != searchRound || cat.IsDisposed)
                                            return;
                                        var typed = cat.Text;
                                        int caret = cat.SelectionStart;
                                        cat.BeginUpdate();
                                        cat.Items.Clear();
                                        if (string.IsNullOrWhiteSpace(query))
                                            cat.Items.AddRange(StreamerMode.IdleCategories); // the usual non-game ones first
                                        foreach (var n in names)
                                            if (!cat.Items.Contains(n))
                                                cat.Items.Add(n);
                                        cat.EndUpdate();
                                        cat.Text = typed;
                                        cat.SelectionStart = Math.Min(caret, typed.Length);
                                        cat.SelectionLength = 0;
                                        if (!string.IsNullOrWhiteSpace(query) && cat.Focused)
                                        {
                                            cat.DroppedDown = true;
                                            Cursor.Current = Cursors.Default;
                                            cat.Text = typed;
                                            cat.SelectionStart = Math.Min(caret, typed.Length);
                                        }
                                    }
                                )
                            )
                    );
                }
            );
        };
        cat.TextUpdate += delegate
        {
            searchTimer.Stop();
            searchTimer.Start();
        };
        searchTimer.Tick += delegate
        {
            searchTimer.Stop();
            fill(cat.Text);
        };
        cat.HandleDestroyed += delegate
        {
            searchTimer.Dispose();
        };
        fill("");
        y += 62;

        // optional title change
        var titles = Check("Also change the stream title", Settings.StreamChangeTitle, y);
        box.Controls.Add(titles);
        var playing = new TextBox
        {
            Location = new Point(38, y + 30),
            Width = 418,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Text = Settings.StreamPlayingTitle,
            MaxLength = 140,
        };
        var idle = new TextBox
        {
            Location = new Point(38, y + 62),
            Width = 418,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Text = Settings.StreamIdleTitle,
            MaxLength = 140,
        };
        Theme.Placeholder(playing, "Title while playing ({game} = the game's name)");
        Theme.Placeholder(idle, "Title when not playing");
        Action showTitles = () =>
        {
            playing.Enabled = idle.Enabled = titles.Checked;
        };
        showTitles();
        titles.CheckedChanged += delegate
        {
            Settings.StreamChangeTitle = titles.Checked;
            Settings.Save();
            showTitles();
        };
        playing.TextChanged += delegate
        {
            Settings.StreamPlayingTitle = playing.Text;
            Settings.Save();
        };
        idle.TextChanged += delegate
        {
            Settings.StreamIdleTitle = idle.Text;
            Settings.Save();
        };
        box.Controls.Add(playing);
        box.Controls.Add(idle);
        y += 100;

        var live = Check("Twitch: only change it while I'm live", Settings.StreamOnlyLive, y);
        live.CheckedChanged += delegate
        {
            Settings.StreamOnlyLive = live.Checked;
            Settings.Save();
        };
        box.Controls.Add(live);
        y += 28;
        var hide = Check("Hide my town and friends' names while OBS is open", Settings.StreamPrivate, y);
        health.SetToolTip(hide, "Also Streamlabs, XSplit, TikTok LIVE Studio and others. Only while streamer mode is on.");
        hide.CheckedChanged += delegate
        {
            Settings.StreamPrivate = hide.Checked;
            Settings.Save();
            OnAir.Tell();
        };
        box.Controls.Add(hide);
        var now = Theme.FlatButton("Switch category now", 180, 32);
        now.TextAlign = ContentAlignment.MiddleCenter;
        now.Padding = Padding.Empty;
        now.BackColor = Theme.PanelHi;
        now.Location = new Point(16, y + 34);
        now.Click += delegate
        {
            StreamerMode.Switch(null);
            MessageBox.Show(
                this,
                "Asked your connected platforms to switch to "
                    + StreamerMode.IdleCategory
                    + ". The result shows in the bar at the bottom of Netbeast.",
                "Streamer mode"
            );
        };
        box.Controls.Add(now);
        box.Controls.Add(Note("Sign-ins are kept encrypted for your account on this PC.", 206, y + 40, 260));
        box.Height = y + 84;
        // the platform setup below is greyed out while streamer mode is off (its button is beside the search bar)
        Action follow = () =>
        {
            bool sm = Settings.StreamerMode;
            foreach (Control c in box.Controls)
            {
                if (c == pointer || c == intro)
                    continue;
                c.Enabled = sm;
                var b = c as Button; // coloured buttons fade too
                if (b != null && !sm && !(b.Tag is Color))
                {
                    b.Tag = b.BackColor;
                    b.BackColor = Theme.PanelHi;
                }
                else if (b != null && sm && b.Tag is Color)
                {
                    b.BackColor = (Color)b.Tag;
                    b.Tag = null;
                }
            }
        };
        follow();
        return box;
    }

    // OBS and the clip button (Windows)
    Control ClipSection()
    {
        var box = Section("\u2702  OBS and clips", 330);
        box.Controls.Add(
            new Label
            {
                Text = "OBS Studio",
                AutoSize = true,
                Location = new Point(16, 46),
                ForeColor = Color.White,
                Font = Theme.Font(10.5f, FontStyle.Bold),
            }
        );
        var state = new Label
        {
            Location = new Point(16, 72),
            Size = new Size(446, 38),
            ForeColor = Theme.Dim,
            UseMnemonic = false,
        };
        var link = Theme.FlatButton("", 110, 30);
        link.TextAlign = ContentAlignment.MiddleCenter;
        link.Padding = Padding.Empty;
        link.Location = new Point(346, 40);
        Action show = () =>
        {
            state.Text = Settings.ObsOn
                ? "\u2714 Connected. Netbeast can save clips and change scenes. Pick a scene for a game: right-click it \u2192 Manage \u2192 Stream setup."
                : "Not connected. For saving clips with OBS and changing its scene with the game.";
            state.ForeColor = Theme.Dim;
            link.Text = Settings.ObsOn ? "Disconnect" : "Connect";
            link.BackColor = Settings.ObsOn ? Theme.PanelHi : Theme.Accent;
        };
        show();
        link.Click += delegate
        {
            if (Settings.ObsOn)
            {
                Settings.ObsOn = false;
                Settings.Save();
                show();
                return;
            }
            link.Enabled = false;
            state.ForeColor = Theme.Dim;
            state.Text = "Asking OBS\u2026";
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    string why = null;
                    try
                    {
                        using (new Obs()) { }
                    }
                    catch (Exception x)
                    {
                        why = x.Message;
                    }
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (box.IsDisposed)
                                            return;
                                        link.Enabled = true;
                                        if (why == null)
                                        {
                                            Settings.ObsOn = true;
                                            Settings.Save();
                                            show();
                                        }
                                        else
                                        {
                                            state.Text = why;
                                            state.ForeColor = Color.FromArgb(255, 190, 120);
                                        }
                                    }
                                )
                            )
                    );
                }
            );
        };
        box.Controls.Add(state);
        box.Controls.Add(link);
        var on = Check("Clip button: press a key to keep what just happened", Settings.ClipOn, 122);
        box.Controls.Add(on);
        var key = new KeyBox(Settings.ClipKey, false) { Location = new Point(38, 154), Width = 150 };
        box.Controls.Add(key);
        var taken = new Label
        {
            Location = new Point(198, 158),
            Size = new Size(264, 20),
            ForeColor = Color.FromArgb(255, 190, 120),
            Font = Theme.Font(9),
        };
        box.Controls.Add(taken);
        Action keys = () =>
        {
            key.Enabled = Settings.ClipOn;
            taken.Text = Settings.ClipOn && Clips.KeyTaken ? "Another app uses that key. Pick another." : "";
        };
        keys();
        on.CheckedChanged += delegate
        {
            Settings.ClipOn = on.Checked;
            Settings.Save();
            Clips.Tell();
            keys();
        };
        key.Picked += n =>
        {
            Settings.ClipKey = n;
            Settings.Save();
            Clips.Tell();
            keys();
        };
        var what = Note(
            "Works in any game. Live on Twitch: makes a clip there. OBS connected: saves its replay buffer, and marks the spot in a Hybrid MP4 recording. Every press is also written down with the time and game, so you can find it later.",
            38,
            190,
            424
        );
        what.Height = 68;
        box.Controls.Add(what);
        var list = Theme.FlatButton("Open my moments", 160, 32);
        list.TextAlign = ContentAlignment.MiddleCenter;
        list.Padding = Padding.Empty;
        list.BackColor = Theme.PanelHi;
        list.Location = new Point(38, 270);
        list.Click += delegate
        {
            if (System.IO.File.Exists(Clips.List))
                Program.Try(() => Program.Open(Clips.List));
            else
                MessageBox.Show(this, "Nothing here yet. Press " + Settings.ClipKey + " while you play.", "My moments");
        };
        box.Controls.Add(list);
        return box;
    }

    // Connecting a platform: Twitch and YouTube sign in with a code (no keys), Kick through the browser with the person's own app keys
    void ConnectPlatform(string platform)
    {
        bool own = false,
            wrong = false;
        // no keys to enter: Netbeast's own apps sign in with a code
        if (platform == "Twitch" && TwitchStream.BuiltInClientId != "")
        {
            if (TwitchConnect.Run(this, TwitchStream.BuiltInClientId, out own) || !own)
                return;
        }
        if (platform == "YouTube" && YouTubeStream.BuiltInClientId != "" && YouTubeStream.BuiltInSecret != "")
        {
            string id = YouTubeStream.BuiltInClientId,
                secret = YouTubeStream.BuiltInSecret;
            if (
                CodeConnect.Run(
                    this,
                    "YouTube",
                    "google.com/device",
                    "https://www.google.com/device",
                    "Google will say Netbeast can manage your YouTube account. It only changes your live stream's category.",
                    () => YouTubeStream.Begin(id),
                    d => YouTubeStream.Poll(id, secret, d),
                    out own,
                    out wrong,
                    true
                )
            )
                return;
            if (wrong)
            {
                using (var wait = new BrowserWait(platform, id, secret))
                    wait.ShowDialog(this);
                return;
            } // a Desktop-type app: browser sign-in
            if (!own)
                return;
        }
        using (var d = new PlatformKeys(platform))
        {
            if (d.ShowDialog(this) != DialogResult.OK)
                return;
            if (platform == "Twitch")
            {
                TwitchConnect.Run(this, d.Id);
                return;
            }
            using (var wait = new BrowserWait(platform, d.Id, d.Secret))
                wait.ShowDialog(this);
        }
    }
}
