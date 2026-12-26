// Netbeast - Rumble for streamer mode. Rumble has no API for changing a stream, so Netbeast does what rumble.com itself
// does: it signs in the way the website does (password hashed with Rumble's salts; only the session is kept), opens the
// live stream's edit form and saves it back with the category changed. Based on what rumble.com's own account page
// sends, and on cocorum (Apache 2.0) for the sign-in steps.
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

static class RumbleStream
{
    internal static string Base = "https://rumble.com"; // swapped only by tests
    const string Agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    public const string SavedText = "Your changes have been saved";
    static readonly object gate = new object();

    public static bool Connected
    {
        get { return StreamAccounts.Get("rumble.cookies") != "" || StreamAccounts.Get("rumble.session") != ""; }
    }
    public static string Login
    {
        get
        {
            var n = StreamAccounts.Get("rumble.name");
            return n != "" ? n : "your channel";
        }
    }

    // Signs out on Rumble too, and forgets the session (and the sign-in page's saved data)
    public static void Disconnect()
    {
        var c = Cookies();
        StreamAccounts.Set("rumble.session", null, "rumble.cookies", null, "rumble.name", null);
        new Thread(() =>
        {
            if (c != "")
                Program.Try(() => Send("GET", "/service.php?name=user.logout", null, c, null));
            if (!Program.Linux)
                Program.Try(WebView2Files.ForgetSignIns);
        })
        {
            IsBackground = true,
        }.Start();
    }

    // Rumble's cookies for signed-in requests: all of them from the sign-in page, or just the session from the password sign-in
    static string Cookies()
    {
        var all = StreamAccounts.Get("rumble.cookies");
        if (all != "")
            return all;
        var s = StreamAccounts.Get("rumble.session");
        return s != "" ? "u_s=" + s : "";
    }

    // From the sign-in page: keep Rumble's cookies, then look up the username in the background
    public static void KeepCookies(string cookies, string session)
    {
        StreamAccounts.Set("rumble.cookies", cookies, "rumble.session", session, "rumble.name", null);
        new Thread(
            () =>
                Program.Try(() =>
                {
                    var n = FindName();
                    if (n != null)
                        StreamAccounts.Set("rumble.name", n);
                })
        )
        {
            IsBackground = true,
        }.Start();
    }

    // Your Rumble username, from the links on your content page
    internal static string FindName()
    {
        var r = Send("GET", "/account/content", null, Cookies(), null);
        if (r.Status != 200)
            return null;
        var m = System.Text.RegularExpressions.Regex.Match(r.Body, "href=\"(?:https://rumble\\.com)?/user/([A-Za-z0-9_.\\-]+)[\"/?]");
        return m.Success ? m.Groups[1].Value : null;
    }

    // ---------- HTTP ----------
    internal class Reply
    {
        public int Status;
        public string Body = "",
            Location = "";
        public CookieContainer Jar;
    }

    internal static Reply Send(string method, string path, string form, string cookies, CookieContainer jar, bool ajax = false)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        jar = jar ?? new CookieContainer();
        var uri = new Uri(Base + path);
        foreach (var part in (cookies ?? "").Split(';'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0)
                continue;
            try
            {
                jar.Add(new Cookie(part.Substring(0, eq).Trim(), part.Substring(eq + 1).Trim(), "/", uri.Host));
            }
            catch { } // skip any the cookie rules don't allow
        }
        var req = (HttpWebRequest)WebRequest.Create(uri);
        req.Method = method;
        req.CookieContainer = jar;
        req.AllowAutoRedirect = false;
        req.Timeout = 20000;
        req.UserAgent = Agent;
        req.Accept = ajax ? "*/*" : "text/html,application/json,*/*";
        req.Headers["Accept-Language"] = "en-US,en;q=0.9";
        req.Headers["Origin"] = Base;
        req.Referer = Base + "/account/content";
        req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        if (ajax)
            req.Headers["X-Requested-With"] = "XMLHttpRequest";
        if (form != null)
        {
            req.ContentType = "application/x-www-form-urlencoded; charset=UTF-8";
            var bytes = Encoding.UTF8.GetBytes(form);
            req.ContentLength = bytes.Length;
            using (var st = req.GetRequestStream())
                st.Write(bytes, 0, bytes.Length);
        }
        HttpWebResponse res;
        try
        {
            res = (HttpWebResponse)req.GetResponse();
        }
        catch (WebException x)
        {
            res = x.Response as HttpWebResponse;
            if (res == null)
                throw new InvalidOperationException("Rumble couldn't be reached (" + x.Message + ")");
        }
        using (res)
        {
            var r = new Reply
            {
                Status = (int)res.StatusCode,
                Location = res.Headers["Location"] ?? "",
                Jar = jar,
            };
            using (var sr = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                r.Body = sr.ReadToEnd();
            return r;
        }
    }

