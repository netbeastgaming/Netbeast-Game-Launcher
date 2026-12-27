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
static class WebView2Files
{
    static bool registered,
        loaderSet;
    static string Dir
    {
        get { return Path.Combine(Program.DataDir, "webview2", "1.0.3856.49"); }
    }
    public static string DataFolder
    {
        get { return Path.Combine(Program.DataDir, "webview2-data"); }
    }

    // Forgets the sign-in page's own saved data, so Disconnect leaves nothing behind
    public static void ForgetSignIns()
    {
        Program.Try(() =>
        {
            if (Directory.Exists(DataFolder))
                Directory.Delete(DataFolder, true);
        });
    }

    // Called at start-up: when .NET looks for the WebView2 assemblies, hand it the unpacked copies
    public static void Register()
    {
        if (registered)
            return;
        registered = true;
        AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
        {
            var name = new AssemblyName(e.Name).Name;
            if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms")
                return null;
            try
            {
                return Assembly.LoadFrom(Unpack(name + ".dll", name + ".dll"));
            }
            catch
            {
                return null;
            }
        };
    }

    static string Unpack(string resource, string fileName)
    {
        var path = Path.Combine(Dir, fileName);
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        {
            if (s == null)
                throw new FileNotFoundException("Netbeast is missing " + resource);
            if (File.Exists(path) && new FileInfo(path).Length == s.Length)
                return path;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            using (var f = File.Create(tmp))
                s.CopyTo(f);
            if (File.Exists(path))
                File.Delete(path);
            File.Move(tmp, path);
        }
        return path;
    }

    // The small native loader for this PC's processor
    public static void PrepareLoader()
    {
        if (loaderSet)
            return;
        var arch =
            string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase)
                ? "arm64"
            : Environment.Is64BitProcess ? "x64"
            : "x86";
        var file = Unpack("WebView2Loader." + arch + ".dll", Path.Combine(arch, "WebView2Loader.dll"));
        CoreWebView2Environment.SetLoaderDllFolderPath(Path.GetDirectoryName(file));
        loaderSet = true;
    }
}

// marks a window with a web page inside (kept solid when Netbeast's windows are see-through)
interface IWebWindow { }

class RumbleWebSignIn : Form, IWebWindow
{
    public const string SignInUrl = "https://auth.rumble.com/?theme=s&redirect_uri=https%3A%2F%2Frumble.com%2Faccount%2Fcontent&lang=en_US";
    public const string RuntimePage = "https://developer.microsoft.com/microsoft-edge/webview2/";
    readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
    readonly Label note = new Label
    {
        Dock = DockStyle.Top,
        Height = 44,
        Padding = new Padding(14, 8, 14, 4),
        ForeColor = Color.Gainsboro,
    };
    bool finishing;
    public bool Done,
        NoRuntime;
    public string Problem;

    RumbleWebSignIn()
    {
        Text = "Sign in to Rumble";
        ClientSize = new Size(520, 760);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(9.5f);
        Native.BlackTitleBar(this);
        note.Text =
            "Sign in with your Rumble account. Netbeast keeps only Rumble's sign-in, encrypted on this PC, to change your stream's category.";
        Controls.Add(view);
        Controls.Add(note);
        Shown += async delegate
        {
            try
            {
                WebView2Files.PrepareLoader();
                var env = await CoreWebView2Environment.CreateAsync(null, WebView2Files.DataFolder);
                await view.EnsureCoreWebView2Async(env);
                view.CoreWebView2.NavigationCompleted += delegate
                {
                    Check();
                };
                view.CoreWebView2.Navigate(SignInUrl);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                NoRuntime = true;
                Close();
            }
            catch (Exception x)
            {
                Problem = x.Message;
                Close();
            }
        };
    }

    // Back on rumble.com (not the sign-in page) means Rumble signed you in: keep its cookies and close
    async void Check()
    {
        if (finishing || IsDisposed || view.CoreWebView2 == null)
            return;
        Uri at;
        if (!Uri.TryCreate(view.CoreWebView2.Source, UriKind.Absolute, out at))
            return;
        var host = at.Host.ToLowerInvariant();
        if (host != "rumble.com" && host != "www.rumble.com")
            return;
        if (!at.AbsolutePath.StartsWith("/account", StringComparison.OrdinalIgnoreCase))
            return;
        finishing = true;
        try
        {
            var cookies = await view.CoreWebView2.CookieManager.GetCookiesAsync("https://rumble.com");
            var pairs = cookies.Where(c => !string.IsNullOrEmpty(c.Name)).Select(c => c.Name + "=" + c.Value).Distinct().ToList();
            var session = cookies.FirstOrDefault(c => c.Name == "u_s");
            if (pairs.Count == 0)
            {
                finishing = false;
                return;
            }
            RumbleStream.KeepCookies(string.Join("; ", pairs.ToArray()), session != null ? session.Value : "");
            Done = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception x)
        {
            Problem = x.Message;
            finishing = false;
        }
    }

