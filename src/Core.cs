// Netbeast - core: startup, settings, theme, web helper, native calls
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Netbeast Gaming Launcher")]
[assembly: AssemblyProduct("Netbeast Gaming Launcher")]
[assembly: AssemblyVersion(Program.Version + ".0")] // right for 1.5 and for 1.5.1
[assembly: AssemblyFileVersion(Program.Version + ".0")]

static class Program
{
    public const string Version = "1.5.4";
    public static bool FirstRun; // Netbeast has never run on this PC before
    public const string AppName = "Netbeast Gaming Launcher"; // display name; the data folder, exe name etc. keep the short identity where needed
    public const string Website = "https://netbeastgaminglauncher.netlify.app";
    public const string RateLink = "ms-windows-store://review/?ProductId=9PP4M1G0BFPQ"; // the Store's own "rate and review" page for Netbeast
    public static readonly bool Linux =
        Environment.OSVersion.Platform == PlatformID.Unix || Environment.OSVersion.Platform == PlatformID.MacOSX;
    // The Microsoft Store edition ("bash build.sh store"): the Store brings its updates, and it has no parts that need administrator rights
#if STORE
    public static bool Store = true;
#else
    public static bool Store = false;
#endif
    public static readonly bool OnMono = Type.GetType("Mono.Runtime") != null;

