// Netbeast - Epic's and GOG's cloud saves, for games Netbeast starts without their launcher. Off until you turn it on. Two rules: a save is always copied before
// it's changed, here or in the cloud, and when both this PC and the cloud have something new, you're asked.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// A save as Epic keeps it: a list (the "manifest") and the pieces it's made of, 1 MB each
static class EpicSavePack
{
    const int Piece = 1 << 20;
    static readonly ulong[] roll = Enumerable
        .Range(0, 256)
        .Select(i =>
        {
            ulong v = (ulong)i;
            for (int k = 0; k < 8; k++)
                v = (v & 1) != 0 ? (v >> 1) ^ 0xC96C5795D7870F42UL : v >> 1;
            return v;
        })
        .ToArray();
    static readonly uint[] crc = Enumerable
        .Range(0, 256)
        .Select(i =>
        {
            uint v = (uint)i;
            for (int k = 0; k < 8; k++)
                v = (v & 1) != 0 ? (v >> 1) ^ 0xEDB88320u : v >> 1;
            return v;
        })
        .ToArray();

    static byte[] Zip(byte[] d)
    {
        using (var m = new MemoryStream())
        {
            m.WriteByte(0x78);
            m.WriteByte(0x9C);
            using (var z = new DeflateStream(m, CompressionMode.Compress, true))
                z.Write(d, 0, d.Length);
            uint a = 1,
                b = 0;
            foreach (var x in d)
            {
                a = (a + x) % 65521;
                b = (b + a) % 65521;
            }
            m.WriteByte((byte)(b >> 8));
            m.WriteByte((byte)b);
            m.WriteByte((byte)(a >> 8));
            m.WriteByte((byte)a);
            return m.ToArray();
        }
    }

    static void Text(BinaryWriter w, string s)
    {
        if (string.IsNullOrEmpty(s))
        {
            w.Write(0);
            return;
        }
        if (s.All(c => c < 128))
        {
            w.Write(s.Length + 1);
            w.Write(Encoding.ASCII.GetBytes(s));
            w.Write((byte)0);
        }
        else
        {
            w.Write(-(s.Length + 1));
            w.Write(Encoding.Unicode.GetBytes(s));
            w.Write((short)0);
        }
    }

    // A part of the list, with its length in front
    static byte[] Part(Action<BinaryWriter> fill)
    {
        using (var m = new MemoryStream())
        using (var w = new BinaryWriter(m))
        {
            w.Write(0);
            fill(w);
            w.Flush();
            var b = m.ToArray();
            BitConverter.GetBytes(b.Length).CopyTo(b, 0);
            return b;
        }
    }

    class Bit
    {
        public uint[] Id;
        public byte[] Data,
            Sha,
            Stored;
        public int Size;
        public ulong Hash;
        public byte Group;
    }

    static string Hex(uint[] id)
    {
        return string.Concat(id.Select(x => x.ToString("X8")).ToArray());
    }

    // name -> contents, the way Epic wants it uploaded: its file name -> bytes. The list comes last
    public static List<KeyValuePair<string, byte[]>> Make(
        string app,
        string account,
        string folderRule,
        DateTime when,
        SortedDictionary<string, byte[]> files
    )
    {
        var bits = new List<Bit>();
        Bit now = null;
        var uses = new List<List<int[]>>();
        int at = 0; // uses: piece, from, count
        foreach (var f in files)
        {
            var u = new List<int[]>();
            int done = 0;
            while (done < f.Value.Length)
            {
                if (now == null)
                {
                    var g = new byte[16];
                    using (var r = new RNGCryptoServiceProvider())
                        r.GetBytes(g);
                    now = new Bit
                    {
                        Id = Enumerable.Range(0, 4).Select(i => BitConverter.ToUInt32(g, i * 4)).ToArray(),
                        Data = new byte[Piece],
                    };
                    bits.Add(now);
                    at = 0;
                }
                int n = Math.Min(f.Value.Length - done, Piece - at);
                Buffer.BlockCopy(f.Value, done, now.Data, at, n);
                u.Add(new[] { bits.Count - 1, at, n });
                done += n;
                at += n;
                if (at == Piece)
                    now = null;
            }
            uses.Add(u);
        }
        var o = new List<KeyValuePair<string, byte[]>>();
        foreach (var b in bits)
        {
            ulong h = 0;
            foreach (var x in b.Data)
                h = ((h << 1) | (h >> 63)) ^ roll[x];
            b.Hash = h;
            using (var s = SHA1.Create())
                b.Sha = s.ComputeHash(b.Data);
            uint c = 0xFFFFFFFF;
            foreach (var part in b.Id)
            foreach (var x in BitConverter.GetBytes(part))
                c = crc[(c ^ x) & 255] ^ (c >> 8);
            b.Group = (byte)((c ^ 0xFFFFFFFF) % 100);
            var zip = Zip(b.Data);
            using (var m = new MemoryStream())
            using (var w = new BinaryWriter(m))
            {
                w.Write(0xB1FE3AA2u);
                w.Write(3);
                w.Write(66);
                w.Write(zip.Length);
                foreach (var x in b.Id)
                    w.Write(x);
                w.Write(b.Hash);
                w.Write((byte)1);
                w.Write(b.Sha);
                w.Write((byte)3);
                w.Write(Piece);
                w.Write(zip);
                w.Flush();
                b.Stored = m.ToArray();
            }
            o.Add(
                new KeyValuePair<string, byte[]>(
                    "ChunksV4/" + b.Group.ToString("00") + "/" + b.Hash.ToString("X16") + "_" + Hex(b.Id) + ".chunk",
                    b.Stored
                )
            );
            b.Size = b.Stored.Length;
            b.Data = b.Stored = null;
        }
        var name = when.ToString("yyyy.MM.dd-HH.mm.ss", CultureInfo.InvariantCulture);
        var list = files.ToList();
        var raw = Part(w =>
            {
                w.Write((byte)0);
                w.Write(18);
                w.Write((byte)0);
                w.Write(0);
                Text(w, app + account);
                Text(w, name);
                w.Write(0);
                w.Write(0);
                w.Write(0);
                w.Write(0);
                w.Write(0);
                w.Write(0);
            })
            .Concat(
                Part(w =>
                {
                    w.Write((byte)0);
                    w.Write(bits.Count);
                    foreach (var b in bits)
                    foreach (var x in b.Id)
                        w.Write(x);
                    foreach (var b in bits)
                        w.Write(b.Hash);
                    foreach (var b in bits)
                        w.Write(b.Sha);
                    foreach (var b in bits)
                        w.Write(b.Group);
                    foreach (var b in bits)
                        w.Write(Piece);
                    foreach (var b in bits)
                        w.Write((long)b.Size);
                })
            )
            .Concat(
                Part(w =>
                {
                    w.Write((byte)0);
                    w.Write(list.Count);
                    foreach (var f in list)
                        Text(w, f.Key);
                    foreach (var f in list)
                        w.Write(0);
                    using (var s = SHA1.Create())
                        foreach (var f in list)
                            w.Write(s.ComputeHash(f.Value));
                    foreach (var f in list)
                        w.Write((byte)0);
                    foreach (var f in list)
                        w.Write(0);
                    foreach (var u in uses)
                    {
                        w.Write(u.Count);
                        foreach (var p in u)
                        {
                            w.Write(28);
                            foreach (var x in bits[p[0]].Id)
                                w.Write(x);
                            w.Write(p[1]);
                            w.Write(p[2]);
                        }
                    }
                })
            )
            .Concat(
                Part(w =>
                {
                    w.Write((byte)0);
                    w.Write(1);
                    Text(w, "CloudSaveFolder");
                    Text(w, folderRule);
                })
            )
            .ToArray();
        var packed = Zip(raw);
        using (var m = new MemoryStream())
        using (var w = new BinaryWriter(m))
        {
            w.Write(0x44BEC00Cu);
            w.Write(41);
            w.Write(raw.Length);
            w.Write(packed.Length);
            using (var s = SHA1.Create())
                w.Write(s.ComputeHash(raw));
            w.Write((byte)1);
            w.Write(18);
            w.Write(packed);
            w.Flush();
            o.Add(new KeyValuePair<string, byte[]>("manifests/" + name + ".manifest", m.ToArray()));
        }
        return o;
    }

