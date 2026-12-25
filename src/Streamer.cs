// Netbeast - streamer mode: when a game starts, the stream's title and category switch to that game;
// when it closes, they go back to Just Chatting. Twitch sign-in uses Twitch's device code flow (no password or secret kept).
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

static class TwitchStream {
  public const string AppsPage = "https://dev.twitch.tv/console/apps";
  public const string JustChattingId = "509658";
  // Netbeast's own Twitch app (Public client type). A public Client ID isn't a secret, so it can ship inside Netbeast.
  // When it's set, people just click Connect and enter a code at twitch.tv/activate.
  public const string BuiltInClientId = "79q7u10fyg8fi3s25nm085k1luo3jr";
  const string Scope = "channel:manage:broadcast clips:edit";      // (clips: for the clip button. Someone who connected before 1.4 gets markers until they connect again)
  static string File { get { return Path.Combine(Program.DataDir, "twitch-stream.dat"); } }
  static readonly object gate = new object();
  internal static string AuthBase = "https://id.twitch.tv/oauth2/", ApiBase = "https://api.twitch.tv/helix/";   // swapped only by tests
  static string clientId, refresh, access, userId, login;
  static DateTime accessUntil;
  static volatile bool loaded;

  // Read once. With a lock of its own: whoever only asks "signed in?" never waits for a conversation with the server
  static readonly object reading = new object();
  static void Load() { if (loaded) return; lock (reading) if (!loaded) try { ReadSaved(); } finally { loaded = true; } }
  static void ReadSaved() {
    try {
      if (!System.IO.File.Exists(File)) return;
      var p = Encoding.UTF8.GetString(Protect(System.IO.File.ReadAllBytes(File), false)).Split('\n');
      if (p.Length >= 4) { clientId = p[0]; refresh = p[1]; userId = p[2]; login = p[3]; }
    } catch { clientId = refresh = userId = login = null; }
  }
  static void Save() {
    Directory.CreateDirectory(Program.DataDir);
    System.IO.File.WriteAllBytes(File, Protect(Encoding.UTF8.GetBytes(clientId + "\n" + refresh + "\n" + userId + "\n" + login), true));
  }
  static byte[] Protect(byte[] data, bool protect) { return protect ? Secret.Protect(data) : Secret.Unprotect(data); }

  public static bool Connected { get { Load(); return !string.IsNullOrEmpty(refresh) && !string.IsNullOrEmpty(userId); } }
  public static string Login { get { Load(); return login ?? ""; } }
  public static string SavedClientId { get { Load(); return clientId ?? ""; } }

  public static void Disconnect() {
    lock (gate) { refresh = access = userId = login = null; loaded = true; Program.Try(() => System.IO.File.Delete(File)); }
  }

  // ---------- signing in with a code ----------
  public class DeviceCode { public string Device, User, Uri; public int Interval, ExpiresIn; }

  public static DeviceCode Begin(string id) {
    using (var w = Web.Client()) {
      w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded";
      var json = w.UploadString(AuthBase + "device", "client_id=" + Uri.EscapeDataString(id) + "&scopes=" + Uri.EscapeDataString(Scope));
      int interval, expires;
      int.TryParse(Json.Number(json, "interval"), out interval); int.TryParse(Json.Number(json, "expires_in"), out expires);
      return new DeviceCode { Device = Json.Text(json, "device_code"), User = Json.Text(json, "user_code"), Uri = Json.Text(json, "verification_uri"),
        Interval = Math.Max(2, interval), ExpiresIn = expires > 0 ? expires : 1800 };
    }
  }