    // Hands work from background threads back to the window thread
    public static SynchronizationContext Ui;
    public static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Netbeast Gaming Launcher"
    );

    // One-time move of the old "Netbeast" data folder to the new name, so settings, sign-ins and save backups carry over
    static void MigrateData(bool fresh)
    {
        try
        {
            var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netbeast");
            if (Directory.Exists(old) && fresh)
                CopyTree(old, DataDir);
        }
        catch { }
    }

    static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from))
            Try(() => File.Copy(f, Path.Combine(to, Path.GetFileName(f)), false));
        foreach (var d in Directory.GetDirectories(from))
            CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
    }

    [STAThread]
    static void Main(string[] args)
    {
        int handedOn;
        if (Outside.GoBetween(args, out handedOn))
        {
            Environment.Exit(handedOn);
            return;
        }
        LinuxApp.Begin();
        WebView2Files.Register(); // Rumble's sign-in page uses Microsoft's WebView2, unpacked from inside Netbeast when needed
        // the optional administrator helper (CPU temperature and FPS), and turning it on or off
        if (args.Contains("/sensor"))
        {
            Sensor.RunHelper(args);
            return;
        }
        if (args.Contains("/setupsensor"))
        {
            Environment.Exit(Sensor.Setup());
            return;
        }
        if (args.Length == 2 && args[0] == "/perf-group")
        {
            Environment.Exit(Sensor.JoinPerfGroup(args[1]));
            return;
        }
        if (args.Contains("/remove-sensor"))
        {
            Environment.Exit(Sensor.Remove());
            return;
        }
        if (SensorAddOn.IsThis)
        {
            SensorAddOn.Show(); // this program under the add-on's name: only its small window
            return;
        }

        // started by the updater: wait for the old copy to close first
        int oldPid = 0;
        bool updated = args.Contains("/updated");
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "/updated" || args[i] == "/restart")
                int.TryParse(args[i + 1], out oldPid);
        if (oldPid > 0)
            Try(() => System.Diagnostics.Process.GetProcessById(oldPid).WaitForExit(15000));

        bool first;
        var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "NetbeastGamingLauncherWake", out first);
        if (!first)
        { // already running: bring that window forward, and pass on what was asked for
            var ask = args.FirstOrDefault(a => a == "/settings" || a == "/upcoming" || a == "/tools" || a == "/rescan");
            if (ask != null)
                Try(() =>
                {
                    Directory.CreateDirectory(DataDir);
                    File.WriteAllText(Path.Combine(DataDir, "command.txt"), ask);
                });
            wake.Set();
            return;
        }

        // Store edition: Netbeast's own two folders are made for real, so the edition from GitHub, the games and the programs
        // Netbeast starts all see the same files (a new folder under AppData would otherwise be kept in the app's private storage)
        bool fresh = !Directory.Exists(DataDir);
        FirstRun = fresh;
        Outside.Real(
            DataDir,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Netbeast"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netbeast") // the helper is told there when to count frames
        );
        Sensor.LookForAddOn();
        MigrateData(fresh); // carry over the old "Netbeast" data folder on first run after the rename
        try
        {
            Directory.CreateDirectory(DataDir);
        }
        catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Ui = new WindowsFormsSynchronizationContext();
        Application.ThreadException += (o, e) => CrashReport.Handle(e.Exception, "UI thread");
        AppDomain.CurrentDomain.UnhandledException += (o, e) => CrashReport.Handle(e.ExceptionObject as Exception, "background thread");

        bool tray = args.Any(a => a.Equals("/tray", StringComparison.OrdinalIgnoreCase));
        Secret.Tidy(); // Linux: sign-ins are encrypted, and Netbeast's folder is yours alone
        CloudSave.Start(); // bring in changes from the person's other PCs before anything reads the files
        Settings.Load();
        Lang.Begin();
        // get GOG's real icon cached early (before the intro's "Powered by" row is built), when GOG is in use and Galaxy isn't installed
        if (!Linux)
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Try(() => StoreIcons.EnsureGogBrandIcon(GogAccount.SignedIn || Library.HasGogGames()));
                }
            );
        Themes.Apply();
        if (updated)
            Updater.CleanUp();
        // The capture card window is gone since 1.5: what it kept on this PC goes too (only its own files, in Netbeast's folder)
        if (!Linux)
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    foreach (var old in new[] { "capture", "webview2-capture1", "webview2-capture2" })
                        Try(() =>
                        {
                            var d = Path.Combine(DataDir, old);
                            if (Directory.Exists(d))
                                Directory.Delete(d, true);
                        });
                    Try(() => File.Delete(Path.Combine(DataDir, "capture-used.txt")));
                    Try(() => File.Delete(Path.Combine(DataDir, "xbox-friends.txt"))); // from trying things out, before 1.5 was finished
                }
            );
        if (!Linux && !Store)
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Try(Updater.TellWindows);
                }
            );
        if (!Store && GoBack.Starting())
        {
            Environment.Exit(0);
            return;
        }
        bool playedIntro = !tray && !Settings.Minimal && oldPid == 0;
        if (playedIntro)
            Application.Run(new Opening(() => new MainForm(tray, wake) { JustUpdated = updated }));
        else
            Application.Run(new MainForm(tray, wake) { JustUpdated = updated });
        if (!Store)
            GoBack.Started();
        CloudSave.Finish();
        // The window (and its tray icon) is gone; end the process even if a download is still waiting on the network
        Environment.Exit(0);
    }

    // The intro, then the main window: it's made ready behind the intro's last picture, which then dissolves into it, with no gap in between
    class Opening : ApplicationContext
    {
        public Opening(Func<MainForm> make)
        {
            var intro = new Intro();
            intro.Over += delegate
            {
                try
                {
                    var main = make();
                    main.Intro = intro;
                    MainForm = main;
                    main.Show();
                }
                catch (Exception x)
                {
                    intro.Finish();
                    CrashReport.Handle(x, "opening the main window");
                    ExitThread();
                }
            };
            intro.Show();
        }
    }

    // Adds a line to one of Netbeast's logs. Past 256 KB only the newer half is kept
    static readonly object logGate = new object();

    public static void Log(string file, string line)
    {
        lock (logGate)
            Try(() =>
            {
                Directory.CreateDirectory(DataDir);
                var f = Path.Combine(DataDir, file);
                var i = new FileInfo(f);
                if (i.Exists && i.Length > 262144)
                {
                    var t = File.ReadAllText(f);
                    t = t.Substring(t.Length / 2);
                    File.WriteAllText(f, t.Substring(t.IndexOf('\n') + 1));
                }
                File.AppendAllText(f, line + Environment.NewLine);
            });
    }

    public static void Try(Action a)
    {
        try
        {
            a();
        }
        catch { }
    }

    public static bool Try2(Action a)
    {
        try
        {
            a();
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Starts a fresh copy (used after changing the theme) and closes this one
    public static void Restart()
    {
        var exe = Updater.ExePath;
        var args = "/restart " + System.Diagnostics.Process.GetCurrentProcess().Id;
        if (OnMono)
            LinuxApp.Start(exe, args);
        else
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args) { UseShellExecute = false });
        Application.Exit();
    }

    // Opens a web link, folder or launch link with the system's default handler
    public static void Open(string target)
    {
        if (Linux)
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo("xdg-open", "\"" + target + "\"") { UseShellExecute = false }
            );
        else
            Outside.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
    }

    // True when Netbeast is running with administrator rights.
    public static bool IsAdmin()
    {
        if (Linux)
            return false;
        try
        {
            return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(
                System.Security.Principal.WindowsBuiltInRole.Administrator
            );
        }
        catch
        {
            return false;
        }
    }

    // Relaunch Netbeast with administrator rights (Windows shows its permission prompt), then quit this copy.
    // Needed so AntiMicroX inherits admin rights (and so Netbeast can close it again). Returns false if declined.
    public static bool RestartAsAdmin()
    {
        if (Linux)
            return false;
        try
        {
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(Updater.ExePath) { UseShellExecute = true, Verb = "runas" }
            );
            System.Windows.Forms.Application.Exit();
            return true;
        }
        catch
        {
            return false;
        } // Win32Exception 1223 = the person said no
    }

    // Runs a command-line tool and returns its output, or null
    public static string Run(string tool, string args)
    {
        try
        {
            var p = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(tool, args)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                }
            );
            var text = p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);
            return p.ExitCode == 0 ? text : null;
        }
        catch
        {
            return null;
        }
    }
}

