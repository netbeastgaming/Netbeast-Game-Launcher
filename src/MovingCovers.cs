// Netbeast - covers that move (Windows). They come from SteamGridDB (steamgriddb.com), with the person's own free key; a game from
// another store is looked up by the Steam game with the same name. Each one is fetched once, turned into small frames by the
// built-in browser part (which can read these files), and kept in the data folder. A cover only moves while it is on the screen, and
// they all rest while a game runs or Netbeast isn't the window in use
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// One cover's frames, and the one to show now
class MovingCover
{
    public readonly string File;
    public Control Owner; // its tile
    public volatile bool Gone;
    public long Seen; // when it was last drawn: one that isn't drawn isn't on the screen, and rests
    byte[][] frames;
    int[] ends; // when each frame ends, from the start of a round, in milliseconds
    Shot now,
        next;
    int at = -1;

    public MovingCover(string file)
    {
        File = file;
    }

    public bool Loaded
    {
        get { return frames != null; }
    }

    // (background) False: the file is no good
    public bool Load()
    {
        List<byte[]> f;
        List<int> ms;
        if (!MovingCovers.ReadFrames(File, out f, out ms))
            return false;
        var e = new int[ms.Count];
        int t = 0;
        for (int i = 0; i < e.Length; i++)
            e[i] = t += ms[i];
        ends = e;
        frames = f.ToArray();
        return true;
    }

    // (background)
    public void Unload()
    {
        frames = null;
        at = -1;
        Forget(false);
    }

    public static int IndexAt(int[] ends, long time)
    {
        int total = ends[ends.Length - 1];
        int t = (int)(time % total);
        for (int i = 0; i < ends.Length; i++)
            if (t < ends[i])
                return i;
        return ends.Length - 1;
    }

    // A frame, and whether it's one of the cover's ready frames (kept for the next round) or made just for this moment
    class Shot
    {
        public Bitmap B;
        public bool Kept;
    }

    // Frames already unpacked at the tile's size, so a round after the first costs nothing but the copy to the screen. Only while
    // MovingCovers has room for them (see Budget): a cover that doesn't get room unpacks each frame as it comes, as before
    Bitmap[] ready;
    int readyW,
        readyH;
    readonly object readyLock = new object();