  // Asks once whether the person has approved; null while waiting, "" when done, or an error message
  public static string Poll(string id, DeviceCode code) {
    string json;
    try {
      using (var w = Web.Client()) {
        w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded";
        json = w.UploadString(AuthBase + "token", "client_id=" + Uri.EscapeDataString(id) + "&scopes=" + Uri.EscapeDataString(Scope)
          + "&device_code=" + Uri.EscapeDataString(code.Device) + "&grant_type=" + Uri.EscapeDataString("urn:ietf:params:oauth:grant-type:device_code"));
      }
    } catch (WebException x) {
      var body = Body(x);
      if (body.Contains("authorization_pending") || body.Contains("slow_down")) return null;
      if (body.Contains("invalid device code") || body.Contains("expired")) return "The code expired. Click Connect to get a new one.";
      if (body.Contains("access_denied")) return "Access wasn't allowed on Twitch.";
      return "Twitch said: " + (body != "" ? body : x.Message);
    }
    var token = Json.Text(json, "access_token");
    if (token == "") return "Twitch didn't send a sign-in.";
    // who signed in
    var me = Helix("GET", "users", null, id, token);
    lock (gate) {
      clientId = id; access = token; refresh = Json.Text(json, "refresh_token");
      int secs; int.TryParse(Json.Number(json, "expires_in"), out secs);
      accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, secs - 120));
      userId = Json.Text(me, "id"); login = Json.Text(me, "display_name");
      if (login == "") login = Json.Text(me, "login");
      loaded = true;
      Save();
    }
    return "";
  }

  static string Body(WebException x) {
    try { using (var r = new StreamReader(x.Response.GetResponseStream())) return r.ReadToEnd(); } catch { return ""; }
  }

  // ---------- calls ----------
  static string Token() {
    lock (gate) {
      Load();
      if (string.IsNullOrEmpty(refresh)) throw new InvalidOperationException("Twitch isn't connected.");
      if (access != null && DateTime.UtcNow < accessUntil) return access;
      string json;
      try {
        using (var w = Web.Client()) {
          w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded";
          json = w.UploadString(AuthBase + "token", "client_id=" + Uri.EscapeDataString(clientId) + "&grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(refresh));
        }
      } catch (WebException x) {
        if (StreamHealth.Refused(x)) throw Dropped();
        throw;
      }
      var got = Json.Text(json, "access_token");
      if (got == "") throw new InvalidOperationException("Twitch's answer made no sense");      // a hotel or caf\u00E9 Wi-Fi sign-in page, say
      access = got;
      var next = Json.Text(json, "refresh_token");
      if (next != "") refresh = next;                 // the old one only works once
      int secs; int.TryParse(Json.Number(json, "expires_in"), out secs);
      accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, secs - 120));
      Save();
      return access;
    }
  }

  static Exception Dropped() { Disconnect(); StreamHealth.MarkLost("Twitch"); return new InvalidOperationException("Twitch signed Netbeast out. Connect again in Settings \u2192 Streaming."); }

  // Asks Twitch whether the sign-in still works; throws when it doesn't (signed out) or can't be reached
  public static void Check() {
    for (int i = 0; ; i++) {
      var t = Token();
      try { using (var w = Web.Client()) { w.Headers[HttpRequestHeader.Authorization] = "OAuth " + t; w.DownloadString(AuthBase + "validate"); } return; }
      catch (WebException x) {
        if (!StreamHealth.Unauthorized(x)) throw;
        if (i > 0) throw Dropped();
        lock (gate) if (access == t) access = null;            // ended early: try once more with a new one
      }
    }
  }

  static string Helix(string method, string path, string body, string id, string token) {
    using (var w = Web.Client()) {
      w.Headers["Client-Id"] = id;
      w.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
      if (method == "GET") return w.DownloadString(ApiBase + path);
      w.Headers[HttpRequestHeader.ContentType] = "application/json";
      return w.UploadString(ApiBase + path, method, body ?? "{}");
    }
  }
  static string Call(string method, string path, string body = null) { var t = Token(); return Helix(method, path, body, clientId, t); }

  public static bool Live() { return Json.Text(Call("GET", "streams?user_id=" + userId), "type") == "live"; }

  // Twitch's category for a game: the exact name first, then the closest search result
  public static string CategoryFor(string name, out string found) {
    found = null;
    var clean = Igdb.Clean(name);
    var exact = Call("GET", "games?name=" + Uri.EscapeDataString(clean));
    var id = Json.Text(exact, "id");
    if (id != "") { found = Json.Text(exact, "name"); return id; }
    var search = Json.Parse(Call("GET", "search/categories?first=10&query=" + Uri.EscapeDataString(clean)));
    var list = Json.At(search, "data") as List<object>;
    if (list == null || list.Count == 0) return null;
    Func<string, string> key = s => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
    var best = list.FirstOrDefault(c => key(Json.At(c, "name") as string) == key(clean)) ?? list[0];
    found = Json.At(best, "name") as string;
    return Json.At(best, "id") as string;
  }

  // The last half minute or so as a clip; gives the page where it can be trimmed
  public static string Clip() { return Json.Text(Call("POST", "clips?broadcaster_id=" + userId), "edit_url"); }
  // A spot in the stream to find back in Twitch's Highlighter
  public static void Marker(string about) { Call("POST", "streams/markers", "{\"user_id\":\"" + Escape(userId) + "\",\"description\":\"" + Escape((about ?? "").Length > 140 ? about.Substring(0, 140) : about) + "\"}"); }
  // The channel's title and tags now
  static StreamSetup Now() { var d = (Json.At(Json.Parse(Call("GET", "channels?broadcaster_id=" + userId)), "data") as List<object> ?? new List<object>()).FirstOrDefault(); return new StreamSetup { Title = Json.At(d, "title") as string ?? "", Tags = string.Join(",", (Json.At(d, "tags") as List<object> ?? new List<object>()).Select(t => t as string ?? "").ToArray()) }; }

  // Title and tags for a game that has its own; yours are kept, and put back once a game (or none) without its own comes - unless you changed them meanwhile
  public static void SetChannel(string title, string categoryId, StreamSetup own, bool titleIsOwn) {
    var yours = StreamSetups.Yours; bool ownTags = own != null && own.Tags != "", special = ownTags || titleIsOwn; List<string> tags = ownTags ? StreamSetups.Tidy(own.Tags) : null;
    if (special || yours != null) {
      var now = Now(); if (yours == null) { StreamSetups.KeepYours(now); yours = StreamSetups.Yours; } var set = StreamSetups.Last;
      if (tags == null && set.Tags != "" && set.Tags == now.Tags) tags = yours.Tags.Split(',').Where(t => t != "").ToList();
      if (title == null && set.Title != "" && set.Title == now.Title && yours.Title != "") title = yours.Title;
    }
    SetChannel(title, categoryId, tags);
    if (special) StreamSetups.Last = new StreamSetup { Title = titleIsOwn ? title ?? "" : "", Tags = ownTags ? string.Join(",", tags.ToArray()) : "" }; else if (yours != null) StreamSetups.ForgetYours();
  }

  // Changes the category (and the title and tags, when given)
  public static void SetChannel(string title, string categoryId, List<string> tags = null) {
    var parts = new List<string>();
    if (!string.IsNullOrEmpty(categoryId)) parts.Add("\"game_id\":\"" + Escape(categoryId) + "\"");
    if (title != null) parts.Add("\"title\":\"" + Escape(title) + "\"");
    if (tags != null) parts.Add("\"tags\":[" + string.Join(",", tags.Select(t => "\"" + Escape(t) + "\"").ToArray()) + "]");
    if (parts.Count == 0) return;
    Call("PATCH", "channels?broadcaster_id=" + userId, "{" + string.Join(",", parts.ToArray()) + "}");
  }

  // Category names for the dropdown: Twitch's most watched right now, or those matching what's typed
  public static List<string> CategoryNames(string query) {
    var json = string.IsNullOrWhiteSpace(query) ? Call("GET", "games/top?first=100") : Call("GET", "search/categories?first=25&query=" + Uri.EscapeDataString(query.Trim()));
    var list = Json.At(Json.Parse(json), "data") as List<object> ?? new List<object>();
    return list.Select(c => Json.At(c, "name") as string).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
  }

  // A category by its exact name ("Just Chatting", "Music"...)
  public static string CategoryNamed(string name) {
    if (string.Equals(name, "Just Chatting", StringComparison.OrdinalIgnoreCase)) return JustChattingId;
    string found; return CategoryFor(name, out found);
  }

  static string Escape(string s) {
    var sb = new StringBuilder();
    foreach (var c in s ?? "") {
      if (c == '"' || c == '\\') sb.Append('\\').Append(c);
      else if (c < ' ') sb.AppendFormat("\\u{0:x4}", (int)c);
      else sb.Append(c);
    }
    return sb.ToString();
  }
}

static class StreamerMode {
  public static event Action<string> Status;         // what just happened, for the status line
  static int round;

  // Non-game categories to pick from (the box also takes any other category name)
  public static readonly string[] IdleCategories = { "Just Chatting", "Music", "Art", "Talk Shows & Podcasts", "Science & Technology", "Software and Game Development",
    "ASMR", "Food & Drink", "Sports", "Fitness & Health", "Travel & Outdoors", "Makers & Crafting", "Special Events", "Games + Demos" };

  public static string IdleCategory { get { var c = (Settings.StreamIdleCategory ?? "").Trim(); return c == "" ? "Just Chatting" : c; } }

  public static string TitleFor(Game g) {
    var t = StreamSetups.Get(g).Title; if (t == "") t = (Settings.StreamPlayingTitle ?? "").Trim();      // the game's own first
    if (t == "") t = "Playing {game}";
    t = t.Replace("{game}", g.Name);
    return t.Length > 140 ? t.Substring(0, 140) : t;   // Twitch titles are limited to 140 characters
  }
  static string IdleTitle() { var t = (Settings.StreamIdleTitle ?? "").Trim(); if (t == "") t = IdleCategory; return t.Length > 140 ? t.Substring(0, 140) : t; }

  static bool AnyConnected {
    get { return (Settings.StreamTwitch && TwitchStream.Connected) || (Settings.StreamKick && KickStream.Connected) || (Settings.StreamYouTube && YouTubeStream.Connected) || (Settings.StreamRumble && RumbleStream.Connected) || (Settings.StreamTikTok && SELiveTikTok.Found); }
  }

  // No game running: make sure every connected platform shows the not-playing category (Just Chatting by default)
  public static void EnsureIdle() { if (Settings.StreamerMode && PlayTracker.Current == null && AnyConnected) Switch(null); }