    // jQuery 1.7.2's way of writing form data (what rumble.com sends)
    internal static string Form(IEnumerable<KeyValuePair<string, string>> pairs)
    {
        return string.Join("&", pairs.Select(p => Enc(p.Key) + "=" + Enc(p.Value ?? "undefined")).ToArray());
    }

    static string Enc(string s)
    {
        return Uri.EscapeDataString(s).Replace("%20", "+");
    }

    static KeyValuePair<string, string> KV(string k, string v)
    {
        return new KeyValuePair<string, string>(k, v);
    }

    // service.php: Rumble's website API. Throws with Rumble's own message when it says no.
    static string Service(string name, string form, CookieContainer jar, string extra = "")
    {
        var r = Send("POST", "/service.php?name=" + name + extra, form, null, jar, true);
        if (r.Status == 403 || r.Body.Contains("cf-chl") || r.Body.Contains("challenge-platform"))
            throw new InvalidOperationException("Rumble's protection (Cloudflare) blocked Netbeast's sign-in. Try again later.");
        if (r.Status != 200)
            throw new InvalidOperationException("Rumble said: " + Problem(r.Body, "error " + r.Status));
        var ok = Json.Parse(r.Body);
        var data = Json.At(ok, "data");
        var d = data as Dictionary<string, object>;
        if (d != null && d.ContainsKey("success") && d["success"] is bool && !(bool)d["success"])
            throw new InvalidOperationException("Rumble said: " + Problem(r.Body, "no"));
        if (Json.At(ok, "errors") != null || (data == null && Json.At(ok, "error") != null))
            throw new InvalidOperationException("Rumble said: " + Problem(r.Body, "no"));
        return r.Body;
    }

    static string Problem(string body, string fallback)
    {
        foreach (var k in new[] { "message", "error", "msg" })
        {
            var t = Json.Text(body, k);
            if (t != "")
                return Regex.Replace(t, "<[^>]+>", "");
        }
        return fallback;
    }

    // ---------- signing in ----------
    internal static string Md5(string s)
    {
        using (var m = MD5.Create())
            return string.Concat(m.ComputeHash(Encoding.UTF8.GetBytes(s)).Select(b => b.ToString("x2")).ToArray());
    }

    internal static string Stretch(string password, string salt, int rounds)
    {
        var cur = Md5(salt + password);
        for (int i = 0; i < rounds; i++)
            cur = Md5(cur + password);
        return cur;
    }

    // Rumble's password hashing: three values sent instead of the password itself
    internal static string Hashes(string password, IList<string> salts)
    {
        return Md5(Stretch(password, salts[0], 128) + salts[1]) + "," + Stretch(password, salts[2], 128) + "," + salts[1];
    }

    public class TwoStep
    {
        public string User,
            TotpId,
            UserKey;
        public List<string> Options = new List<string>();
        internal CookieContainer Jar;
    }

    // Returns null when signed in, or the second step when the account uses two-step verification
    public static TwoStep SignIn(string user, string password)
    {
        var jar = new CookieContainer();
        var saltJson = Service("user.get_salts", Form(new[] { KV("username", user) }), jar, "&response_type=session");
        var salts = (Json.At(Json.Parse(saltJson), "data.salts") as List<object> ?? new List<object>()).Select(o => o as string).ToList();
        if (salts.Count < 3 || salts.Any(string.IsNullOrEmpty))
            throw new InvalidOperationException("Rumble didn't recognise that username. Use your Rumble username, not your email.");
        var hashes = Hashes(password, salts);
        var first = Service(
            "user.2fa.first_step",
            Form(new[] { KV("legacy_password", "1"), KV("login", user), KV("password", hashes), KV("redirect_uri", Base) }),
            jar
        );
        var totp = Json.At(Json.Parse(first), "data.totp_id");
        if (totp != null && !(totp is string && (string)totp == ""))
        {
            var t = new TwoStep
            {
                User = user,
                TotpId = Convert.ToString(totp, System.Globalization.CultureInfo.InvariantCulture),
                UserKey = Json.At(Json.Parse(first), "data.user_key") as string ?? "",
                Jar = jar,
            };
            var opts = Json.At(Json.Parse(first), "data.options") as Dictionary<string, object>;
            if (opts != null)
                foreach (var kv in opts)
                    if (kv.Value is bool && (bool)kv.Value)
                        t.Options.Add(kv.Key);
            if (t.Options.Count == 0)
                t.Options.Add("authenticator");
            return t;
        }
        Service("user.login", Form(new[] { KV("username", user), KV("password_hashes", hashes) }), jar);
        Keep(jar, user);
        return null;
    }