    // (background) Gets the frame for this moment ready, when it's a new one and the last was taken. True: there's one to draw
    public bool Step(long time)
    {
        var f = frames;
        var e = ends;
        if (f == null || e == null || Gone || next != null)
            return false;
        int w = wantW,
            h = wantH;
        var r = ready;
        if (r != null && (readyW != w || readyH != h || r.Length != f.Length))
        {
            Forget(false); // the tile has another size now
            r = null;
        }
        int i = IndexAt(e, time);
        if (i == at)
            return false;
        Bitmap b = r != null ? r[i] : null;
        bool kept = b != null;
        if (b == null)
        {
            try
            {
                using (var s = new MemoryStream(f[i]))
                using (var raw = Image.FromStream(s))
                {
                    // made at the tile's size here, off the window's thread, so drawing it is a plain copy
                    int bw = w > 0 ? w : raw.Width,
                        bh = h > 0 ? h : raw.Height;
                    b = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(b))
                    using (var edge = new ImageAttributes())
                    {
                        edge.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY); // (no pale line along the edges)
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        g.DrawImage(raw, new Rectangle(0, 0, bw, bh), 0, 0, raw.Width, raw.Height, GraphicsUnit.Pixel, edge);
                    }
                }
            }
            catch
            {
                return false;
            }
            if (w > 0 && h > 0 && MovingCovers.Take(4L * w * h))
                lock (readyLock)
                {
                    if (Gone)
                        MovingCovers.Give(4L * w * h); // closed meanwhile
                    else
                    {
                        if (ready == null)
                        {
                            ready = new Bitmap[f.Length];
                            readyW = w;
                            readyH = h;
                        }
                        ready[i] = b;
                        kept = true;
                    }
                }
        }
        at = i;
        var old = Interlocked.Exchange(ref next, new Shot { B = b, Kept = kept });
        if (old != null && !old.Kept)
            old.B.Dispose();
        if (Gone)
            Drop();
        return true;
    }

    // Lets the ready frames go. They're drawn on the window's thread, so that's where they're thrown away (the one on the screen
    // right now stays until the next takes its place). here: this is the window's thread
    void Forget(bool here)
    {
        Bitmap[] r;
        lock (readyLock)
        {
            r = ready;
            ready = null;
            if (r == null)
                return;
            MovingCovers.Give(4L * readyW * readyH * r.Count(x => x != null));
        }
        var n = Interlocked.Exchange(ref next, null);
        if (n != null && !n.Kept)
            n.B.Dispose();
        at = -1;
        Action free = () =>
        {
            foreach (var b in r)
                if (b != null)
                {
                    if (now != null && now.B == b)
                        now.Kept = false;
                    else
                        b.Dispose();
                }
        };
        var ui = Program.Ui;
        if (here || ui == null)
            free();
        else
            ui.Post(
                delegate
                {
                    free();
                },
                null
            );
    }

    // How many frames are ready (for the checks)
    public int ReadyCount
    {
        get
        {
            var r = ready;
            return r == null ? 0 : r.Count(x => x != null);
        }
    }

    // (the window's thread) The frame to draw. Null: none yet, the still cover is drawn
    volatile int wantW,
        wantH; // its tile's size

    public Bitmap Frame(int w, int h)
    {
        Seen = MovingCovers.Clock;
        if (w != wantW || h != wantH)
        {
            wantW = w;
            wantH = h;
            at = -1; // the next one is made at the new size
        }
        var n = Interlocked.Exchange(ref next, null);
        if (n != null)
        {
            if (now != null && !now.Kept)
                now.B.Dispose();
            now = n;
        }
        return now != null ? now.B : null;
    }

    public void Drop()
    {
        Gone = true;
        var n = Interlocked.Exchange(ref next, null);
        if (n != null && !n.Kept)
            n.B.Dispose();
    }

    // (the window's thread)
    public void Close()
    {
        Drop();
        Owner = null;
        Forget(true);
        if (now != null && !now.Kept)
            now.B.Dispose();
        now = null;
    }
}

static class MovingCovers
{
    public const string KeyPage = "https://www.steamgriddb.com/profile/preferences/api";
    public static string Api = "https://www.steamgriddb.com/api/v2"; // swappable for tests
    public const int Wide = 240,
        Tall = 360,
        Most = 48; // frames kept of one cover

    // Room for frames kept ready, over all covers together: about 20 covers of the usual size. Past that, covers unpack as they go
    public const long Budget = 160L * 1024 * 1024;
    static long held;

    public static bool Take(long bytes)
    {
        if (Interlocked.Add(ref held, bytes) <= Budget)
            return true;
        Interlocked.Add(ref held, -bytes);
        return false;
    }

    public static void Give(long bytes)
    {
        Interlocked.Add(ref held, -bytes);
    }

    public static long Held
    {
        get { return Interlocked.Read(ref held); }
    }

    public static Control Host; // the main window: the part that reads the files lives in it, out of sight
    public static volatile bool Rest = true; // a game is running, or Netbeast isn't being looked at
    public static event Action<string> Ready; // a game's moving cover is there now (its key), on a background thread
    static readonly string keyFile = Path.Combine(Program.DataDir, "steamgriddb-key.dat");
    static readonly string missFile = Path.Combine(Program.DataDir, "moving-covers-none.txt");
    static readonly object gate = new object();
    static readonly List<MovingCover> all = new List<MovingCover>();
    static readonly Queue<Game> waiting = new Queue<Game>();
    static readonly HashSet<string> asked = new HashSet<string>();
    static Dictionary<string, int> misses; // game key -> the day nothing was found
    static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    static string key;
    static bool keyRead,
        working,
        playing;

