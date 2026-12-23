// Netbeast - signing in to Rumble on Rumble's own page (Windows). Rumble's website no longer accepts the old password
// method for every account, so Netbeast shows auth.rumble.com in a WebView2 window (Microsoft Edge's engine, part of
// Windows 10 and 11) and keeps only Rumble's sign-in cookies, encrypted on this PC. Google, Apple and two-step sign-in
// work as they do on rumble.com.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Microsoft's WebView2 files ride inside Netbeast.exe and are unpacked to Netbeast's folder when first needed
static class WebView2Files {
  static bool registered, loaderSet;
  static string Dir { get { return Path.Combine(Program.DataDir, "webview2", "1.0.3856.49"); } }
  public static string DataFolder { get { return Path.Combine(Program.DataDir, "webview2-data"); } }

  // Forgets the sign-in page's own saved data, so Disconnect leaves nothing behind
  public static void ForgetSignIns() {
    Program.Try(() => { if (Directory.Exists(DataFolder)) Directory.Delete(DataFolder, true); });
  }

  // Called at start-up: when .NET looks for the WebView2 assemblies, hand it the unpacked copies
  public static void Register() {
    if (registered) return;
    registered = true;
    AppDomain.CurrentDomain.AssemblyResolve += (o, e) => {
      var name = new AssemblyName(e.Name).Name;
      if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms") return null;
      try { return Assembly.LoadFrom(Unpack(name + ".dll", name + ".dll")); } catch { return null; }
    };
  }

  static string Unpack(string resource, string fileName) {
    var path = Path.Combine(Dir, fileName);
    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)) {
      if (s == null) throw new FileNotFoundException("Netbeast is missing " + resource);
      if (File.Exists(path) && new FileInfo(path).Length == s.Length) return path;
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      var tmp = path + ".tmp";
      using (var f = File.Create(tmp)) s.CopyTo(f);
      if (File.Exists(path)) File.Delete(path);
      File.Move(tmp, path);
    }
    return path;
  }

  // The small native loader for this PC's processor
  public static void PrepareLoader() {
    if (loaderSet) return;
    var arch = string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase) ? "arm64"
      : Environment.Is64BitProcess ? "x64" : "x86";
    var file = Unpack("WebView2Loader." + arch + ".dll", Path.Combine(arch, "WebView2Loader.dll"));
    CoreWebView2Environment.SetLoaderDllFolderPath(Path.GetDirectoryName(file));
    loaderSet = true;
  }
}

// marks a window with a web page inside (kept solid when Netbeast's windows are see-through)
interface IWebWindow { }

class RumbleWebSignIn : Form, IWebWindow {
  public const string SignInUrl = "https://auth.rumble.com/?theme=s&redirect_uri=https%3A%2F%2Frumble.com%2Faccount%2Fcontent&lang=en_US";
  public const string RuntimePage = "https://developer.microsoft.com/microsoft-edge/webview2/";
  readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
  readonly Label note = new Label { Dock = DockStyle.Top, Height = 44, Padding = new Padding(14, 8, 14, 4), ForeColor = Color.Gainsboro };
  bool finishing;
  public bool Done, NoRuntime;
  public string Problem;

  RumbleWebSignIn() {
    Text = "Sign in to Rumble"; ClientSize = new Size(520, 760); StartPosition = FormStartPosition.CenterParent; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(9.5f);
    Native.BlackTitleBar(this);
    note.Text = "Sign in with your Rumble account. Netbeast keeps only Rumble's sign-in, encrypted on this PC, to change your stream's category.";
    Controls.Add(view); Controls.Add(note);
    Shown += async delegate {
      try {
        WebView2Files.PrepareLoader();
        var env = await CoreWebView2Environment.CreateAsync(null, WebView2Files.DataFolder);
        await view.EnsureCoreWebView2Async(env);
        view.CoreWebView2.NavigationCompleted += delegate { Check(); };
        view.CoreWebView2.Navigate(SignInUrl);
      } catch (WebView2RuntimeNotFoundException) { NoRuntime = true; Close(); }
      catch (Exception x) { Problem = x.Message; Close(); }
    };
  }

