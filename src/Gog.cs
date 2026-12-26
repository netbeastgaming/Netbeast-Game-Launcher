// Netbeast - showing your whole GOG library without GOG Galaxy.
// GOG games are DRM-free, so installed ones already start straight from their own program (see Library.Gog).
// Here we sign in to the person's GOG account the way GOG Galaxy (and open-source clients like gogdl) do,
// list everything they own, and show the games they haven't installed as well. Nothing here needs Galaxy.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// One game the person owns on GOG
class GogGame
{
    public string Id,
        Title,
        Url;
}

// One file of a GOG offline installer, and the whole installer for one game
class GogFile
{
    public string DownlinkApi;
    public long Size;
}

class GogInstaller
{
    public string Version = "";
    public long TotalSize;
    public List<GogFile> Files = new List<GogFile>();
}

static class GogAccount
{
    // GOG Galaxy's own public client id and secret (the same pair gogdl and other open-source GOG clients use)
    const string ClientId = "46899977096215655",
        ClientSecret = "9d85c43b1482497dbbce61f6e4aa173a433796eeae2ca8c5f6129f2dc4de46d9";
    const string Redirect = "https://embed.gog.com/on_login_success?origin=client";
    static readonly string file = Path.Combine(Program.DataDir, "gog-account.dat");
    static readonly object gate = new object();
    static string refresh,
        access;
    static DateTime expiresAt;
    static volatile bool loaded;
    public static string DisplayName = "";

