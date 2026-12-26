// Netbeast - streamer mode on YouTube
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// ---------- YouTube (YouTube Data API) ----------
static class YouTubeStream
{
    public const string ConsolePage = "https://console.cloud.google.com/apis/credentials";

    // Netbeast's own Google app. Google treats the secret of an installed app (TV / desktop) as not confidential,
    // so it ships inside Netbeast and people just enter a code at google.com/device.
    public const string BuiltInClientId = "479412499112-6qcmiiplklpgle0kgjrk9ctc1df9fuke.apps.googleusercontent.com";

    // The secret lives in BuiltInKeys.cs, which stays out of the public repo (build.sh / build.bat make an empty one when it's missing)
    public static string BuiltInSecret
    {
        get { return BuiltInKeys.GoogleSecret; }
    }
    const string Scope = "https://www.googleapis.com/auth/youtube";
    internal static string OAuthBase = "https://oauth2.googleapis.com"; // swapped only by tests
    internal static string ApiBase = "https://www.googleapis.com/youtube/v3/";
    public static string Redirect
    {
        get { return "http://127.0.0.1:" + BrowserSignIn.Port + "/callback"; }
    }
    static string access;
    static DateTime accessUntil;
    static readonly object gate = new object();
    public const string PrivacyPage = "https://netbeastgaming.github.io/privacy.html";
    public const string YouTubeTerms = "https://www.youtube.com/t/terms";
    public const string GooglePrivacy = "https://policies.google.com/privacy";

    public static bool Connected
    {
        get { return StreamAccounts.Get("yt.refresh") != ""; }
    }
    public static string Login
    {
        get { return StreamAccounts.Get("yt.name"); }
    }

    // Signs out and tells Google to cancel Netbeast's access too, so nothing is left behind
    public static void Disconnect()
    {
        string token;
        lock (gate)
        {
            token = StreamAccounts.Get("yt.refresh");
            access = null;
            StreamAccounts.Set("yt.refresh", null, "yt.name", null, "yt.nameAt", null);
        }
        if (token != "")
            new Thread(() => Program.Try(() => BrowserSignIn.Post(OAuthBase + "/revoke", BrowserSignIn.Form("token", token))))
            {
                IsBackground = true,
            }.Start();
    }

    public static void SignIn(string id, string secret, Func<bool> cancelled)
    {
        var verifier = BrowserSignIn.NewVerifier();
        var state = BrowserSignIn.NewVerifier().Substring(0, 16);
        var url =
            "https://accounts.google.com/o/oauth2/v2/auth?"
            + BrowserSignIn.Form(
                "response_type",
                "code",
                "client_id",
                id,
                "redirect_uri",
                Redirect,
                "scope",
                "https://www.googleapis.com/auth/youtube",
                "code_challenge",
                BrowserSignIn.Challenge(verifier),
                "code_challenge_method",
                "S256",
                "access_type",
                "offline",
                "prompt",
                "consent",
                "state",
                state
            );
        var code = BrowserSignIn.WaitForCode(url, state, cancelled);
        var json = BrowserSignIn.Post(
            OAuthBase + "/token",
            BrowserSignIn.Form(
                "grant_type",
                "authorization_code",
                "client_id",
                id,
                "client_secret",
                secret,
                "redirect_uri",
                Redirect,
                "code_verifier",
                verifier,
                "code",
                code
            )
        );
        var refresh = Json.Text(json, "refresh_token");
        if (refresh == "")
            throw new InvalidOperationException("Google didn't give Netbeast a lasting sign-in. Try again.");
        lock (gate)
        {
            Keep(json);
            StreamAccounts.Set("yt.id", id, "yt.secret", secret, "yt.refresh", refresh);
        }
        RefreshName();
    }

