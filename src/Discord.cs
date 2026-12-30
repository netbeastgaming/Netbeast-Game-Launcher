// Netbeast - Discord Rich Presence: shows the game you're playing on your Discord profile while it runs.
// Talks to the Discord app over its IPC pipe when it's open (a named pipe on Windows, a socket in the run folder on Linux), and
// otherwise, on Windows, straight to Discord once you've linked it (DiscordLink.cs).
// Needs a Discord application (client) ID: the official build has its own, and you can set another in Settings. Off until you turn it on.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

static class Discord
{
    static Stream pipe;
    static Socket socket; // Linux: what the stream runs over
    static Thread reader;
    static readonly object gate = new object();

    // Everything said to the Discord app is said in the background (looking for it takes a second when it isn't running), and only the
    // newest counts: a game that has closed by the time Discord answers isn't shown any more
    static int turn;

    static void Do(Action say)
    {
        int mine = Interlocked.Increment(ref turn);
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                Program.Try(() =>
                {
                    lock (gate)
                        if (mine == Thread.VolatileRead(ref turn))
                            say();
                });
            }
        );
    }

    public static string AppId
    {
        get { return !string.IsNullOrEmpty(Settings.DiscordAppId) ? Settings.DiscordAppId.Trim() : BuiltInKeys.DiscordAppId; }
    }
    static bool Ready
    {
        get { return Settings.DiscordRpc && !string.IsNullOrEmpty(AppId); }
    }

    // Call when a game starts: set the presence to "Playing <game>".
    public static void Playing(Game g)
    {
        if (!Ready || g == null)
            return;
        var from =
            PlayTracker.Current == g && PlayTracker.Started > DateTime.Now.AddDays(-2) && PlayTracker.Started <= DateTime.Now
                ? PlayTracker.Started
                : DateTime.Now;
        Say(Clip(g.Name, 110), "Playing " + Clip(g.Name, 110), "via Netbeast", from);
    }

    // No game is running: Netbeast itself, while its window is open (not when it's only by the clock), if you turned that on
    static volatile bool open;
    static DateTime opened;

    public static void WindowOpen(bool on)
    {
        if (open == on)
            return;
        open = on;
        opened = DateTime.Now;
        if (Settings.DiscordIdle && PlayTracker.Shown == null)
            Again();
    }

    static void Idle()
    {
        Say("Netbeast Gaming Launcher", "Looking through the games", "No game running", opened);
    }

    static void Say(string name, string details, string state, DateTime from)
    {
        long start = (long)(from.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        Do(() =>
        {
            // keep the activity minimal: details + state + elapsed time. (No assets block: a large_text without a large_image makes Discord drop the whole activity.)
            string activity = "{\"details\":" + J(details) + ",\"state\":" + J(state) + ",\"timestamps\":{\"start\":" + start + "}}";
            for (int i = 0; i < 2 && EnsureConnected(); i++) // twice: the app may have been closed or restarted since the last game
                if (
                    Program.Try2(
                        () =>
                            Frame(
                                1,
                                "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":"
                                    + Process.GetCurrentProcess().Id
                                    + ",\"activity\":"
                                    + activity
                                    + "},\"nonce\":\""
                                    + Guid.NewGuid()
                                    + "\"}"
                            )
                    )
                )
                {
                    DiscordLink.Hide();
                    return;
                }
                else
                    Disconnect();
            DiscordLink.Show(name, from, state); // no Discord app: straight to Discord, if it's linked
        });
    }

    // Post a "Now playing" / "Finished playing" message to a Discord channel via a webhook. Works WITHOUT the Discord app installed.
    public static void Announce(Game g, bool starting)
    {
        if (!Settings.DiscordAnnounce || string.IsNullOrEmpty(Settings.DiscordAnnounceWebhook) || g == null)
            return;
        var hook = Settings.DiscordAnnounceWebhook.Trim();
        var msg = (starting ? "\uD83C\uDFAE Now playing: **" : "\u23F9\uFE0F Finished playing: **") + g.Name + "**";
        new Thread(
            () =>
                Program.Try(() =>
                {
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                    var json = "{\"content\":" + J(msg) + "}";
                    var req = (HttpWebRequest)WebRequest.Create(hook);
                    req.Method = "POST";
                    req.ContentType = "application/json";
                    req.Timeout = 8000;
                    req.UserAgent = "Netbeast/" + Program.Version;
                    var bytes = Encoding.UTF8.GetBytes(json);
                    req.ContentLength = bytes.Length;
                    using (var s = req.GetRequestStream())
                        s.Write(bytes, 0, bytes.Length);
                    using (var resp = (HttpWebResponse)req.GetResponse()) { }
                })
        )
        {
            IsBackground = true,
        }.Start();
    }

    // Nothing to show: remove the presence.
    static void Clear()
    {
        Do(() =>
        {
            DiscordLink.Hide();
            if (!Connected)
                return;
            Frame(
                1,
                "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":"
                    + Process.GetCurrentProcess().Id
                    + ",\"activity\":null},\"nonce\":\""
                    + Guid.NewGuid()
                    + "\"}"
            );
        });
    }

    // A game ended, or the switch, the account or the ID was changed: what shows on Discord follows right away
    public static void Again()
    {
        var g = PlayTracker.Shown;
        if (Ready && g != null)
            Playing(g);
        else if (Ready && Settings.DiscordIdle && open)
            Idle();
        else
            Clear();
    }

    static bool Connected
    {
        get
        {
            var named = pipe as NamedPipeClientStream;
            return pipe != null && (named != null ? named.IsConnected : socket != null && socket.Connected);
        }
    }

    static bool EnsureConnected()
    {
        if (Connected)
            return true;
        Disconnect();
        foreach (var open in Doors())
        {
            try
            {
                pipe = open();
                Frame(0, "{\"v\":1,\"client_id\":\"" + AppId + "\"}"); // handshake
                StartReader();
                Thread.Sleep(120); // let Discord process the handshake (READY) before the first SET_ACTIVITY, or it can be dropped
                return true;
            }
            catch
            {
                Disconnect();
            }
        }
        return false;
    }

    // Each way in to try, in order: Discord listens on the first free one of discord-ipc-0 to 9
    static IEnumerable<Func<Stream>> Doors()
    {
        if (!Program.Linux)
        {
            for (int i = 0; i < 10; i++)
            {
                int n = i;
                yield return () =>
                {
                    var p = new NamedPipeClientStream(".", "discord-ipc-" + n, PipeDirection.InOut, PipeOptions.Asynchronous);
                    try
                    {
                        p.Connect(100);
                    }
                    catch
                    {
                        p.Dispose();
                        throw;
                    }
                    return p;
                };
            }
            yield break;
        }
        foreach (
            var file in LinuxSockets(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"), Environment.GetEnvironmentVariable("TMPDIR"))
        )
        {
            if (!File.Exists(file))
                continue;
            string at = file;
            yield return () =>
            {
                var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    s.Connect(new UnixEnd(at));
                }
                catch
                {
                    s.Dispose();
                    throw;
                }
                socket = s;
                return new NetworkStream(s, true);
            };
        }
    }

    // Where Discord on Linux puts its socket: the run folder, or inside it for the Flatpak and Snap packages, else the temporary folder
    internal static List<string> LinuxSockets(string run, string temp)
    {
        var folders = new List<string>();
        if (!string.IsNullOrEmpty(run))
        {
            folders.Add(run);
            folders.Add(run + "/app/com.discordapp.Discord");
            folders.Add(run + "/snap.discord");
        }
        if (!string.IsNullOrEmpty(temp))
            folders.Add(temp);
        folders.Add("/tmp");
        var all = new List<string>();
        foreach (var f in folders)
            for (int i = 0; i < 10; i++)
                if (!all.Contains(f.TrimEnd('/') + "/discord-ipc-" + i))
                    all.Add(f.TrimEnd('/') + "/discord-ipc-" + i); // Linux paths, whatever this is built or tested on
        return all;
    }

    // The address of a socket that is a file (Linux). .NET Framework has no class for it; this is the same thing Mono's own does
    sealed class UnixEnd : EndPoint
    {
        readonly string path;

        public UnixEnd(string path)
        {
            this.path = path;
        }

        public override AddressFamily AddressFamily
        {
            get { return AddressFamily.Unix; }
        }

        public override SocketAddress Serialize()
        {
            var bytes = Encoding.UTF8.GetBytes(path);
            var a = new SocketAddress(AddressFamily.Unix, 2 + bytes.Length + 1);
            for (int i = 0; i < bytes.Length; i++)
                a[2 + i] = bytes[i];
            a[2 + bytes.Length] = 0;
            return a;
        }

        public override EndPoint Create(SocketAddress a)
        {
            return new UnixEnd(path);
        }
    }

    // A background reader just drains Discord's replies so the pipe never backs up; it ends when the pipe closes.
    static void StartReader()
    {
        var p = pipe;
        reader = new Thread(() =>
        {
            try
            {
                var hdr = new byte[8];
                while (p != null && p == pipe)
                {
                    if (!ReadFull(p, hdr, 8))
                        break;
                    int len = BitConverter.ToInt32(hdr, 4);
                    if (len > 0 && len < 1 << 20)
                    {
                        var body = new byte[len];
                        if (!ReadFull(p, body, len))
                            break;
                    }
                }
            }
            catch { }
        })
        {
            IsBackground = true,
        };
        reader.Start();
    }

    static bool ReadFull(Stream s, byte[] buf, int n)
    {
        int got = 0;
        while (got < n)
        {
            int r;
            try
            {
                r = s.Read(buf, got, n - got);
            }
            catch
            {
                return false;
            }
            if (r <= 0)
                return false;
            got += r;
        }
        return true;
    }

    static void Frame(int op, string json)
    {
        if (pipe == null)
            return;
        var data = Encoding.UTF8.GetBytes(json);
        var hdr = new byte[8];
        BitConverter.GetBytes(op).CopyTo(hdr, 0);
        BitConverter.GetBytes(data.Length).CopyTo(hdr, 4);
        pipe.Write(hdr, 0, 8);
        pipe.Write(data, 0, data.Length);
        pipe.Flush();
    }

    static void Disconnect()
    {
        try
        {
            if (pipe != null)
                pipe.Dispose();
        }
        catch { }
        pipe = null;
        socket = null;
    }

    static string Clip(string s, int max)
    {
        s = s ?? "";
        return s.Length > max ? s.Substring(0, max) : s;
    }

    static string J(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s ?? "")
        {
            if (c == '"' || c == '\\')
                sb.Append('\\').Append(c);
            else if (c < 32)
                sb.Append(' ');
            else
                sb.Append(c);
        }
        sb.Append('"');
        return sb.ToString();
    }
}