  public static void GameStarted(Game g) { if (Settings.StreamerMode && g != null) Obs.SceneFor(g); if (Settings.StreamerMode && g != null && AnyConnected) Switch(g); }
  // Switched on or off by hand. On during a game: the stream follows it straight away (with no game, Netbeast's regular look-round does it).
  public static bool NothingConnected { get { return !AnyConnected; } }
  public static void Turn(bool on) {
    Settings.StreamerMode = on; Settings.Save();
    if (!on) Interlocked.Increment(ref round);                // a change still on its way stops here
    else if (PlayTracker.Shown != null) GameStarted(PlayTracker.Shown);
  }
  public static void GameEnded() { if (Settings.StreamerMode) Obs.SceneFor(null); if (Settings.StreamerMode && AnyConnected) Switch(null); }

  // Changes each connected platform's category (and title, if that's turned on) in the background; a later change wins
  public static void Switch(Game g) { Switch(g, null); }

  const string NotLive = "stream is not live";
  static readonly string[] order = { "Twitch", "Kick", "YouTube", "Rumble", "TikTok" };
  static Dictionary<string, string> last = new Dictionary<string, string>();      // what each platform said last time
  static DateTime lookAgain = DateTime.MaxValue;
  // A platform that wasn't live may be by now: look again every few minutes, at that platform only (a category changed by hand elsewhere stays)
  public static void LookAgainIfDue() {
    if (!Settings.StreamerMode || DateTime.UtcNow < lookAgain) return;
    lookAgain = DateTime.MaxValue; string[] off; lock (order) off = last.Where(x => x.Value == NotLive).Select(x => x.Key).ToArray();
    if (off.Length > 0) Switch(PlayTracker.Shown, off);
  }
  static void Switch(Game g, string[] only) {
    int mine = Interlocked.Increment(ref round);
    new Thread(() => {
      var said = new Dictionary<string, string>(); var failed = new List<string>(); var done = new List<string>();
      if (only != null) lock (order) foreach (var x in last) said[x.Key] = x.Value;
      var own = StreamSetups.Get(g); string title = !Settings.StreamChangeTitle && own.Title == "" ? null : g != null ? TitleFor(g) : IdleTitle();
      string wanted = g != null ? g.Name : IdleCategory;
      Action<string, Func<string>> each = (platform, work) => {
        if (mine != round || (only != null && !only.Contains(platform))) return;
        try { var r = work(); if (r != null) said[platform] = r; }
        catch (Exception x) { said[platform] = "couldn't update (" + x.Message + ")"; if (platform != "TikTok") failed.Add(platform); }
      };
      foreach (var p in StreamHealth.NeedReconnecting()) done.Add(p + ": needs reconnecting");
      if (Settings.StreamTwitch && TwitchStream.Connected) each("Twitch", () => {
        if (Settings.StreamOnlyLive && !TwitchStream.Live()) return NotLive;
        string found = null; var cat = g != null ? TwitchStream.CategoryFor(g.Name, out found) : TwitchStream.CategoryNamed(IdleCategory);
        if (cat == null && title == null && own.Tags == "" && StreamSetups.Yours == null) return "no category called " + wanted;
        TwitchStream.SetChannel(title, cat, own, own.Title != "" && !Settings.StreamChangeTitle);
        return cat == null ? "title only (no category called " + wanted + ")" : (found ?? wanted);
      });
      if (Settings.StreamKick && KickStream.Connected) each("Kick", () => {
        string found; var cat = KickStream.CategoryFor(wanted, out found);
        if (cat == null && title == null) return "no category called " + wanted;
        KickStream.SetChannel(title, cat);
        return cat == null ? "title only (no category called " + wanted + ")" : (found ?? wanted);
      });
      if (Settings.StreamYouTube && YouTubeStream.Connected) each("YouTube", () => {
        var cat = YouTubeStream.CategoryId(IdleCategory, g != null);
        // offline, YouTube still keeps the next stream ready: that one gets the category too, so it's right from the start
        try { if (YouTubeStream.SetBroadcast(title, cat) == "active") return g != null ? "Gaming" : "category for " + IdleCategory; }
        catch (Exception x) { if (x.Message != YouTubeStream.NotEnabled) throw; }       // a channel that hasn't got live streaming can't be live either
        return NotLive;
      });
      if (Settings.StreamRumble && RumbleStream.Connected) each("Rumble", () => {
        var set = RumbleStream.SetCategory(g != null ? g.Name : null, IdleCategory);
        return set ?? NotLive;
      });
      if (Settings.StreamTikTok && SELiveTikTok.Found) each("TikTok", () => {
        string twitchId = null;
        if (TwitchStream.Connected) Program.Try(() => { string f; twitchId = g != null ? TwitchStream.CategoryFor(g.Name, out f) : TwitchStream.CategoryNamed(IdleCategory); });
        return SELiveTikTok.Switch(g, IdleCategory, title, twitchId);
      });
      if (failed.Count > 0) StreamHealth.Run(failed);              // was it signed out?
      if (mine != round) return;
      lock (order) { last = said; lookAgain = said.ContainsValue(NotLive) ? DateTime.UtcNow.AddMinutes(5) : DateTime.MaxValue; }
      foreach (var p in order) if (said.ContainsKey(p)) done.Add(p + ": " + said[p]);
      if (done.Count > 0) Report(mine, "Streamer mode \u2014 " + string.Join("  \u00B7  ", done.ToArray()));
    }) { IsBackground = true }.Start();
  }

  static void Report(int mine, string message) { if (mine != round) return; var s = Status; if (s != null) Program.Try(() => s(message)); }
}

// Signing in with a code (Twitch at twitch.tv/activate, YouTube at google.com/device): shows the code and waits for approval
class CodeConnect : Form {
  readonly string platform;
  readonly Func<TwitchStream.DeviceCode> begin;
  readonly Func<TwitchStream.DeviceCode, string> poll;
  readonly Label code = new Label { Location = new Point(24, 112), Size = new Size(412, 56), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Consolas", 26, FontStyle.Bold), BackColor = Theme.PanelHi, ForeColor = Color.White };
  readonly Label state = new Label { Location = new Point(24, 224), Size = new Size(412, 40), ForeColor = Theme.Dim };
  readonly Button open;
  TwitchStream.DeviceCode device;
  volatile bool closing;
  public bool Done, OwnKeys, WrongClientType;

  CodeConnect(string platform, string site, string fallbackPage, string why, Func<TwitchStream.DeviceCode> begin, Func<TwitchStream.DeviceCode, string> poll, bool legal) {
    this.platform = platform; this.begin = begin; this.poll = poll;
    Text = "Connect " + platform; ClientSize = new Size(460, 320); FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
    MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10);
    Native.BlackTitleBar(this);
    Controls.Add(new Label { Text = "Connect Netbeast to your " + platform + " channel", Location = new Point(24, 20), AutoSize = true, Font = Theme.Font(13, FontStyle.Bold) });
    Controls.Add(new Label { Text = "Open " + site + ", sign in if asked, and enter this code. " + why, Location = new Point(24, 50), Size = new Size(412, 58), ForeColor = Color.Gainsboro });
    code.Text = "\u2026";
    open = Theme.FlatButton("Open " + site, 240, 36);
    open.TextAlign = ContentAlignment.MiddleCenter; open.Padding = Padding.Empty; open.BackColor = Theme.Accent; open.Location = new Point(24, 178); open.Enabled = false;
    open.Click += delegate { if (device != null) Program.Try(() => Program.Open(device.Uri != "" ? device.Uri : fallbackPage)); };
    var copy = Theme.FlatButton("Copy code", 110, 36);
    copy.TextAlign = ContentAlignment.MiddleCenter; copy.Padding = Padding.Empty; copy.BackColor = Theme.PanelHi; copy.Location = new Point(272, 178);
    copy.Click += delegate { if (device != null) Program.Try(() => Clipboard.SetText(device.User)); };
    var own = new LinkLabel { Text = "Use my own app keys instead", AutoSize = true, Location = new Point(24, 278), LinkColor = Theme.Dim, ActiveLinkColor = Color.White };
    own.LinkClicked += delegate { OwnKeys = true; Close(); };
    var cancel = Theme.FlatButton("Cancel", 100, 36);
    cancel.TextAlign = ContentAlignment.MiddleCenter; cancel.Padding = Padding.Empty; cancel.BackColor = Theme.PanelHi; cancel.Location = new Point(336, 268);
    cancel.DialogResult = DialogResult.Cancel; CancelButton = cancel;
    Controls.AddRange(new Control[] { code, open, copy, state, own, cancel });
    if (legal) {   // YouTube's rules: say that connecting means agreeing to its terms, and link the privacy policies
      ClientSize = new Size(460, 370); own.Top += 50; cancel.Top += 50;
      Controls.Add(YouTubeStream.LegalLinks(new Point(24, 270), 412));
    }
    state.Text = "Getting a code from " + platform + "\u2026";
    Shown += delegate { Start(); };
    FormClosing += delegate { closing = true; };
  }

