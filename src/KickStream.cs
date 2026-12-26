// Netbeast - streamer mode on Kick
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

// ---------- Kick (api.kick.com) ----------
static class KickStream
{
    public const string AppsPage = "https://kick.com/settings/developer";
    public static string Redirect
    {
        get { return "http://localhost:" + BrowserSignIn.Port + "/callback"; }
    }
    internal static string AuthBase = "https://id.kick.com/oauth/",
        ApiBase = "https://api.kick.com/public/"; // swapped only by tests
    static string access;
    static DateTime accessUntil;
    static readonly object gate = new object();

    public static bool Connected
    {
        get { return StreamAccounts.Get("kick.refresh") != ""; }
    }
    public static string Login
    {
        get { return StreamAccounts.Get("kick.name"); }
    }

    public static void Disconnect()
    {
        lock (gate)
        {
            access = null;
            StreamAccounts.Set("kick.refresh", null, "kick.name", null);
        }
    }

    public static void SignIn(string id, string secret, Func<bool> cancelled)
    {
        var verifier = BrowserSignIn.NewVerifier();
        var state = BrowserSignIn.NewVerifier().Substring(0, 16);
        var url =
            AuthBase
            + "authorize?"
            + BrowserSignIn.Form(
                "response_type",
                "code",
                "client_id",
                id,
                "redirect_uri",
                Redirect,
                "scope",
                "user:read channel:read channel:write",
                "code_challenge",
                BrowserSignIn.Challenge(verifier),
                "code_challenge_method",
                "S256",
                "state",
                state
            );
        var code = BrowserSignIn.WaitForCode(url, state, cancelled);
        var json = BrowserSignIn.Post(
            AuthBase + "token",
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
        lock (gate)
        {
            Keep(json);
            StreamAccounts.Set("kick.id", id, "kick.secret", secret, "kick.refresh", Json.Text(json, "refresh_token"));
        }
        Program.Try(FindName);
        if (Login == "")
            StreamAccounts.Set("kick.name", "your channel");
    }

    static void Keep(string json)
    {
        access = Json.Text(json, "access_token");
        int secs;
        int.TryParse(Json.Number(json, "expires_in"), out secs);
        accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, secs - 120));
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
                    AuthBase + "token",
                    BrowserSignIn.Form(
                        "grant_type",
                        "refresh_token",
                        "client_id",
                        StreamAccounts.Get("kick.id"),
                        "client_secret",
                        StreamAccounts.Get("kick.secret"),
                        "refresh_token",
                        StreamAccounts.Get("kick.refresh")
                    )
                );
            }
            catch (WebException x)
            {
                if (StreamHealth.Refused(x))
                    throw Dropped();
                throw;
            } // (no internet, or Kick having trouble: still signed in)
            if (Json.Text(json, "access_token") == "")
                throw new InvalidOperationException("Kick's answer made no sense");
            Keep(json);
            var next = Json.Text(json, "refresh_token");
            if (next != "")
                StreamAccounts.Set("kick.refresh", next);
            return access;
        }
    }

    static string Call(string method, string path, string body)
    {
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.Authorization] = "Bearer " + Token();
            w.Headers[HttpRequestHeader.Accept] = "application/json";
            if (method == "GET")
                return w.DownloadString(ApiBase + path);
            w.Headers[HttpRequestHeader.ContentType] = "application/json";
            return w.UploadString(ApiBase + path, method, body);
        }
    }

    static void FindName()
    {
        var name = Json.Text(Call("GET", "v1/users", null), "name");
        if (name != "")
            StreamAccounts.Set("kick.name", name);
    }

    static Exception Dropped()
    {
        Disconnect();
        StreamHealth.MarkLost("Kick");
        return new InvalidOperationException("Kick signed Netbeast out. Connect again in Settings \u2192 Streaming.");
    }

    // Reads your own channel; throws when Kick has signed Netbeast out or can't be reached
    public static void Check()
    {
        for (int i = 0; ; i++)
        {
            try
            {
                Call("GET", "v1/channels", null);
                break;
            }
            catch (WebException x)
            {
                if (!StreamHealth.Unauthorized(x))
                    throw;
                if (i > 0)
                    throw Dropped();
                lock (gate)
                    access = null; // ended early: try once more with a new one
            }
        }
        if (Login == "" || Login == "your channel")
            Program.Try(FindName);
    }

    public static string CategoryFor(string name, out string found)
    {
        found = null;
        var clean = Igdb.Clean(name);
        var list =
            Json.At(Json.Parse(Call("GET", "v2/categories?limit=10&name=" + Uri.EscapeDataString(clean), null)), "data") as List<object>;
        if (list == null || list.Count == 0)
            return null;
        Func<string, string> key = s => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
        var best = list.FirstOrDefault(c => key(Json.At(c, "name") as string) == key(clean)) ?? list[0];
        found = Json.At(best, "name") as string;
        var id = Json.At(best, "id");
        return id == null ? null : Convert.ToString(id, System.Globalization.CultureInfo.InvariantCulture);
    }

    public static void SetChannel(string title, string categoryId)
    {
        var parts = new List<string>();
        long cat;
        if (!string.IsNullOrEmpty(categoryId) && long.TryParse(categoryId, out cat))
            parts.Add("\"category_id\":" + cat);
        if (title != null)
            parts.Add("\"stream_title\":\"" + StreamJson.Escape(title) + "\"");
        if (parts.Count == 0)
            return;
        Call("PATCH", "v1/channels", "{" + string.Join(",", parts.ToArray()) + "}");
    }
}
