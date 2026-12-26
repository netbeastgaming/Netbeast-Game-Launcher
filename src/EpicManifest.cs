// Netbeast - Epic games whose files are on this PC, but that the Epic launcher has no record of (after Windows or the launcher was
// installed again). Epic keeps a copy of the game's manifest in its folder, in .egstore: it says which program starts the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

class EpicManifest
{
    public string Version = "",
        Exe = "",
        Command = "";
    string file;
    public string Path
    {
        get { return file; }
    }

    // Are the game's files really here, or was it removed and only leftovers stayed? A few small ones may be missing (you or a mod changed something)
    public bool Complete(string folder)
    {
        if (Exe != "" && !File.Exists(System.IO.Path.Combine(folder, Exe)))
            return false;
        try
        {
            long all = 0,
                gone = 0;
            foreach (var f in Files(file))
            {
                all += f.Value;
                if (!File.Exists(System.IO.Path.Combine(folder, f.Key)))
                    gone += f.Value;
            }
            return all == 0 ? Exe != "" : gone <= all / 50;
        }
        catch
        {
            return true;
        } // a manifest it can't read any further: the program is there, so it's given a try
    }

    // Every file with its size. Optional parts (other languages) are left out
    internal static List<KeyValuePair<string, long>> Files(string file)
    {
        var o = new List<KeyValuePair<string, long>>();
        byte[] b;
        using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            var head = new BinaryReader(s);
            if (head.ReadUInt32() != 0x44BEC00C)
                return o;
            uint size = head.ReadUInt32();
            int raw = head.ReadInt32();
            if (raw < 0 || raw > 400000000)
                return o;
            s.Position = 36;
            int stored = s.ReadByte();
            if ((stored & 2) != 0)
                return o;
            s.Position = size;
            Stream body = s;
            if ((stored & 1) != 0)
            {
                s.Position += 2;
                body = new DeflateStream(s, CompressionMode.Decompress);
            }
            b = new byte[raw];
            int n = 0,
                r;
            while (n < raw && (r = body.Read(b, n, raw - n)) > 0)
                n += r;
            if (n < raw)
                return o;
        }
        int at = BitConverter.ToInt32(b, 0);
        at += BitConverter.ToInt32(b, at); // past the game's details and the list of pieces
        using (var r = new BinaryReader(new MemoryStream(b)))
        {
            r.BaseStream.Position = at + 5;
            int count = r.ReadInt32();
            if (count < 0 || count > 2000000)
                return o;
            var names = new string[count];
            var tagged = new bool[count];
            for (int i = 0; i < count; i++)
                names[i] = Text(r);
            for (int i = 0; i < count; i++)
                Text(r);
            r.BaseStream.Position += count * 21L; // checksums and flags
            for (int i = 0; i < count; i++)
            {
                int tags = r.ReadInt32();
                tagged[i] = tags > 0;
                for (int k = 0; k < tags; k++)
                    Text(r);
            }
            for (int i = 0; i < count; i++)
            {
                int parts = r.ReadInt32();
                long size = 0;
                for (int k = 0; k < parts; k++)
                {
                    long p = r.BaseStream.Position;
                    int len = r.ReadInt32();
                    r.BaseStream.Position = p + 24;
                    size += r.ReadUInt32();
                    r.BaseStream.Position = p + len;
                }
                if (!tagged[i] && !names[i].Contains(".."))
                    o.Add(new KeyValuePair<string, long>(names[i].Replace('/', System.IO.Path.DirectorySeparatorChar), size));
            }
        }
        return o;
    }

    // The newest manifest in the game's folder, or null
    public static EpicManifest For(string folder)
    {
        try
        {
            var store = new DirectoryInfo(System.IO.Path.Combine(folder, ".egstore"));
            if (!store.Exists)
                return null;
            foreach (var f in store.GetFiles("*.manifest").OrderByDescending(f => f.LastWriteTimeUtc))
            {
                var m = Read(f.FullName);
                if (m != null && (m.Exe != "" || m.Version != ""))
                {
                    m.file = f.FullName;
                    return m;
                }
            }
        }
        catch { }
        return null;
    }

    // Only its first part is read: the rest lists every piece of every file
    internal static EpicManifest Read(string file)
    {
        try
        {
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var head = new BinaryReader(s);
                if (s.Length < 41)
                    return null;
                uint magic = head.ReadUInt32();
                if (magic != 0x44BEC00C)
                { // older ones are plain text
                    if ((magic & 0xFF) != '{' || s.Length > 60000000)
                        return null;
                    s.Position = 0;
                    var t = new StreamReader(s).ReadToEnd();
                    return new EpicManifest
                    {
                        Version = Json.Text(t, "BuildVersionString"),
                        Exe = Tidy(Json.Text(t, "LaunchExeString")),
                        Command = Json.Text(t, "LaunchCommand"),
                    };
                }
                uint size = head.ReadUInt32();
                s.Position = 36;
                int stored = s.ReadByte();
                if ((stored & 2) != 0)
                    return null; // (encrypted)
                s.Position = size;
                Stream body = s;
                if ((stored & 1) != 0)
                {
                    s.Position += 2;
                    body = new DeflateStream(s, CompressionMode.Decompress);
                }
                var r = new BinaryReader(body);
                r.ReadUInt32();
                r.ReadByte();
                r.ReadUInt32();
                r.ReadByte();
                r.ReadUInt32();
                Text(r);
                return new EpicManifest
                {
                    Version = Text(r),
                    Exe = Tidy(Text(r)),
                    Command = Text(r),
                };
            }
        }
        catch
        {
            return null;
        }
    }

    static string Tidy(string exe)
    {
        exe = exe.Replace('/', '\\').TrimStart('\\');
        return exe.Contains("..") || exe.Contains(":") ? "" : exe;
    }

    internal static string Text(BinaryReader r)
    {
        int n = r.ReadInt32();
        if (n == 0)
            return "";
        if (n > 100000 || n < -100000)
            throw new InvalidDataException();
        var b = r.ReadBytes(n > 0 ? n : -n * 2);
        return (n > 0 ? Encoding.ASCII : Encoding.Unicode).GetString(b).TrimEnd('\0');
    }
}