  // Back on rumble.com (not the sign-in page) means Rumble signed you in: keep its cookies and close
  async void Check() {
    if (finishing || IsDisposed || view.CoreWebView2 == null) return;
    Uri at;
    if (!Uri.TryCreate(view.CoreWebView2.Source, UriKind.Absolute, out at)) return;
    var host = at.Host.ToLowerInvariant();
    if (host != "rumble.com" && host != "www.rumble.com") return;
    if (!at.AbsolutePath.StartsWith("/account", StringComparison.OrdinalIgnoreCase)) return;
    finishing = true;
    try {
      var cookies = await view.CoreWebView2.CookieManager.GetCookiesAsync("https://rumble.com");
      var pairs = cookies.Where(c => !string.IsNullOrEmpty(c.Name)).Select(c => c.Name + "=" + c.Value).Distinct().ToList();
      var session = cookies.FirstOrDefault(c => c.Name == "u_s");
      if (pairs.Count == 0) { finishing = false; return; }
      RumbleStream.KeepCookies(string.Join("; ", pairs.ToArray()), session != null ? session.Value : "");
      Done = true; DialogResult = DialogResult.OK; Close();
    } catch (Exception x) { Problem = x.Message; finishing = false; }
  }

  // true = signed in, false = closed, null = WebView2 can't run here (use the password form instead)
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static bool? Run(IWin32Window owner) {
    using (var f = new RumbleWebSignIn()) {
      f.ShowDialog(owner);
      if (f.Done) return true;
      if (f.NoRuntime) {
        if (MessageBox.Show(owner, "Rumble's sign-in page needs Microsoft Edge WebView2, which isn't installed on this PC. Open Microsoft's download page?\n\nYou can also sign in with your username and password instead.",
              "Connect Rumble", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Program.Try(() => Program.Open(RuntimePage));
        return null;
      }
      if (f.Problem != null) { MessageBox.Show(owner, "Rumble's sign-in page couldn't open: " + f.Problem + "\n\nYou can sign in with your username and password instead.", "Connect Rumble"); return null; }
      return false;
    }
  }

}

// ---------- intro music from Spotify ----------
// Spotify songs can't be saved or copied, so the song plays through Spotify's own embedded player in a hidden window.
// Without a Spotify sign-in (or without Premium) Spotify plays its 30-second preview; signed in with Premium, the full song.
static class SpotifyLinks {
  // A Spotify link to a song, playlist or album (open.spotify.com/..., with or without a language part or ?si=), or a spotify: link
  //   -> spotify:track:ID / spotify:playlist:ID / spotify:album:ID
  public static string TrackUri(string text) {
    var m = System.Text.RegularExpressions.Regex.Match((text ?? "").Trim(), @"(?:open\.spotify\.com/(?:intl-[a-z-]+/)?|spotify:)(track|playlist|album)[/:]([A-Za-z0-9]{22})");
    return m.Success ? "spotify:" + m.Groups[1].Value + ":" + m.Groups[2].Value : null;
  }
  public static string Url(string uri) { var p = uri.Split(':'); return "https://open.spotify.com/" + p[1] + "/" + p[2]; }
  public static string Kind(string uri) { var p = (uri ?? "").Split(':'); return p.Length == 3 ? (p[1] == "track" ? "song" : p[1]) : "song"; }
  // The song's (or playlist's) name, from Spotify's public page info
  public static string Title(string uri) {
    try { var json = Web.Get("https://open.spotify.com/oembed?url=" + Uri.EscapeDataString(Url(uri))); var t = Json.Text(json, "title"); return t != "" ? t : null; } catch { return null; }
  }
}

static class SpotifyIntro {
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static SongPlayer Open(string uri) { return SpotifyLinks.TrackUri(uri) == null ? null : new SpotifySong(SpotifyLinks.TrackUri(uri)); }
}

// Spotify's player in a window nobody sees. Behaves like the intro's normal song player, so Stop music and the fade work the same.
class SpotifySong : SongPlayer {
  Form host;
  readonly DateTime opened = DateTime.Now;
  internal volatile bool started, ended, failed, Audible;
  // Spotify's player lives on its own thread with its own message loop: when the intro's window closes, Windows Forms closes
  // every window of that thread's message loop, and the player would go with it before the main window even opened
  public SpotifySong(string uri) {
    var ready = new System.Threading.ManualResetEvent(false);
    var t = new System.Threading.Thread(() => {
      try { host = SpotifyHost.Make(this, uri); } catch (Exception x) { SpotifyHost.Log("couldn't open the player window: " + x.Message); failed = true; }
      ready.Set();
      if (host != null) Application.Run();          // until Close
    }) { IsBackground = true, Name = "Spotify intro" };
    t.SetApartmentState(System.Threading.ApartmentState.STA);
    t.Start();
    ready.WaitOne(5000);
  }
  public override void Play() { }                                  // Spotify's player starts by itself as soon as it's ready
  public override bool IsPlaying {
    get {
      if (failed || ended) return false;
      if (!started) return (DateTime.Now - opened).TotalSeconds < 20;      // still loading: give it time
      return true;
    }
  }
  public override void Volume(int level) { bool quiet = level < 350; OnPlayer(() => SpotifyHost.Mute(host, quiet)); }   // Spotify's player has no volume control: go quiet near the end of the fade
  public override void Close() {
    ended = true;
    OnPlayer(() => { SpotifyHost.Log("stopped"); if (!host.IsDisposed) host.Close(); Application.ExitThread(); });
  }
  void OnPlayer(Action a) { var h = host; if (h != null && !h.IsDisposed && h.IsHandleCreated) Program.Try(() => h.BeginInvoke(a)); }
}

class SpotifyHost : Form, IWebWindow {
  // One setup per thread, shared by every Spotify window on it: players opening at the same moment wait for the same one
  // (two being made at once, for the same folder, fails with "the group or resource is not in the correct state")
  [ThreadStatic] static System.Threading.Tasks.Task<CoreWebView2Environment> env;
  internal static System.Threading.Tasks.Task<CoreWebView2Environment> Env() {
    WebView2Files.PrepareLoader();
    if (env == null || env.IsFaulted || env.IsCanceled)    // its own folder, and allowed to play sound without a click (only Netbeast's own page asks it to)
      env = CoreWebView2Environment.CreateAsync(null, System.IO.Path.Combine(Program.DataDir, "webview2-spotify"),
        new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required"));
    return env;
  }
  internal static void ForgetEnv() { env = null; }

  readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
  readonly SpotifySong song;
  string firstSong = ""; long lastPos; int updates;
  protected override bool ShowWithoutActivation { get { return true; } }
  protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x08000000; return p; } }   // no taskbar button, never takes focus

  SpotifyHost(SpotifySong s, string uri) {
    song = s;
    FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
    Location = new Point(-6000, -6000); Size = new Size(320, 400);
    Controls.Add(view);
    Load += async delegate {
      try {
        Log("starting (" + uri + ")");
        var e0 = await Env();
        Log("WebView2 " + e0.BrowserVersionString + " ready");
        await view.EnsureCoreWebView2Async(e0);
        var dir = System.IO.Path.Combine(Program.DataDir, "spotify-player");
        System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "intro.html"), Page(uri));
        view.CoreWebView2.SetVirtualHostNameToFolderMapping("netbeast-intro.local", dir, CoreWebView2HostResourceAccessKind.Allow);
        view.CoreWebView2.NavigationCompleted += (o, e) => Log("page " + (e.IsSuccess ? "loaded" : "failed: " + e.WebErrorStatus));
        view.CoreWebView2.IsDocumentPlayingAudioChanged += (o, e) => { bool on = view.CoreWebView2.IsDocumentPlayingAudio; if (on) song.Audible = true; Log(on ? "sound is playing" : "sound stopped"); };
        view.CoreWebView2.WebMessageReceived += (o, e) => {
          var m = e.TryGetWebMessageAsString() ?? "";
          if (m.StartsWith("log ")) { Log(m.Substring(4)); return; }
          if (m.StartsWith("error")) { Log(m); song.failed = true; return; }
          if (m.Contains("\"isBuffering\":false") && m.Contains("\"isPaused\":false")) song.Audible = true;
          if (updates < 12 || updates % 10 == 0) Log("player: " + (m.Length > 160 ? m.Substring(0, 160) : m));   // the first updates, then every 10th
          updates++;
          if (song.ended) return;
          // only the first song plays: stop when it reaches its end, when a different song starts, or when it jumps back to the start
          bool started = song.started;
          bool done = FirstSongOver(m, ref started, ref firstSong, ref lastPos);
          song.started = started;
          if (done) { Log("first song over"); song.ended = true; Program.Try(() => { view.CoreWebView2.IsMuted = true; var _ = view.CoreWebView2.ExecuteScriptAsync("window.nbc && window.nbc.pause()"); }); }
        };
        view.CoreWebView2.Navigate("https://netbeast-intro.local/intro.html");
      } catch (Exception x) { Log("couldn't start: " + x.GetType().Name + ": " + x.Message); song.failed = true; }
    };
  }

  // What happened, step by step: %AppData%\Netbeast\spotify-intro.log (replaced each time Netbeast starts)
  static bool logStarted;
  static readonly object logLock = new object();
  internal static void Log(string what) {
    lock (logLock) Program.Try(() => {
      var f = System.IO.Path.Combine(Program.DataDir, "spotify-intro.log");
      var line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + what + Environment.NewLine;
      if (!logStarted) { logStarted = true; System.IO.File.WriteAllText(f, line); } else System.IO.File.AppendAllText(f, line);
    });
  }

  // Reads one update from Spotify's player; true once the first song is over (end reached, a different song, or back to the start)
  internal static bool FirstSongOver(string m, ref bool started, ref string firstSong, ref long lastPos) {
    var playing = Json.Text(m, "playingURI");
    long pos, dur; bool hasPos = long.TryParse(Json.Number(m, "position"), out pos); long.TryParse(Json.Number(m, "duration"), out dur);
    if (!started && m.Contains("\"isPaused\":false")) { started = true; firstSong = playing; }
    if (!started) return false;
    bool done = (dur > 0 && hasPos && pos >= dur - 1200)
             || (firstSong != "" && playing != "" && playing != firstSong)
             || (hasPos && lastPos > 5000 && pos < lastPos - 5000);
    if (hasPos) lastPos = pos;
    return done;
  }

  static string Page(string uri) {
    // Spotify's player is asked to play when it's ready, and asked again a few times if no sound has started
    return "<!doctype html><html><body style=\"margin:0;background:#000\"><div id=\"e\"></div><script>" +
      "function nblog(m){try{window.chrome.webview.postMessage('log '+m);}catch(x){}}" +
      "nblog('page script running');" +
      "window.onSpotifyIframeApiReady=function(api){nblog('Spotify player code loaded');api.createController(document.getElementById('e'),{uri:'" + uri + "',width:300,height:380},function(c){" +
      "window.nbc=c;nblog('Spotify player created');var playing=false;try{c.play();}catch(x){}" +
      "c.addListener('ready',function(){nblog('Spotify player ready: asking it to play');c.play();});" +
      "c.addListener('playback_update',function(e){if(e.data&&!e.data.isPaused)playing=true;window.chrome.webview.postMessage(JSON.stringify(e.data));});" +
      "var tries=0;var again=setInterval(function(){if(playing||tries>=5){clearInterval(again);return;}tries++;nblog('not playing yet: asking again ('+tries+')');try{c.resume();}catch(x){c.play();}},2500);" +
      "});};" +
      "window.onerror=function(m){window.chrome.webview.postMessage('error '+m);};" +
      "setTimeout(function(){if(!window.nbc)nblog('Spotify player code did not load after 10 seconds');},10000);" +
      "setInterval(function(){try{var f=document.querySelector('iframe');nblog('check: iframe '+(f?f.src.substring(0,80):'missing'));}catch(x){}},8000);" +
      "</script><script src=\"https://open.spotify.com/embed/iframe-api/v1\" async onerror=\"nblog('could not download Spotify player code')\"></script></body></html>";
  }

  internal static Form Make(SpotifySong s, string uri) { var f = new SpotifyHost(s, uri); f.Show(); return f; }
  internal static void Mute(Form f, bool quiet = true) { var h = f as SpotifyHost; if (h != null && !h.IsDisposed && h.view.CoreWebView2 != null) Program.Try(() => h.view.CoreWebView2.IsMuted = quiet); }
}

