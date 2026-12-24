// Netbeast - Discord inside Netbeast, without the Discord app: Discord's own web app (discord.com), exactly as Discord serves it. It opens
// docked in the main window, over the games; "Undock" moves it to a window of its own, and "Dock" moves it back, without reloading it or leaving a call.
// The person signs in on Discord's own page; Netbeast never sees the password and never touches the page. The sign-in stays in
// its own browser folder on this PC. Closing it only hides it, so a call carries on while playing.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class DiscordChat {
  const string Home = "https://discord.com/app";
  static string DataFolder { get { return Path.Combine(Program.DataDir, "webview2-discord"); } }
  public static bool UsedBefore { get { return !Program.Linux && Directory.Exists(DataFolder); } }
  public static event Action Changed;                 // running or unread changed (window thread)
  public static bool Running { get; private set; }    // open, or hidden and still connected
  public static string Unread { get; private set; }   // "" none, "*" something new, "3" mentions
  // the main window: can Discord be docked there right now, put it there, and bring that window forward so it can be
  public static Func<bool> CanDock; public static Action<Control> DockIn; public static Action MakeRoom;
  public static bool Docked { get { return pane != null && !pane.IsDisposed && pane.Visible && pane.InMain; } }     // showing in the main window
  internal static DiscordPane pane;
  static DiscordChat() { Unread = ""; }
  internal static void Set(bool running, string unread) {
    if (Running == running && Unread == unread) return;
    Running = running; Unread = unread; var c = Changed; if (c != null) c();
  }

  // Pages that may open inside the window; anything else goes to the person's normal browser
  internal static bool IsDiscord(string url) {
    Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https") return false;
    var h = u.Host.ToLowerInvariant();
    return h == "discord.com" || h.EndsWith(".discord.com") || h == "discord.gg" || h.EndsWith(".discord.gg");
  }
  // Discord counts in its page title: "(3) Discord | ..." = mentions, a dot in front = unread messages
  internal static string UnreadIn(string title) {
    title = (title ?? "").Trim();
    var m = Regex.Match(title, @"^\((\d+)\)"); if (m.Success) return m.Groups[1].Value.Length > 2 ? "99" : m.Groups[1].Value;
    return title.StartsWith("\u2022") ? "*" : "";
  }

  // The Discord button: shows Discord, or puts it away again when it's over the games
  public static void Toggle() { if (Docked) Hide(); else Open(); }
  // Back to the games: out of sight but still connected
  public static void Hide() { if (Docked) pane.Visible = false; }
  public static void Undock(bool undock) { if (!Program.Linux) Program.Try(() => Move(undock)); }
  [MethodImpl(MethodImplOptions.NoInlining)] static void Move(bool undock) { DiscordBrowser.Move(undock); }
  public static void Open() {
    if (Program.Linux) { Program.Try(() => Program.Open(Home)); return; }
    try { Show(null); } catch (Exception x) { Trouble(x.Message); }
  }
  // An invite or channel link: in Netbeast for someone who uses Discord here, otherwise the way it always opened
  public static void OpenLink(string url) {
    if (UsedBefore && IsDiscord(url)) { try { Show(url); return; } catch { } }
    Program.Try(() => Program.Open(url));
  }
  [MethodImpl(MethodImplOptions.NoInlining)] static void Show(string url) { DiscordBrowser.Open(url ?? Home, url != null, DataFolder); }

  internal static void Trouble(string problem) {
    if (MessageBox.Show(problem == null ? "Discord in Netbeast needs Microsoft Edge WebView2, which isn't installed on this PC.\n\nOpen Microsoft's download page?" : "Discord couldn't open in Netbeast: " + problem + "\n\nOpen it in your browser instead?",
          "Discord", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Program.Try(() => Program.Open(problem == null ? "https://developer.microsoft.com/microsoft-edge/webview2/" : Home));
  }

  // Really closes it: leaves any call and frees its memory
  public static void Quit() { if (!Program.Linux) Program.Try(QuitWindow); }
  [MethodImpl(MethodImplOptions.NoInlining)] static void QuitWindow() { DiscordBrowser.Quit(); }

  public static void SignOut(IWin32Window owner) {
    Quit();
    var tries = 0; var t = new System.Windows.Forms.Timer { Interval = 700 };        // the browser lets go of its files a moment after its window closes
    t.Tick += delegate {
      try { if (Directory.Exists(DataFolder)) Directory.Delete(DataFolder, true); } catch { if (++tries < 15) return; }
      t.Stop(); t.Dispose(); bool gone = !Directory.Exists(DataFolder);
      MessageBox.Show(owner, gone ? "Signed out of Discord in Netbeast. The Discord app and your browser aren't affected." : "Discord's files are still in use. Close Netbeast, open it again, and try once more.", "Discord", MessageBoxButtons.OK, gone ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    };
    t.Start();
  }
}

// Discord with its thin bar on top: "Undock" and "Hide" while it's in the main window, "Dock in Netbeast" in its own window
class DiscordPane : Panel {
  readonly Panel head = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Theme.Panel };
  readonly Label title = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0), ForeColor = Color.White, Font = Theme.Font(10.5f, FontStyle.Bold), Text = "Discord", UseMnemonic = false };
  readonly Label note = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Dim, Font = Theme.Font(11), Text = "Opening Discord\u2026" };
  readonly Button move, hide; readonly ToolTip tips = new ToolTip();
  bool inMain;
  public DiscordPane(Control web, Action<bool> undock) {
    BackColor = Color.FromArgb(30, 31, 34); Visible = false;
    move = Theme.FlatButton("", 150, 28); hide = Theme.FlatButton("\u2715  Hide", 84, 28);
    foreach (var b in new[] { move, hide }) { b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; b.Margin = new Padding(0, 5, 6, 0); b.TabStop = false; }
    var right = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 252, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
    right.Controls.Add(hide); right.Controls.Add(move);
    head.Controls.Add(title); head.Controls.Add(right);
    if (web != null) Controls.Add(web); Controls.Add(note); Controls.Add(head);
    move.Click += delegate { Sfx.Select(); undock(InMain); };
    hide.Click += delegate { Sfx.Select(); DiscordChat.Hide(); };
    tips.SetToolTip(hide, "Back to your games. Discord stays connected, and so do calls.");
    Disposed += delegate { tips.Dispose(); };
    InMain = true;
  }
  public bool InMain {
    get { return inMain; }
    set {
      inMain = value; hide.Visible = value;
      move.Text = value ? "\u2197  Undock" : "\u2199  Dock in Netbeast"; move.Width = value ? 104 : 160;
      tips.SetToolTip(move, value ? "Move Discord to its own window" : "Put Discord back in the main window, over the games");
    }
  }
  public string Title { set { title.Text = value; } }
  public bool Loading { set { note.Visible = value; } }
  public bool BarShown { set { head.Visible = value; } }
}