    public static long Clock
    {
        get { return clock.ElapsedMilliseconds; }
    }

    static string Dir
    {
        get { return Path.Combine(Program.DataDir, "covers-moving"); }
    }

    static int Today
    {
        get { return (int)(DateTime.UtcNow - new DateTime(2020, 1, 1)).TotalDays; }
    }

    public static bool On
    {
        get { return !Program.Linux && Settings.MovingCovers; }
    }

    // ---------- the key ----------
    static string Key
    {
        get
        {
            lock (gate)
            {
                if (!keyRead)
                {
                    keyRead = true;
                    Program.Try(() =>
                    {
                        if (System.IO.File.Exists(keyFile))
                            key = Encoding.UTF8.GetString(Secret.Unprotect(System.IO.File.ReadAllBytes(keyFile))).Trim();
                    });
                }
                return string.IsNullOrEmpty(key) ? null : key;
            }
        }
    }

    public static bool HasKey
    {
        get { return Key != null; }
    }

    // Tries the key with SteamGridDB, then keeps it (encrypted for this Windows user). Null: fine. Otherwise what went wrong
    public static string SetKey(string k)
    {
        k = (k ?? "").Trim();
        if (!Regex.IsMatch(k, "^[A-Za-z0-9]{16,128}$"))
            return "That doesn\u2019t look like a SteamGridDB key. Copy the whole key from their page.";
        try
        {
            Get("/grids/steam/220?types=animated&dimensions=600x900", k);
        }
        catch (WebException x)
        {
            var r = x.Response as HttpWebResponse;
            if (r != null && ((int)r.StatusCode == 401 || (int)r.StatusCode == 403))
                return "SteamGridDB didn\u2019t accept that key.";
            if (r == null)
                return "Couldn\u2019t reach SteamGridDB (" + x.Message + ").";
        } // anything else (no covers for that game, say): the key itself was taken
        lock (gate)
        {
            key = k;
            keyRead = true;
        }
        Program.Try(() => System.IO.File.WriteAllBytes(keyFile, Secret.Protect(Encoding.UTF8.GetBytes(k))));
        Program.Try(() => System.IO.File.Delete(missFile)); // a new key: everything may be asked again
        lock (gate)
            misses = null;
        return null;
    }

    public static void ClearKey()
    {
        lock (gate)
        {
            key = null;
            keyRead = true;
        }
        Program.Try(() => System.IO.File.Delete(keyFile));
    }