    // true = signed in, false = closed, null = WebView2 can't run here (use the password form instead)
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool? Run(IWin32Window owner)
    {
        using (var f = new RumbleWebSignIn())
        {
            f.ShowDialog(owner);
            if (f.Done)
                return true;
            if (f.NoRuntime)
            {
                if (
                    MessageBox.Show(
                        owner,
                        "Rumble's sign-in page needs Microsoft Edge WebView2, which isn't installed on this PC. Open Microsoft's download page?\n\nYou can also sign in with your username and password instead.",
                        "Connect Rumble",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information
                    ) == DialogResult.Yes
                )
                    Program.Try(() => Program.Open(RuntimePage));
                return null;
            }
            if (f.Problem != null)
            {
                MessageBox.Show(
                    owner,
                    "Rumble's sign-in page couldn't open: " + f.Problem + "\n\nYou can sign in with your username and password instead.",
                    "Connect Rumble"
                );
                return null;
            }
            return false;
        }
    }
}

// ---------- Spotify ----------
// The Spotify player in the main window uses Spotify's own embedded player.
// Without a Spotify sign-in (or without Premium) Spotify plays its 30-second preview; signed in with Premium, the full song.
static class SpotifyLinks
{
    // A Spotify link to a song, playlist or album (open.spotify.com/..., with or without a language part or ?si=), or a spotify: link
    //   -> spotify:track:ID / spotify:playlist:ID / spotify:album:ID
    public static string TrackUri(string text)
    {
        var m = System.Text.RegularExpressions.Regex.Match(
            (text ?? "").Trim(),
            @"(?:open\.spotify\.com/(?:intl-[a-z-]+/)?|spotify:)(track|playlist|album)[/:]([A-Za-z0-9]{22})"
        );
        return m.Success ? "spotify:" + m.Groups[1].Value + ":" + m.Groups[2].Value : null;
    }

    public static string Url(string uri)
    {
        var p = uri.Split(':');
        return "https://open.spotify.com/" + p[1] + "/" + p[2];
    }

    public static string Kind(string uri)
    {
        var p = (uri ?? "").Split(':');
        return p.Length == 3 ? (p[1] == "track" ? "song" : p[1]) : "song";
    }

    // The song's (or playlist's) name, from Spotify's public page info
    public static string Title(string uri)
    {
        try
        {
            var json = Web.Get("https://open.spotify.com/oembed?url=" + Uri.EscapeDataString(Url(uri)));
            var t = Json.Text(json, "title");
            return t != "" ? t : null;
        }
        catch
        {
            return null;
        }
    }
}

static class SpotifyHost
{
    // One setup per thread, shared by every Spotify window on it: players opening at the same moment wait for the same one
    // (two being made at once, for the same folder, fails with "the group or resource is not in the correct state")
    [ThreadStatic]
    static System.Threading.Tasks.Task<CoreWebView2Environment> env;

    internal static System.Threading.Tasks.Task<CoreWebView2Environment> Env()
    {
        WebView2Files.PrepareLoader();
        if (env == null || env.IsFaulted || env.IsCanceled) // its own folder, and allowed to play sound without a click (only Netbeast's own page asks it to)
            env = CoreWebView2Environment.CreateAsync(
                null,
                System.IO.Path.Combine(Program.DataDir, "webview2-spotify"),
                new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required")
                {
                    AllowSingleSignOnUsingOSPrimaryAccount = true, // on Microsoft's sign-in page only: the account you use Windows with (for the Xbox store)
                }
            );
        return env;
    }

    internal static void ForgetEnv()
    {
        env = null;
    }

    // The browser behind every page stopped: the next page starts a new one
    internal static void Stopped()
    {
        Log("the shared browser stopped");
        ForgetEnv();
    }

    // What went wrong, if the player couldn't open: %AppData%\Netbeast Gaming Launcher\spotify.log (replaced each time Netbeast starts)
    static bool logStarted;
    static readonly object logLock = new object();

    internal static void Log(string what)
    {
        lock (logLock)
            Program.Try(() =>
            {
                var f = System.IO.Path.Combine(Program.DataDir, "spotify.log");
                var line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + what + Environment.NewLine;
                if (!logStarted)
                {
                    logStarted = true;
                    System.IO.File.WriteAllText(f, line);
                }
                else
                    System.IO.File.AppendAllText(f, line);
            });
    }
}