  void Start() {
    new Thread(() => {
      try { device = begin(); }
      catch (NotSupportedException) {   // the built-in app can't use codes; the caller signs in through the browser instead
        Program.Try(() => BeginInvoke((Action)(() => { WrongClientType = true; Close(); }))); return;
      }
      catch (Exception x) { Show(platform + " didn't give a code: " + x.Message); return; }
      Program.Try(() => BeginInvoke((Action)(() => { code.Text = device.User; open.Enabled = true; state.Text = "Waiting for you to enter the code on " + platform + "\u2026"; })));
      var until = DateTime.UtcNow.AddSeconds(device.ExpiresIn);
      while (!closing && DateTime.UtcNow < until) {
        Thread.Sleep(device.Interval * 1000);
        if (closing) return;
        string result;
        try { result = poll(device); } catch (Exception x) { result = x.Message; }
        if (result == null) continue;
        if (result == "") { Program.Try(() => BeginInvoke((Action)(() => { Done = true; DialogResult = DialogResult.OK; Close(); }))); return; }
        Show(result); return;
      }
      if (!closing) Show("The code expired. Close this and click Connect again.");
    }) { IsBackground = true }.Start();
  }

  void Show(string message) { Program.Try(() => BeginInvoke((Action)(() => state.Text = message))); }

  // Done, or the person chose their own keys (ownKeys), or the app needs the browser instead (wrongType)
  public static bool Run(IWin32Window owner, string platform, string site, string fallbackPage, string why,
                         Func<TwitchStream.DeviceCode> begin, Func<TwitchStream.DeviceCode, string> poll, out bool ownKeys, out bool wrongType, bool legal = false) {
    using (var f = new CodeConnect(platform, site, fallbackPage, why, begin, poll, legal)) { f.ShowDialog(owner); ownKeys = f.OwnKeys; wrongType = f.WrongClientType; return f.Done; }
  }
}

static class TwitchConnect {
  public static bool Run(IWin32Window owner, string clientId) { bool own; return Run(owner, clientId, out own); }
  public static bool Run(IWin32Window owner, string clientId, out bool ownKeys) {
    bool wrong;
    return CodeConnect.Run(owner, "Twitch", "twitch.tv/activate", "https://www.twitch.tv/activate",
      "Netbeast only asks to change your stream title and category.",
      () => TwitchStream.Begin(clientId), d => TwitchStream.Poll(clientId, d), out ownKeys, out wrong);
  }
}

// ---------- shared: sign-in through the browser for Kick and YouTube ----------
// Their apps are made by the person (free) and need a Client ID and Client Secret, kept encrypted for this Windows account.
static class StreamAccounts {
  static string File { get { return Path.Combine(Program.DataDir, "stream-accounts.dat"); } }
  static readonly object gate = new object();
  static Dictionary<string, string> values;

  static void Load() {
    if (values != null) return;
    values = new Dictionary<string, string>();
    try {
      if (!System.IO.File.Exists(File)) return;
      var bytes = System.IO.File.ReadAllBytes(File);
      bytes = Secret.Unprotect(bytes);
      foreach (var line in Encoding.UTF8.GetString(bytes).Split('\n')) { int eq = line.IndexOf('='); if (eq > 0) values[line.Substring(0, eq)] = line.Substring(eq + 1); }
    } catch { values = new Dictionary<string, string>(); }
  }
  public static string Get(string key) { lock (gate) { Load(); string v; return values.TryGetValue(key, out v) ? v : ""; } }
  public static void Set(params string[] pairs) {
    lock (gate) {
      Load();
      for (int i = 0; i + 1 < pairs.Length; i += 2) { if (pairs[i + 1] == null) values.Remove(pairs[i]); else values[pairs[i]] = pairs[i + 1].Replace("\n", ""); }
      var bytes = Encoding.UTF8.GetBytes(string.Join("\n", values.Select(kv => kv.Key + "=" + kv.Value).ToArray()));
      bytes = Secret.Protect(bytes);
      Directory.CreateDirectory(Program.DataDir);
      System.IO.File.WriteAllBytes(File, bytes);
    }
  }
}

static class BrowserSignIn {
  public const int Port = 51888;

