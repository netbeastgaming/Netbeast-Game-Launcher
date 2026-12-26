// Netbeast - Discord's own approval page for "Link Discord", in a small window. It uses the same sign-in as Discord inside Netbeast, so one sign-in is
// enough for both: signed in there, it's one click on Authorize; not yet, and signing in here signs you in there too. Netbeast never sees the password.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// The question to Discord, and its answer. Only the holder of Verifier can use the answer
class DiscordAsk
{
    public const string Back = "http://127.0.0.1/callback"; // where Discord sends the answer: caught here, never really opened
    public readonly string Verifier = Random(48),
        State = Random(24);

    static string Random(int bytes)
    {
        var b = new byte[bytes];
        using (var r = new RNGCryptoServiceProvider())
            r.GetBytes(b);
        return Safe(b);
    }

    static string Safe(byte[] b)
    {
        return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static string Challenge(string verifier)
    {
        using (var h = SHA256.Create())
            return Safe(h.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
    }

    public string Url
    {
        get
        {
            return "https://discord.com/oauth2/authorize?client_id="
                + Uri.EscapeDataString(Discord.AppId)
                + "&state="
                + State
                + "&scope=openid%20sdk.social_layer_presence&response_type=code&code_challenge="
                + Challenge(Verifier)
                + "&code_challenge_method=S256&redirect_uri="
                + Uri.EscapeDataString(Back);
        }
    }

    public static bool IsBack(string url)
    {
        return url != null
            && (
                url == Back || url.StartsWith(Back + "?", StringComparison.Ordinal) || url.StartsWith(Back + "#", StringComparison.Ordinal)
            );
    }

    // The code in the answer; null when it wasn't approved, or isn't the answer to this question
    public string Code(string url)
    {
        int q = url.IndexOf('?');
        if (q < 0)
            return null;
        int end = url.IndexOf('#', q);
        var d = new Dictionary<string, string>();
        foreach (var p in (end < 0 ? url.Substring(q + 1) : url.Substring(q + 1, end - q - 1)).Split('&'))
        {
            int e = p.IndexOf('=');
            if (e > 0)
                d[p.Substring(0, e)] = Uri.UnescapeDataString(p.Substring(e + 1));
        }
        string code,
            state;
        return d.TryGetValue("state", out state) && state == State && d.TryGetValue("code", out code) && code != "" ? code : null;
    }
}

class DiscordLinkPage : Form, IWebWindow
{
    readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(30, 31, 34) };
    readonly DiscordAsk ask = new DiscordAsk();
    string code;
    bool answered,
        cant;

    DiscordLinkPage()
    {
        Text = "Link Discord";
        ClientSize = new Size(1000, 804);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(9.5f);
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new Size(Math.Min(Width, area.Width - 20), Math.Min(Height, area.Height - 20));
        MinimumSize = new Size(420, 420);
        Native.BlackTitleBar(this);
        Controls.Add(view);
        view.SizeChanged += delegate
        {
            Fit();
        };
        Controls.Add(
            new Label
            {
                Dock = DockStyle.Top,
                Height = 44,
                Padding = new Padding(14, 6, 14, 4),
                ForeColor = Color.Gainsboro,
                UseMnemonic = false,
                Text =
                    "This is Discord\u2019s own page. Sign in once and it counts for Discord inside Netbeast too. Netbeast never sees your password.",
            }
        );
        Shown += async delegate
        {
            try
            {
                WebView2Files.PrepareLoader();
                await WebPages.Ready(view, "Discord");
                if (IsDisposed)
                    return;
                var web = view.CoreWebView2;
                web.NavigationStarting += (o, e) =>
                {
                    if (DiscordAsk.IsBack(e.Uri))
                    {
                        e.Cancel = true;
                        if (answered)
                            return;
                        answered = true;
                        code = ask.Code(e.Uri);
                        BeginInvoke((Action)Close);
                        return;
                    }
                    if (e.Uri != "about:blank" && !DiscordChat.IsDiscord(e.Uri))
                    {
                        e.Cancel = true;
                        if (e.IsUserInitiated)
                            WebPages.Outside(e.Uri);
                    }
                };
                web.NewWindowRequested += (o, e) =>
                {
                    e.Handled = true;
                    WebPages.Outside(e.Uri);
                };
                web.LaunchingExternalUriScheme += (o, e) =>
                {
                    e.Cancel = true;
                }; // stay here, don't start the Discord app
                Fit();
                web.Navigate(ask.Url);
                Program.Try(() => view.Focus());
            }
            catch (Exception x)
            {
                if (IsDisposed)
                    return;
                cant = true;
                Program.Log(
                    "discord.log",
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  the page couldn't open here: " + x.GetType().Name
                );
                if (!(x is WebView2RuntimeNotFoundException))
                    SpotifyHost.ForgetEnv();
                Close();
            }
        };
    }

    // Discord's sign-in, with its QR code beside it, needs this much room: in a smaller window the page is shrunk to fit, so nothing is cut off
    internal static double Zoom(Size s)
    {
        return Math.Max(0.5, Math.Min(1.0, Math.Min(s.Width / 900.0, s.Height / 680.0)));
    }

    void Fit()
    {
        if (view.CoreWebView2 == null || WindowState == FormWindowState.Minimized)
            return;
        var z = Zoom(view.ClientSize);
        Program.Try(() =>
        {
            if (Math.Abs(view.ZoomFactor - z) > 0.01)
                view.ZoomFactor = z;
        });
    }

    // Links Discord. Where the page can't open in Netbeast (no WebView2), it opens in the browser instead
    public static void Link(IWin32Window owner)
    {
        try
        {
            if (Run(owner))
                return;
        }
        catch { }
        DiscordLink.Link();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool Run(IWin32Window owner)
    {
        using (var f = new DiscordLinkPage())
        {
            f.ShowDialog(owner);
            if (f.cant)
                return false;
            DiscordChat.SignedInElsewhere();
            if (f.code != null)
                DiscordLink.Link(f.code, f.ask.Verifier, DiscordAsk.Back);
            else if (f.answered)
                DiscordLink.NotApproved();
            return true;
        }
    }
}