    // ---------- signing in with a code at google.com/device ----------
    public static TwitchStream.DeviceCode Begin(string id)
    {
        string json;
        try
        {
            json = BrowserSignIn.Post(OAuthBase + "/device/code", BrowserSignIn.Form("client_id", id, "scope", Scope));
        }
        catch (WebException x)
        {
            var body = Body(x);
            // only "TVs and Limited Input devices" apps can use codes; a Desktop app signs in through the browser instead
            if (
                body.Contains("invalid_client")
                || body.Contains("unauthorized_client")
                || body.IndexOf("client type", StringComparison.OrdinalIgnoreCase) >= 0
            )
                throw new NotSupportedException(body);
            throw new InvalidOperationException(Reason(body, x.Message));
        }
        int interval,
            expires;
        int.TryParse(Json.Number(json, "interval"), out interval);
        int.TryParse(Json.Number(json, "expires_in"), out expires);
        var uri = Json.Text(json, "verification_url");
        if (uri == "")
            uri = Json.Text(json, "verification_uri");
        return new TwitchStream.DeviceCode
        {
            Device = Json.Text(json, "device_code"),
            User = Json.Text(json, "user_code"),
            Uri = uri,
            Interval = Math.Max(5, interval),
            ExpiresIn = expires > 0 ? expires : 1800,
        };
    }

    // null while waiting, "" when connected, otherwise what went wrong
    public static string Poll(string id, string secret, TwitchStream.DeviceCode code)
    {
        string json;
        try
        {
            json = BrowserSignIn.Post(
                OAuthBase + "/token",
                BrowserSignIn.Form(
                    "client_id",
                    id,
                    "client_secret",
                    secret,
                    "device_code",
                    code.Device,
                    "grant_type",
                    "urn:ietf:params:oauth:grant-type:device_code"
                )
            );
        }
        catch (WebException x)
        {
            var body = Body(x);
            if (body.Contains("authorization_pending"))
                return null;
            if (body.Contains("slow_down"))
            {
                code.Interval += 5;
                return null;
            }
            if (body.Contains("access_denied"))
                return "Access wasn't allowed on Google. If it said the app is only for testers, ask the Netbeast developer to add your Google account.";
            if (body.Contains("expired_token"))
                return "The code expired. Close this and click Connect again.";
            return "Google said: " + Reason(body, x.Message);
        }
        var refresh = Json.Text(json, "refresh_token");
        if (refresh == "")
            return "Google didn't give Netbeast a lasting sign-in. Try again.";
        lock (gate)
        {
            Keep(json);
            StreamAccounts.Set("yt.id", id, "yt.secret", secret, "yt.refresh", refresh);
        }
        RefreshName();
        return "";
    }

    static string Body(WebException x)
    {
        return x.Message ?? "";
    } // BrowserSignIn.Post puts Google's reply in the message

    static string Reason(string body, string fallback)
    {
        var d = Json.Text(body, "error_description");
        if (d != "")
            return d;
        var e = Json.Text(body, "error");
        return e != "" ? e : fallback;
    }

    // "By connecting, you agree to the YouTube Terms of Service. Google Privacy Policy · Netbeast privacy policy"
    public static LinkLabel LegalLinks(Point at, int width)
    {
        var parts = new[]
        {
            new string[] { "By connecting, you agree to the ", null },
            new string[] { "YouTube Terms of Service", YouTubeTerms },
            new string[] { ". Netbeast uses YouTube API Services. ", null },
            new string[] { "Google Privacy Policy", GooglePrivacy },
            new string[] { "  \u00B7  ", null },
            new string[] { "Netbeast privacy policy", PrivacyPage },
        };
        var l = new LinkLabel
        {
            Location = at,
            Size = new Size(width, 40),
            ForeColor = Theme.Dim,
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
            Font = Theme.Font(8.5f),
        };
        l.Text = string.Concat(parts.Select(p => p[0]).ToArray());
        l.Links.Clear();
        int pos = 0;
        foreach (var p in parts)
        {
            if (p[1] != null)
                l.Links.Add(pos, p[0].Length, p[1]);
            pos += p[0].Length;
        }
        l.LinkClicked += (o, e) => Program.Try(() => Program.Open((string)e.Link.LinkData));
        return l;
    }