// Spotify's own embedded player in a Netbeast window (the big panel and the mini player share one song, playlist or album).
// Signed in to Spotify (with Premium), whole songs play; otherwise Spotify plays 30-second previews.
// When one starts playing, the other one is paused, so two songs never play at once.
class SpotifyView : Panel {
  static readonly List<SpotifyView> all = new List<SpotifyView>();
  // The web page lives in its own small solid window that sits exactly over this spot and follows it. Netbeast's main
  // window can be see-through, and a web page inside a see-through window shows but doesn't take clicks.
  readonly PlayerWindow host = new PlayerWindow();
  WebView2 view = NewView();
  static WebView2 NewView() { return new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(18, 18, 18) }; }
  readonly Label note = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.Gainsboro, Visible = false, Font = Theme.Font(8.5f) };
  public event Action<string> TitleChanged;
  bool mutedForOther, starting;
  // the narrowest width Spotify's player is laid out for: narrower and the page is shrunk to fit, so its buttons stay on screen
  public int MinPageWidth;
  void FitZoom() {
    if (MinPageWidth <= 0 || view.CoreWebView2 == null || Width <= 0) return;
    double z = Math.Min(1.0, Width / (double)MinPageWidth);
    Program.Try(() => { if (Math.Abs(view.ZoomFactor - z) > 0.01) view.ZoomFactor = z; });
  }
  Form owner;
  readonly Timer follow = new Timer { Interval = 400 };

  class PlayerWindow : Form, IWebWindow {
    public PlayerWindow() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Color.FromArgb(18, 18, 18); }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80; return p; } }   // a tool window: no taskbar button, not in Alt+Tab
  }

  public SpotifyView() {
    BackColor = Color.FromArgb(18, 18, 18);
    host.Controls.Add(view); Controls.Add(note);
    all.Add(this);
    Disposed += delegate { all.Remove(this); follow.Dispose(); Program.Try(host.Dispose); };
    // keep the player window over this spot: when Netbeast moves, resizes, hides or is minimized
    EventHandler place = delegate { Follow(); };
    SizeChanged += place; LocationChanged += place; VisibleChanged += place;
    SizeChanged += delegate { FitZoom(); };
    follow.Tick += place;
    Action hook = () => {
      var f = FindForm();
      if (f == null || f == owner || f == host) return;
      owner = f;
      f.Move += place; f.Resize += place; f.VisibleChanged += place; f.Shown += place;
      follow.Start();
      Follow();
    };
    ParentChanged += delegate { hook(); };
    HandleCreated += delegate { hook(); };
    HandleCreated += async delegate {
      if (starting) return;          // once only: setting up the same player twice fails
      starting = true;
      try {
        // "not in the correct state" (0x8007139F): the intro player still holds the shared Spotify data folder.
        // Retry for several seconds, recreating the view each time, until the intro releases it.
        for (int attempt = 0; ; attempt++) {
          try { await view.EnsureCoreWebView2Async(await SpotifyHost.Env()); break; }
          catch (System.Runtime.InteropServices.COMException x) {
            if (x.HResult != unchecked((int)0x8007139F) || attempt >= 6) throw;
            SpotifyHost.ForgetEnv();
            await System.Threading.Tasks.Task.Delay(1200);
            host.Controls.Remove(view); Program.Try(view.Dispose);
            view = NewView(); host.Controls.Add(view); view.CreateControl();
          }
        }
        view.CoreWebView2.Settings.AreDevToolsEnabled = false;
        view.CoreWebView2.Settings.IsZoomControlEnabled = false;
        FitZoom();
        // links in the player (an artist, "Open in Spotify") open in the browser instead of inside Netbeast
        view.CoreWebView2.NewWindowRequested += (o, e) => { e.Handled = true; OpenOutside(e.Uri); };
        view.CoreWebView2.NavigationStarting += (o, e) => {
          Uri at; if (Uri.TryCreate(e.Uri, UriKind.Absolute, out at) && !(at.Host == "open.spotify.com" && at.AbsolutePath.StartsWith("/embed/"))) { e.Cancel = true; OpenOutside(e.Uri); }
        };
        view.CoreWebView2.FaviconChanged += async delegate { await KeepIcon(view.CoreWebView2); };
        view.CoreWebView2.IsDocumentPlayingAudioChanged += delegate {
          if (view.CoreWebView2.IsDocumentPlayingAudio && !mutedForOther) foreach (var other in all.ToArray()) if (other != this) other.PauseForOther();
          if (!view.CoreWebView2.IsDocumentPlayingAudio) foreach (var other in all.ToArray()) if (other != this && other.mutedForOther) other.Unmute();
        };
        Load();
      } catch (WebView2RuntimeNotFoundException) { Show("Needs Microsoft Edge WebView2, which isn't installed on this PC."); }
      catch (Exception x) { SpotifyHost.Log("Spotify player in the main window couldn't open: " + x.GetType().Name + " " + x.HResult.ToString("X8") + ": " + x.Message); Show("The Spotify player couldn't open: " + x.Message); }
    };
  }

  // Spotify's own icon, as its website gives it to this player: kept for the intro when the Spotify app isn't installed
  static async System.Threading.Tasks.Task KeepIcon(CoreWebView2 core) {
    try {
      Uri at; if (!Uri.TryCreate(core.Source, UriKind.Absolute, out at) || at.Host != "open.spotify.com") return;
      var file = StoreIcons.SpotifyIconFile;
      if (File.Exists(file) && (DateTime.Now - File.GetLastWriteTime(file)).TotalDays < 7) return;
      using (var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png)) {
        if (stream == null) return;
        using (var img = Image.FromStream(stream)) { if (img.Width < 16) return; img.Save(file + ".new", System.Drawing.Imaging.ImageFormat.Png); }
      }
      if (File.Exists(file)) File.Delete(file);
      File.Move(file + ".new", file);
    } catch { }
  }

  public static string Current() { return SpotifyLinks.TrackUri(Settings.PlayerSpotify) ?? Settings.DefaultPlayerSpotify; }
  static void OpenOutside(string url) {
    Uri at; if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out at) || at.Scheme != "https") return;
    Program.Try(() => System.Diagnostics.Process.Start(url));
  }
  void Show(string what) { note.Text = what; note.Visible = true; Program.Try(host.Hide); follow.Stop(); }

  bool Showing() {
    if (owner == null || !owner.Visible || owner.WindowState == FormWindowState.Minimized || note.Visible || IsDisposed) return false;
    for (Control c = this; c != null; c = c.Parent) if (!c.Visible) return false;
    return Width > 10 && Height > 10;
  }
  void Follow() {
    if (host.IsDisposed) return;
    if (!Showing()) { if (host.Visible) host.Hide(); return; }
    var r = RectangleToScreen(ClientRectangle);
    if (host.Bounds != r) host.Bounds = r;
    if (!host.Visible) { host.Show(owner); host.Bounds = r; }
  }

  // the other player started: press this one's pause button (and keep it quiet if that didn't work)
  void PauseForOther() {
    var core = view.CoreWebView2;
    if (core == null || !core.IsDocumentPlayingAudio) return;
    Program.Try(() => { var _ = core.ExecuteScriptAsync("(function(){var b=document.querySelector('[data-testid=\"play-pause-button\"]');if(b&&/pause/i.test(b.getAttribute('aria-label')||''))b.click();})()"); });
    var check = new Timer { Interval = 1200 };
    check.Tick += delegate { check.Stop(); check.Dispose(); Program.Try(() => { if (view.CoreWebView2 != null && view.CoreWebView2.IsDocumentPlayingAudio) { mutedForOther = true; view.CoreWebView2.IsMuted = true; } }); };
    check.Start();
  }
  void Unmute() { mutedForOther = false; Program.Try(() => { if (view.CoreWebView2 != null) view.CoreWebView2.IsMuted = false; }); }

  // Voice/media control of the embedded Spotify player: "next", "prev", "pause", "play".
  public static void Media(string action) {
    var list = all.ToArray(); if (list.Length == 0) return;
    var playing = list.FirstOrDefault(v => v.view.CoreWebView2 != null && v.view.CoreWebView2.IsDocumentPlayingAudio);
    var target = playing ?? list[list.Length - 1];
    target.DoMedia(action);
  }
  void DoMedia(string action) {
    var core = view.CoreWebView2; if (core == null) return;
    string js;
    if (action == "next") {
      // the embed's Next button (enabled only while a track is playing)
      js = "(function(){var b=document.querySelector('[data-testid=\"skip-forward\"]');if(b&&!b.disabled)b.click();})()";
    } else if (action == "prev") {
      // Previous has no test-id; it's the button right before skip-forward in the same control group
      js = "(function(){var n=document.querySelector('[data-testid=\"skip-forward\"]');if(!n||!n.parentElement)return;var bs=n.parentElement.querySelectorAll('button');for(var i=0;i<bs.length;i++){if(bs[i]===n){if(i>0&&!bs[i-1].disabled)bs[i-1].click();return;}}})()";
    } else {
      bool isPlaying = core.IsDocumentPlayingAudio;
      if (action == "pause" && !isPlaying) return;      // already paused
      if (action == "play" && isPlaying) return;        // already playing
      js = "(function(){var b=document.querySelector('[data-testid=\"play-pause-button\"]');if(b)b.click();})()";
    }
    Program.Try(() => { var _ = core.ExecuteScriptAsync(js); });
  }

  public new void Load() {
    if (view.CoreWebView2 == null) return;
    var uri = Current(); var p = uri.Split(':');
    view.CoreWebView2.Navigate("https://open.spotify.com/embed/" + p[1] + "/" + p[2] + "?theme=0");
    if (TitleChanged != null) TitleChanged("Spotify " + SpotifyLinks.Kind(uri));
    new System.Threading.Thread(() => {
      var t = SpotifyLinks.Title(uri);
      if (t != null) Program.Try(() => BeginInvoke((Action)(() => { if (Current() == uri && TitleChanged != null) TitleChanged(t); })));
    }) { IsBackground = true }.Start();
  }
  public static void LoadAll() { foreach (var v in all.ToArray()) v.Load(); }

  // "Change…": a Spotify link pasted in; both players switch to it
  public static void Change(IWin32Window owner) {
    var pasted = SettingsWindow.PromptFor(owner, "Spotify player", "In Spotify, right-click a song, playlist or album \u2192 Share \u2192 Copy link, then paste it here.\n\nWithout a Spotify Premium sign-in, Spotify plays 30-second previews.", SpotifyLinks.Url(Current()));
    if (pasted == null) return;
    var uri = SpotifyLinks.TrackUri(pasted);
    if (uri == null) { MessageBox.Show(owner, "That doesn't look like a Spotify link. It should start with https://open.spotify.com/track/, /playlist/ or /album/", "Spotify player"); return; }
    Settings.PlayerSpotify = uri; Settings.Save(); LoadAll();
  }
  public static void SignIn(IWin32Window owner) { Program.Try(() => SpotifySignIn.Run(owner)); LoadAll(); }

  internal static LinkLabel Link(string text) {
    return new LinkLabel { Text = text, AutoSize = true, LinkColor = Theme.Cyan, ActiveLinkColor = Color.White, Margin = new Padding(8, 0, 0, 0), Font = Theme.Font(9) };
  }
}

