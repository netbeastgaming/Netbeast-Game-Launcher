// Netbeast - chatting with a Steam friend without the Steam app: Steam's own web chat (steamcommunity.com/chat), docked over the
// games in the main window or undocked in a window of its own (WebDock.cs).
// The person signs in once on Steam's own page; Netbeast never sees the password. The sign-in stays in a browser
// profile of its own on this PC, and "Sign out of Steam chat" removes it.
using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class SteamChat
{
    public static bool SignedInBefore
    {
        get { return WebPages.Used("Steam"); }
    }

    internal static WebDock dock;
    public static bool Running
    {
        get { return (dock != null && dock.Alive) || SteamDock.Running; }
    } // open, or hidden and still connected

    public static void Quit()
    {
        Program.Try(SteamDock.Quit);
        if (dock != null)
            Program.Try(dock.Quit);
    }

    // Steam's web chat goes by account number: the SteamID without its fixed first part
    internal static string ChatUrl(string steamId)
    {
        ulong id;
        const ulong first = 76561197960265728UL;
        return ulong.TryParse(steamId, out id) && id > first
            ? "https://steamcommunity.com/chat/friend/" + (id - first)
            : "https://steamcommunity.com/chat";
    }

    // Pages that may open inside the chat window; anything else goes to the person's normal browser
    internal static bool IsSteam(string url)
    {
        Uri u;
        if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https")
            return false;
        var h = u.Host.ToLowerInvariant();
        return h == "steamcommunity.com" || h.EndsWith(".steamcommunity.com") || h == "steampowered.com" || h.EndsWith(".steampowered.com");
    }

    public static void Open(string steamId, string name)
    {
        if (SteamDock.Use)
        {
            if (dock != null)
                Program.Try(dock.Quit);
            SteamDock.Open(steamId, name);
            return;
        } // one chat at a time: not the web page as well
        if (SteamDock.Running)
            SteamDock.Quit();
        if (!Program.Linux)
        {
            try
            {
                OpenWindow(steamId, name);
                return;
            }
            catch (Exception x)
            {
                Program.Try(() => SpotifyHost.Log("Steam chat couldn't open: " + x.Message));
            }
        }
        InSteam(steamId);
    }

    public static void InSteam(string steamId)
    {
        if (SteamDock.Running)
            SteamDock.LetGo();
        Program.Try(() => Program.Open("steam://friends/message/" + steamId));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void OpenWindow(string steamId, string name)
    {
        SteamBrowser.Open(steamId, name);
    }

    public static void SignOut(IWin32Window owner)
    {
        Quit();
        WebPages.Forget(
            "Steam",
            owner,
            gone =>
                MessageBox.Show(
                    owner,
                    gone
                        ? "Signed out of Steam chat in Netbeast. The Steam app isn't affected."
                        : "Steam chat's files are still in use. Close Netbeast, open it again, and try once more.",
                    "Steam chat",
                    MessageBoxButtons.OK,
                    gone ? MessageBoxIcon.Information : MessageBoxIcon.Warning
                )
        );
    }
}

// The one Steam chat page
static class SteamBrowser
{
    static WebDock dock
    {
        get { return SteamChat.dock; }
        set { SteamChat.dock = value; }
    }
    static WebView2 view;
    static string id,
        target,
        lastChat;

    public static void Open(string steamId, string name)
    {
        bool fresh = dock == null || !dock.Alive;
        if (fresh)
            Make();
        id = steamId;
        target = SteamChat.ChatUrl(steamId);
        lastChat = null;
        dock.Caption = "Steam chat" + (string.IsNullOrEmpty(name) ? "" : " \u2014 " + name);
        dock.Show();
        if (fresh)
            Start();
        else if (view.CoreWebView2 != null)
            view.CoreWebView2.Navigate(target);
    }

    static void Make()
    {
        var back = Color.FromArgb(27, 28, 32);
        var v = view = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = back,
            Visible = false,
        };
        var d = dock = new WebDock(
            "Steam chat",
            v,
            back,
            560,
            new Size(900, 640),
            false,
            () => Settings.SteamChatDocked,
            on => Settings.SteamChatDocked = on
        );
        d.Inside = FriendsPanel.ChatPlace; // in the friends panel, where the chat was asked for; over the games only when that isn't showing
        v.SizeChanged += delegate
        {
            Fit(d, v);
        };
        d.FocusPage = () =>
        {
            if (v.CoreWebView2 != null)
                v.Focus();
        };
        d.Pane.VisibleChanged += delegate
        {
            WebMemory.Look();
        };
        d.Gone += delegate
        {
            if (dock != d)
                return;
            dock = null;
            view = null;
            MemoryUse.PageClosed("Steam chat");
        };
    }

    static async void Start()
    {
        var d = dock;
        var v = view;
        string problem = null;
        bool noRuntime = false;
        try
        {
            WebView2Files.PrepareLoader();
            v.Visible = true;
            await WebPages.Ready(v, "Steam");
            if (!d.Alive)
                return;
            var web = v.CoreWebView2;
            MemoryUse.PageOpened("Steam chat", web.BrowserProcessId);
            WebMemory.Add(() => d.Alive ? v.CoreWebView2 : null, () => d.Pane.Visible);
            web.NewWindowRequested += (o, e) =>
            {
                if (SteamChat.IsSteam(e.Uri) && e.Uri.IndexOf("/linkfilter", StringComparison.OrdinalIgnoreCase) < 0)
                    return; // Steam's own chat pop-outs
                e.Handled = true;
                WebPages.Outside(e.Uri);
            };
            web.NavigationStarting += (o, e) =>
            {
                if (e.Uri != "about:blank" && !SteamChat.IsSteam(e.Uri))
                {
                    e.Cancel = true;
                    if (e.IsUserInitiated)
                        WebPages.Outside(e.Uri);
                }
            };
            web.SourceChanged += delegate
            {
                ShowWhere(d, web);
            };
            web.ContainsFullScreenElementChanged += delegate
            {
                d.Later(() => d.FullScreen(web.ContainsFullScreenElement));
            };
            web.WindowCloseRequested += delegate
            {
                d.Later(d.PageClosed);
            };
            web.NavigationCompleted += (o, e) =>
            {
                if (e.IsSuccess)
                {
                    d.Pane.Note = null;
                    Fit(d, v);
                    Landed(d, web);
                }
                else if (
                    e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled
                    && e.WebErrorStatus != CoreWebView2WebErrorStatus.ConnectionAborted
                )
                    d.Pane.Title = "Steam chat didn't open. Check your internet and open the chat again.";
            };
            web.ProcessFailed += (o, e) =>
            {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                    Program.Try(web.Reload);
                else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                {
                    SpotifyHost.Stopped();
                    d.Later(d.Quit);
                }
            };
            web.Navigate(target);
            Program.Try(() => v.Focus());
        }
        catch (WebView2RuntimeNotFoundException)
        {
            noRuntime = true;
        }
        catch (Exception x)
        {
            problem = x.Message;
            SpotifyHost.ForgetEnv();
            SpotifyHost.Log("Steam chat couldn't open: " + x.GetType().Name + " " + x.HResult.ToString("X8") + ": " + x.Message);
        }
        if (!d.Alive || (problem == null && !noRuntime))
            return;
        var friend = id;
        d.Quit();
        if (
            MessageBox.Show(
                noRuntime
                    ? "Steam chat in Netbeast needs Microsoft Edge WebView2, which isn't installed on this PC.\n\nOpen the chat in the Steam app instead?"
                    : "Steam's web chat couldn't open: " + problem + "\n\nOpen the chat in the Steam app instead?",
                "Steam chat",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information
            ) == DialogResult.Yes
        )
            SteamChat.InSteam(friend);
    }

    // Steam's chat page is made for a window, not a narrow panel: in the friends panel it's shown smaller, so all of it fits
    internal static double Zoom(int width, bool within)
    {
        return !within || width <= 0 || width >= 460 ? 1 : Math.Max(0.6, width / 460.0);
    }

    static void Fit(WebDock d, WebView2 v)
    {
        Program.Try(() =>
        {
            if (!d.Alive || v.CoreWebView2 == null)
                return;
            double z = Zoom(v.Width, d.Pane.Within);
            if (Math.Abs(v.ZoomFactor - z) > 0.01)
                v.ZoomFactor = z;
        });
    }

    // The page's real address, so it's plain to see that the sign-in page is Steam's
    static void ShowWhere(WebDock d, CoreWebView2 web)
    {
        Uri u;
        if (!Uri.TryCreate(web.Source, UriKind.Absolute, out u))
            return;
        bool signIn = u.AbsolutePath.IndexOf("/login", StringComparison.OrdinalIgnoreCase) >= 0;
        d.Pane.Title = signIn
            ? "\uD83D\uDD12 " + u.Host + "  \u2014  sign in once on Steam's own page; Netbeast doesn't see your password"
            : "Steam chat";
    }

    // Signing in can end on another Steam page: go on to the chat that was asked for (once, so it can't go round in circles)
    static void Landed(WebDock d, CoreWebView2 web)
    {
        ShowWhere(d, web);
        Uri u;
        if (!Uri.TryCreate(web.Source, UriKind.Absolute, out u))
            return;
        if (
            u.AbsolutePath.StartsWith("/chat", StringComparison.OrdinalIgnoreCase)
            || u.AbsolutePath.IndexOf("/login", StringComparison.OrdinalIgnoreCase) >= 0
            || !u.Host.EndsWith("steamcommunity.com", StringComparison.OrdinalIgnoreCase)
        )
            return;
        if (lastChat == target)
            return;
        lastChat = target;
        web.Navigate(target);
    }
}