    static string Get(string path, string k)
    {
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.Authorization] = "Bearer " + k;
            return w.DownloadString(Api + path);
        }
    }

    // ---------- the files ----------
    static string FileFor(Game g)
    {
        using (var md5 = MD5.Create())
            return Path.Combine(
                Dir,
                BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(g.Key))).Replace("-", "").ToLowerInvariant() + ".nbm"
            );
    }

    public static void WriteFrames(string file, List<byte[]> frames, List<int> ms)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        var part = file + ".part";
        using (var w = new BinaryWriter(new FileStream(part, FileMode.Create, FileAccess.Write)))
        {
            w.Write(Encoding.ASCII.GetBytes("NBMC1"));
            w.Write(frames.Count);
            for (int i = 0; i < frames.Count; i++)
            {
                w.Write(ms[i]);
                w.Write(frames[i].Length);
                w.Write(frames[i]);
            }
        }
        if (System.IO.File.Exists(file))
            System.IO.File.Delete(file);
        System.IO.File.Move(part, file);
    }

    public static bool ReadFrames(string file, out List<byte[]> frames, out List<int> ms)
    {
        frames = new List<byte[]>();
        ms = new List<int>();
        try
        {
            using (var r = new BinaryReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(5)) != "NBMC1")
                    return false;
                int n = r.ReadInt32();
                if (n < 2 || n > Most)
                    return false;
                for (int i = 0; i < n; i++)
                {
                    int t = r.ReadInt32(),
                        len = r.ReadInt32();
                    if (t < 1 || t > 60000 || len < 100 || len > 600000)
                        return false;
                    ms.Add(t);
                    frames.Add(r.ReadBytes(len));
                    if (frames[i].Length != len)
                        return false;
                }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    // ---------- showing them ----------
    // The moving cover of a game that has one. Null: it hasn't
    public static MovingCover For(Game g, Control tile)
    {
        if (!On || g == null)
            return null;
        var f = FileFor(g);
        if (!System.IO.File.Exists(f))
            return null;
        var c = new MovingCover(f) { Owner = tile };
        lock (gate)
        {
            all.Add(c);
            if (!playing)
            {
                playing = true;
                new Thread(Play) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
            }
        }
        return c;
    }

    public static void Done(MovingCover c)
    {
        if (c == null)
            return;
        lock (gate)
            all.Remove(c);
        c.Close();
    }

    static long restSince;

    static void Play()
    {
        bool rested = true;
        while (true)
        {
            MovingCover[] list;
            lock (gate)
            {
                if (all.Count == 0)
                {
                    playing = false;
                    return;
                }
                list = all.ToArray();
            }
            if (Rest || !On)
            {
                if (!rested)
                {
                    Measure(-1, 0, true); // (starts over)
                    restSince = Clock;
                }
                else if (restSince > 0 && Clock - restSince > 20000)
                { // a game is running, or Netbeast isn't being looked at: the memory goes back (not for a glance at another window)
                    restSince = 0;
                    foreach (var c in list)
                        if (c.Loaded)
                            c.Unload();
                }
                rested = true;
                Measure(0, 0, false);
                Thread.Sleep(300);
                continue;
            }
            long t = Clock;
            var drawn = new List<MovingCover>();
            foreach (var c in list)
            {
                if (c.Gone)
                    continue;
                if (rested)
                { // back from resting: each is drawn once, and the ones on the screen go on from there
                    drawn.Add(c);
                    continue;
                }
                if (t - c.Seen > 2000)
                {
                    if (c.Loaded && t - c.Seen > 30000)
                        c.Unload();
                    continue;
                }
                if (!c.Loaded && !c.Load())
                {
                    c.Gone = true;
                    Program.Try(() => System.IO.File.Delete(c.File));
                    continue;
                }
                if (c.Step(t))
                    drawn.Add(c);
            }
            if (rested)
                Measure(-1, 0, true);
            else
                Measure(list.Count(c => !c.Gone && t - c.Seen <= 2000), drawn.Count, false);
            rested = false;
            if (drawn.Count > 0 && Program.Ui != null)
                Program.Ui.Post(
                    delegate
                    {
                        foreach (var c in drawn)
                        {
                            var o = c.Owner;
                            var tile = o as GameTile;
                            if (o == null || o.IsDisposed)
                                continue;
                            if (tile != null)
                                tile.FrameReady(); // (only the picture changed)
                            else
                                o.Invalidate();
                        }
                    },
                    null
                );
            Thread.Sleep(40);
        }
    }

    // How much of the processor Netbeast takes while covers move, and while they rest, for comparison: a line in covers.log every
    // half minute, and not more than a few dozen in all. (What the browser part takes while it reads a new cover isn't in it)
    static TimeSpan cpuAt;
    static long wallAt;
    static int shown,
        frames,
        lines;

    static void Measure(int onScreen, int drew, bool startOver)
    {
        long t = Clock;
        if (startOver || wallAt == 0)
        {
            Program.Try(() => cpuAt = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime);
            wallAt = t;
            shown = frames = 0;
            return;
        }
        shown = Math.Max(shown, onScreen);
        frames += drew;
        if (t - wallAt < 30000 || lines >= 40)
            return;
        Program.Try(() =>
        {
            var cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
            double cores = (cpu - cpuAt).TotalMilliseconds / (t - wallAt);
            lines++;
            Log(
                (shown > 0 ? "moving: " + shown + " covers on the screen, " + frames * 1000 / (t - wallAt) + " frames a second" : "at rest")
                    + ": Netbeast used "
                    + (cores * 100 / Environment.ProcessorCount).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + "% of the processor ("
                    + cores.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + " of one core)"
                    + (shown > 0 ? ", " + Held / (1024 * 1024) + " MB of frames kept ready" : "")
            );
        });
        wallAt = 0;
    }

    // ---------- getting them ----------
    // SteamGridDB's answer: the address of the best moving cover that's fit to show. Null: none
    public static string Pick(string json)
    {
        object root;
        try
        {
            root = Json.Parse(json);
        }
        catch
        {
            return null;
        }
        var data = Json.At(root, "data") as List<object>;
        if (data == null)
            return null;
        string best = null;
        double top = double.MinValue;
        foreach (var i in data)
        {
            var url = Json.At(i, "url") as string;
            var mime = Json.At(i, "mime") as string;
            Uri u;
            if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https")
                continue;
            var h = u.Host.ToLowerInvariant();
            if (h != "steamgriddb.com" && !h.EndsWith(".steamgriddb.com"))
                continue;
            if (mime != "image/webp" && mime != "image/png")
                continue;
            if (True(i, "nsfw") || True(i, "humor") || True(i, "epilepsy")) // nothing rude, no jokes, nothing that flashes
                continue;
            var score = Json.At(i, "score");
            double s = score is double ? (double)score : 0;
            if (best == null || s > top)
            {
                best = url;
                top = s;
            }
        }
        return best;
    }

    static bool True(object item, string name)
    {
        var v = Json.At(item, name);
        return v is bool && (bool)v;
    }

    static void LoadMisses()
    {
        if (misses != null)
            return;
        misses = new Dictionary<string, int>();
        Program.Try(() =>
        {
            if (!System.IO.File.Exists(missFile))
                return;
            foreach (var l in System.IO.File.ReadAllLines(missFile))
            {
                var p = l.Split('\t');
                int day;
                if (p.Length == 2 && int.TryParse(p[1], out day))
                    misses[p[0]] = day;
            }
        });
    }

    static void Miss(Game g, int daysOff)
    {
        string[] lines;
        lock (gate)
        {
            LoadMisses();
            misses[g.Key] = Today - 30 + daysOff; // asked again after that many days
            lines = misses.Select(m => m.Key + "\t" + m.Value).ToArray();
        }
        Program.Try(() => System.IO.File.WriteAllLines(missFile, lines));
    }

    // Looks for moving covers of the games that have none yet: in the background, one at a time
    public static void Want(IEnumerable<Game> games)
    {
        if (!On || games == null || Host == null || !HasKey)
            return;
        lock (gate)
        {
            LoadMisses();
            int today = Today;
            foreach (var g in games)
            {
                int day;
                if (g == null || string.IsNullOrEmpty(g.Name) || g.Store == "Added" || g.Store == "Emulators")
                    continue;
                if (misses.TryGetValue(g.Key, out day) && today - day < 30)
                    continue;
                if (System.IO.File.Exists(FileFor(g)))
                    continue;
                if (asked.Add(g.Key))
                    waiting.Enqueue(g);
            }
            if (working || waiting.Count == 0)
                return;
            working = true;
        }
        new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
    }

    static void Log(string s)
    {
        Program.Log("covers.log", DateTime.Now.ToString("HH:mm:ss") + "  " + s);
    }

    static void Work()
    {
        while (true)
        {
            Game g;
            lock (gate)
            {
                if (waiting.Count == 0 || !On || Key == null)
                {
                    working = false;
                    waiting.Clear();
                    asked.Clear();
                    return;
                }
                g = waiting.Dequeue();
            }
            // not while a game runs: it would take from the game
            while (PlayTracker.Detected)
                Thread.Sleep(5000);
            try
            {
                var id = g.Store == "Steam" ? g.AppId : EpicArt.SteamId(g.Name);
                if (string.IsNullOrEmpty(id) || !Regex.IsMatch(id, "^\\d{1,12}$"))
                {
                    Miss(g, 30);
                    continue;
                }
                string url;
                try
                {
                    url = Pick(Get("/grids/steam/" + id + "?types=animated&dimensions=600x900&nsfw=false&humor=false", Key));
                }
                catch (WebException x)
                {
                    var r = x.Response as HttpWebResponse;
                    int code = r == null ? 0 : (int)r.StatusCode;
                    if (code == 401 || code == 403)
                    {
                        Log("SteamGridDB doesn't take the key any more: stopped");
                        ClearKey();
                        continue;
                    }
                    if (code == 404)
                    {
                        Miss(g, 30); // SteamGridDB doesn't know the game
                        continue;
                    }
                    Log("couldn't ask about a game (" + (code == 0 ? x.Status.ToString() : code.ToString()) + ")");
                    Thread.Sleep(code == 429 ? 60000 : 5000);
                    continue; // asked again the next time the games are shown
                }
                if (url == null)
                {
                    Miss(g, 30);
                    continue;
                }
                var bytes = Web.Bytes(url);
                if (bytes.Length < 1000 || bytes.Length > 40 * 1024 * 1024)
                {
                    Miss(g, 30);
                    continue;
                }
                List<byte[]> frames;
                List<int> ms;
                string why;
                if (!ReadCover(bytes, out frames, out ms, out why))
                {
                    Log("a cover couldn't be read: " + why);
                    Miss(g, why == "still" ? 30 : 3);
                    continue;
                }
                WriteFrames(FileFor(g), frames, ms);
                Log("a moving cover is ready (" + frames.Count + " frames, " + frames.Sum(f => f.Length) / 1024 + " KB)");
                var c = Ready;
                if (c != null)
                    Program.Try(() => c(g.Key));
            }
            catch (Exception x)
            {
                Log("a cover went wrong: " + x.GetType().Name + " " + x.Message);
            }
            Thread.Sleep(700);
        }
    }

    // (on its own, so a PC without the browser part only fails here, where it's caught)
    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool ReadCover(byte[] file, out List<byte[]> frames, out List<int> ms, out string why)
    {
        return CoverReader.Read(file, out frames, out ms, out why);
    }

    // The window for the key. True: there's a key now
    public static bool AskKey(IWin32Window owner)
    {
        using (var w = new SteamGridKeyWindow())
            return w.ShowDialog(owner) == DialogResult.OK;
    }
}

