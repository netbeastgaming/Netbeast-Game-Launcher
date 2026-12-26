// Netbeast - starting Epic games without the Epic Games Launcher.
// Games marked as playable offline start straight from their program file. Games that need online
// sign-in get a one-time launch code from the person's own Epic account, the way the Epic launcher
// (and open-source clients like Legendary) do. Anything that can't start this way falls back to the launcher.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static class EpicAccount
{
    // the Epic launcher's public client id and secret (the same ones open-source Epic clients use)
    const string ClientId = "34a02cf8f4414e29b15921876da36f9a",
        ClientSecret = "daafbccc737745039dffe53d94fc76cf";
    const string OAuth = "https://account-public-service-prod03.ol.epicgames.com/account/api/oauth/";
    const string Ownership =
        "https://ecommerceintegration-public-service-ecomprod02.ol.epicgames.com/ecommerceintegration/api/public/platforms/EPIC/identities/";
    internal const string Agent = "UELauncher/11.0.1-14907503+++Portal+Release-Live Windows/10.0.19041.1.256.64bit";
    static readonly string file = Path.Combine(Program.DataDir, "epic-account.dat");
    static readonly object gate = new object();
    static string refresh;
    static volatile bool loaded;
    public static string DisplayName = "",
        AccountId = "";

    public static string LoginUrl
    {
        get
        {
            return "https://www.epicgames.com/id/login?redirectUrl="
                + Uri.EscapeDataString("https://www.epicgames.com/id/api/redirect?clientId=" + ClientId + "&responseType=code");
        }
    }

    public static bool SignedIn
    {
        get
        {
            Load();
            return refresh != null;
        }
    }

    // The sign-in is stored encrypted for this Windows user only
    // Read once. With a lock of its own: whoever only asks "signed in?" never waits for a conversation with the server
    static readonly object reading = new object();

    static void Load()
    {
        if (loaded)
            return;
        lock (reading)
            if (!loaded)
                try
                {
                    ReadSaved();
                }
                finally
                {
                    loaded = true;
                }
    }

    static void ReadSaved()
    {
        try
        {
            if (!File.Exists(file))
                return;
            var p = Encoding.UTF8.GetString(Secret.Unprotect(File.ReadAllBytes(file))).Split('\n');
            if (p.Length >= 3 && p[0] != "")
            {
                refresh = p[0];
                AccountId = p[1];
                DisplayName = p[2];
            }
        }
        catch
        {
            refresh = null;
        }
    }

    static void Save()
    {
        var data = Encoding.UTF8.GetBytes(refresh + "\n" + AccountId + "\n" + DisplayName);
        File.WriteAllBytes(file, Secret.Protect(data));
    }

    public static void SignOut()
    {
        lock (gate)
        {
            loaded = true;
            refresh = null;
            AccountId = DisplayName = "";
            Program.Try(() => File.Delete(file));
        }
        StoreOwned.Forget("Epic");
    }

    static WebClient Client(string accessToken)
    {
        var w = Web.Client();
        w.Headers[HttpRequestHeader.UserAgent] = Agent;
        w.Headers[HttpRequestHeader.Authorization] =
            accessToken != null
                ? "bearer " + accessToken
                : "basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes(ClientId + ":" + ClientSecret));
        return w;
    }

    // Asks Epic for a session; returns the access token and stores the new refresh token
    static string Token(string grant, string field, string value)
    {
        var form = new NameValueCollection
        {
            { "grant_type", grant },
            { field, value },
            { "token_type", "eg1" },
        };
        string json;
        using (var w = Client(null))
            json = Encoding.UTF8.GetString(w.UploadValues(OAuth + "token", form));
        var access = Json.Text(json, "access_token");
        if (access == "" || Json.Text(json, "refresh_token") == "")
            throw new Exception("Epic didn't accept the sign-in.");
        refresh = Json.Text(json, "refresh_token");
        AccountId = Json.Text(json, "account_id");
        var name = Json.Text(json, "displayName");
        if (name != "")
            DisplayName = name;
        Save();
        return access;
    }

    // A session for one job (Epic's cloud saves)
    internal static Func<string> Session = () =>
    {
        lock (gate)
        {
            Load();
            if (refresh == null)
                throw new Exception("Sign in to Epic in Settings first.");
            return Token("refresh_token", "refresh_token", refresh);
        }
    };

    public static string Access()
    {
        return Session();
    }

    // Accepts the whole text from Epic's page, or just the code
    public static string ExtractCode(string pasted)
    {
        var t = (pasted ?? "").Trim();
        var c = Json.Text(t, "authorizationCode");
        if (c != "")
            return c;
        var m = Regex.Match(t, "\\b[0-9a-fA-F]{32}\\b");
        return m.Success ? m.Value : t.Trim('"', ' ');
    }

    public static void SignIn(string pasted)
    {
        var code = ExtractCode(pasted);
        if (code == "")
            throw new Exception("Paste the text from Epic's page first.");
        lock (gate)
        {
            loaded = true;
            try
            {
                Token("authorization_code", "code", code);
            }
            catch (WebException)
            {
                throw new Exception(
                    "Epic didn't accept that code. Codes only work once and expire after a few minutes, so open the sign-in page again and paste the new one."
                );
            }
        }
    }

    // Catalog details (title, pictures) for games in the person's library; found(item id, details) is called for each one.
    // Each entry: catalog namespace, item id
    public static void Catalog(List<string[]> games, Action<string, object> found)
    {
        lock (gate)
        {
            Load();
            if (refresh == null)
                return;
            string access;
            try
            {
                access = Token("refresh_token", "refresh_token", refresh);
            }
            catch
            {
                return;
            } // (an expired sign-in is reported when a game is started)
            foreach (var g in games)
                Program.Try(() =>
                {
                    using (var w = Client(access))
                    {
                        var all =
                            Json.Parse(
                                w.DownloadString(
                                    "https://catalog-public-service-prod06.ol.epicgames.com/catalog/api/shared/namespace/"
                                        + Uri.EscapeDataString(g[0])
                                        + "/bulk/items?id="
                                        + Uri.EscapeDataString(g[1])
                                        + "&includeDLCDetails=false&includeMainGameDetails=false&country=US&locale=en"
                                )
                            ) as Dictionary<string, object>;
                        object item;
                        if (all != null && all.TryGetValue(g[1], out item))
                            found(g[1], item);
                    }
                });
        }
    }

    // Everything in the person's library that can be installed (add-ons included; Unreal Engine's own things left out)
    public static List<StoreOwned.Own> Library()
    {
        lock (gate)
        {
            Load();
            var o = new List<StoreOwned.Own>();
            if (refresh == null)
                return o;
            string json;
            using (var w = Client(Token("refresh_token", "refresh_token", refresh)))
                json = w.DownloadString(Assets);
            foreach (var a in Json.Parse(json) as List<object> ?? new List<object>())
            {
                var app = Json.At(a, "appName") as string;
                var ns = Json.At(a, "namespace") as string;
                var item = Json.At(a, "catalogItemId") as string;
                if (!string.IsNullOrEmpty(app) && !string.IsNullOrEmpty(ns) && !string.IsNullOrEmpty(item) && ns != "ue")
                    o.Add(
                        new StoreOwned.Own
                        {
                            Id = app,
                            Ns = ns,
                            Item = item,
                        }
                    );
            }
            return o;
        }
    }

    const string Assets = "https://launcher-public-service-prod06.ol.epicgames.com/launcher/api/public/assets/Windows?label=Live";

    // The newest version of everything in the person's library: app name -> version
    public static Dictionary<string, string> Newest()
    {
        lock (gate)
        {
            Load();
            var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (refresh == null)
                return o;
            string json;
            using (var w = Client(Token("refresh_token", "refresh_token", refresh)))
                json = w.DownloadString(Assets);
            var list = Json.Parse(json) as List<object>;
            if (list != null)
                foreach (var a in list)
                {
                    var app = Json.At(a, "appName") as string;
                    var v = Json.At(a, "buildVersion") as string;
                    if (!string.IsNullOrEmpty(app) && !string.IsNullOrEmpty(v))
                        o[app] = v;
                }
            return o;
        }
    }

    // The newest file list of a game you own, and the servers its pieces are on
    static string Lists =
        "https://launcher-public-service-prod06.ol.epicgames.com/launcher/api/public/assets/v2/platform/Windows/namespace/";

    public static byte[] FileList(string ns, string item, string app, List<string> bases)
    {
        string json;
        lock (gate)
        {
            Load();
            if (refresh == null)
                throw new Exception("Sign in to Epic in Settings first.");
            try
            {
                using (var w = Client(Token("refresh_token", "refresh_token", refresh)))
                    json = w.DownloadString(
                        Lists
                            + Uri.EscapeDataString(ns)
                            + "/catalogItem/"
                            + Uri.EscapeDataString(item)
                            + "/app/"
                            + Uri.EscapeDataString(app)
                            + "/label/Live"
                    );
            }
            catch (WebException x)
            {
                var r = x.Response as HttpWebResponse;
                if (r == null)
                    throw new Exception("Couldn't reach Epic. Check your internet connection.");
                throw new NotSupportedException("Epic only lets its own launcher install this game (" + (int)r.StatusCode + ").");
            }
        }
        var e = (Json.At(Json.Parse(json), "elements") as List<object> ?? new List<object>()).FirstOrDefault();
        byte[] got = null;
        Exception last = null;
        var sum = Json.At(e, "hash") as string ?? "";
        foreach (var m in Json.At(e, "manifests") as List<object> ?? new List<object>())
        {
            var uri = Json.At(m, "uri") as string ?? "";
            if (!uri.StartsWith("http"))
                continue;
            int cut = uri.LastIndexOf('/');
            var q = string.Join(
                "&",
                (Json.At(m, "queryParams") as List<object> ?? new List<object>())
                    .Select(p => (Json.At(p, "name") as string) + "=" + (Json.At(p, "value") as string))
                    .ToArray()
            );
            if (!bases.Contains(uri.Substring(0, cut)))
                bases.Add(uri.Substring(0, cut));
            if (q != "")
                bases.Add(uri.Substring(0, cut) + "?" + q);
            if (got == null)
                try
                {
                    var b = Web.Bytes(uri + (q != "" ? "?" + q : ""));
                    using (var sha = SHA1.Create())
                        if (
                            sum == ""
                            || BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").Equals(sum, StringComparison.OrdinalIgnoreCase)
                        )
                            got = b;
                }
                catch (Exception x)
                {
                    last = x;
                }
        }
        if (got == null)
            throw new NotSupportedException(
                "Epic didn't hand over this game's file list" + (last != null ? " (" + last.Message + ")." : ".")
            );
        var plain = bases.OrderBy(b => b.Contains("?") ? 1 : 0).ToList();
        bases.Clear();
        bases.AddRange(plain);
        return got;
    }

    // Does it need a proof of ownership, and may it start offline? From Epic's own details of the game, for one without an install record. False: couldn't ask
    // The add-ons you own for a game that come with files of their own. (Others are only a permission: those work by themselves)
    static readonly Dictionary<string, List<EpicAddon>> addons = new Dictionary<string, List<EpicAddon>>();

    public static List<EpicAddon> Addons(Game g)
    {
        List<EpicAddon> o;
        lock (addons)
            if (addons.TryGetValue(g.EpicItem ?? "", out o))
                return o;
        if (string.IsNullOrEmpty(g.EpicNs) || string.IsNullOrEmpty(g.EpicItem))
            return new List<EpicAddon>();
        var owned = Library();
        lock (gate)
        {
            Load();
            if (refresh == null)
                return new List<EpicAddon>();
            using (var w = Client(Token("refresh_token", "refresh_token", refresh)))
            {
                var all =
                    Json.Parse(
                        w.DownloadString(
                            "https://catalog-public-service-prod06.ol.epicgames.com/catalog/api/shared/namespace/"
                                + Uri.EscapeDataString(g.EpicNs)
                                + "/bulk/items?id="
                                + Uri.EscapeDataString(g.EpicItem)
                                + "&includeDLCDetails=true&includeMainGameDetails=false&country=US&locale=en"
                        )
                    ) as Dictionary<string, object>;
                object item;
                o = Addons(all != null && all.TryGetValue(g.EpicItem, out item) ? item : null, owned);
            }
        }
        lock (addons)
            addons[g.EpicItem] = o;
        return o;
    }

    internal static List<EpicAddon> Addons(object item, List<StoreOwned.Own> owned)
    {
        var o = new List<EpicAddon>();
        foreach (var d in Json.At(item, "dlcItemList") as List<object> ?? new List<object>())
        {
            var id = Json.At(d, "id") as string ?? "";
            var own = owned.FirstOrDefault(x => x.Item == id);
            if (own != null && !o.Any(x => x.App == own.Id))
                o.Add(
                    new EpicAddon
                    {
                        App = own.Id,
                        Ns = own.Ns,
                        Item = own.Item,
                        Name = Json.At(d, "title") as string ?? own.Id,
                    }
                );
        }
        return o.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // "The EA App" and the like: sold by Epic, but installed by someone else's launcher. "": Epic's own
    public static string ManagedBy(Game g)
    {
        string by = "";
        Catalog(
            new List<string[]> { new[] { g.EpicNs, g.EpicItem } },
            (id, item) =>
                by = Convert.ToString(Json.At(item, "customAttributes.ThirdPartyManagedApp.value"), CultureInfo.InvariantCulture) ?? ""
        );
        return by;
    }

    static readonly Dictionary<string, bool[]> rules = new Dictionary<string, bool[]>();

    public static bool Rules(Game g)
    {
        if (string.IsNullOrEmpty(g.EpicNs) || string.IsNullOrEmpty(g.EpicItem))
            return false;
        bool[] r;
        lock (rules)
            rules.TryGetValue(g.EpicItem, out r);
        if (r == null)
        {
            Catalog(new List<string[]> { new[] { g.EpicNs, g.EpicItem } }, (id, item) => r = Rules(item));
            if (r == null)
                return false;
            lock (rules)
                rules[g.EpicItem] = r;
        }
        g.EpicOwnership = r[0];
        g.EpicOffline = r[1];
        return true;
    }

    internal static bool[] Rules(object item)
    {
        Func<string, string> at = k => Convert.ToString(Json.At(item, "customAttributes." + k + ".value"), CultureInfo.InvariantCulture);
        return new[]
        {
            at("OwnershipToken").Equals("true", StringComparison.OrdinalIgnoreCase),
            !at("CanRunOffline").Equals("false", StringComparison.OrdinalIgnoreCase),
        };
    }

    // A one-time code that tells the game who's playing, and the ownership token file if the game needs one
    public static string LaunchCode(string ns, string item, bool needsOwnership, out string ownershipFile)
    {
        ownershipFile = null;
        lock (gate)
        {
            Load();
            if (refresh == null)
                throw new InvalidOperationException("Not signed in to Epic.");
            string access;
            try
            {
                access = Token("refresh_token", "refresh_token", refresh);
            }
            catch (WebException x)
            {
                var r = x.Response as HttpWebResponse;
                if (r != null && ((int)r.StatusCode == 400 || (int)r.StatusCode == 401))
                {
                    refresh = null;
                    Program.Try(() => File.Delete(file));
                    throw new Exception("Your Epic sign-in has expired. Sign in again in Settings > Epic Games.");
                }
                throw new Exception("Couldn't reach Epic (" + x.Message + ").");
            }
            string code;
            using (var w = Client(access))
                code = Json.Text(w.DownloadString(OAuth + "exchange"), "code");
            if (code == "")
                throw new Exception("Epic didn't give a launch code.");
            if (needsOwnership && !string.IsNullOrEmpty(ns) && !string.IsNullOrEmpty(item))
            {
                byte[] token;
                using (var w = Client(access))
                    token = w.UploadValues(
                        Ownership + AccountId + "/ownershipToken",
                        new NameValueCollection { { "nsCatalogItemId", ns + ":" + item } }
                    );
                ownershipFile = Path.Combine(Path.GetTempPath(), "netbeast-" + ns + item + ".ovt");
                File.WriteAllBytes(ownershipFile, token);
            }
            return code;
        }
    }
}

static class EpicLaunch
{
    public static bool CanTry(Game g)
    {
        return g.Store == "Epic"
            && (!Program.Linux || LinuxGames.Has(g))
            && Settings.EpicDirect
            && !string.IsNullOrEmpty(g.EpicExe)
            && !g.AppId.Equals("Fortnite", StringComparison.OrdinalIgnoreCase)
            && File.Exists(g.EpicExe);
    }

    static string Arg(string a)
    {
        return a.IndexOf(' ') >= 0 ? "\"" + a + "\"" : a;
    }

    // The program and options to start the game directly, or null (with a reason) to use the Epic launcher
    public static ProcessStartInfo Prepare(Game g, out string reason)
    {
        reason = null;
        string code = "",
            ownershipFile = null;
        bool online = false;
        if (EpicAccount.SignedIn && string.IsNullOrEmpty(g.EpicFile))
            EpicAccount.Rules(g);
        if (EpicAccount.SignedIn)
        {
            try
            {
                code = EpicAccount.LaunchCode(g.EpicNs, g.EpicItem, g.EpicOwnership, out ownershipFile);
                online = true;
            }
            catch (Exception x)
            {
                reason = x.Message;
            }
        }
        if (!online && (!g.EpicOffline || g.EpicOwnership))
        {
            if (reason == null)
                reason = g.Name + " needs online sign-in. Sign in to Epic in Settings to start it without the Epic launcher.";
            return null;
        }
        var args = new List<string>();
        if (!string.IsNullOrEmpty(g.EpicCommand))
            args.Add(g.EpicCommand.Trim());
        args.Add("-AUTH_LOGIN=unused");
        args.Add("-AUTH_PASSWORD=" + code);
        args.Add("-AUTH_TYPE=exchangecode");
        args.Add(Arg("-epicapp=" + g.AppId));
        args.Add("-epicenv=Prod");
        if (ownershipFile != null)
            args.Add(Program.Linux ? "\"-epicovt=" + LinuxGames.Windows(ownershipFile) + "\"" : Arg("-epicovt=" + ownershipFile));
        args.Add("-EpicPortal");
        if (online)
        {
            args.Add(Arg("-epicusername=" + EpicAccount.DisplayName));
            args.Add("-epicuserid=" + EpicAccount.AccountId);
        }
        string lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (string.IsNullOrEmpty(lang) || lang == "iv")
            lang = "en";
        args.Add("-epiclocale=" + lang);
        if (!string.IsNullOrEmpty(g.EpicNs))
            args.Add(Arg("-epicsandboxid=" + g.EpicNs));
        return new ProcessStartInfo(g.EpicExe, string.Join(" ", args.ToArray()))
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(g.EpicExe),
        };
    }
}