// When the Spotify player is asked for again after Spotify's server didn't give it
static class SpotifyRetry
{
    // the player's own page (not a song, picture or script inside it) came back with a server error, or "too many requests"
    internal static bool Failed(int code, string url)
    {
        Uri u;
        if (code < 500 && code != 429 && code != 408)
            return false;
        return url != null
            && Uri.TryCreate(url, UriKind.Absolute, out u)
            && u.Host == "open.spotify.com"
            && u.AbsolutePath.StartsWith("/embed/")
            && u.AbsolutePath.Split('/').Length == 4;
    }

    // seconds before try number n (0 = the first)
    internal static int Wait(int n)
    {
        return n <= 0 ? 5
            : n == 1 ? 15
            : n == 2 ? 30
            : 60;
    }
}

// Asks the pages to hand memory back while nobody is using them: when a page is hidden, and when you've been in a game or another program
// for a minute. Pages keep running (messages, calls and music carry on). One that's in view and making sound, such as a call or a stream
// you're watching, is left alone. All on the window thread.
static class WebMemory
{
    internal class Page
    {
        public Func<CoreWebView2> Web;
        public Func<bool> Shown;
        public bool Low,
            Music;
        public DateTime Since,
            Opened,
            Heard;
        public bool Settled;
    }

    static readonly List<Page> pages = new List<Page>();
    static Timer timer;
    static DateTime used = DateTime.UtcNow;

    // music: left alone while something plays and for 5 minutes after, hidden or not, so a song never has to wait for its memory
    public static void Add(Func<CoreWebView2> web, Func<bool> shown, bool music = false)
    {
        pages.Add(
            new Page
            {
                Web = web,
                Shown = shown,
                Music = music,
                Opened = DateTime.UtcNow,
                Heard = music ? DateTime.UtcNow : DateTime.MinValue,
            }
        );
        if (timer == null)
        {
            timer = new Timer { Interval = 1000 };
            timer.Tick += delegate
            {
                Look();
            };
            timer.Start();
        }
        Look();
    }

    // Less memory for this page now? away: how long you haven't been in Netbeast
    // quiet: how long the page has been silent (a call has pauses, and there's a gap between songs)
    internal static bool WantLow(bool shown, bool music, TimeSpan quiet, TimeSpan away)
    {
        if (music && quiet.TotalMinutes < 5)
            return false;
        return !shown || (quiet.TotalMinutes >= 2 && away.TotalSeconds >= 60);
    }

    public static void Look()
    {
        var now = DateTime.UtcNow;
        if (Form.ActiveForm != null)
            used = now;
        foreach (var p in pages.ToArray())
        {
            CoreWebView2 web = null;
            Program.Try(() => web = p.Web());
            if (web == null)
            {
                pages.Remove(p);
                continue;
            }
            Program.Try(() =>
            {
                if (web.IsDocumentPlayingAudio)
                    p.Heard = now;
                bool low = WantLow(p.Shown(), p.Music, now - p.Heard, now - used);
                // a page leaves a lot behind while it loads: that's cleared out once, a minute after it opened. And it fills up again over time: once every 5 minutes
                bool again = low && p.Low && (now - p.Since).TotalMinutes >= 5,
                    settle = !low && !p.Settled && (now - p.Heard).TotalMinutes >= 5 && (now - p.Opened).TotalSeconds >= 60;
                if (settle || low)
                    p.Settled = true;
                if (again)
                    web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
                if (again || settle || low != p.Low)
                {
                    p.Since = now;
                    p.Low = low || settle;
                    web.MemoryUsageTargetLevel = p.Low ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
                } // (after settling, the next look puts it back)
            });
        }
    }
}

