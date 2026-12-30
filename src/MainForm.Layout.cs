// Netbeast - the main window: the side menu, the top bar, the minimal window
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class MainForm
{
    // ---------- layout ----------
    Control BuildSidebar()
    {
        // right padding leaves room for a scroll bar when there are many stores, so no sideways scroll bar appears
        var side = sidePanel = new Panel
        {
            Dock = DockStyle.Left,
            Width = 224,
            BackColor = Theme.Panel,
            Padding = new Padding(16, 16, 4, 16),
        };
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
        };
        // scroll up and down only
        flow.AutoScroll = false;
        flow.HorizontalScroll.Maximum = 0;
        flow.HorizontalScroll.Visible = false;
        flow.HorizontalScroll.Enabled = false;
        flow.AutoScroll = true;
        flow.Controls.Add(new Logo { Margin = new Padding(0, 0, 0, 14) });
        // stores as icon tiles (each launcher's own icon); the name and game count show when you hover over one
        var storeGrid = new FlowLayoutPanel
        {
            Width = 192,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 2),
        };
        foreach (var s in stores)
        {
            var name = s;
            var b = Theme.FlatButton("", 40, 40);
            b.Padding = Padding.Empty;
            b.Margin = new Padding(0, 0, 8, 8);
            b.AccessibleName = StoreLabel(s);
            b.Click += delegate
            {
                Docking.Hide();
                filter = name;
                ShowGames();
            };
            b.Paint += (o, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var icon = StoreIcons.For(name);
                g.DrawImage(icon, (b.Width - StoreIcons.Size) / 2, (b.Height - StoreIcons.Size) / 2, StoreIcons.Size, StoreIcons.Size);
                int n;
                if (!counts.TryGetValue(name, out n) || n <= 0)
                    return;
                var text = n > 999 ? "999+" : n.ToString();
                {
                    var f = Theme.Font(6.5f, FontStyle.Bold); // shared font: not disposed
                    var size = g.MeasureString(text, f);
                    var pill = new RectangleF(b.Width - size.Width - 5, 1, size.Width + 4, 12);
                    using (var path = Theme.Round(pill, 6))
                    using (var back = new SolidBrush(filter == name ? Color.FromArgb(40, 20, 90) : Color.FromArgb(230, 14, 15, 22)))
                        g.FillPath(back, path);
                    using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(text, f, Brushes.White, new RectangleF(pill.X, pill.Y + 0.5f, pill.Width, pill.Height), mid);
                }
            };
            tips.SetToolTip(b, StoreLabel(s));
            tabs[s] = b;
            storeGrid.Controls.Add(b);
        }
        flow.Controls.Add(storeGrid);
        var add = Theme.MenuButton("+  Add a game", 186, 30);
        add.Margin = new Padding(0, 6, 0, 2);
        add.Click += delegate
        {
            AddGame();
        };
        var rescan = Theme.MenuButton("\u21BB  Rescan library", 186, 30);
        rescan.Margin = new Padding(0, 0, 0, 2);
        rescan.Click += delegate
        {
            Rescan(false, true);
        };
        updatesMenu = Theme.MenuButton("\u2B07  Updates & Downloads", 186, 30);
        updatesMenu.Margin = new Padding(0, 0, 0, 2);
        updatesMenu.Click += delegate
        {
            UpdatesWindow.Open(this, games);
        };
        Action room = () =>
        {
            float want = updatesMenu.Width < 215 ? 8.5f : 10;
            if (updatesMenu.Font.Size != want)
                updatesMenu.Font = Theme.Font(want);
        };
        updatesMenu.SizeChanged += delegate
        {
            room();
        };
        room(); // room for the number beside it
        ownedMenu = Theme.MenuButton("\u2601  Not installed", 186, 30);
        ownedMenu.Margin = new Padding(0, 0, 0, 2);
        ownedBack = ownedMenu.BackColor;
        ownedMenu.Click += delegate
        {
            Docking.Hide();
            filter = "owned";
            driveFilter = null;
            if (search.Text != "")
                search.Text = "";
            ShowGames();
        };
        updatesMenu.Paint += (o, e) =>
        { // how many are waiting, in a small gold pill
            if (updatesCount == 0)
                return;
            var t = updatesCount > 99 ? "99+" : updatesCount.ToString();
            var font = Theme.Font(8.5f, FontStyle.Bold);
            int w = Math.Max(20, TextRenderer.MeasureText(t, font).Width + 6),
                h = 18;
            var box = new Rectangle(updatesMenu.Width - w - 8, (updatesMenu.Height - h) / 2, w, h);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var p = new System.Drawing.Drawing2D.GraphicsPath())
            using (var b = new SolidBrush(Theme.Gold))
            {
                p.AddArc(box.X, box.Y, h, h, 90, 180);
                p.AddArc(box.Right - h, box.Y, h, h, 270, 180);
                p.CloseFigure();
                e.Graphics.FillPath(b, p);
            }
            TextRenderer.DrawText(
                e.Graphics,
                t,
                font,
                box,
                Color.FromArgb(25, 20, 5),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
            );
        };
        var upcoming = Theme.MenuButton("\uD83D\uDCC5  Upcoming games", 186, 30);
        upcoming.Margin = new Padding(0, 0, 0, 2);
        upcoming.Click += delegate
        {
            UpcomingWindow.Open(this);
        };
        var deals = Theme.MenuButton("\uD83D\uDED2  Store", 186, 30);
        deals.Margin = new Padding(0, 0, 0, 2);
        deals.Click += delegate
        {
            ShopDock.Open(AllOwned, null);
        };

        // Inline, click-to-expand sections: Library and Tools open in place and stay open until collapsed (no pop-up menus).
        var libChildren = new List<Control>();
        var toolChildren = new List<Control>();
        // Xbox bridge, under Store (Windows)
        Button xboxMic = null;
        if (!Program.Linux)
        {
            xboxMic = Theme.MenuButton("\uD83C\uDF09  Xbox bridge", 186, 30);
            xboxMic.Margin = new Padding(0, 0, 0, 2);
            xboxMic.Click += delegate
            {
                XboxMic.Open();
            };
        }
        // Surprise me: a random installed game, one click away (under Xbox bridge)
        var surprise = Theme.MenuButton("\uD83C\uDFB2  Surprise me", 186, 30);
        surprise.Margin = new Padding(0, 0, 0, 2);
        surprise.Click += delegate
        {
            SurpriseMe();
        };
        var collRows = new List<Control>(); // collection rows shown nested under "Collections"
        bool libOpen = false,
            toolOpen = false,
            collOpen = false;

        // a child row: full-width, indented, hidden until its section is opened (a FlowLayoutPanel skips hidden controls, so it collapses cleanly)
        Func<string, int, Action, Button> child = (text, indent, act) =>
        {
            var b = Theme.MenuButton(text, 190, 28);
            b.Margin = new Padding(0, 0, 0, 1);
            b.UseMnemonic = false;
            b.Padding = new Padding(indent, 0, 0, 0);
            b.Font = Theme.Font(9.5f);
            b.ForeColor = Color.FromArgb(214, 216, 226);
            b.Visible = false;
            if (act != null)
                b.Click += delegate
                {
                    act();
                };
            return b;
        };
        Action<Button, string, bool> setArrow = (b, baseText, open) => b.Text = baseText + "    " + (open ? "\u25BE" : "\u25B8");

        // --- Library ---
        var cWish = child("\uD83C\uDF81  Wishlist", 30, () => WishlistWindow.Open(this, AllOwned(), OpenSpace));
        var cColl = child("\uD83D\uDCC2  Collections", 30, null);
        var cBuiltin = child("\uD83C\uDFAE  Built-in games", 30, () => GamesWindow.Open(this));
        var cStats = child("\uD83D\uDCCA  Playtime stats", 30, () => StatsWindow.Open(this, AllOwned()));
        var cWrapped = child("\uD83C\uDF89  Gaming Wrapped", 30, () => WrappedWindow.Open(this, AllOwned()));
        var cShots = child("\uD83D\uDDBC  Screenshots", 30, () => ScreenshotsWindow.Open(this));
        libChildren.AddRange(new Control[] { cWish, cColl, cBuiltin, cStats, cWrapped, cShots });

        Action rebuildColls = null;
        rebuildColls = () =>
        {
            foreach (var c in collRows)
            {
                flow.Controls.Remove(c);
                c.Dispose();
            }
            collRows.Clear();
            setArrow(cColl, "\uD83D\uDCC2  Collections", collOpen);
            if (!collOpen || !libOpen)
                return;
            var rows = new List<Button>();
            foreach (var nm in Settings.Collections.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList())
            {
                var name = nm;
                rows.Add(
                    child(
                        "\uD83D\uDCC1  " + name + "  (" + Settings.Collections[name].Count + ")",
                        52,
                        () =>
                        {
                            Docking.Hide();
                            filter = "col:" + name;
                            ShowGames();
                        }
                    )
                );
            }
            if (Settings.Collections.Count == 0)
            {
                var none = child("No collections yet", 52, null);
                none.Enabled = false;
                rows.Add(none);
            }
            int idx = flow.Controls.GetChildIndex(cColl) + 1;
            foreach (var r in rows)
            {
                r.Visible = true;
                flow.Controls.Add(r);
                flow.Controls.SetChildIndex(r, idx++);
                collRows.Add(r);
            }
        };
        cColl.Click += delegate
        {
            collOpen = !collOpen;
            rebuildColls();
        };

        var libHeader = Theme.MenuButton("\uD83D\uDCDA  Library", 190, 30);
        libHeader.Margin = new Padding(0, 6, 0, 2);
        libHeader.UseMnemonic = false;
        setArrow(libHeader, "\uD83D\uDCDA  Library", false);
        libHeader.Click += delegate
        {
            libOpen = !libOpen;
            setArrow(libHeader, "\uD83D\uDCDA  Library", libOpen);
            foreach (var c in libChildren)
                c.Visible = libOpen;
            rebuildColls(); // show or clear the nested collection rows to match
        };

        // --- Tools ---
        var tDrives = child("\uD83D\uDDC4\uFE0F  Storage", 30, () => OpenStorage(0));
        var tSaves = child(
            "\uD83D\uDCBE  Saves & shader cache",
            30,
            () => ToolsWindow.Open(this, games.Where(g => !Settings.Hidden.Contains(g.Store)).ToList())
        );
        var tHidden = child("\uD83D\uDE48  Hidden games", 30, () => HiddenWindow.Open(this, games, () => ShowGames()));
        toolChildren.AddRange(new Control[] { tDrives, tSaves, tHidden });
        if (!Program.Linux)
        {
            if (Program.Store) { }
            else if (Program.IsAdmin())
            {
                var adm = child("\u2714  Running as administrator", 30, null);
                adm.Enabled = false;
                toolChildren.Add(adm);
            }
            else
                toolChildren.Add(
                    child(
                        "\uD83D\uDEE1  Restart as administrator\u2026",
                        30,
                        () =>
                        {
                            if (
                                MessageBox.Show(
                                    this,
                                    "Restart Netbeast with administrator rights?\n\nThis lets controller mapping (AntiMicroX) run as administrator for games that need it \u2014 and lets Netbeast close it again when you finish playing.",
                                    "Restart as administrator",
                                    MessageBoxButtons.OKCancel,
                                    MessageBoxIcon.Question
                                ) == DialogResult.OK
                            )
                                Program.RestartAsAdmin();
                        }
                    )
                );
        }
        var toolHeader = Theme.MenuButton("\uD83D\uDEE0\uFE0F  Tools", 190, 30);
        toolHeader.Margin = new Padding(0, 2, 0, 2);
        toolHeader.UseMnemonic = false;
        setArrow(toolHeader, "\uD83D\uDEE0\uFE0F  Tools", false);
        toolHeader.Click += delegate
        {
            toolOpen = !toolOpen;
            setArrow(toolHeader, "\uD83D\uDEE0\uFE0F  Tools", toolOpen);
            foreach (var c in toolChildren)
                c.Visible = toolOpen;
        };
        menuParts = () =>
        {
            upcoming.Visible = deals.Visible = Parts.Shown("store");
            if (xboxMic != null)
                xboxMic.Visible = Parts.Shown("xboxmic");
        };
        menuParts();

        // legend for the star badge on game tiles (shown here now that the status line clears when idle)
        var starNote = new Label
        {
            Text = "\u2605  = likely runs without its launcher",
            Width = 190,
            Height = 30,
            Margin = new Padding(4, 8, 0, 2),
            ForeColor = Theme.Dim,
            Font = Theme.Font(8.25f),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        flow.Controls.Add(add);
        flow.Controls.Add(rescan);
        flow.Controls.Add(updatesMenu);
        flow.Controls.Add(ownedMenu);
        flow.Controls.Add(upcoming);
        flow.Controls.Add(deals);
        if (xboxMic != null)
            flow.Controls.Add(xboxMic);
        flow.Controls.Add(surprise);
        flow.Controls.Add(libHeader);
        foreach (var c in libChildren)
            flow.Controls.Add(c);
        flow.Controls.Add(toolHeader);
        foreach (var c in toolChildren)
            flow.Controls.Add(c);
        flow.Controls.Add(starNote); // Settings is on the bar at the bottom, beside CPU TEMP; the FPS line is docked below the menu
        var report = Theme.MenuButton("\uD83D\uDC1E  Report a problem", 186, 30);
        report.Margin = new Padding(0, 6, 0, 0);
        report.Click += delegate
        {
            ReportWindow.Open(
                this,
                string.Join(
                    ", ",
                    games.GroupBy(g => g.Store).OrderByDescending(x => x.Count()).Select(x => x.Key + " " + x.Count()).ToArray()
                )
            );
        };
        flow.Controls.Add(report);
        // a reliable way to fully quit (so closing never depends on the tray icon)
        var quit = Theme.MenuButton("\u23FB  Quit Netbeast", 186, 30);
        quit.Margin = new Padding(0, 0, 0, 2);
        quit.Click += delegate
        {
            exiting = true;
            Close();
        };
        flow.Controls.Add(quit);
        // the rows reach the edge of the menu, less room for its scroll bar
        Action fit = () =>
        {
            int w = Math.Max(186, side.Width - side.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 4);
            foreach (Control c in flow.Controls)
            {
                var m = c as SoftButton;
                if (m != null && m.Menu && m.Width != w)
                {
                    m.Width = w;
                    m.Invalidate();
                }
            }
        };
        side.SizeChanged += delegate
        {
            fit();
        };
        flow.ControlAdded += delegate
        {
            fit();
        };
        fit();
        weather.Dock = DockStyle.Bottom;
        tips.SetToolTip(weather, "Click to open settings");
        string monitorTip = Program.Linux
            ? ""
            : "For your CPU\u2019s own temperature, turn on CPU temperature in Settings. While a game is open, its FPS shows here too.";
        tips.SetToolTip(monitor, monitorTip);
        monitor.SettingsHover += name => tips.SetToolTip(monitor, name ?? monitorTip);
        weather.Click += delegate
        {
            OpenSettings();
        };
        var weatherHolder = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = weather.Height + 8,
            Padding = new Padding(0, 8, 12, 0),
        };
        weather.Dock = DockStyle.Fill;
        weatherHolder.Controls.Add(weather);
        miniHolder = new Panel { Dock = DockStyle.Bottom, Height = 0 }; // the mini Spotify player, above the weather
        side.Controls.Add(flow);
        side.Controls.Add(sideFps);
        side.Controls.Add(miniHolder);
        side.Controls.Add(weatherHolder);
        return side;
    }

    static string StoreLabel(string s)
    {
        return s == "All" ? "All games"
            : s == "Favorites" ? "Favorites"
            : s == "Xbox" ? "Xbox / Microsoft Store"
            : s == "Added" ? "Games you added"
            : s;
    }

    Control BuildTopBar()
    {
        var top = new Panel
        {
            Dock = DockStyle.Top,
            Height = 74,
            Padding = new Padding(22, 18, 22, 14),
        };
        var box = new Card
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.PanelHi,
            Padding = new Padding(40, 9, 12, 4),
            Cursor = Cursors.IBeam,
        };
        box.Click += delegate
        {
            search.Focus();
        };
        box.Paint += (o, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float cy = box.Height / 2f;
            using (var pen = new Pen(Theme.Dim, 1.8f) { EndCap = System.Drawing.Drawing2D.LineCap.Round })
            {
                e.Graphics.DrawEllipse(pen, 15, cy - 7, 10, 10);
                e.Graphics.DrawLine(pen, 24, cy + 2, 29, cy + 7);
            }
        };
        search.BackColor = Theme.PanelHi;
        search.ForeColor = Color.White;
        Theme.Placeholder(search, "Search your games");
        search.TextChanged += delegate
        {
            if (search.Text.Trim() != "")
                Docking.Hide();
            ShowGames();
        }; // looking for a game: back to the games
        box.Controls.Add(search);
        updateButton = Theme.FlatButton("", 170, 40);
        updateButton.Dock = DockStyle.Fill;
        updateHolder = new Panel
        {
            Dock = DockStyle.Right,
            Width = 182,
            Padding = new Padding(12, 0, 0, 0),
            Visible = false,
        };
        updateHolder.Controls.Add(updateButton);
        updateButton.TextAlign = ContentAlignment.MiddleCenter;
        updateButton.Padding = Padding.Empty;
        updateButton.BackColor = Color.FromArgb(46, 160, 90);
        updateButton.Font = Theme.Font(10, FontStyle.Bold);
        updateButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 190, 110);
        updateButton.Click += delegate
        {
            InstallUpdate();
        };
        var views = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 196,
            Padding = new Padding(12, 0, 0, 0),
            WrapContents = false,
        };
        var sortButton = ViewButton("\u21C5", "Sort games");
        var sortMenu = new ContextMenuStrip { Renderer = new DarkMenu() };
        sortMenu.Opening += delegate
        {
            sortMenu.Items.Clear();
            foreach (var opt in SortOptions)
            {
                var key = opt[0];
                var item = new ToolStripMenuItem(opt[1])
                {
                    Tag = key,
                    Checked = key == Settings.Sort,
                    ForeColor = Color.White,
                };
                item.Click += delegate
                {
                    Settings.Sort = key;
                    Settings.Save();
                    ShowGames();
                };
                sortMenu.Items.Add(item);
            }
            sortMenu.Items.Add(new ToolStripSeparator());
            // saved views: a named filter + sort + search you can jump back to
            foreach (var p in Settings.FilterPresets.ToList())
            {
                var parts = p.Split('\t');
                if (parts.Length < 3)
                    continue;
                var pr = p;
                var pi = new ToolStripMenuItem("\uD83D\uDD16  " + parts[0]) { ForeColor = Color.White };
                pi.Click += delegate
                {
                    ApplyPreset(pr);
                };
                var del = new ToolStripMenuItem("Delete") { ForeColor = Color.White };
                del.Click += delegate
                {
                    Settings.FilterPresets.Remove(pr);
                    Settings.Save();
                };
                StyleDrop(pi);
                pi.DropDownItems.Add(del);
                sortMenu.Items.Add(pi);
            }
            var save = new ToolStripMenuItem("Save current view\u2026") { ForeColor = Color.White };
            save.Click += delegate
            {
                SavePreset();
            };
            sortMenu.Items.Add(save);
            foreach (ToolStripItem it in sortMenu.Items)
                it.BackColor = Theme.Panel;
        };
        sortButton.Click += delegate
        {
            sortMenu.Show(sortButton, new Point(0, sortButton.Height));
        };
        // streamer mode button: always there, red while it's on; a click switches it on or off
        streamBadge = ViewButton("\u25CF  STREAMER MODE", "Streamer mode is on: your stream title follows your games. Click for settings.");
        streamBadge.Width = 150;
        streamBadge.Font = Theme.Font(9f, FontStyle.Bold);
        streamBadge.BackColor = Color.FromArgb(200, 30, 60);
        streamBadge.FlatAppearance.MouseOverBackColor = Color.FromArgb(230, 50, 80);
        streamBadge.Click += delegate
        {
            StreamerMode.Turn(!Settings.StreamerMode);
            StreamerSwitched();
        };
        // Xbox bridge on and off from here, without its page coming up, and how it's doing while that page is out of sight
        if (!Program.Linux)
        {
            var badge = xboxBadge = ViewButton("\u25CB  XBOX BRIDGE OFF", "");
            badge.Width = 180;
            badge.Font = Theme.Font(9f, FontStyle.Bold);
            badge.Click += delegate
            {
                XboxMic.Toggle();
            };
            Action told = () =>
            {
                if (badge.IsDisposed)
                    return;
                bool on = XboxMic.Running,
                    muted = XboxMic.Linked && XboxMic.Live && XboxMic.Muted,
                    problem = on && !XboxMic.Linked && XboxMic.Trouble != null;
                badge.Text = Lang.T(
                    !on ? "\u25CB  XBOX BRIDGE OFF"
                    : problem ? "\u26A0  XBOX BRIDGE"
                    : !XboxMic.Linked ? "\u25CB  XBOX CONNECTING"
                    : muted ? "\u25CF  XBOX MUTED"
                    : "\u25CF  XBOX CONNECTED"
                );
                badge.BackColor =
                    !on ? Theme.Panel
                    : !XboxMic.Linked || muted ? Color.FromArgb(150, 95, 20)
                    : XboxMic.Live ? Color.FromArgb(30, 140, 90)
                    : Theme.PanelHi;
                badge.ForeColor = on ? Color.White : Theme.Dim;
                badge.FlatAppearance.MouseOverBackColor = Theme.Hover(badge.BackColor);
                tips.SetToolTip(
                    badge,
                    on
                        ? Lang.T(XboxMic.Status)
                            + (
                                XboxMic.Linked
                                    ? "\n" + Lang.T("Your controller plays the Xbox only while it\u2019s connected, not Netbeast.")
                                    : ""
                            )
                            + "\n"
                            + Lang.T("Click to turn Xbox bridge off.")
                        : "Xbox bridge is off. Click to connect your microphone to your Xbox, without opening its page."
                );
            };
            told();
            XboxMic.StateChanged += told;
            badge.Disposed += delegate
            {
                XboxMic.StateChanged -= told;
            };
            views.Controls.Add(badge);
        }
        views.Controls.Add(streamBadge);
        views.Controls.Add(sortButton);
        // one View button instead of a row of them: grid or list, couch mode and minimal mode
        viewButton = ViewButton("\u25A6  View", "How your games are shown");
        viewButton.Width = 86;
        viewButton.Font = Theme.Font(10);
        var viewMenu = new ContextMenuStrip { Renderer = new DarkMenu() };
        viewMenu.Opening += delegate
        {
            viewMenu.Items.Clear();
            Action<string, bool, Action> item = (text, on, act) =>
            {
                var i = new ToolStripMenuItem(text)
                {
                    Checked = on,
                    ForeColor = Color.White,
                    BackColor = Theme.Panel,
                };
                i.Click += delegate
                {
                    act();
                };
                viewMenu.Items.Add(i);
            };
            item(
                "Covers",
                !GameTile.ListMode,
                () =>
                {
                    Docking.Hide();
                    SetView(false);
                }
            );
            item(
                "List",
                GameTile.ListMode,
                () =>
                {
                    Docking.Hide();
                    SetView(true);
                }
            );
            // Genres: the ones your installed games have, the most common first
            viewMenu.Items.Add(new ToolStripSeparator());
            var byGenre = Genres.Counts(games.Where(g => !Settings.Hidden.Contains(g.Store) && !Settings.HiddenGames.Contains(g.Key)));
            if (byGenre.Count == 0)
                viewMenu.Items.Add(
                    new ToolStripMenuItem(Lang.T("Genres: still being looked up")) { Enabled = false, BackColor = Theme.Panel }
                );
            else
            {
                Action<string> pick = genre =>
                {
                    Docking.Hide();
                    genreFilter = genre;
                    ShowGames();
                };
                item("All genres", genreFilter == null, () => pick(null));
                foreach (var kv in byGenre.Take(16))
                {
                    string genre = kv.Key;
                    item(genre + "  (" + kv.Value + ")", genreFilter == genre, () => pick(genre));
                }
            }
            viewMenu.Items.Add(new ToolStripSeparator());
            item("Couch mode (F11): full screen, for a TV", false, OpenCouch);
            item(
                "Minimal mode: a small window with just your games",
                false,
                () =>
                {
                    Settings.Minimal = !Settings.Minimal;
                    Settings.Save();
                    ApplyMinimal();
                }
            );
        };
        viewButton.Click += delegate
        {
            viewMenu.Show(viewButton, new Point(0, viewButton.Height));
        };
        views.Controls.Add(viewButton);
        // minimal mode: a small window with just your games
        minimalButton = ViewButton("\u25AD", "");
        minimalButton.Click += delegate
        {
            Settings.Minimal = !Settings.Minimal;
            Settings.Save();
            ApplyMinimal();
        };
        minimalButton.Visible = false; // only in minimal mode, to leave it
        views.Controls.Add(minimalButton);
        // in minimal mode, Settings and Close-launchers move up here (and the Friends button is dropped)
        minSettingsButton = ViewButton("\u2699", "Settings");
        minSettingsButton.Font = new Font("Segoe UI Symbol", 12);
        minSettingsButton.Click += delegate
        {
            OpenSettings();
        };
        minSettingsButton.Visible = false;
        views.Controls.Add(minSettingsButton);
        if (!Program.Linux)
        {
            minCloseButton = ViewButton("\u23FB", "Close game launchers");
            minCloseButton.Font = new Font("Segoe UI Symbol", 12);
            minCloseButton.Click += delegate
            {
                CloseLaunchers();
            };
            minCloseButton.Visible = false;
            views.Controls.Add(minCloseButton);
        }
        viewsPanel = views;
        // the Spotify player (Windows): opens a panel on the right
        if (!Program.Linux)
        {
            playerButton = ViewButton("\u266B", "Spotify player");
            playerButton.Click += delegate
            {
                TogglePlayer();
            };
            views.Controls.Add(playerButton);
        }
        // voice commands (Windows): the microphone button turns them on and off
        if (!Program.Linux)
        {
            voiceButton = ViewButton("\uD83C\uDFA4", "");
            voiceButton.Font = new Font("Segoe UI Emoji", 12);
            voiceButton.Click += delegate
            {
                Settings.VoiceCommands = !Settings.VoiceCommands;
                Settings.Save();
                ApplyVoice(true);
            };
            views.Controls.Add(voiceButton);
        }
        ApplyParts();
        ShowViewButtons();
        top.Controls.Add(box);
        top.Controls.Add(views);
        top.Controls.Add(updateHolder);
        return top;
    }

    bool minimalShown;

    Rectangle fullBounds;

    FormWindowState fullState;

    // ---------- minimal mode: a small window with just the search box and your games, and the extras switched off
    // (no intro, news, weather, Spotify, sound effects, voice commands or hover cards). Your settings for them are kept.
    void ApplyMinimal()
    {
        bool on = Settings.Minimal;
        SuspendLayout();
        if (on)
            Docking.Hide();
        if (sidePanel != null)
            sidePanel.Visible = !on;
        if (streamBadge != null)
            streamBadge.Visible = !on && Parts.Shown("streaming");
        if (xboxBadge != null)
            xboxBadge.Visible = !on && Parts.Shown("xboxmic");
        viewButton.Visible = !on;
        if (playerButton != null)
            playerButton.Visible = !on && Parts.Shown("spotify");
        if (voiceButton != null)
            voiceButton.Visible = !on && Parts.Shown("voice");
        if (minimalButton != null)
            minimalButton.Visible = on;
        if (minSettingsButton != null)
            minSettingsButton.Visible = on; // Settings + Close-launchers show in the top bar only in minimal mode
        if (minCloseButton != null)
            minCloseButton.Visible = on;
        monitor.Compact = on; // hide the bottom bar's buttons (incl. Friends) in minimal mode
        ApplyNews();
        if (on)
        {
            if (player != null)
                player.Visible = false;
        }
        else if (Settings.PlayerOpen)
            ShowPlayer(true);
        if (on)
        {
            if (friends != null)
                friends.Visible = false;
            monitor.FriendsOn = false;
        }
        else if (Settings.FriendsOpen)
            ShowFriends(true);
        ShowMini();
        if (voiceButton != null)
            ApplyVoice(false);
        MinimumSize = on ? new Size(720, 520) : new Size(940, 680); // the full window needs room for the side menu
        if (on && !minimalShown)
        {
            fullState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState;
            fullBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            WindowState = FormWindowState.Normal;
            var area = Screen.FromControl(this).WorkingArea;
            var size = new Size(Math.Min(720, area.Width), Math.Min(780, area.Height));
            Bounds = new Rectangle(
                Math.Max(area.Left, Math.Min(Left, area.Right - size.Width)),
                Math.Max(area.Top, Math.Min(Top, area.Bottom - size.Height)),
                size.Width,
                size.Height
            );
            GameTile.ListMode = true;
        }
        else if (!on && minimalShown)
        {
            if (fullBounds.Width > 0)
                Bounds = fullBounds;
            WindowState = fullState;
            GameTile.ListMode = Settings.ListView;
        }
        minimalShown = on;
        if (minimalButton != null)
        {
            minimalButton.BackColor = on ? Theme.Accent : Theme.PanelHi;
            tips.SetToolTip(
                minimalButton,
                on ? "Leave minimal mode (back to the full window)" : "Minimal mode: a small, light window with just your games"
            );
        }
        FitViews();
        ShowViewButtons();
        ResumeLayout();
        ShowGames();
    }

    Action menuParts; // the side menu's entries that can be hidden

    // Shows and hides the parts you picked: in the menu, the top bar and the bottom bar
    void ApplyParts()
    {
        if (menuParts != null)
            menuParts();
        monitor.DiscordShown = Parts.Shown("discord");
        monitor.FriendsShown = Parts.Shown("friends");
        monitor.Invalidate();
        if (playerButton != null)
            playerButton.Visible = !Settings.Minimal && Parts.Shown("spotify");
        if (voiceButton != null)
            voiceButton.Visible = !Settings.Minimal && Parts.Shown("voice");
        if (xboxBadge != null)
            xboxBadge.Visible = !Settings.Minimal && Parts.Shown("xboxmic");
        ShowStreamBadge(); // (sizes the row too)
    }

    FlowLayoutPanel viewsPanel;
    Button xboxBadge;

    // the top bar's button row sizes itself to the buttons showing
    void FitViews()
    {
        if (viewsPanel == null)
            return;
        int w = 12 + 46; // sort
        if (!Settings.Minimal)
        {
            w += viewButton.Width + 6; // View
            if (playerButton != null && Parts.Shown("spotify"))
                w += 46; // Spotify player
            if (voiceButton != null && Parts.Shown("voice"))
                w += 46; // voice commands
        }
        else
        {
            w += 46 + 46; // leave minimal mode, Settings (minimal)
            if (minCloseButton != null)
                w += 46; // Close launchers (minimal, Windows)
        }
        if (streamBadge != null && !Settings.Minimal && Parts.Shown("streaming"))
            w += streamBadge.Width + 6;
        if (xboxBadge != null && !Settings.Minimal && Parts.Shown("xboxmic"))
            w += xboxBadge.Width + 6;
        if (viewsPanel.Width != w)
            viewsPanel.Width = w;
    }

    Button ViewButton(string icon, string tip)
    {
        var b = Theme.FlatButton(icon, 40, 40);
        b.TextAlign = ContentAlignment.MiddleCenter;
        b.Padding = Padding.Empty;
        b.Margin = new Padding(0, 0, 6, 0);
        b.Font = new Font("Segoe UI Symbol", 13);
        tips.SetToolTip(b, tip);
        return b;
    }

    void ShowViewButtons()
    {
        viewButton.Text = (GameTile.ListMode ? "\u2630" : "\u25A6") + "  View";
    }

    void SetView(bool list)
    {
        if (GameTile.ListMode == list)
            return;
        GameTile.ListMode = list;
        Settings.ListView = list;
        Settings.Save();
        ShowViewButtons();
        ShowGames();
    }

    // the window title, with a holiday greeting while one is on
    string TitleText()
    {
        var h = Themes.ActiveHoliday();
        return Program.AppName + " " + Program.Version + (h != null ? "  —  " + h.Emoji + " " + h.Greeting : "");
    }

    // re-dress when a holiday starts or ends mid-session (colours read at paint update at once; a restart isn't forced)
    void CheckHoliday()
    {
        var was = Themes.Applied;
        Themes.Apply();
        if (Themes.Applied == was)
            return;
        Text = TitleText();
        Program.Try(() =>
        {
            Native.ApplyOpacityToAll();
            foreach (Form f in Application.OpenForms)
                f.Invalidate(true);
        });
    }

    // Update the sidebar FPS readout (moved here from the bottom bar). Runs from a background thread, so marshal to the UI.
    void SideFps(int fps, string game, string noFps)
    {
        if (!IsHandleCreated)
            return;
        BeginInvoke(
            (Action)(
                () =>
                {
                    var s = lastSnap;
                    Overlay.Update(fps >= 0 && game != null, fps, s.CpuTemp, s.Cpu, s.Gpu, s.GpuTemp); // the on-screen overlay, shown only over the game
                    if (fps >= 0 && game != null)
                    {
                        sideFps.ForeColor =
                            fps >= 60 ? Color.FromArgb(70, 230, 140)
                            : fps >= 30 ? Theme.Gold
                            : Color.FromArgb(255, 100, 100);
                        sideFps.Say(game, fps + " FPS");
                        sideFps.Visible = true;
                    }
                    else if (noFps != null)
                    {
                        sideFps.ForeColor = Theme.Dim;
                        sideFps.Say(noFps, "FPS off");
                        sideFps.Visible = true;
                    }
                    else
                    {
                        sideFps.Visible = false;
                    }
                }
            )
        );
    }
}