    public static string LoginUrl
    {
        get
        {
            return "https://auth.gog.com/auth?client_id="
                + ClientId
                + "&redirect_uri="
                + Uri.EscapeDataString(Redirect)
                + "&response_type=code&layout=client2";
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

    static void Log(string s)
    {
        Program.Log("gog.log", DateTime.Now.ToString("HH:mm:ss") + "  " + s);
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
            if (p.Length >= 2 && p[0] != "")
            {
                refresh = p[0];
                DisplayName = p[1];
            }
        }
        catch
        {
            refresh = null;
        }
    }

    static void Save()
    {
        Program.Try(() => File.WriteAllBytes(file, Secret.Protect(Encoding.UTF8.GetBytes(refresh + "\n" + DisplayName))));
    }

    public static void SignOut()
    {
        lock (gate)
        {
            loaded = true;
            refresh = null;
            access = null;
            DisplayName = "";
            Program.Try(() => File.Delete(file));
        }
    }

    // Accepts the address GOG lands on after signing in (it contains code=...), or just the code itself
    public static string ExtractCode(string pasted)
    {
        var t = (pasted ?? "").Trim();
        var m = Regex.Match(t, "code=([^&\\s\"]+)");
        if (m.Success)
            return Uri.UnescapeDataString(m.Groups[1].Value);
        return t.Trim('"', ' ');
    }

    // Asks GOG for a session; returns the access token and stores the new refresh token
    static string Token(string grant, string field, string value)
    {
        var url =
            "https://auth.gog.com/token?client_id="
            + ClientId
            + "&client_secret="
            + ClientSecret
            + "&grant_type="
            + grant
            + "&"
            + field
            + "="
            + Uri.EscapeDataString(value)
            + "&redirect_uri="
            + Uri.EscapeDataString(Redirect);
        string json;
        using (var w = Web.Client())
            json = w.DownloadString(url);
        var tok = Json.Text(json, "access_token");
        if (tok == "" || Json.Text(json, "refresh_token") == "")
            throw new Exception("GOG didn't accept the sign-in.");
        refresh = Json.Text(json, "refresh_token");
        access = tok;
        int exp;
        int.TryParse(Json.Text(json, "expires_in"), out exp);
        expiresAt = DateTime.UtcNow.AddSeconds(exp > 60 ? exp - 60 : 3000);
        Save();
        return tok;
    }

    public static void SignIn(string pasted)
    {
        var code = ExtractCode(pasted);
        if (code == "")
            throw new Exception("Paste the address from GOG's page first.");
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
                    "GOG didn't accept that code. Codes only work once and expire after a few minutes, so open the sign-in page again and paste the new address."
                );
            }
        }
        Program.Try(FetchName);
        Program.Try(StoreIcons.FetchGogBrandIconSync); // grab GOG's real icon now, so it's ready before the library renders
    }

    // A valid access token, refreshing it if it has expired
    static string Access()
    {
        lock (gate)
        {
            Load();
            if (refresh == null)
                throw new InvalidOperationException("Not signed in to GOG.");
            if (access != null && DateTime.UtcNow < expiresAt)
                return access;
            try
            {
                return Token("refresh_token", "refresh_token", refresh);
            }
            catch (WebException x)
            {
                var r = x.Response as HttpWebResponse;
                if (r != null && ((int)r.StatusCode == 400 || (int)r.StatusCode == 401))
                {
                    refresh = null;
                    Program.Try(() => File.Delete(file));
                    throw new Exception("Your GOG sign-in has expired. Sign in again in Settings.");
                }
                throw new Exception("Couldn't reach GOG (" + x.Message + ").");
            }
        }
    }

    // The same sign-in, for one game's own part of GOG (its cloud saves). The answer as GOG gives it
    public static string ForGame(string client, string secret)
    {
        Access();
        string r;
        lock (gate)
            r = refresh;
        using (var w = Web.Client())
            return w.DownloadString(
                "https://auth.gog.com/token?client_id="
                    + Uri.EscapeDataString(client)
                    + "&client_secret="
                    + Uri.EscapeDataString(secret)
                    + "&grant_type=refresh_token&refresh_token="
                    + Uri.EscapeDataString(r)
                    + "&without_new_session=1"
            );
    }

    static void FetchName()
    {
        var tok = Access();
        string json;
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.Authorization] = "Bearer " + tok;
            json = w.DownloadString("https://embed.gog.com/userData.json");
        }
        var name = Json.Text(json, "username");
        if (name != "")
        {
            DisplayName = name;
            Save();
        }
    }

    // Your friends on GOG and who is online now, with the sign-in from Settings: nothing to sign in to again.
    // (The servers GOG's own app asks. They aren't written up by GOG, so this can stop working when GOG changes them.)
    public static List<SteamFriend> Friends()
    {
        var tok = Access();
        Func<string, string> get = url =>
        {
            using (var w = Web.Client())
            {
                w.Headers[HttpRequestHeader.Authorization] = "Bearer " + tok;
                return w.DownloadString(url);
            }
        };
        var who = get("https://embed.gog.com/userData.json");
        var me = Json.Text(who, "galaxyUserId");
        if (me == "")
            me = Json.Number(who, "galaxyUserId");
        if (!Regex.IsMatch(me, "^\\d{1,24}$"))
            throw new Exception("GOG didn't say which account this is.");
        var list = get("https://chat.gog.com/users/" + me + "/friends");
        var ids = ReadFriends(list, null).Select(f => f.Id).ToArray();
        string online = null;
        if (ids.Length > 0)
            Program.Try(() => online = get("https://presence.gog.com/statuses?user_id=" + string.Join(",", ids)));
        return ReadFriends(list, online);
    }

    // GOG's answers as a list: those online first, then by name. Without the second answer nobody's status is known
    public static List<SteamFriend> ReadFriends(string friends, string statuses)
    {
        // ids are longer than a number keeps exactly: they're read as text
        Func<string, string> text = j => Regex.Replace(j ?? "", "\"user_id\"\\s*:\\s*(\\d+)", "\"user_id\":\"$1\"");
        var on = new HashSet<string>(Regex.Matches(text(statuses), "\"user_id\":\"(\\d+)\"").Cast<Match>().Select(m => m.Groups[1].Value));
        var all = new List<SteamFriend>();
        var items = Json.At(Json.Parse(text(friends)), "items") as List<object>;
        foreach (var i in items ?? new List<object>())
        {
            var id = Json.At(i, "user_id") as string;
            var name = Json.At(i, "username") as string;
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name) || !Regex.IsMatch(id, "^\\d{1,24}$"))
                continue;
            var pic = Json.At(i, "images.medium") as string;
            all.Add(
                new SteamFriend
                {
                    Id = id,
                    Name = name,
                    AvatarUrl = pic != null && pic.StartsWith("https://") ? pic : null,
                    State = on.Contains(id) ? 1 : 0,
                    NoStatus = statuses == null,
                }
            );
        }
        return all.OrderBy(f => f.Online ? 0 : 1).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // Every game the person owns on GOG (installed or not). Empty list if signed out or something went wrong.
    public static List<GogGame> Owned()
    {
        var result = new List<GogGame>();
        lock (gate)
        {
            Load();
            if (refresh == null)
                return result;
        }
        string tok;
        try
        {
            tok = Access();
        }
        catch (Exception x)
        {
            Log("auth: " + x.Message);
            return result;
        }
        try
        {
            int page = 1,
                pages = 1;
            do
            {
                string json;
                using (var w = Web.Client())
                {
                    w.Headers[HttpRequestHeader.Authorization] = "Bearer " + tok;
                    json = w.DownloadString("https://embed.gog.com/account/getFilteredProducts?mediaType=1&page=" + page);
                }
                var root = Json.Parse(json) as Dictionary<string, object>;
                if (root == null)
                    break;
                object tp;
                if (root.TryGetValue("totalPages", out tp) && tp is double)
                    pages = (int)(double)tp;
                var products = Json.At(root, "products") as List<object>;
                if (products != null)
                    foreach (var p in products)
                    {
                        var id = Json.At(p, "id");
                        var title = Json.At(p, "title") as string;
                        var url = Json.At(p, "url") as string;
                        if (id == null || string.IsNullOrEmpty(title))
                            continue;
                        string sid = id is double ? ((long)(double)id).ToString() : id.ToString();
                        result.Add(
                            new GogGame
                            {
                                Id = sid,
                                Title = title,
                                Url = !string.IsNullOrEmpty(url) ? "https://www.gog.com" + url : "https://www.gog.com/account",
                            }
                        );
                    }
                page++;
            } while (page <= pages && page <= 50);
            Log("owned: " + result.Count + " games");
        }
        catch (Exception x)
        {
            Log("library: " + x.Message);
        }
        return result;
    }

    internal static void LogLine(string s)
    {
        Log(s);
    }

    // The Windows offline installer for an owned game (English preferred): its files and total size. null if GOG offers none.
    public static GogInstaller Installer(string id)
    {
        var tok = Access();
        string json;
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.Authorization] = "Bearer " + tok;
            json = w.DownloadString("https://api.gog.com/products/" + id + "?expand=downloads&locale=en-US");
        }
        var root = Json.Parse(json) as Dictionary<string, object>;
        var installers = Json.At(root, "downloads.installers") as List<object>;
        if (installers == null)
            return null;
        object chosen = null;
        var os = Program.Linux && installers.Any(i => Json.At(i, "os") as string == "linux") ? "linux" : "windows"; // GOG's own Linux version, when there is one
        foreach (var inst in installers)
        {
            if ((Json.At(inst, "os") as string) != os)
                continue;
            if (chosen == null)
                chosen = inst;
            var lang = Json.At(inst, "language") as string;
            if (lang != null && lang.IndexOf("English", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                chosen = inst;
                break;
            }
        }
        if (chosen == null)
            return null;
        var gi = new GogInstaller { Version = (Json.At(chosen, "version") as string) ?? "" };
        var ts = Json.At(chosen, "total_size");
        if (ts is double)
            gi.TotalSize = (long)(double)ts;
        var files = Json.At(chosen, "files") as List<object>;
        if (files != null)
            foreach (var fo in files)
            {
                var dl = Json.At(fo, "downlink") as string;
                if (string.IsNullOrEmpty(dl))
                    continue;
                long sz = 0;
                var so = Json.At(fo, "size");
                if (so is double)
                    sz = (long)(double)so;
                gi.Files.Add(new GogFile { DownlinkApi = dl, Size = sz });
            }
        return gi.Files.Count > 0 ? gi : null;
    }

    // Turns a file's downlink endpoint into the actual (signed) CDN download URL
    public static string Secure(string downlinkApi)
    {
        var tok = Access();
        string json;
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.Authorization] = "Bearer " + tok;
            json = w.DownloadString(downlinkApi);
        }
        return Json.Text(json, "downlink");
    }
}