// The big player: a panel on the right of the games
class SpotifyPlayerPanel : Panel {
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static Control Make(Action hide) { return new SpotifyPlayerPanel(hide); }

  SpotifyPlayerPanel(Action hide) {
    Dock = DockStyle.Right; Width = 360; BackColor = Theme.Panel; Padding = new Padding(10, 10, 14, 10);
    var head = new Panel { Dock = DockStyle.Top, Height = 34 };
    var title = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.White, UseMnemonic = false, Font = Theme.Font(10.5f, FontStyle.Bold), Text = "\u266B  Spotify" };
    var links = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 196, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, 8, 0, 0) };
    var close = SpotifyView.Link("Hide"); var change = SpotifyView.Link("Change\u2026"); var signIn = SpotifyView.Link("Sign in");
    links.Controls.Add(close); links.Controls.Add(change); links.Controls.Add(signIn);
    head.Controls.Add(title); head.Controls.Add(links);
    var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
    var player = new SpotifyView { Dock = DockStyle.Fill };
    player.TitleChanged += t => title.Text = "\u266B  " + t;
    body.Controls.Add(player);
    Controls.Add(body); Controls.Add(head);
    new ToolTip().SetToolTip(close, "Hide the player (the music keeps playing)");
    close.LinkClicked += delegate { hide(); };
    change.LinkClicked += delegate { SpotifyView.Change(FindForm()); };
    signIn.LinkClicked += delegate { SpotifyView.SignIn(FindForm()); };
  }
}