    // And back: piece(path) gets one piece. Every file is checked
    public static SortedDictionary<string, byte[]> Open(byte[] manifest, Func<string, byte[]> piece)
    {
        var p = EpicPlan.Read(manifest);
        if (p.Files.Sum(f => f.Size) > StoreSaves.Most)
            throw new Exception("That save is too big.");
        var o = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var data = p.Files.Select(f => new byte[f.Size]).ToArray();
        foreach (var c in p.Chunks)
        {
            var d = EpicDownload.Unpack(piece(c.Path), c);
            foreach (var u in c.Uses)
            {
                if (u.From < 0 || u.From + (long)u.Count > d.Length)
                    throw new InvalidDataException("A piece of the save is too short.");
                Buffer.BlockCopy(d, u.From, data[u.File], (int)u.At, u.Count);
            }
        }
        using (var s = SHA1.Create())
            for (int i = 0; i < data.Length; i++)
            {
                if (p.Files[i].Sha != null && p.Files[i].Sha.Length == 20 && !s.ComputeHash(data[i]).SequenceEqual(p.Files[i].Sha))
                    throw new InvalidDataException("A file in the save is damaged.");
                o[p.Files[i].Name.Replace('\\', '/')] = data[i];
            }
        return o;
    }
}

static class StoreSaves
{
    public const long Most = 300L << 20;

    public enum Pick
    {
        Cloud,
        Pc,
        NoSync,
        Cancel,
    }

    public class Rules
    {
        public string Folder = "";
        public string[] Only = new string[0],
            Not = new string[0];
    }

    public class Local
    {
        public SortedDictionary<string, byte[]> Files = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DateTime> Times = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        public DateTime Newest = DateTime.MinValue;
        public string Print
        {
            get { return StoreSaves.Print(Files); }
        }
    }

    public class Cloud
    {
        public string Name;
        public DateTime When;
        public string Prefix;
        public Dictionary<string, string> Links;
        public Dictionary<string, DateTime> Times = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
    }

    // A game's save folders here, and its place in the store's cloud. Save folder names start with their key ("" when there's only one)
    public abstract class Side
    {
        public Game G;
        public string Account = "";
        public Rules R = new Rules();
        public SortedDictionary<string, string> Roots = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public abstract Cloud Newest();
        public abstract SortedDictionary<string, byte[]> Get(Cloud c);
        public abstract void Put(Local l, Cloud before);
        public abstract bool History { get; } // does the store keep the older ones itself?

        public string At(string name)
        {
            var k = Roots
                .Keys.Where(x => name.StartsWith(x, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Length)
                .FirstOrDefault();
            if (k == null)
                throw new Exception("The cloud save has a file Netbeast has no place for (" + name + ").");
            return Path.Combine(Roots[k], name.Substring(k.Length).Replace('/', Path.DirectorySeparatorChar));
        }
    }

    public static event Action<string> Said; // for the status line

    static void Say(string s)
    {
        Log(s);
        var h = Said;
        if (h != null)
            Program.Try(() => h(s));
    }

    static void Log(string s)
    {
        if (s != "")
            Program.Log("cloud-saves.log", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s);
    }

    public static bool On(Game g)
    {
        if (
            !Settings.StoreSaves
            || Program.Linux
            || g == null
            || g.NotInstalled
            || string.IsNullOrEmpty(g.AppId)
            || (g.Target ?? "").StartsWith("heroic://")
        )
            return false;
        return g.Store == "Epic"
            ? !string.IsNullOrEmpty(g.EpicItem) && EpicAccount.SignedIn
            : g.Store == "GOG" && !string.IsNullOrEmpty(g.Folder) && GogAccount.SignedIn;
    }

