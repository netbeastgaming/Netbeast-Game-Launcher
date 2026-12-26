// Netbeast - downloading an Epic game without the Epic launcher, with your own Epic sign-in. Epic's file list (the "manifest") says which pieces make up which files:
// the pieces are downloaded side by side, checked, and written straight to their place. What's done is written down, so a pause, a restart or a lost connection costs nothing.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class EpicPlan
{
    public class Use
    {
        public int File,
            From,
            Count;
        public long At;
    } // where a piece goes

    public class Chunk
    {
        public string Guid,
            Path;
        public byte[] Sha;
        public readonly List<Use> Uses = new List<Use>();
    }

    public class Item
    {
        public string Name;
        public byte[] Sha;
        public long Size;
        public string[] Tags;
    }

    public string App = "",
        Version = "",
        Exe = "",
        Command = "",
        PrereqPath = "",
        PrereqArgs = "";
    public List<string> PrereqIds = new List<string>();
    public List<Item> Files = new List<Item>();
    public List<Chunk> Chunks = new List<Chunk>();

    // Voices in languages other than yours and English: tens of GB in some games, so only when asked for
    static readonly string mine = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();

    public static bool Foreign(Item f)
    {
        return f.Tags.Length > 0
            && f.Tags.All(t =>
            {
                var m = Regex.Match(t.ToLowerInvariant(), "^(?:voice|audio|lang|language)_([a-z]{2})(?:_[a-z]{2})?$");
                return m.Success && m.Groups[1].Value != "en" && m.Groups[1].Value != mine;
            });
    }

    public static EpicPlan Read(byte[] b)
    {
        var p =
            b.Length > 41 && BitConverter.ToUInt32(b, 0) == 0x44BEC00C ? Binary(b)
            : b.Length > 0 && b[0] == 0 ? AmazonList.Read(b)
            : Text(b); // (Amazon's begins with a small number)
        foreach (var f in p.Files)
            if (f.Name == "" || Path.IsPathRooted(f.Name) || f.Name.Contains(":") || f.Name.Split('/', '\\').Any(x => x == ".." || x == ""))
                throw new Exception("The file list has a name that isn't safe to write.");
        return p;
    }

    void Join(Dictionary<string, Chunk> all, int file, IEnumerable<Tuple<string, int, int>> parts)
    {
        long at = 0;
        foreach (var x in parts)
        {
            Chunk c;
            if (!all.TryGetValue(x.Item1, out c))
                throw new Exception("Epic's file list is incomplete.");
            if (c.Uses.Count == 0)
                Chunks.Add(c);
            c.Uses.Add(
                new Use
                {
                    File = file,
                    At = at,
                    From = x.Item2,
                    Count = x.Item3,
                }
            );
            at += x.Item3;
        }
        Files[file].Size = at;
    }

    static string Dir(int version)
    {
        return version >= 15 ? "ChunksV4"
            : version >= 6 ? "ChunksV3"
            : version >= 3 ? "ChunksV2"
            : "Chunks";
    }

    static string PathOf(int version, int group, ulong hash, string guid)
    {
        return Dir(version) + "/" + group.ToString("00") + "/" + hash.ToString("X16") + "_" + guid + ".chunk";
    }

    static EpicPlan Binary(byte[] b)
    {
        int size = BitConverter.ToInt32(b, 4),
            raw = BitConverter.ToInt32(b, 8),
            stored = b[36],
            version = BitConverter.ToInt32(b, 37);
        if ((stored & 2) != 0)
            throw new NotSupportedException("Epic keeps this game's file list locked, so only its own launcher can install it.");
        byte[] d;
        if ((stored & 1) == 0)
            d = b.Skip(size).ToArray();
        else
            using (var z = new DeflateStream(new MemoryStream(b, size + 2, b.Length - size - 2), CompressionMode.Decompress))
            {
                d = new byte[raw];
                int n = 0,
                    r;
                while (n < raw && (r = z.Read(d, n, raw - n)) > 0)
                    n += r;
                if (n < raw)
                    throw new Exception("Epic's file list was cut short.");
            }
        var p = new EpicPlan();
        var s = new MemoryStream(d);
        using (var r = new BinaryReader(s))
        {
            int meta = r.ReadInt32();
            r.ReadByte();
            r.ReadUInt32();
            r.ReadByte();
            r.ReadUInt32();
            p.App = EpicManifest.Text(r);
            p.Version = EpicManifest.Text(r);
            p.Exe = EpicManifest.Text(r);
            p.Command = EpicManifest.Text(r);
            int ids = r.ReadInt32();
            for (int i = 0; i < ids; i++)
                p.PrereqIds.Add(EpicManifest.Text(r));
            EpicManifest.Text(r);
            p.PrereqPath = EpicManifest.Text(r);
            p.PrereqArgs = EpicManifest.Text(r);
            s.Position = meta;
            int list = r.ReadInt32();
            r.ReadByte();
            int count = r.ReadInt32();
            var guid = new string[count];
            for (int i = 0; i < count; i++)
                guid[i] = Guid(r);
            var hash = new ulong[count];
            for (int i = 0; i < count; i++)
                hash[i] = r.ReadUInt64();
            var sha = new byte[count][];
            for (int i = 0; i < count; i++)
                sha[i] = r.ReadBytes(20);
            var group = r.ReadBytes(count);
            var all = new Dictionary<string, Chunk>(count);
            for (int i = 0; i < count; i++)
                all[guid[i]] = new Chunk
                {
                    Guid = guid[i],
                    Sha = sha[i],
                    Path = PathOf(version, group[i], hash[i], guid[i]),
                };
            s.Position = meta + list + 5;
            count = r.ReadInt32();
            for (int i = 0; i < count; i++)
                p.Files.Add(new Item { Name = EpicManifest.Text(r) });
            for (int i = 0; i < count; i++)
                EpicManifest.Text(r);
            for (int i = 0; i < count; i++)
                p.Files[i].Sha = r.ReadBytes(20);
            s.Position += count;
            for (int i = 0; i < count; i++)
            {
                var t = new string[r.ReadInt32()];
                for (int k = 0; k < t.Length; k++)
                    t[k] = EpicManifest.Text(r);
                p.Files[i].Tags = t.Where(x => x != "").ToArray();
            }
            for (int i = 0; i < count; i++)
            {
                var parts = new Tuple<string, int, int>[r.ReadInt32()];
                for (int k = 0; k < parts.Length; k++)
                {
                    long at = s.Position;
                    int len = r.ReadInt32();
                    var g = Guid(r);
                    int from = r.ReadInt32(),
                        n = r.ReadInt32();
                    parts[k] = Tuple.Create(g, from, n);
                    s.Position = at + len;
                }
                p.Join(all, i, parts);
            }
        }
        return p;
    }

    static string Guid(BinaryReader r)
    {
        return r.ReadUInt32().ToString("X8")
            + r.ReadUInt32().ToString("X8")
            + r.ReadUInt32().ToString("X8")
            + r.ReadUInt32().ToString("X8");
    }

    // Older games: the same as text, with numbers written as three digits for each byte
    static ulong Num(object o)
    {
        var t = o as string ?? "";
        ulong v = 0;
        for (int i = 0; i + 3 <= t.Length && i < 24; i += 3)
            v |= (ulong)byte.Parse(t.Substring(i, 3)) << (i / 3 * 8);
        return v;
    }

    static byte[] Bytes(string t)
    {
        var o = new byte[t.Length / 3];
        for (int i = 0; i < o.Length; i++)
            o[i] = byte.Parse(t.Substring(i * 3, 3));
        return o;
    }

    static byte[] Hex(string t)
    {
        var o = new byte[t.Length / 2];
        for (int i = 0; i < o.Length; i++)
            o[i] = Convert.ToByte(t.Substring(i * 2, 2), 16);
        return o;
    }

    static EpicPlan Text(byte[] b)
    {
        var j = Json.Parse(Encoding.UTF8.GetString(b)) as Dictionary<string, object>;
        if (j == null)
            throw new Exception("Epic sent a file list Netbeast can't read.");
        Func<Dictionary<string, object>, string, object> at = (d, k) =>
        {
            object v;
            return d != null && d.TryGetValue(k, out v) ? v : null;
        };
        Func<string, string> text = k => at(j, k) as string ?? "";
        var p = new EpicPlan
        {
            App = text("AppNameString"),
            Version = text("BuildVersionString"),
            Exe = text("LaunchExeString"),
            Command = text("LaunchCommand"),
            PrereqPath = text("PrereqPath"),
            PrereqArgs = text("PrereqArgs"),
        };
        foreach (var x in at(j, "PrereqIds") as List<object> ?? new List<object>())
            p.PrereqIds.Add(x as string ?? "");
        int version = (int)Num(at(j, "ManifestFileVersion"));
        var all = new Dictionary<string, Chunk>();
        var sha = at(j, "ChunkShaList") as Dictionary<string, object>;
        var group = at(j, "DataGroupList") as Dictionary<string, object>;
        foreach (var c in at(j, "ChunkHashList") as Dictionary<string, object> ?? new Dictionary<string, object>())
        {
            var h = at(sha, c.Key) as string;
            all[c.Key] = new Chunk
            {
                Guid = c.Key,
                Sha = string.IsNullOrEmpty(h) ? null : Hex(h),
                Path = PathOf(version, (int)Num(at(group, c.Key)), Num(c.Value), c.Key),
            };
        }
        foreach (var x in at(j, "FileManifestList") as List<object> ?? new List<object>())
        {
            var f = x as Dictionary<string, object>;
            p.Files.Add(
                new Item
                {
                    Name = at(f, "Filename") as string ?? "",
                    Sha = Bytes(at(f, "FileHash") as string ?? ""),
                    Tags = (at(f, "InstallTags") as List<object> ?? new List<object>())
                        .Select(t => t as string ?? "")
                        .Where(t => t != "")
                        .ToArray(),
                }
            );
            p.Join(
                all,
                p.Files.Count - 1,
                (at(f, "FileChunkParts") as List<object> ?? new List<object>()).Select(o =>
                {
                    var d = o as Dictionary<string, object>;
                    return Tuple.Create(at(d, "Guid") as string ?? "", (int)Num(at(d, "Offset")), (int)Num(at(d, "Size")));
                })
            );
        }
        if (p.Files.Count == 0)
            throw new Exception("Epic sent an empty file list.");
        return p;
    }
}