// The one Discord page, and which of the two places it's in
static class DiscordBrowser {
  static DiscordPane pane { get { return DiscordChat.pane; } set { DiscordChat.pane = value; } }
  static WebView2 view; static DiscordWindow window; static string target;
  static bool Alive { get { return pane != null && !pane.IsDisposed; } }
  static bool screenFromDock;                       // a video is on full screen, and goes back to the main window afterwards
  static bool WantDock { get { return Settings.DiscordDocked && DiscordChat.CanDock != null && DiscordChat.CanDock(); } }

  public static void Open(string url, bool go, string folder) {
    if (!Alive) { Make(folder); target = url; Place(WantDock); Start(folder); return; }
    bool undockedShown = !pane.InMain && window != null && !window.IsDisposed && window.Visible;
    Place(undockedShown ? false : WantDock);
    if (go) { target = url; if (view.CoreWebView2 != null) view.CoreWebView2.Navigate(url); }
  }
  public static void Move(bool undock) {
    if (!Alive) return;
    Settings.DiscordDocked = !undock; Settings.Save(); screenFromDock = false;
    if (!undock && DiscordChat.MakeRoom != null) DiscordChat.MakeRoom();
    Place(!undock);
  }
  public static void Quit() { if (Alive) Drop(pane); }
  static void Drop(DiscordPane p) { p.Visible = false; p.Dispose(); }