    // Null: this game has no cloud saves, or they're somewhere Netbeast leaves alone
    static Side For(Game g)
    {
        string why = null;
        var s = g.Store == "Epic" ? EpicSide.For(g, out why) : GogSide.For(g, out why);
        if (s == null && why != null)
            Log(g.Name + ": " + why);
        return s;
    }

    // ---------- which files are the save ----------
    internal static Rules From(object item)
    {
        Func<string, string> at = k =>
            Convert.ToString(Json.At(item, "customAttributes." + k + ".value"), CultureInfo.InvariantCulture) ?? "";
        Func<string, string[]> list = k => at(k).Split(',').Select(x => x.Trim().Replace('\\', '/')).Where(x => x != "").ToArray();
        return new Rules
        {
            Folder = at("CloudSaveFolder").Trim(),
            Only = list("CloudIncludeList"),
            Not = list("CloudExcludeList"),
        };
    }

    // The folder on this PC. Null (with a reason) when it isn't known, or is so broad that other things could be in it
    public static string Folder(Rules r, string installed, string account, out string why)
    {
        return Folder(r, installed, account, null, out why);
    }

    public static string Folder(Rules r, string installed, string account, Dictionary<string, string> more, out string why)
    {
        why = null;
        Func<Environment.SpecialFolder, string> f = Environment.GetFolderPath;
        var home = f(Environment.SpecialFolder.UserProfile);
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "{installdir}", installed },
            { "{epicid}", account },
            { "{appdata}", f(Environment.SpecialFolder.LocalApplicationData) },
            { "{userdir}", f(Environment.SpecialFolder.MyDocuments) },
            { "{userprofile}", home },
            { "{usersavedgames}", Path.Combine(home, "Saved Games") },
        };
        if (more != null)
            foreach (var x in more)
                known[x.Key] = x.Value;
        var p = Regex
            .Replace(
                r.Folder,
                @"\{[^}]*\}",
                m =>
                {
                    string v;
                    return known.TryGetValue(m.Value, out v) && !string.IsNullOrEmpty(v) ? v : m.Value;
                }
            )
            .Replace('\\', '/');
        if (p.Contains("{") || p.Split('/').Contains(".."))
        {
            why = "Netbeast doesn't know where this game keeps its save (" + r.Folder + ").";
            return null;
        }
        try
        {
            p = Path.GetFullPath(p.Replace('/', Path.DirectorySeparatorChar)).TrimEnd(Path.DirectorySeparatorChar);
        }
        catch
        {
            why = "The save's folder isn't valid.";
            return null;
        }
        Func<string, string> tidy = x => string.IsNullOrEmpty(x) ? "" : Path.GetFullPath(x).TrimEnd(Path.DirectorySeparatorChar);
        bool shared =
            p == ""
            || Path.GetPathRoot(p).TrimEnd(Path.DirectorySeparatorChar) == p
            || new[]
            {
                home,
                known["{appdata}"],
                known["{userdir}"],
                known["{usersavedgames}"],
                f(Environment.SpecialFolder.ApplicationData),
                Path.Combine(home, "AppData", "LocalLow"),
                f(Environment.SpecialFolder.Desktop),
                f(Environment.SpecialFolder.Windows),
                f(Environment.SpecialFolder.ProgramFiles),
            }.Any(x =>
                tidy(x).Equals(p, StringComparison.OrdinalIgnoreCase)
                || (tidy(x) + Path.DirectorySeparatorChar).StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            );
        if (shared)
        {
            why = "This game's save is in a folder it shares with other things, so Netbeast leaves it alone.";
            return null;
        }
        if (tidy(installed).Equals(p, StringComparison.OrdinalIgnoreCase) && r.Only.Length == 0)
        {
            why = "This game keeps its save among its own files, so Netbeast leaves it alone.";
            return null;
        }
        return p;
    }

    // A folder ("saves/"), an ending (".sav") or a pattern ("*.dat")
    static bool Fits(string name, string[] patterns)
    {
        return patterns.Any(p =>
            (p.EndsWith("/") && name.StartsWith(p, StringComparison.OrdinalIgnoreCase))
            || name.EndsWith(p, StringComparison.OrdinalIgnoreCase)
            || Regex.IsMatch(name, "^" + Regex.Escape(p).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase)
        );
    }

    internal static bool Part(Rules r, string name)
    {
        return (r.Only.Length == 0 || Fits(name, r.Only)) && (r.Not.Length == 0 || !Fits(name, r.Not));
    }

    public static Local Scan(Side side)
    {
        var o = new Local();
        long all = 0;
        foreach (var root in side.Roots)
            Scan(o, root.Key, root.Value, side.R, ref all);
        return o;
    }

    static void Scan(Local o, string key, string folder, Rules r, ref long all)
    {
        if (!Directory.Exists(folder))
            return;
        var todo = new Stack<DirectoryInfo>();
        todo.Push(new DirectoryInfo(folder));
        while (todo.Count > 0)
        {
            var d = todo.Pop();
            foreach (var s in d.GetDirectories())
                if ((s.Attributes & FileAttributes.ReparsePoint) == 0)
                    todo.Push(s);
            foreach (var f in d.GetFiles())
            {
                var name = f.FullName.Substring(folder.Length).TrimStart(Path.DirectorySeparatorChar).Replace('\\', '/');
                if (!Part(r, name))
                    continue;
                all += f.Length;
                if (all > Most || o.Files.Count > 5000)
                    throw new Exception("This game's save folder is too big to sync (over 300 MB).");
                using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var b = new byte[s.Length];
                    int n = 0,
                        k;
                    while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0)
                        n += k;
                    if (n < b.Length)
                        throw new IOException("A save file changed while it was read.");
                    o.Files[key + name] = b;
                }
                o.Times[key + name] = f.LastWriteTimeUtc;
                if (f.LastWriteTimeUtc > o.Newest)
                    o.Newest = f.LastWriteTimeUtc;
            }
        }
    }

    internal static string Print(SortedDictionary<string, byte[]> files)
    {
        using (var s = SHA1.Create())
        {
            var t = new StringBuilder();
            foreach (var f in files)
                t.Append(f.Key.ToLowerInvariant())
                    .Append(' ')
                    .Append(f.Value.Length)
                    .Append(' ')
                    .Append(Convert.ToBase64String(s.ComputeHash(f.Value)))
                    .Append('\n');
            return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(t.ToString()))).Replace("-", "");
        }
    }

    // ---------- what was last the same here and there ----------
    static readonly object gate = new object();
    static string StateFile
    {
        get { return Path.Combine(Program.DataDir, "store-saves.txt"); }
    }

    internal static string[] Last(Game g, string account)
    {
        lock (gate)
            try
            {
                foreach (var l in File.ReadAllLines(StateFile))
                {
                    var p = l.Split('\t');
                    if (p.Length == 4 && p[0] == account && p[1] == g.AppId)
                        return new[] { p[2], p[3] };
                }
            }
            catch { }
        return null;
    }

    internal static void Same(Game g, string account, string cloud, string print)
    {
        lock (gate)
        {
            var all = new List<string>();
            try
            {
                all.AddRange(File.ReadAllLines(StateFile).Where(l => !l.StartsWith(account + "\t" + g.AppId + "\t")));
            }
            catch { }
            all.Add(string.Join("\t", new[] { account, g.AppId, cloud, print }));
            Directory.CreateDirectory(Program.DataDir);
            File.WriteAllLines(StateFile + ".new", all.ToArray());
            if (File.Exists(StateFile))
                File.Delete(StateFile);
            File.Move(StateFile + ".new", StateFile);
        }
    }

    // ---------- changing the save on this PC ----------
    public static string BackupsOf(Game g)
    {
        return Path.Combine(Saves.BackupRoot, "Before cloud sync", Regex.Replace(g.Name, "[\\\\/:*?\"<>|\\x00-\\x1F]", "_").Trim(' ', '.'));
    }

    internal static string Backup(Game g, Local l)
    {
        var to = Path.Combine(BackupsOf(g), DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss"));
        int n = 1;
        while (Directory.Exists(to))
            to = Path.Combine(BackupsOf(g), DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + " (" + ++n + ")");
        foreach (var f in l.Files)
        {
            var p = Path.Combine(to, f.Key.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllBytes(p, f.Value);
            if (!File.ReadAllBytes(p).SequenceEqual(f.Value))
                throw new IOException("The backup of your save couldn't be checked.");
        }
        Program.Try(() =>
        {
            foreach (var old in Directory.GetDirectories(BackupsOf(g)).OrderByDescending(x => x).Skip(15))
                Directory.Delete(old, true);
        });
        return to;
    }

    // The cloud's save in place of the one here. Backed up first; if anything goes wrong halfway, the old one is put back
    internal static void Apply(Side side, Local here, SortedDictionary<string, byte[]> files, Cloud from)
    {
        var g = side.G;
        var odd = files.Keys.FirstOrDefault(n =>
            n.Split('/')
                .Any(x =>
                    x == ".."
                    || x == ""
                    || x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    || x.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ) || n.Contains(":")
        );
        if (odd != null)
            throw new Exception("The cloud save has a file that doesn't belong in a save (" + odd + ").");
        if (files.Count == 0)
            throw new Exception("The cloud save is empty.");
        if (here.Files.Count > 0)
            Log(g.Name + ": backed up to " + Backup(g, here));
        Func<string, string> at = side.At;
        foreach (var n in files.Keys)
            at(n);
        Action<SortedDictionary<string, byte[]>, SortedDictionary<string, byte[]>, Dictionary<string, DateTime>, DateTime> put = (
            all,
            was,
            times,
            t
        ) =>
        {
            foreach (var f in all)
            {
                byte[] same;
                var p = at(f.Key);
                if (was.TryGetValue(f.Key, out same) && same.SequenceEqual(f.Value) && File.Exists(p))
                    continue;
                Outside.Real(Path.GetDirectoryName(p)); // Store edition: a save folder that isn't there yet is made for real
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                File.WriteAllBytes(p + ".nbnew", f.Value);
                if (File.Exists(p))
                {
                    File.SetAttributes(p, FileAttributes.Normal);
                    File.Delete(p);
                }
                File.Move(p + ".nbnew", p);
                DateTime own;
                File.SetLastWriteTimeUtc(p, times.TryGetValue(f.Key, out own) ? own : t);
            }
            foreach (var f in was.Keys)
                if (!all.ContainsKey(f) && File.Exists(at(f)))
                {
                    File.SetAttributes(at(f), FileAttributes.Normal);
                    File.Delete(at(f));
                }
        };
        try
        {
            put(files, here.Files, from.Times, from.When);
            Outside.Landed(files.Keys.Select(at)); // Store edition: checked from outside that the game can see them
            if (Print(Scan(side).Files) != Print(Only(files, side.R)))
                throw new IOException("The save didn't arrive whole.");
        }
        catch (Exception x)
        {
            Log(g.Name + ": " + x.Message + " Putting the old save back.");
            var now = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
                now[f.Key] = new byte[0];
            if (here.Files.Count > 0)
                put(here.Files, now, here.Times, DateTime.UtcNow);
            throw;
        }
    }

    static SortedDictionary<string, byte[]> Only(SortedDictionary<string, byte[]> f, Rules r)
    {
        var o = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in f)
            if (Part(r, x.Key))
                o[x.Key] = x.Value;
        return o;
    }

    // ---------- before and after playing ----------
    static readonly HashSet<string> skip = new HashSet<string>(); // not synced this time: you said so, or it couldn't be checked before the game started

    // False: don't start the game after all. ask: the PC's save and the cloud's are both new
    public static bool Before(Game g, Func<Game, Local, Cloud, Pick> ask)
    {
        if (!On(g))
            return true;
        lock (skip)
            skip.Remove(g.AppId);
        try
        {
            Say("Checking " + g.Name + "\u2019s cloud save\u2026");
            var side = For(g);
            if (side == null)
            {
                Say("");
                return true;
            }
            var cloud = side.Newest();
            if (cloud == null)
            {
                Say("");
                return true;
            }
            var last = Last(g, side.Account);
            var here = Scan(side);
            if (last != null && last[0] == cloud.Name && here.Files.Count > 0)
            {
                Say("");
                return true;
            } // nothing new there. (With no save here at all, the game was installed again: it gets its save back)
            var there = Only(side.Get(cloud), side.R);
            if (there.Count == 0)
            {
                Say("");
                return true;
            }
            if (Print(there) == here.Print)
            {
                Same(g, side.Account, cloud.Name, here.Print);
                Say("");
                return true;
            }
            bool changedHere = here.Files.Count > 0 && (last == null || last[1] != here.Print);
            if (changedHere)
                switch (ask(g, here, cloud))
                {
                    case Pick.Cancel:
                        Say("");
                        return false;
                    case Pick.NoSync:
                        lock (skip)
                            skip.Add(g.AppId);
                        Log(g.Name + ": started without syncing, by choice");
                        Say("");
                        return true;
                    case Pick.Pc:
                        Same(g, side.Account, cloud.Name, "keep");
                        Log(g.Name + ": this PC's save is kept, by choice");
                        Keep(g, there);
                        Say("");
                        return true; // goes to the cloud after playing, on top of the one that's there
                }
            Apply(side, here, there, cloud);
            Same(g, side.Account, cloud.Name, Scan(side).Print);
            Say("Got " + g.Name + "\u2019s newer save from the cloud.");
            return true;
        }
        catch (Exception x)
        {
            lock (skip)
                skip.Add(g.AppId);
            Say(g.Name + "\u2019s cloud save wasn\u2019t synced: " + Plain(x));
            return true;
        }
    }

    // The cloud's save you didn't pick is kept here too
    static void Keep(Game g, SortedDictionary<string, byte[]> files)
    {
        var to = Backup(g, new Local { Files = files });
        Program.Try(() => Directory.Move(to, to + " cloud"));
    }

    // Only for a game Netbeast started itself: the Epic launcher looks after the ones it starts
    public static void Started(Game g)
    {
        if (On(g))
            lock (mine)
                mine.Add(g.AppId);
    }

    static readonly HashSet<string> mine = new HashSet<string>();

    public static void After(Game g)
    {
        bool ours;
        lock (mine)
            ours = g != null && g.AppId != null && mine.Remove(g.AppId);
        if (ours && On(g))
            new Thread(() =>
            {
                Thread.Sleep(8000);
                Send(g);
            })
            {
                IsBackground = true,
            }.Start();
    }

    internal static void Send(Game g)
    {
        try
        {
            lock (skip)
                if (skip.Remove(g.AppId))
                    return;
            var side = For(g);
            if (side == null)
                return;
            var here = Scan(side);
            if (here.Files.Count == 0)
                return;
            var last = Last(g, side.Account);
            if (last != null && last[1] == here.Print)
                return;
            var cloud = side.Newest();
            SortedDictionary<string, byte[]> there = null;
            if (cloud != null && (last == null || last[0] != cloud.Name))
            {
                there = Only(side.Get(cloud), side.R);
                if (Print(there) == here.Print)
                {
                    Same(g, side.Account, cloud.Name, here.Print);
                    return;
                }
                if (there.Count > 0)
                {
                    Say(g.Name + " has a different save in the cloud too. Netbeast asks which one to keep next time you start it.");
                    return;
                }
            }
            if (cloud != null && !side.History)
            {
                if (there == null)
                    there = Only(side.Get(cloud), side.R);
                if (there.Count > 0)
                    Keep(g, there);
            } // about to be replaced for good: a copy stays here
            side.Put(here, cloud);
            var check = side.Newest();
            if (check == null || Print(Only(side.Get(check), side.R)) != here.Print)
                throw new Exception("The upload couldn't be checked.");
            Same(g, side.Account, check.Name, here.Print);
            Say(g.Name + "\u2019s save is in the cloud.");
        }
        catch (Exception x)
        {
            Say(g.Name + "\u2019s save wasn\u2019t sent to the cloud: " + Plain(x) + " It\u2019s still on this PC.");
        }
    }

    static string Plain(Exception x)
    {
        var w = x as WebException;
        if (w == null)
            return x.Message;
        var r = w.Response as HttpWebResponse;
        return r == null ? "the store couldn\u2019t be reached." : "the store said no (" + (int)r.StatusCode + ").";
    }
}

