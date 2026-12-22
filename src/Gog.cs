// Netbeast - showing your whole GOG library without GOG Galaxy.
// GOG games are DRM-free, so installed ones already start straight from their own program (see Library.Gog).
// Here we sign in to the person's GOG account the way GOG Galaxy (and open-source clients like gogdl) do,
// list everything they own, and show the games they haven't installed as well. Nothing here needs Galaxy.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// One game the person owns on GOG
class GogGame { public string Id, Title, Url; }

static class GogAccount {
  // GOG Galaxy's own public client id and secret (the same pair gogdl and other open-source GOG clients use)
  const string ClientId = "46899977096215655", ClientSecret = "9d85c43b1482497dbbce61f6e4aa173a433796eeae2ca8c5f6129f2dc4de46d9";
  const string Redirect = "https://embed.gog.com/on_login_success?origin=client";
  static readonly string file = Path.Combine(Program.DataDir, "gog-account.dat");
  static readonly object gate = new object();
  static string refresh, access;
  static DateTime expiresAt;
  static bool loaded;
  public static string DisplayName = "";

  public static string LoginUrl {
    get {
      return "https://auth.gog.com/auth?client_id=" + ClientId + "&redirect_uri=" + Uri.EscapeDataString(Redirect)
        + "&response_type=code&layout=client2";
    }
  }

  public static bool SignedIn { get { lock (gate) { Load(); return refresh != null; } } }

  static void Log(string s) { Program.Try(() => File.AppendAllText(Path.Combine(Program.DataDir, "gog.log"), DateTime.Now.ToString("HH:mm:ss") + "  " + s + Environment.NewLine)); }

  // The sign-in is stored encrypted for this Windows user only
  static void Load() {
    if (loaded) return;
    loaded = true;
    try {
      if (!File.Exists(file)) return;
      var p = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser)).Split('\n');
      if (p.Length >= 2 && p[0] != "") { refresh = p[0]; DisplayName = p[1]; }
    } catch { refresh = null; }
  }

  static void Save() {
    Program.Try(() => File.WriteAllBytes(file, ProtectedData.Protect(Encoding.UTF8.GetBytes(refresh + "\n" + DisplayName), null, DataProtectionScope.CurrentUser)));
  }

  public static void SignOut() {
    lock (gate) { loaded = true; refresh = null; access = null; DisplayName = ""; Program.Try(() => File.Delete(file)); }
  }

  // Accepts the address GOG lands on after signing in (it contains code=...), or just the code itself
  public static string ExtractCode(string pasted) {
    var t = (pasted ?? "").Trim();
    var m = Regex.Match(t, "code=([^&\\s\"]+)");
    if (m.Success) return Uri.UnescapeDataString(m.Groups[1].Value);
    return t.Trim('"', ' ');
  }

  // Asks GOG for a session; returns the access token and stores the new refresh token
  static string Token(string grant, string field, string value) {
    var url = "https://auth.gog.com/token?client_id=" + ClientId + "&client_secret=" + ClientSecret
      + "&grant_type=" + grant + "&" + field + "=" + Uri.EscapeDataString(value)
      + "&redirect_uri=" + Uri.EscapeDataString(Redirect);
    string json;
    using (var w = Web.Client()) json = w.DownloadString(url);
    var tok = Json.Text(json, "access_token");
    if (tok == "" || Json.Text(json, "refresh_token") == "") throw new Exception("GOG didn't accept the sign-in.");
    refresh = Json.Text(json, "refresh_token");
    access = tok;
    int exp; int.TryParse(Json.Text(json, "expires_in"), out exp);
    expiresAt = DateTime.UtcNow.AddSeconds(exp > 60 ? exp - 60 : 3000);
    Save();
    return tok;
  }

  public static void SignIn(string pasted) {
    var code = ExtractCode(pasted);
    if (code == "") throw new Exception("Paste the address from GOG's page first.");
    lock (gate) {
      loaded = true;
      try { Token("authorization_code", "code", code); }
      catch (WebException) { throw new Exception("GOG didn't accept that code. Codes only work once and expire after a few minutes, so open the sign-in page again and paste the new address."); }
    }
    Program.Try(FetchName);
  }

  // A valid access token, refreshing it if it has expired
  static string Access() {
    lock (gate) {
      Load();
      if (refresh == null) throw new InvalidOperationException("Not signed in to GOG.");
      if (access != null && DateTime.UtcNow < expiresAt) return access;
      try { return Token("refresh_token", "refresh_token", refresh); }
      catch (WebException x) {
        var r = x.Response as HttpWebResponse;
        if (r != null && ((int)r.StatusCode == 400 || (int)r.StatusCode == 401)) {
          refresh = null; Program.Try(() => File.Delete(file));
          throw new Exception("Your GOG sign-in has expired. Sign in again in Settings.");
        }
        throw new Exception("Couldn't reach GOG (" + x.Message + ").");
      }
    }
  }

  static void FetchName() {
    var tok = Access();
    string json;
    using (var w = Web.Client()) { w.Headers[HttpRequestHeader.Authorization] = "Bearer " + tok; json = w.DownloadString("https://embed.gog.com/userData.json"); }
    var name = Json.Text(json, "username");
    if (name != "") { DisplayName = name; Save(); }
  }

  // Every game the person owns on GOG (installed or not). Empty list if signed out or something went wrong.
  public static List<GogGame> Owned() {
    var result = new List<GogGame>();
    lock (gate) { Load(); if (refresh == null) return result; }
    string tok;
    try { tok = Access(); } catch (Exception x) { Log("auth: " + x.Message); return result; }
    try {
      int page = 1, pages = 1;
      do {
        string json;
        using (var w = Web.Client()) {
          w.Headers[HttpRequestHeader.Authorization] = "Bearer " + tok;
          json = w.DownloadString("https://embed.gog.com/account/getFilteredProducts?mediaType=1&page=" + page);
        }
        var root = Json.Parse(json) as Dictionary<string, object>;
        if (root == null) break;
        object tp; if (root.TryGetValue("totalPages", out tp) && tp is double) pages = (int)(double)tp;
        var products = Json.At(root, "products") as List<object>;
        if (products != null) foreach (var p in products) {
          var id = Json.At(p, "id"); var title = Json.At(p, "title") as string; var url = Json.At(p, "url") as string;
          if (id == null || string.IsNullOrEmpty(title)) continue;
          string sid = id is double ? ((long)(double)id).ToString() : id.ToString();
          result.Add(new GogGame { Id = sid, Title = title, Url = !string.IsNullOrEmpty(url) ? "https://www.gog.com" + url : "https://www.gog.com/account" });
        }
        page++;
      } while (page <= pages && page <= 50);
      Log("owned: " + result.Count + " games");
    } catch (Exception x) { Log("library: " + x.Message); }
    return result;
  }
}

