// Netbeast - your Steam friends: who's online and what they're playing, through Steam's own Web API
// (it needs a free Steam Web API key, made on Steam's website, and your Steam profile's friends list set to public)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

class SteamFriend
{
    public string Id,
        Name,
        AvatarUrl,
        Game;
    public int State; // 0 offline, 1 online, 2 busy, 3 away, 4 snooze, 5 looking to trade, 6 looking to play
    public long LastOff; // when they were last online (Unix time), when Steam says
    public bool NoStatus; // whether they're online isn't known
    public Image Avatar;
    public bool InGame
    {
        get { return !string.IsNullOrEmpty(Game); }
    }
    public bool Online
    {
        get { return State > 0 || InGame; }
    }
    public int Order
    {
        get
        {
            return InGame ? 0
                : State == 1 || State >= 5 ? 1
                : State > 0 ? 2
                : 3;
        }
    }
    public string Status
    {
        get
        {
            if (InGame)
                return "Playing " + Game;
            switch (State)
            {
                case 1:
                    return "Online";
                case 2:
                    return "Busy";
                case 3:
                    return "Away";
                case 4:
                    return "Snooze";
                case 5:
                    return "Looking to trade";
                case 6:
                    return "Looking to play";
                default:
                    return NoStatus ? ""
                        : LastOff > 0 ? "Last online " + SteamFriends.Ago(LastOff)
                        : "Offline";
            }
        }
    }
}

static class SteamFriends
{
    public const string KeyPage = "https://steamcommunity.com/dev/apikey";
    public static string ApiBase = "https://api.steampowered.com"; // swappable for tests
    static readonly string keyFile = Path.Combine(Program.DataDir, "steam-key.dat");
    static readonly object gate = new object();
    static string key;
    static bool loaded;

    // ---------- the key (kept encrypted for your Windows account) ----------
    static void Load()
    {
        if (loaded)
            return;
        loaded = true;
        try
        {
            if (File.Exists(keyFile))
                key = Encoding.UTF8.GetString(Protect(File.ReadAllBytes(keyFile), false)).Trim();
        }
        catch
        {
            key = null;
        }
    }

    static byte[] Protect(byte[] data, bool protect)
    {
        return protect ? Secret.Protect(data) : Secret.Unprotect(data);
    }

    public static bool Ready
    {
        get
        {
            lock (gate)
            {
                Load();
                return !string.IsNullOrEmpty(key);
            }
        }
    }

    // Your own games as Steam knows them: names, hours, when last played
    public static string OwnedJson()
    {
        string k;
        lock (gate)
        {
            Load();
            k = key;
        }
        var me = MySteamId();
        if (string.IsNullOrEmpty(k) || me == null)
            throw new InvalidOperationException();
        return Web.Get(
            ApiBase + "/IPlayerService/GetOwnedGames/v1/?key=" + k + "&steamid=" + me + "&include_appinfo=1&include_played_free_games=1"
        );
    }

    public static void ClearKey()
    {
        lock (gate)
        {
            key = null;
            loaded = true;
            Program.Try(() => File.Delete(keyFile));
        }
        SteamOwned.Forget();
        KeyNews();
    }

    public static event Action KeyChanged; // Steam was connected or disconnected

    static void KeyNews()
    {
        var c = KeyChanged;
        if (c != null)
            Program.Try(() => c());
    }

    // Checks the key with Steam and keeps it; returns a problem to show, or null when it works
    public static string SetKey(string k)
    {
        k = (k ?? "").Trim();
        if (!Regex.IsMatch(k, "^[0-9A-Fa-f]{32}$"))
            return "A Steam Web API key is 32 letters and numbers (0-9, A-F). Copy it from Steam's key page.";
        var me = MySteamId();
        if (me == null)
            return "Netbeast couldn't find your Steam account on this PC. Sign in to Steam once, then try again.";
        try
        {
            Web.Get(ApiBase + "/ISteamUser/GetPlayerSummaries/v2/?key=" + k + "&steamids=" + me);
        }
        catch (WebException x)
        {
            var code = x.Response is HttpWebResponse ? (int)((HttpWebResponse)x.Response).StatusCode : 0;
            return code == 401 || code == 403
                ? "Steam didn't accept that key. Check you copied all of it."
                : "Couldn't reach Steam: " + x.Message;
        }
        lock (gate)
        {
            key = k;
            loaded = true;
            Directory.CreateDirectory(Program.DataDir);
            File.WriteAllBytes(keyFile, Protect(Encoding.UTF8.GetBytes(k), true));
        }
        SteamOwned.AskAgain();
        KeyNews();
        return null;
    }