class EpicSide : StoreSaves.Side
{
    internal static string Host = "https://datastorage-public-service-liveegs.live.use1a.on.epicgames.com";
    string access;
    public override bool History
    {
        get { return true; }
    }
    static readonly Dictionary<string, StoreSaves.Rules> rules = new Dictionary<string, StoreSaves.Rules>();
    internal static Func<Game, StoreSaves.Rules> Ask = g =>
    {
        StoreSaves.Rules r = null;
        EpicAccount.Catalog(new List<string[]> { new[] { g.EpicNs, g.EpicItem } }, (id, item) => r = StoreSaves.From(item));
        return r;
    };

    internal static StoreSaves.Side For(Game g, out string why)
    {
        why = null;
        StoreSaves.Rules r;
        bool known;
        lock (rules)
            known = rules.TryGetValue(g.EpicItem, out r);
        if (!known)
        {
            r = Ask(g);
            if (r == null)
                throw new Exception("Epic couldn't be asked about this game.");
            lock (rules)
                rules[g.EpicItem] = r;
        }
        if (r.Folder == "")
            return null;
        var o = new EpicSide
        {
            G = g,
            R = r,
            access = EpicAccount.Access(),
        };
        o.Account = EpicAccount.AccountId;
        var folder = StoreSaves.Folder(r, g.Folder, o.Account, out why);
        if (folder == null)
            return null;
        o.Roots[""] = folder;
        return o;
    }

