// Netbeast - "why isn't my game open yet?": while a game that was just launched isn't running, finds out whether its launcher is updating it
// (from the launcher's own files, read only) and says so in a small notice, the now-playing banner and on the game's cover.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

// What a launch is waiting for. Never changed once made, so it can be handed between threads.
class LaunchWait
{
    public enum Kind
    {
        Updating,
        Queued,
        Done,
        Slow,
        GaveUp,
        Asking,
        Quit,
        Checking,
        Checked,
    }

    public Kind What;
    public Game Game;
    public int Code,
        Damaged,
        Files; // Code: what a game that quit said, 0 when nothing
    public int Percent = -1;
    public long Got,
        Total; // Percent -1: the launcher doesn't say
    public bool Busy
    {
        get { return What == Kind.Updating || What == Kind.Queued || What == Kind.Asking || What == Kind.Checking; }
    }

    string Launcher
    {
        get { return GameUpdate.Launcher(Game); }
    }
    public bool Ubisoft
    {
        get { return (What == Kind.Slow || What == Kind.GaveUp || What == Kind.Done) && LauncherCloser.ViaUbisoft(Game); }
    } // waiting for Ubisoft Connect rather than for Steam
    string Mid
    {
        get { return Launcher.StartsWith("The ") ? "the " + Launcher.Substring(4) : Launcher; }
    } // inside a sentence

    // the word on the cover and in the banner
    public string Word
    {
        get
        {
            return What == Kind.Updating ? "UPDATING" + (Percent >= 0 ? " " + Percent + "%" : "")
                : What == Kind.Queued ? "UPDATE WAITING"
                : What == Kind.Asking ? "NEEDS YOU"
                : "STARTING";
        }
    }
    public string Head
    {
        get
        {
            switch (What)
            {
                case Kind.Updating:
                    return Launcher + " is updating this game";
                case Kind.Queued:
                    return "This game needs an update first";
                case Kind.Done:
                    return "Update finished";
                case Kind.GaveUp:
                    return "This game hasn't opened";
                case Kind.Asking:
                    return "Steam is asking you something";
                case Kind.Quit:
                    return "This game closed by itself";
                case Kind.Checking:
                    return "Checking this game's files";
                case Kind.Checked:
                    return Code != 0 ? "The file check didn't finish"
                        : Damaged > 0 ? "Done: the game was repaired"
                        : "Done: its files are fine";
                default:
                    return "Still starting";
            }
        }
    }
    public string Text
    {
        get
        {
            switch (What)
            {
                case Kind.Updating:
                    return (
                            Percent >= 0
                                ? Percent
                                    + "%"
                                    + (
                                        Total > 0
                                            ? "  \u00B7  " + (Got > 0 ? Storage.Size(Got) : "0 MB") + " of " + Storage.Size(Total)
                                            : ""
                                    )
                                    + ".  "
                                : ""
                        ) + "It should open when that's done.";
                case Kind.Queued:
                    return "Waiting for " + Mid + " to update it.";
                case Kind.Done:
                    return "Waiting for the game to open.";
                case Kind.Asking:
                    return "Answer it in Steam's window, like a license to agree to. The game opens after that.";
                case Kind.Checking:
                    return Damaged > 0
                        ? "Found "
                            + Damaged
                            + (Damaged == 1 ? " damaged file" : " damaged files")
                            + ". Steam is downloading "
                            + (Damaged == 1 ? "it" : "them")
                            + " again."
                        : "Steam is doing it in the background. Netbeast tells you when it's done.";
                case Kind.Checked:
                    return Code != 0 ? "Open Steam to see why, then try again."
                        : Damaged > 0
                            ? "Steam replaced " + Damaged + (Damaged == 1 ? " damaged file" : " damaged files") + ". Try the game again."
                        : "Steam checked them all and found nothing wrong.";
                case Kind.Quit:
                    return "Steam started it, but it quit "
                        + (Code != 0 ? "with an error" : "right away")
                        + ". Checking its files may fix it.";
                case Kind.GaveUp:
                    return Ubisoft ? "Check Ubisoft Connect: it may need you to sign in."
                        : Launcher != null ? "Check " + Mid + ": it may need you to click something."
                        : "Try opening it again.";
                default:
                    return Ubisoft ? "Ubisoft Connect has to open first. It may need you to sign in."
                        : Launcher != null ? Launcher + " may be signing in, syncing saves or checking for updates."
                        : "Some games take a while to open.";
            }
        }
    }