// The window for signing in to GOG
class GogSignIn : Form {
  readonly TextBox box = new TextBox { Multiline = true, BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.Vertical, Font = Theme.Font(10) };
  readonly Label error = new Label { AutoSize = false, ForeColor = Color.FromArgb(255, 120, 120), Font = Theme.Font(9) };
  readonly Button signIn;

  GogSignIn() {
    Text = "Sign in to GOG"; ClientSize = new Size(560, 452); FormBorderStyle = FormBorderStyle.FixedDialog;
    StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10);
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
    Native.BlackTitleBar(this);
    Controls.Add(new Label { Text = "Sign in to GOG", Location = new Point(24, 18), AutoSize = true, Font = Theme.Font(16, FontStyle.Bold) });
    Controls.Add(new Label { Text = "1.  Open GOG's sign-in page and sign in.\n2.  Your browser then lands on a page whose address contains \u201Ccode=\u201D.\n3.  Copy that whole address, paste it below, and click Sign in.",
      Location = new Point(24, 60), Size = new Size(512, 66), ForeColor = Color.Gainsboro });
    var open = Theme.FlatButton("Open GOG's sign-in page", 220, 36);
    open.TextAlign = ContentAlignment.MiddleCenter; open.Padding = Padding.Empty; open.BackColor = Theme.PanelHi; open.Location = new Point(24, 132);
    open.Click += delegate { Program.Try(() => Program.Open(GogAccount.LoginUrl)); };
    Controls.Add(open);
    box.Location = new Point(24, 184); box.Size = new Size(512, 120); box.BackColor = Theme.PanelHi; box.ForeColor = Color.White;
    Controls.Add(box);
    error.Location = new Point(24, 310); error.Size = new Size(512, 40);
    Controls.Add(error);
    Controls.Add(new Label { Text = "GOG games are DRM-free, so Netbeast starts the ones you've installed directly. Your sign-in is kept encrypted for your Windows account only, and Netbeast never sees your password.",
      Location = new Point(24, 352), Size = new Size(512, 46), ForeColor = Theme.Dim, Font = Theme.Font(8.5f) });
    signIn = Theme.FlatButton("Sign in", 110, 36);
    signIn.TextAlign = ContentAlignment.MiddleCenter; signIn.Padding = Padding.Empty; signIn.BackColor = Theme.Accent; signIn.Location = new Point(560 - 24 - 110 - 8 - 100, 404);
    var cancel = Theme.FlatButton("Cancel", 100, 36);
    cancel.TextAlign = ContentAlignment.MiddleCenter; cancel.Padding = Padding.Empty; cancel.BackColor = Theme.PanelHi; cancel.Location = new Point(560 - 24 - 100, 404);
    cancel.DialogResult = DialogResult.Cancel; CancelButton = cancel;
    signIn.Click += delegate { Go(); };
    Controls.Add(signIn); Controls.Add(cancel);
  }

  void Go() {
    var text = box.Text;
    signIn.Enabled = false; error.ForeColor = Theme.Dim; error.Text = "Signing in\u2026";
    System.Threading.ThreadPool.QueueUserWorkItem(delegate {
      string problem = null;
      try { GogAccount.SignIn(text); } catch (Exception x) { problem = x.Message; }
      Program.Try(() => BeginInvoke((Action)(() => {
        if (problem == null) { DialogResult = DialogResult.OK; return; }
        signIn.Enabled = true; error.ForeColor = Color.FromArgb(255, 120, 120); error.Text = problem;
      })));
    });
  }

  public static bool Open(IWin32Window owner) { using (var f = new GogSignIn()) return f.ShowDialog(owner) == DialogResult.OK; }
}