    static byte[] Web(string method, string url, string access, byte[] body, string type)
    {
        var q = (HttpWebRequest)WebRequest.Create(url);
        q.Method = method;
        q.UserAgent = EpicAccount.Agent;
        q.Timeout = 20000;
        q.ReadWriteTimeout = 30000;
        if (access != null)
            q.Headers[HttpRequestHeader.Authorization] = "bearer " + access;
        if (body != null)
        {
            if (type != null)
                q.ContentType = type;
            q.ContentLength = body.Length;
            using (var s = q.GetRequestStream())
                s.Write(body, 0, body.Length);
        }
        using (var a = (HttpWebResponse)q.GetResponse())
        using (var s = a.GetResponseStream())
        using (var m = new MemoryStream())
        {
            s.CopyTo(m);
            return m.ToArray();
        }
    }

    static Dictionary<string, string> Links(byte[] json, string which)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var files = Json.At(Json.Parse(Encoding.UTF8.GetString(json)), "files") as Dictionary<string, object>;
        if (files == null)
            throw new Exception("Epic's answer made no sense.");
        foreach (var f in files)
        {
            var d = f.Value as Dictionary<string, object>;
            object l;
            if (d != null && d.TryGetValue(which, out l) && l is string)
                o[f.Key] = (string)l;
        }
        return o;
    }

    string Place
    {
        get { return Host + "/api/v1/access/egstore/savesync/" + Account + "/" + Uri.EscapeDataString(G.AppId) + "/"; }
    }

    // The newest save in the cloud, or null when there's none
    public override StoreSaves.Cloud Newest()
    {
        var links = Links(Web("GET", Place, access, null, null), "readLink");
        StoreSaves.Cloud best = null;
        foreach (var f in links.Keys)
        {
            int i = f.LastIndexOf("/manifests/", StringComparison.OrdinalIgnoreCase);
            if (i < 0 || !f.EndsWith(".manifest"))
                continue;
            var name = f.Substring(i + 11);
            DateTime t;
            if (
                !DateTime.TryParseExact(
                    name.Substring(0, name.Length - 9),
                    "yyyy.MM.dd-HH.mm.ss",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out t
                )
            )
                continue;
            if (best == null || t > best.When)
                best = new StoreSaves.Cloud
                {
                    Name = name,
                    When = t,
                    Prefix = f.Substring(0, i + 1),
                    Links = links,
                };
        }
        return best;
    }

    public override SortedDictionary<string, byte[]> Get(StoreSaves.Cloud c)
    {
        return EpicSavePack.Open(
            Web("GET", c.Links[c.Prefix + "manifests/" + c.Name], null, null, null),
            path =>
            {
                string l;
                if (!c.Links.TryGetValue(c.Prefix + path, out l))
                    throw new Exception("The cloud save is missing a piece.");
                return Web("GET", l, null, null, null);
            }
        );
    }

    public override void Put(StoreSaves.Local l, StoreSaves.Cloud before)
    {
        var when = l.Newest > DateTime.UtcNow ? DateTime.UtcNow : l.Newest;
        if (before != null && when <= before.When)
            when = DateTime.UtcNow > before.When ? DateTime.UtcNow : before.When.AddSeconds(1); // always newer than the one that's there
        var pack = EpicSavePack.Make(G.AppId, Account, R.Folder, when, l.Files);
        var ask = "{\"files\":[" + string.Join(",", pack.Select(p => "\"" + p.Key + "\"").ToArray()) + "]}";
        var links = Links(Web("POST", Place, access, Encoding.UTF8.GetBytes(ask), "application/json"), "writeLink");
        foreach (var p in pack)
        {
            var l1 = links
                .FirstOrDefault(x =>
                    x.Key.Equals(p.Key, StringComparison.OrdinalIgnoreCase)
                    || x.Key.EndsWith("/" + p.Key, StringComparison.OrdinalIgnoreCase)
                )
                .Value;
            if (l1 == null)
                throw new Exception("Epic didn't give a place for every piece.");
            Web("PUT", l1, null, p.Value, null);
        } // the list goes last: until then the older save is the newest
    }
}