  static string Base64Url(byte[] b) { return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
  public static string NewVerifier() { var b = new byte[48]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return Base64Url(b); }
  public static string Challenge(string verifier) { using (var sha = SHA256.Create()) return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier))); }

  // Opens the sign-in page and waits (up to 5 minutes) for the browser to come back to http://localhost:51888/callback
  public static string WaitForCode(string authorizeUrl, string state, Func<bool> cancelled) {
    var listeners = new List<System.Net.Sockets.TcpListener>();
    foreach (var ip in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
      try { var l = new System.Net.Sockets.TcpListener(ip, Port); l.Start(); listeners.Add(l); } catch { }
    if (listeners.Count == 0) throw new IOException("Port " + Port + " on this PC is busy, so the sign-in can't come back to Netbeast. Close whatever uses it and try again.");
    try {
      Program.Open(authorizeUrl);
      var until = DateTime.UtcNow.AddMinutes(5);
      while (DateTime.UtcNow < until && !cancelled()) {
        foreach (var l in listeners) {
          if (!l.Pending()) continue;
          using (var client = l.AcceptTcpClient())
          using (var stream = client.GetStream()) {
            stream.ReadTimeout = 5000;
            var buf = new byte[8192]; int n = stream.Read(buf, 0, buf.Length);
            var request = Encoding.ASCII.GetString(buf, 0, Math.Max(0, n));
            var target = Regex.Match(request, @"^GET\s+(\S+)").Groups[1].Value;
            var query = target.Contains("?") ? target.Substring(target.IndexOf('?') + 1) : "";
            var args = query.Split('&').Select(p => p.Split(new[] { '=' }, 2)).Where(p => p.Length == 2)
              .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
            string code, error, got;
            args.TryGetValue("code", out code); args.TryGetValue("error", out error); args.TryGetValue("state", out got);
            bool ok = code != null && got == state;
            var page = "<!doctype html><meta charset=utf-8><body style='background:#0b0c12;color:#fff;font:18px Segoe UI,sans-serif;text-align:center;padding-top:15vh'><h2>"
              + (ok ? "Netbeast is connected. You can close this tab." : "Sign-in didn't finish" + (error != null ? ": " + WebUtility.HtmlEncode(error) : ".")) + "</h2></body>";
            var bytes = Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nConnection: close\r\nContent-Length: " + Encoding.UTF8.GetByteCount(page) + "\r\n\r\n" + page);
            stream.Write(bytes, 0, bytes.Length);
            if (target.StartsWith("/favicon")) continue;
            if (ok) return code;
            if (error != null || code != null) throw new InvalidOperationException(error != null ? "The sign-in was cancelled (" + error + ")." : "The sign-in reply didn't match. Try again.");
          }
        }
        Thread.Sleep(150);
      }
      throw new TimeoutException("The sign-in wasn't finished in time.");
    } finally { foreach (var l in listeners) Program.Try(l.Stop); }
  }

  public static string Post(string url, string form) {
    using (var w = Web.Client()) {
      w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded";
      try { return w.UploadString(url, form); }
      catch (WebException x) {
        string body = ""; try { using (var r = new StreamReader(x.Response.GetResponseStream())) body = r.ReadToEnd(); } catch { }
        throw new WebException((body != "" ? body : x.Message), x, x.Status, x.Response);
      }
    }
  }
  public static string Form(params string[] kv) {
    var sb = new StringBuilder();
    for (int i = 0; i + 1 < kv.Length; i += 2) { if (sb.Length > 0) sb.Append('&'); sb.Append(kv[i]).Append('=').Append(Uri.EscapeDataString(kv[i + 1] ?? "")); }
    return sb.ToString();
  }
}

// ---------- Kick (api.kick.com) ----------
static class KickStream {
  public const string AppsPage = "https://kick.com/settings/developer";
  public static string Redirect { get { return "http://localhost:" + BrowserSignIn.Port + "/callback"; } }
  internal static string AuthBase = "https://id.kick.com/oauth/", ApiBase = "https://api.kick.com/public/";      // swapped only by tests
  static string access; static DateTime accessUntil;
  static readonly object gate = new object();

  public static bool Connected { get { return StreamAccounts.Get("kick.refresh") != ""; } }
  public static string Login { get { return StreamAccounts.Get("kick.name"); } }
  public static void Disconnect() { lock (gate) { access = null; StreamAccounts.Set("kick.refresh", null, "kick.name", null); } }

  public static void SignIn(string id, string secret, Func<bool> cancelled) {
    var verifier = BrowserSignIn.NewVerifier(); var state = BrowserSignIn.NewVerifier().Substring(0, 16);
    var url = AuthBase + "authorize?" + BrowserSignIn.Form("response_type", "code", "client_id", id, "redirect_uri", Redirect,
      "scope", "user:read channel:read channel:write", "code_challenge", BrowserSignIn.Challenge(verifier), "code_challenge_method", "S256", "state", state);
    var code = BrowserSignIn.WaitForCode(url, state, cancelled);
    var json = BrowserSignIn.Post(AuthBase + "token", BrowserSignIn.Form("grant_type", "authorization_code", "client_id", id, "client_secret", secret,
      "redirect_uri", Redirect, "code_verifier", verifier, "code", code));
    lock (gate) {
      Keep(json);
      StreamAccounts.Set("kick.id", id, "kick.secret", secret, "kick.refresh", Json.Text(json, "refresh_token"));
    }
    Program.Try(FindName);
    if (Login == "") StreamAccounts.Set("kick.name", "your channel");
  }

  static void Keep(string json) {
    access = Json.Text(json, "access_token");
    int secs; int.TryParse(Json.Number(json, "expires_in"), out secs);
    accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, secs - 120));
  }

  static string Token() {
    lock (gate) {
      if (access != null && DateTime.UtcNow < accessUntil) return access;
      string json;
      try {
        json = BrowserSignIn.Post(AuthBase + "token", BrowserSignIn.Form("grant_type", "refresh_token", "client_id", StreamAccounts.Get("kick.id"),
          "client_secret", StreamAccounts.Get("kick.secret"), "refresh_token", StreamAccounts.Get("kick.refresh")));
      } catch (WebException x) { if (StreamHealth.Refused(x)) throw Dropped(); throw; }        // (no internet, or Kick having trouble: still signed in)
      if (Json.Text(json, "access_token") == "") throw new InvalidOperationException("Kick's answer made no sense");
      Keep(json);
      var next = Json.Text(json, "refresh_token");
      if (next != "") StreamAccounts.Set("kick.refresh", next);
      return access;
    }
  }

  static string Call(string method, string path, string body) {
    using (var w = Web.Client()) {
      w.Headers[HttpRequestHeader.Authorization] = "Bearer " + Token();
      w.Headers[HttpRequestHeader.Accept] = "application/json";
      if (method == "GET") return w.DownloadString(ApiBase + path);
      w.Headers[HttpRequestHeader.ContentType] = "application/json";
      return w.UploadString(ApiBase + path, method, body);
    }
  }

  static void FindName() { var name = Json.Text(Call("GET", "v1/users", null), "name"); if (name != "") StreamAccounts.Set("kick.name", name); }
  static Exception Dropped() { Disconnect(); StreamHealth.MarkLost("Kick"); return new InvalidOperationException("Kick signed Netbeast out. Connect again in Settings \u2192 Streaming."); }

  // Reads your own channel; throws when Kick has signed Netbeast out or can't be reached
  public static void Check() {
    for (int i = 0; ; i++) {
      try { Call("GET", "v1/channels", null); break; }
      catch (WebException x) {
        if (!StreamHealth.Unauthorized(x)) throw;
        if (i > 0) throw Dropped();
        lock (gate) access = null;                             // ended early: try once more with a new one
      }
    }
    if (Login == "" || Login == "your channel") Program.Try(FindName);
  }

  public static string CategoryFor(string name, out string found) {
    found = null;
    var clean = Igdb.Clean(name);
    var list = Json.At(Json.Parse(Call("GET", "v2/categories?limit=10&name=" + Uri.EscapeDataString(clean), null)), "data") as List<object>;
    if (list == null || list.Count == 0) return null;
    Func<string, string> key = s => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
    var best = list.FirstOrDefault(c => key(Json.At(c, "name") as string) == key(clean)) ?? list[0];
    found = Json.At(best, "name") as string;
    var id = Json.At(best, "id");
    return id == null ? null : Convert.ToString(id, System.Globalization.CultureInfo.InvariantCulture);
  }

  public static void SetChannel(string title, string categoryId) {
    var parts = new List<string>();
    long cat;
    if (!string.IsNullOrEmpty(categoryId) && long.TryParse(categoryId, out cat)) parts.Add("\"category_id\":" + cat);
    if (title != null) parts.Add("\"stream_title\":\"" + StreamJson.Escape(title) + "\"");
    if (parts.Count == 0) return;
    Call("PATCH", "v1/channels", "{" + string.Join(",", parts.ToArray()) + "}");
  }
}