// Reads a moving picture (WebP, or the older animated PNG) into small still frames. Windows' own drawing can't read these files; the
// browser part that Netbeast has for its pages can. It works out of sight in the main window, on a page of its own with no internet
static class CoverReader
{
    const string Site = "covers.netbeast.example"; // stands for the work folder: not a real address
    static WebView2 view;
    static List<byte[]> frames;
    static List<int> times;
    static string problem;
    static ManualResetEvent done;
    static readonly object one = new object();

    static string Work
    {
        get { return Path.Combine(Program.DataDir, "covers-moving", "work"); }
    }

    // (background) one at a time
    public static bool Read(byte[] file, out List<byte[]> f, out List<int> ms, out string why)
    {
        lock (one)
        {
            f = null;
            ms = null;
            why = "no window";
            var host = MovingCovers.Host;
            if (host == null || host.IsDisposed || Program.Ui == null)
                return false;
            Directory.CreateDirectory(Work);
            File.WriteAllBytes(Path.Combine(Work, "in.bin"), file);
            File.WriteAllText(Path.Combine(Work, "read.html"), PageText);
            var d = done = new ManualResetEvent(false);
            frames = new List<byte[]>();
            times = new List<int>();
            problem = null;
            Program.Ui.Post(
                delegate
                {
                    try
                    {
                        Begin(host);
                    }
                    catch (Exception x)
                    {
                        problem = x.GetType().Name + " " + x.Message;
                        d.Set();
                    }
                },
                null
            );
            bool inTime = d.WaitOne(120000);
            Program.Try(() => File.Delete(Path.Combine(Work, "in.bin")));
            why = !inTime ? "took too long" : problem;
            if (!inTime || problem != null || frames.Count < 2)
            {
                why = why ?? "still";
                return false;
            }
            f = frames;
            ms = times;
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static async void Begin(Control host)
    {
        var d = done;
        try
        {
            if (view == null || view.IsDisposed)
            {
                var v = new WebView2
                {
                    Visible = false,
                    Size = new Size(64, 64),
                    Location = new Point(-200, -200),
                };
                host.Controls.Add(v);
                var env = await SpotifyHost.Env();
                var o = env.CreateCoreWebView2ControllerOptions();
                o.ProfileName = "Covers";
                await v.EnsureCoreWebView2Async(env, o);
                var web = v.CoreWebView2;
                web.IsMuted = true;
                web.SetVirtualHostNameToFolderMapping(Site, Work, CoreWebView2HostResourceAccessKind.Allow);
                // this page and nothing else: no other address is ever opened here
                web.NavigationStarting += (s, e) =>
                {
                    Uri u;
                    if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out u) || u.Host != Site)
                        e.Cancel = true;
                };
                web.NewWindowRequested += (s, e) =>
                {
                    e.Handled = true;
                };
                web.WebMessageReceived += (s, e) =>
                {
                    Uri u;
                    if (!Uri.TryCreate(e.Source, UriKind.Absolute, out u) || u.Host != Site)
                        return;
                    string said = null;
                    Program.Try(() => said = e.TryGetWebMessageAsString());
                    Said(said);
                };
                view = v;
            }
            view.CoreWebView2.Navigate("https://" + Site + "/read.html?" + Environment.TickCount);
        }
        catch (Exception x)
        {
            problem = x.GetType().Name + " " + x.Message;
            d.Set();
        }
    }