// GOG keeps each file by itself, packed. Where a game's saves are, and the game's own key for GOG's cloud, are in GOG's public details of the game
class GogSide : StoreSaves.Side
{
    internal static string Cloud = "https://cloudstorage.gog.com",
        Content = "https://content-system.gog.com",
        Config = "https://remote-config.gog.com";
    const string Gone = "aadd86936a80ee8a369579c3926f1b3c"; // GOG's mark for a removed file
    internal static Func<string, string, string> Token = (id, secret) => GogAccount.ForGame(id, secret);
    const string Agent = "GOGGalaxyCommunicationService/2.0.13.27 (Windows_32bit) dont_sync_marker/true installation_source/gog";
    string access,
        client;
    public override bool History
    {
        get { return false; }
    }

    class Keys
    {
        public string Id = "",
            Secret = "";
        public List<string[]> Places = new List<string[]>();
    }

    static readonly Dictionary<string, Keys> known = new Dictionary<string, Keys>();

    static Keys Find(Game g)
    {
        Keys k;
        lock (known)
            if (known.TryGetValue(g.AppId, out k))
                return k;
        k = new Keys();
        var id = Uri.EscapeDataString(g.AppId);
        foreach (
            var b in Json.At(Json.Parse(Web.Get(Content + "/products/" + id + "/os/windows/builds?generation=2")), "items") as List<object>
                ?? new List<object>()
        )
        {
            var link = Json.At(b, "link") as string ?? "";
            if (!link.StartsWith("http"))
                continue;
            var raw = Web.Bytes(link);
            if (raw.Length > 2 && raw[0] == 0x78)
                using (var z = new DeflateStream(new MemoryStream(raw, 2, raw.Length - 2), CompressionMode.Decompress))
                using (var m = new MemoryStream())
                {
                    z.CopyTo(m);
                    raw = m.ToArray();
                }
            var d = Json.Parse(Encoding.UTF8.GetString(raw));
            k.Id = Json.At(d, "clientId") as string ?? "";
            k.Secret = Json.At(d, "clientSecret") as string ?? "";
            break;
        }
        if (k.Id != "" && k.Secret != "")
        {
            var s = Json.At(
                Json.Parse(
                    Web.Get(Config + "/components/galaxy_client/clients/" + Uri.EscapeDataString(k.Id) + "?component_version=2.0.45")
                ),
                "content.Windows.cloudStorage"
            );
            var on = Json.At(s, "enabled");
            if (on is bool && (bool)on)
            {
                foreach (var l in Json.At(s, "locations") as List<object> ?? new List<object>())
                    k.Places.Add(new[] { Json.At(l, "name") as string ?? "", Json.At(l, "location") as string ?? "" });
                if (k.Places.Count == 0)
                    k.Places.Add(
                        new[] { "__default", "<?APPLICATION_DATA_LOCAL?>/GOG.com/Galaxy/Applications/" + k.Id + "/Storage/Shared/Files" }
                    );
            }
        }
        lock (known)
            known[g.AppId] = k;
        return k;
    }