// What a download tells the outside, whoever it's from
abstract class Fetch
{
    public long Total,
        Got,
        Wire,
        Checked;
    public string Phase = "";
    public volatile string Held; // Got: written into place. Wire: what came over the internet, for the speed
    public abstract bool Offline { get; }
    public abstract bool Run(); // Run: false when it was stopped (paused); goes on from there next time
}

class EpicDownload : Fetch
{
    readonly EpicPlan plan;
    readonly string folder,
        log;
    readonly List<string> bases;
    readonly Func<bool> stop;
    readonly bool[] skip,
        good,
        done;
    readonly HashSet<string> made = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public override bool Offline
    {
        get { return lost && DateTime.UtcNow.Ticks - Interlocked.Read(ref fine) > 8 * TimeSpan.TicksPerSecond; }
    } // nothing came through for a while: one lost piece isn't "offline"
    volatile bool lost;
    long fine = DateTime.UtcNow.Ticks;
    Exception failed;
    int next;

    public EpicDownload(EpicPlan p, string folder, string log, List<string> bases, bool foreign, Func<bool> stop)
    {
        plan = p;
        this.folder = folder;
        this.log = log;
        this.bases = bases;
        this.stop = stop;
        skip = p.Files.Select(f => !foreign && EpicPlan.Foreign(f)).ToArray();
        good = new bool[p.Files.Count];
        done = new bool[p.Chunks.Count];
    }