    // For an emailed or texted code: asks Rumble to send it; returns where it went
    public static string SendCode(TwoStep t, string option)
    {
        if (option == "authenticator")
            return null;
        var body = Service(
            option == "email" ? "user.2fa.request_email_code" : "user.2fa.request_sms_code",
            Form(new[] { KV("totp_id", t.TotpId), KV("user_key", t.UserKey) }),
            t.Jar
        );
        return Json.Text(body, "sent_to");
    }

    public static void FinishCode(TwoStep t, string code)
    {
        Service(
            "user.2fa.verify_totp",
            Form(new[] { KV("code", code.Trim()), KV("redirect_url", Base), KV("totp_id", t.TotpId), KV("user_key", t.UserKey) }),
            t.Jar
        );
        Keep(t.Jar, t.User);
    }

    static void Keep(CookieContainer jar, string user)
    {
        var c = jar.GetCookies(new Uri(Base))["u_s"];
        if (c == null || c.Value == "")
            throw new InvalidOperationException("Rumble didn't sign Netbeast in. Check the username and password.");
        StreamAccounts.Set("rumble.session", c.Value, "rumble.cookies", null, "rumble.name", user);
    }

    // ---------- the live stream ----------
    public class Stream
    {
        public string Sid,
            Id,
            Short;
    }

    static string Session()
    {
        var c = Cookies();
        if (c == "")
            throw new InvalidOperationException("Rumble isn't connected.");
        return c;
    }

    // Opens your content page; throws when Rumble has signed Netbeast out or can't be reached
    public static void Check()
    {
        List<Stream> s;
        Content(out s);
    }

