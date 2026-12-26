// Netbeast - shows the game you're playing on your Discord profile without the Discord app. You approve it once on Discord's own page; Netbeast never
// sees your password. Discord's Social SDK does the talking, in a small program of its own (helper/NetbeastDiscord.c) that only runs while it's needed.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

static class DiscordLink
{
    static readonly object gate = new object();
    static readonly string file = Path.Combine(Program.DataDir, "discord-link.dat"),
        dir = Path.Combine(Program.DataDir, "discord");
    static volatile bool loaded,
        linking,
        ready,
        renewing,
        unpacked,
        trying;
    static string app = "",
        refresh,
        access = "";
    static DateTime until; // until: when the access part runs out (UTC)
    static DiscordHelper h;
    static string game,
        line;
    static DateTime since;
    static int tries;
    static Timer rest,
        again;
    public static string TestHelper; // tests put a stand-in here
    public static string Problem = ""; // why linking didn't work, in plain words
    public static event Action Changed;

    static void Tell()
    {
        var c = Changed;
        if (c != null)
            Program.Try(c);
    }

    static void Log(string s)
    {
        Program.Log("discord.log", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s.Trim());
    }

    static readonly bool carried = Assembly.GetExecutingAssembly().GetManifestResourceInfo("NetbeastDiscord.exe.gz") != null;

    // Whether this copy of Netbeast and this PC can do it at all
    public static bool Possible
    {
        get { return !Program.Linux && Environment.Is64BitOperatingSystem && (carried || TestHelper != null) && Discord.AppId != ""; }
    }
    public static bool Linked
    {
        get
        {
            Load();
            return refresh != null && app == Discord.AppId;
        }
    }
    public static bool Linking
    {
        get
        {
            lock (gate)
                return linking;
        }
    }

    // The sign-in is stored encrypted for this Windows user only
    // Read once. With a lock of its own: whoever only asks "signed in?" never waits for a conversation with the server
    static readonly object reading = new object();

    static void Load()
    {
        if (loaded)
            return;
        lock (reading)
            if (!loaded)
                try
                {
                    ReadSaved();
                }
                finally
                {
                    loaded = true;
                }
    }

    static void ReadSaved()
    {
        try
        {
            if (!File.Exists(file))
                return;
            var b = File.ReadAllBytes(file);
            b = Secret.Unprotect(b);
            var p = Encoding.UTF8.GetString(b).Split('\n');
            long t;
            if (p.Length >= 4 && p[1] != "")
            {
                app = p[0];
                refresh = p[1];
                access = p[2];
                if (long.TryParse(p[3], out t))
                    until = new DateTime(t, DateTimeKind.Utc);
            }
        }
        catch
        {
            refresh = null;
        }
    }

    static void Save()
    {
        var b = Encoding.UTF8.GetBytes(app + "\n" + refresh + "\n" + access + "\n" + until.Ticks);
        b = Secret.Protect(b);
        Directory.CreateDirectory(Program.DataDir);
        File.WriteAllBytes(file + ".new", b);
        if (File.Exists(file))
            File.Replace(file + ".new", file, null);
        else
            File.Move(file + ".new", file);
    }

    static void Forget()
    {
        loaded = true;
        refresh = null;
        access = "";
        app = "";
        Program.Try(() => File.Delete(file));
    }

    static void Later(ref Timer t, int ms, Action a)
    {
        if (t != null)
            t.Dispose();
        t = new Timer(
            delegate
            {
                Program.Try(a);
            },
            null,
            ms,
            Timeout.Infinite
        );
    }

    static void NoTimer(ref Timer t)
    {
        if (t != null)
        {
            t.Dispose();
            t = null;
        }
    }

    // With Discord's answer from its page in Netbeast (DiscordLinkPage), or without: then the page opens in your browser
    static string[] answer;
    public static bool InBrowser
    {
        get
        {
            lock (gate)
                return linking && answer == null;
        }
    }

    public static void NotApproved()
    {
        lock (gate)
            Problem = "It wasn't approved on Discord's page.";
        Tell();
    }