    public bool Same(LaunchWait o)
    {
        return o != null && o.What == What && o.Game == Game && o.Percent == Percent && o.Got == Got && o.Total == Total;
    }
}

static class GameUpdate
{
    // the launcher a person would look in for this game, or null when there isn't one
    public static string Launcher(Game g)
    {
        if (g.Target != null && g.Target.StartsWith("heroic://"))
            return "Heroic";
        switch (g.Store)
        {
            case "Steam":
            case "Battle.net":
                return g.Store;
            case "Epic":
                return "Epic Games";
            case "EA":
                return "The EA app";
            case "Ubisoft":
                return "Ubisoft Connect";
            case "Rockstar":
                return "Rockstar";
            case "Xbox":
                return "The Xbox app";
            default:
                return null;
        }
    }

    // An update under way or waiting, or null: up to date, or this launcher doesn't say
    public static LaunchWait Check(Game g)
    {
        try
        {
            if (g.Store == "Steam")
                return Steam(g);
            if (g.Store == "Epic" && !Program.Linux)
                return Epic(g);
        }
        catch { } // a file being written this very moment: asked again in 2 seconds
        return null;
    }

    // Steam: appmanifest_<id>.acf beside the game says what's left to do; the registry says whether Steam is doing it right now
    const int Required = 0x2,
        Running = 0x100,
        Paused = 0x200,
        Started = 0x400,
        Working = 0x10000 | 0x20000 | 0x40000 | 0x80000 | 0x100000 | 0x200000 | 0x400000;

    // The folders Steam keeps games in, on every drive
    public static System.Collections.Generic.List<string> SteamLibs()
    {
        var libs = new System.Collections.Generic.List<string>();
        if (Library.SteamRoot == null)
            return libs;
        libs.Add(Library.SteamRoot.Replace('/', Path.DirectorySeparatorChar));
        Program.Try(() =>
        {
            var vdf = Path.Combine(Library.SteamRoot, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                {
                    var p = m.Groups[1].Value.Replace("\\\\", "\\");
                    if (!libs.Contains(p, StringComparer.OrdinalIgnoreCase))
                        libs.Add(p);
                }
        });
        return libs;
    }

    // Is Steam downloading or updating any game right now? (its own record of each game says so)
    public static bool SteamWorking()
    {
        try
        {
            foreach (var lib in SteamLibs())
            {
                var apps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(apps))
                    continue;
                foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
                {
                    string text = "";
                    Program.Try(() =>
                    {
                        using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var r = new StreamReader(s))
                            text = r.ReadToEnd();
                    });
                    if (((int)Number(text, "StateFlags") & (Running | Working)) != 0)
                        return true;
                }
            }
        }
        catch { }
        return false;
    }

    static LaunchWait Steam(Game g)
    {
        if (string.IsNullOrEmpty(g.AppId) || string.IsNullOrEmpty(g.Folder))
            return null;
        var apps = Path.GetDirectoryName(Path.GetDirectoryName(g.Folder.TrimEnd('\\', '/'))); // steamapps\common\<game>
        var file = Path.Combine(apps ?? "", "appmanifest_" + g.AppId + ".acf");
        if (!File.Exists(file))
            return null;
        string text;
        using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var r = new StreamReader(s))
            text = r.ReadToEnd();
        var w = SteamState(g, text, !Program.Linux && RegistryUpdating(g.AppId));
        if (w != null && w.What == LaunchWait.Kind.Updating && !Program.Linux && !LauncherCloser.IsOpen("Steam"))
            return new LaunchWait { Game = g, What = LaunchWait.Kind.Queued }; // begun, but Steam was closed: it goes on when Steam opens
        return w;
    }

    internal static LaunchWait SteamState(Game g, string text, bool updatingNow)
    {
        var flags = (int)Number(text, "StateFlags");
        bool now = updatingNow || (flags & (Running | Working)) != 0 || ((flags & Started) != 0 && (flags & Paused) == 0);
        if (!now && (flags & Required) == 0)
            return null;
        var w = new LaunchWait { Game = g, What = now ? LaunchWait.Kind.Updating : LaunchWait.Kind.Queued };
        if (!now)
            return w;
        long total = Number(text, "BytesToDownload"),
            got = Math.Min(total, Number(text, "BytesDownloaded"));
        if (total > 0 && got < total)
        {
            w.Total = total;
            w.Got = got;
            w.Percent = (int)(got * 100 / total);
        }
        else
        { // all here: putting it in place
            total = Number(text, "BytesToStage");
            got = Math.Min(total, Number(text, "BytesStaged"));
            if (total > 0 && got < total)
                w.Percent = (int)(got * 100 / total);
        }
        return w;
    }

    internal static string Text(string text, string key)
    {
        var m = Regex.Match(text, "\"" + key + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : "";
    }

    internal static long Number(string text, string key)
    {
        var m = Regex.Match(text, "\"" + key + "\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase);
        long v;
        return m.Success && long.TryParse(m.Groups[1].Value, out v) ? v : 0;
    }

    static bool RegistryUpdating(string id)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\Apps\" + id))
            return k != null && Convert.ToInt32(k.GetValue("Updating", 0)) != 0;
    }

    // Epic keeps what it's downloading in the game's own .egstore folder; it doesn't say how far along it is.
    // Only files written in the last couple of minutes count, so something left behind by an old update doesn't.
    static LaunchWait Epic(Game g)
    {
        if (string.IsNullOrEmpty(g.Folder))
            return null;
        var store = Path.Combine(g.Folder, ".egstore");
        var since = DateTime.UtcNow.AddMinutes(-2);
        bool busy = new[] { "bps", "Pending" }
            .Select(d => new DirectoryInfo(Path.Combine(store, d)))
            .Where(d => d.Exists)
            .Any(d =>
                d.LastWriteTimeUtc > since
                || d.EnumerateFiles("*", SearchOption.AllDirectories).Take(4000).Any(f => f.LastWriteTimeUtc > since)
            );
        return busy ? new LaunchWait { Game = g, What = LaunchWait.Kind.Updating } : null;
    }
}