// The mini player: Spotify's small player, in the left menu above the weather
class SpotifyMiniPlayer : Panel {
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static Control Make(Action hide) { return new SpotifyMiniPlayer(hide); }

  SpotifyMiniPlayer(Action hide) {
    Dock = DockStyle.Bottom; Height = 110; Padding = new Padding(0, 8, 8, 0);
    var head = new Panel { Dock = DockStyle.Top, Height = 22 };
    var title = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Dim, UseMnemonic = false, AutoEllipsis = true, Font = Theme.Font(8.5f, FontStyle.Bold), Text = "\u266B  Spotify" };
    var change = SpotifyView.Link("Change"); change.Font = Theme.Font(8.5f); change.Dock = DockStyle.Right; change.TextAlign = ContentAlignment.MiddleRight; change.AutoSize = false; change.Width = 52;
    var close = SpotifyView.Link("\u2715"); close.Font = Theme.Font(8.5f); close.Dock = DockStyle.Right; close.TextAlign = ContentAlignment.MiddleRight; close.AutoSize = false; close.Width = 20;
    head.Controls.Add(title); head.Controls.Add(change); head.Controls.Add(close);
    var player = new SpotifyView { Dock = DockStyle.Fill, MinPageWidth = 288 };
    player.TitleChanged += t => title.Text = "\u266B  " + t;
    Controls.Add(player); Controls.Add(head);
    var tip = new ToolTip();
    tip.SetToolTip(change, "Play a different song, playlist or album");
    tip.SetToolTip(close, "Hide the mini player (turn it back on in Settings \u2192 General)");
    change.LinkClicked += delegate { SpotifyView.Change(FindForm()); };
    close.LinkClicked += delegate { hide(); };
  }
}