    public static void Link(string code = null, string verifier = null, string back = null)
    {
        lock (gate)
        {
            if (linking || !Possible)
                return;
            linking = true;
            answer = code != null ? new[] { code, verifier, back } : null;
            Problem = "";
            Stop();
        }
        Tell();
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                lock (gate)
                    if (linking && h == null)
                        Start(null);
            }
        );
    }

    public static void Cancel()
    {
        lock (gate)
        {
            if (!linking)
                return;
            linking = false;
            Problem = "";
            Stop();
            if (game != null && Linked)
                Start(null);
        }
        Tell();
    }

    // The Application ID was changed: the helper for the old one closes
    public static void Reset()
    {
        lock (gate)
        {
            linking = false;
            Problem = "";
            Stop();
        }
        Tell();
    }

    // Forgets the sign-in here, and tells Discord it's no longer valid
    public static void Unlink()
    {
        string old;
        lock (gate)
        {
            Load();
            old = refresh;
            Forget();
            Problem = "";
            Stop();
        }
        Tell();
        if (old != null)
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    lock (gate)
                        if (h == null && !linking)
                            Start(old);
                }
            );
    }

    // What to show (a game, or Netbeast itself), or nothing
    public static void Show(string name, DateTime from, string details = "via Netbeast")
    {
        lock (gate)
        {
            if (game == name && since == from && line == details && h != null)
                return;
            game = name;
            since = from;
            line = details;
            tries = 0;
            NoTimer(ref again);
            NoTimer(ref rest);
            if (linking || !Possible || !Linked)
                return;
            if (h == null)
                Start(null);
            else if (ready)
                h.Playing(game, line, since);
            else if (!renewing && !trying)
                SignIn(h);
        }
    }

    public static void Hide()
    {
        lock (gate)
        {
            game = null;
            NoTimer(ref again);
            if (h == null || linking)
                return;
            if (ready)
                h.Clear();
            Rest();
        }
    }

    // Nothing to show: the helper stays a minute in case another game starts, then closes
    static void Rest()
    {
        Later(
            ref rest,
            60000,
            () =>
            {
                lock (gate)
                    if (game == null && !linking)
                    {
                        if (renewing)
                            Rest();
                        else
                            Stop();
                    }
            }
        );
    }

    // Netbeast is closing. A sign-in that's just being renewed is waited for, because the old one no longer works
    public static void Quit()
    {
        for (int i = 0; i < 40; i++)
        {
            lock (gate)
                if (!renewing || h == null)
                    break;
            Thread.Sleep(100);
        }
        lock (gate)
        {
            game = null;
            Stop();
        }
    }

    static void Stop()
    {
        NoTimer(ref rest);
        NoTimer(ref again);
        var x = h;
        h = null;
        ready = renewing = false;
        if (x != null)
            x.Dispose();
    }

    // Tries again later when it couldn't be reached: 20 seconds, then longer, up to every 5 minutes
    static void Again(string why)
    {
        Log(why);
        if (game == null || linking)
        {
            Rest();
            return;
        }
        if (++tries > 40)
        {
            Log("giving up until something changes");
            Stop();
            return;
        }
        trying = false;
        Later(
            ref again,
            Math.Min(tries * 20000, 300000),
            () =>
            {
                lock (gate)
                    if (game != null && !linking)
                    {
                        if (h == null)
                            Start(null);
                        else if (!ready && !renewing)
                            SignIn(h);
                    }
            }
        );
    }

    static void SignIn(DiscordHelper x)
    {
        trying = true;
        if (access != "" && until > DateTime.UtcNow.AddDays(1))
            x.Use(access);
        else
        {
            renewing = true;
            x.Renew(refresh);
        }
    }

    // gone: a sign-in to cancel at Discord, instead of showing a game
    static void Start(string gone)
    {
        DiscordHelper x;
        try
        {
            Log(
                gone != null ? "unlinking"
                : linking ? "linking"
                : "starting"
            );
            trying = true;
            x = h = new DiscordHelper(TestHelper ?? Unpack(), Discord.AppId, Log);
        }
        catch (Exception e)
        {
            h = null;
            Log("couldn't start: " + e.Message);
            if (linking)
            {
                linking = false;
                Problem =
                    "Netbeast couldn't start the part that talks to Discord. Try again, or check that your antivirus didn't block it.";
                ThreadPool.QueueUserWorkItem(
                    delegate
                    {
                        Tell();
                    }
                );
            }
            else if (gone == null)
                Again("trying again later");
            return;
        }
        Action<Action> on = a =>
        {
            bool changed = false;
            lock (gate)
                if (h == x)
                {
                    var was = linking + Problem + (refresh != null);
                    a();
                    changed = was != linking + Problem + (refresh != null);
                }
            if (changed)
                Tell();
        }; // only the newest helper is listened to
        x.Ready += () =>
            on(() =>
            {
                if (gone != null)
                    x.Revoke(gone);
                else if (linking)
                {
                    if (answer != null)
                        x.Finish(answer);
                    else
                        x.SignIn();
                }
                else if (Linked)
                    SignIn(x);
                else
                    Stop();
            });
        x.Revoked += () => on(Stop);
        x.Keep += v =>
            on(() =>
            {
                var p = v.Split(' ');
                int s;
                renewing = false;
                if (p.Length < 3 || p[0] == "")
                    return;
                loaded = true;
                app = Discord.AppId;
                refresh = p[0];
                access = p[1];
                until = DateTime.UtcNow.AddSeconds(int.TryParse(p[2], out s) ? s : 0);
                if (!Program.Try2(Save))
                    Log("couldn't save the sign-in");
                if (linking)
                {
                    linking = false;
                    Problem = "";
                    NoTimer(ref again);
                    if (!Settings.DiscordRpc)
                    {
                        Settings.DiscordRpc = true;
                        Settings.Save();
                    }
                    if (game == null)
                        Rest();
                    ThreadPool.QueueUserWorkItem(
                        delegate
                        {
                            Discord.Again();
                        }
                    );
                }
            });
        x.Status += n =>
            on(() =>
            {
                if (n == 3)
                {
                    ready = true;
                    tries = 0;
                    trying = false;
                    if (game != null)
                        x.Playing(game, line, since);
                    return;
                }
                ready = false;
                if (n == 0 && !renewing && refresh != null)
                {
                    access = "";
                    Again("not connected");
                } // next time with a fresh sign-in
            });
        x.Failed += v =>
            on(() =>
            {
                var p = v.Split(new[] { ' ' }, 4);
                int kind = 0,
                    web = 0;
                if (p.Length > 2)
                {
                    int.TryParse(p[1], out kind);
                    int.TryParse(p[2], out web);
                }
                if (p[0] == "REVOKE")
                {
                    Stop();
                    return;
                }
                if (linking)
                {
                    linking = false;
                    Problem =
                        kind == 7 || kind == 8 ? "It wasn't approved on Discord's page."
                        : kind == 1 ? "Discord couldn't be reached. Check your internet connection and try again."
                        : "Discord didn't accept it. Try again in a moment.";
                    Stop();
                    if (game != null && Linked)
                        Start(null);
                    return;
                }
                if (p[0] == "TOKEN")
                {
                    renewing = false;
                    if (web == 400 || web == 401)
                    {
                        Forget();
                        Problem = "Discord ended the link. Link it again to show your games.";
                        Stop();
                    }
                    else
                        Again("the sign-in couldn't be renewed");
                }
                else if (p[0] == "USE")
                {
                    access = "";
                    Again("the sign-in wasn't taken");
                }
            });
        x.Died += why =>
            on(() =>
            {
                h = null;
                ready = renewing = false;
                if (linking)
                {
                    linking = false;
                    Problem = "The part that talks to Discord stopped. Try again.";
                }
                else if (gone == null)
                    Again("it stopped");
            });
        if (linking)
            Later(
                ref again,
                300000,
                () =>
                {
                    bool was = false;
                    lock (gate)
                        if (linking && h == x)
                        {
                            was = true;
                            linking = false;
                            Problem = answer != null ? "Discord didn't answer. Try again." : "It wasn't approved within 5 minutes.";
                            Stop();
                        }
                    if (was)
                        Tell();
                }
            );
        x.Begin();
    }

    // Netbeast carries the helper and Discord's SDK inside itself
    static string Unpack()
    {
        var exe = Path.Combine(dir, "NetbeastDiscord.exe");
        if (unpacked && File.Exists(exe))
            return exe;
        Directory.CreateDirectory(dir);
        foreach (var n in new[] { "discord_partner_sdk.dll", "NetbeastDiscord.exe" })
        {
            byte[] b;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n + ".gz"))
            using (var z = new GZipStream(s, CompressionMode.Decompress))
            using (var m = new MemoryStream(n.EndsWith(".dll") ? 11 << 20 : 1 << 18))
            {
                z.CopyTo(m);
                b = m.ToArray();
            }
            var f = Path.Combine(dir, n);
            if (Same(f, b))
                continue;
            for (int i = 0; ; i++)
            {
                try
                {
                    File.WriteAllBytes(f, b);
                    break;
                }
                catch
                {
                    if (i == 5)
                        throw;
                    Thread.Sleep(500);
                }
            } // the one from before may still be closing
        }
        unpacked = true;
        return exe;
    }

    static bool Same(string f, byte[] b)
    {
        try
        {
            if (new FileInfo(f).Length != b.Length)
                return false;
            var o = File.ReadAllBytes(f);
            for (int i = 0; i < b.Length; i++)
                if (o[i] != b[i])
                    return false;
            return true;
        }
        catch
        {
            return false;
        }
    }
}

