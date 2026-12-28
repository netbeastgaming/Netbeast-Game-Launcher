// Netbeast - "View Steam profile": the friend's page on steamcommunity.com, in the friends panel like the chat (WebDock.cs); over the games, or in a window of its own once undocked, only when the panel isn't showing.
using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class SteamProfile
{
    public static void Open(string id, string name)
    {
        if (!Program.Linux)
            try
            {
                InNetbeast(id, name);
                return;
            }
            catch (Exception x)
            {
                Program.Try(() => SpotifyHost.Log("Steam profile couldn't open: " + x.Message));
            }
        Program.Try(() => Program.Open(Url(id)));
    }

    internal static string Url(string id)
    {
        return "https://steamcommunity.com/profiles/" + id;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void InNetbeast(string id, string name)
    {
        SteamProfilePage.Open(id, name);
    }
}

static class SteamProfilePage
{
    static WebDock dock;
    static WebView2 view;
    static string target;

    public static void Open(string id, string name)
    {
        bool fresh = dock == null || !dock.Alive;
        target = SteamProfile.Url(id);
        if (fresh)
        {
            var back = Color.FromArgb(27, 40, 56);
            var v = view = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = back,
                Visible = false,
            };
            var d = dock = new WebDock(
                "Steam profile",
                v,
                back,
                560,
                new Size(1000, 700),
                false,
                () => Settings.SteamChatDocked,
                on => Settings.SteamChatDocked = on
            );
            d.Inside = FriendsPanel.ChatPlace; // in the friends panel, like the chat; over the games only when the panel isn't showing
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
                MemoryUse.PageClosed("Steam profile");
            };
        }
        dock.Caption = "Steam profile" + (string.IsNullOrEmpty(name) || OnAir.Private ? "" : " \u2014 " + name);
        dock.Show();
        if (fresh)
            Start();
        else if (view.CoreWebView2 != null)
            view.CoreWebView2.Navigate(target);
    }

    static async void Start()
    {
        var d = dock;
        var v = view;
        bool bad = false;
        try
        {
            WebView2Files.PrepareLoader();
            v.Visible = true;
            await WebPages.Ready(v, "Steam");
            if (!d.Alive)
                return;
            var web = v.CoreWebView2;
            MemoryUse.PageOpened("Steam profile", web.BrowserProcessId);
            WebMemory.Add(() => d.Alive ? v.CoreWebView2 : null, () => d.Pane.Visible);
            web.NewWindowRequested += (o, e) =>
            {
                e.Handled = true;
                if (Ours(e.Uri))
                    web.Navigate(e.Uri);
                else
                    Outside(d, e.Uri);
            };
            web.NavigationStarting += (o, e) =>
            {
                if (e.Uri == "about:blank" || Ours(e.Uri))
                    return;
                e.Cancel = true;
                if (e.IsUserInitiated)
                    Outside(d, e.Uri);
            };
            web.SourceChanged += delegate
            {
                Uri u;
                if (Uri.TryCreate(web.Source, UriKind.Absolute, out u))
                    d.Pane.Title =
                        u.AbsolutePath.IndexOf("/login", StringComparison.OrdinalIgnoreCase) >= 0
                            ? "\uD83D\uDD12 " + u.Host + "  \u2014  Steam's own sign-in page; Netbeast doesn't see your password"
                            : "Steam profile";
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
                    d.Pane.Note = null;
                else if (
                    e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled
                    && e.WebErrorStatus != CoreWebView2WebErrorStatus.ConnectionAborted
                )
                    d.Pane.Title = "The profile didn't open. Check your internet and try again.";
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
        }
        catch (Exception x)
        {
            bad = true;
            SpotifyHost.ForgetEnv();
            SpotifyHost.Log("Steam profile couldn't open: " + x.GetType().Name + " " + x.HResult.ToString("X8") + ": " + x.Message);
        }
        if (bad && d.Alive)
        {
            var url = target;
            d.Quit();
            Program.Try(() => Program.Open(url));
        } // no WebView2 here: your browser instead
    }

    static bool Ours(string url)
    {
        return SteamChat.IsSteam(url) && url.IndexOf("/linkfilter", StringComparison.OrdinalIgnoreCase) < 0;
    }

    // "Message" on a profile opens the chat in Netbeast; anything that isn't Steam's goes to your browser
    static void Outside(WebDock d, string url)
    {
        var m = Regex.Match(url ?? "", @"^steam://friends/message/(\d{17})\b", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            d.Later(() => SteamChat.Open(m.Groups[1].Value, null));
            return;
        }
        Uri u;
        if (Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http"))
            Program.Try(() => Program.Open(u.AbsoluteUri));
    }
}