    // ---------- your Steam account: the one most recently signed in to Steam on this PC ----------
    public static string SteamRoot()
    {
        if (Library.SteamRoot != null)
            return Library.SteamRoot;
        if (Program.Linux)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            return new[] { ".local/share/Steam", ".steam/steam", ".steam/root" }
                .Select(p => Path.Combine(home, p))
                .FirstOrDefault(Directory.Exists);
        }
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
            {
                var p = k == null ? null : k.GetValue("SteamPath") as string;
                return p == null ? null : p.Replace('/', '\\');
            }
        }
        catch
        {
            return null;
        }
    }

    public static string MySteamId()
    {
        try
        {
            var root = SteamRoot();
            if (root == null)
                return null;
            var file = Path.Combine(root, "config", "loginusers.vdf");
            return File.Exists(file) ? FromLoginUsers(File.ReadAllText(file)) : null;
        }
        catch
        {
            return null;
        }
    }

    internal static string FromLoginUsers(string vdf)
    {
        string first = null;
        foreach (Match m in Regex.Matches(vdf, "\"(7656\\d{13})\"\\s*\\{([^}]*)\\}"))
        {
            if (first == null)
                first = m.Groups[1].Value;
            if (Regex.IsMatch(m.Groups[2].Value, "\"(MostRecent|mostrecent)\"\\s*\"1\""))
                return m.Groups[1].Value;
        }
        return first;
    }

    // ---------- the friends list ----------
    // Everyone on your friends list with their status; a problem message instead when Steam says no
    public static List<SteamFriend> Fetch(out string problem)
    {
        problem = null;
        string k;
        lock (gate)
        {
            Load();
            k = key;
        }
        var me = MySteamId();
        if (string.IsNullOrEmpty(k))
        {
            problem = "Add your Steam Web API key first.";
            return null;
        }
        if (me == null)
        {
            problem = "Netbeast couldn't find your Steam account on this PC. Sign in to Steam once.";
            return null;
        }
        string list;
        try
        {
            list = Web.Get(ApiBase + "/ISteamUser/GetFriendList/v1/?key=" + k + "&steamid=" + me + "&relationship=friend");
        }
        catch (WebException x)
        {
            var code = x.Response is HttpWebResponse ? (int)((HttpWebResponse)x.Response).StatusCode : 0;
            problem =
                code == 401
                    ? "Steam won't share your friends list. In Steam, open your profile \u2192 Edit Profile \u2192 Privacy Settings, and set \u201CFriends List\u201D to Public."
                : code == 403 ? "Steam didn't accept your Web API key. Remove it and add it again."
                : "Couldn't reach Steam: " + x.Message;
            return null;
        }
        var ids = Regex.Matches(list, "\"steamid\"\\s*:\\s*\"(\\d+)\"").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
        var friends = new List<SteamFriend>();
        for (int i = 0; i < ids.Count; i += 100)
        { // Steam answers up to 100 people at a time
            var json = Web.Get(
                ApiBase + "/ISteamUser/GetPlayerSummaries/v2/?key=" + k + "&steamids=" + string.Join(",", ids.Skip(i).Take(100))
            );
            friends.AddRange(ParsePlayers(json));
        }
        return friends.OrderBy(f => f.Order).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    internal static List<SteamFriend> ParsePlayers(string json)
    {
        var found = new List<SteamFriend>();
        foreach (Match m in Regex.Matches(json, "\\{[^{}]*\"steamid\"[^{}]*\\}"))
        {
            var o = m.Value;
            int state;
            long off;
            int.TryParse(Json.Number(o, "personastate"), out state);
            long.TryParse(Json.Number(o, "lastlogoff"), out off);
            found.Add(
                new SteamFriend
                {
                    Id = Json.Text(o, "steamid"),
                    Name = Json.Text(o, "personaname"),
                    AvatarUrl = Json.Text(o, "avatarmedium"),
                    Game = Json.Text(o, "gameextrainfo"),
                    State = state,
                    LastOff = off,
                }
            );
        }
        return found;
    }

    // Who to add: a Steam profile link, a 17-digit SteamID, a friend code (the number Steam shows under "Add a friend"),
    // or a custom profile name. Returns the SteamID, or null with a problem to show
    public static string ResolvePerson(string text, out string problem)
    {
        problem = null;
        var t = (text ?? "").Trim().TrimEnd('/');
        var m = Regex.Match(t, "(7656\\d{13})");
        if (m.Success)
            return m.Groups[1].Value;
        m = Regex.Match(t, "^(?:https?://)?(?:s\\.team/p/|steamcommunity\\.com/user/)([a-z-]+)$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            problem = "Quick-invite links can't be read here: open that link in your browser to add them.";
            return null;
        }
        long code;
        if (long.TryParse(t, out code) && code > 0 && code < 4294967296L)
            return (76561197960265728L + code).ToString();
        m = Regex.Match(t, "steamcommunity\\.com/id/([^/?#]+)", RegexOptions.IgnoreCase);
        var vanity =
            m.Success ? m.Groups[1].Value
            : Regex.IsMatch(t, "^[A-Za-z0-9_-]{2,32}$") ? t
            : null;
        if (vanity == null)
        {
            problem = "Paste their Steam profile link, friend code or SteamID.";
            return null;
        }
        string k;
        lock (gate)
        {
            Load();
            k = key;
        }
        if (string.IsNullOrEmpty(k))
        {
            problem = "Add your Steam Web API key first.";
            return null;
        }
        try
        {
            var json = Web.Get(ApiBase + "/ISteamUser/ResolveVanityURL/v1/?key=" + k + "&vanityurl=" + Uri.EscapeDataString(vanity));
            var id = Json.Text(json, "steamid");
            if (id != "")
                return id;
            problem = "Steam doesn't know a profile called \u201C" + vanity + "\u201D. Try their profile link or friend code.";
        }
        catch (Exception x)
        {
            problem = "Couldn't reach Steam: " + x.Message;
        }
        return null;
    }

    internal static string Ago(long unix)
    {
        var span = DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix);
        if (span.TotalMinutes < 60)
            return Math.Max(1, (int)span.TotalMinutes) + " min ago";
        if (span.TotalHours < 24)
            return (int)span.TotalHours + " hr ago";
        if (span.TotalDays < 60)
            return (int)span.TotalDays + (span.TotalDays < 2 ? " day ago" : " days ago");
        return "a while ago";
    }

    // avatars, downloaded once per run
    static readonly Dictionary<string, Image> avatars = new Dictionary<string, Image>();

    public static Image Avatar(string url)
    {
        if (string.IsNullOrEmpty(url))
            return null;
        lock (avatars)
        {
            Image i;
            if (avatars.TryGetValue(url, out i))
                return i;
        }
        Image img = null;
        try
        {
            using (var ms = new MemoryStream(Web.Bytes(url)))
            using (var raw = Image.FromStream(ms))
                img = new Bitmap(raw, 40, 40);
        }
        catch { }
        lock (avatars)
            avatars[url] = img;
        return img;
    }
}