// Discord, Steam chat and Spotify share one browser (its processes are most of what a page costs in memory). Each has a profile of
// its own in it, with its own sign-in and cookies, so none of them can see another's. Spotify's is the browser's standard one.
static class WebPages
{
    // A link to somewhere else, clicked on a page inside Netbeast: it opens in your own browser
    public static void Outside(string url)
    {
        Uri u;
        if (Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http"))
            Program.Try(() => Program.Open(u.AbsoluteUri));
    }

    // Before 1.2 Discord and Steam chat each had a browser and folder of their own
    static string Old(string who)
    {
        return System.IO.Path.Combine(Program.DataDir, "webview2-" + who.ToLowerInvariant());
    }

    static string Mark(string who)
    {
        return System.IO.Path.Combine(Program.DataDir, who.ToLowerInvariant() + "-used.txt");
    }

    public static bool Used(string who)
    {
        return !Program.Linux && (File.Exists(Mark(who)) || Directory.Exists(Old(who)));
    }

    internal static async System.Threading.Tasks.Task Ready(WebView2 view, string who)
    {
        var env = await SpotifyHost.Env();
        if (view.IsDisposed)
            return;
        var o = env.CreateCoreWebView2ControllerOptions();
        o.ProfileName = who;
        await view.EnsureCoreWebView2Async(env, o);
        Program.Try(() =>
        {
            if (!File.Exists(Mark(who)))
                File.WriteAllText(Mark(who), "Opened in Netbeast on this PC\r\n");
        });
        var old = Old(who);
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                Program.Try(() =>
                {
                    if (Directory.Exists(old))
                        Directory.Delete(old, true);
                });
            }
        );
    }

    // Signs out: wipes everything that page's profile has kept. The other pages stay as they are. Close the page first
    internal static async void Forget(string who, IWin32Window owner, Action<bool> done)
    {
        bool ok = false;
        try
        {
            await System.Threading.Tasks.Task.Delay(700); // its page lets go a moment after it closes
            var env = await SpotifyHost.Env();
            var o = env.CreateCoreWebView2ControllerOptions();
            o.ProfileName = who;
            var c = await env.CreateCoreWebView2ControllerAsync(owner.Handle, o); // a page nobody sees, to reach the profile with
            try
            {
                c.IsVisible = false;
                await c.CoreWebView2.Profile.ClearBrowsingDataAsync();
                ok = true;
            }
            finally
            {
                c.Close();
            }
            if (Directory.Exists(Old(who)))
                Directory.Delete(Old(who), true);
            if (File.Exists(Mark(who)))
                File.Delete(Mark(who));
        }
        catch (Exception x)
        {
            ok = false;
            SpotifyHost.Log("signing out of " + who + ": " + x.GetType().Name + " " + x.HResult.ToString("X8") + ": " + x.Message);
        }
        done(ok);
    }
}

// Spotify's own embedded player in a Netbeast window (the big panel and the mini player share one song, playlist or album).
// Signed in to Spotify (with Premium), whole songs play; otherwise Spotify plays 30-second previews.
// There's one player: it sits in the big panel while that's open and in the left menu otherwise, and goes on playing as it moves
// (Spotify's page changes between its small and big layout by itself).
class SpotifyView : Panel
{
    static readonly List<SpotifyView> all = new List<SpotifyView>();

    // The web page lives in its own small solid window that sits exactly over this spot and follows it. Netbeast's main
    // window can be see-through, and a web page inside a see-through window shows but doesn't take clicks.
    readonly PlayerWindow host = new PlayerWindow();
    WebView2 view = NewView();

