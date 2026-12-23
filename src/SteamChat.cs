// Netbeast - chatting with a Steam friend without the Steam app: Steam's own web chat (steamcommunity.com/chat) in a Netbeast window.
// The person signs in once on Steam's own page; Netbeast never sees the password. The sign-in stays in this window's own browser
// folder on this PC, and "Sign out of Steam chat" removes it.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class SteamChat {
  static string DataFolder { get { return Path.Combine(Program.DataDir, "webview2-steam"); } }
  public static bool SignedInBefore { get { return Directory.Exists(DataFolder); } }

  // Steam's web chat goes by account number: the SteamID without its fixed first part
  internal static string ChatUrl(string steamId) {
    ulong id; const ulong first = 76561197960265728UL;
    return ulong.TryParse(steamId, out id) && id > first ? "https://steamcommunity.com/chat/friend/" + (id - first) : "https://steamcommunity.com/chat";
  }
  // Pages that may open inside the chat window; anything else goes to the person's normal browser
  internal static bool IsSteam(string url) {
    Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https") return false;
    var h = u.Host.ToLowerInvariant();
    return h == "steamcommunity.com" || h.EndsWith(".steamcommunity.com") || h == "steampowered.com" || h.EndsWith(".steampowered.com");
  }

  public static void Open(string steamId, string name) {
    if (!Program.Linux) {
      try { OpenWindow(steamId, name); return; }
      catch (Exception x) { Program.Try(() => SpotifyHost.Log("Steam chat couldn't open: " + x.Message)); }
    }
    InSteam(steamId);
  }
  public static void InSteam(string steamId) { Program.Try(() => Program.Open("steam://friends/message/" + steamId)); }
  [MethodImpl(MethodImplOptions.NoInlining)] static void OpenWindow(string steamId, string name) { SteamChatWindow.Open(steamId, name, DataFolder); }

  public static void SignOut(IWin32Window owner) {
    if (!Program.Linux) Program.Try(CloseWindow);
    var tries = 0; var t = new System.Windows.Forms.Timer { Interval = 700 };        // the browser lets go of its files a moment after its window closes
    t.Tick += delegate {
      try { if (Directory.Exists(DataFolder)) Directory.Delete(DataFolder, true); }
      catch { if (++tries < 15) return; }
      t.Stop(); t.Dispose();
      bool gone = !Directory.Exists(DataFolder);
      MessageBox.Show(owner, gone ? "Signed out of Steam chat in Netbeast. The Steam app isn't affected." : "Steam chat's files are still in use. Close Netbeast, open it again, and try once more.", "Steam chat", MessageBoxButtons.OK, gone ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    };
    t.Start();
  }
  [MethodImpl(MethodImplOptions.NoInlining)] static void CloseWindow() { SteamChatWindow.CloseIt(); }
}

class SteamChatWindow : Form, IWebWindow {
  static SteamChatWindow open;
  readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(27, 28, 32) };
  readonly Label where = new Label { Dock = DockStyle.Top, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0), ForeColor = Theme.Dim, Font = Theme.Font(8.5f), UseMnemonic = false };
  string id, target, lastChat;

  public static void Open(string steamId, string name, string folder) {
    if (open == null || open.IsDisposed) { open = new SteamChatWindow(folder); open.Go(steamId, name); open.Show(); }
    else { if (open.WindowState == FormWindowState.Minimized) open.WindowState = FormWindowState.Normal; open.Go(steamId, name); open.Activate(); }
  }
  public static void CloseIt() { if (open != null && !open.IsDisposed) open.Close(); }

  SteamChatWindow(string folder) {
    Text = "Steam chat"; ClientSize = new Size(900, 640); MinimumSize = new Size(520, 420); StartPosition = FormStartPosition.CenterScreen;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(9.5f);
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
    Native.BlackTitleBar(this);
    where.Text = "Opening Steam's web chat\u2026";
    Controls.Add(view); Controls.Add(where);
    FormClosed += delegate { if (open == this) open = null; };
    Shown += async delegate {
      string problem = null; bool noRuntime = false;
      try {
        WebView2Files.PrepareLoader();
        var env = await CoreWebView2Environment.CreateAsync(null, folder);
        await view.EnsureCoreWebView2Async(env);
        var web = view.CoreWebView2;
        web.NewWindowRequested += (o, e) => {
          if (SteamChat.IsSteam(e.Uri) && e.Uri.IndexOf("/linkfilter", StringComparison.OrdinalIgnoreCase) < 0) return;      // Steam's own chat pop-outs
          e.Handled = true; Outside(e.Uri);
        };
        web.NavigationStarting += (o, e) => { if (e.Uri != "about:blank" && !SteamChat.IsSteam(e.Uri)) { e.Cancel = true; if (e.IsUserInitiated) Outside(e.Uri); } };
        web.SourceChanged += delegate { ShowWhere(); };
        web.NavigationCompleted += (o, e) => { if (e.IsSuccess) Landed(); else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) where.Text = "Steam's chat page didn't open (" + e.WebErrorStatus + "). Check your internet and open the chat again."; };
        web.Navigate(target);
      }
      catch (WebView2RuntimeNotFoundException) { noRuntime = true; }
      catch (Exception x) { problem = x.Message; }
      if (IsDisposed || (problem == null && !noRuntime)) return;
      Hide();
      if (MessageBox.Show(noRuntime ? "Steam chat in Netbeast needs Microsoft Edge WebView2, which isn't installed on this PC.\n\nOpen the chat in the Steam app instead?" : "Steam's web chat couldn't open: " + problem + "\n\nOpen the chat in the Steam app instead?",
            "Steam chat", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) SteamChat.InSteam(id);
      Close();
    };
  }

  void Go(string steamId, string name) {
    id = steamId; target = SteamChat.ChatUrl(steamId); lastChat = null;
    Text = "Steam chat" + (string.IsNullOrEmpty(name) ? "" : " \u2014 " + name);
    if (view.CoreWebView2 != null) view.CoreWebView2.Navigate(target);
  }

  static void Outside(string url) { Uri u; if (Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http")) Program.Try(() => Program.Open(u.AbsoluteUri)); }

  // The page's real address, so it's plain to see that the sign-in page is Steam's
  void ShowWhere() {
    Uri u; if (view.CoreWebView2 == null || !Uri.TryCreate(view.CoreWebView2.Source, UriKind.Absolute, out u)) return;
    bool signIn = u.AbsolutePath.IndexOf("/login", StringComparison.OrdinalIgnoreCase) >= 0;
    where.Text = "\uD83D\uDD12 " + u.Host + (signIn ? "  \u2014  sign in once on Steam's own page; Netbeast doesn't see your password" : "  \u2014  Steam's web chat");
  }

  // Signing in can end on another Steam page: go on to the chat that was asked for (once, so it can't go round in circles)
  void Landed() {
    ShowWhere();
    Uri u; if (!Uri.TryCreate(view.CoreWebView2.Source, UriKind.Absolute, out u)) return;
    if (u.AbsolutePath.StartsWith("/chat", StringComparison.OrdinalIgnoreCase) || u.AbsolutePath.IndexOf("/login", StringComparison.OrdinalIgnoreCase) >= 0 || !u.Host.EndsWith("steamcommunity.com", StringComparison.OrdinalIgnoreCase)) return;
    if (lastChat == target) return;
    lastChat = target; view.CoreWebView2.Navigate(target);
  }
}