// ---------- YouTube (YouTube Data API) ----------
static class YouTubeStream {
  public const string ConsolePage = "https://console.cloud.google.com/apis/credentials";
  // Netbeast's own Google app. Google treats the secret of an installed app (TV / desktop) as not confidential,
  // so it ships inside Netbeast and people just enter a code at google.com/device.
  public const string BuiltInClientId = "479412499112-6qcmiiplklpgle0kgjrk9ctc1df9fuke.apps.googleusercontent.com";
  // The secret lives in BuiltInKeys.cs, which stays out of the public repo (build.sh / build.bat make an empty one when it's missing)
  public static string BuiltInSecret { get { return BuiltInKeys.GoogleSecret; } }
  const string Scope = "https://www.googleapis.com/auth/youtube";
  internal static string OAuthBase = "https://oauth2.googleapis.com";   // swapped only by tests
  internal static string ApiBase = "https://www.googleapis.com/youtube/v3/";
  public static string Redirect { get { return "http://127.0.0.1:" + BrowserSignIn.Port + "/callback"; } }
  static string access; static DateTime accessUntil;
  static readonly object gate = new object();

  // Netbeast's public pages (needed for Google's review, and linked wherever YouTube is connected)
  public const string HomePage = "https://netbeastgaming.github.io/";
  public const string PrivacyPage = "https://netbeastgaming.github.io/privacy.html";
  public const string YouTubeTerms = "https://www.youtube.com/t/terms";
  public const string GooglePrivacy = "https://policies.google.com/privacy";
  public const string GoogleAccess = "https://myaccount.google.com/connections";

  public static bool Connected { get { return StreamAccounts.Get("yt.refresh") != ""; } }
  public static string Login { get { return StreamAccounts.Get("yt.name"); } }

  // Signs out and tells Google to cancel Netbeast's access too, so nothing is left behind
  public static void Disconnect() {
    string token;
    lock (gate) { token = StreamAccounts.Get("yt.refresh"); access = null; StreamAccounts.Set("yt.refresh", null, "yt.name", null, "yt.nameAt", null); }
    if (token != "") new Thread(() => Program.Try(() => BrowserSignIn.Post(OAuthBase + "/revoke", BrowserSignIn.Form("token", token)))) { IsBackground = true }.Start();
  }

  public static void SignIn(string id, string secret, Func<bool> cancelled) {
    var verifier = BrowserSignIn.NewVerifier(); var state = BrowserSignIn.NewVerifier().Substring(0, 16);
    var url = "https://accounts.google.com/o/oauth2/v2/auth?" + BrowserSignIn.Form("response_type", "code", "client_id", id, "redirect_uri", Redirect,
      "scope", "https://www.googleapis.com/auth/youtube", "code_challenge", BrowserSignIn.Challenge(verifier), "code_challenge_method", "S256",
      "access_type", "offline", "prompt", "consent", "state", state);
    var code = BrowserSignIn.WaitForCode(url, state, cancelled);
    var json = BrowserSignIn.Post(OAuthBase + "/token", BrowserSignIn.Form("grant_type", "authorization_code", "client_id", id, "client_secret", secret,
      "redirect_uri", Redirect, "code_verifier", verifier, "code", code));
    var refresh = Json.Text(json, "refresh_token");
    if (refresh == "") throw new InvalidOperationException("Google didn't give Netbeast a lasting sign-in. Try again.");
    lock (gate) { Keep(json); StreamAccounts.Set("yt.id", id, "yt.secret", secret, "yt.refresh", refresh); }
    RefreshName();
  }

  // ---------- signing in with a code at google.com/device ----------
  public static TwitchStream.DeviceCode Begin(string id) {
    string json;
    try { json = BrowserSignIn.Post(OAuthBase + "/device/code", BrowserSignIn.Form("client_id", id, "scope", Scope)); }
    catch (WebException x) {
      var body = Body(x);
      // only "TVs and Limited Input devices" apps can use codes; a Desktop app signs in through the browser instead
      if (body.Contains("invalid_client") || body.Contains("unauthorized_client") || body.IndexOf("client type", StringComparison.OrdinalIgnoreCase) >= 0)
        throw new NotSupportedException(body);
      throw new InvalidOperationException(Reason(body, x.Message));
    }
    int interval, expires;
    int.TryParse(Json.Number(json, "interval"), out interval); int.TryParse(Json.Number(json, "expires_in"), out expires);
    var uri = Json.Text(json, "verification_url"); if (uri == "") uri = Json.Text(json, "verification_uri");
    return new TwitchStream.DeviceCode { Device = Json.Text(json, "device_code"), User = Json.Text(json, "user_code"), Uri = uri,
      Interval = Math.Max(5, interval), ExpiresIn = expires > 0 ? expires : 1800 };
  }

  // null while waiting, "" when connected, otherwise what went wrong
  public static string Poll(string id, string secret, TwitchStream.DeviceCode code) {
    string json;
    try {
      json = BrowserSignIn.Post(OAuthBase + "/token", BrowserSignIn.Form("client_id", id, "client_secret", secret,
        "device_code", code.Device, "grant_type", "urn:ietf:params:oauth:grant-type:device_code"));
    } catch (WebException x) {
      var body = Body(x);
      if (body.Contains("authorization_pending")) return null;
      if (body.Contains("slow_down")) { code.Interval += 5; return null; }
      if (body.Contains("access_denied")) return "Access wasn't allowed on Google. If it said the app is only for testers, ask the Netbeast developer to add your Google account.";
      if (body.Contains("expired_token")) return "The code expired. Close this and click Connect again.";
      return "Google said: " + Reason(body, x.Message);
    }
    var refresh = Json.Text(json, "refresh_token");
    if (refresh == "") return "Google didn't give Netbeast a lasting sign-in. Try again.";
    lock (gate) { Keep(json); StreamAccounts.Set("yt.id", id, "yt.secret", secret, "yt.refresh", refresh); }
    RefreshName();
    return "";
  }

  static string Body(WebException x) { return x.Message ?? ""; }   // BrowserSignIn.Post puts Google's reply in the message
  static string Reason(string body, string fallback) {
    var d = Json.Text(body, "error_description"); if (d != "") return d;
    var e = Json.Text(body, "error"); return e != "" ? e : fallback;
  }

  // "By connecting, you agree to the YouTube Terms of Service. Google Privacy Policy · Netbeast privacy policy"
  public static LinkLabel LegalLinks(Point at, int width) {
    var parts = new[] {
      new string[] { "By connecting, you agree to the ", null }, new string[] { "YouTube Terms of Service", YouTubeTerms }, new string[] { ". Netbeast uses YouTube API Services. ", null },
      new string[] { "Google Privacy Policy", GooglePrivacy }, new string[] { "  \u00B7  ", null }, new string[] { "Netbeast privacy policy", PrivacyPage } };
    var l = new LinkLabel { Location = at, Size = new Size(width, 40), ForeColor = Theme.Dim, LinkColor = Theme.Cyan, ActiveLinkColor = Color.White, Font = Theme.Font(8.5f) };
    l.Text = string.Concat(parts.Select(p => p[0]).ToArray());
    l.Links.Clear();
    int pos = 0;
    foreach (var p in parts) { if (p[1] != null) l.Links.Add(pos, p[0].Length, p[1]); pos += p[0].Length; }
    l.LinkClicked += (o, e) => Program.Try(() => Program.Open((string)e.Link.LinkData));
    return l;
  }

