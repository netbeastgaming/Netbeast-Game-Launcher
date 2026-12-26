// Netbeast - Steam's store from the Steam app itself, shown inside Netbeast's Store. The Steam app is signed in already, so there's nothing to sign in to, and Netbeast doesn't
// read or copy that sign-in: the window stays Steam's and is only kept over its place here, like the chat (SteamDock.cs). Used when you chat through the Steam app too.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

class SteamStorePage : Panel, IStorePage
{
    readonly SteamPlace place = new SteamPlace
    {
        Dock = DockStyle.Fill,
        BackColor = Color.FromArgb(27, 40, 56),
        Visible = false,
    };
    readonly Label note = new Label
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Color.Gainsboro,
        Font = Theme.Font(11),
        UseMnemonic = false,
    };
    readonly HoverTips tips = new HoverTips();
    readonly System.Windows.Forms.Timer fits = new System.Windows.Forms.Timer { Interval = 1500 };
    int asked;
    bool left = true;
    string page;
    static volatile bool open; // Steam isn't closed while its store is on the screen
    public static bool InUse
    {
        get { return open; }
    }
    public event Action<string> Failed
    {
        add { }
        remove { }
    }
    public Control Control
    {
        get { return this; }
    }

    public SteamStorePage(Action toShop)
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Bg;
        var bar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 40,
            Padding = new Padding(8, 4, 8, 6),
        };
        bar.Controls.Add(
            new Label
            {
                Dock = DockStyle.Fill,
                Text = "The Steam app, with its own sign-in",
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0),
                ForeColor = Color.Gainsboro,
                Font = Theme.Font(10),
                UseMnemonic = false,
                AutoEllipsis = true,
            }
        );
        bar.Controls.Add(Small("\u2190  Store", 84, "Back to Netbeast\u2019s Store", DockStyle.Left, toShop));
        bar.Controls.Add(
            Small(
                "Open in my browser  \u2197",
                160,
                "Opens this page in your own browser",
                DockStyle.Right,
                () =>
                {
                    if (page != null)
                        Program.Open(page);
                }
            )
        );
        Controls.Add(place);
        Controls.Add(note);
        Controls.Add(bar);
        place.Lost += delegate
        {
            if (!left)
                toShop(); // closed in Steam
        };
        fits.Tick += delegate
        {
            fits.Stop();
            Program.Try(Fits);
        };
        VisibleChanged += delegate
        {
            open = Visible && !left;
        };
    }

    Button Small(string text, int width, string tip, DockStyle side, Action act)
    {
        var b = Theme.FlatButton(text, width, 30);
        b.Dock = side;
        b.TextAlign = ContentAlignment.MiddleCenter;
        b.Padding = Padding.Empty;
        b.Font = Theme.Font(9.5f);
        b.TabStop = false;
        b.Click += delegate
        {
            Sfx.Select();
            Program.Try(act);
        };
        tips.SetToolTip(b, tip);
        return b;
    }

    // A price's link goes through CheapShark, which passes on to Steam's page. The part after # is the game's number, for when it doesn't say where to
    internal static string Resolve(string url)
    {
        if (SteamChat.IsSteam(url))
            return url;
        var id = Regex.Match(url, @"#steam=(\d+)$").Groups[1].Value;
        try
        {
            var r = (HttpWebRequest)WebRequest.Create(url.Split('#')[0]);
            r.UserAgent = "Netbeast/" + Program.Version;
            r.Timeout = r.ReadWriteTimeout = 8000;
            using (var a = (HttpWebResponse)r.GetResponse())
            {
                if (SteamChat.IsSteam(a.ResponseUri.AbsoluteUri))
                    return a.ResponseUri.AbsoluteUri;
                using (var s = new StreamReader(a.GetResponseStream()))
                {
                    var m = Regex.Match(s.ReadToEnd(), @"https://store\.steampowered\.com/(app|sub|bundle)/\d+");
                    if (m.Success)
                        return m.Value;
                }
            }
        }
        catch { }
        return "https://store.steampowered.com/" + (id != "" ? "app/" + id + "/" : "");
    }

    public void Open(string url, string store)
    {
        left = false;
        open = true;
        int mine = ++asked;
        page = url;
        if (place.Window == IntPtr.Zero)
            note.Text = LauncherCloser.IsOpen("Steam") ? "Opening Steam\u2019s store\u2026" : "Starting Steam\u2026 this can take a moment";
        new Thread(() =>
        {
            var found = IntPtr.Zero;
            string why = "Steam didn\u2019t open its window. Try again in a moment.";
            try
            {
                var to = Resolve(url);
                page = to;
                if (!UpdateNow.SteamReady())
                    why = "Steam isn\u2019t signed in. Open the Steam app and sign in once, then try again.";
                else if (mine == asked)
                {
                    LauncherCheck.Use("Steam", 3);
                    LauncherCloser.LetItShow(1);
                    Program.Open("steam://openurl/" + to);
                    for (int i = 0; i < 160 && found == IntPtr.Zero && mine == asked; i++)
                    {
                        Thread.Sleep(125);
                        if (i >= 4) // (time to come up from the taskbar or the tray)
                            found = LauncherCloser.SteamWindows().Where(w => w.Value == "Steam").Select(w => w.Key).FirstOrDefault();
                    }
                }
            }
            catch (Exception x)
            {
                why = "Steam\u2019s store couldn\u2019t open: " + x.Message;
            }
            Program.Try(
                () =>
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (IsDisposed || left || mine != asked)
                                    return;
                                if (found == IntPtr.Zero)
                                {
                                    note.Text = why;
                                    return;
                                }
                                place.Visible = true;
                                place.BringToFront();
                                place.Take(found);
                                fits.Stop();
                                fits.Start();
                            }
                        )
                    )
            );
        })
        {
            IsBackground = true,
        }.Start();
    }

    // Steam's window has a smallest size. Where there's no room for it, it stays a window of its own
    void Fits()
    {
        SteamPlace.RECT r;
        var h = place.Window;
        if (h == IntPtr.Zero || !place.Visible || !SteamPlace.GetWindowRect(h, out r) || SteamPlace.IsIconic(h))
            return;
        if (r.R - r.L <= place.Width + 30 && r.B - r.T <= place.Height + 30)
            return;
        place.Release();
        place.Visible = false;
        note.Text =
            "Steam\u2019s store is open in its own window: it needs more room than there is here.\nMake Netbeast\u2019s window bigger and open Steam again to have it in this spot.";
        LauncherCloser.LetItShow(30);
    }

    public new void Leave()
    {
        if (left)
            return;
        left = true;
        open = false;
        asked++;
        place.Visible = false;
        place.Close(); // Steam's window goes back to its place by the clock...
        LauncherCheck.Done("Steam"); // ...and Steam closes soon after
    }

    void IStorePage.Focus()
    {
        place.Raise();
    }

    protected override void Dispose(bool all)
    {
        if (all)
        {
            Program.Try(Leave);
            fits.Dispose();
            tips.Dispose();
        }
        base.Dispose(all);
    }
}