// The notice itself: small, on top, and never takes the keyboard
class LaunchNotice : Form
{
    static LaunchNotice current;
    static object hidden; // hidden: the launch whose notice was closed by hand
    LaunchWait wait;
    readonly Button show;
    readonly Button hide;
    readonly Button stop;
    readonly DateTime until;
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 60 };

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out RECT r);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int L,
            T,
            R,
            B;
    }

    // Window thread. launch: something that stands for this one launch; w null: nothing to say (any more)
    public static void Sync(object launch, LaunchWait w, Form owner)
    {
        bool open = current != null && !current.IsDisposed;
        if (w == null || launch == null)
        {
            if (open)
                current.Close();
            if (launch == null)
                hidden = null;
            return;
        }
        if (open && current.wait.What != w.What && !(current.wait.Busy && w.Busy))
        {
            current.Close();
            open = false;
        } // a new stage: say it afresh
        if (open)
        {
            current.Set(w);
            return;
        }
        if (hidden != null && hidden.Equals(launch))
            return;
        if (!w.Busy && SomethingFullScreen())
            return; // most likely the game itself
        current = new LaunchNotice(launch, w, owner);
        current.Show();
    }

    // Is another program (a game, most likely) filling the screen this window is on?
    public static bool Hidden(Form f)
    {
        return SomethingFullScreen(f);
    }

    static bool SomethingFullScreen(Form on = null)
    {
        if (Program.Linux)
            return false;
        try
        {
            var h = GetForegroundWindow();
            int pid;
            RECT r;
            GetWindowThreadProcessId(h, out pid);
            if (h == IntPtr.Zero || pid == Process.GetCurrentProcess().Id || !GetWindowRect(h, out r))
                return false;
            using (var p = Process.GetProcessById(pid))
                if (p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                    return false; // the desktop
            var screen = Screen.FromHandle(h);
            if (on != null && Screen.FromControl(on).DeviceName != screen.DeviceName)
                return false;
            var s = screen.Bounds;
            return r.L <= s.Left && r.T <= s.Top && r.R >= s.Right && r.B >= s.Bottom;
        }
        catch
        {
            return false;
        }
    }

    LaunchNotice(object launch, LaunchWait w, Form owner)
    {
        wait = w;
        Text = "Netbeast";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        BackColor = Theme.Panel;
        ForeColor = Color.White;
        Size = new Size(420, 158);
        DoubleBuffered = true;
        var area = (owner != null && !owner.IsDisposed ? Screen.FromControl(owner) : Screen.PrimaryScreen).WorkingArea;
        Location = new Point(area.Right - Width - 18, area.Bottom - Height - 18);
        until = w.Busy
            ? DateTime.MaxValue
            : DateTime.UtcNow.AddSeconds(
                w.What == LaunchWait.Kind.GaveUp || w.What == LaunchWait.Kind.Quit ? 25
                : w.What == LaunchWait.Kind.Checked ? 90
                : 12
            );
        hide = Theme.FlatButton("Hide", 90, 30);
        show = Theme.FlatButton("Show " + (LauncherCloser.CanShow(w.Game) ? GameUpdate.Launcher(w.Game).Replace("The ", "") : ""), 176, 30);
        stop = Theme.FlatButton("Stop", 90, 30);
        bool files = w.What == LaunchWait.Kind.Quit && !string.IsNullOrEmpty(w.Game.AppId);
        if (files)
            show.Text = "Check its files";
        else if (w.What == LaunchWait.Kind.Checked && w.Code == 0)
            show.Text = "Play";
        else if (w.Ubisoft)
            show.Text = "Show Ubisoft Connect";
        foreach (var b in new[] { hide, show, stop })
        {
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.TabStop = false;
            b.BackColor = Theme.PanelHi;
            Controls.Add(b);
        }
        hide.Location = new Point(Width - 106, 114);
        show.Location = new Point(Width - 106 - 184, 114);
        show.Visible = LauncherCloser.CanShow(w.Game);
        stop.Location = new Point(16, 114);
        stop.Visible = PlayTracker.Starting(w.Game);
        stop.Click += delegate
        {
            var f = owner as MainForm;
            if (f != null)
                f.StopLaunch(wait.Game);
        };
        hide.Click += delegate
        {
            hidden = launch;
            Close();
        };
        show.Click += delegate
        {
            var main = owner as MainForm;
            if (files && main != null)
            {
                Close();
                main.CheckFiles(wait.Game);
            }
            else if (wait.What == LaunchWait.Kind.Checked && wait.Code == 0 && main != null)
            {
                Close();
                main.PlayNow(wait.Game);
            }
            else if (wait.What == LaunchWait.Kind.Asking)
                LauncherCloser.RaiseSteam(true);
            else
                LauncherCloser.ShowIt(wait.Game, wait.Ubisoft ? "Ubisoft" : wait.Game.Store);
        };
        tick.Tick += delegate
        {
            if (DateTime.UtcNow > until)
            {
                Close();
                return;
            }
            if ((wait.What == LaunchWait.Kind.Updating || wait.What == LaunchWait.Kind.Checking) && wait.Percent < 0)
                Invalidate(new Rectangle(0, 98, Width, 10)); // the moving bar
        };
        tick.Start();
    }

    void Set(LaunchWait w)
    {
        if (w.Same(wait))
            return;
        wait = w;
        Invalidate();
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var c = base.CreateParams;
            c.ExStyle |= 0x08000000 | 0x80 | 0x8;
            return c;
        } // no-activate, tool window, topmost
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        tick.Stop();
        tick.Dispose();
        if (current == this)
            current = null;
        base.OnFormClosed(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var game = wait.Game;
        int x = 16;
        if (game.Cover != null)
            Program.Try(() =>
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(game.Cover, new Rectangle(16, 14, 50, 73));
                x = 80;
            });
        using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        using (var white = new SolidBrush(Color.White))
        using (var dim = new SolidBrush(Color.Gainsboro))
        using (
            var accent = new SolidBrush(
                wait.What == LaunchWait.Kind.GaveUp || wait.What == LaunchWait.Kind.Asking || wait.What == LaunchWait.Kind.Quit
                    ? Color.FromArgb(255, 190, 70)
                    : Theme.Accent
            )
        )
        {
            g.DrawString(wait.Head, Theme.Font(9.5f, FontStyle.Bold), dim, new RectangleF(x, 13, Width - x - 14, 20), one);
            g.DrawString(game.Name, Theme.Font(13, FontStyle.Bold), white, new RectangleF(x - 1, 33, Width - x - 14, 26), one);
            using (var two = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                g.DrawString(wait.Text, Theme.Font(9), dim, new RectangleF(x, 60, Width - x - 14, 36), two);
            if (wait.What == LaunchWait.Kind.Updating || wait.What == LaunchWait.Kind.Checking)
            {
                float w = Width - 32;
                using (var b = new SolidBrush(Theme.Line))
                    g.FillRectangle(b, 16, 101, w, 4);
                if (wait.Percent >= 0)
                    g.FillRectangle(accent, 16, 101, w * wait.Percent / 100f, 4);
                else
                {
                    float t = (Environment.TickCount & 0x7fffffff) % 1600 / 1600f,
                        a = Math.Max(0, t * 1.3f - 0.3f),
                        z = Math.Min(1, t * 1.3f);
                    g.FillRectangle(accent, 16 + w * a, 101, w * (z - a), 4);
                }
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            using (var p = new Pen(accent.Color))
                g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }
}