// Downloads a GOG offline installer and runs it, with no browser and no Galaxy
static class GogDownload
{
    public static string Download(string url, string folder, Action<long, long> progress, Func<bool> cancelled)
    {
        Func<bool> stop = () => cancelled != null && cancelled();
        string path = null;
        long done = 0,
            total = -1;
        int tries = 0;
        while (true)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.AllowAutoRedirect = true;
            req.UserAgent = "Netbeast";
            req.Timeout = 60000;
            req.ReadWriteTimeout = 300000;
            if (done > 0)
                req.AddRange(done);
            bool wait = false;
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if (path == null)
                    {
                        path = Path.Combine(folder, FileName(resp, url));
                        total = resp.ContentLength;
                    }
                    if (done > 0 && resp.StatusCode != HttpStatusCode.PartialContent)
                        done = 0; // it starts over instead of going on
                    using (var s = resp.GetResponseStream())
                    using (var fs = new FileStream(path, done > 0 ? FileMode.Open : FileMode.Create, FileAccess.Write))
                    {
                        fs.Position = done;
                        var buf = new byte[131072];
                        int r;
                        while ((r = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (stop())
                            {
                                fs.Dispose();
                                Program.Try(() => File.Delete(path));
                                return null;
                            }
                            fs.Write(buf, 0, r);
                            done += r;
                            tries = 0;
                            if (progress != null)
                                progress(done, total);
                            Traffic.Take(r);
                            if (Traffic.Hold != null)
                            {
                                wait = true;
                                break;
                            }
                        }
                    }
                    if (wait)
                        req.Abort();
                    else if (total <= 0 || done >= total)
                        return path;
                }
            }
            catch (IOException)
            {
                if (++tries > 5 || path == null)
                    throw;
            }
            catch (WebException)
            {
                if (!wait && (path == null || done == 0 || ++tries > 5))
                    throw;
            }
            if (wait)
            {
                if (!Traffic.Rest(stop, null))
                {
                    Program.Try(() => File.Delete(path));
                    return null;
                }
            }
            else
            {
                if (++tries > 5)
                    throw new IOException("the download was cut short");
                System.Threading.Thread.Sleep(2000);
            }
        }
    }

    static string FileName(HttpWebResponse resp, string url)
    {
        var cd = resp.Headers["Content-Disposition"];
        if (cd != null)
        {
            var m = Regex.Match(cd, "filename\\*?=(?:UTF-8''|\")?([^\";]+)");
            if (m.Success)
                return Clean(Uri.UnescapeDataString(m.Groups[1].Value.Trim('"')));
        }
        try
        {
            var p = (resp.ResponseUri ?? new Uri(url)).AbsolutePath;
            var n = Path.GetFileName(p);
            if (!string.IsNullOrEmpty(n))
                return Clean(Uri.UnescapeDataString(n));
        }
        catch { }
        return "gog-setup.exe";
    }

    static string Clean(string n)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            n = n.Replace(c, '_');
        return n;
    }

    // GOG offline installers are InnoSetup: install silently to the chosen folder (DRM-free, no Galaxy)
    public static int Install(string exe, string dir)
    {
        Directory.CreateDirectory(dir);
        var psi = new ProcessStartInfo(exe, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /DIR=\"" + dir + "\"")
        {
            UseShellExecute = true,
        };
        var p = Outside.Start(psi, true);
        if (p == null)
            return -1;
        p.WaitForExit();
        return p.ExitCode;
    }
}