    static void Said(string said)
    {
        var d = done;
        if (said == null || d == null)
            return;
        var f = Regex.Match(said, "^f (\\d{1,3}) (\\d{1,7}) ([A-Za-z0-9+/=]{100,800000})$");
        if (f.Success)
        {
            if (frames.Count >= MovingCovers.Most || int.Parse(f.Groups[1].Value) != frames.Count)
                return;
            try
            {
                frames.Add(Convert.FromBase64String(f.Groups[3].Value));
                times.Add(Math.Max(20, Math.Min(5000, int.Parse(f.Groups[2].Value))));
            }
            catch
            {
                problem = "a frame didn't arrive whole";
                d.Set();
            }
            return;
        }
        if (said.StartsWith("done "))
            d.Set();
        else if (said.StartsWith("fail ") && said.Length < 200)
        {
            problem = Regex.Replace(said.Substring(5), "[^\\w .,:()'-]", "");
            d.Set();
        }
    }

    // The page: it reads in.bin beside it and sends its frames, made small, one by one. (No double quotes: it's kept in one piece of text)
    const string Page =
        @"<!doctype html><meta charset=utf-8><script>
(async function () {
  var say = function (t) { window.chrome.webview.postMessage(t); };
  try {
    if (!('ImageDecoder' in window)) { say('fail no reader in this browser part'); return; }
    var buf = await (await fetch('in.bin?' + Date.now())).arrayBuffer();
    var head = new Uint8Array(buf, 0, 4);
    var dec = new ImageDecoder({ data: buf, type: head[0] === 0x89 ? 'image/png' : 'image/webp' });
    await dec.tracks.ready;
    var track = dec.tracks.selectedTrack, count = track.frameCount;
    if (!track.animated || count < 2) { say('fail still'); return; }
    var W = WIDE, H = TALL, step = Math.ceil(count / MOST);
    var can = new OffscreenCanvas(W, H), ctx = can.getContext('2d');
    ctx.fillStyle = '#000';
    var sent = 0, held = 0;
    for (var i = 0; i < count; i++) {
      var r = await dec.decode({ frameIndex: i });
      held += Math.round((r.image.duration || 100000) / 1000);
      if (i % step === 0) { ctx.fillRect(0, 0, W, H); ctx.drawImage(r.image, 0, 0, W, H); }
      r.image.close();
      if (i % step === step - 1 || i === count - 1) {
        var blob = await can.convertToBlob({ type: 'image/jpeg', quality: 0.82 });
        var bytes = new Uint8Array(await blob.arrayBuffer()), s = '';
        for (var k = 0; k < bytes.length; k += 8192) s += String.fromCharCode.apply(null, bytes.subarray(k, k + 8192));
        say('f ' + sent + ' ' + held + ' ' + btoa(s));
        sent++;
        held = 0;
      }
    }
    say('done ' + sent);
  } catch (e) { say('fail ' + ((e && e.message) || e)); }
})();
</script>";