    string At(int i)
    {
        return Path.Combine(folder, plan.Files[i].Name.Replace('/', Path.DirectorySeparatorChar));
    }

    bool Needed(EpicPlan.Use u)
    {
        return !skip[u.File] && !good[u.File];
    }

    public override bool Run()
    {
        for (int i = 0; i < plan.Files.Count; i++)
            if (!skip[i])
            {
                Total += plan.Files[i].Size;
                if (At(i).Length > 255)
                    throw new Exception("That folder's name is too long for this game's files. Pick a shorter place, like D:\\Games.");
            }
        bool again = Before();
        if (!again && !Existing())
            return false;
        Room();
        using (var w = new StreamWriter(new FileStream(log, FileMode.Append, FileAccess.Write, FileShare.Read)))
        {
            if (!again)
            {
                w.WriteLine("M " + plan.Version);
                for (int i = 0; i < good.Length; i++)
                    if (good[i])
                        w.WriteLine("F " + i);
                w.Flush();
            }
            for (int round = 0; round < 4; round++)
            {
                if (!Fetch(w))
                    return false;
                int bad = Check(w);
                if (bad < 0)
                    return false;
                if (bad == 0)
                    return true; // a damaged file: only its pieces are downloaded again
            }
        }
        throw new Exception("Some files keep coming out damaged. Check the drive, then try again.");
    }