// The helper: started with the Application ID, told what to show one line at a time, and answers one line at a time. If it ever stops, only Discord's status goes with it.
class DiscordHelper : IDisposable
{
    readonly Process p;
    readonly Stream to;
    readonly Action<string> say;
    volatile bool closing;
    string step = "";
    public event Action Ready,
        Shown,
        Revoked;
    public event Action<int> Status;
    public event Action<string> Keep,
        Failed,
        Died; // Keep: the sign-in for next time (never logged)

    public DiscordHelper(string exe, string app, Action<string> log)
    {
        say = log;
        p = new Process
        {
            StartInfo = new ProcessStartInfo(exe, app)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                WorkingDirectory = Path.GetDirectoryName(exe),
            },
            EnableRaisingEvents = true,
        };
        p.OutputDataReceived += (o, e) =>
        {
            if (e.Data != null)
                Heard(e.Data);
        };
        p.Exited += delegate
        {
            int c = 0;
            try
            {
                c = p.ExitCode;
            }
            catch { }
            if (closing)
                return;
            var why = "stopped by itself (code " + ((uint)c).ToString("X8") + ") while " + step;
            say(why);
            var d = Died;
            if (d != null)
                d(why);
        };
        p.Start();
        to = p.StandardInput.BaseStream;
    }

    public void Begin()
    {
        p.BeginOutputReadLine();
    }

    static string Clean(string s)
    {
        return Regex.Replace(s ?? "", @"[A-Za-z0-9_\-\.%]{26,}", "(hidden)");
    }

    void Heard(string l)
    {
        int t = l.IndexOf('\t');
        var k = t < 0 ? l : l.Substring(0, t);
        var v = t < 0 ? "" : l.Substring(t + 1);
        Action a = null;
        Action<string> s = null;
        switch (k)
        {
            case "KEEP":
                say("signed in");
                step = "connecting";
                s = Keep;
                break;
            case "READY":
                say("Discord's SDK is running");
                step = "waiting";
                a = Ready;
                break;
            case "STEP":
                step = v;
                say(v);
                return;
            case "APPROVED":
                say("approved");
                return;
            case "REVOKED":
                say("unlinked");
                a = Revoked;
                break;
            case "SHOWN":
                say("Discord accepted the status");
                a = Shown;
                break;
            case "FAILED":
                say("didn't work: " + Clean(v));
                s = Failed;
                break;
            case "CRASH":
                say("CRASH " + v);
                step = "crashed: " + v;
                return;
            case "STATUS":
            {
                say("connection: " + v);
                int n;
                var c = Status;
                if (c != null && int.TryParse(v.Split(new[] { ' ' })[0], out n))
                    c(n);
                return;
            }
            case "LOG":
                if (v.IndexOf("rpc_manager") < 0)
                    say("discord: " + Clean(v));
                return;
            default:
                return;
        }
        if (a != null)
            a();
        if (s != null)
            s(v);
    }

    static string One(string s)
    {
        return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    }

    public void Send(params string[] f)
    {
        try
        {
            var b = Encoding.UTF8.GetBytes(string.Join("\t", Array.ConvertAll(f, One)) + "\n");
            lock (to)
            {
                to.Write(b, 0, b.Length);
                to.Flush();
            }
        }
        catch { }
    }

    public void SignIn()
    {
        step = "waiting for you to approve it";
        Send("SIGNIN");
    }

    public void Finish(string[] a)
    {
        step = "finishing the sign-in";
        Send("CODE", a[0], a[1], a[2]);
    }

    public void Renew(string kept)
    {
        step = "renewing the sign-in";
        Send("TOKEN", kept);
    }

    public void Use(string access)
    {
        step = "connecting";
        Send("USE", access);
    }

    public void Revoke(string kept)
    {
        step = "unlinking";
        Send("REVOKE", kept);
    }

    public void Playing(string game, string details, DateTime since)
    {
        Send(
            "PLAY",
            game,
            details,
            ((long)(since.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds).ToString()
        );
    }

    public void Clear()
    {
        Send("CLEAR");
    }

    // Asks it to close, and makes sure of it in the background
    public void Dispose()
    {
        if (closing)
            return;
        closing = true;
        Send("QUIT");
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                try
                {
                    if (!p.WaitForExit(4000))
                        p.Kill();
                }
                catch { }
                try
                {
                    p.Dispose();
                }
                catch { }
            }
        );
    }
}