// The window for signing in to Epic
class EpicSignIn : Form
{
    readonly TextBox box = new TextBox
    {
        Multiline = true,
        BorderStyle = BorderStyle.FixedSingle,
        ScrollBars = ScrollBars.Vertical,
        Font = Theme.Font(10),
    };
    readonly Label error = new Label
    {
        AutoSize = false,
        ForeColor = Color.FromArgb(255, 120, 120),
        Font = Theme.Font(9),
    };
    readonly Button signIn;

    EpicSignIn()
    {
        Text = "Sign in to Epic Games";
        ClientSize = new Size(560, 440);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        Controls.Add(
            new Label
            {
                Text = "Sign in to Epic Games",
                Location = new Point(24, 18),
                AutoSize = true,
                Font = Theme.Font(16, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text =
                    "1.  Open Epic's sign-in page and sign in.\n2.  Epic then shows a short page of text containing \u201CauthorizationCode\u201D.\n3.  Copy all of it, paste it below, and click Sign in.",
                Location = new Point(24, 60),
                Size = new Size(512, 66),
                ForeColor = Color.Gainsboro,
            }
        );
        var open = Theme.FlatButton("Open Epic's sign-in page", 220, 36);
        open.TextAlign = ContentAlignment.MiddleCenter;
        open.Padding = Padding.Empty;
        open.BackColor = Theme.PanelHi;
        open.Location = new Point(24, 132);
        open.Click += delegate
        {
            Program.Try(() => Program.Open(EpicAccount.LoginUrl));
        };
        Controls.Add(open);
        box.Location = new Point(24, 184);
        box.Size = new Size(512, 120);
        box.BackColor = Theme.PanelHi;
        box.ForeColor = Color.White;
        Controls.Add(box);
        error.Location = new Point(24, 310);
        error.Size = new Size(512, 40);
        Controls.Add(error);
        Controls.Add(
            new Label
            {
                Text = "Netbeast keeps your sign-in encrypted for your account on this PC only, and never sees your password.",
                Location = new Point(24, 352),
                Size = new Size(512, 34),
                ForeColor = Theme.Dim,
                Font = Theme.Font(8.5f),
            }
        );
        signIn = Theme.FlatButton("Sign in", 110, 36);
        signIn.TextAlign = ContentAlignment.MiddleCenter;
        signIn.Padding = Padding.Empty;
        signIn.BackColor = Theme.Accent;
        signIn.Location = new Point(560 - 24 - 110 - 8 - 100, 392);
        var cancel = Theme.FlatButton("Cancel", 100, 36);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(560 - 24 - 100, 392);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        signIn.Click += delegate
        {
            Go();
        };
        Controls.Add(signIn);
        Controls.Add(cancel);
    }

    void Go()
    {
        var text = box.Text;
        signIn.Enabled = false;
        error.ForeColor = Theme.Dim;
        error.Text = "Signing in\u2026";
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                string problem = null;
                try
                {
                    EpicAccount.SignIn(text);
                }
                catch (Exception x)
                {
                    problem = x.Message;
                }
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (problem == null)
                                    {
                                        DialogResult = DialogResult.OK;
                                        return;
                                    }
                                    signIn.Enabled = true;
                                    error.ForeColor = Color.FromArgb(255, 120, 120);
                                    error.Text = problem;
                                }
                            )
                        )
                );
            }
        );
    }

    public static bool Open(IWin32Window owner)
    {
        using (var f = new EpicSignIn())
            return f.ShowDialog(owner) == DialogResult.OK;
    }
}