  // The channel name shown in Settings; fetched again at most once a day so the saved copy never goes stale
  static void RefreshName() {
    Program.Try(() => {
      var me = Call("GET", "channels?part=snippet&mine=true", null);
      var name = Json.Text(me, "title");
      StreamAccounts.Set("yt.name", name != "" ? name : "your channel", "yt.nameAt", DateTime.UtcNow.Ticks.ToString());
    });
    if (StreamAccounts.Get("yt.name") == "") StreamAccounts.Set("yt.name", "your channel");
  }

  static void Keep(string json) {
    access = Json.Text(json, "access_token");
    int secs; int.TryParse(Json.Number(json, "expires_in"), out secs);
    accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, secs - 120));
    long at; long.TryParse(StreamAccounts.Get("yt.nameAt"), out at);
    if (StreamAccounts.Get("yt.refresh") != "" && (DateTime.UtcNow - new DateTime(Math.Max(0, Math.Min(at, DateTime.MaxValue.Ticks)), DateTimeKind.Utc)).TotalDays > 1)
      new Thread(RefreshName) { IsBackground = true }.Start();
  }

  static string Token() {
    lock (gate) {
      if (access != null && DateTime.UtcNow < accessUntil) return access;
      string json;
      try {
        json = BrowserSignIn.Post(OAuthBase + "/token", BrowserSignIn.Form("grant_type", "refresh_token", "client_id", StreamAccounts.Get("yt.id"),
          "client_secret", StreamAccounts.Get("yt.secret"), "refresh_token", StreamAccounts.Get("yt.refresh")));
      } catch (WebException x) { if (StreamHealth.Refused(x)) throw Dropped(); throw; }        // (no internet, or Google having trouble: still signed in)
      if (Json.Text(json, "access_token") == "") throw new InvalidOperationException("Google's answer made no sense");
      Keep(json);
      return access;
    }
  }

  static string Call(string method, string path, string body) {
    try {
      using (var w = Web.Client()) {
        w.Headers[HttpRequestHeader.Authorization] = "Bearer " + Token();
        if (method == "GET") return w.DownloadString(ApiBase + path);
        w.Headers[HttpRequestHeader.ContentType] = "application/json";
        return w.UploadString(ApiBase + path, method, body);
      }
    } catch (WebException x) { throw new Exception(Explain(x)); }
  }

  static Exception Dropped() { Disconnect(); StreamHealth.MarkLost("YouTube"); return new InvalidOperationException("YouTube signed Netbeast out. Connect again in Settings \u2192 Streaming."); }

  // Asks Google for a fresh pass, which only works while the sign-in is still good (and doesn't use any of YouTube's daily limit)
  public static void Check() { lock (gate) { access = null; Token(); } }

  internal const string NotEnabled = "live streaming isn't enabled on your YouTube channel yet";
  // Turns YouTube's raw HTTP errors into something the person can act on
  static string Explain(WebException x) {
    string reason = "", msg = ""; int code = 0;
    var r = x.Response as HttpWebResponse;
    if (r != null) {
      code = (int)r.StatusCode;
      try { using (var s = new System.IO.StreamReader(r.GetResponseStream())) {
        var root = Json.Parse(s.ReadToEnd());
        msg = Json.At(root, "error.message") as string ?? "";
        var errs = Json.At(root, "error.errors") as List<object>;
        if (errs != null && errs.Count > 0) reason = Json.At(errs[0], "reason") as string ?? "";
      } } catch { }
    }
    if (reason == "liveStreamingNotEnabled") return NotEnabled;
    if (reason == "insufficientPermissions" || code == 401) return "YouTube needs reconnecting in Settings \u2192 Streaming";
    if (reason == "quotaExceeded" || reason == "rateLimitExceeded") return "YouTube's daily API limit was reached \u2014 it'll work again tomorrow";
    if (reason == "accessNotConfigured") return "the YouTube Data API isn't enabled for this build";
    if (code == 403) return "YouTube refused the change" + (reason != "" ? " (" + reason + ")" : " (403)");
    return msg != "" ? msg : x.Message;
  }

  // YouTube's video categories: Gaming while playing, otherwise the closest match to the chosen category
  public static string CategoryId(string category, bool playing) {
    if (playing) return "20";
    var c = (category ?? "").ToLowerInvariant();
    if (c.Contains("music")) return "10";
    if (c.Contains("sport") || c.Contains("fitness")) return "17";
    if (c.Contains("science") || c.Contains("technology") || c.Contains("software")) return "28";
    if (c.Contains("travel")) return "19";
    if (c.Contains("talk") || c.Contains("podcast") || c.Contains("special events")) return "24";
    if (c.Contains("food") || c.Contains("makers") || c.Contains("art")) return "26";
    return "22";
  }

  // What to send YouTube to change a video's title (null = keep) and category; null when nothing needs changing.
  // YouTube clears whatever is left out, so the stream's description, tags and languages are sent back just as they were.
  internal static string VideoChange(string id, object video, string title, string categoryId) {
    Func<string, string> had = k => Json.At(video, "snippet." + k) as string;
    var nowTitle = had("title") ?? "";
    if (title != null && title.Length > 100) title = title.Substring(0, char.IsHighSurrogate(title[99]) ? 99 : 100);      // YouTube's limit
    if (had("categoryId") == categoryId && (title == null || title == nowTitle)) return null;
    var sb = new StringBuilder("{\"id\":\"" + StreamJson.Escape(id) + "\",\"snippet\":{\"title\":\"" + StreamJson.Escape(title ?? nowTitle) + "\",\"categoryId\":\"" + StreamJson.Escape(categoryId) + "\"");
    foreach (var k in new[] { "description", "defaultLanguage", "defaultAudioLanguage" }) if (had(k) != null) sb.Append(",\"" + k + "\":\"" + StreamJson.Escape(had(k)) + "\"");
    var tags = Json.At(video, "snippet.tags") as List<object>;
    if (tags != null) sb.Append(",\"tags\":[" + string.Join(",", tags.OfType<string>().Select(t => "\"" + StreamJson.Escape(t) + "\"").ToArray()) + "]");
    return sb.Append("}}").ToString();
  }

  // Updates the live broadcast ("active") or, when not live yet, the next scheduled one ("upcoming"); null when there's none
  public static string SetBroadcast(string title, string categoryId) {
    foreach (var status in new[] { "active", "upcoming" }) {
      var list = Json.At(Json.Parse(Call("GET", "liveBroadcasts?part=snippet&broadcastType=all&maxResults=5&broadcastStatus=" + status, null)), "items") as List<object>;
      if (list == null || list.Count == 0) continue;
      var id = Json.At(list[0], "id") as string;
      if (string.IsNullOrEmpty(id)) continue;
      // Title and category both live on the broadcast's video, so only that is changed. (Changing the broadcast itself means sending its start
      // time too, and YouTube refuses that once a stream has begun: "scheduledStartTimeModificationNotAllowed".)
      var video = Json.At(Json.Parse(Call("GET", "videos?part=snippet&id=" + Uri.EscapeDataString(id), null)), "items") as List<object>;
      if (video == null || video.Count == 0) throw new Exception("YouTube didn't give the stream's details, so it was left alone");
      var body = VideoChange(id, video[0], title, categoryId);
      if (body == null) return status;                          // already right (saves YouTube quota)
      Call("PUT", "videos?part=snippet", body);
      return status;
    }
    return null;
  }
}

