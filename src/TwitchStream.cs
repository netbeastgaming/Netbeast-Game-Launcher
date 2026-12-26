// Netbeast - streamer mode on Twitch
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

static class TwitchStream
{
    public const string AppsPage = "https://dev.twitch.tv/console/apps";
    public const string JustChattingId = "509658";

    // Netbeast's own Twitch app (Public client type). A public Client ID isn't a secret, so it can ship inside Netbeast.
    // When it's set, people just click Connect and enter a code at twitch.tv/activate.
    public const string BuiltInClientId = "79q7u10fyg8fi3s25nm085k1luo3jr";
    const string Scope = "channel:manage:broadcast clips:edit"; // (clips: for the clip button. Someone who connected before 1.4 gets markers until they connect again)
    static string File
    {
        get { return Path.Combine(Program.DataDir, "twitch-stream.dat"); }
    }
    static readonly object gate = new object();
    internal static string AuthBase = "https://id.twitch.tv/oauth2/",
        ApiBase = "https://api.twitch.tv/helix/"; // swapped only by tests
    static string clientId,
        refresh,
        access,
        userId,
        login;
    static DateTime accessUntil;
    static volatile bool loaded;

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
            if (!System.IO.File.Exists(File))
                return;
            var p = Encoding.UTF8.GetString(Protect(System.IO.File.ReadAllBytes(File), false)).Split('\n');
            if (p.Length >= 4)
            {
                clientId = p[0];
                refresh = p[1];
                userId = p[2];
                login = p[3];
            }
        }
        catch
        {
            clientId = refresh = userId = login = null;
        }
    }

    static void Save()
    {
        Directory.CreateDirectory(Program.DataDir);
        System.IO.File.WriteAllBytes(File, Protect(Encoding.UTF8.GetBytes(clientId + "\n" + refresh + "\n" + userId + "\n" + login), true));
    }

    static byte[] Protect(byte[] data, bool protect)
    {
        return protect ? Secret.Protect(data) : Secret.Unprotect(data);
    }

    public static bool Connected
    {
        get
        {
            Load();
            return !string.IsNullOrEmpty(refresh) && !string.IsNullOrEmpty(userId);
        }
    }
    public static string Login
    {
        get
        {
            Load();
            return login ?? "";
        }
    }
    public static string SavedClientId
    {
        get
        {
            Load();
            return clientId ?? "";
        }
    }

    public static void Disconnect()
    {
        lock (gate)
        {
            refresh = access = userId = login = null;
            loaded = true;
            Program.Try(() => System.IO.File.Delete(File));
        }
    }

    // ---------- signing in with a code ----------
    public class DeviceCode
    {
        public string Device,
            User,
            Uri;
        public int Interval,
            ExpiresIn;
    }

    public static DeviceCode Begin(string id)
    {
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded";
            var json = w.UploadString(
                AuthBase + "device",
                "client_id=" + Uri.EscapeDataString(id) + "&scopes=" + Uri.EscapeDataString(Scope)
            );
            int interval,
                expires;
            int.TryParse(Json.Number(json, "interval"), out interval);
            int.TryParse(Json.Number(json, "expires_in"), out expires);
            return new DeviceCode
            {
                Device = Json.Text(json, "device_code"),
                User = Json.Text(json, "user_code"),
                Uri = Json.Text(json, "verification_uri"),
                Interval = Math.Max(2, interval),
                ExpiresIn = expires > 0 ? expires : 1800,
            };
        }
    }

    // Asks once whether the person has approved; null while waiting, "" when done, or an error message
    public static string Poll(string id, DeviceCode code)
    {
        string json;
        try
        {
            using (var w = Web.Client())
            {
                w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded";
                json = w.UploadString(
                    AuthBase + "token",
                    "client_id="
                        + Uri.EscapeDataString(id)
                        + "&scopes="
                        + Uri.EscapeDataString(Scope)
                        + "&device_code="
                        + Uri.EscapeDataString(code.Device)
                        + "&grant_type="
                        + Uri.EscapeDataString("urn:ietf:params:oauth:grant-type:device_code")
                );
            }
        }
        catch (WebException x)
        {
            var body = Body(x);
            if (body.Contains("authorization_pending") || body.Contains("slow_down"))
                return null;
            if (body.Contains("invalid device code") || body.Contains("expired"))
                return "The code expired. Click Connect to get a new one.";
            if (body.Contains("access_denied"))
                return "Access wasn't allowed on Twitch.";
            return "Twitch said: " + (body != "" ? body : x.Message);
        }
        var token = Json.Text(json, "access_token");
        if (token == "")
            return "Twitch didn't send a sign-in.";
        // who signed in
        var me = Helix("GET", "users", null, id, token);
        lock (gate)
        {
            clientId = id;
            access = token;
            refresh = Json.Text(json, "refresh_token");
            int secs;
            int.TryParse(Json.Number(json, "expires_in"), out secs);
            accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, secs - 120));
            userId = Json.Text(me, "id");
            login = Json.Text(me, "display_name");
            if (login == "")
                login = Json.Text(me, "login");
            loaded = true;
            Save();
        }
        return "";
    }

    static string Body(WebException x)
    {
        try
        {
            using (var r = new StreamReader(x.Response.GetResponseStream()))
                return r.ReadToEnd();
        }
        catch
        {
            return "";
        }
    }

    // ---------- calls ----------
    static string Token()
    {
        lock (gate)
        {
            Load();
            if (string.IsNullOrEmpty(refresh))
                throw new InvalidOperationException("Twitch isn't connected.");
            if (access != null && DateTime.UtcNow < accessUntil)
                return access;
            string json;
            try
            {
                using (var w = Web.Client())
                {
                    w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded";
                    json = w.UploadString(
                        AuthBase + "token",
                        "client_id="
                            + Uri.EscapeDataString(clientId)
                            + "&grant_type=refresh_token&refresh_token="
                            + Uri.EscapeDataString(refresh)
                    );
                }
            }
            catch (WebException x)
            {
                if (StreamHealth.Refused(x))
                    throw Dropped();
                throw;
            }
            var got = Json.Text(json, "access_token");
            if (got == "")
                throw new InvalidOperationException("Twitch's answer made no sense"); // a hotel or caf\u00E9 Wi-Fi sign-in page, say
            access = got;
            var next = Json.Text(json, "refresh_token");
            if (next != "")
                refresh = next; // the old one only works once
            int secs;
            int.TryParse(Json.Number(json, "expires_in"), out secs);
            accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, secs - 120));
            Save();
            return access;
        }
    }

    static Exception Dropped()
    {
        Disconnect();
        StreamHealth.MarkLost("Twitch");
        return new InvalidOperationException("Twitch signed Netbeast out. Connect again in Settings \u2192 Streaming.");
    }

    // Asks Twitch whether the sign-in still works; throws when it doesn't (signed out) or can't be reached
    public static void Check()
    {
        for (int i = 0; ; i++)
        {
            var t = Token();
            try
            {
                using (var w = Web.Client())
                {
                    w.Headers[HttpRequestHeader.Authorization] = "OAuth " + t;
                    w.DownloadString(AuthBase + "validate");
                }
                return;
            }
            catch (WebException x)
            {
                if (!StreamHealth.Unauthorized(x))
                    throw;
                if (i > 0)
                    throw Dropped();
                lock (gate)
                    if (access == t)
                        access = null; // ended early: try once more with a new one
            }
        }
    }

    static string Helix(string method, string path, string body, string id, string token)
    {
        using (var w = Web.Client())
        {
            w.Headers["Client-Id"] = id;
            w.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            if (method == "GET")
                return w.DownloadString(ApiBase + path);
            w.Headers[HttpRequestHeader.ContentType] = "application/json";
            return w.UploadString(ApiBase + path, method, body ?? "{}");
        }
    }

    static string Call(string method, string path, string body = null)
    {
        var t = Token();
        return Helix(method, path, body, clientId, t);
    }

    public static bool Live()
    {
        return Json.Text(Call("GET", "streams?user_id=" + userId), "type") == "live";
    }

    // Twitch's category for a game: the exact name first, then the closest search result
    public static string CategoryFor(string name, out string found)
    {
        found = null;
        var clean = Igdb.Clean(name);
        var exact = Call("GET", "games?name=" + Uri.EscapeDataString(clean));
        var id = Json.Text(exact, "id");
        if (id != "")
        {
            found = Json.Text(exact, "name");
            return id;
        }
        var search = Json.Parse(Call("GET", "search/categories?first=10&query=" + Uri.EscapeDataString(clean)));
        var list = Json.At(search, "data") as List<object>;
        if (list == null || list.Count == 0)
            return null;
        Func<string, string> key = s => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
        var best = list.FirstOrDefault(c => key(Json.At(c, "name") as string) == key(clean)) ?? list[0];
        found = Json.At(best, "name") as string;
        return Json.At(best, "id") as string;
    }

    // The last half minute or so as a clip; gives the page where it can be trimmed
    public static string Clip()
    {
        return Json.Text(Call("POST", "clips?broadcaster_id=" + userId), "edit_url");
    }

    // A spot in the stream to find back in Twitch's Highlighter
    public static void Marker(string about)
    {
        Call(
            "POST",
            "streams/markers",
            "{\"user_id\":\""
                + StreamJson.Escape(userId)
                + "\",\"description\":\""
                + StreamJson.Escape((about ?? "").Length > 140 ? about.Substring(0, 140) : about)
                + "\"}"
        );
    }

    // The channel's title and tags now
    static StreamSetup Now()
    {
        var d = (
            Json.At(Json.Parse(Call("GET", "channels?broadcaster_id=" + userId)), "data") as List<object> ?? new List<object>()
        ).FirstOrDefault();
        return new StreamSetup
        {
            Title = Json.At(d, "title") as string ?? "",
            Tags = string.Join(",", (Json.At(d, "tags") as List<object> ?? new List<object>()).Select(t => t as string ?? "").ToArray()),
        };
    }

    // Title and tags for a game that has its own; yours are kept, and put back once a game (or none) without its own comes - unless you changed them meanwhile
    public static void SetChannel(string title, string categoryId, StreamSetup own, bool titleIsOwn)
    {
        var yours = StreamSetups.Yours;
        bool ownTags = own != null && own.Tags != "",
            special = ownTags || titleIsOwn;
        List<string> tags = ownTags ? StreamSetups.Tidy(own.Tags) : null;
        if (special || yours != null)
        {
            var now = Now();
            if (yours == null)
            {
                StreamSetups.KeepYours(now);
                yours = StreamSetups.Yours;
            }
            var set = StreamSetups.Last;
            if (tags == null && set.Tags != "" && set.Tags == now.Tags)
                tags = yours.Tags.Split(',').Where(t => t != "").ToList();
            if (title == null && set.Title != "" && set.Title == now.Title && yours.Title != "")
                title = yours.Title;
        }
        SetChannel(title, categoryId, tags);
        if (special)
            StreamSetups.Last = new StreamSetup
            {
                Title = titleIsOwn ? title ?? "" : "",
                Tags = ownTags ? string.Join(",", tags.ToArray()) : "",
            };
        else if (yours != null)
            StreamSetups.ForgetYours();
    }

    // Changes the category (and the title and tags, when given)
    public static void SetChannel(string title, string categoryId, List<string> tags = null)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(categoryId))
            parts.Add("\"game_id\":\"" + StreamJson.Escape(categoryId) + "\"");
        if (title != null)
            parts.Add("\"title\":\"" + StreamJson.Escape(title) + "\"");
        if (tags != null)
            parts.Add("\"tags\":[" + string.Join(",", tags.Select(t => "\"" + StreamJson.Escape(t) + "\"").ToArray()) + "]");
        if (parts.Count == 0)
            return;
        Call("PATCH", "channels?broadcaster_id=" + userId, "{" + string.Join(",", parts.ToArray()) + "}");
    }

    // Category names for the dropdown: Twitch's most watched right now, or those matching what's typed
    public static List<string> CategoryNames(string query)
    {
        var json = string.IsNullOrWhiteSpace(query)
            ? Call("GET", "games/top?first=100")
            : Call("GET", "search/categories?first=25&query=" + Uri.EscapeDataString(query.Trim()));
        var list = Json.At(Json.Parse(json), "data") as List<object> ?? new List<object>();
        return list.Select(c => Json.At(c, "name") as string).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
    }

    // A category by its exact name ("Just Chatting", "Music"...)
    public static string CategoryNamed(string name)
    {
        if (string.Equals(name, "Just Chatting", StringComparison.OrdinalIgnoreCase))
            return JustChattingId;
        string found;
        return CategoryFor(name, out found);
    }
}