    internal static StoreSaves.Side For(Game g, out string why)
    {
        why = null;
        var k = Find(g);
        if (k.Places.Count == 0)
            return null;
        var o = new GogSide { G = g, client = k.Id };
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var words = new Dictionary<string, string>
        {
            { "{INSTALL}", g.Folder },
            { "{SAVED_GAMES}", Path.Combine(home, "Saved Games") },
            { "{APPLICATION_DATA_LOCAL}", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) },
            { "{APPLICATION_DATA_LOCAL_LOW}", Path.Combine(home, "AppData", "LocalLow") },
            { "{APPLICATION_DATA_ROAMING}", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) },
            { "{DOCUMENTS}", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
        };
        foreach (var p in k.Places)
        {
            if (p[0] == "" || p[0].Contains("/"))
            {
                why = "GOG's details of this game's save make no sense.";
                return null;
            }
            var folder = StoreSaves.Folder(
                new StoreSaves.Rules { Folder = Regex.Replace(p[1], @"<\?(\w+)\?>", "{$1}") },
                g.Folder,
                "",
                words,
                out why
            );
            if (folder == null)
                return null;
            o.Roots[p[0] + "/"] = folder;
        } // all of them or none: half a save is no save
        var t = Token(k.Id, k.Secret);
        o.access = Json.Text(t, "access_token");
        o.Account = Json.Text(t, "user_id");
        if (o.access == "" || o.Account == "")
            throw new Exception("GOG didn't open this game's cloud.");
        return o;
    }

    string Place
    {
        get { return Cloud + "/v1/" + Account + "/" + client; }
    }

    static string Name(string n)
    {
        return string.Join("/", n.Split('/').Select(x => Uri.EscapeDataString(x)).ToArray());
    }

    byte[] Call(string method, string url, byte[] body, DateTime when, out bool packed)
    {
        var q = (HttpWebRequest)WebRequest.Create(url);
        q.Method = method;
        q.UserAgent = Agent;
        q.Headers["X-Object-Meta-User-Agent"] = Agent;
        q.Headers[HttpRequestHeader.Authorization] = "Bearer " + access;
        q.Accept = method == "GET" && url == Place ? "application/json" : "*/*";
        q.Timeout = 20000;
        q.ReadWriteTimeout = 30000;
        if (body != null)
        {
            q.Headers["X-Object-Meta-LocalLastModified"] = when.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "+00:00";
            q.Headers["Etag"] = Md5(body);
            q.Headers["Content-Encoding"] = "gzip";
            q.ContentLength = body.Length;
            using (var s = q.GetRequestStream())
                s.Write(body, 0, body.Length);
        }
        using (var a = (HttpWebResponse)q.GetResponse())
        using (var s = a.GetResponseStream())
        using (var m = new MemoryStream())
        {
            packed = (a.Headers["Content-Encoding"] ?? "").ToLowerInvariant().Contains("gzip");
            s.CopyTo(m);
            return m.ToArray();
        }
    }

    static string Md5(byte[] b)
    {
        using (var h = MD5.Create())
            return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
    }

    // Its "name" is made from every file's checksum, so any change in the cloud gives another one
    public override StoreSaves.Cloud Newest()
    {
        byte[] j;
        bool z;
        try
        {
            j = Call("GET", Place, null, DateTime.MinValue, out z);
        }
        catch (WebException x)
        {
            var r = x.Response as HttpWebResponse;
            if (r != null && r.StatusCode == HttpStatusCode.NotFound)
                return null;
            throw;
        }
        if (z)
            j = Unzip(j);
        var all = Json.Parse(Encoding.UTF8.GetString(j)) as List<object>;
        if (all == null)
            throw new Exception("GOG's answer made no sense.");
        var c = new StoreSaves.Cloud { Links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), When = DateTime.MinValue };
        var t = new StringBuilder();
        foreach (var f in all.OrderBy(x => Json.At(x, "name") as string ?? "", StringComparer.Ordinal))
        {
            var n = Json.At(f, "name") as string ?? "";
            var h = (Json.At(f, "hash") as string ?? "").Trim('"');
            if (h == Gone || !Roots.Keys.Any(k => n.StartsWith(k, StringComparison.OrdinalIgnoreCase) && n.Length > k.Length))
                continue;
            DateTime w;
            if (
                DateTime.TryParse(
                    Json.At(f, "last_modified") as string,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out w
                )
            )
            {
                c.Times[n] = w;
                if (w > c.When)
                    c.When = w;
            }
            c.Links[n] = h;
            t.Append(n).Append(' ').Append(h).Append('\n');
        }
        if (c.Links.Count == 0)
            return null;
        if (c.When == DateTime.MinValue)
            c.When = DateTime.UtcNow;
        c.Name = Md5(Encoding.UTF8.GetBytes(t.ToString()));
        return c;
    }

    static byte[] Unzip(byte[] b)
    {
        using (var s = new GZipStream(new MemoryStream(b), CompressionMode.Decompress))
        using (var m = new MemoryStream())
        {
            var k = new byte[65536];
            int n;
            while ((n = s.Read(k, 0, k.Length)) > 0)
            {
                m.Write(k, 0, n);
                if (m.Length > StoreSaves.Most)
                    throw new Exception("That save is too big.");
            }
            return m.ToArray();
        }
    }

    public override SortedDictionary<string, byte[]> Get(StoreSaves.Cloud c)
    {
        var o = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        long all = 0;
        foreach (var f in c.Links)
        {
            bool packed;
            var b = Call("GET", Place + "/" + Name(f.Key), null, DateTime.MinValue, out packed);
            if (packed && f.Value.Length == 32 && Md5(b) != f.Value.ToLowerInvariant())
                throw new InvalidDataException("A file in the cloud save is damaged.");
            if (packed)
                b = Unzip(b);
            if ((all += b.Length) > StoreSaves.Most)
                throw new Exception("That save is too big.");
            o[f.Key] = b;
        }
        return o;
    }

    public override void Put(StoreSaves.Local l, StoreSaves.Cloud before)
    {
        bool z;
        foreach (var f in l.Files)
        {
            byte[] b;
            using (var m = new MemoryStream())
            {
                using (var s = new GZipStream(m, CompressionMode.Compress, true))
                    s.Write(f.Value, 0, f.Value.Length);
                b = m.ToArray();
                if (b.Length == 0)
                    b = Empty;
            }
            Call("PUT", Place + "/" + Name(f.Key), b, l.Times[f.Key], out z);
        }
        if (before != null)
            foreach (var n in before.Links.Keys)
                if (!l.Files.ContainsKey(n))
                    Call("DELETE", Place + "/" + Name(n), null, DateTime.MinValue, out z);
    }

    static readonly byte[] Empty = { 0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0 }; // .NET packs nothing as nothing: a proper empty gzip file
}