// ---------- the Steam friends window ----------
// docked on the right of the main window (the 👥 Steam friends button in the left menu shows and hides it)
class FriendsPanel : Panel
{
    readonly Panel list = new Panel
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        BackColor = Theme.Panel,
    };
    readonly Label header = new Label
    {
        Dock = DockStyle.Top,
        Height = 26,
        ForeColor = Theme.Dim,
        Font = Theme.Font(9f),
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(6, 0, 0, 0),
    };
    readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer { Interval = 60000 };
    readonly HoverTips tips = new HoverTips();
    List<SteamFriend> friends = new List<SteamFriend>();
    int round;
    bool started;

    // Friends from more than Steam, in the one place: a tab for each. Steam's list is Netbeast's own; Xbox's and GOG's are
    // their own pages
    static readonly Dictionary<string, FriendsPage> pages = new Dictionary<string, FriendsPage>
    {
        { "Xbox", XboxFriends.Tab },
        { "GOG", GogFriends.Tab },
    };
    public static FriendsPanel Now;
    readonly Panel tabs = new Panel
    {
        Dock = DockStyle.Top,
        Height = 38,
        Padding = new Padding(0, 0, 0, 8),
    };
    readonly Dictionary<string, Button> tabOf = new Dictionary<string, Button>();
    Control[] steam; // what the Steam tab shows
    public string Tab = Settings.FriendsTab; // where you left it

    public void Pick(string which)
    {
        if (!tabOf.ContainsKey(which) || !tabOf[which].Visible)
            which = "Steam";
        Tab = which;
        foreach (var t in tabOf)
            t.Value.BackColor = t.Key == which ? Theme.Accent : Theme.PanelHi;
        foreach (var c in steam)
            c.Visible = which == "Steam";
        if (chat != null && !chat.IsDisposed)
        {
            chat.Visible = which == "Steam" && chat.Controls.Count > 0; // an open chat belongs to the Steam tab
            if (chat.Visible)
                chat.BringToFront();
        }
        foreach (var p in pages)
            if (p.Key == which)
                p.Value.Open(this);
            else
                p.Value.Aside(); // kept, so coming back to it is at once; it's closed when the panel is
    }

    // Where a Steam chat goes: in place of the list, on the Steam tab, until it's closed. Null: the panel isn't showing
    Panel chat;
    const int Usual = 380;

    // Steam won't make its chat window narrower than this (400, as measured; more if Steam ever says so): while a chat is open the
    // panel is wide enough for it, so the chat doesn't reach out over the games
    public static int ChatNeeds = 400;

    internal static int WidthFor(int chatNeeds, int edges)
    {
        return Math.Max(Usual, Math.Min(chatNeeds, 700) + edges);
    }

    // (window thread) Room for the chat, or back to the usual width once it's closed
    public void FitChat()
    {
        bool open = chat != null && !chat.IsDisposed && chat.Controls.Count > 0;
        int w = open ? WidthFor(ChatNeeds, Padding.Horizontal) : Usual;
        if (Width != w)
            Width = w;
    }

    public static Control ChatPlace()
    {
        var p = Now;
        if (p == null || p.IsDisposed || !p.Visible || p.FindForm() == null)
            return null;
        if (p.chat == null || p.chat.IsDisposed)
        {
            var c = p.chat = new Panel { BackColor = Color.FromArgb(27, 28, 32), Visible = false };
            p.Host(c);
            c.ControlRemoved += delegate
            {
                if (c.Controls.Count == 0)
                    c.Visible = false; // closed: the list is back
                p.FitChat();
            };
            c.ControlAdded += delegate
            {
                p.FitChat();
            };
        }
        if (p.Tab != "Steam")
            p.Pick("Steam");
        p.chat.Visible = true;
        p.chat.BringToFront();
        return p.chat;
    }

    // A page in place of the list
    public void Host(Control page)
    {
        page.Dock = DockStyle.Fill;
        Controls.Add(page);
        page.BringToFront();
    }

    void Tabs(Action hide)
    {
        var close = new LinkLabel
        {
            Text = "Hide",
            AutoSize = true,
            Dock = DockStyle.Right,
            Padding = new Padding(0, 7, 4, 0),
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
            Font = Theme.Font(9),
        };
        close.LinkClicked += delegate
        {
            hide();
        };
        tabs.Controls.Add(close);
        foreach (var name in new[] { "GOG", "Xbox", "Steam" }) // docked from the left, so the last one added is first
        {
            var n = name;
            var b = Theme.FlatButton(n, 82, 30);
            b.Dock = DockStyle.Left;
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.Font = Theme.Font(9.5f, FontStyle.Bold);
            b.BackColor = n == "Steam" ? Theme.Accent : Theme.PanelHi;
            b.UseMnemonic = false;
            b.Click += delegate
            {
                Sfx.Select();
                Pick(n);
                // the tab you chose is the one it opens on next time (not one Netbeast went to by itself)
                if (Settings.FriendsTab != Tab)
                {
                    Settings.FriendsTab = Tab;
                    Settings.Save();
                }
            };
            tabOf[n] = b;
            tabs.Controls.Add(b);
            tabs.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 6 });
        }
        Controls.Add(tabs);
        tabs.SendToBack(); // docked before the rest: at the very top
    }

    // Which tabs there are goes by the parts that are turned on (Settings, Plugins)
    void ShowTabs()
    {
        tabOf["Xbox"].Visible = !Program.Linux && Parts.Shown("xboxmic");
        tabOf["GOG"].Visible = !Program.Linux && (GogAccount.SignedIn || Library.HasGogGames());
        bool any = tabOf["Xbox"].Visible || tabOf["GOG"].Visible;
        if (tabs.Visible != any)
            tabs.Visible = any;
        if (!tabOf[Tab].Visible)
            Pick("Steam");
    }

    public FriendsPanel(Action hide)
    {
        Now = this;
        Disposed += delegate
        {
            if (Now == this)
                Now = null;
        };
        Dock = DockStyle.Right;
        Width = Usual;
        BackColor = Theme.Panel;
        Padding = new Padding(8, 10, 8, 6);
        var head = new Panel { Dock = DockStyle.Top, Height = 30 };
        var title = new Label
        {
            Text = "\uD83D\uDC65  Steam friends",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.White,
            Font = Theme.Font(10.5f, FontStyle.Bold),
            Padding = new Padding(4, 0, 0, 0),
        };
        head.Controls.Add(title);
        var bar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 40,
            Padding = new Padding(4, 6, 4, 4),
        };
        var reload = Theme.FlatButton("\u21BB  Refresh", 96, 28);
        reload.TextAlign = ContentAlignment.MiddleCenter;
        reload.Padding = Padding.Empty;
        reload.Dock = DockStyle.Left;
        var removeKey = new LinkLabel
        {
            Text = "Remove key",
            AutoSize = true,
            Dock = DockStyle.Right,
            Padding = new Padding(0, 6, 0, 0),
            LinkColor = Theme.Dim,
            ActiveLinkColor = Color.White,
            Font = Theme.Font(8.5f),
        };
        var add = Theme.FlatButton("+ Add", 70, 28);
        add.TextAlign = ContentAlignment.MiddleCenter;
        add.Padding = Padding.Empty;
        add.Dock = DockStyle.Left;
        add.BackColor = Theme.Accent;
        var gap = new Panel { Dock = DockStyle.Left, Width = 6 };
        bar.Controls.Add(gap);
        bar.Controls.Add(add);
        bar.Controls.Add(reload);
        bar.Controls.Add(removeKey);
        reload.SendToBack(); // left to right: Refresh, + Add
        add.Click += delegate
        {
            AddFriend();
        };
        tips.SetToolTip(removeKey, "Remove your Steam Web API key from Netbeast");
        tips.SetToolTip(add, "Add a Steam friend");
        Controls.Add(list);
        Controls.Add(header);
        Controls.Add(head);
        Controls.Add(bar);
        steam = new Control[] { list, header, head, bar };
        Tabs(hide);
        ShowTabs();
        reload.Click += delegate
        {
            Reload();
        };
        removeKey.LinkClicked += delegate
        {
            SteamFriends.ClearKey();
            refresh.Stop();
            ShowSetup(null);
        };
        refresh.Tick += delegate
        {
            var f = FindForm();
            if (Visible && f != null && f.Visible && f.WindowState != FormWindowState.Minimized)
                Reload();
        };
        Disposed += delegate
        {
            refresh.Dispose();
        };
        // loads when first shown, and again whenever it's shown after being hidden
        VisibleChanged += delegate
        {
            if (!Visible)
            {
                refresh.Stop();
                foreach (var p in pages.Values)
                    p.Close(); // nothing runs while the panel is out of sight
                return;
            }
            ShowTabs();
            if (Tab != "Steam")
                Pick(Tab);
            if (SteamFriends.Ready)
            {
                Reload();
                refresh.Start();
            }
            else if (!started)
                ShowSetup(null);
            started = true;
        };
        Action air = () =>
        {
            if (!IsDisposed && friends.Count > 0)
                ShowFriends(friends);
        };
        OnAir.Changed += air;
        Disposed += delegate
        {
            OnAir.Changed -= air;
        };
        Sfx.Hook(this);
    }

    // Adding a friend is done by Steam itself: Netbeast finds the person's account, then Steam asks you to send the invite
    void AddFriend()
    {
        var who = SettingsWindow.PromptFor(
            FindForm(),
            "Add a Steam friend",
            "Paste their Steam profile link, their friend code (the number Steam shows under \u201CAdd a Friend\u201D) or their SteamID. Steam then asks you to send the invite.\n\nLeave it empty and press OK to search for people by name on Steam instead.",
            ""
        );
        if (who == null)
            return;
        if (who.Trim() == "")
        {
            Program.Try(() => Program.Open("https://steamcommunity.com/my/friends/add"));
            return;
        }
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                string problem;
                var id = SteamFriends.ResolvePerson(who, out problem);
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (id == null)
                                    {
                                        MessageBox.Show(
                                            FindForm(),
                                            problem,
                                            "Add a Steam friend",
                                            MessageBoxButtons.OK,
                                            MessageBoxIcon.Information
                                        );
                                        return;
                                    }
                                    Program.Try(() => Program.Open("steam://friends/add/" + id));
                                    header.Text = "Steam is asking you to send the invite\u2026";
                                }
                            )
                        )
                );
            }
        );
    }

    // first time: how to get a Steam Web API key, and a box to paste it in
    void ShowSetup(string problem)
    {
        header.Text = "Connect your Steam friends list";
        Empty();
        var note = new Label
        {
            Location = new Point(6, 8),
            Size = new Size(268, 214),
            ForeColor = Color.Gainsboro,
            Font = Theme.Font(9.5f),
            Text =
                "Steam shares your friends list with apps through a free Steam Web API key.\n\n1. Open Steam's key page below and sign in.\n2. For \u201CDomain\u201D type netbeast (any name works), tick the box, and click Register.\n3. Copy the key and paste it here.\n\nYour Steam profile's \u201CFriends List\u201D privacy must be Public.",
        };
        var link = new LinkLabel
        {
            Text = "Open Steam's key page",
            AutoSize = true,
            Location = new Point(6, 226),
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
        };
        link.LinkClicked += delegate
        {
            Program.Try(() => Program.Open(SteamFriends.KeyPage));
        };
        var box = new TextBox
        {
            Location = new Point(6, 256),
            Width = 172,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            UseSystemPasswordChar = true,
        };
        Theme.Placeholder(box, "Steam Web API key");
        var save = Theme.FlatButton("Connect", 86, 28);
        save.TextAlign = ContentAlignment.MiddleCenter;
        save.Padding = Padding.Empty;
        save.BackColor = Theme.Accent;
        save.Location = new Point(184, 254);
        var error = new Label
        {
            Location = new Point(6, 290),
            Size = new Size(268, 80),
            ForeColor = Color.FromArgb(255, 140, 140),
            Font = Theme.Font(9),
            Text = problem ?? "",
        };
        save.Click += delegate
        {
            save.Enabled = false;
            error.Text = "Checking the key with Steam\u2026";
            error.ForeColor = Theme.Dim;
            var k = box.Text;
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    var p = SteamFriends.SetKey(k);
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        save.Enabled = true;
                                        if (p != null)
                                        {
                                            error.ForeColor = Color.FromArgb(255, 140, 140);
                                            error.Text = p;
                                            return;
                                        }
                                        Reload();
                                        refresh.Start();
                                    }
                                )
                            )
                    );
                }
            );
        };
        list.Controls.Add(note);
        list.Controls.Add(link);
        list.Controls.Add(box);
        list.Controls.Add(save);
        list.Controls.Add(error);
    }

    void Reload()
    {
        int mine = ++round;
        if (made.Count == 0)
            header.Text = "Loading your friends\u2026"; // (every minute after that: quietly)
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                string problem = null;
                List<SteamFriend> got = null;
                try
                {
                    got = SteamFriends.Fetch(out problem);
                }
                catch (Exception x)
                {
                    problem = "Couldn't load your friends: " + x.Message;
                }
                if (got != null)
                    foreach (var f in got)
                        f.Avatar = SteamFriends.Avatar(f.AvatarUrl);
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (mine != round || IsDisposed)
                                        return;
                                    if (got == null)
                                    {
                                        if (!SteamFriends.Ready)
                                            ShowSetup(problem);
                                        else
                                            ShowProblem(problem);
                                        return;
                                    }
                                    friends = got;
                                    ShowFriends(friends);
                                }
                            )
                        )
                );
            }
        );
    }

    void ShowProblem(string problem)
    {
        header.Text = "Couldn't load your friends";
        Empty();
        list.Controls.Add(
            new Label
            {
                Location = new Point(6, 8),
                Size = new Size(268, 110),
                ForeColor = Color.Gainsboro,
                Font = Theme.Font(9.5f),
                Text = problem ?? "",
            }
        );
        if ((problem ?? "").Contains("Privacy"))
        {
            var privacy = new LinkLabel
            {
                Text = "Open my Steam privacy settings",
                AutoSize = true,
                Location = new Point(6, 122),
                LinkColor = Theme.Cyan,
                ActiveLinkColor = Color.White,
            };
            privacy.LinkClicked += delegate
            {
                Program.Try(() => Program.Open("https://steamcommunity.com/my/edit/settings"));
            };
            list.Controls.Add(privacy);
        }
    }

    Dictionary<string, FriendRow> made = new Dictionary<string, FriendRow>();
    string shown;

    void Empty()
    {
        made.Clear();
        shown = null;
        foreach (var c in list.Controls.Cast<Control>().ToList())
        {
            list.Controls.Remove(c);
            c.Dispose();
        }
    }

    void ShowFriends(List<SteamFriend> all)
    {
        int on = all.Count(f => f.Online),
            playing = all.Count(f => f.InGame);
        header.Text =
            all.Count == 0
                ? "No friends on your Steam friends list yet"
                : playing + " playing \u00B7 " + on + " online \u00B7 " + all.Count + " friends";
        // The rows stay, and one is only drawn again when something about that friend changed: making them all again every minute flashes
        var shape =
            Settings.FriendsOffline
            + " "
            + string.Join(
                " ",
                all.Select(f =>
                        (
                            f.Order == 0 ? 0
                            : f.Online ? 1
                            : 2
                        )
                        + ":"
                        + f.Id
                    )
                    .ToArray()
            );
        if (made.Count > 0 && shape == shown)
        {
            foreach (var f in all)
            {
                FriendRow had;
                if (made.TryGetValue(f.Id, out had))
                    had.Set(f);
            }
            return;
        }
        list.SuspendLayout();
        var scroll = list.AutoScrollPosition;
        list.AutoScrollPosition = Point.Empty;
        var keep = made;
        made = new Dictionary<string, FriendRow>();
        shown = shape;
        foreach (var c in list.Controls.Cast<Control>().Where(c => !(c is FriendRow)).ToList())
        {
            list.Controls.Remove(c);
            c.Dispose();
        }
        int y = 4;
        int group = -1;
        foreach (var f in all)
        {
            int g =
                f.Order == 0 ? 0
                : f.Online ? 1
                : 2;
            if (g != group)
            {
                group = g;
                var title = new Label
                {
                    Text =
                        g == 0 ? "IN GAME"
                        : g == 1 ? "ONLINE"
                        : "OFFLINE",
                    Location = new Point(6, y + 6),
                    AutoSize = true,
                    ForeColor = Theme.Dim,
                    Font = Theme.Font(8.5f, FontStyle.Bold),
                };
                if (g == 2)
                { // folded away: click to see them
                    title.Text = (Settings.FriendsOffline ? "\u25BE" : "\u25B8") + "  OFFLINE   " + all.Count(x => !x.Online);
                    title.Cursor = Cursors.Hand;
                    title.Padding = new Padding(0, 2, 60, 4);
                    title.ForeColor = Color.FromArgb(175, 182, 198);
                    title.Click += delegate
                    {
                        Settings.FriendsOffline = !Settings.FriendsOffline;
                        Settings.Save();
                        BeginInvoke((Action)(() => ShowFriends(friends)));
                    };
                    tips.SetToolTip(title, Settings.FriendsOffline ? "Hide offline friends" : "Show offline friends");
                }
                list.Controls.Add(title);
                y += 28;
            }
            if (g == 2 && !Settings.FriendsOffline)
                continue;
            FriendRow row;
            if (keep.TryGetValue(f.Id, out row))
            {
                keep.Remove(f.Id);
                made[f.Id] = row;
                row.Set(f);
                row.Location = new Point(0, y);
                y += row.Height + 4;
                continue;
            }
            made[f.Id] = row = new FriendRow(f)
            {
                Location = new Point(0, y),
                Width = list.ClientSize.Width - 4,
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right,
            };
            tips.SetToolTip(row, "Double-click to chat. Right-click for more.");
            var mine = row;
            row.DoubleClick += delegate
            {
                SteamChat.Open(f.Id, mine.Name1);
            };
            var menu = new ContextMenuStrip { Renderer = new DarkMenu() };
            menu.Items.Add(
                "Chat",
                null,
                delegate
                {
                    SteamChat.Open(f.Id, mine.Name1);
                }
            );
            menu.Items.Add(
                "View Steam profile",
                null,
                delegate
                {
                    SteamProfile.Open(f.Id, mine.Name1);
                }
            );
            var same = new ToolStripMenuItem("Use the Steam app\u2019s sign-in for chat");
            same.Click += delegate
            {
                Settings.SteamChatApp = !Settings.SteamChatApp;
                Settings.Save();
                SteamChat.Quit();
            };
            menu.Items.Add(same);
            menu.Opening += delegate
            {
                same.Checked = Settings.SteamChatApp;
                same.Visible = !Program.Linux && !string.IsNullOrEmpty(StoreIcons.LauncherExe("Steam"));
            };
            var signOut = new ToolStripMenuItem("Sign out of Steam chat");
            signOut.Click += delegate
            {
                SteamChat.SignOut(FindForm());
            };
            var quit = new ToolStripMenuItem("Close Steam chat completely");
            quit.Click += delegate
            {
                SteamChat.Quit();
            };
            menu.Items.Add(quit);
            menu.Items.Add(signOut);
            menu.Opening += delegate
            {
                signOut.Visible = SteamChat.SignedInBefore && !SteamDock.Use;
                quit.Visible = SteamChat.Running;
            };
            row.ContextMenuStrip = menu;
            row.Disposed += delegate
            {
                menu.Dispose();
            };
            list.Controls.Add(row);
            y += row.Height + 4;
        }
        foreach (var old in keep.Values)
        {
            list.Controls.Remove(old);
            old.Dispose();
        }
        list.ResumeLayout();
        Program.Try(() => list.AutoScrollPosition = new Point(-scroll.X, -scroll.Y));
    }

    internal class FriendRow : Control
    {
        SteamFriend f;
        bool hover;
        string look;
        public string Name1
        {
            get { return f.Name; }
        }

        static string Look(SteamFriend f)
        {
            return f.Name + "|" + f.Status + "|" + f.Online + f.InGame + "|" + f.AvatarUrl + "|" + (f.Avatar != null) + "|" + OnAir.Private;
        }

        public void Set(SteamFriend friend)
        {
            f = friend;
            var now = Look(f);
            if (now == look)
                return;
            look = now;
            Invalidate();
        }

        public FriendRow(SteamFriend friend)
        {
            f = friend;
            look = Look(f);
            Height = 52;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true;
            Invalidate();
            Sfx.Hover();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Panel);
            var box = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var p = Theme.Round(box, 8))
            using (
                var b = new SolidBrush(
                    hover
                        ? Theme.PanelHi
                        : Color.FromArgb(
                            Math.Min(255, Theme.Panel.R + 8),
                            Math.Min(255, Theme.Panel.G + 8),
                            Math.Min(255, Theme.Panel.B + 10)
                        )
                )
            )
                g.FillPath(b, p);
            var col =
                f.InGame ? Color.FromArgb(140, 210, 90)
                : f.Online ? Theme.Cyan
                : Theme.Dim;
            var pic = new Rectangle(8, 6, 40, 40);
            bool cover = OnAir.Private;
            if (cover)
            {
                using (var b = new SolidBrush(Theme.PanelHi))
                    g.FillRectangle(b, pic);
                using (var b = new SolidBrush(Theme.Dim))
                {
                    g.FillEllipse(b, pic.X + 13, pic.Y + 8, 14, 14);
                    g.FillPie(b, pic.X + 7, pic.Y + 24, 26, 26, 180, 180);
                }
            }
            else if (f.Avatar != null)
            {
                if (!f.Online)
                    using (var dim = new ImageAttributes())
                    {
                        dim.SetColorMatrix(new ColorMatrix { Matrix33 = 0.45f });
                        g.DrawImage(f.Avatar, pic, 0, 0, f.Avatar.Width, f.Avatar.Height, GraphicsUnit.Pixel, dim);
                    }
                else
                    g.DrawImage(f.Avatar, pic);
            }
            else
                using (var b = new SolidBrush(Theme.PanelHi))
                    g.FillRectangle(b, pic);
            using (var pen = new Pen(col, 2))
                g.DrawRectangle(pen, pic);
            using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                using (var b = new SolidBrush(f.Online ? Color.White : Color.FromArgb(170, 175, 190)))
                    g.DrawString(cover ? "Friend" : f.Name, Theme.Font(10, FontStyle.Bold), b, new RectangleF(58, 7, Width - 66, 20), fmt);
                using (var b = new SolidBrush(col))
                    g.DrawString(f.Status, Theme.Font(9), b, new RectangleF(58, 27, Width - 66, 18), fmt);
            }
        }
    }
}
