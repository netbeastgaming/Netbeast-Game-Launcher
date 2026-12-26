// Netbeast - a store's own site inside Netbeast's Store: with its real address on top, a way back to the Store, and a button for your own browser.
// The stores share one browser profile, apart from Discord's and Spotify's. Steam uses the one Steam chat has. Sign-ins are never taken from the launchers
// themselves (EA, Ubisoft and Amazon use the one from Settings, Games, where Netbeast asked you to sign in for your game list): "In the ... app" opens the page there instead. The ones made here stay on this PC, and "Sign out of stores" removes them.
using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// (no WebView2 types here, so it's safe to load anywhere)
interface IStorePage
{
    Control Control { get; }
    void Open(string url, string store);
    void Leave(); // back to the Store: the page stops, so no trailer plays on
    void Focus();
    event Action<string> Failed; // it can't be used anymore. With the address to open in your browser instead, or null
}

static class StorePage
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IStorePage Make(string profile, Action toShop, Action<bool> fullScreen)
    {
        return new StoreBrowser(profile, toShop, fullScreen);
    }

    // Stores you can already have signed in to for your game list: their pages use that sign-in, and the other way around
    internal static bool OwnFolder(string profile)
    {
        return profile == "EA" || profile == "Ubisoft" || profile == "Amazon";
    }

    // What may open here: web pages. Anything else (steam://, files) is left to Windows, or not opened
    internal static bool IsWeb(string url)
    {
        Uri u;
        return Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http");
    }

    // The same page in the store's own launcher, where you're signed in already. Null: that launcher can't be sent to a page
    internal static string InApp(string url, out string store)
    {
        store = null;
        Uri u;
        if (!IsWeb(url) || !Uri.TryCreate(url, UriKind.Absolute, out u))
            return null;
        var h = u.Host.ToLowerInvariant();
        if (SteamChat.IsSteam(url))
        {
            store = "Steam";
            return "steam://openurl/" + u.AbsoluteUri;
        }
        if (h == "store.epicgames.com")
        {
            store = "Epic";
            var m = System.Text.RegularExpressions.Regex.Match(u.AbsolutePath, "/p/([A-Za-z0-9_-]+)");
            return "com.epicgames.launcher://store" + (m.Success ? "/p/" + m.Groups[1].Value : "");
        }
        if (h == "www.gog.com" || h == "gog.com")
        {
            store = "GOG";
            return "goggalaxy://openStoreUrl/www.gog.com" + u.AbsolutePath;
        }
        return null;
    }

    // What the top bar says about where you are. A plain http page has no lock, on purpose
    internal static string Where(string url)
    {
        Uri u;
        if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Host == "")
            return "";
        return (u.Scheme == "https" ? "\uD83D\uDD12  " : "\u26A0  Not secure:  ") + u.Host;
    }
}