// The window for signing in to GOG
class GogSignIn : Form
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

    GogSignIn()
    {
        Text = "Sign in to GOG";
        ClientSize = new Size(560, 452);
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
                Text = "Sign in to GOG",
                Location = new Point(24, 18),
                AutoSize = true,
                Font = Theme.Font(16, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text =
                    "1.  Open GOG's sign-in page and sign in.\n2.  Your browser then lands on a page whose address contains \u201Ccode=\u201D.\n3.  Copy that whole address, paste it below, and click Sign in.",
                Location = new Point(24, 60),
                Size = new Size(512, 66),
                ForeColor = Color.Gainsboro,
            }
        );
        var open = Theme.FlatButton("Open GOG's sign-in page", 220, 36);
        open.TextAlign = ContentAlignment.MiddleCenter;
        open.Padding = Padding.Empty;
        open.BackColor = Theme.PanelHi;
        open.Location = new Point(24, 132);
        open.Click += delegate
        {
            Program.Try(() => Program.Open(GogAccount.LoginUrl));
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
                Text =
                    "GOG games are DRM-free, so Netbeast starts the ones you've installed directly. Your sign-in is kept encrypted for your account on this PC only, and Netbeast never sees your password.",
                Location = new Point(24, 352),
                Size = new Size(512, 46),
                ForeColor = Theme.Dim,
                Font = Theme.Font(8.5f),
            }
        );
        signIn = Theme.FlatButton("Sign in", 110, 36);
        signIn.TextAlign = ContentAlignment.MiddleCenter;
        signIn.Padding = Padding.Empty;
        signIn.BackColor = Theme.Accent;
        signIn.Location = new Point(560 - 24 - 110 - 8 - 100, 404);
        var cancel = Theme.FlatButton("Cancel", 100, 36);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(560 - 24 - 100, 404);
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
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                string problem = null;
                try
                {
                    GogAccount.SignIn(text);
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
        using (var f = new GogSignIn())
            return f.ShowDialog(owner) == DialogResult.OK;
    }
}

