// Netbeast - the main window: a game's right-click menu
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
    // Apply the dark theme to a submenu dropdown.
    static void InOrder(ToolStripMenuItem group, params string[] names)
    {
        var all = group.DropDownItems.Cast<ToolStripItem>().ToList();
        group.DropDownItems.Clear();
        group.DropDownItems.AddRange(
            all.OrderBy(i =>
                {
                    int n = Array.FindIndex(names, x => i.Text.Contains(x));
                    return n < 0 ? 99 : n;
                })
                .ToArray()
        );
    }

    void StyleDrop(ToolStripMenuItem parent)
    {
        var dd = parent.DropDown as ToolStripDropDownMenu;
        if (dd != null)
            dd.Renderer = new DarkMenu();
        parent.DropDown.BackColor = Theme.Panel;
        foreach (ToolStripItem i in parent.DropDownItems)
        {
            i.ForeColor = Color.White;
            i.BackColor = Theme.Panel;
        }
    }

    // A small themed name prompt (for new collections, etc.). Returns the trimmed text, or null if cancelled.
    string PromptName(string title, string prompt)
    {
        using (
            var d = new Form
            {
                Text = title,
                ClientSize = new Size(360, 132),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Theme.Bg,
                ForeColor = Color.White,
                Font = Theme.Font(10),
                ShowInTaskbar = false,
            }
        )
        {
            Native.BlackTitleBar(d);
            var lbl = new Label
            {
                Text = prompt,
                Location = new Point(16, 16),
                AutoSize = true,
            };
            var box = new TextBox
            {
                Location = new Point(16, 44),
                Width = 328,
                BackColor = Theme.PanelHi,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
            };
            var ok = Theme.FlatButton("OK", 90, 32);
            ok.BackColor = Theme.Accent;
            ok.TextAlign = ContentAlignment.MiddleCenter;
            ok.Padding = Padding.Empty;
            ok.Location = new Point(254, 88);
            ok.DialogResult = DialogResult.OK;
            var cancel = Theme.FlatButton("Cancel", 90, 32);
            cancel.BackColor = Theme.PanelHi;
            cancel.TextAlign = ContentAlignment.MiddleCenter;
            cancel.Padding = Padding.Empty;
            cancel.Location = new Point(156, 88);
            cancel.DialogResult = DialogResult.Cancel;
            d.Controls.AddRange(new Control[] { lbl, box, ok, cancel });
            d.AcceptButton = ok;
            d.CancelButton = cancel;
            return d.ShowDialog(this) == DialogResult.OK ? box.Text.Trim() : null;
        }
    }

    // Uninstall a game using its own uninstaller / the store, or Windows "Apps & features" as a fallback. Netbeast only deletes files itself for Epic games no launcher knows about, after asking.
    void Uninstall(Game g)
    {
        if (AmazonGames.Has(g) || LinuxGames.Has(g) || (Installs.Ours(g) && EpicManifest.For(g.Folder) != null))
        { // no launcher knows it: Netbeast takes it away, going by Epic's list of its files
            if (
                MessageBox.Show(
                    this,
                    "Uninstall "
                        + g.Name
                        + "?\n\nThis deletes the game\u2019s files in "
                        + g.Folder
                        + ". Anything else in that folder, like mods or saves, stays.",
                    "Uninstall " + g.Name,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2
                ) != DialogResult.Yes
            )
                return;
            if (PlayTracker.On(g) || Installs.For(g) != null)
            {
                status.Text = "Close " + g.Name + " first.";
                return;
            }
            status.Text = "Uninstalling " + g.Name + "\u2026";
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    bool ok = false;
                    Program.Try(() => ok = Installs.Uninstall(g));
                    ui.Post(
                        delegate
                        {
                            if (IsDisposed)
                                return;
                            status.Text = ok ? g.Name + " is uninstalled." : "Couldn\u2019t uninstall " + g.Name + ".";
                            Rescan(true);
                        },
                        null
                    );
                }
            );
            return;
        }
        Program.Try(() =>
        {
            if (g.Store == "Steam" && !string.IsNullOrEmpty(g.AppId))
            {
                Program.Open("steam://uninstall/" + g.AppId);
                status.Text = "Opening Steam to uninstall " + g.Name;
                return;
            }
            if (g.Folder != null && Directory.Exists(g.Folder))
            {
                var un = Directory.GetFiles(g.Folder, "unins*.exe").Concat(Directory.GetFiles(g.Folder, "uninstall*.exe")).FirstOrDefault();
                if (un != null)
                {
                    Outside.Start(new System.Diagnostics.ProcessStartInfo(un) { UseShellExecute = true });
                    status.Text = "Running the uninstaller for " + g.Name;
                    return;
                }
            }
            Program.Open("ms-settings:appsfeatures");
            status.Text = "Opened Windows \u2018Apps & features\u2019 \u2014 remove " + g.Name + " there";
        });
    }

    // Right-click on a game. Filled in each time it opens, so what it says is always up to date (and a big library doesn't make hundreds of menus)
    ContextMenuStrip TileMenu(Game g)
    {
        var m = new ContextMenuStrip { Renderer = new DarkMenu(), ShowImageMargin = false };
        m.Opening += (o, e) =>
        {
            var old = m.Items.Cast<ToolStripItem>().ToList();
            m.Items.Clear();
            foreach (var i in old)
                i.Dispose();
            FillTileMenu(m, g);
            e.Cancel = false;
        };
        return m;
    }

    // Takes the last time a game was played back, after asking
    void UndoLastPlay(Game g)
    {
        var last = PlayHistory.LastPlay(g);
        if (last == null)
            return;
        int mins = (int)Math.Round(last.Item2);
        string what =
            "Forget that "
            + g.Name
            + " was "
            + PlayHistory.Relative(last.Item1).ToLowerInvariant()
            + (mins > 0 ? " (" + mins + " min)" : "")
            + "?\n\n"
            + (
                last.Item3.HasValue
                    ? "It goes back to \u201C" + PlayHistory.Relative(last.Item3.Value) + "\u201D."
                    : "It goes back to never played."
            )
            + (g.Store == "Steam" || g.Store == "Epic" ? "\n" + g.Store + " keeps its own hours: those don\u2019t change." : "");
        if (
            MessageBox.Show(this, what, "Undo last play", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
            != DialogResult.Yes
        )
            return;
        if (!PlayHistory.UndoLast(g))
            return;
        Sfx.Select();
        status.Text = "Undone: " + g.Name + " isn\u2019t counted as played then.";
        ShowGames();
        PlayChanged();
        if (recentFlow != null)
            FillRecent();
    }

    // Everyday things on top; the rest in three groups: Organize, About this game and Manage
    void FillTileMenu(ContextMenuStrip m, Game g)
    {
        var organize = new ToolStripMenuItem("\uD83D\uDDC2  Organize");
        var about = new ToolStripMenuItem(
            "\u2139  About this game" + (g.Store == "Steam" && !g.NotInstalled && GameNews.IsNew(g) ? "  \u2022" : "")
        );
        var manage = new ToolStripMenuItem("\uD83D\uDEE0  Manage");
        m.Items.Add(
            g.NotInstalled ? "\u2B07  Install" : "\u25B6  Play",
            null,
            delegate
            {
                BeginInvoke((Action)(() => Play(g)));
            }
        );
        var stopIt = new ToolStripMenuItem("\u25A0  Stop") { Visible = false };
        stopIt.Click += delegate
        {
            BeginInvoke(
                (Action)(
                    () =>
                    {
                        if (PlayTracker.On(g))
                            PlayOrStop(g, true);
                    }
                )
            );
        };
        m.Items.Add(stopIt);
        stopIt.Visible = PlayTracker.On(g);
        stopIt.Text = PlayTracker.Starting(g) ? "\u25A0  Stop starting it" : "\u25A0  Close game\u2026";
        // while it installs
        var hold = new ToolStripMenuItem("\u23F8  Pause") { Visible = false };
        hold.Click += delegate
        {
            var j = Installs.For(g);
            if (j == null)
                return;
            if (j.Now == Install.State.Paused || j.Now == Install.State.Failed)
                Installs.Resume(j);
            else
                Installs.Pause(j);
        };
        m.Items.Add(hold);
        var end = new ToolStripMenuItem("\u2715  Cancel install\u2026") { Visible = false };
        end.Click += delegate
        {
            BeginInvoke((Action)(() => InstallWindow.AskCancel(this, Installs.For(g))));
        };
        m.Items.Add(end);
        var firstItem = m.Items[0];
        {
            var j = Installs.For(g);
            if (g.NotInstalled)
                firstItem.Text = j != null ? "\u2B07  Show the download" : "\u2B07  Install";
            hold.Visible = j != null && !j.Steam && !j.Dropped;
            hold.Text = j != null && (j.Now == Install.State.Paused || j.Now == Install.State.Failed) ? "\u25B6  Resume" : "\u23F8  Pause";
            end.Visible = j != null && j.CanDrop;
            end.Text = j != null && j.Move ? "\u2715  Cancel move\u2026" : "\u2715  Cancel install\u2026";
        }
        bool fav = Settings.Favorites.Contains(g.Key);
        m.Items.Add(
            fav ? "\u2661  Remove from favorites" : "\u2665  Add to favorites",
            null,
            delegate
            {
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (fav)
                                Settings.Favorites.Remove(g.Key);
                            else
                                Settings.Favorites.Add(g.Key);
                            Settings.Save();
                            ShowGames();
                        }
                    )
                );
            }
        );
        bool wish = Settings.Wishlist.Contains(g.Key);
        organize.DropDownItems.Add(
            wish ? "\uD83C\uDF81  Remove from wishlist" : "\uD83C\uDF81  Add to wishlist",
            null,
            delegate
            {
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (wish)
                                Settings.Wishlist.Remove(g.Key);
                            else
                                Settings.Wishlist.Add(g.Key);
                            Settings.Save();
                            status.Text = (wish ? "Removed " : "Added ") + g.Name + (wish ? " from" : " to") + " your wishlist";
                        }
                    )
                );
            }
        );
        organize.DropDownItems.Add(
            (GameNotes.Has(g) ? "\uD83D\uDCDD  Notes (saved)\u2026" : "\uD83D\uDCDD  Notes\u2026"),
            null,
            delegate
            {
                BeginInvoke((Action)(() => NotesWindow.Open(this, g)));
            }
        );

        if (g.Store == "Steam" && !g.NotInstalled)
            about.DropDownItems.Add(
                "\uD83D\uDCF0  What\u2019s new" + (GameNews.IsNew(g) ? "  \u2022" : "\u2026"),
                null,
                delegate
                {
                    BeginInvoke((Action)(() => GameNewsWindow.Open(this, games, g)));
                }
            );
        if (g.Store == "Steam" && !g.NotInstalled && !Program.Linux)
            manage.DropDownItems.Add(
                "\uD83D\uDD27  Repair: check its files",
                null,
                delegate
                {
                    BeginInvoke((Action)(() => CheckFiles(g)));
                }
            );
        if (Installs.EpicOurs(g) && EpicAccount.SignedIn)
            manage.DropDownItems.Add(
                "\u2795  Add-ons (DLC)\u2026",
                null,
                delegate
                {
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (Installs.For(g) == null)
                                {
                                    if (AddonsWindow.Open(this, g))
                                        status.Text = "Installing add-ons for " + g.Name + ".";
                                }
                                else
                                    InstallWindow.Open(this, g);
                            }
                        )
                    );
                }
            );
        if (GameMove.Can(g))
            manage.DropDownItems.Add(
                "\u21C4  Move to another drive\u2026",
                null,
                delegate
                {
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (PlayTracker.On(g))
                                {
                                    status.Text = "Close " + g.Name + " first.";
                                    return;
                                }
                                InstallWindow.Move(this, g);
                            }
                        )
                    );
                }
            );
        if (g.Store == "Amazon" ? AmazonGames.Has(g) && AmazonAccount.SignedIn : Installs.EpicOurs(g) && EpicAccount.SignedIn)
            manage.DropDownItems.Add(
                "\uD83D\uDD27  Repair or update: check its files",
                null,
                delegate
                {
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                Installs.Renew(g);
                                status.Text = "Checking " + g.Name + "\u2019s files. Its cover shows how far it is.";
                            }
                        )
                    );
                }
            );
        if (g.Store != "Emulators")
            about.DropDownItems.Add(
                "\uD83D\uDDA5  Can my PC run it?",
                null,
                delegate
                {
                    BeginInvoke(
                        (Action)(() => CanRunWindow.Open(this, g.Name, g.Store == "Steam" ? g.AppId : null, !g.NotInstalled, OpenSpace))
                    );
                }
            );

        // completion status
        var statusMenu = new ToolStripMenuItem("\u2714  Status");
        string curStatus = Settings.Completion.ContainsKey(g.Key) ? Settings.Completion[g.Key] : "";
        string[][] states = new[]
        {
            new[] { "", "Not played" },
            new[] { "playing", "Playing" },
            new[] { "beaten", "Beaten" },
            new[] { "completed", "Completed" },
            new[] { "abandoned", "Abandoned" },
        };
        foreach (var st in states)
        {
            var val = st[0];
            var it = new ToolStripMenuItem(st[1]) { Checked = curStatus == val };
            it.Click += delegate
            {
                if (val == "")
                    Settings.Completion.Remove(g.Key);
                else
                    Settings.Completion[g.Key] = val;
                Settings.Save();
                BeginInvoke((Action)ShowGames);
            };
            statusMenu.DropDownItems.Add(it);
        }
        StyleDrop(statusMenu);
        organize.DropDownItems.Add(statusMenu);

        // your star rating
        var rateMenu = new ToolStripMenuItem("\u2605  Rating");
        int curRate = Settings.Ratings.ContainsKey(g.Key) ? Settings.Ratings[g.Key] : 0;
        for (int r = 0; r <= 5; r++)
        {
            var val = r;
            var it = new ToolStripMenuItem(r == 0 ? "No rating" : new string('\u2605', r)) { Checked = curRate == r };
            it.Click += delegate
            {
                if (val == 0)
                    Settings.Ratings.Remove(g.Key);
                else
                    Settings.Ratings[g.Key] = val;
                Settings.Save();
                BeginInvoke((Action)ShowGames);
            };
            rateMenu.DropDownItems.Add(it);
        }
        StyleDrop(rateMenu);
        organize.DropDownItems.Add(rateMenu);

        // collections
        var colMenu = new ToolStripMenuItem("\uD83D\uDCC1  Collections");
        colMenu.DropDownItems.Add("\u2026");
        colMenu.DropDownOpening += delegate
        {
            colMenu.DropDownItems.Clear();
            foreach (var name in Settings.Collections.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList())
            {
                var nm = name;
                var it = new ToolStripMenuItem(nm) { Checked = Settings.Collections[nm].Contains(g.Key) };
                it.Click += delegate
                {
                    var set = Settings.Collections[nm];
                    if (set.Contains(g.Key))
                        set.Remove(g.Key);
                    else
                        set.Add(g.Key);
                    Settings.Save();
                    BeginInvoke((Action)ShowGames);
                };
                colMenu.DropDownItems.Add(it);
            }
            if (Settings.Collections.Count > 0)
                colMenu.DropDownItems.Add(new ToolStripSeparator());
            colMenu.DropDownItems.Add(
                "New collection\u2026",
                null,
                delegate
                {
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                var name = PromptName("New collection", "Name this collection:");
                                if (string.IsNullOrEmpty(name))
                                    return;
                                if (!Settings.Collections.ContainsKey(name))
                                    Settings.Collections[name] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                Settings.Collections[name].Add(g.Key);
                                Settings.Save();
                                status.Text = "Added " + g.Name + " to \u201C" + name + "\u201D";
                                ShowGames();
                            }
                        )
                    );
                }
            );
            StyleDrop(colMenu);
        };
        StyleDrop(colMenu);
        organize.DropDownItems.Add(colMenu);

        if (!Program.Linux && !g.NotInstalled)
            manage.DropDownItems.Add(
                (LaunchOpts.Has(g) ? "\u2699  Launch options (set)\u2026" : "\u2699  Launch options\u2026"),
                null,
                delegate
                {
                    BeginInvoke((Action)(() => LaunchOptsWindow.Open(this, g)));
                }
            );
        if (PlayHistory.CanUndo(g) && !PlayTracker.On(g))
            manage.DropDownItems.Add(
                "\u21A9  Undo last play\u2026",
                null,
                delegate
                {
                    BeginInvoke((Action)(() => UndoLastPlay(g)));
                }
            );
        if (Settings.StreamerMode)
            manage.DropDownItems.Add(
                StreamSetups.Get(g).Any ? "\uD83D\uDCFA  Stream setup (set)\u2026" : "\uD83D\uDCFA  Stream setup\u2026",
                null,
                delegate
                {
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (StreamSetupWindow.Open(this, g))
                                    status.Text = "Saved the stream setup of " + g.Name;
                            }
                        )
                    );
                }
            );

        organize.DropDownItems.Add(
            "\uD83D\uDE48  Hide game",
            null,
            delegate
            {
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            Settings.HiddenGames.Add(g.Key);
                            Settings.Save();
                            status.Text = "Hid " + g.Name + "  \u2014  Tools \u25B8 Hidden games to bring it back";
                            ShowGames();
                        }
                    )
                );
            }
        );

        // (per-game save backup lives in Tools ▸ Saves && shader cache, alongside auto-backup — one clear home)
        // keyboard/mouse mapping through AntiMicroX
        var map = new ToolStripMenuItem("\uD83C\uDFAE  Controller mapping (AntiMicroX)");
        map.DropDownItems.Add("\u2026"); // filled in when opened, so nothing is checked for every game up front
        map.DropDownOpening += delegate
        {
            map.DropDownItems.Clear();
            var profile = AntiMicro.ProfileFor(g);
            if (!AntiMicro.Installed)
                map.DropDownItems.Add(
                    "Get AntiMicroX (free) to map your controller to keys\u2026",
                    null,
                    delegate
                    {
                        Program.Try(() => Program.Open(AntiMicro.Releases));
                    }
                );
            else
            {
                if (profile != null)
                    map.DropDownItems.Add(new ToolStripMenuItem("Profile: " + Path.GetFileName(profile)) { Enabled = false });
                map.DropDownItems.Add(
                    profile == null ? "Choose a profile for this game\u2026" : "Choose a different profile\u2026",
                    null,
                    delegate
                    {
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    using (
                                        var d = new OpenFileDialog
                                        {
                                            Title = "Choose an AntiMicroX profile for " + g.Name,
                                            Filter = "AntiMicroX profiles (*.amgp)|*.amgp|All files|*",
                                        }
                                    )
                                    {
                                        if (d.ShowDialog(this) != DialogResult.OK)
                                            return;
                                        Settings.Profiles[g.Key] = d.FileName;
                                        Settings.UseAntiMicro = true;
                                        Settings.Save(); // (choosing one turns the mapping on)
                                        status.Text =
                                            g.Name + " will use " + Path.GetFileName(d.FileName) + " whenever you start it from Netbeast";
                                    }
                                }
                            )
                        );
                    }
                );
                if (profile != null)
                    map.DropDownItems.Add(
                        "Remove the profile",
                        null,
                        delegate
                        {
                            Settings.Profiles.Remove(g.Key);
                            Settings.Save();
                            status.Text = g.Name + " no longer loads a controller profile";
                        }
                    );
                map.DropDownItems.Add(
                    "Open AntiMicroX to make or edit profiles",
                    null,
                    delegate
                    {
                        Program.Try(AntiMicro.OpenApp);
                    }
                );
            }
            foreach (ToolStripItem i in map.DropDownItems)
            {
                i.ForeColor = Color.White;
                i.BackColor = Theme.Panel;
            }
        };
        ((ToolStripDropDownMenu)map.DropDown).Renderer = new DarkMenu();
        map.DropDown.BackColor = Theme.Panel;
        manage.DropDownItems.Add(map);
        about.DropDownItems.Add(
            "\u2139  Game info (IGDB)",
            null,
            delegate
            {
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (GameInfoWindow.Open(this, g))
                            {
                                SettingsWindow.NextPage = "Games";
                                OpenSettings();
                            }
                        }
                    )
                );
            }
        );
        about.DropDownItems.Add(
            "\u23F1  How long to beat\u2026",
            null,
            delegate
            {
                Program.Try(() => Program.Open("https://howlongtobeat.com/?q=" + Uri.EscapeDataString(g.Name))); // opens HowLongToBeat's times for this game
            }
        );
        about.DropDownItems.Add(
            "\uD83D\uDCA1  Tips && cheats",
            null,
            delegate
            {
                BeginInvoke((Action)(() => CheatsWindow.Open(this, games, g)));
            }
        );
        if (g.Store == "Steam")
            about.DropDownItems.Add(
                "\uD83C\uDFC6  Achievements",
                null,
                delegate
                {
                    BeginInvoke((Action)(() => AchievementsWindow.Open(this, g)));
                }
            );
        if (g.Copies != null)
            manage.DropDownItems.Add(
                "\uD83D\uDCBE  " + g.Copies.Count + " copies installed \u2014 show them\u2026",
                null,
                delegate
                {
                    BeginInvoke((Action)(() => OpenStorage(2)));
                }
            );
        if (g.Folder != null)
            manage.DropDownItems.Add(
                "\uD83D\uDCC1  Open install folder",
                null,
                delegate
                {
                    Program.Try(() => Program.Open(g.Folder));
                }
            );
        foreach (var x in AddOns.MenuFor(g))
        {
            var a = x.Key;
            var i = x.Value;
            manage.DropDownItems.Add(
                "\uD83E\uDDE9  " + i.Text,
                null,
                delegate
                {
                    AddOns.Click(a, i, g);
                }
            );
        }
        m.Items.Add(new ToolStripSeparator());
        InOrder(organize, "Collections", "Status", "Rating", "Notes", "wishlist", "Hide");
        InOrder(about, "Game info", "Achievements", "What\u2019s new", "How long", "Tips", "Can my PC");
        InOrder(manage, "Launch options", "Controller mapping", "Open install", "Move", "Repair", "Add-ons", "copies installed");
        foreach (var group in new[] { organize, about, manage })
            if (group.DropDownItems.Count > 0)
            {
                StyleDrop(group);
                ((ToolStripDropDownMenu)group.DropDown).ShowImageMargin = false;
                m.Items.Add(group);
            }
        if (!g.NotInstalled)
            m.Items.Add(new ToolStripSeparator());
        if ((!Program.Linux || LinuxGames.Has(g)) && !g.NotInstalled && (g.Store == "Steam" || g.Folder != null || g.Store == "Added"))
            m.Items.Add(
                "\uD83D\uDDD1  Uninstall\u2026",
                null,
                delegate
                {
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (Installs.Ours(g) || LinuxGames.Has(g))
                                {
                                    Uninstall(g);
                                    return;
                                }
                                if (
                                    MessageBox.Show(
                                        this,
                                        "Uninstall "
                                            + g.Name
                                            + "?\n\nThis runs the game's own uninstaller (or opens where you can remove it). Netbeast won't delete anything itself.",
                                        "Uninstall " + g.Name,
                                        MessageBoxButtons.YesNo,
                                        MessageBoxIcon.Warning
                                    ) == DialogResult.Yes
                                )
                                    Uninstall(g);
                            }
                        )
                    );
                }
            );
        if (g.Store == "Added")
            m.Items.Add(
                "\u2716  Remove from Netbeast",
                null,
                delegate
                {
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                Settings.Added.RemoveAll(a => a.Equals(g.Target, StringComparison.OrdinalIgnoreCase));
                                Settings.Save();
                                games.Remove(g);
                                ShowGames();
                            }
                        )
                    );
                }
            );
        if (m.Items[m.Items.Count - 1] is ToolStripSeparator)
            m.Items.RemoveAt(m.Items.Count - 1);
    }

    // Steam checks the game's files with its window out of the way; Netbeast says when it's done
    public void CheckFiles(Game g)
    {
        status.Text = "Steam is checking " + g.Name + "'s files\u2026";
        FileCheck.Start(
            g,
            (launch, w) =>
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            LaunchNotice.Sync(launch, w, this);
                            if (w.What != LaunchWait.Kind.Checked)
                                return;
                            status.Text = g.Name + ": " + w.Text;
                            if (LaunchNotice.Hidden(this))
                                Program.Try(() => tray.ShowBalloonTip(8000, g.Name, w.Head + ". " + w.Text, ToolTipIcon.Info)); // you're in a game: Windows keeps it for later
                        }
                    )
                )
        );
    }

    // Asks Steam to start a game (again). Any thread.
    public static void AskSteam(Game g)
    {
        if (g.Target == null)
            return;
        if (g.Target.Contains("://"))
            Program.Open(g.Target);
        else
            Outside.Start(
                new ProcessStartInfo(g.Target, ArgsFor(g)) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(g.Target) }
            );
    }

    // Owned but not installed: its launcher's own install window. Once it's downloading, that window goes out of the way
    void AskLauncher(Game g)
    {
        Sfx.Select();
        var by =
            g.Store == "Steam" ? "Steam"
            : g.Store == "Epic" ? "Epic Games"
            : g.Store == "EA" ? "the EA app"
            : g.Store == "Amazon" ? "Amazon Games"
            : "Ubisoft Connect";
        if (!Program.Linux && StoreIcons.LauncherExe(g.Store) == null)
        {
            status.Text = g.Name + " installs with " + by + ", which isn\u2019t on this PC.";
            return;
        }
        LauncherCloser.LetItShow(15);
        InstallWatch.Begin(g);
        var link = g.Store == "Steam" ? "steam://install/" + g.AppId : g.Target;
        Program.Try(() => Program.Open(link));
        status.Text =
            g.Target == "uplay://"
                ? "Opening Ubisoft Connect: install " + g.Name + " from your games there"
                : "Asking " + by + " to install " + g.Name + "\u2026";
    }
}
