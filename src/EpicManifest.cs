// Netbeast - Epic games whose files are on this PC, but that the Epic launcher has no record of (after Windows or the launcher was
// installed again). Epic keeps a copy of the game's manifest in its folder, in .egstore: it says which program starts the game.
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

class EpicManifest {
  public string Version = "", Exe = "", Command = "";

  // The newest manifest in the game's folder, or null
  public static EpicManifest For(string folder) {
    try {
      var store = new DirectoryInfo(Path.Combine(folder, ".egstore")); if (!store.Exists) return null;
      foreach (var f in store.GetFiles("*.manifest").OrderByDescending(f => f.LastWriteTimeUtc)) { var m = Read(f.FullName); if (m != null && m.Exe != "") return m; }
    } catch { }
    return null;
  }
  // Only its first part is read: the rest lists every piece of every file
  internal static EpicManifest Read(string file) {
    try {
      using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
        var head = new BinaryReader(s); if (s.Length < 41) return null; uint magic = head.ReadUInt32();
        if (magic != 0x44BEC00C) {                                             // older ones are plain text
          if ((magic & 0xFF) != '{' || s.Length > 60000000) return null; s.Position = 0; var t = new StreamReader(s).ReadToEnd();
          return new EpicManifest { Version = Json.Text(t, "BuildVersionString"), Exe = Tidy(Json.Text(t, "LaunchExeString")), Command = Json.Text(t, "LaunchCommand") };
        }
        uint size = head.ReadUInt32(); s.Position = 36; int stored = s.ReadByte(); if ((stored & 2) != 0) return null;      // (encrypted)
        s.Position = size; Stream body = s; if ((stored & 1) != 0) { s.Position += 2; body = new DeflateStream(s, CompressionMode.Decompress); }
        var r = new BinaryReader(body); r.ReadUInt32(); r.ReadByte(); r.ReadUInt32(); r.ReadByte(); r.ReadUInt32(); Text(r);
        return new EpicManifest { Version = Text(r), Exe = Tidy(Text(r)), Command = Text(r) };
      }
    } catch { return null; }
  }
  static string Tidy(string exe) { exe = exe.Replace('/', '\\').TrimStart('\\'); return exe.Contains("..") || exe.Contains(":") ? "" : exe; }
  static string Text(BinaryReader r) {
    int n = r.ReadInt32(); if (n == 0) return ""; if (n > 100000 || n < -100000) throw new InvalidDataException();
    var b = r.ReadBytes(n > 0 ? n : -n * 2); return (n > 0 ? Encoding.ASCII : Encoding.Unicode).GetString(b).TrimEnd('\0');
  }
}