// Downloads and installs an owned GOG game right inside Netbeast (progress bar, no browser, no Galaxy)
class GogInstallWindow : Form
{
    readonly Game game;
    readonly Label status = new Label { AutoSize = false };
    readonly ProgressBar bar = new ProgressBar { Style = ProgressBarStyle.Continuous, Maximum = 1000 };
    readonly Label folderLabel = new Label { AutoSize = false };
    readonly Button go,
        cancel;
    readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
    string folder;
    volatile bool cancelled;
    bool running,
        done;

    GogInstallWindow(Game g)
    {
        game = g;
        folder = Program.Linux
            ? Path.Combine(LinuxGames.Home, Safe(g.Name))
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Netbeast", "Games", Safe(g.Name));
        Text = "Install " + g.Name;
        ClientSize = new Size(520, 262);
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
                Text = g.Name,
                Location = new Point(24, 18),
                AutoSize = true,
                Font = Theme.Font(15, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text = "Download and install from GOG, right here \u2014 no browser, no GOG Galaxy. GOG games are DRM-free.",
                Location = new Point(24, 52),
                Size = new Size(472, 20),
                ForeColor = Color.Gainsboro,
                Font = Theme.Font(9),
            }
        );
        folderLabel.Location = new Point(24, 86);
        folderLabel.Size = new Size(366, 34);
        folderLabel.ForeColor = Theme.Dim;
        folderLabel.Font = Theme.Font(8.5f);
        Controls.Add(folderLabel);
        var change = Theme.FlatButton("Change\u2026", 92, 28);
        change.TextAlign = ContentAlignment.MiddleCenter;
        change.Padding = Padding.Empty;
        change.BackColor = Theme.PanelHi;
        change.Location = new Point(404, 88);
        change.Click += delegate
        {
            using (var d = new FolderBrowserDialog())
            {
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    folder = Path.Combine(d.SelectedPath, Safe(game.Name));
                    ShowFolder();
                }
            }
        };
        Controls.Add(change);
        bar.Location = new Point(24, 140);
        bar.Size = new Size(472, 18);
        bar.Visible = false;
        Controls.Add(bar);
        status.Location = new Point(24, 166);
        status.Size = new Size(472, 44);
        status.ForeColor = Theme.Dim;
        Controls.Add(status);
        go = Theme.FlatButton("Download and install", 180, 36);
        go.UseMnemonic = false;
        go.TextAlign = ContentAlignment.MiddleCenter;
        go.Padding = Padding.Empty;
        go.BackColor = Theme.Accent;
        go.Location = new Point(520 - 24 - 180 - 8 - 100, 214);
        go.Click += delegate
        {
            Start();
        };
        cancel = Theme.FlatButton("Cancel", 100, 36);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(520 - 24 - 100, 214);
        cancel.Click += delegate
        {
            if (running)
            {
                cancelled = true;
                status.Text = "Cancelling\u2026";
            }
            else
            {
                DialogResult = done ? DialogResult.OK : DialogResult.Cancel;
                Close();
            }
        };
        Controls.Add(go);
        Controls.Add(cancel);
        ShowFolder();
    }

    void ShowFolder()
    {
        folderLabel.Text = "Install to:  " + folder;
    }

    static string Safe(string n)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            n = n.Replace(c, ' ');
        return n.Trim();
    }

    void Start()
    {
        if (running)
            return;
        running = true;
        go.Enabled = false;
        bar.Visible = true;
        bar.Value = 0;
        bar.Style = ProgressBarStyle.Continuous;
        status.ForeColor = Theme.Dim;
        status.Text = "Getting the download from GOG\u2026";
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                string problem = null;
                try
                {
                    var inst = GogAccount.Installer(game.AppId);
                    if (inst == null || inst.Files.Count == 0)
                        throw new Exception("GOG didn't offer a Windows download for this game.");
                    Directory.CreateDirectory(folder);
                    clock.Reset();
                    clock.Start();
                    long grand = Math.Max(1, inst.TotalSize),
                        base0 = 0;
                    string exe = null;
                    var got = new List<string>();
                    var load = Path.Combine(folder, "netbeast-installer");
                    Directory.CreateDirectory(load); // (kept apart, so it can go when the game is in)
                    foreach (var fl in inst.Files)
                    {
                        if (cancelled)
                            throw new OperationCanceledException();
                        var url = GogAccount.Secure(fl.DownlinkApi);
                        if (string.IsNullOrEmpty(url))
                            continue;
                        long baseDone = base0;
                        var path = GogDownload.Download(url, load, (d, tot) => Set(baseDone + d, grand), () => cancelled);
                        if (path == null)
                            throw new OperationCanceledException();
                        base0 += fl.Size;
                        got.Add(path);
                        if (
                            (
                                path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                || (Program.Linux && path.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
                            )
                            && exe == null
                        )
                            exe = path;
                    }
                    if (exe == null)
                        throw new Exception("The download didn't include an installer program.");
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        bar.Style = ProgressBarStyle.Marquee;
                                        status.Text = "Installing " + game.Name + "\u2026 (this can take a few minutes)";
                                    }
                                )
                            )
                    );
                    int code = Program.Linux ? LinuxGames.Install(game, exe, folder) : GogDownload.Install(exe, folder);
                    if (code != 0)
                        throw new Exception(
                            "GOG\u2019s installer stopped before it was done (" + code + "). Try again, or pick another folder."
                        );
                    foreach (var f in got)
                        Program.Try(() => File.Delete(f));
                    Program.Try(() => Directory.Delete(load)); // the installer isn't needed anymore
                    if (Program.Linux)
                        LinuxGames.Keep(game, folder, inst.Version);
                    done = true;
                }
                catch (OperationCanceledException)
                {
                    problem = "cancelled";
                }
                catch (Exception x)
                {
                    problem = x.Message;
                    GogAccount.LogLine("install: " + x.Message);
                }
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    running = false;
                                    bar.Style = ProgressBarStyle.Continuous;
                                    if (problem == null)
                                    {
                                        bar.Value = 1000;
                                        status.ForeColor = Color.FromArgb(120, 230, 150);
                                        status.Text = game.Name + " installed. It'll show up in your library.";
                                        go.Visible = false;
                                        cancel.Text = "Done";
                                    }
                                    else if (problem == "cancelled")
                                    {
                                        bar.Visible = false;
                                        go.Enabled = true;
                                        status.ForeColor = Theme.Dim;
                                        status.Text = "Cancelled.";
                                    }
                                    else
                                    {
                                        bar.Visible = false;
                                        go.Enabled = true;
                                        status.ForeColor = Color.FromArgb(255, 120, 120);
                                        status.Text = problem;
                                    }
                                }
                            )
                        )
                );
            }
        );
    }

    void Set(long cur, long total)
    {
        double secs = clock.Elapsed.TotalSeconds;
        double speed = secs > 0.4 ? cur / secs : 0; // bytes per second (average over the download)
        string line = "Downloading\u2026  " + Size(cur) + (total > 0 ? " / " + Size(total) : "");
        if (speed > 0)
        {
            line += "     " + Size((long)speed) + "/s";
            if (total > cur && speed > 1)
                line += "     " + Eta((long)((total - cur) / speed)) + " left";
        }
        Program.Try(
            () =>
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            bar.Value = (int)Math.Max(0, Math.Min(1000, total > 0 ? cur * 1000 / total : 0));
                            status.Text = line;
                        }
                    )
                )
        );
    }

    static new string Size(long b)
    {
        string[] u = { "B", "KB", "MB", "GB" };
        double v = b;
        int i = 0;
        while (v >= 1024 && i < u.Length - 1)
        {
            v /= 1024;
            i++;
        }
        return v.ToString(i == 0 ? "0" : "0.0") + " " + u[i];
    }

    static string Eta(long s)
    {
        if (s >= 3600)
            return (s / 3600) + "h " + ((s % 3600) / 60) + "m";
        if (s >= 60)
            return (s / 60) + "m " + (s % 60) + "s";
        return s + "s";
    }

    public static bool Open(IWin32Window owner, Game g)
    {
        using (var f = new GogInstallWindow(g))
        {
            f.ShowDialog(owner);
            return f.done;
        }
    }
}