    bool Before()
    {
        if (!File.Exists(log))
            return false;
        var l = File.ReadAllLines(log);
        if (l.Length == 0 || l[0] != "M " + plan.Version)
        {
            File.Delete(log);
            return false;
        }
        foreach (var x in l.Skip(1))
        {
            int n;
            if (x.Length < 3 || !int.TryParse(x.Substring(2), out n) || n < 0)
                continue;
            if (x[0] == 'F' && n < good.Length)
                good[n] = true;
            else if (x[0] == 'C' && n < done.Length)
                done[n] = true;
            else if (x[0] == 'U' && n < done.Length)
                done[n] = false;
        }
        for (int i = 0; i < good.Length; i++)
            if (good[i] && !skip[i])
                Got += plan.Files[i].Size;
        for (int i = 0; i < done.Length; i++)
            if (done[i])
                foreach (var u in plan.Chunks[i].Uses)
                    if (Needed(u))
                        Got += u.Count;
        return true;
    }

    // Files that are there already (from before, or an older version) are kept when they're the right ones
    bool Existing()
    {
        if (!Directory.Exists(folder))
            return true;
        Phase = "Looking at the files already there";
        for (int i = 0; i < good.Length; i++)
        {
            if (stop())
                return false;
            var f = new FileInfo(At(i));
            if (skip[i] || !f.Exists || f.Length != plan.Files[i].Size)
                continue;
            if (Same(i))
            {
                good[i] = true;
                Got += f.Length;
            }
        }
        return !stop();
    }