    internal static string PageText
    {
        get
        {
            return Page.Replace("WIDE", MovingCovers.Wide.ToString())
                .Replace("TALL", MovingCovers.Tall.ToString())
                .Replace("MOST", MovingCovers.Most.ToString());
        }
    }
}

// Asks for the person's SteamGridDB key
class SteamGridKeyWindow : Form
{
    public SteamGridKeyWindow()
    {
        Text = "Animated covers";
        ClientSize = new Size(540, 330);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Native.BlackTitleBar(this);
        Controls.Add(
            new Label
            {
                Text = "Animated covers",
                Location = new Point(24, 18),
                AutoSize = true,
                Font = Theme.Font(16, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text =
                    "The covers that move come from SteamGridDB, a site where people share game artwork. It gives everyone a free key of their own.\n\n1.  Open SteamGridDB\u2019s key page and sign in there.\n2.  Make a key, copy it, and paste it below."
                    + (MovingCovers.HasKey ? "\n\nA key is saved already. Leave the box empty to keep it." : ""),
                Location = new Point(24, 58),
                Size = new Size(492, 128),
                ForeColor = Color.Gainsboro,
            }
        );
        var open = Theme.FlatButton("Open SteamGridDB\u2019s key page", 240, 34);
        open.TextAlign = ContentAlignment.MiddleCenter;
        open.Padding = Padding.Empty;
        open.BackColor = Theme.PanelHi;
        open.Location = new Point(24, 190);
        open.Click += delegate
        {
            Program.Try(() => Program.Open(MovingCovers.KeyPage));
        };
        Controls.Add(open);
        var box = new TextBox
        {
            Location = new Point(24, 236),
            Size = new Size(492, 26),
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            UseSystemPasswordChar = true,
        };
        Controls.Add(box);
        var error = new Label
        {
            Location = new Point(24, 266),
            Size = new Size(300, 40),
            ForeColor = Color.FromArgb(255, 120, 120),
            Font = Theme.Font(9),
        };
        Controls.Add(error);
        var save = Theme.FlatButton("Save", 90, 34);
        save.TextAlign = ContentAlignment.MiddleCenter;
        save.Padding = Padding.Empty;
        save.BackColor = Theme.Accent;
        save.Location = new Point(540 - 24 - 90 - 8 - 90, 280);
        var cancel = Theme.FlatButton("Cancel", 90, 34);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(540 - 24 - 90, 280);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        AcceptButton = save;
        save.Click += delegate
        {
            var text = box.Text.Trim();
            if (text == "" && MovingCovers.HasKey)
            {
                DialogResult = DialogResult.OK;
                return;
            }
            save.Enabled = false;
            error.ForeColor = Theme.Dim;
            error.Text = "Trying the key\u2026";
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    string problem = null;
                    try
                    {
                        problem = MovingCovers.SetKey(text);
                    }
                    catch (Exception x)
                    {
                        problem = x.Message;
                    }
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (problem == null)
                                        {
                                            DialogResult = DialogResult.OK;
                                            return;
                                        }
                                        save.Enabled = true;
                                        error.ForeColor = Color.FromArgb(255, 120, 120);
                                        error.Text = problem;
                                    }
                                )
                            )
                    );
                }
            );
        };
        Controls.Add(save);
        Controls.Add(cancel);
    }
}