  static void Make(string folder) {
    view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(30, 31, 34), Visible = false };
    var p = pane = new DiscordPane(view, undock => DiscordChat.Undock(undock));
    p.VisibleChanged += delegate { Awake(!p.IsDisposed && p.Visible); };
    p.Disposed += delegate { if (pane != p) return; pane = null; view = null; screenFromDock = false; var w = window; window = null; if (w != null && !w.IsDisposed) w.CloseNow(); DiscordChat.Set(false, ""); };
  }

  // Moves the page to the main window or its own one, and shows it there. The page itself carries on: same call, same place in the chat.
  static void Place(bool dock) {
    if (dock && DiscordChat.DockIn != null) {
      pane.InMain = true; pane.BarShown = true;
      if (pane.Parent is DiscordWindow || pane.Parent == null) { pane.Visible = false; pane.Dock = DockStyle.None; DiscordChat.DockIn(pane); }
      var w = window; window = null; if (w != null && !w.IsDisposed) w.CloseNow();      // empty now
      pane.Visible = true; pane.BringToFront();
    } else {
      if (window == null || window.IsDisposed) window = new DiscordWindow();
      if (pane.Parent != window) { pane.Visible = false; window.Controls.Add(pane); pane.Dock = DockStyle.Fill; }
      pane.InMain = false; pane.Visible = true;
      if (!window.Visible) window.Show();
      if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
      window.Activate();
    }
    if (view != null && view.CoreWebView2 != null) Program.Try(() => view.Focus());
  }

  static async void Start(string folder) {
    var p = pane; var v = view; string problem = null; bool noRuntime = false;
    try {
      WebView2Files.PrepareLoader();
      var env = await CoreWebView2Environment.CreateAsync(null, folder);
      if (p.IsDisposed) return;
      v.Visible = true;
      await v.EnsureCoreWebView2Async(env);
      if (p.IsDisposed) return;
      var web = v.CoreWebView2;
      web.NewWindowRequested += (o, e) => {
        if (DiscordChat.IsDiscord(e.Uri) || e.Uri == "" || e.Uri == "about:blank") return;       // Discord's own pop-outs (calls, streams)
        e.Handled = true; Outside(e.Uri);
      };
      web.NavigationStarting += (o, e) => { if (e.Uri != "about:blank" && !DiscordChat.IsDiscord(e.Uri)) { e.Cancel = true; if (e.IsUserInitiated) Outside(e.Uri); } };
      // an invite page tries to start the Discord app: stay here
      web.LaunchingExternalUriScheme += (o, e) => { if ((e.Uri ?? "").StartsWith("discord:", StringComparison.OrdinalIgnoreCase)) e.Cancel = true; };
      web.DocumentTitleChanged += delegate { DiscordChat.Set(true, DiscordChat.UnreadIn(web.DocumentTitle)); };
      web.FaviconChanged += async delegate {                     // Discord's own icon for Netbeast's Discord button, if it isn't here yet (not the one with a message count on it)
        if (StoreIcons.HasDiscord || DiscordChat.UnreadIn(web.DocumentTitle) != "") return;
        try { using (var st = await web.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png)) using (var ms = new MemoryStream()) { if (st == null) return; st.CopyTo(ms); if (ms.Length > 64) StoreIcons.KeepDiscord(ms.ToArray()); } } catch { }
      };
      web.ContainsFullScreenElementChanged += delegate { Later(p, () => FullScreen(web.ContainsFullScreenElement)); };
      web.WindowCloseRequested += delegate { Later(p, () => { if (p.InMain) DiscordChat.Hide(); else if (window != null) window.Tuck(); }); };
      web.NavigationCompleted += (o, e) => {
        if (e.IsSuccess) { p.Loading = false; p.Title = "Discord"; return; }
        if (e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled || e.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionAborted) return;
        p.Title = "Discord \u2014 couldn't connect";
      };
      web.ProcessFailed += (o, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) Program.Try(web.Reload); else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) Later(p, Quit); };
      DiscordChat.Set(true, "");
      web.Navigate(target);
      Program.Try(() => v.Focus());
    }
    catch (WebView2RuntimeNotFoundException) { noRuntime = true; }
    catch (Exception x) { problem = x.Message; }
    if (p.IsDisposed || (problem == null && !noRuntime)) return;
    Drop(p); DiscordChat.Trouble(noRuntime ? null : problem);
  }
  static void Later(DiscordPane p, Action a) { Program.Try(() => p.BeginInvoke((Action)(() => { if (!p.IsDisposed) Program.Try(a); }))); }

  // hidden: calls, sounds and new-message counts carry on, with less memory
  static void Awake(bool on) { Program.Try(() => { if (view != null && view.CoreWebView2 != null) view.CoreWebView2.MemoryUsageTargetLevel = on ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low; }); }

  // a stream or video put on full screen: the whole screen, not just Discord's part of the main window
  static void FullScreen(bool on) {
    if (on) {
      if (pane.InMain) { if (!pane.Visible) return; var screen = Screen.FromControl(pane); Place(false); screenFromDock = true; window.On(screen); }
      pane.BarShown = false; window.FullScreen(true);
    } else {
      bool shown = window != null && !window.IsDisposed && window.Visible;
      pane.BarShown = true; if (window != null && !window.IsDisposed) window.FullScreen(false);
      if (screenFromDock) { screenFromDock = false; if (shown) Place(WantDock); }
    }
  }
  static void Outside(string url) { Uri u; if (Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http")) Program.Try(() => Program.Open(u.AbsoluteUri)); }
}

// Discord's own window, once undocked
class DiscordWindow : Form, IWebWindow {
  static Rectangle last;                            // where it was, for the next time it's undocked
  bool now, full; FormWindowState before;
  public DiscordWindow() {
    Text = "Discord"; MinimumSize = new Size(560, 420); ClientSize = new Size(1180, 798); StartPosition = FormStartPosition.CenterScreen;
    if (last.Width > 0 && SystemInformation.VirtualScreen.IntersectsWith(last)) { StartPosition = FormStartPosition.Manual; Bounds = last; }
    BackColor = Color.FromArgb(30, 31, 34); ForeColor = Color.White; Font = Theme.Font(9.5f);
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
    Native.BlackTitleBar(this);
    FormClosing += (o, e) => { if (e.CloseReason == CloseReason.UserClosing && !now) { e.Cancel = true; Tuck(); } };
  }
  void Remember() { if (!full) last = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds; }
  public void CloseNow() { if (Disposing) return; if (Visible) Remember(); now = true; Close(); Dispose(); }
  public void Tuck() { if (full) FullScreen(false); Remember(); Hide(); }        // out of sight but still connected
  public void On(Screen s) { if (Screen.FromControl(this).DeviceName == s.DeviceName) return; WindowState = FormWindowState.Normal; var a = s.WorkingArea; Location = new Point(a.Left + Math.Max(0, (a.Width - Width) / 2), a.Top + Math.Max(0, (a.Height - Height) / 2)); }
  public void FullScreen(bool on) {
    if (on == full) return;
    if (on) { Remember(); before = WindowState; full = true; WindowState = FormWindowState.Normal; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; }
    else { full = false; FormBorderStyle = FormBorderStyle.Sizable; WindowState = before; }
  }
}