    static WebView2 NewView()
    {
        return new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(18, 18, 18) };
    }

    readonly Label note = new Label
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Color.Gainsboro,
        Visible = false,
        Font = Theme.Font(8.5f),
    };
    public event Action<string> TitleChanged;
    bool starting;

    // the narrowest width Spotify's player is laid out for: narrower and the page is shrunk to fit, so its buttons stay on screen
    public int MinPageWidth;
    static SpotifyView one;
    static string lastTitle;

    // Puts the player in a place (a panel on the main window), making it the first time
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void MoveTo(Control place, int minPageWidth, Action<string> title)
    {
        if (one == null || one.IsDisposed)
            one = new SpotifyView { Dock = DockStyle.Fill };
        var v = one;
        if (title != null)
        {
            v.TitleChanged -= title;
            v.TitleChanged += title;
            if (lastTitle != null)
                title(lastTitle);
        }
        v.MinPageWidth = minPageWidth;
        if (v.Parent != place)
        {
            place.Controls.Add(v);
            v.Visible = true;
        }
        v.FitZoom();
        v.Follow();
        v.CheckFit();
    }

    // Spotify's small player gets wider with a song's time and progress on it. Whatever it shows, its play button has to stay in sight
    void CheckFit()
    {
        if (MinPageWidth <= 0 || view.CoreWebView2 == null)
            return;
        var wait = new Timer { Interval = 1500 };
        wait.Tick += async delegate
        {
            wait.Stop();
            wait.Dispose();
            try
            {
                if (IsDisposed || MinPageWidth <= 0 || view.CoreWebView2 == null)
                    return;
                var said = await view.CoreWebView2.ExecuteScriptAsync(
                    "(function(){var b=document.querySelector('[data-testid=\"play-pause-button\"]');return b?Math.ceil(b.getBoundingClientRect().right-window.innerWidth):-999})()"
                );
                int over;
                if (!int.TryParse(said, out over) || over <= -4 || MinPageWidth <= 0 || MinPageWidth >= 420)
                    return;
                MinPageWidth = Math.Min(420, MinPageWidth + over + 8);
                FitZoom();
                CheckFit();
            }
            catch { }
        };
        wait.Start();
    }

    void FitZoom()
    {
        if (view.CoreWebView2 == null || Width <= 0)
            return;
        double z = MinPageWidth <= 0 ? 1.0 : Math.Min(1.0, Width / (double)MinPageWidth);
        Program.Try(() =>
        {
            if (Math.Abs(view.ZoomFactor - z) > 0.01)
                view.ZoomFactor = z;
        });
    }

    Form owner;
    readonly Timer follow = new Timer { Interval = 400 };

    class PlayerWindow : Form, IWebWindow
    {
        public PlayerWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(18, 18, 18);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x80;
                return p;
            }
        } // a tool window: no taskbar button, not in Alt+Tab
    }

    public SpotifyView()
    {
        BackColor = Color.FromArgb(18, 18, 18);
        host.Controls.Add(view);
        Controls.Add(note);
        all.Add(this);
        Disposed += delegate
        {
            all.Remove(this);
            follow.Dispose();
            Program.Try(host.Dispose);
        };
        // keep the player window over this spot: when Netbeast moves, resizes, hides or is minimized
        EventHandler place = delegate
        {
            Follow();
        };
        SizeChanged += place;
        LocationChanged += place;
        VisibleChanged += place;
        SizeChanged += delegate
        {
            FitZoom();
        };
        follow.Tick += place;
        Action hook = () =>
        {
            var f = FindForm();
            if (f == null || f == owner || f == host)
                return;
            owner = f;
            f.Move += place;
            f.Resize += place;
            f.VisibleChanged += place;
            f.Shown += place;
            follow.Start();
            Follow();
        };
        ParentChanged += delegate
        {
            hook();
        };
        HandleCreated += delegate
        {
            hook();
        };
        HandleCreated += async delegate
        {
            if (starting)
                return; // once only: setting up the same player twice fails
            starting = true;
            try
            {
                // "not in the correct state" (0x8007139F): the intro player still holds the shared Spotify data folder.
                // Retry for several seconds, recreating the view each time, until the intro releases it.
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        await view.EnsureCoreWebView2Async(await SpotifyHost.Env());
                        break;
                    }
                    catch (System.Runtime.InteropServices.COMException x)
                    {
                        if (x.HResult != unchecked((int)0x8007139F) || attempt >= 6)
                            throw;
                    }
                    SpotifyHost.ForgetEnv();
                    await System.Threading.Tasks.Task.Delay(1200); // (not inside the catch: Windows' own C# compiler can't do that)
                    host.Controls.Remove(view);
                    Program.Try(view.Dispose);
                    view = NewView();
                    host.Controls.Add(view);
                    view.CreateControl();
                }
                view.CoreWebView2.Settings.AreDevToolsEnabled = false;
                view.CoreWebView2.Settings.IsZoomControlEnabled = false;
                MemoryUse.PageOpened("Spotify player", view.CoreWebView2.BrowserProcessId);
                host.VisibleChanged += delegate
                {
                    WebMemory.Look();
                };
                WebMemory.Add(() => IsDisposed || host.IsDisposed ? null : view.CoreWebView2, () => host.Visible, true);
                view.CoreWebView2.ProcessFailed += (o, e) =>
                {
                    if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    SpotifyHost.Stopped();
                                    Show("The Spotify player stopped. Restart Netbeast to bring it back.");
                                }
                            )
                        );
                };
                FitZoom();
                // for finding out why a song doesn't play: answers from Spotify that went wrong (where and the number only)
                int wrong = 0;
                view.CoreWebView2.WebResourceResponseReceived += (o, e) =>
                    Program.Try(() =>
                    {
                        int code = e.Response.StatusCode;
                        Uri u;
                        if (SpotifyRetry.Failed(code, e.Request.Uri))
                            noAnswer = true; // Spotify's server didn't give the player itself: tried again below
                        if (code < 400 || wrong++ > 300 || !Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out u))
                            return;
                        SpotifyHost.Log(
                            "answer "
                                + code
                                + " from "
                                + u.Host
                                + string.Join("/", u.AbsolutePath.Split('/').Take(4).Select(x => x.Length > 24 ? "..." : x).ToArray())
                        );
                    });
                // links in the player (an artist, "Open in Spotify") open in the browser instead of inside Netbeast
                view.CoreWebView2.NewWindowRequested += (o, e) =>
                {
                    e.Handled = true;
                    OpenOutside(e.Uri);
                };
                view.CoreWebView2.NavigationStarting += (o, e) =>
                {
                    Uri at;
                    if (
                        Uri.TryCreate(e.Uri, UriKind.Absolute, out at)
                        && !(at.Host == "open.spotify.com" && at.AbsolutePath.StartsWith("/embed/"))
                    )
                    {
                        e.Cancel = true;
                        OpenOutside(e.Uri);
                    }
                };
                view.CoreWebView2.FaviconChanged += async delegate
                {
                    await KeepIcon(view.CoreWebView2);
                };
                view.CoreWebView2.NavigationCompleted += (o, e) =>
                {
                    FitZoom();
                    CheckFit();
                    CheckSignIn();
                    if (noAnswer || (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled))
                        Again();
                    else
                        Answered();
                };
                view.CoreWebView2.IsDocumentPlayingAudioChanged += delegate
                {
                    UiWatch.Doing(view.CoreWebView2.IsDocumentPlayingAudio ? "Spotify started playing" : "Spotify stopped playing");
                    CheckFit();
                };
                Load();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                Show("Needs Microsoft Edge WebView2, which isn't installed on this PC.");
            }
            catch (Exception x)
            {
                SpotifyHost.Log(
                    "Spotify player in the main window couldn't open: "
                        + x.GetType().Name
                        + " "
                        + x.HResult.ToString("X8")
                        + ": "
                        + x.Message
                );
                Show("The Spotify player couldn't open: " + x.Message);
            }
        };
    }

    // Spotify's own icon, as its website gives it to this player: kept for the intro when the Spotify app isn't installed
    static async System.Threading.Tasks.Task KeepIcon(CoreWebView2 core)
    {
        try
        {
            Uri at;
            if (!Uri.TryCreate(core.Source, UriKind.Absolute, out at) || at.Host != "open.spotify.com")
                return;
            var file = StoreIcons.SpotifyIconFile;
            if (File.Exists(file) && (DateTime.Now - File.GetLastWriteTime(file)).TotalDays < 7)
                return;
            using (var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png))
            {
                if (stream == null)
                    return;
                using (var img = Image.FromStream(stream))
                {
                    if (img.Width < 16)
                        return;
                    img.Save(file + ".new", System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            if (File.Exists(file))
                File.Delete(file);
            File.Move(file + ".new", file);
        }
        catch { }
    }

    public static string Current()
    {
        return SpotifyLinks.TrackUri(Settings.PlayerSpotify) ?? Settings.DefaultPlayerSpotify;
    }

    static void OpenOutside(string url)
    {
        Uri at;
        if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out at) || at.Scheme != "https")
            return;
        Program.Try(() => Program.Open(url));
    }

    void Show(string what)
    {
        note.Text = what;
        note.Visible = true;
        Program.Try(host.Hide);
        follow.Stop();
    }

    bool Showing()
    {
        if (owner == null || !owner.Visible || owner.WindowState == FormWindowState.Minimized || note.Visible || IsDisposed)
            return false;
        for (Control c = this; c != null; c = c.Parent)
            if (!c.Visible)
                return false;
        return Width > 10 && Height > 10;
    }

    void Follow()
    {
        if (host.IsDisposed)
            return;
        if (!Showing())
        {
            if (host.Visible)
                host.Hide();
            return;
        }
        var r = RectangleToScreen(ClientRectangle);
        if (host.Bounds != r)
            host.Bounds = r;
        if (!host.Visible)
        {
            host.Show(owner);
            host.Bounds = r;
        }
    }

    // Voice/media control of the embedded Spotify player: "next", "prev", "pause", "play".
    public static void Media(string action)
    {
        var list = all.ToArray();
        if (list.Length == 0)
            return;
        var playing = list.FirstOrDefault(v => v.view.CoreWebView2 != null && v.view.CoreWebView2.IsDocumentPlayingAudio);
        var target = playing ?? list[list.Length - 1];
        target.DoMedia(action);
    }

    void DoMedia(string action)
    {
        var core = view.CoreWebView2;
        if (core == null)
            return;
        string js;
        if (action == "next")
        {
            // the embed's Next button (enabled only while a track is playing)
            js = "(function(){var b=document.querySelector('[data-testid=\"skip-forward\"]');if(b&&!b.disabled)b.click();})()";
        }
        else if (action == "prev")
        {
            // Previous has no test-id; it's the button right before skip-forward in the same control group
            js =
                "(function(){var n=document.querySelector('[data-testid=\"skip-forward\"]');if(!n||!n.parentElement)return;var bs=n.parentElement.querySelectorAll('button');for(var i=0;i<bs.length;i++){if(bs[i]===n){if(i>0&&!bs[i-1].disabled)bs[i-1].click();return;}}})()";
        }
        else
        {
            bool isPlaying = core.IsDocumentPlayingAudio;
            if (action == "pause" && !isPlaying)
                return; // already paused
            if (action == "play" && isPlaying)
                return; // already playing
            js = "(function(){var b=document.querySelector('[data-testid=\"play-pause-button\"]');if(b)b.click();})()";
        }
        Program.Try(() =>
        {
            var _ = core.ExecuteScriptAsync(js);
        });
    }

    // Spotify's server sometimes doesn't answer (its page then shows only "upstream request timeout"): the player is asked for again by
    // itself, after 5, 15 and 30 seconds and then once a minute, with a plain note in its place meanwhile
    bool noAnswer,
        waiting;
    int tries;
    Timer retry;

    void Again()
    {
        if (IsDisposed || view.CoreWebView2 == null)
            return;
        int wait = SpotifyRetry.Wait(tries++);
        SpotifyHost.Log("Spotify didn't answer: trying again in " + wait + " s");
        waiting = true;
        note.Text = Lang.T("Spotify didn't answer. Trying again by itself\u2026");
        note.Visible = true;
        Program.Try(host.Hide);
        if (retry == null)
        {
            retry = new Timer();
            retry.Tick += delegate
            {
                retry.Stop();
                if (waiting && !IsDisposed)
                    Load();
            };
            Disposed += delegate
            {
                retry.Dispose();
            };
        }
        retry.Stop();
        retry.Interval = wait * 1000;
        retry.Start();
    }

    void Answered()
    {
        tries = 0;
        if (!waiting)
            return;
        waiting = false;
        if (retry != null)
            retry.Stop();
        SpotifyHost.Log("Spotify answered");
        note.Visible = false;
        Follow();
    }

    public void Load()
    {
        if (view.CoreWebView2 == null)
            return;
        noAnswer = false;
        var uri = Current();
        var p = uri.Split(':');
        view.CoreWebView2.Navigate("https://open.spotify.com/embed/" + p[1] + "/" + p[2] + "?theme=0");
        Named("Spotify " + SpotifyLinks.Kind(uri));
        new System.Threading.Thread(() =>
        {
            var t = SpotifyLinks.Title(uri);
            if (t != null)
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (Current() == uri)
                                        Named(t);
                                }
                            )
                        )
                );
        })
        {
            IsBackground = true,
        }.Start();
    }

    // Without a sign-in Spotify plays 30 seconds of each song and goes on to the next. Told from Spotify's own sign-in cookie being there (never its contents)
    static bool? signedIn;
    public static event Action SignInKnown;
    public static bool? SignedIn
    {
        get { return signedIn; }
    }

    async void CheckSignIn()
    {
        try
        {
            var all = await view.CoreWebView2.CookieManager.GetCookiesAsync("https://open.spotify.com");
            bool now = all.Any(c => c.Name == "sp_dc");
            if (signedIn != now)
            {
                signedIn = now;
                SpotifyHost.Log(now ? "signed in" : "not signed in: 30-second previews");
            }
            if (SignInKnown != null)
                SignInKnown();
        }
        catch { }
    }

    void Named(string title)
    {
        lastTitle = title;
        if (TitleChanged != null)
            TitleChanged(title);
    }

    public static void LoadAll()
    {
        foreach (var v in all.ToArray())
            v.Load();
    }

    // "Change…": a Spotify link pasted in; both players switch to it
    public static void Change(IWin32Window owner)
    {
        var pasted = SettingsWindow.PromptFor(
            owner,
            "Spotify player",
            "In Spotify, right-click a song, playlist or album \u2192 Share \u2192 Copy link, then paste it here.\n\nWithout a Spotify Premium sign-in, Spotify plays 30-second previews.",
            SpotifyLinks.Url(Current())
        );
        if (pasted == null)
            return;
        var uri = SpotifyLinks.TrackUri(pasted);
        if (uri == null)
        {
            MessageBox.Show(
                owner,
                "That doesn't look like a Spotify link. It should start with https://open.spotify.com/track/, /playlist/ or /album/",
                "Spotify player"
            );
            return;
        }
        Settings.PlayerSpotify = uri;
        Settings.Save();
        LoadAll();
    }

    // Forgets Spotify's sign-in here (its cookies only). The music choice stays; Discord and Steam chat aren't touched
    public static async void SignOut()
    {
        try
        {
            var v = all.FirstOrDefault(x => x.view != null && !x.view.IsDisposed && x.view.CoreWebView2 != null);
            if (v == null)
                return;
            var jar = v.view.CoreWebView2.CookieManager;
            foreach (var at in new[] { "https://open.spotify.com", "https://accounts.spotify.com", "https://www.spotify.com" })
            foreach (var c in await jar.GetCookiesAsync(at))
                jar.DeleteCookie(c);
            SpotifyHost.Log("signed out by you");
            LoadAll();
            v.CheckSignIn();
        }
        catch (Exception x)
        {
            SpotifyHost.Log("signing out: " + x.GetType().Name + ": " + x.Message);
        }
    }

    public static void SignIn(IWin32Window owner)
    {
        Program.Try(() => SpotifySignIn.Run(owner));
        LoadAll();
    }

    internal static LinkLabel Link(string text)
    {
        return new LinkLabel
        {
            Text = text,
            AutoSize = true,
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
            Margin = new Padding(8, 0, 0, 0),
            Font = Theme.Font(9),
        };
    }
}

