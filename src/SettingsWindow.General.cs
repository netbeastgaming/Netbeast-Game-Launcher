// Netbeast - settings: Discord, cloud save and crash reports
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

partial class SettingsWindow
{
    Control DiscordSection()
    {
        var box = Section("\uD83C\uDFAE  Discord", 442);
        var about = Note(
            "Shows \u201CPlaying <game>\u201D on your Discord profile while you play. You don\u2019t need the Discord app: link your account once, on Discord\u2019s own page, with the same sign-in as Discord inside Netbeast. When the Discord app is open, Netbeast uses that instead. Turn it on or off in Settings \u2192 Plugins.",
            16,
            42,
            450
        );
        about.Height = 66;
        box.Controls.Add(about);
        var state = new Label
        {
            Location = new Point(16, 116),
            Size = new Size(286, 40),
            Font = Theme.Font(9.5f, FontStyle.Bold),
            UseMnemonic = false,
        };
        var link = Theme.FlatButton("", 150, 34);
        link.TextAlign = ContentAlignment.MiddleCenter;
        link.Padding = Padding.Empty;
        link.Location = new Point(310, 114);
        box.Controls.Add(state);
        box.Controls.Add(link);
        Action show = () =>
        {
            bool can = DiscordLink.Possible,
                on = DiscordLink.Linked,
                busy = DiscordLink.Linking;
            state.Text =
                DiscordLink.InBrowser ? "Approve it on Discord\u2019s page in your browser\u2026"
                : busy ? "Linking\u2026"
                : DiscordLink.Problem != "" ? DiscordLink.Problem
                : on ? (Settings.DiscordRpc ? "Linked to Discord" : "Linked, but turned off in Plugins")
                : can ? "Not linked to Discord"
                : "This copy of Netbeast needs the Discord app";
            state.ForeColor = !busy && DiscordLink.Problem != "" ? Theme.Gold : Color.White;
            link.Visible = can || on;
            link.Text =
                busy ? "Cancel"
                : on ? "Unlink"
                : "Link Discord\u2026";
            link.BackColor = busy || on ? Theme.PanelHi : Theme.Accent;
        };
        show();
        Action heard = () =>
            Program.Try(() =>
            {
                if (box.IsHandleCreated && !box.IsDisposed)
                    box.BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (!box.IsDisposed)
                                    show();
                            }
                        )
                    );
            });
        DiscordLink.Changed += heard;
        box.Disposed += delegate
        {
            DiscordLink.Changed -= heard;
        };
        link.Click += delegate
        {
            if (DiscordLink.Linking)
                DiscordLink.Cancel();
            else if (DiscordLink.Linked)
                DiscordLeave.Unlink(this);
            else
                DiscordLinkPage.Link(this);
            show();
        };

        var idle = Check("Show Netbeast when no game is running", Settings.DiscordIdle, 166);
        idle.CheckedChanged += delegate
        {
            Settings.DiscordIdle = idle.Checked;
            Settings.Save();
            Discord.Again();
        };
        box.Controls.Add(idle);

        var idLabel = new Label
        {
            Text = "Your own Discord app ID (optional \u2014 Netbeast has its own):",
            AutoSize = true,
            Location = new Point(16, 208),
            ForeColor = Theme.Dim,
            Font = Theme.Font(8.5f),
        };
        var id = new TextBox
        {
            Location = new Point(16, 230),
            Width = 252,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        if (Settings.DiscordAppId != "")
            id.Text = Settings.DiscordAppId;
        else
            Theme.Placeholder(id, "Leave empty to use Netbeast\u2019s");
        id.Leave += delegate
        {
            var was = Discord.AppId;
            Settings.DiscordAppId = System.Text.RegularExpressions.Regex.IsMatch(id.Text.Trim(), @"^\d{15,22}$") ? id.Text.Trim() : "";
            Settings.Save();
            if (was != Discord.AppId)
            {
                DiscordLink.Reset();
                Discord.Again();
            }
            show();
        };
        var portal = Theme.FlatButton("Open Developer Portal", 180, 30);
        portal.TextAlign = ContentAlignment.MiddleCenter;
        portal.Padding = Padding.Empty;
        portal.BackColor = Theme.PanelHi;
        portal.Location = new Point(280, 229);
        portal.Click += delegate
        {
            Program.Try(() => Program.Open("https://discord.com/developers/applications"));
        };
        box.Controls.AddRange(new Control[] { idLabel, id, portal });

        var announce = Check("\u201CNow playing\u201D to a channel", Settings.DiscordAnnounce, 284);
        announce.CheckedChanged += delegate
        {
            Settings.DiscordAnnounce = announce.Checked;
            Settings.Save();
        };
        box.Controls.Add(announce);
        box.Controls.Add(
            Note(
                "Posts \u201C\uD83C\uDFAE Now playing: <game>\u201D to a Discord channel when you start a game (and when you finish), using a channel webhook.",
                38,
                310,
                430
            )
        );
        var hookLabel = new Label
        {
            Text = "Channel webhook URL:",
            AutoSize = true,
            Location = new Point(38, 364),
            ForeColor = Theme.Dim,
            Font = Theme.Font(8.5f),
        };
        var hook = new TextBox
        {
            Location = new Point(38, 386),
            Width = 420,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        if (Settings.DiscordAnnounceWebhook != "")
            hook.Text = Settings.DiscordAnnounceWebhook;
        else
            Theme.Placeholder(hook, "https://discord.com/api/webhooks/\u2026");
        hook.Leave += delegate
        {
            Settings.DiscordAnnounceWebhook = hook.Text.Trim();
            Settings.Save();
        };
        box.Controls.AddRange(new Control[] { hookLabel, hook });
        return box;
    }

    Control CloudSection()
    {
        var box = Section("\u2601  Backup & cloud save", 330);
        Func<string, int, Label> head = (text, y) =>
            new Label
            {
                Text = text,
                AutoSize = true,
                Location = new Point(16, y),
                ForeColor = Color.White,
                Font = Theme.Font(10, FontStyle.Bold),
            };
        box.Controls.Add(head("Cloud save", 42));
        var about = Note(
            "Keeps your settings, collections, ratings, notes and playtime the same on all your PCs, through a folder you already sync (OneDrive, Dropbox, Google Drive\u2026). Sign-ins, game folders, launch options and this PC\u2019s microphone and display settings are never copied.",
            16,
            64,
            450
        );
        about.Height = 66;
        box.Controls.Add(about);
        var state = new Label
        {
            Location = new Point(16, 132),
            Size = new Size(450, 52),
            Font = Theme.Font(9.5f),
            UseMnemonic = false,
            AutoEllipsis = true,
        };
        box.Controls.Add(state);
        var first = Theme.FlatButton("", 212, 34);
        first.TextAlign = ContentAlignment.MiddleCenter;
        first.Padding = Padding.Empty;
        first.Location = new Point(16, 186);
        var second = Theme.FlatButton("", 160, 34);
        second.TextAlign = ContentAlignment.MiddleCenter;
        second.Padding = Padding.Empty;
        second.BackColor = Theme.PanelHi;
        second.Location = new Point(236, 186);
        box.Controls.Add(first);
        box.Controls.Add(second);
        var drives = drivesFound ?? new List<string[]>(); // looked up in the background: a drive that's asleep can take seconds to answer
        Action show = delegate
        {
            first.BackColor = Theme.Accent;
            first.Visible = CloudSave.On || drives.Count > 0;
            second.Left = first.Visible ? 236 : 16;
            if (CloudSave.On)
            {
                bool bad = CloudSave.Note != "";
                state.ForeColor = bad ? Color.FromArgb(255, 180, 90) : Color.FromArgb(120, 220, 140);
                state.Text =
                    (
                        bad
                            ? "\u26A0 " + CloudSave.Note.TrimEnd('.') + "."
                            : "\u2714 On"
                                + (CloudSave.LastSaved > DateTime.MinValue ? ", last saved " + CloudSave.LastSaved.ToString("HH:mm") : "")
                    )
                    + "\n"
                    + CloudSave.Folder;
                first.Text = "Sync now";
                second.Text = "Turn off";
            }
            else
            {
                state.ForeColor = Theme.Dim;
                state.Text = "Off. Pick the same folder on each PC.";
                if (drives.Count > 0)
                    first.Text = "Use my " + drives[0][0];
                second.Text = "Choose a folder\u2026";
            }
        };
        Action<string> connect = dir =>
        {
            try
            {
                Settings.Save();
                string how = "";
                if (CloudSave.Existing(dir) > 0)
                {
                    var a = MessageBox.Show(
                        this,
                        "There\u2019s already a Netbeast cloud save in this folder.\n\nYes: use the settings from the cloud save on this PC.\nNo: keep this PC\u2019s settings, and use them on your other PCs.\n\nEither way, collections, notes and playtime from both are kept. Netbeast restarts to finish.",
                        "Cloud save",
                        MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Question
                    );
                    if (a == DialogResult.Cancel)
                        return;
                    how = a == DialogResult.Yes ? "cloud" : "pc";
                }
                CloudSave.Connect(dir, how);
                if (how != "")
                {
                    Settings.Frozen = true;
                    Program.Restart();
                    return;
                }
                show();
            }
            catch (Exception x)
            {
                MessageBox.Show(
                    this,
                    "Netbeast couldn\u2019t save to that folder: " + x.Message,
                    "Cloud save",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
            }
        };
        first.Click += delegate
        {
            if (!CloudSave.On)
            {
                connect(drives[0][1]);
                return;
            }
            first.Enabled = false;
            state.ForeColor = Theme.Dim;
            state.Text = "Syncing\u2026";
            Settings.Save();
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    bool news = false;
                    Program.Try(() =>
                    {
                        CloudSave.Push();
                        news = CloudSave.NewsWaiting();
                    });
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        first.Enabled = true;
                                        show();
                                        if (
                                            news
                                            && MessageBox.Show(
                                                this,
                                                "There are newer changes from another PC. Restart Netbeast now to bring them in?",
                                                "Cloud save",
                                                MessageBoxButtons.YesNo,
                                                MessageBoxIcon.Question
                                            ) == DialogResult.Yes
                                        )
                                            Program.Restart();
                                    }
                                )
                            )
                    );
                }
            );
        };
        second.Click += delegate
        {
            if (CloudSave.On)
            {
                if (
                    MessageBox.Show(
                        this,
                        "Turn off cloud save on this PC?\n\nYour settings stay here, and the files in the cloud folder stay for your other PCs.",
                        "Cloud save",
                        MessageBoxButtons.OKCancel,
                        MessageBoxIcon.Question
                    ) != DialogResult.OK
                )
                    return;
                CloudSave.Disconnect();
                show();
                return;
            }
            using (var d = new FolderBrowserDialog { Description = "Pick a folder that syncs to all your PCs", ShowNewFolderButton = true })
            {
                if (drives.Count > 0)
                    d.SelectedPath = drives[0][1];
                if (d.ShowDialog(this) == DialogResult.OK)
                    connect(d.SelectedPath);
            }
        };
        box.Controls.Add(head("Backup file", 232));
        box.Controls.Add(
            Note(
                "Everything in your library data and settings, in one file to keep or move to another PC. Games, saves and sign-ins aren\u2019t in it.",
                16,
                252,
                450
            )
        );
        var save = Theme.FlatButton("Back up to a file\u2026", 170, 32);
        save.TextAlign = ContentAlignment.MiddleCenter;
        save.Padding = Padding.Empty;
        save.BackColor = Theme.PanelHi;
        save.Location = new Point(16, 288);
        save.Click += delegate
        {
            BackupData.Save(this);
        };
        var restore = Theme.FlatButton("Restore from a file\u2026", 170, 32);
        restore.TextAlign = ContentAlignment.MiddleCenter;
        restore.Padding = Padding.Empty;
        restore.BackColor = Theme.PanelHi;
        restore.Location = new Point(194, 288);
        restore.Click += delegate
        {
            BackupData.Restore(this);
        };
        box.Controls.Add(save);
        box.Controls.Add(restore);
        if (!Program.Linux)
        {
            box.Height += 126;
            box.Controls.Add(head("Game saves", 340));
            var games = Check("Sync game saves with Epic and GOG", Settings.StoreSaves, 362);
            games.CheckedChanged += delegate
            {
                Settings.StoreSaves = games.Checked;
                Settings.Save();
            };
            box.Controls.Add(games);
            var what = Note(
                "For games Netbeast starts without their launcher, when you\u2019re signed in to the store. The save is fetched before the game starts and sent when you close it. This PC\u2019s save is copied to your save backups before it\u2019s replaced, and you\u2019re asked if both changed.",
                38,
                388,
                432
            );
            what.Height = 66;
            box.Controls.Add(what);
        }
        show();
        Later(
            () => CloudSave.Drives(),
            found =>
            {
                drivesFound = drives = found;
                if (first.Enabled)
                    show();
            }
        );
        return box;
    }

    Control CrashSection()
    {
        var box = Section("\uD83D\uDC1E  Crash reports", 212);
        var on = Check("Send a crash report to the developer if Netbeast crashes", Settings.SendCrashReports, 42);
        on.CheckedChanged += delegate
        {
            Settings.SendCrashReports = on.Checked;
            Settings.Save();
        };
        box.Controls.Add(on);
        var crashNote = Note(
            "If Netbeast ever crashes it saves the details to crash.log and \u2014 with this on \u2014 sends them to the developer so it can be fixed. You're always shown what happened, and reports leave out your Windows user name.",
            38,
            68,
            452
        );
        crashNote.Height = 50;
        box.Controls.Add(crashNote);
        var webLabel = new Label
        {
            Text = "Send to (Discord webhook URL) \u2014 optional, for your own builds:",
            AutoSize = true,
            Location = new Point(16, 132),
            ForeColor = Theme.Dim,
            Font = Theme.Font(8.5f),
        };
        var web = new TextBox
        {
            Location = new Point(16, 154),
            Width = 312,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        if (Settings.CrashWebhook != "")
            web.Text = Settings.CrashWebhook;
        else
            Theme.Placeholder(web, "https://discord.com/api/webhooks/\u2026");
        web.Leave += delegate
        {
            Settings.CrashWebhook = web.Text.Trim();
            Settings.Save();
        };
        var view = Theme.FlatButton("View crash log", 132, 30);
        view.TextAlign = ContentAlignment.MiddleCenter;
        view.Padding = Padding.Empty;
        view.BackColor = Theme.PanelHi;
        view.Location = new Point(336, 153);
        view.Click += delegate
        {
            Program.Try(() =>
            {
                if (System.IO.File.Exists(CrashReport.LogPath))
                    Program.Open(CrashReport.LogPath);
                else
                    MessageBox.Show(
                        "No crashes have been logged \u2014 nice.",
                        "Crash log",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
            });
        };
        box.Controls.AddRange(new Control[] { webLabel, web, view });
        return box;
    }
}
