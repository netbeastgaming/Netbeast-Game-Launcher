// Netbeast - settings: the temperature helper, modules and add-ons
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class SettingsWindow
{
    Control HelperSection()
    {
        var box = Section("\uD83C\uDF21  CPU temperature and game FPS", 196);
        var state = new Label
        {
            AutoSize = true,
            Location = new Point(16, 42),
            ForeColor = Color.White,
            Font = Theme.Font(10.5f, FontStyle.Bold),
        };
        var note = Note("", 16, 66, 450);
        note.Height = 68;
        var button = Theme.FlatButton("", 150, 36);
        button.TextAlign = ContentAlignment.MiddleCenter;
        button.Padding = Padding.Empty;
        button.Location = new Point(16, 142);
        var start = Theme.FlatButton("Start now", 120, 36);
        start.TextAlign = ContentAlignment.MiddleCenter;
        start.Padding = Padding.Empty;
        start.Location = new Point(174, 142);
        start.BackColor = Theme.Accent;
        var credit = Note("Uses PawnIO by namazso (GPL-2.0) and its modules (LGPL-2.1).", 302, 146, 170);
        credit.Height = 50;
        Action draw = () =>
        {
            if (helperSetUp == null)
            {
                state.Text = "Checking\u2026";
                button.Visible = start.Visible = false;
                return;
            }
            bool setup = helperSetUp.Value,
                running = Sensor.Running;
            button.Visible = true;
            int t = Sensor.CpuTemp();
            state.Text =
                !setup ? "Off"
                : running ? (t >= 0 ? "On \u2014 CPU " + t + " \u00B0C" : "On \u2014 FPS only (the PawnIO driver isn't installed)")
                : "Set up \u2014 starting\u2026";
            note.Text = setup
                ? "Set up. A small helper reads your CPU's own sensor and game FPS, and Windows starts it automatically every time you sign in \u2014 no more permission prompts. Turn off to remove it."
                : "Windows doesn't share CPU temperature or game FPS with apps. Setting this up installs the free, signed PawnIO driver and adds a sign-in task so the helper starts on its own. Windows asks permission just this once; after that it's automatic, with no prompts.";
            button.Text =
                setup ? "Turn off"
                : SensorAddOn.Missing ? "Get the helper"
                : "Set up (one time)";
            if (!setup && SensorAddOn.Missing)
                note.Text = SensorAddOn.Why;
            button.BackColor = setup ? Theme.PanelHi : Theme.Accent;
            start.Visible = setup && !running;
        };
        // (asking Windows about the sign-in task can be slow, most of all with a game running)
        Action show = () =>
        {
            draw();
            Later(
                () =>
                {
                    Sensor.LookForAddOn();
                    return Sensor.IsSetUp;
                },
                yes =>
                {
                    helperSetUp = yes;
                    draw();
                }
            );
        };
        show();
        // One-time setup: Windows asks permission once, then the sign-in task runs the helper automatically forever.
        Action begin = () =>
        {
            button.Enabled = start.Enabled = false;
            state.Text = "Waiting for permission\u2026";
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    string message = null;
                    try
                    {
                        int code = Sensor.Elevated("/setupsensor");
                        if (code == 0)
                        {
                            Settings.CpuTemp = true;
                            Settings.Save();
                            for (int i = 0; i < 60 && !Sensor.Running; i++)
                                System.Threading.Thread.Sleep(500);
                        }
                        else
                            message = "Setup didn't finish (code " + code + "). Please try again.";
                    }
                    catch (System.ComponentModel.Win32Exception x)
                    {
                        message = x.NativeErrorCode == 1223 ? "Permission wasn't given, so nothing was changed." : x.Message;
                    }
                    catch (Exception x)
                    {
                        message = x.Message;
                    }
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        button.Enabled = start.Enabled = true;
                                        show();
                                        if (message != null)
                                            MessageBox.Show(
                                                this,
                                                message,
                                                "CPU temperature and game FPS",
                                                MessageBoxButtons.OK,
                                                MessageBoxIcon.Information
                                            );
                                    }
                                )
                            )
                    );
                }
            );
        };
        start.Click += delegate
        { // already set up: just start it for this session, no prompt
            start.Enabled = false;
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Program.Try(() => Sensor.EnsureSilent());
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        start.Enabled = true;
                                        show();
                                    }
                                )
                            )
                    );
                }
            );
        };
        button.Click += delegate
        {
            if (helperSetUp != true)
            {
                begin();
                return;
            }
            // turning off: stop the helper, delete the sign-in task, and remove the PawnIO driver if Netbeast installed it (Windows asks permission)
            button.Enabled = start.Enabled = false;
            state.Text = "Waiting for permission\u2026";
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    string message = null;
                    try
                    {
                        Sensor.Elevated("/remove-sensor");
                        Settings.CpuTemp = false;
                        Settings.Save();
                    }
                    catch (System.ComponentModel.Win32Exception x)
                    {
                        message = x.NativeErrorCode == 1223 ? "Permission wasn't given, so nothing was changed." : x.Message;
                    }
                    catch (Exception x)
                    {
                        message = x.Message;
                    }
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        button.Enabled = start.Enabled = true;
                                        show();
                                        if (message != null)
                                            MessageBox.Show(
                                                this,
                                                message,
                                                "CPU temperature and game FPS",
                                                MessageBoxButtons.OK,
                                                MessageBoxIcon.Information
                                            );
                                    }
                                )
                            )
                    );
                }
            );
        };
        box.Controls.Add(state);
        box.Controls.Add(note);
        box.Controls.Add(button);
        box.Controls.Add(start);
        box.Controls.Add(credit);
        return box;
    }

    // Add-ons made by other people
    Control AddOnsSection()
    {
        var box = Section("\uD83E\uDDE9  Add-ons", 200);
        var about = Note(
            "Made by other people: new stores, and more in a game\u2019s right-click menu. An add-on can run programs on your PC, so only use ones from people you trust.",
            16,
            42,
            448
        );
        about.Height = 36;
        box.Controls.Add(about);
        var said = Note("", 16, 0, 448);
        box.Controls.Add(said);
        var rows = new List<Control>();
        Action fill = null;
        var add = Theme.FlatButton("Add from a file\u2026", 150, 32);
        var folder = Theme.FlatButton("Open the folder", 140, 32);
        var how = Theme.FlatButton("Make your own", 140, 32);
        foreach (var b in new[] { add, folder, how })
        {
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.BackColor = b == add ? Theme.Accent : Theme.PanelHi;
            box.Controls.Add(b);
        }
        fill = delegate
        {
            foreach (var r in rows)
                r.Dispose();
            rows.Clear();
            int y = 86;
            foreach (var x in AddOns.All())
            {
                var a = x;
                bool on = a.On,
                    bad = a.Problem != "",
                    changed = !on && !bad && AddOns.Changed(a);
                var text =
                    bad ? "Doesn\u2019t work: " + a.Problem
                    : changed ? "Its files changed, so it was turned off. Turn it on again if you trust the change."
                    : (a.About != "" ? a.About + " " : "") + a.Does + ".";
                const int room = 300;
                int tall =
                    TextRenderer
                        .MeasureText(text, Theme.Font(8), new Size(room, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix)
                        .Height + 2;
                var row = new Card
                {
                    Location = new Point(14, y),
                    Size = new Size(452, Math.Max(46, 25 + tall + 7)),
                    BackColor = Theme.PanelHi,
                };
                row.Controls.Add(
                    new Label
                    {
                        Text = a.Name + (a.Version != "" ? "  " + a.Version : "") + (a.Author != "" ? "  by " + a.Author : ""),
                        Location = new Point(12, 6),
                        Size = new Size(room + 8, 18),
                        AutoEllipsis = true,
                        UseMnemonic = false,
                        ForeColor = Color.White,
                        Font = Theme.Font(9.5f, FontStyle.Bold),
                    }
                );
                row.Controls.Add(
                    new Label
                    {
                        Text = text,
                        Location = new Point(12, 25),
                        Size = new Size(room + 8, tall),
                        UseMnemonic = false,
                        ForeColor = bad || changed ? Color.FromArgb(255, 190, 120) : Theme.Dim,
                        Font = Theme.Font(8),
                    }
                );
                var sw = Theme.FlatButton(on ? "On" : "Off", 52, 28);
                sw.Location = new Point(324, (row.Height - 28) / 2);
                sw.BackColor = on ? Theme.Accent : Theme.Panel;
                sw.Enabled = !bad;
                var off = Theme.FlatButton("Remove", 64, 28);
                off.Font = Theme.Font(9);
                off.Location = new Point(382, (row.Height - 28) / 2);
                off.BackColor = Theme.Panel;
                foreach (var b in new[] { sw, off })
                {
                    b.TextAlign = ContentAlignment.MiddleCenter;
                    b.Padding = Padding.Empty;
                    row.Controls.Add(b);
                }
                sw.Click += delegate
                {
                    if (
                        !on
                        && MessageBox.Show(
                            this,
                            "Turn on "
                                + a.Name
                                + (a.Author != "" ? " by " + a.Author : "")
                                + "?\n\n"
                                + a.Does
                                + "."
                                + (
                                    a.Runs
                                        ? "\n\nIt runs its own program on your PC, with the same rights as you. Netbeast hasn\u2019t checked it. Only go on if you trust who made it."
                                        : ""
                                ),
                            "Turn on an add-on",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning,
                            MessageBoxDefaultButton.Button2
                        ) != DialogResult.Yes
                    )
                        return;
                    try
                    {
                        AddOns.Allow(a, !on);
                    }
                    catch (Exception e)
                    {
                        MessageBox.Show(this, e.Message, "Add-ons");
                    }
                    if (a.Store != "")
                        said.Text = "Restart Netbeast to see the change in your stores.";
                    launchersChanged = true;
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (!box.IsDisposed)
                                    fill();
                            }
                        )
                    );
                };
                off.Click += delegate
                {
                    if (
                        MessageBox.Show(
                            this,
                            "Remove " + a.Name + "?\n\nIts files are deleted. Your games stay.",
                            "Remove an add-on",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question,
                            MessageBoxDefaultButton.Button2
                        ) != DialogResult.Yes
                    )
                        return;
                    try
                    {
                        AddOns.Remove(a);
                    }
                    catch (Exception e)
                    {
                        MessageBox.Show(this, "Couldn\u2019t remove it: " + e.Message, "Add-ons");
                    }
                    launchersChanged = true;
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (!box.IsDisposed)
                                    fill();
                            }
                        )
                    );
                };
                box.Controls.Add(row);
                rows.Add(row);
                y += row.Height + 8;
            }
            if (rows.Count == 0)
            {
                var none = Note("You don\u2019t have any yet.", 16, y);
                box.Controls.Add(none);
                rows.Add(none);
                y += 26;
            }
            add.Location = new Point(16, y + 4);
            folder.Location = new Point(174, y + 4);
            how.Location = new Point(322, y + 4);
            said.Location = new Point(16, y + 44);
            box.Height = y + 76;
        };
        add.Click += delegate
        {
            using (var d = new OpenFileDialog { Title = "Choose an add-on", Filter = "Netbeast add-on (*.zip)|*.zip" })
            {
                if (d.ShowDialog(this) != DialogResult.OK)
                    return;
                try
                {
                    var a = AddOns.Install(d.FileName);
                    said.Text = a.Name + " was added. It\u2019s off until you turn it on.";
                }
                catch (Exception e)
                {
                    MessageBox.Show(this, e.Message, "Add-ons", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                fill();
            }
        };
        folder.Click += delegate
        {
            Program.Try(() =>
            {
                System.IO.Directory.CreateDirectory(AddOns.Root);
                Program.Open(AddOns.Root);
            });
        };
        how.Click += delegate
        {
            Program.Try(() => Program.Open("https://github.com/netbeastgaming/Netbeast-Game-Launcher/blob/main/ADDONS.md"));
        };
        AddOns.Again();
        fill();
        return box;
    }

    // The module hub: Netbeast's own optional features, turned on and off in one place.
    Control PluginsSection()
    {
        // the parts you see (see Parts), then what works by itself. A null starts a group
        var mods = new List<string[]> { new[] { null, "On the screen" } };
        mods.AddRange(Parts.All.Select(p => new[] { "part:" + p.Id, p.Name, p.More ?? p.What }));
        mods.AddRange(
            new[]
            {
                new[] { "news", "News ticker", "Scrolling gaming headlines along the bottom of the window." },
                new[] { "hover", "Hover info cards", "Show game details when you hover a tile." },
                new[]
                {
                    "reviews",
                    "Review scores on covers",
                    "How many of a game\u2019s reviews on Steam are positive, as a percentage on its cover.",
                },
                new[]
                {
                    "moving",
                    "Animated covers",
                    "Covers that move, from SteamGridDB with your own free key. They rest while you play. Without a key, covers stay as they are.",
                },
                new[] { "holiday", "Holiday themes", "Dress Netbeast up on holidays, then return to your theme." },
                new[]
                {
                    "overlay",
                    "In-game overlay",
                    Program.Linux
                        ? "Show FPS and PC stats over the games Netbeast starts, with MangoHud (install it first). For Steam games, add \u201Cmangohud %command%\u201D to the game\u2019s launch options in Steam."
                    : Program.Store ? "Show CPU and GPU use over games (borderless/windowed)."
                    : "Show CPU temp and FPS over games (borderless/windowed).",
                },
                new[] { null, "Works by itself" },
                new[]
                {
                    "discord",
                    "Discord Rich Presence",
                    Program.Linux
                        ? "Show your game on your Discord profile while the Discord app is open."
                        : "Show your game on your Discord profile. Link it on the General page.",
                },
                new[]
                {
                    "autoclose",
                    "Close launchers after playing",
                    "Close a game's store launcher after you quit the game, and any launcher left open that nothing needs.",
                },
                new[] { "displayprofiles", "Display profiles", "Switch resolution/refresh per game, then restore on exit." },
                new[] { "controller", "Controller navigation", "Drive Netbeast with a gamepad." },
            }
        );
        var box = Section("\uD83E\uDDE9  Modules", 60 + mods.Count * 54 + 30);
        Func<string, bool> get = k =>
            k.StartsWith("part:") ? Parts.Shown(k.Substring(5))
            : k == "discord" ? Settings.DiscordRpc
            : k == "news" ? Settings.ShowNews
            : k == "controller" ? Settings.Controller
            : k == "autoclose" ? Settings.AutoClose
            : k == "holiday" ? Settings.HolidayThemes
            : k == "hover" ? Settings.HoverCard
            : k == "reviews" ? Settings.ReviewScores
            : k == "moving" ? Settings.MovingCovers
            : k == "overlay" ? Settings.Overlay
            : Settings.DisplayProfilesOn;
        Action<string, bool> set = (k, v) =>
        {
            if (k.StartsWith("part:"))
                Parts.Set(k.Substring(5), v);
            else if (k == "discord")
                Settings.DiscordRpc = v;
            else if (k == "news")
                Settings.ShowNews = v;
            else if (k == "controller")
                Settings.Controller = v;
            else if (k == "autoclose")
                Settings.AutoClose = v;
            else if (k == "holiday")
                Settings.HolidayThemes = v;
            else if (k == "hover")
                Settings.HoverCard = v;
            else if (k == "reviews")
                Settings.ReviewScores = v;
            else if (k == "moving")
            {
                Settings.MovingCovers = v;
                if (v)
                    MovingCovers.AskKey(this); // its key, the first time, or a new one
            }
            else if (k == "overlay")
                Settings.Overlay = v;
            else
                Settings.DisplayProfilesOn = v;
            Settings.Save();
            if (k == "discord")
                Discord.Again();
            if (k == "news" && newsChanged != null)
                newsChanged(); // ticker shows/hides right away
            if (k == "hover" || k == "controller" || k == "reviews" || k == "moving")
                launchersChanged = true; // the grid refreshes when Settings closes
        };
        int y = 44;
        foreach (var m in mods)
        {
            string key = m[0];
            if (key == null)
            {
                box.Controls.Add(
                    new Label
                    {
                        Text = m[1],
                        Location = new Point(14, y + 2),
                        AutoSize = true,
                        ForeColor = Theme.Dim,
                        Font = Theme.Font(9.5f, FontStyle.Bold),
                    }
                );
                y += 28;
                continue;
            }
            // the description keeps clear of the switch, on as many lines as it needs
            const int room = 346;
            int tall =
                TextRenderer
                    .MeasureText(m[2], Theme.Font(8), new Size(room, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix)
                    .Height + 2;
            var row = new Card
            {
                Location = new Point(14, y),
                Size = new Size(452, Math.Max(46, 25 + tall + 7)),
                BackColor = Theme.PanelHi,
            };
            row.Controls.Add(
                new Label
                {
                    Text = m[1],
                    Location = new Point(12, 6),
                    AutoSize = true,
                    ForeColor = Color.White,
                    Font = Theme.Font(9.5f, FontStyle.Bold),
                }
            );
            row.Controls.Add(
                new Label
                {
                    Text = m[2],
                    Location = new Point(12, 25),
                    AutoSize = false,
                    Size = new Size(room + 8, tall),
                    UseMnemonic = false,
                    ForeColor = Theme.Dim,
                    Font = Theme.Font(8),
                }
            );
            bool on = get(key);
            var sw = Theme.FlatButton(on ? "On" : "Off", 64, 28);
            sw.Location = new Point(372, (row.Height - 28) / 2);
            sw.TextAlign = ContentAlignment.MiddleCenter;
            sw.Padding = Padding.Empty;
            sw.BackColor = on ? Theme.Accent : Theme.Panel;
            sw.Click += delegate
            {
                bool now = !get(key);
                set(key, now);
                sw.Text = now ? "On" : "Off";
                sw.BackColor = now ? Theme.Accent : Theme.Panel;
                if (key == "overlay" && now && !Program.Linux)
                    Program.Try(Overlay.Preview); // flash it so you can see it works
            };
            row.Controls.Add(sw);
            box.Controls.Add(row);
            y += row.Height + 8;
        }
        box.Controls.Add(Note("Controller navigation finishes applying next time Netbeast starts.", 16, y + 2, 448));
        box.Height = y + 34;
        return box;
    }
}
