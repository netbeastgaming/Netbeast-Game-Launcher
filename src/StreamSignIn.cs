// Netbeast - connecting Twitch, Kick and YouTube
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// Signing in with a code (Twitch at twitch.tv/activate, YouTube at google.com/device): shows the code and waits for approval
class CodeConnect : Form
{
    readonly string platform;
    readonly Func<TwitchStream.DeviceCode> begin;
    readonly Func<TwitchStream.DeviceCode, string> poll;
    readonly Label code = new Label
    {
        Location = new Point(24, 112),
        Size = new Size(412, 56),
        TextAlign = ContentAlignment.MiddleCenter,
        Font = new Font("Consolas", 26, FontStyle.Bold),
        BackColor = Theme.PanelHi,
        ForeColor = Color.White,
    };
    readonly Label state = new Label
    {
        Location = new Point(24, 224),
        Size = new Size(412, 40),
        ForeColor = Theme.Dim,
    };
    readonly Button open;
    TwitchStream.DeviceCode device;
    volatile bool closing;
    public bool Done,
        OwnKeys,
        WrongClientType;

    CodeConnect(
        string platform,
        string site,
        string fallbackPage,
        string why,
        Func<TwitchStream.DeviceCode> begin,
        Func<TwitchStream.DeviceCode, string> poll,
        bool legal
    )
    {
        this.platform = platform;
        this.begin = begin;
        this.poll = poll;
        Text = "Connect " + platform;
        ClientSize = new Size(460, 320);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Native.BlackTitleBar(this);
        Controls.Add(
            new Label
            {
                Text = "Connect Netbeast to your " + platform + " channel",
                Location = new Point(24, 20),
                AutoSize = true,
                Font = Theme.Font(13, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text = "Open " + site + ", sign in if asked, and enter this code. " + why,
                Location = new Point(24, 50),
                Size = new Size(412, 58),
                ForeColor = Color.Gainsboro,
            }
        );
        code.Text = "\u2026";
        open = Theme.FlatButton("Open " + site, 240, 36);
        open.TextAlign = ContentAlignment.MiddleCenter;
        open.Padding = Padding.Empty;
        open.BackColor = Theme.Accent;
        open.Location = new Point(24, 178);
        open.Enabled = false;
        open.Click += delegate
        {
            if (device != null)
                Program.Try(() => Program.Open(device.Uri != "" ? device.Uri : fallbackPage));
        };
        var copy = Theme.FlatButton("Copy code", 110, 36);
        copy.TextAlign = ContentAlignment.MiddleCenter;
        copy.Padding = Padding.Empty;
        copy.BackColor = Theme.PanelHi;
        copy.Location = new Point(272, 178);
        copy.Click += delegate
        {
            if (device != null)
                Program.Try(() => Clipboard.SetText(device.User));
        };
        var own = new LinkLabel
        {
            Text = "Use my own app keys instead",
            AutoSize = true,
            Location = new Point(24, 278),
            LinkColor = Theme.Dim,
            ActiveLinkColor = Color.White,
        };
        own.LinkClicked += delegate
        {
            OwnKeys = true;
            Close();
        };
        var cancel = Theme.FlatButton("Cancel", 100, 36);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(336, 268);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        Controls.AddRange(new Control[] { code, open, copy, state, own, cancel });
        if (legal)
        { // YouTube's rules: say that connecting means agreeing to its terms, and link the privacy policies
            ClientSize = new Size(460, 370);
            own.Top += 50;
            cancel.Top += 50;
            Controls.Add(YouTubeStream.LegalLinks(new Point(24, 270), 412));
        }
        state.Text = "Getting a code from " + platform + "\u2026";
        Shown += delegate
        {
            Start();
        };
        FormClosing += delegate
        {
            closing = true;
        };
    }

    void Start()
    {
        new Thread(() =>
        {
            try
            {
                device = begin();
            }
            catch (NotSupportedException)
            { // the built-in app can't use codes; the caller signs in through the browser instead
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    WrongClientType = true;
                                    Close();
                                }
                            )
                        )
                );
                return;
            }
            catch (Exception x)
            {
                Show(platform + " didn't give a code: " + x.Message);
                return;
            }
            Program.Try(
                () =>
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                code.Text = device.User;
                                open.Enabled = true;
                                state.Text = "Waiting for you to enter the code on " + platform + "\u2026";
                            }
                        )
                    )
            );
            var until = DateTime.UtcNow.AddSeconds(device.ExpiresIn);
            while (!closing && DateTime.UtcNow < until)
            {
                Thread.Sleep(device.Interval * 1000);
                if (closing)
                    return;
                string result;
                try
                {
                    result = poll(device);
                }
                catch (Exception x)
                {
                    result = x.Message;
                }
                if (result == null)
                    continue;
                if (result == "")
                {
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        Done = true;
                                        DialogResult = DialogResult.OK;
                                        Close();
                                    }
                                )
                            )
                    );
                    return;
                }
                Show(result);
                return;
            }
            if (!closing)
                Show("The code expired. Close this and click Connect again.");
        })
        {
            IsBackground = true,
        }.Start();
    }

    void Show(string message)
    {
        Program.Try(() => BeginInvoke((Action)(() => state.Text = message)));
    }

    // Done, or the person chose their own keys (ownKeys), or the app needs the browser instead (wrongType)
    public static bool Run(
        IWin32Window owner,
        string platform,
        string site,
        string fallbackPage,
        string why,
        Func<TwitchStream.DeviceCode> begin,
        Func<TwitchStream.DeviceCode, string> poll,
        out bool ownKeys,
        out bool wrongType,
        bool legal = false
    )
    {
        using (var f = new CodeConnect(platform, site, fallbackPage, why, begin, poll, legal))
        {
            f.ShowDialog(owner);
            ownKeys = f.OwnKeys;
            wrongType = f.WrongClientType;
            return f.Done;
        }
    }
}