static class StreamJson {
  public static string Escape(string s) {
    var sb = new StringBuilder();
    foreach (var c in s ?? "") {
      if (c == '"' || c == '\\') sb.Append('\\').Append(c);
      else if (c < ' ') sb.AppendFormat("\\u{0:x4}", (int)c);
      else sb.Append(c);
    }
    return sb.ToString();
  }
}

// Asks for the app keys a platform needs, with how to get them
class PlatformKeys : Form {
  readonly TextBox id = new TextBox(), secret = new TextBox();
  public string Id { get { return id.Text.Trim(); } }
  public string Secret { get { return secret.Text.Trim(); } }

  public PlatformKeys(string platform) {
    bool needsSecret = platform != "Twitch";
    Text = "Connect " + platform; ClientSize = new Size(500, needsSecret ? 420 : 360); FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
    MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10);
    Native.BlackTitleBar(this);
    string steps, page;
    if (platform == "Twitch") {
      page = TwitchStream.AppsPage;
      steps = "1. Open Twitch's developer console and sign in.\r\n2. Register Your Application: any name, OAuth Redirect URL http://localhost, Category Application Integration, Client Type Public.\r\n3. Open it with Manage and copy the Client ID here.\r\n\r\nNo secret needed: you'll enter a code on twitch.tv/activate.";
      id.Text = TwitchStream.SavedClientId;
    } else if (platform == "Kick") {
      page = KickStream.AppsPage;
      steps = "1. On kick.com open Settings \u2192 Developer and create an app.\r\n2. Redirect URL: " + KickStream.Redirect + "\r\n3. Tick the scopes for reading your user and reading and writing your channel.\r\n4. Copy the Client ID and Client Secret here.\r\n\r\nYour browser then opens Kick to approve Netbeast.";
      id.Text = StreamAccounts.Get("kick.id"); secret.Text = StreamAccounts.Get("kick.secret");
    } else {
      page = YouTubeStream.ConsolePage;
      steps = "1. In Google Cloud Console make a project and turn on \u201CYouTube Data API v3\u201D.\r\n2. Set up the OAuth consent screen (External) and add your Google account as a test user.\r\n3. Credentials \u2192 Create OAuth client ID \u2192 Desktop app.\r\n4. Copy the Client ID and Client Secret here.\r\n\r\nYour browser then opens Google to approve Netbeast.";
      id.Text = StreamAccounts.Get("yt.id"); secret.Text = StreamAccounts.Get("yt.secret");
    }
    Controls.Add(new Label { Text = "Connect " + platform, Location = new Point(24, 18), AutoSize = true, Font = Theme.Font(13, FontStyle.Bold) });
    Controls.Add(new TextBox { Text = steps, Location = new Point(24, 52), Size = new Size(452, 150), Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Bg, ForeColor = Color.Gainsboro, TabStop = false });
    var link = new LinkLabel { Text = "Open the developer page", AutoSize = true, Location = new Point(24, 208), LinkColor = Theme.Cyan, ActiveLinkColor = Color.White };
    link.LinkClicked += delegate { Program.Try(() => Program.Open(page)); };
    Controls.Add(link);
    Controls.Add(new Label { Text = "Client ID", AutoSize = true, Location = new Point(24, 240), ForeColor = Theme.Dim });
    id.SetBounds(24, 262, 452, 26); id.BackColor = Theme.PanelHi; id.ForeColor = Color.White; id.BorderStyle = BorderStyle.FixedSingle;
    Controls.Add(id);
    int y = 300;
    if (needsSecret) {
      Controls.Add(new Label { Text = "Client Secret", AutoSize = true, Location = new Point(24, y), ForeColor = Theme.Dim });
      secret.SetBounds(24, y + 22, 452, 26); secret.BackColor = Theme.PanelHi; secret.ForeColor = Color.White; secret.BorderStyle = BorderStyle.FixedSingle; secret.UseSystemPasswordChar = true;
      Controls.Add(secret);
      y += 60;
    }
    var ok = Theme.FlatButton("Connect", 120, 36); ok.TextAlign = ContentAlignment.MiddleCenter; ok.Padding = Padding.Empty; ok.BackColor = Theme.Accent; ok.Location = new Point(240, y);
    var cancel = Theme.FlatButton("Cancel", 110, 36); cancel.TextAlign = ContentAlignment.MiddleCenter; cancel.Padding = Padding.Empty; cancel.BackColor = Theme.PanelHi; cancel.Location = new Point(366, y);
    cancel.DialogResult = DialogResult.Cancel; CancelButton = cancel; AcceptButton = ok;
    ok.Click += delegate {
      if (Id == "" || (needsSecret && Secret == "")) { MessageBox.Show(this, needsSecret ? "Enter both the Client ID and the Client Secret." : "Enter the Client ID.", Text); return; }
      DialogResult = DialogResult.OK; Close();
    };
    Controls.Add(ok); Controls.Add(cancel);
  }
}

// Waits while the person approves Netbeast in their browser (Kick and YouTube)
class BrowserWait : Form {
  readonly Label state = new Label { Location = new Point(24, 60), Size = new Size(392, 70), ForeColor = Color.Gainsboro };
  volatile bool cancelled;

  public BrowserWait(string platform, string id, string secret) {
    Text = "Connect " + platform; ClientSize = new Size(440, 190); FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
    MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10);
    Native.BlackTitleBar(this);
    Controls.Add(new Label { Text = "Finish signing in in your browser", Location = new Point(24, 20), AutoSize = true, Font = Theme.Font(13, FontStyle.Bold) });
    state.Text = "Your browser is opening " + platform + ". Approve Netbeast there and come back here.";
    var cancel = Theme.FlatButton("Cancel", 110, 36); cancel.TextAlign = ContentAlignment.MiddleCenter; cancel.Padding = Padding.Empty; cancel.BackColor = Theme.PanelHi;
    cancel.Location = new Point(306, 138); cancel.DialogResult = DialogResult.Cancel; CancelButton = cancel;
    Controls.Add(state); Controls.Add(cancel);
    if (platform == "YouTube") { ClientSize = new Size(440, 236); cancel.Top += 46; Controls.Add(YouTubeStream.LegalLinks(new Point(24, 134), 392)); }
    FormClosing += delegate { cancelled = true; };
    Shown += delegate {
      new Thread(() => {
        string problem = null;
        try {
          if (platform == "Kick") KickStream.SignIn(id, secret, () => cancelled);
          else YouTubeStream.SignIn(id, secret, () => cancelled);
        } catch (Exception x) { problem = x.Message; }
        if (cancelled) return;
        Program.Try(() => BeginInvoke((Action)(() => {
          if (problem == null) { DialogResult = DialogResult.OK; Close(); }
          else state.Text = "Couldn't connect: " + problem;
        })));
      }) { IsBackground = true }.Start();
    };
  }
}
