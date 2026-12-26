// Netbeast - Discord inside Netbeast, without the Discord app: Discord's own web app (discord.com), exactly as Discord serves it. It opens
// docked in the main window, over the games; "Undock" moves it to a window of its own, and "Dock" moves it back, without reloading it or leaving a call.
// The person signs in on Discord's own page; Netbeast never sees the password and never touches the page. The sign-in stays in
// a browser profile of its own on this PC (WebPages in RumbleWeb.cs). Closing it only hides it, so a call carries on while playing.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class DiscordChat
{
    const string Home = "https://discord.com/app";
    public static bool UsedBefore
    {
        get { return WebPages.Used("Discord"); }
    }
    public static event Action Changed; // running or unread changed (window thread)
    public static bool Running { get; private set; } // open, or hidden and still connected
    public static string Unread { get; private set; } // "" none, "*" something new, "3" mentions
    internal static WebDock dock;
    public static bool Docked
    {
        get { return dock != null && dock.Docked; }
    } // showing in the main window

    static DiscordChat()
    {
        Unread = "";
    }

    internal static void Set(bool running, string unread)
    {
        if (Running == running && Unread == unread)
            return;
        Running = running;
        Unread = unread;
        var c = Changed;
        if (c != null)
            c();
    }

    // Pages that may open inside the window; anything else goes to the person's normal browser
    internal static bool IsDiscord(string url)
    {
        Uri u;
        if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https")
            return false;
        var h = u.Host.ToLowerInvariant();
        return h == "discord.com" || h.EndsWith(".discord.com") || h == "discord.gg" || h.EndsWith(".discord.gg");
    }

    // Discord counts in its page title: "(3) Discord | ..." = mentions, a dot in front = unread messages
    internal static string UnreadIn(string title)
    {
        title = (title ?? "").Trim();
        var m = Regex.Match(title, @"^\((\d+)\)");
        if (m.Success)
            return m.Groups[1].Value.Length > 2 ? "99" : m.Groups[1].Value;
        return title.StartsWith("\u2022") ? "*" : "";
    }

    // The Discord button: shows Discord, or puts it away again when it's over the games
    public static void Toggle()
    {
        if (Docked)
            Hide();
        else
            Open();
    }

    // Back to the games: out of sight but still connected
    public static void Hide()
    {
        if (dock != null)
            dock.Hide();
    }

    public static void Undock(bool undock)
    {
        if (dock != null)
            Program.Try(() => dock.Move(undock));
    }

    public static void Open()
    {
        if (Program.Linux)
        {
            Program.Try(() => Program.Open(Home));
            return;
        }
        try
        {
            Show(null);
        }
        catch (Exception x)
        {
            Trouble(x.Message);
        }
    }

    // Signed in while linking (DiscordLinkPage): a Discord page that's still asking to sign in opens again, signed in
    internal static void SignedInElsewhere()
    {
        if (dock != null)
            Program.Try(SignInAgain);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void SignInAgain()
    {
        DiscordBrowser.SignInAgain();
    }

    // An invite or channel link: in Netbeast for someone who uses Discord here, otherwise the way it always opened
    public static void OpenLink(string url)
    {
        if (UsedBefore && IsDiscord(url))
        {
            try
            {
                Show(url);
                return;
            }
            catch { }
        }
        Program.Try(() => Program.Open(url));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Show(string url)
    {
        DiscordBrowser.Open(url ?? Home, url != null);
    }

    internal static void Trouble(string problem)
    {
        if (
            MessageBox.Show(
                problem == null
                    ? "Discord in Netbeast needs Microsoft Edge WebView2, which isn't installed on this PC.\n\nOpen Microsoft's download page?"
                    : "Discord couldn't open in Netbeast: " + problem + "\n\nOpen it in your browser instead?",
                "Discord",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information
            ) == DialogResult.Yes
        )
            Program.Try(() => Program.Open(problem == null ? "https://developer.microsoft.com/microsoft-edge/webview2/" : Home));
    }

    // Really closes it: leaves any call and frees its memory
    public static void Quit()
    {
        if (dock != null)
            Program.Try(dock.Quit);
    }

    public static void SignOut(IWin32Window owner)
    {
        Quit();
        WebPages.Forget(
            "Discord",
            owner,
            gone =>
                MessageBox.Show(
                    owner,
                    gone
                        ? "Signed out of Discord in Netbeast. The Discord app and your browser aren't affected."
                        : "Discord's files are still in use. Close Netbeast, open it again, and try once more.",
                    "Discord",
                    MessageBoxButtons.OK,
                    gone ? MessageBoxIcon.Information : MessageBoxIcon.Warning
                )
        );
    }
}

// The one Discord page
static class DiscordBrowser
{
    static WebDock dock
    {
        get { return DiscordChat.dock; }
        set { DiscordChat.dock = value; }
    }
    static WebView2 view;
    static string target;

    public static void Open(string url, bool go)
    {
        if (dock == null || !dock.Alive)
        {
            target = url;
            Make();
            dock.Show();
            Start();
            return;
        }
        dock.Show();
        if (go)
        {
            target = url;
            if (view.CoreWebView2 != null)
                view.CoreWebView2.Navigate(url);
        }
    }

    public static void SignInAgain()
    {
        var web = view != null ? view.CoreWebView2 : null;
        Uri u;
        if (
            web != null
            && Uri.TryCreate(web.Source, UriKind.Absolute, out u)
            && (u.AbsolutePath.StartsWith("/login") || u.AbsolutePath.StartsWith("/register"))
        )
            web.Navigate("https://discord.com/app");
    }

    static void Make()
    {
        var back = Color.FromArgb(30, 31, 34);
        var v = view = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = back,
            Visible = false,
        };
        var d = dock = new WebDock(
            "Discord",
            v,
            back,
            760,
            new Size(1180, 798),
            true,
            () => Settings.DiscordDocked,
            on => Settings.DiscordDocked = on
        );
        d.FocusPage = () =>
        {
            if (v.CoreWebView2 != null)
                v.Focus();
        };
        // hidden: calls, sounds and new-message counts carry on, with less memory (WebMemory)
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
            MemoryUse.PageClosed("Discord");
            DiscordChat.Set(false, "");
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
            await WebPages.Ready(v, "Discord");
            if (!d.Alive)
                return;
            var web = v.CoreWebView2;
            MemoryUse.PageOpened("Discord", web.BrowserProcessId);
            WebMemory.Add(() => d.Alive ? v.CoreWebView2 : null, () => d.Pane.Visible);
            web.NewWindowRequested += (o, e) =>
            {
                if (DiscordChat.IsDiscord(e.Uri) || e.Uri == "" || e.Uri == "about:blank")
                    return; // Discord's own pop-outs (calls, streams)
                e.Handled = true;
                WebPages.Outside(e.Uri);
            };
            web.NavigationStarting += (o, e) =>
            {
                if (e.Uri != "about:blank" && !DiscordChat.IsDiscord(e.Uri))
                {
                    e.Cancel = true;
                    if (e.IsUserInitiated)
                        WebPages.Outside(e.Uri);
                }
            };
            // an invite page tries to start the Discord app: stay here
            web.LaunchingExternalUriScheme += (o, e) =>
            {
                if ((e.Uri ?? "").StartsWith("discord:", StringComparison.OrdinalIgnoreCase))
                    e.Cancel = true;
            };
            web.DocumentTitleChanged += delegate
            {
                DiscordChat.Set(true, DiscordChat.UnreadIn(web.DocumentTitle));
            };
            web.FaviconChanged += async delegate
            { // Discord's own icon for Netbeast's Discord button, if it isn't here yet (not the one with a message count on it)
                if (StoreIcons.HasDiscord || DiscordChat.UnreadIn(web.DocumentTitle) != "")
                    return;
                try
                {
                    using (var st = await web.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png))
                    using (var ms = new MemoryStream())
                    {
                        if (st == null)
                            return;
                        st.CopyTo(ms);
                        if (ms.Length > 64)
                            StoreIcons.KeepDiscord(ms.ToArray());
                    }
                }
                catch { }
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
                    d.Pane.Title = "Discord";
                    return;
                }
                if (
                    e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled
                    || e.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionAborted
                )
                    return;
                d.Pane.Title = "Discord \u2014 couldn't connect";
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
            DiscordChat.Set(true, "");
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
            SpotifyHost.Log("Discord couldn't open: " + x.GetType().Name + " " + x.HResult.ToString("X8") + ": " + x.Message);
        }
        if (!d.Alive || (problem == null && !noRuntime))
            return;
        d.Quit();
        DiscordChat.Trouble(noRuntime ? null : problem);
    }
}