// Both saves are new: which one? Nothing is picked for you
class StoreSaveAsk : System.Windows.Forms.Form
{
    StoreSaves.Pick picked = StoreSaves.Pick.Cancel;

    StoreSaveAsk(Game g, StoreSaves.Local here, StoreSaves.Cloud cloud)
    {
        Text = "Which save?";
        ClientSize = new System.Drawing.Size(560, 316);
        FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
        StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = System.Drawing.Color.White;
        Font = Theme.Font(10);
        Native.BlackTitleBar(this);
        Controls.Add(
            new System.Windows.Forms.Label
            {
                Text = g.Name + " has two different saves",
                Location = new System.Drawing.Point(24, 18),
                Size = new System.Drawing.Size(512, 30),
                AutoEllipsis = true,
                UseMnemonic = false,
                Font = Theme.Font(14, System.Drawing.FontStyle.Bold),
            }
        );
        Controls.Add(
            new System.Windows.Forms.Label
            {
                Text =
                    "The save on this PC and the one in "
                    + (g.Store == "GOG" ? "GOG" : "Epic")
                    + "\u2019s cloud aren\u2019t the same. Pick the one to go on with. The other one is copied to your save backups first.",
                Location = new System.Drawing.Point(24, 54),
                Size = new System.Drawing.Size(512, 44),
                ForeColor = System.Drawing.Color.Gainsboro,
            }
        );
        bool newer = here.Newest > cloud.When;
        Choice("Keep this PC\u2019s save", here.Newest, newer, 24, StoreSaves.Pick.Pc);
        Choice("Use the cloud save", cloud.When, !newer, 284, StoreSaves.Pick.Cloud);
        var play = Plain("Play without syncing", 170, 24, StoreSaves.Pick.NoSync);
        CancelButton = Plain("Don\u2019t start the game", 170, 366, StoreSaves.Pick.Cancel);
        play.TabIndex = 9;
        ActiveControl = (System.Windows.Forms.Control)CancelButton;
    }

    void Choice(string text, DateTime utc, bool newer, int x, StoreSaves.Pick p)
    {
        var b = Theme.FlatButton(text, 252, 44);
        b.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
        b.Padding = System.Windows.Forms.Padding.Empty;
        b.BackColor = Theme.Accent;
        b.Location = new System.Drawing.Point(x, 112);
        b.Click += delegate
        {
            picked = p;
            Close();
        };
        Controls.Add(b);
        var t = utc == DateTime.MinValue ? "" : utc.ToLocalTime().ToString("d MMM yyyy, HH:mm");
        Controls.Add(
            new System.Windows.Forms.Label
            {
                Text = "Last changed " + t + (newer ? "\nThis is the newer one" : ""),
                Location = new System.Drawing.Point(x, 164),
                Size = new System.Drawing.Size(252, 44),
                TextAlign = System.Drawing.ContentAlignment.TopCenter,
                ForeColor = newer ? System.Drawing.Color.FromArgb(120, 220, 140) : Theme.Dim,
                Font = Theme.Font(9.5f),
            }
        );
    }

    System.Windows.Forms.Button Plain(string text, int w, int x, StoreSaves.Pick p)
    {
        var b = Theme.FlatButton(text, w, 34);
        b.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
        b.Padding = System.Windows.Forms.Padding.Empty;
        b.BackColor = Theme.PanelHi;
        b.Location = new System.Drawing.Point(x, 260);
        b.Click += delegate
        {
            picked = p;
            Close();
        };
        Controls.Add(b);
        return b;
    }

    public static StoreSaves.Pick Ask(System.Windows.Forms.IWin32Window owner, Game g, StoreSaves.Local here, StoreSaves.Cloud cloud)
    {
        using (var f = new StoreSaveAsk(g, here, cloud))
        {
            f.ShowDialog(owner);
            return f.picked;
        }
    }
}