    // Your content page: the page key and your videos, newest first (live streams only)
    internal static string Content(out List<Stream> streams)
    {
        var r = Send("GET", "/account/content", null, Session(), null);
        if (r.Status >= 300 && r.Status < 400 && (r.Location.Contains("auth.") || r.Location.Contains("login")))
        {
            StreamAccounts.Set("rumble.session", null, "rumble.cookies", null);
            StreamHealth.MarkLost("Rumble");
            throw new InvalidOperationException("Rumble signed Netbeast out. Connect again in Settings \u2192 Streaming.");
        }
        if (r.Status != 200)
            throw new InvalidOperationException("Rumble's content page didn't open (error " + r.Status + ").");
        var key = Regex.Match(r.Body, "new Account\\(\"[^\"]*\",\\s*\"([^\"]+)\"\\)");
        if (!key.Success)
            throw new InvalidOperationException("Rumble's content page changed; Netbeast needs an update.");
        streams = new List<Stream>();
        var ids = Regex.Matches(r.Body, "id=\"(\\d+)_(\\d+)_([0-9a-z]+)_item\"");
        for (int i = 0; i < ids.Count; i++)
        {
            int end = i + 1 < ids.Count ? ids[i + 1].Index : Math.Min(r.Body.Length, ids[i].Index + 20000);
            var block = r.Body.Substring(ids[i].Index, end - ids[i].Index);
            if (block.IndexOf("Live Stream", StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            streams.Add(
                new Stream
                {
                    Sid = ids[i].Groups[1].Value,
                    Id = ids[i].Groups[2].Value,
                    Short = ids[i].Groups[3].Value,
                }
            );
        }
        return key.Groups[1].Value;
    }

    // 0 = finished or a normal video; anything else = live now or coming up
    internal static int LiveState(string shortId)
    {
        var r = Send("GET", "/embedJS/u3/?request=video&ver=2&v=v" + shortId, null, null, null);
        int n;
        return int.TryParse(Json.Number(r.Body, "live"), out n) ? n : 0;
    }

    // ---------- the edit form ----------
    internal class EditForm
    {
        public List<KeyValuePair<string, string>> Fields = new List<KeyValuePair<string, string>>();
        public Dictionary<string, List<KeyValuePair<string, string>>> Options =
            new Dictionary<string, List<KeyValuePair<string, string>>>();
        public Dictionary<string, string> Selected = new Dictionary<string, string>();

        public void Set(string name, string value)
        {
            int i = Fields.FindIndex(f => f.Key == name);
            if (i >= 0)
                Fields[i] = KV(name, value);
            else
                Fields.Add(KV(name, value));
        }

        public string Get(string name)
        {
            var f = Fields.FirstOrDefault(x => x.Key == name);
            return f.Key == null ? null : f.Value;
        }
    }

    static string Attr(string tag, string name)
    {
        var m = Regex.Match(tag, "\\s" + name + "\\s*=\\s*(\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return WebUtility.HtmlDecode(
            m.Groups[2].Success ? m.Groups[2].Value
            : m.Groups[3].Success ? m.Groups[3].Value
            : m.Groups[4].Value
        );
    }

    static bool Flag(string tag, string name)
    {
        var noValues = Regex.Replace(tag, "=\\s*(\"[^\"]*\"|'[^']*')", "=\"\""); // so a value that mentions "checked" doesn't count
        return Regex.IsMatch(noValues, "\\s" + name + "(\\s|=|/|>)", RegexOptions.IgnoreCase);
    }

    // Reads the form the way rumble.com's page does when you press Save
    internal static EditForm Parse(string html)
    {
        int start = html.IndexOf("id=\"video-form\"", StringComparison.Ordinal);
        if (start < 0)
            throw new InvalidOperationException("Rumble's edit form changed; Netbeast needs an update.");
        var body = html.Substring(start);
        body = Regex.Replace(body, "<script\\b[\\s\\S]*?</script>|<style\\b[\\s\\S]*?</style>", "", RegexOptions.IgnoreCase);
        var f = new EditForm();
        var ids = new Dictionary<string, string>(); // id -> value, for inputs read by id
        // inputs and textareas in page order (a textarea's text runs to its closing tag)
        var tags = Regex
            .Matches(body, "<textarea\\b([^>]*)>([\\s\\S]*?)</textarea>", RegexOptions.IgnoreCase)
            .Cast<Match>()
            .Select(m => new
            {
                At = m.Index,
                Area = true,
                Attrs = m.Groups[1].Value,
                Text = m.Groups[2].Value,
            })
            .Concat(
                Regex
                    .Matches(body, "<input\\b([^>]*)>", RegexOptions.IgnoreCase)
                    .Cast<Match>()
                    .Select(m => new
                    {
                        At = m.Index,
                        Area = false,
                        Attrs = m.Groups[1].Value,
                        Text = "",
                    })
            )
            .OrderBy(t => t.At)
            .ToList();
        foreach (var m in tags)
        {
            bool area = m.Area;
            var tag = (area ? "<textarea" : "<input") + m.Attrs + ">";
            string name = Attr(tag, "name"),
                id = Attr(tag, "id"),
                type = (Attr(tag, "type") ?? (area ? "textarea" : "text")).ToLowerInvariant();
            string value =
                area ? WebUtility.HtmlDecode(m.Text)
                : (type == "checkbox" || type == "radio") ? (Attr(tag, "value") ?? "on")
                : (type == "file" ? "" : Attr(tag, "value") ?? "");
            if (id != null && !ids.ContainsKey(id))
                ids[id] = value;
            if (string.IsNullOrEmpty(name))
                continue;
            if (type == "radio")
            {
                if (Flag(tag, "checked"))
                    f.Set(name, value);
            }
            else if (type == "checkbox")
                f.Set(name, Flag(tag, "checked") ? "1" : "0");
            else
                f.Set(name, value);
        }
        foreach (Match m in Regex.Matches(body, "<select\\b([^>]*)>([\\s\\S]*?)</select>", RegexOptions.IgnoreCase))
        {
            var id = Attr("<select" + m.Groups[1].Value + ">", "id");
            if (string.IsNullOrEmpty(id))
                continue;
            var list = new List<KeyValuePair<string, string>>();
            string sel = null;
            foreach (Match o in Regex.Matches(m.Groups[2].Value, "<option\\b([^>]*)>([\\s\\S]*?)</option>", RegexOptions.IgnoreCase))
            {
                var tag = "<option" + o.Groups[1].Value + ">";
                var v = Attr(tag, "value") ?? WebUtility.HtmlDecode(o.Groups[2].Value).Trim();
                list.Add(KV(v, Regex.Replace(WebUtility.HtmlDecode(o.Groups[2].Value), "\\s+", " ").Trim()));
                if (sel == null && Flag(tag, "selected"))
                    sel = v;
            }
            f.Options[id] = list;
            f.Selected[id] = sel ?? (list.Count > 0 ? list[0].Key : null);
        }
        // what Save adds on top of the plain fields (a missing one goes as "undefined", like jQuery 1.7 sends it)
        Func<string, string> sel2 = k => f.Selected.ContainsKey(k) ? f.Selected[k] : null;
        Func<string, string> byId = k => ids.ContainsKey(k) ? ids[k] : null;
        f.Set("priceCents", sel2("priceCents"));
        f.Set("paywallPlaceholder", byId("paywallPlaceholder"));
        f.Set("channelId", sel2("channelId"));
        f.Set("siteChannelId", sel2("siteChannelId"));
        f.Set("mediaChannelId", sel2("mediaChannelId"));
        f.Set("lsPlaceholder", byId("lsPlaceholder"));
        f.Set("license", sel2("license"));
        if (f.Selected.ContainsKey("lsClosedCaptionsSource"))
        {
            f.Set("lsClosedCaptionsSource", sel2("lsClosedCaptionsSource"));
            f.Set("lsClosedCaptionsLanguage", sel2("lsClosedCaptionsLanguage"));
        }
        var thumb = Regex.Match(body, "id=\"editThumbWrapper\"[\\s\\S]{0,4000}?<img\\b([^>]*)>", RegexOptions.IgnoreCase);
        if (thumb.Success)
        {
            var tid = Attr("<img" + thumb.Groups[1].Value + ">", "id");
            if (!string.IsNullOrEmpty(tid))
                f.Set("editThumb", tid);
        }
        f.Set("closed_captions", "{\"uploads\":{},\"removals\":{}}");
        return f;
    }

    static string Key(string s)
    {
        return Regex.Replace((s ?? "").ToLowerInvariant().Replace("&", "and"), "[^a-z0-9]", "");
    }

    // The closest option to a name: exact, then without "the"/edition words, then the longest one the name starts with
    internal static string Match(List<KeyValuePair<string, string>> options, string name)
    {
        if (options == null || string.IsNullOrEmpty(name))
            return null;
        var real = options.Where(o => o.Key != "0" && o.Key != "").ToList();
        var want = Key(name);
        var hit = real.FirstOrDefault(o => Key(o.Value) == want);
        if (hit.Key != null)
            return hit.Key;
        var clean = Key(Igdb.Clean(name));
        hit = real.FirstOrDefault(o => Key(o.Value) == clean);
        if (hit.Key != null)
            return hit.Key;
        hit = real.Where(o => Key(o.Value).Length >= 4 && (want.StartsWith(Key(o.Value)) || clean.StartsWith(Key(o.Value))))
            .OrderByDescending(o => Key(o.Value).Length)
            .FirstOrDefault();
        return hit.Key;
    }

    static string Name(List<KeyValuePair<string, string>> options, string id)
    {
        var o = (options ?? new List<KeyValuePair<string, string>>()).FirstOrDefault(x => x.Key == id);
        return o.Value;
    }

    // Main category when you're not playing: the one named like your after-game category, else Gaming
    internal static string IdlePrimary(List<KeyValuePair<string, string>> primary, string idle)
    {
        var exact = Match(primary, idle);
        if (exact != null)
            return exact;
        var c = (idle ?? "").ToLowerInvariant();
        string[][] map =
        {
            new[] { "music", "Music" },
            new[] { "sport", "Sports" },
            new[] { "fitness", "Sports" },
            new[] { "podcast", "Podcasts" },
            new[] { "talk", "Podcasts" },
            new[] { "science", "Technology" },
            new[] { "technology", "Technology" },
            new[] { "software", "Technology" },
            new[] { "travel", "Travel" },
            new[] { "food", "Cooking" },
        };
        foreach (var m in map)
            if (c.Contains(m[0]))
            {
                var id = Match(primary, m[1]);
                if (id != null)
                    return id;
            }
        return Match(primary, "Gaming");
    }

    // Changes the live (or upcoming) stream's category; game null = not playing. Returns what was set, or null when there's no live stream.
    public static string SetCategory(string game, string idle)
    {
        lock (gate)
        {
            List<Stream> streams;
            var key = Content(out streams);
            var live = streams.Take(6).FirstOrDefault(st => LiveState(st.Short) != 0);
            if (live == null)
                return null;
            var url = "/account/content?a=edit&sid=" + live.Sid + "&id=" + live.Id + "&apiKey=" + Uri.EscapeDataString(key);
            var open = Send("POST", url, "", Session(), null, true);
            if (open.Status != 200)
                throw new InvalidOperationException("Rumble's edit form didn't open (error " + open.Status + ").");
            var form = Parse(open.Body);
            List<KeyValuePair<string, string>> primary,
                secondary;
            form.Options.TryGetValue("siteChannelId", out primary);
            form.Options.TryGetValue("mediaChannelId", out secondary);
            string p,
                s;
            if (game != null)
            {
                p = Match(primary, "Gaming");
                s = Match(secondary, game);
            }
            else
            {
                s = Match(secondary, idle);
                p = IdlePrimary(primary, idle);
            }
            if (p == null)
                throw new InvalidOperationException("Rumble's category list changed; Netbeast needs an update.");
            if (form.Get("siteChannelId") == p && form.Get("mediaChannelId") == (s ?? "0"))
                return Describe(primary, secondary, p, s) + " (already set)";
            form.Set("siteChannelId", p);
            form.Set("mediaChannelId", s ?? "0");
            var saved = Send("POST", url, Form(form.Fields), Session(), null, true);
            if (saved.Body.Trim().StartsWith(SavedText))
                return Describe(primary, secondary, p, s);
            throw new InvalidOperationException(
                "Rumble didn't save it: "
                    + Problem(
                        saved.Body,
                        Regex.Replace(saved.Body, "<[^>]+>", " ").Trim().Length > 0
                            ? Regex
                                .Replace(saved.Body, "<[^>]+>", " ")
                                .Trim()
                                .Substring(0, Math.Min(120, Regex.Replace(saved.Body, "<[^>]+>", " ").Trim().Length))
                            : "error " + saved.Status
                    )
            );
        }
    }

    static string Describe(List<KeyValuePair<string, string>> primary, List<KeyValuePair<string, string>> secondary, string p, string s)
    {
        var a = Name(primary, p);
        var b = s != null ? Name(secondary, s) : null;
        return b != null ? a + " \u2192 " + b : a;
    }
}

// "Connect Rumble": username and password (never stored), then a two-step code if the account has one
class RumbleConnect : Form
{
    readonly TextBox user = new TextBox(),
        pass = new TextBox { UseSystemPasswordChar = true },
        code = new TextBox();
    readonly Label state = new Label { ForeColor = Theme.Dim };
    readonly ComboBox how = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly Button go;
    readonly Panel step1 = new Panel(),
        step2 = new Panel();
    RumbleStream.TwoStep two;
    public bool Done;

    RumbleConnect()
    {
        Text = "Connect Rumble";
        ClientSize = new Size(460, 424);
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
                Text = "Connect Netbeast to your Rumble channel",
                Location = new Point(24, 18),
                AutoSize = true,
                Font = Theme.Font(13, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text =
                    "Rumble has no sign-in for apps, so Netbeast signs in the way rumble.com does. Your password is only used to sign in and is never saved; Netbeast keeps just the Rumble session, encrypted on this PC.",
                Location = new Point(24, 50),
                Size = new Size(412, 84),
                ForeColor = Color.Gainsboro,
            }
        );
        step1.SetBounds(24, 140, 412, 150);
        step2.SetBounds(24, 140, 412, 150);
        step2.Visible = false;
        Action<Panel, string, Control, int> field = (p, label, box, y) =>
        {
            p.Controls.Add(
                new Label
                {
                    Text = label,
                    AutoSize = true,
                    Location = new Point(0, y),
                    ForeColor = Theme.Dim,
                }
            );
            box.SetBounds(0, y + 22, 412, 26);
            box.BackColor = Theme.PanelHi;
            box.ForeColor = Color.White;
            var tb = box as TextBox;
            if (tb != null)
                tb.BorderStyle = BorderStyle.FixedSingle;
            p.Controls.Add(box);
        };
        field(step1, "Rumble username (not your email)", user, 0);
        field(step1, "Password", pass, 62);
        user.Text = RumbleStream.Login;
        step2.Controls.Add(
            new Label
            {
                Text = "Your account uses two-step verification.",
                AutoSize = true,
                Location = new Point(0, 0),
                ForeColor = Color.White,
            }
        );
        field(step2, "Get the code by", how, 26);
        field(step2, "Code", code, 86);
        how.FlatStyle = FlatStyle.Flat;
        how.SelectedIndexChanged += delegate
        {
            SendCode();
        };
        Controls.Add(step1);
        Controls.Add(step2);
        state.SetBounds(24, 304, 412, 54);
        Controls.Add(state);
        go = Theme.FlatButton("Connect", 120, 36);
        go.TextAlign = ContentAlignment.MiddleCenter;
        go.Padding = Padding.Empty;
        go.BackColor = Theme.Accent;
        go.Location = new Point(200, 368);
        var cancel = Theme.FlatButton("Cancel", 110, 36);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(326, 368);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        AcceptButton = go;
        Controls.Add(go);
        Controls.Add(cancel);
        go.Click += delegate
        {
            if (two == null)
                First();
            else
                Second();
        };
    }

    void Busy(string text)
    {
        go.Enabled = false;
        state.ForeColor = Theme.Dim;
        state.Text = text;
    }

    void Fail(string text)
    {
        Program.Try(
            () =>
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            go.Enabled = true;
                            state.ForeColor = Color.FromArgb(255, 140, 140);
                            state.Text = text;
                        }
                    )
                )
        );
    }

    void First()
    {
        string u = user.Text.Trim(),
            p = pass.Text;
        if (u == "" || p == "")
        {
            Fail("Enter your Rumble username and password.");
            return;
        }
        Busy("Signing in to Rumble\u2026");
        new Thread(() =>
        {
            try
            {
                var t = RumbleStream.SignIn(u, p);
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    pass.Text = "";
                                    if (t == null)
                                    {
                                        Done = true;
                                        DialogResult = DialogResult.OK;
                                        Close();
                                        return;
                                    }
                                    two = t;
                                    step1.Visible = false;
                                    step2.Visible = true;
                                    go.Enabled = true;
                                    how.Items.Clear();
                                    foreach (var o in t.Options)
                                        how.Items.Add(
                                            o == "authenticator" ? "Authenticator app"
                                            : o == "email" ? "Email"
                                            : o == "phone" ? "Text message"
                                            : o
                                        );
                                    how.SelectedIndex = 0; // sends the code when it's email or text
                                    code.Focus();
                                }
                            )
                        )
                );
            }
            catch (Exception x)
            {
                Fail(x.Message);
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    void SendCode()
    {
        if (two == null || how.SelectedIndex < 0)
            return;
        var option = two.Options[how.SelectedIndex];
        if (option == "authenticator")
        {
            state.ForeColor = Theme.Dim;
            state.Text = "Enter the code from your authenticator app.";
            return;
        }
        Busy("Asking Rumble to send a code\u2026");
        new Thread(() =>
        {
            try
            {
                var to = RumbleStream.SendCode(two, option);
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    go.Enabled = true;
                                    state.ForeColor = Theme.Dim;
                                    state.Text = "Rumble sent a code" + (string.IsNullOrEmpty(to) ? "." : " to " + to + ".");
                                }
                            )
                        )
                );
            }
            catch (Exception x)
            {
                Fail(x.Message);
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    void Second()
    {
        var c = code.Text.Trim();
        if (c == "")
        {
            Fail("Enter the code.");
            return;
        }
        Busy("Checking the code\u2026");
        new Thread(() =>
        {
            try
            {
                RumbleStream.FinishCode(two, c);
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
            }
            catch (Exception x)
            {
                Fail(x.Message);
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    // Windows: Rumble's own sign-in page (Google, Apple and two-step all work there). Linux, or if that can't open: username and password.
    public static bool Run(IWin32Window owner)
    {
        if (!Program.Linux)
        {
            var web = WebSignIn(owner);
            if (web.HasValue)
                return web.Value;
        }
        using (var f = new RumbleConnect())
        {
            f.ShowDialog(owner);
            return f.Done;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static bool? WebSignIn(IWin32Window owner)
    {
        return RumbleWebSignIn.Run(owner);
    }
}
