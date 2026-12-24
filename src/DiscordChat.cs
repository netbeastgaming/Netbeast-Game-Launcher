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
  internal static WebDock dock;
  public static bool Docked { get { return dock != null && dock.Docked; } }     // showing in the main window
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
  public static void Hide() { if (dock != null) dock.Hide(); }
  public static void Undock(bool undock) { if (dock != null) Program.Try(() => dock.Move(undock)); }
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
  public static void Quit() { if (dock != null) Program.Try(dock.Quit); }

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

// The one Discord page
static class DiscordBrowser {
  static WebDock dock { get { return DiscordChat.dock; } set { DiscordChat.dock = value; } }
  static WebView2 view; static string target;

  public static void Open(string url, bool go, string folder) {
    if (dock == null || !dock.Alive) { target = url; Make(); dock.Show(); Start(folder); return; }
    dock.Show();
    if (go) { target = url; if (view.CoreWebView2 != null) view.CoreWebView2.Navigate(url); }
  }
  static void Make() {
    var back = Color.FromArgb(30, 31, 34);
    var v = view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = back, Visible = false };
    var d = dock = new WebDock("Discord", v, back, 760, new Size(1180, 798), true, () => Settings.DiscordDocked, on => Settings.DiscordDocked = on);
    d.FocusPage = () => { if (v.CoreWebView2 != null) v.Focus(); };
    // hidden: calls, sounds and new-message counts carry on, with less memory
    d.Pane.VisibleChanged += delegate { Program.Try(() => { if (d.Alive && v.CoreWebView2 != null) v.CoreWebView2.MemoryUsageTargetLevel = d.Pane.Visible ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low; }); };
    d.Gone += delegate { if (dock != d) return; dock = null; view = null; MemoryUse.PageClosed("Discord"); DiscordChat.Set(false, ""); };
  }

  static async void Start(string folder) {
    var d = dock; var v = view; string problem = null; bool noRuntime = false;
    try {
      WebView2Files.PrepareLoader();
      var env = await CoreWebView2Environment.CreateAsync(null, folder);
      if (!d.Alive) return;
      v.Visible = true;
      await v.EnsureCoreWebView2Async(env);
      if (!d.Alive) return;
      var web = v.CoreWebView2;
      MemoryUse.PageOpened("Discord", web.BrowserProcessId);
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
      web.ContainsFullScreenElementChanged += delegate { d.Later(() => d.FullScreen(web.ContainsFullScreenElement)); };
      web.WindowCloseRequested += delegate { d.Later(d.PageClosed); };
      web.NavigationCompleted += (o, e) => {
        if (e.IsSuccess) { d.Pane.Note = null; d.Pane.Title = "Discord"; return; }
        if (e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled || e.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionAborted) return;
        d.Pane.Title = "Discord \u2014 couldn't connect";
      };
      web.ProcessFailed += (o, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) Program.Try(web.Reload); else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) d.Later(d.Quit); };
      DiscordChat.Set(true, "");
      web.Navigate(target);
      Program.Try(() => v.Focus());
    }
    catch (WebView2RuntimeNotFoundException) { noRuntime = true; }
    catch (Exception x) { problem = x.Message; }
    if (!d.Alive || (problem == null && !noRuntime)) return;
    d.Quit(); DiscordChat.Trouble(noRuntime ? null : problem);
  }
  static void Outside(string url) { Uri u; if (Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http")) Program.Try(() => Program.Open(u.AbsoluteUri)); }
}