// The big player: a panel on the right of the games
class SpotifyPlayerPanel : Panel
{
    readonly Panel body;
    readonly Label title;

    // the player comes over here
    public void Take()
    {
        SpotifyView.MoveTo(body, 0, Named);
    }

    void Named(string t)
    {
        title.Text = "\u266B  " + t;
    }

    public static void Take(Control panel)
    {
        ((SpotifyPlayerPanel)panel).Take();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Control Make(Action hide)
    {
        return new SpotifyPlayerPanel(hide);
    }

    SpotifyPlayerPanel(Action hide)
    {
        Dock = DockStyle.Right;
        Width = 360;
        BackColor = Theme.Panel;
        Padding = new Padding(10, 10, 14, 10);
        var head = new Panel { Dock = DockStyle.Top, Height = 34 };
        title = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.White,
            UseMnemonic = false,
            Font = Theme.Font(10.5f, FontStyle.Bold),
            Text = "\u266B  Spotify",
        };
        var links = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 196,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 0),
        };
        var close = SpotifyView.Link("Hide");
        var change = SpotifyView.Link("Change\u2026");
        var signIn = SpotifyView.Link("Sign in");
        links.Controls.Add(close);
        links.Controls.Add(change);
        links.Controls.Add(signIn);
        var tip = new HoverTips();
        Action sign = () =>
        { // gold while only previews play
            if (IsDisposed)
                return;
            bool out_ = SpotifyView.SignedIn == false;
            signIn.LinkColor = out_ ? Theme.Gold : Theme.Cyan;
            signIn.Text = SpotifyView.SignedIn == true ? "Sign out" : "Sign in";
            tip.SetToolTip(
                signIn,
                out_ ? "You're not signed in, so Spotify plays 30 seconds of each song.\nSign in with Spotify Premium for full songs."
                    : SpotifyView.SignedIn == true ? "You're signed in to Spotify. Sign out of it in Netbeast"
                    : "Sign in with Spotify Premium for full songs"
            );
        };
        SpotifyView.SignInKnown += sign;
        Disposed += delegate
        {
            SpotifyView.SignInKnown -= sign;
        };
        sign();
        head.Controls.Add(title);
        head.Controls.Add(links);
        body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
        Controls.Add(body);
        Controls.Add(head);
        tip.SetToolTip(close, "Hide the player (the music keeps playing)");
        close.LinkClicked += delegate
        {
            hide();
        };
        change.LinkClicked += delegate
        {
            SpotifyView.Change(FindForm());
        };
        signIn.LinkClicked += delegate
        {
            if (SpotifyView.SignedIn != true)
            {
                SpotifyView.SignIn(FindForm());
                return;
            }
            if (
                MessageBox.Show(
                    FindForm(),
                    "Sign out of Spotify in Netbeast?\n\nSongs play for 30 seconds until you sign in again.",
                    "Spotify",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Question
                ) == DialogResult.OK
            )
                SpotifyView.SignOut();
        };
    }
}