    bool Same(int i)
    {
        try
        {
            using (var sha = SHA1.Create())
            using (var s = new FileStream(At(i), FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20, FileOptions.SequentialScan))
            {
                var b = new byte[1 << 20];
                int n;
                while ((n = s.Read(b, 0, b.Length)) > 0)
                {
                    if (!Traffic.Rest(stop, h => Held = h))
                        return false;
                    sha.TransformBlock(b, 0, n, b, 0);
                }
                sha.TransformFinalBlock(b, 0, 0);
                return sha.Hash.SequenceEqual(plan.Files[i].Sha);
            }
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    void Room()
    {
        long need = 0,
            free = long.MaxValue;
        for (int i = 0; i < good.Length; i++)
            if (!skip[i] && !good[i])
            {
                var f = new FileInfo(At(i));
                need += Math.Max(0, plan.Files[i].Size - (f.Exists ? f.Length : 0));
            }
        long at = Storage.FreeAt(folder);
        if (at > 0)
            free = at;
        if (need > 0 && free < need + 500000000L)
            throw new Exception(
                "There isn't enough room on "
                    + Path.GetPathRoot(Path.GetFullPath(folder)).TrimEnd('\\')
                    + ": it needs "
                    + Storage.Size(need)
                    + " and has "
                    + Storage.Size(free)
                    + "."
            );
    }

    // ---------- downloading ----------
    class Open
    {
        public FileStream S;
        public int Users;
        public long Used;
    }

    readonly Dictionary<int, Open> open = new Dictionary<int, Open>();
    long clock;

    void Write(int file, byte[] b, int from, int count, long at)
    {
        Open o;
        lock (open)
        {
            if (!open.TryGetValue(file, out o))
            {
                if (open.Count >= 48)
                {
                    var old = open.Where(k => k.Value.Users == 0).OrderBy(k => k.Value.Used).Take(8).ToList();
                    foreach (var k in old)
                    {
                        k.Value.S.Dispose();
                        open.Remove(k.Key);
                    }
                }
                var path = At(file);
                var dir = Path.GetDirectoryName(path);
                if (made.Add(dir))
                    Directory.CreateDirectory(dir);
                if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(path, FileAttributes.Normal);
                open[file] = o = new Open { S = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, 4096) };
            }
            o.Users++;
            o.Used = ++clock;
        }
        try
        {
            lock (o)
            {
                o.S.Position = at;
                o.S.Write(b, from, count);
            }
        }
        finally
        {
            lock (open)
                o.Users--;
        }
    }

    void CloseAll()
    {
        lock (open)
        {
            foreach (var o in open.Values)
                o.S.Dispose();
            open.Clear();
        }
    }

    bool Fetch(StreamWriter w)
    {
        Phase = "Downloading";
        next = 0;
        failed = null;
        Program.Try(() =>
        {
            if (ServicePointManager.DefaultConnectionLimit < 24)
                ServicePointManager.DefaultConnectionLimit = 24;
            ServicePointManager.Expect100Continue = false;
        });
        var t = new Thread[10];
        for (int i = 0; i < t.Length; i++)
        {
            t[i] = new Thread(() => Work(w)) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            t[i].Start();
        }
        foreach (var x in t)
            x.Join();
        lost = false;
        try
        {
            lock (open)
                foreach (var o in open.Values)
                    o.S.Flush(true);
        }
        finally
        {
            CloseAll();
        }
        lock (w)
            w.Flush();
        if (failed != null)
            throw failed;
        return !stop();
    }

    void Work(StreamWriter w)
    {
        try
        {
            while (failed == null && !stop())
            {
                if (!Traffic.Rest(stop, s => Held = s))
                    return;
                int i = Interlocked.Increment(ref next) - 1;
                if (i >= done.Length)
                    return;
                var c = plan.Chunks[i];
                if (done[i] || !c.Uses.Any(Needed))
                    continue;
                var data = Get(c);
                if (data == null)
                    return;
                foreach (var u in c.Uses)
                    if (Needed(u))
                    {
                        if (u.From < 0 || u.From + (long)u.Count > data.Length)
                            throw new Exception("A piece from Epic was too short.");
                        Write(u.File, data, u.From, u.Count, u.At);
                        Interlocked.Add(ref Got, u.Count);
                    }
                lock (w)
                {
                    done[i] = true;
                    w.WriteLine("C " + i);
                    if (i % 64 == 0)
                        w.Flush();
                }
            }
        }
        catch (Exception x)
        {
            if (failed == null)
                failed = x;
        }
    }

    readonly Dictionary<string, int> refused = new Dictionary<string, int>();

    // One piece. Tries Epic's servers in turn; a lost connection is waited out for 10 minutes. Null: stopped
    byte[] Get(EpicPlan.Chunk c)
    {
        Exception last = null;
        string[] order = null;
        var until = DateTime.UtcNow.AddMinutes(10);
        for (int n = 0; ; n++)
        {
            if (stop() || failed != null)
                return null;
            if (n % bases.Count == 0)
                lock (bases)
                    order = bases
                        .OrderBy(x =>
                        {
                            int f;
                            return refused.TryGetValue(x, out f) ? f : 0;
                        })
                        .ToArray(); // the servers that work first
            var b = order[n % order.Length];
            int q = b.IndexOf('?');
            var url = (q < 0 ? b : b.Substring(0, q)) + "/" + c.Path + (q < 0 ? "" : b.Substring(q));
            try
            {
                var d = Unpack(Bytes(url), c);
                lost = false;
                Interlocked.Exchange(ref fine, DateTime.UtcNow.Ticks);
                return d;
            }
            catch (WebException x)
            {
                last = x;
                var r = x.Response as HttpWebResponse;
                if (r == null)
                    lost = true;
                else
                {
                    r.Close();
                    lock (bases)
                    {
                        int f;
                        refused.TryGetValue(b, out f);
                        refused[b] = f + 1;
                    }
                    if (n >= bases.Count * 5)
                        break;
                }
            }
            catch (InvalidDataException x)
            {
                last = x;
                if (n >= bases.Count * 5)
                    break;
            }
            catch (IOException x)
            {
                last = x;
                lost = true;
            } // cut off halfway
            if (DateTime.UtcNow > until)
                break;
            if (n >= bases.Count - 1)
                for (int k = 0; k < Math.Min(40, 4 * (n - bases.Count + 2)); k++)
                {
                    if (stop() || failed != null)
                        return null;
                    Thread.Sleep(250);
                }
        }
        throw new Exception(
            lost
                ? "The connection to Epic was lost. Press Resume to go on from here."
                : "Epic's servers didn't hand over a piece of the game (" + last.Message + ")."
        );
    }

    byte[] Bytes(string url)
    {
        var q = (HttpWebRequest)WebRequest.Create(url);
        q.UserAgent = EpicAccount.Agent;
        q.Timeout = 30000;
        q.ReadWriteTimeout = 30000;
        using (var a = q.GetResponse())
        using (var s = a.GetResponseStream())
        using (var m = new MemoryStream((int)Math.Max(0, Math.Min(a.ContentLength, 8000000))))
        {
            var b = new byte[65536];
            int n;
            while ((n = s.Read(b, 0, b.Length)) > 0)
            {
                m.Write(b, 0, n);
                Interlocked.Add(ref Wire, n);
                if (stop())
                    break;
                Traffic.Take(n);
            }
            if (a.ContentLength > 0 && m.Length < a.ContentLength)
                throw new InvalidDataException("cut short");
            return m.ToArray();
        }
    }

    internal static byte[] Unpack(byte[] b, EpicPlan.Chunk c)
    {
        if (b.Length < 41 || BitConverter.ToUInt32(b, 0) != 0xB1FE3AA2)
            throw new InvalidDataException("not a piece of a game");
        int head = BitConverter.ToInt32(b, 8),
            stored = b[40];
        if (head < 41 || head > b.Length || (stored & 2) != 0)
            throw new InvalidDataException("locked piece");
        byte[] d;
        if ((stored & 1) == 0)
        {
            d = new byte[b.Length - head];
            Buffer.BlockCopy(b, head, d, 0, d.Length);
        }
        else
            using (var z = new DeflateStream(new MemoryStream(b, head + 2, b.Length - head - 2), CompressionMode.Decompress))
            using (var m = new MemoryStream(1 << 20))
            {
                z.CopyTo(m);
                d = m.Length == m.Capacity ? m.GetBuffer() : m.ToArray();
            }
        if (c.Sha != null)
            using (var sha = SHA1.Create())
                if (!sha.ComputeHash(d).SequenceEqual(c.Sha))
                    throw new InvalidDataException("damaged on the way");
        return d;
    }

    // ---------- every file is read back once ----------
    int Check(StreamWriter w)
    {
        Phase = "Checking the files";
        Checked = 0;
        int bad = 0;
        for (int i = 0; i < good.Length; i++)
        {
            if (skip[i])
                continue;
            if (good[i])
            {
                Checked += plan.Files[i].Size;
                continue;
            }
            if (stop())
                return -1;
            var path = At(i);
            if (plan.Files[i].Size == 0 && !File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, new byte[0]);
            }
            if (File.Exists(path) && new FileInfo(path).Length > plan.Files[i].Size)
                using (var s = new FileStream(path, FileMode.Open, FileAccess.Write))
                    s.SetLength(plan.Files[i].Size); // it was longer in an older version
            if (Same(i))
            {
                good[i] = true;
                w.WriteLine("F " + i);
                Checked += plan.Files[i].Size;
                continue;
            }
            if (stop())
                return -1;
            bad++;
            for (int k = 0; k < done.Length; k++)
                if (done[k] && plan.Chunks[k].Uses.Any(u => u.File == i))
                {
                    done[k] = false;
                    w.WriteLine("U " + k);
                    foreach (var u in plan.Chunks[k].Uses)
                        if (Needed(u))
                            Got -= u.Count;
                }
        }
        w.Flush();
        return bad;
    }
}