static class TwitchConnect
{
    public static bool Run(IWin32Window owner, string clientId)
    {
        bool own;
        return Run(owner, clientId, out own);
    }

    public static bool Run(IWin32Window owner, string clientId, out bool ownKeys)
    {
        bool wrong;
        return CodeConnect.Run(
            owner,
            "Twitch",
            "twitch.tv/activate",
            "https://www.twitch.tv/activate",
            "Netbeast only asks to change your stream title and category.",
            () => TwitchStream.Begin(clientId),
            d => TwitchStream.Poll(clientId, d),
            out ownKeys,
            out wrong
        );
    }
}

static class BrowserSignIn
{
    public const int Port = 51888;

    static string Base64Url(byte[] b)
    {
        return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static string NewVerifier()
    {
        var b = new byte[48];
        using (var r = RandomNumberGenerator.Create())
            r.GetBytes(b);
        return Base64Url(b);
    }

    public static string Challenge(string verifier)
    {
        using (var sha = SHA256.Create())
            return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
    }

    // Opens the sign-in page and waits (up to 5 minutes) for the browser to come back to http://localhost:51888/callback
    public static string WaitForCode(string authorizeUrl, string state, Func<bool> cancelled)
    {
        var listeners = new List<System.Net.Sockets.TcpListener>();
        foreach (var ip in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
            try
            {
                var l = new System.Net.Sockets.TcpListener(ip, Port);
                l.Start();
                listeners.Add(l);
            }
            catch { }
        if (listeners.Count == 0)
            throw new IOException(
                "Port " + Port + " on this PC is busy, so the sign-in can't come back to Netbeast. Close whatever uses it and try again."
            );
        try
        {
            Program.Open(authorizeUrl);
            var until = DateTime.UtcNow.AddMinutes(5);
            while (DateTime.UtcNow < until && !cancelled())
            {
                foreach (var l in listeners)
                {
                    if (!l.Pending())
                        continue;
                    using (var client = l.AcceptTcpClient())
                    using (var stream = client.GetStream())
                    {
                        stream.ReadTimeout = 5000;
                        var buf = new byte[8192];
                        int n = stream.Read(buf, 0, buf.Length);
                        var request = Encoding.ASCII.GetString(buf, 0, Math.Max(0, n));
                        var target = Regex.Match(request, @"^GET\s+(\S+)").Groups[1].Value;
                        var query = target.Contains("?") ? target.Substring(target.IndexOf('?') + 1) : "";
                        var args = query
                            .Split('&')
                            .Select(p => p.Split(new[] { '=' }, 2))
                            .Where(p => p.Length == 2)
                            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
                        string code,
                            error,
                            got;
                        args.TryGetValue("code", out code);
                        args.TryGetValue("error", out error);
                        args.TryGetValue("state", out got);
                        bool ok = code != null && got == state;
                        var page =
                            "<!doctype html><meta charset=utf-8><body style='background:#0b0c12;color:#fff;font:18px Segoe UI,sans-serif;text-align:center;padding-top:15vh'><h2>"
                            + (
                                ok
                                    ? "Netbeast is connected. You can close this tab."
                                    : "Sign-in didn't finish" + (error != null ? ": " + WebUtility.HtmlEncode(error) : ".")
                            )
                            + "</h2></body>";
                        var bytes = Encoding.UTF8.GetBytes(
                            "HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nConnection: close\r\nContent-Length: "
                                + Encoding.UTF8.GetByteCount(page)
                                + "\r\n\r\n"
                                + page
                        );
                        stream.Write(bytes, 0, bytes.Length);
                        if (target.StartsWith("/favicon"))
                            continue;
                        if (ok)
                            return code;
                        if (error != null || code != null)
                            throw new InvalidOperationException(
                                error != null ? "The sign-in was cancelled (" + error + ")." : "The sign-in reply didn't match. Try again."
                            );
                    }
                }
                Thread.Sleep(150);
            }
            throw new TimeoutException("The sign-in wasn't finished in time.");
        }
        finally
        {
            foreach (var l in listeners)
                Program.Try(l.Stop);
        }
    }

    public static string Post(string url, string form)
    {
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded";
            try
            {
                return w.UploadString(url, form);
            }
            catch (WebException x)
            {
                string body = "";
                try
                {
                    using (var r = new StreamReader(x.Response.GetResponseStream()))
                        body = r.ReadToEnd();
                }
                catch { }
                throw new WebException((body != "" ? body : x.Message), x, x.Status, x.Response);
            }
        }
    }

    public static string Form(params string[] kv)
    {
        var sb = new StringBuilder();
        for (int i = 0; i + 1 < kv.Length; i += 2)
        {
            if (sb.Length > 0)
                sb.Append('&');
            sb.Append(kv[i]).Append('=').Append(Uri.EscapeDataString(kv[i + 1] ?? ""));
        }
        return sb.ToString();
    }
}

// Asks for the app keys a platform needs, with how to get them
class PlatformKeys : Form
{
    readonly TextBox id = new TextBox(),
        secret = new TextBox();
    public string Id
    {
        get { return id.Text.Trim(); }
    }
    public string Secret
    {
        get { return secret.Text.Trim(); }
    }