    // The channel name shown in Settings; fetched again at most once a day so the saved copy never goes stale
    static void RefreshName()
    {
        Program.Try(() =>
        {
            var me = Call("GET", "channels?part=snippet&mine=true", null);
            var name = Json.Text(me, "title");
            StreamAccounts.Set("yt.name", name != "" ? name : "your channel", "yt.nameAt", DateTime.UtcNow.Ticks.ToString());
        });
        if (StreamAccounts.Get("yt.name") == "")
            StreamAccounts.Set("yt.name", "your channel");
    }

    static void Keep(string json)
    {
        access = Json.Text(json, "access_token");
        int secs;
        int.TryParse(Json.Number(json, "expires_in"), out secs);
        accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, secs - 120));
        long at;
        long.TryParse(StreamAccounts.Get("yt.nameAt"), out at);
        if (
            StreamAccounts.Get("yt.refresh") != ""
            && (DateTime.UtcNow - new DateTime(Math.Max(0, Math.Min(at, DateTime.MaxValue.Ticks)), DateTimeKind.Utc)).TotalDays > 1
        )
            new Thread(RefreshName) { IsBackground = true }.Start();
    }

    static string Token()
    {
        lock (gate)
        {
            if (access != null && DateTime.UtcNow < accessUntil)
                return access;
            string json;
            try
            {
                json = BrowserSignIn.Post(
                    OAuthBase + "/token",
                    BrowserSignIn.Form(
                        "grant_type",
                        "refresh_token",
                        "client_id",
                        StreamAccounts.Get("yt.id"),
                        "client_secret",
                        StreamAccounts.Get("yt.secret"),
                        "refresh_token",
                        StreamAccounts.Get("yt.refresh")
                    )
                );
            }
            catch (WebException x)
            {
                if (StreamHealth.Refused(x))
                    throw Dropped();
                throw;
            } // (no internet, or Google having trouble: still signed in)
            if (Json.Text(json, "access_token") == "")
                throw new InvalidOperationException("Google's answer made no sense");
            Keep(json);
            return access;
        }
    }

    static string Call(string method, string path, string body)
    {
        try
        {
            using (var w = Web.Client())
            {
                w.Headers[HttpRequestHeader.Authorization] = "Bearer " + Token();
                if (method == "GET")
                    return w.DownloadString(ApiBase + path);
                w.Headers[HttpRequestHeader.ContentType] = "application/json";
                return w.UploadString(ApiBase + path, method, body);
            }
        }
        catch (WebException x)
        {
            throw new Exception(Explain(x));
        }
    }

    static Exception Dropped()
    {
        Disconnect();
        StreamHealth.MarkLost("YouTube");
        return new InvalidOperationException("YouTube signed Netbeast out. Connect again in Settings \u2192 Streaming.");
    }

    // Asks Google for a fresh pass, which only works while the sign-in is still good (and doesn't use any of YouTube's daily limit)
    public static void Check()
    {
        lock (gate)
        {
            access = null;
            Token();
        }
    }

    internal const string NotEnabled = "live streaming isn't enabled on your YouTube channel yet";

    // Turns YouTube's raw HTTP errors into something the person can act on
    static string Explain(WebException x)
    {
        string reason = "",
            msg = "";
        int code = 0;
        var r = x.Response as HttpWebResponse;
        if (r != null)
        {
            code = (int)r.StatusCode;
            try
            {
                using (var s = new System.IO.StreamReader(r.GetResponseStream()))
                {
                    var root = Json.Parse(s.ReadToEnd());
                    msg = Json.At(root, "error.message") as string ?? "";
                    var errs = Json.At(root, "error.errors") as List<object>;
                    if (errs != null && errs.Count > 0)
                        reason = Json.At(errs[0], "reason") as string ?? "";
                }
            }
            catch { }
        }
        if (reason == "liveStreamingNotEnabled")
            return NotEnabled;
        if (reason == "insufficientPermissions" || code == 401)
            return "YouTube needs reconnecting in Settings \u2192 Streaming";
        if (reason == "quotaExceeded" || reason == "rateLimitExceeded")
            return "YouTube's daily API limit was reached \u2014 it'll work again tomorrow";
        if (reason == "accessNotConfigured")
            return "the YouTube Data API isn't enabled for this build";
        if (code == 403)
            return "YouTube refused the change" + (reason != "" ? " (" + reason + ")" : " (403)");
        return msg != "" ? msg : x.Message;
    }

    // YouTube's video categories: Gaming while playing, otherwise the closest match to the chosen category
    public static string CategoryId(string category, bool playing)
    {
        if (playing)
            return "20";
        var c = (category ?? "").ToLowerInvariant();
        if (c.Contains("music"))
            return "10";
        if (c.Contains("sport") || c.Contains("fitness"))
            return "17";
        if (c.Contains("science") || c.Contains("technology") || c.Contains("software"))
            return "28";
        if (c.Contains("travel"))
            return "19";
        if (c.Contains("talk") || c.Contains("podcast") || c.Contains("special events"))
            return "24";
        if (c.Contains("food") || c.Contains("makers") || c.Contains("art"))
            return "26";
        return "22";
    }

    // What to send YouTube to change a video's title (null = keep) and category; null when nothing needs changing.
    // YouTube clears whatever is left out, so the stream's description, tags and languages are sent back just as they were.
    internal static string VideoChange(string id, object video, string title, string categoryId)
    {
        Func<string, string> had = k => Json.At(video, "snippet." + k) as string;
        var nowTitle = had("title") ?? "";
        if (title != null && title.Length > 100)
            title = title.Substring(0, char.IsHighSurrogate(title[99]) ? 99 : 100); // YouTube's limit
        if (had("categoryId") == categoryId && (title == null || title == nowTitle))
            return null;
        var sb = new StringBuilder(
            "{\"id\":\""
                + StreamJson.Escape(id)
                + "\",\"snippet\":{\"title\":\""
                + StreamJson.Escape(title ?? nowTitle)
                + "\",\"categoryId\":\""
                + StreamJson.Escape(categoryId)
                + "\""
        );
        foreach (var k in new[] { "description", "defaultLanguage", "defaultAudioLanguage" })
            if (had(k) != null)
                sb.Append(",\"" + k + "\":\"" + StreamJson.Escape(had(k)) + "\"");
        var tags = Json.At(video, "snippet.tags") as List<object>;
        if (tags != null)
            sb.Append(
                ",\"tags\":[" + string.Join(",", tags.OfType<string>().Select(t => "\"" + StreamJson.Escape(t) + "\"").ToArray()) + "]"
            );
        return sb.Append("}}").ToString();
    }

    // Updates the live broadcast ("active") or, when not live yet, the next scheduled one ("upcoming"); null when there's none
    public static string SetBroadcast(string title, string categoryId)
    {
        foreach (var status in new[] { "active", "upcoming" })
        {
            var list =
                Json.At(
                    Json.Parse(Call("GET", "liveBroadcasts?part=snippet&broadcastType=all&maxResults=5&broadcastStatus=" + status, null)),
                    "items"
                ) as List<object>;
            if (list == null || list.Count == 0)
                continue;
            var id = Json.At(list[0], "id") as string;
            if (string.IsNullOrEmpty(id))
                continue;
            // Title and category both live on the broadcast's video, so only that is changed. (Changing the broadcast itself means sending its start
            // time too, and YouTube refuses that once a stream has begun: "scheduledStartTimeModificationNotAllowed".)
            var video =
                Json.At(Json.Parse(Call("GET", "videos?part=snippet&id=" + Uri.EscapeDataString(id), null)), "items") as List<object>;
            if (video == null || video.Count == 0)
                throw new Exception("YouTube didn't give the stream's details, so it was left alone");
            var body = VideoChange(id, video[0], title, categoryId);
            if (body == null)
                return status; // already right (saves YouTube quota)
            Call("PUT", "videos?part=snippet", body);
            return status;
        }
        return null;
    }
}