class StoreBrowser : Panel, IStorePage
{
    readonly WebView2 view;
    readonly Label where = new Label
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(8, 0, 0, 0),
        ForeColor = Color.Gainsboro,
        Font = Theme.Font(10),
        UseMnemonic = false,
        AutoEllipsis = true,
    };
    readonly Panel bar = new Panel
    {
        Dock = DockStyle.Top,
        Height = 40,
        BackColor = Theme.Bg,
        Padding = new Padding(8, 4, 8, 6),
    };
    readonly Button back,
        forward,
        app;
    readonly HoverTips tips = new HoverTips();
    readonly Action toShop;
    readonly Action<bool> fullScreen;
    readonly string profile;
    string inApp; // this page's address in the launcher
    static readonly System.Collections.Generic.Dictionary<string, bool> installed = new System.Collections.Generic.Dictionary<
        string,
        bool
    >();
    static bool steamTried;
    static bool epicTried; // once is enough: Epic said no, or you're signed in now
    bool entering; // on the way through Epic's or Steam's sign-in
    string target; // asked for, before the browser was ready or while it loads
    bool started,
        left = true,
        blanking; // the empty page that's coming is ours
    public event Action<string> Failed;
    public Control Control
    {
        get { return this; }
    }

    public StoreBrowser(string profile, Action toShop, Action<bool> fullScreen)
    {
        this.profile = profile;
        this.toShop = toShop;
        this.fullScreen = fullScreen;
        Dock = DockStyle.Fill;
        BackColor = Theme.Bg;
        view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Theme.Bg };
        var home = Small("\u2190  Store", 84, "Back to Netbeast\u2019s Store", toShop);
        back = Small("\u25C0", 34, "Page back", Back);
        forward = Small(
            "\u25B6",
            34,
            "Page forward",
            () =>
            {
                if (view.CoreWebView2 != null && view.CoreWebView2.CanGoForward)
                    view.CoreWebView2.GoForward();
            }
        );
        var again = Small(
            "\u21BB",
            34,
            "Load the page again",
            () =>
            {
                if (view.CoreWebView2 != null)
                    view.CoreWebView2.Reload();
            }
        );
        var outside = Small(
            "Open in my browser  \u2197",
            160,
            "For when a store won\u2019t let you sign in here, or you\u2019d rather use your own browser",
            () =>
            {
                var url = view.CoreWebView2 != null && StorePage.IsWeb(view.CoreWebView2.Source) ? view.CoreWebView2.Source : target;
                if (url != null)
                    Program.Try(() => Program.Open(url));
            }
        );
        outside.Dock = DockStyle.Right;
        app = Small(
            "",
            150,
            "Opens this page in the launcher, where you\u2019re signed in already",
            () =>
            {
                if (inApp == null)
                    return;
                LauncherCloser.LetItShow(30); // it isn't closed or put away while you shop
                Program.Open(inApp);
            }
        );
        app.Dock = DockStyle.Right;
        app.Visible = false;
        bar.Controls.Add(where); // fills what the buttons leave
        foreach (var b in new[] { again, forward, back, home })
        {
            b.Dock = DockStyle.Left;
            bar.Controls.Add(b);
        }
        bar.Controls.Add(app);
        bar.Controls.Add(outside);
        forward.Enabled = false;
        Controls.Add(view);
        Controls.Add(bar);
        VisibleChanged += delegate
        {
            WebMemory.Look();
            if (view.CoreWebView2 != null)
                Program.Try(() => view.CoreWebView2.IsMuted = !Visible); // no trailer you can't see
        };
        Disposed += delegate
        {
            tips.Dispose();
            MemoryUse.PageClosed(profile == "Stores" ? profile : profile + " store");
        };
    }

    Button Small(string text, int width, string tip, Action act)
    {
        var b = Theme.FlatButton(text, width, 30);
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

    public void Open(string url, string store)
    {
        target = url;
        epic = store == "Epic";
        xbox = store == "Xbox";
        left = false;
        where.Text = "Opening\u2026";
        if (view.CoreWebView2 != null)
            Go();
        else if (!started)
        {
            started = true;
            Start();
        }
    }

    bool epic,
        xbox;
    static bool xboxTried;
    int entry;

    void Go()
    {
        entering = false;
        entry++;
        if (xbox && !xboxTried && Settings.EpicStoreSignIn)
        {
            xboxTried = true;
            XboxFirst();
            return;
        }
        if (profile == "Steam" && !steamTried)
        {
            steamTried = true;
            SteamFirst();
            return;
        }
        if (!epic || epicTried || !Settings.EpicStoreSignIn)
        {
            view.CoreWebView2.Navigate(target);
            return;
        }
        epicTried = true;
        EpicFirst();
    }

    // Signed in to Steam's chat or a profile page here before: Steam carries that over to its store at this address of its own
    async void SteamFirst()
    {
        bool store = false,
            can = false;
        try
        {
            var m = view.CoreWebView2.CookieManager;
            foreach (var c in await m.GetCookiesAsync("https://store.steampowered.com"))
                store |= c.Name == "steamLoginSecure";
            foreach (var c in await m.GetCookiesAsync("https://login.steampowered.com"))
                can |= c.Name == "steamRefresh_steam";
        }
        catch (Exception x)
        {
            SpotifyHost.Log("Steam store sign-in: " + x.Message);
        }
        if (IsDisposed || left)
            return;
        if (store || !can)
        {
            SpotifyHost.Log("Steam store sign-in: " + (store ? "there already" : "not signed in to Steam's website here yet"));
            view.CoreWebView2.Navigate(target);
            return;
        }
        where.Text = "Signing you in to Steam\u2026";
        entering = true;
        view.CoreWebView2.Navigate("https://login.steampowered.com/jwt/refresh?redir=" + Uri.EscapeDataString(SteamHome));
        await System.Threading.Tasks.Task.Delay(12000);
        if (!IsDisposed)
            Entered();
    }

    // Xbox's own "Sign in" address. When you use Windows with your Microsoft account, Windows signs you in there by itself, through Microsoft's own page.
    // When it doesn't, the store opens as usual, and signing in on it once is enough
    async void XboxFirst()
    {
        int mine = entry;
        where.Text = "Signing you in to Xbox\u2026";
        entering = true;
        view.CoreWebView2.Navigate("https://www.xbox.com/en-US/auth/msa?action=logIn");
        await System.Threading.Tasks.Task.Delay(9000);
        if (!IsDisposed && mine == entry)
            XboxEntered(false);
    }

    void XboxEntered(bool ok)
    {
        if (!entering || !xbox || left)
            return;
        entering = false;
        SpotifyHost.Log("Xbox store sign-in: " + (ok ? "worked" : "Windows didn't sign in by itself"));
        view.CoreWebView2.Navigate(target);
        where.Text = StorePage.Where(target);
        ShowApp(target);
        hint = !ok;
    }

    bool hint; // say it once, when the store is there

    // Back from Microsoft's sign-in, on a page of Xbox itself
    internal static bool XboxBack(string url)
    {
        Uri u;
        return Uri.TryCreate(url, UriKind.Absolute, out u)
            && u.Host == "www.xbox.com"
            && u.AbsolutePath.IndexOf("/auth/", StringComparison.OrdinalIgnoreCase) < 0;
    }

    const string SteamHome = "https://store.steampowered.com/";

    // You signed Netbeast in to Epic yourself, and Epic gives that sign-in a one-time code for its website. When it doesn't work, the store just opens
    async void EpicFirst()
    {
        string code = null;
        try
        {
            var web = view.CoreWebView2;
            foreach (var c in await web.CookieManager.GetCookiesAsync("https://www.epicgames.com"))
                if (c.Name == "EPIC_SSO" || c.Name == "EPIC_BEARER_TOKEN")
                    code = ""; // signed in here already
            if (code == null)
            {
                where.Text = "Signing you in to Epic\u2026";
                string none;
                code = await System.Threading.Tasks.Task.Run(
                    () => EpicAccount.SignedIn ? EpicAccount.LaunchCode(null, null, false, out none) : ""
                );
            }
        }
        catch (Exception x)
        {
            SpotifyHost.Log("Epic store sign-in: " + x.Message);
        }
        if (IsDisposed || left)
            return;
        if (string.IsNullOrEmpty(code) || !epic)
        {
            view.CoreWebView2.Navigate(target);
            return;
        }
        entering = true;
        view.CoreWebView2.Navigate(
            "https://www.epicgames.com/id/exchange?exchangeCode="
                + Uri.EscapeDataString(code)
                + "&redirectUrl="
                + Uri.EscapeDataString("https://store.epicgames.com/en-US/")
        );
        await System.Threading.Tasks.Task.Delay(12000);
        if (!IsDisposed)
            Entered();
    }

    async void Entered()
    {
        if (!entering || left)
            return;
        entering = false;
        var web = view.CoreWebView2;
        var who = profile == "Steam" ? "Steam" : "Epic";
        web.Navigate(target);
        where.Text = StorePage.Where(target);
        ShowApp(target);
        try
        {
            bool ok = false;
            foreach (var c in await web.CookieManager.GetCookiesAsync(profile == "Steam" ? SteamHome : "https://www.epicgames.com"))
                ok |= c.Name == "EPIC_SSO" || c.Name == "EPIC_BEARER_TOKEN" || c.Name == "steamLoginSecure";
            SpotifyHost.Log(who + " store sign-in: " + (ok ? "worked" : who + " didn't take it"));
            if (!IsDisposed && !left)
                ShowApp(web.Source);
        }
        catch (Exception x)
        {
            SpotifyHost.Log(who + " store sign-in: " + x.Message);
        }
    }

    // "In the Steam app", when that launcher is on this PC
    void ShowApp(string url)
    {
        string store;
        inApp = StorePage.InApp(url, out store);
        bool have = false;
        if (inApp != null && !installed.TryGetValue(store, out have))
            installed[store] = have = !string.IsNullOrEmpty(StoreIcons.LauncherExe(store));
        app.Visible = inApp != null && have;
        if (app.Visible)
            app.Text =
                store == "Steam" ? "In the Steam app"
                : store == "Epic" ? "In the Epic launcher"
                : "In GOG Galaxy";
    }

    public new void Leave()
    {
        if (left)
            return;
        left = true;
        blanking = view.CoreWebView2 != null;
        if (blanking)
            Program.Try(() => view.CoreWebView2.Navigate("about:blank"));
    }

    void IStorePage.Focus()
    {
        if (view.CoreWebView2 != null && Visible)
            view.Focus();
    }

    // From the first page of a store, back is the Store
    void Back()
    {
        if (view.CoreWebView2 != null && view.CoreWebView2.CanGoBack)
            view.CoreWebView2.GoBack();
        else
            toShop();
    }

    // Out of the browser's own events first: some of what's done after them would lock it up
    void Later(Action a)
    {
        Program.Try(
            () =>
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (!IsDisposed)
                                Program.Try(a);
                        }
                    )
                )
        );
    }

    void Fail(string url)
    {
        var f = Failed;
        if (f != null)
            f(url);
    }

    async void Start()
    {
        string problem = null;
        try
        {
            WebView2Files.PrepareLoader();
            if (StorePage.OwnFolder(profile))
            {
                System.IO.Directory.CreateDirectory(StoreSignInWindow.Folder(profile));
                await view.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, StoreSignInWindow.Folder(profile)));
            }
            else
                await WebPages.Ready(view, profile);
            if (IsDisposed)
                return;
            var web = view.CoreWebView2;
            MemoryUse.PageOpened(profile == "Stores" ? profile : profile + " store", web.BrowserProcessId);
            WebMemory.Add(() => IsDisposed ? null : view.CoreWebView2, () => Visible);
            web.Settings.IsPasswordAutosaveEnabled = false; // nothing you type at a store is kept by Netbeast's browser
            web.Settings.IsGeneralAutofillEnabled = false;
            web.Settings.IsWebMessageEnabled = false;
            web.NavigationStarting += (o, e) =>
            {
                if (e.Uri != "about:blank" && !StorePage.IsWeb(e.Uri))
                    e.Cancel = true;
            };
            web.NewWindowRequested += (o, e) =>
            {
                // small windows are for signing in and paying: those have to stay windows, or the store never hears back from them
                if (e.WindowFeatures.HasSize || !StorePage.IsWeb(e.Uri))
                    return;
                e.Handled = true;
                web.Navigate(e.Uri);
            };
            web.SourceChanged += delegate
            {
                if (web.Source == "about:blank")
                {
                    if (!left && !blanking)
                        Later(toShop); // went back past the store's first page
                    blanking = false;
                    return;
                }
                blanking = false;
                if (entering)
                    return; // Epic's one-time address isn't for showing
                where.Text = StorePage.Where(web.Source);
                ShowApp(web.Source);
            };
            web.HistoryChanged += delegate
            {
                forward.Enabled = web.CanGoForward;
            };
            web.NavigationCompleted += (o, e) =>
            {
                if (entering && xbox)
                {
                    if (e.IsSuccess && XboxBack(web.Source))
                        Later(() => XboxEntered(true));
                    return;
                }
                if (hint && xbox && e.IsSuccess)
                {
                    hint = false;
                    where.Text = "Not signed in to Xbox yet? Press Sign in on the page once, and it stays.";
                }
                if (
                    entering
                    && (
                        !e.IsSuccess
                        || web.Source.StartsWith("https://store.epicgames.com/", StringComparison.OrdinalIgnoreCase)
                        || web.Source.StartsWith(SteamHome, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    Later(Entered);
                    return;
                }
                if (
                    !e.IsSuccess
                    && !left
                    && (
                        e.WebErrorStatus == CoreWebView2WebErrorStatus.HostNameNotResolved
                        || e.WebErrorStatus == CoreWebView2WebErrorStatus.Disconnected
                        || e.WebErrorStatus == CoreWebView2WebErrorStatus.CannotConnect
                        || e.WebErrorStatus == CoreWebView2WebErrorStatus.Timeout
                    )
                )
                    where.Text = "The store didn\u2019t open. Check your internet connection and try again.";
            };
            web.ContainsFullScreenElementChanged += delegate
            {
                bool full = web.ContainsFullScreenElement;
                bar.Visible = !full;
                fullScreen(full);
            };
            web.WindowCloseRequested += delegate
            {
                Later(toShop);
            };
            web.ProcessFailed += (o, e) =>
            {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                    Program.Try(web.Reload);
                else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                {
                    if (!StorePage.OwnFolder(profile))
                        SpotifyHost.Stopped();
                    Later(() => Fail(null));
                }
            };
            if (!left)
            {
                Go();
                view.Focus();
            }
        }
        catch (Exception x)
        {
            problem = x.GetType().Name + " " + x.HResult.ToString("X8") + ": " + x.Message;
        }
        if (problem == null || IsDisposed)
            return;
        if (!StorePage.OwnFolder(profile))
            SpotifyHost.ForgetEnv();
        SpotifyHost.Log("a store couldn't open: " + problem);
        Fail(left ? null : target); // no WebView2 here: your browser instead
    }
}