    public PlatformKeys(string platform)
    {
        bool needsSecret = platform != "Twitch";
        Text = "Connect " + platform;
        ClientSize = new Size(500, needsSecret ? 420 : 360);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Native.BlackTitleBar(this);
        string steps,
            page;
        if (platform == "Twitch")
        {
            page = TwitchStream.AppsPage;
            steps =
                "1. Open Twitch's developer console and sign in.\r\n2. Register Your Application: any name, OAuth Redirect URL http://localhost, Category Application Integration, Client Type Public.\r\n3. Open it with Manage and copy the Client ID here.\r\n\r\nNo secret needed: you'll enter a code on twitch.tv/activate.";
            id.Text = TwitchStream.SavedClientId;
        }
        else if (platform == "Kick")
        {
            page = KickStream.AppsPage;
            steps =
                "1. On kick.com open Settings \u2192 Developer and create an app.\r\n2. Redirect URL: "
                + KickStream.Redirect
                + "\r\n3. Tick the scopes for reading your user and reading and writing your channel.\r\n4. Copy the Client ID and Client Secret here.\r\n\r\nYour browser then opens Kick to approve Netbeast.";
            id.Text = StreamAccounts.Get("kick.id");
            secret.Text = StreamAccounts.Get("kick.secret");
        }
        else
        {
            page = YouTubeStream.ConsolePage;
            steps =
                "1. In Google Cloud Console make a project and turn on \u201CYouTube Data API v3\u201D.\r\n2. Set up the OAuth consent screen (External) and add your Google account as a test user.\r\n3. Credentials \u2192 Create OAuth client ID \u2192 Desktop app.\r\n4. Copy the Client ID and Client Secret here.\r\n\r\nYour browser then opens Google to approve Netbeast.";
            id.Text = StreamAccounts.Get("yt.id");
            secret.Text = StreamAccounts.Get("yt.secret");
        }
        Controls.Add(
            new Label
            {
                Text = "Connect " + platform,
                Location = new Point(24, 18),
                AutoSize = true,
                Font = Theme.Font(13, FontStyle.Bold),
            }
        );
        Controls.Add(
            new TextBox
            {
                Text = steps,
                Location = new Point(24, 52),
                Size = new Size(452, 150),
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Bg,
                ForeColor = Color.Gainsboro,
                TabStop = false,
            }
        );
        var link = new LinkLabel
        {
            Text = "Open the developer page",
            AutoSize = true,
            Location = new Point(24, 208),
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
        };
        link.LinkClicked += delegate
        {
            Program.Try(() => Program.Open(page));
        };
        Controls.Add(link);
        Controls.Add(
            new Label
            {
                Text = "Client ID",
                AutoSize = true,
                Location = new Point(24, 240),
                ForeColor = Theme.Dim,
            }
        );
        id.SetBounds(24, 262, 452, 26);
        id.BackColor = Theme.PanelHi;
        id.ForeColor = Color.White;
        id.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(id);
        int y = 300;
        if (needsSecret)
        {
            Controls.Add(
                new Label
                {
                    Text = "Client Secret",
                    AutoSize = true,
                    Location = new Point(24, y),
                    ForeColor = Theme.Dim,
                }
            );
            secret.SetBounds(24, y + 22, 452, 26);
            secret.BackColor = Theme.PanelHi;
            secret.ForeColor = Color.White;
            secret.BorderStyle = BorderStyle.FixedSingle;
            secret.UseSystemPasswordChar = true;
            Controls.Add(secret);
            y += 60;
        }
        var ok = Theme.FlatButton("Connect", 120, 36);
        ok.TextAlign = ContentAlignment.MiddleCenter;
        ok.Padding = Padding.Empty;
        ok.BackColor = Theme.Accent;
        ok.Location = new Point(240, y);
        var cancel = Theme.FlatButton("Cancel", 110, 36);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(366, y);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        AcceptButton = ok;
        ok.Click += delegate
        {
            if (Id == "" || (needsSecret && Secret == ""))
            {
                MessageBox.Show(this, needsSecret ? "Enter both the Client ID and the Client Secret." : "Enter the Client ID.", Text);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(ok);
        Controls.Add(cancel);
    }
}

// Waits while the person approves Netbeast in their browser (Kick and YouTube)
class BrowserWait : Form
{
    readonly Label state = new Label
    {
        Location = new Point(24, 60),
        Size = new Size(392, 70),
        ForeColor = Color.Gainsboro,
    };
    volatile bool cancelled;

    public BrowserWait(string platform, string id, string secret)
    {
        Text = "Connect " + platform;
        ClientSize = new Size(440, 190);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Native.BlackTitleBar(this);
        Controls.Add(
            new Label
            {
                Text = "Finish signing in in your browser",
                Location = new Point(24, 20),
                AutoSize = true,
                Font = Theme.Font(13, FontStyle.Bold),
            }
        );
        state.Text = "Your browser is opening " + platform + ". Approve Netbeast there and come back here.";
        var cancel = Theme.FlatButton("Cancel", 110, 36);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(306, 138);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        Controls.Add(state);
        Controls.Add(cancel);
        if (platform == "YouTube")
        {
            ClientSize = new Size(440, 236);
            cancel.Top += 46;
            Controls.Add(YouTubeStream.LegalLinks(new Point(24, 134), 392));
        }
        FormClosing += delegate
        {
            cancelled = true;
        };
        Shown += delegate
        {
            new Thread(() =>
            {
                string problem = null;
                try
                {
                    if (platform == "Kick")
                        KickStream.SignIn(id, secret, () => cancelled);
                    else
                        YouTubeStream.SignIn(id, secret, () => cancelled);
                }
                catch (Exception x)
                {
                    problem = x.Message;
                }
                if (cancelled)
                    return;
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (problem == null)
                                    {
                                        DialogResult = DialogResult.OK;
                                        Close();
                                    }
                                    else
                                        state.Text = "Couldn't connect: " + problem;
                                }
                            )
                        )
                );
            })
            {
                IsBackground = true,
            }.Start();
        };
    }
}