// The mini player: Spotify's small player, in the left menu above the weather
class SpotifyMiniPlayer : Panel
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Control Make()
    {
        return new SpotifyMiniPlayer();
    }

    // just the player: the big one has the links to change the music, and Settings turns this one off
    SpotifyMiniPlayer()
    {
        Dock = DockStyle.Bottom;
        Height = 88;
        Padding = new Padding(0, 8, 8, 0);
        BackColor = Theme.Panel;
    }

    public static void Take(Control mini)
    {
        SpotifyView.MoveTo(mini, 340, null);
    } // wide enough for the play button beside a song's progress
}

// "Sign in to Spotify": Spotify's own sign-in page, so a Premium account can play the whole song
class SpotifySignIn : Form, IWebWindow
{
    readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };

    SpotifySignIn()
    {
        Text = "Sign in to Spotify";
        ClientSize = new Size(520, 760);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        Native.BlackTitleBar(this);
        Controls.Add(view);
        Shown += async delegate
        {
            try
            {
                await view.EnsureCoreWebView2Async(await SpotifyHost.Env());
                view.CoreWebView2.NavigationCompleted += delegate
                {
                    Uri at;
                    if (Uri.TryCreate(view.CoreWebView2.Source, UriKind.Absolute, out at) && at.Host == "open.spotify.com")
                        Close(); // signed in: back on Spotify
                };
                view.CoreWebView2.Navigate(
                    "https://accounts.spotify.com/login?continue=" + Uri.EscapeDataString("https://open.spotify.com/")
                );
            }
            catch (WebView2RuntimeNotFoundException)
            {
                MessageBox.Show(this, "This needs Microsoft Edge WebView2, which isn't installed on this PC.", Text);
                Close();
            }
            catch (Exception x)
            {
                MessageBox.Show(this, "Spotify's sign-in page couldn't open: " + x.Message, Text);
                Close();
            }
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run(IWin32Window owner)
    {
        using (var f = new SpotifySignIn())
            f.ShowDialog(owner);
    }
}