// "Sign in to Spotify": Spotify's own sign-in page, so a Premium account can play the whole song
class SpotifySignIn : Form, IWebWindow {
  readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
  SpotifySignIn() {
    Text = "Sign in to Spotify"; ClientSize = new Size(520, 760); StartPosition = FormStartPosition.CenterParent; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; Native.BlackTitleBar(this);
    Controls.Add(view);
    Shown += async delegate {
      try {
        await view.EnsureCoreWebView2Async(await SpotifyHost.Env());
        view.CoreWebView2.NavigationCompleted += delegate {
          Uri at; if (Uri.TryCreate(view.CoreWebView2.Source, UriKind.Absolute, out at) && at.Host == "open.spotify.com") Close();   // signed in: back on Spotify
        };
        view.CoreWebView2.Navigate("https://accounts.spotify.com/login?continue=" + Uri.EscapeDataString("https://open.spotify.com/"));
      } catch (WebView2RuntimeNotFoundException) { MessageBox.Show(this, "This needs Microsoft Edge WebView2, which isn't installed on this PC.", Text); Close(); }
      catch (Exception x) { MessageBox.Show(this, "Spotify's sign-in page couldn't open: " + x.Message, Text); Close(); }
    };
  }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static void Run(IWin32Window owner) { using (var f = new SpotifySignIn()) f.ShowDialog(owner); }
}