static class Web
{
    static Web()
    {
        Program.Try(() => ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072); // TLS 1.2
        Program.Try(() =>
        {
            if (ServicePointManager.DefaultConnectionLimit < 8)
                ServicePointManager.DefaultConnectionLimit = 8;
        }); // allow downloads side by side
    }

    public static WebClient Client()
    {
        var w = new WebClient { Encoding = System.Text.Encoding.UTF8 };
        w.Headers[HttpRequestHeader.UserAgent] = "Netbeast";
        return w;
    }

    public static string Get(string url)
    {
        using (var w = Client())
            return w.DownloadString(url);
    }

    public static byte[] Bytes(string url)
    {
        using (var w = Client())
            return w.DownloadData(url);
    }
}

// Netbeast's logo (the app icon), drawn in the app's own corners
static class AppLogo
{
    static Image logo;
    static bool tried;
    public static Image Image
    {
        get
        {
            if (!tried)
            {
                tried = true;
                Program.Try(() =>
                {
                    using (var st = typeof(AppLogo).Assembly.GetManifestResourceStream("netbeast-logo.png"))
                        if (st != null)
                            using (var raw = System.Drawing.Image.FromStream(st))
                                logo = new Bitmap(raw);
                });
                if (logo == null)
                    Program.Try(() =>
                    {
                        using (var ic = Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath))
                            logo = ic.ToBitmap();
                    });
            }
            return logo;
        }
    }

    // draws the logo in a box, smoothly scaled; false when there's no logo to draw
    public static bool Draw(Graphics g, RectangleF box)
    {
        var img = Image;
        if (img == null)
            return false;
        var mode = g.InterpolationMode;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(img, box);
        g.InterpolationMode = mode;
        return true;
    }
}
