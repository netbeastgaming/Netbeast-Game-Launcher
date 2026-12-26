// Netbeast - settings: the stores you sign in to, and game details
using System;
using System.Drawing;
using System.Windows.Forms;

partial class SettingsWindow
{
    Control IgdbSection()
    {
        var box = Section("\uD83D\uDCDA  IGDB game details", 268);
        var state = new Label
        {
            AutoSize = true,
            Location = new Point(16, 42),
            ForeColor = Color.White,
            Font = Theme.Font(10.5f, FontStyle.Bold),
        };
        var note = Note(
            "Adds descriptions, release dates, ratings and cover art from IGDB.com (right-click a game \u2192 Game info), plus covers for games that have none. "
                + "IGDB needs free Twitch developer keys: in the Twitch developer console, register an application (redirect URL http://localhost, category Application Integration), then paste its Client ID and a new Client Secret below.",
            16,
            66,
            450
        );
        note.Height = 96;
        var keysLink = new LinkLabel
        {
            Text = "Open the Twitch developer console",
            AutoSize = true,
            Location = new Point(16, 168),
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
        };
        keysLink.LinkClicked += delegate
        {
            Program.Try(() => Program.Open(Igdb.KeysPage));
        };
        var id = new TextBox
        {
            Location = new Point(16, 196),
            Width = 200,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        var key = new TextBox
        {
            Location = new Point(224, 196),
            Width = 130,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            UseSystemPasswordChar = true,
        };
        Theme.Placeholder(id, "Client ID");
        Theme.Placeholder(key, "Client Secret");
        var save = Theme.FlatButton("", 100, 30);
        save.TextAlign = ContentAlignment.MiddleCenter;
        save.Padding = Padding.Empty;
        save.Location = new Point(362, 194);
        var error = Note("", 16, 230, 450);
        error.Height = 30;
        error.ForeColor = Color.FromArgb(255, 140, 140);
        Action show = () =>
        {
            bool on = Igdb.Ready;
            state.Text = on ? "\u2714 Connected to IGDB" : "Not connected";
            id.Visible = key.Visible = !on;
            save.Text = on ? "Disconnect" : "Connect";
            save.BackColor = on ? Theme.PanelHi : Theme.Accent;
            save.Location = on ? new Point(16, 196) : new Point(362, 194);
        };
        show();
        save.Click += delegate
        {
            error.Text = "";
            if (Igdb.Ready)
            {
                Igdb.ClearKeys();
                show();
                return;
            }
            save.Enabled = false;
            state.Text = "Checking the keys with Twitch\u2026";
            string i = id.Text,
                k = key.Text;
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    var problem = Igdb.SetKeys(i, k);
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        save.Enabled = true;
                                        if (problem != null)
                                            error.Text = problem;
                                        else
                                        {
                                            key.Text = "";
                                            launchersChanged = true;
                                        } // rescan so covers get filled in
                                        show();
                                    }
                                )
                            )
                    );
                }
            );
        };
        box.Controls.AddRange(new Control[] { state, note, keysLink, id, key, save, error });
        return box;
    }

    // Linux: what runs the Windows games
    Control LinuxSection()
    {
        var all = LinuxRunner.All();
        var box = Section("\uD83D\uDC27  Windows games on Linux", all.Count == 0 ? 116 : 148);
        var note = Note(
            all.Count == 0
                ? LinuxRunner.Missing
                : "Epic\u2019s games, and GOG\u2019s that have no Linux version, are run with this. If a game doesn\u2019t start, try another one.",
            16,
            42,
            448
        );
        note.Height = 52;
        box.Controls.Add(note);
        if (all.Count == 0)
            return box;
        var pick = new ComboBox
        {
            Location = new Point(16, 100),
            Width = 300,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
        };
        pick.Items.Add("Best one here (" + all[0].Name + ")");
        foreach (var r in all)
            pick.Items.Add(r.Name);
        pick.SelectedIndex = all.FindIndex(r => r.Name == Settings.LinuxRunner) + 1;
        pick.SelectedIndexChanged += delegate
        {
            Settings.LinuxRunner = pick.SelectedIndex > 0 ? all[pick.SelectedIndex - 1].Name : "";
            Settings.Save();
        };
        box.Controls.Add(pick);
        return box;
    }

    Control EpicSection()
    {
        var box = Section("\uD83C\uDFAE  Epic Games", 196);
        var direct = Check("Start Epic games without the Epic Games Launcher", Settings.EpicDirect, 42);
        direct.CheckedChanged += delegate
        {
            Settings.EpicDirect = direct.Checked;
            Settings.Save();
        };
        box.Controls.Add(direct);
        if (Program.Linux)
            direct.Visible = false;
        var note = Note(
            Program.Linux
                ? "Sign in to see the Epic games you own, and install and play them without Heroic. Games with an anti-cheat that doesn\u2019t allow Linux, like Fortnite, can\u2019t be played."
                : "Games Epic allows offline start straight away. Games that need online sign-in also need you signed in below. If a game can't start this way, the Epic launcher is used. Fortnite always uses the Epic launcher.",
            38,
            68,
            440
        );
        note.Height = 50;
        if (Program.Linux)
            note.SetBounds(16, 44, 448, 66);
        box.Controls.Add(note);
        var who = new Label
        {
            AutoSize = true,
            Location = new Point(16, 140),
            ForeColor = Color.White,
            Font = Theme.Font(10, FontStyle.Bold),
        };
        var button = Theme.FlatButton("", 150, 34);
        button.TextAlign = ContentAlignment.MiddleCenter;
        button.Padding = Padding.Empty;
        button.Location = new Point(310, 132);
        Action show = () =>
        {
            bool signedIn = EpicAccount.SignedIn;
            who.Text = signedIn ? "Signed in as " + EpicAccount.DisplayName : "Not signed in to Epic";
            button.Text = signedIn ? "Sign out" : "Sign in to Epic\u2026";
            button.BackColor = signedIn ? Theme.PanelHi : Theme.Accent;
        };
        show();
        button.Click += delegate
        {
            if (EpicAccount.SignedIn)
                EpicAccount.SignOut();
            else
            {
                EpicSignIn.Open(this);
                StoreOwned.AskAgain();
            }
            show();
            launchersChanged = true;
        };
        box.Controls.Add(who);
        box.Controls.Add(button);
        return box;
    }

    // EA and Ubisoft: only for seeing the games you own there. Playing them works without this
    Control OwnedSection(string store, string name)
    {
        var box = Section("\u2601  " + name, 150);
        var note = Note(
            store == "Amazon"
                ? "Sign in to see the games you\u2019ve claimed with Prime Gaming, and install and play them without Amazon\u2019s launcher. You sign in on Amazon\u2019s own page."
                : "Sign in to see the "
                    + name
                    + " games you own but haven't installed. You sign in on "
                    + name
                    + "'s own page; Netbeast only gets the list of games.",
            16,
            42,
            450
        );
        note.Height = 40;
        box.Controls.Add(note);
        var who = new Label
        {
            AutoSize = true,
            Location = new Point(16, 102),
            ForeColor = Color.White,
            Font = Theme.Font(10, FontStyle.Bold),
        };
        var main = Theme.FlatButton("", 130, 34);
        main.TextAlign = ContentAlignment.MiddleCenter;
        main.Padding = Padding.Empty;
        main.Location = new Point(330, 94);
        var outB = Theme.FlatButton("Sign out", 90, 34);
        outB.TextAlign = ContentAlignment.MiddleCenter;
        outB.Padding = Padding.Empty;
        outB.BackColor = Theme.PanelHi;
        outB.Location = new Point(232, 94);
        Action show = () =>
        {
            bool on = StoreOwned.Has(store);
            int n = StoreOwned.Count(store);
            who.Text = on ? n + (n == 1 ? " game found" : " games found") : "Not signed in";
            main.Text = on ? "Refresh list" : "Sign in\u2026";
            main.BackColor = on ? Theme.PanelHi : Theme.Accent;
            outB.Visible = on;
        };
        show();
        main.Click += delegate
        {
            StoreSignInWindow.Open(this, store);
            show();
        };
        outB.Click += delegate
        {
            StoreSignInWindow.SignOut(store);
            show();
        };
        box.Controls.AddRange(new Control[] { who, main, outB });
        return box;
    }

    Control GogSection()
    {
        var box = Section("\uD83D\uDCBF  GOG", 184);
        var note = Note(
            Program.Linux
                ? "Sign in to see the GOG games you own, and install and play them right here. When GOG has a Linux version, you get that one."
                : "GOG games are DRM-free, so Netbeast starts the ones you've installed directly \u2014 no GOG Galaxy needed. Sign in to also see every game you own on GOG; the ones you haven't installed are marked and open on GOG to install.",
            16,
            42,
            450
        );
        note.Height = 64;
        box.Controls.Add(note);
        var who = new Label
        {
            AutoSize = true,
            Location = new Point(16, 128),
            ForeColor = Color.White,
            Font = Theme.Font(10, FontStyle.Bold),
        };
        var button = Theme.FlatButton("", 150, 34);
        button.TextAlign = ContentAlignment.MiddleCenter;
        button.Padding = Padding.Empty;
        button.Location = new Point(310, 120);
        Action show = () =>
        {
            bool signedIn = GogAccount.SignedIn;
            who.Text = signedIn
                ? (GogAccount.DisplayName != "" ? "Signed in as " + GogAccount.DisplayName : "Signed in to GOG")
                : "Not signed in to GOG";
            button.Text = signedIn ? "Sign out" : "Sign in to GOG\u2026";
            button.BackColor = signedIn ? Theme.PanelHi : Theme.Accent;
        };
        show();
        button.Click += delegate
        {
            if (GogAccount.SignedIn)
                GogAccount.SignOut();
            else
                GogSignIn.Open(this);
            show();
            launchersChanged = true;
        };
        box.Controls.Add(who);
        box.Controls.Add(button);
        return box;
    }
}
