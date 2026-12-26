// Netbeast - "Saves & shader cache" window: save backups on one tab, shader caches on the other
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

class ToolsWindow : Form
{
    static ToolsWindow open;
    readonly List<Game> games;
    readonly Panel savesPage = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22, 6, 22, 12) };
    readonly Panel shaderPage = new Panel
    {
        Dock = DockStyle.Fill,
        Padding = new Padding(22, 6, 22, 12),
        Visible = false,
    };
    readonly List<Button> tabs = new List<Button>();
    readonly ListView saveList = DarkList();
    readonly ListView shaderList = DarkList();
    readonly Label saveStatus = new Label
    {
        Dock = DockStyle.Bottom,
        Height = 26,
        ForeColor = Theme.Dim,
        TextAlign = ContentAlignment.MiddleLeft,
        UseMnemonic = false,
    };
    readonly Label shaderStatus = new Label
    {
        Dock = DockStyle.Bottom,
        Height = 26,
        ForeColor = Theme.Dim,
        TextAlign = ContentAlignment.MiddleLeft,
        UseMnemonic = false,
    };
    readonly Label backupPath = new Label
    {
        AutoSize = true,
        ForeColor = Color.White,
        UseMnemonic = false,
    };
    readonly Dictionary<Game, List<string>> saveFiles = new Dictionary<Game, List<string>>();
    int busy;

    ToolsWindow(List<Game> list)
    {
        games = list.Where(g => g.Store != "Emulators").ToList();
        Text = "Saves & shader cache";
        Size = new Size(900, 640);
        MinimumSize = new Size(700, 480);
        StartPosition = FormStartPosition.CenterParent;
        DoubleBuffered = true;
        Font = Theme.Font(10);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
        Native.BlackTitleBar(this);

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 64,
            Padding = new Padding(22, 16, 22, 8),
        };
        var tabRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        foreach (var t in new[] { "\uD83D\uDCBE  Save backups", "\uD83E\uDDF9  Shader cache" })
        {
            var which = t;
            var b = Theme.FlatButton(t, 170, 38);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.Margin = new Padding(0, 0, 8, 0);
            b.Click += delegate
            {
                ShowTab(which.Contains("Save") ? 0 : 1);
            };
            tabs.Add(b);
            tabRow.Controls.Add(b);
        }
        header.Controls.Add(tabRow);
        BuildSaves();
        BuildShaders();
        Controls.Add(savesPage);
        Controls.Add(shaderPage);
        Controls.Add(header);
        ShowTab(0);
        Shown += delegate
        {
            LoadSaves();
        };
    }

    public static void Open(IWin32Window owner, List<Game> list)
    {
        if (open != null && !open.IsDisposed)
        {
            open.Activate();
            return;
        }
        open = new ToolsWindow(list);
        open.FormClosed += delegate
        {
            open = null;
        };
        open.Show(owner);
    }

    void ShowTab(int i)
    {
        savesPage.Visible = i == 0;
        shaderPage.Visible = i == 1;
        for (int k = 0; k < tabs.Count; k++)
            tabs[k].BackColor = k == i ? Theme.Accent : Theme.Panel;
        if (i == 1 && shaderList.Items.Count == 0)
            LoadShaders();
    }

    // ---------- a dark list with columns ----------
    static ListView DarkList()
    {
        var l = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Panel,
            ForeColor = Color.White,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            OwnerDraw = true,
            Font = Theme.Font(10),
        };
        l.DrawColumnHeader += (o, e) =>
        {
            using (var b = new SolidBrush(Theme.PanelHi))
                e.Graphics.FillRectangle(b, e.Bounds);
            using (var b = new SolidBrush(Theme.Dim))
                e.Graphics.DrawString(e.Header.Text, Theme.Font(9, FontStyle.Bold), b, e.Bounds.X + 6, e.Bounds.Y + 5);
        };
        l.DrawItem += (o, e) =>
        {
            e.DrawDefault = false;
        };
        l.DrawSubItem += (o, e) =>
        {
            bool sel = e.Item.Selected;
            using (var b = new SolidBrush(sel ? Theme.Accent : Theme.Panel))
                e.Graphics.FillRectangle(b, e.Bounds);
            int x = e.Bounds.X + 6;
            if (e.ColumnIndex == 0 && l.CheckBoxes)
            {
                var box = new Rectangle(x, e.Bounds.Y + (e.Bounds.Height - 14) / 2, 14, 14);
                using (var pen = new Pen(Color.White))
                    e.Graphics.DrawRectangle(pen, box);
                if (e.Item.Checked)
                    using (var b = new SolidBrush(Color.White))
                        e.Graphics.FillRectangle(b, box.X + 3, box.Y + 3, 9, 9);
                x += 22;
            }
            using (
                var fmt = new StringFormat
                {
                    Trimming = StringTrimming.EllipsisCharacter,
                    FormatFlags = StringFormatFlags.NoWrap,
                    LineAlignment = StringAlignment.Center,
                }
            )
            using (var b = new SolidBrush(e.ColumnIndex == 0 || sel ? Color.White : Color.FromArgb(190, 200, 215)))
                e.Graphics.DrawString(
                    e.SubItem.Text,
                    l.Font,
                    b,
                    new RectangleF(x, e.Bounds.Y, e.Bounds.Right - x - 4, e.Bounds.Height),
                    fmt
                );
        };
        l.MouseDown += (o, e) =>
        { // ticking in an owner-drawn list: a click on the box toggles it
            if (!l.CheckBoxes)
                return;
            var hit = l.HitTest(e.Location);
            if (hit.Item != null && e.X < hit.Item.Bounds.X + 30)
                hit.Item.Checked = !hit.Item.Checked;
        };
        // taller rows
        var images = new ImageList { ImageSize = new Size(1, 30) };
        l.SmallImageList = images;
        // the last column stretches to the edge, so no empty light header shows past it
        EventHandler fit = (o, e) =>
        {
            if (l.Columns.Count == 0)
                return;
            int used = 0;
            for (int i = 0; i < l.Columns.Count - 1; i++)
                used += l.Columns[i].Width;
            int w = l.ClientSize.Width - used - 2;
            if (w > 60 && l.Columns[l.Columns.Count - 1].Width != w)
                l.Columns[l.Columns.Count - 1].Width = w;
        };
        l.Resize += fit;
        l.HandleCreated += fit;
        return l;
    }

    static Button Action(string text, int width, bool main = false)
    {
        var b = Theme.FlatButton(text, width, 36);
        b.TextAlign = ContentAlignment.MiddleCenter;
        b.Padding = Padding.Empty;
        b.Margin = new Padding(0, 0, 8, 0);
        b.BackColor = main ? Theme.Accent : Theme.PanelHi;
        return b;
    }

    // ---------- save backups ----------
    void BuildSaves()
    {
        var top = new Panel { Dock = DockStyle.Top, Height = 92 };
        var row = new FlowLayoutPanel
        {
            Location = new Point(0, 4),
            Size = new Size(840, 26),
            WrapContents = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        row.Controls.Add(
            new Label
            {
                Text = "Backups go to",
                AutoSize = true,
                ForeColor = Theme.Dim,
                Margin = new Padding(0, 4, 6, 0),
            }
        );
        backupPath.Margin = new Padding(0, 4, 10, 0);
        var change = new LinkLabel
        {
            Text = "Change\u2026",
            AutoSize = true,
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
            Margin = new Padding(0, 4, 0, 0),
        };
        change.LinkClicked += delegate
        {
            using (
                var d = new FolderBrowserDialog
                {
                    Description = "Choose where Netbeast keeps save backups",
                    SelectedPath = Saves.BackupRoot,
                }
            )
            {
                if (d.ShowDialog(this) != DialogResult.OK)
                    return;
                Settings.BackupDir = d.SelectedPath;
                Settings.Save();
                ShowPath(change);
                RefreshBackupDates();
            }
        };
        row.Controls.Add(backupPath);
        row.Controls.Add(change);
        top.Controls.Add(row);
        ShowPath(change);
        var auto = new CheckBox
        {
            Text = "Back up a game's saves automatically after you finish playing it",
            Checked = Settings.AutoBackup,
            AutoSize = true,
            Location = new Point(0, 36),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
        };
        auto.CheckedChanged += delegate
        {
            Settings.AutoBackup = auto.Checked;
            Settings.Save();
        };
        top.Controls.Add(auto);
        top.Controls.Add(
            new Label
            {
                Text =
                    "Save locations come from the Ludusavi manifest, compiled from PCGamingWiki. Netbeast keeps the last "
                    + Saves.Keep
                    + " backups of each game.",
                AutoSize = true,
                ForeColor = Theme.Dim,
                Font = Theme.Font(8.5f),
                Location = new Point(0, 66),
            }
        );

        saveList.Columns.Add("Game", 330);
        saveList.Columns.Add("Save files", 110);
        saveList.Columns.Add("Size", 90);
        saveList.Columns.Add("Last backup", 170);
        saveList.SelectedIndexChanged += delegate
        {
            ShowSaveButtons();
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            Padding = new Padding(0, 10, 0, 0),
            WrapContents = false,
        };
        var all = Action("Back up all", 120, true);
        var one = Action("Back up selected", 150);
        var restore = Action("Restore\u2026", 110);
        var folder = Action("Open backups folder", 170);
        all.Click += delegate
        {
            RunBackups(saveFiles.Keys.ToList());
        };
        one.Click += delegate
        {
            RunBackups(Selected());
        };
        restore.Click += delegate
        {
            ChooseRestore(restore);
        };
        folder.Click += delegate
        {
            Program.Try(() =>
            {
                Directory.CreateDirectory(Saves.BackupRoot);
                Program.Open(Saves.BackupRoot);
            });
        };
        buttons.Controls.AddRange(new Control[] { all, one, restore, folder });
        saveButtons = new[] { one, restore };
        var gap = new Panel { Dock = DockStyle.Top, Height = 6 };
        savesPage.Controls.Add(saveList);
        savesPage.Controls.Add(gap);
        savesPage.Controls.Add(top);
        savesPage.Controls.Add(saveStatus);
        savesPage.Controls.Add(buttons);
        ShowSaveButtons();
    }

    Button[] saveButtons;

    void ShowSaveButtons()
    {
        if (saveButtons != null)
            foreach (var b in saveButtons)
                b.Enabled = saveList.SelectedItems.Count > 0 && busy == 0;
    }

    void ShowPath(LinkLabel change)
    {
        backupPath.Text = Saves.BackupRoot;
    }

    List<Game> Selected()
    {
        return saveList.SelectedItems.Cast<ListViewItem>().Select(i => (Game)i.Tag).ToList();
    }

    void LoadSaves()
    {
        saveStatus.Text = SaveManifest.Available
            ? "Looking for your games' saves\u2026"
            : "Downloading the list of save locations (about 18 MB, once a week)\u2026";
        Interlocked.Exchange(ref busy, 1);
        ShowSaveButtons();
        new Thread(() =>
        {
            var problem = SaveManifest.Update();
            var found = new List<KeyValuePair<Game, List<string>>>();
            int unknown = 0;
            if (problem == null)
                foreach (var g in games.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
                {
                    List<string> files = null;
                    Program.Try(() => files = Saves.FilesFor(g, SaveManifest.For(g)));
                    if (files != null && files.Count > 0)
                        found.Add(new KeyValuePair<Game, List<string>>(g, files));
                    else
                        unknown++;
                }
            Program.Try(
                () =>
                    BeginInvoke(
                        (System.Action)(
                            () =>
                            {
                                busy = 0;
                                saveFiles.Clear();
                                saveList.BeginUpdate();
                                saveList.Items.Clear();
                                foreach (var kv in found)
                                {
                                    saveFiles[kv.Key] = kv.Value;
                                    var item = new ListViewItem(
                                        new[] { kv.Key.Name, kv.Value.Count.ToString(), Storage.Size(Saves.Size(kv.Value)), "" }
                                    )
                                    {
                                        Tag = kv.Key,
                                    };
                                    saveList.Items.Add(item);
                                }
                                saveList.EndUpdate();
                                RefreshBackupDates();
                                saveStatus.Text =
                                    problem
                                    ?? (
                                        found.Count
                                        + " games with saves found"
                                        + (
                                            unknown > 0
                                                ? "   \u00B7   "
                                                    + unknown
                                                    + " others have no known save files on this PC (or keep them in the cloud only)"
                                                : ""
                                        )
                                    );
                                ShowSaveButtons();
                            }
                        )
                    )
            );
        })
        {
            IsBackground = true,
        }.Start();
    }

    void RefreshBackupDates()
    {
        foreach (ListViewItem item in saveList.Items)
        {
            var last = Saves.Backups((Game)item.Tag).FirstOrDefault();
            item.SubItems[3].Text = last == null ? "Never" : PlayHistory.Relative(File.GetLastWriteTime(last));
        }
        saveList.Invalidate();
    }

    void RunBackups(List<Game> list)
    {
        if (list.Count == 0 || Interlocked.Exchange(ref busy, 1) == 1)
            return;
        ShowSaveButtons();
        new Thread(() =>
        {
            int done = 0,
                files = 0;
            var failed = new List<string>();
            foreach (var g in list)
            {
                Program.Try(
                    () =>
                        BeginInvoke(
                            (System.Action)(
                                () => saveStatus.Text = "Backing up " + g.Name + "\u2026  (" + (done + 1) + " of " + list.Count + ")"
                            )
                        )
                );
                try
                {
                    int n;
                    if (Saves.Backup(g, out n) != null)
                        files += n;
                }
                catch (Exception x)
                {
                    failed.Add(g.Name + ": " + x.Message);
                }
                done++;
            }
            Program.Try(
                () =>
                    BeginInvoke(
                        (System.Action)(
                            () =>
                            {
                                busy = 0;
                                RefreshBackupDates();
                                ShowSaveButtons();
                                saveStatus.Text =
                                    "Backed up "
                                    + (done - failed.Count)
                                    + (done - failed.Count == 1 ? " game" : " games")
                                    + " ("
                                    + files
                                    + " files)"
                                    + (failed.Count > 0 ? "   \u00B7   " + failed.Count + " couldn't be backed up" : "");
                                if (failed.Count > 0)
                                    MessageBox.Show(
                                        this,
                                        string.Join("\n", failed.Take(10).ToArray()),
                                        "Some saves weren't backed up",
                                        MessageBoxButtons.OK,
                                        MessageBoxIcon.Warning
                                    );
                            }
                        )
                    )
            );
        })
        {
            IsBackground = true,
        }.Start();
    }

    void ChooseRestore(Control anchor)
    {
        var list = Selected();
        if (list.Count != 1)
        {
            MessageBox.Show(this, "Choose one game to restore.", "Restore saves", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var g = list[0];
        var backups = Saves.Backups(g);
        var menu = new ContextMenuStrip { Renderer = new DarkMenu() };
        if (backups.Count == 0)
            menu.Items.Add(new ToolStripMenuItem("No backups yet") { Enabled = false });
        foreach (var zip in backups)
        {
            var file = zip;
            var when = File.GetLastWriteTime(file);
            menu.Items.Add(
                when.ToString("f") + "  (" + PlayHistory.Relative(when) + ")",
                null,
                delegate
                {
                    Restore(g, file, when);
                }
            );
        }
        menu.Show(anchor, new Point(0, -menu.PreferredSize.Height));
    }

    void Restore(Game g, string zip, DateTime when)
    {
        if (PlayTracker.Current == g)
        {
            MessageBox.Show(
                this,
                "Close " + g.Name + " first, then restore its saves.",
                "Restore saves",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
            );
            return;
        }
        if (
            MessageBox.Show(
                this,
                "Put back "
                    + g.Name
                    + "'s saves from "
                    + when.ToString("f")
                    + "?\n\nYour current saves are backed up first, so you can undo this.",
                "Restore saves",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            ) != DialogResult.Yes
        )
            return;
        try
        {
            int n = Saves.Restore(g, zip);
            RefreshBackupDates();
            saveStatus.Text = "Restored " + n + " files for " + g.Name;
        }
        catch (Exception x)
        {
            MessageBox.Show(this, x.Message, "Couldn't restore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ---------- shader cache ----------
    void BuildShaders()
    {
        var top = new Panel { Dock = DockStyle.Top, Height = 70 };
        top.Controls.Add(
            new Label
            {
                Text =
                    "Games and graphics drivers save compiled shaders so games load faster. Clearing them can fix stutter or crashes after a driver update, and frees space. "
                    + "Close your games first; the next launch of each game may stutter briefly while shaders are rebuilt.",
                Dock = DockStyle.Fill,
                ForeColor = Theme.Dim,
                Padding = new Padding(0, 6, 0, 0),
            }
        );
        shaderList.CheckBoxes = true;
        shaderList.Columns.Add("Cache", 440);
        shaderList.Columns.Add("Size", 110);
        shaderList.Columns.Add("Files", 100);
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            Padding = new Padding(0, 10, 0, 0),
            WrapContents = false,
        };
        var clear = Action("Clear ticked", 130, true);
        var tickAll = Action("Tick all", 100);
        var rescan = Action("\u21BB  Refresh", 110);
        clear.Click += delegate
        {
            ClearTicked();
        };
        tickAll.Click += delegate
        {
            bool any = shaderList.Items.Cast<ListViewItem>().Any(i => !i.Checked);
            foreach (ListViewItem i in shaderList.Items)
                i.Checked = any;
            shaderList.Invalidate();
        };
        rescan.Click += delegate
        {
            LoadShaders();
        };
        buttons.Controls.AddRange(new Control[] { clear, tickAll, rescan });
        var gap = new Panel { Dock = DockStyle.Top, Height = 6 };
        shaderPage.Controls.Add(shaderList);
        shaderPage.Controls.Add(gap);
        shaderPage.Controls.Add(top);
        shaderPage.Controls.Add(shaderStatus);
        shaderPage.Controls.Add(buttons);
    }

    void LoadShaders()
    {
        LoadShaders(null);
    }

    void LoadShaders(string note)
    {
        shaderStatus.Text = "Measuring shader caches\u2026";
        new Thread(() =>
        {
            var list = ShaderCaches.Find(games);
            Program.Try(
                () =>
                    BeginInvoke(
                        (System.Action)(
                            () =>
                            {
                                shaderList.BeginUpdate();
                                shaderList.Items.Clear();
                                foreach (var c in list)
                                    shaderList.Items.Add(
                                        new ListViewItem(new[] { c.Name, Storage.Size(c.Bytes), c.Files.ToString() })
                                        {
                                            Tag = c,
                                            ToolTipText = c.Detail + "\n" + string.Join("\n", c.Folders.ToArray()),
                                        }
                                    );
                                shaderList.EndUpdate();
                                shaderList.ShowItemToolTips = true;
                                shaderStatus.Text =
                                    (note != null ? note + "   \u00B7   " : "")
                                    + (
                                        list.Count == 0
                                            ? "No shader caches found."
                                            : list.Count
                                                + " caches, "
                                                + Storage.Size(list.Sum(c => c.Bytes))
                                                + " in total. Tick the ones to clear."
                                    );
                            }
                        )
                    )
            );
        })
        {
            IsBackground = true,
        }.Start();
    }

    void ClearTicked()
    {
        var ticked = shaderList.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (ShaderCache)i.Tag).ToList();
        if (ticked.Count == 0)
        {
            shaderStatus.Text = "Tick the caches you want to clear first.";
            return;
        }
        if (
            PlayTracker.Current != null
            && MessageBox.Show(
                this,
                PlayTracker.Current.Name + " looks like it's still running. Clear anyway? Files in use are skipped.",
                "Clear shader cache",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning
            ) != DialogResult.Yes
        )
            return;
        shaderStatus.Text = "Clearing\u2026";
        new Thread(() =>
        {
            long freed = 0;
            int skipped = 0;
            foreach (var c in ticked)
            {
                int s;
                freed += ShaderCaches.Clear(c, out s);
                skipped += s;
            }
            Program.Try(
                () =>
                    BeginInvoke(
                        (System.Action)(
                            () =>
                            {
                                LoadShaders(
                                    "Freed "
                                        + Storage.Size(freed)
                                        + (skipped > 0 ? " (" + skipped + " files were in use and left alone)" : "")
                                );
                            }
                        )
                    )
            );
        })
        {
            IsBackground = true,
        }.Start();
    }
}
