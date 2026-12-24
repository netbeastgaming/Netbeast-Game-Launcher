// Netbeast - reading how Steam itself starts a game, from Steam's own app cache (appcache/appinfo.vdf)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

static class SteamInfo {
  // A binary key-value tree, as Steam stores it
  public class Node {
    public string Value;
    public readonly Dictionary<string, Node> Children = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
    public Node this[string key] { get { Node n; return Children.TryGetValue(key, out n) ? n : null; } }
    public string Text(string key) { var n = this[key]; return n == null ? null : n.Value; }
  }

  public class Launch { public string Exe, Args, Dir; }

  // How Steam would start each of the given apps on Windows: app id -> program, options and folder (relative to the game folder)
  public static Dictionary<string, Launch> Read(string appinfoPath, ICollection<string> appIds) {
    var result = new Dictionary<string, Launch>();
    var wanted = new HashSet<uint>(appIds.Select(a => { uint v; return uint.TryParse(a, out v) ? v : 0; }).Where(v => v != 0));
    if (wanted.Count == 0 || !File.Exists(appinfoPath)) return result;
    try { ReadInto(appinfoPath, wanted, result); } catch { }   // a damaged or unknown file: keep whatever was read, Steam starts the rest
    return result;
  }

  // What Steam calls a game's folder, and about how big it is (0: it doesn't say)
  public static bool Install(string appinfoPath, string id, out string folder, out long size) {
    string f = null; long s = 0; uint v; folder = null; size = 0; if (!uint.TryParse(id, out v) || !File.Exists(appinfoPath)) return false;
    try { Each(appinfoPath, new HashSet<uint> { v }, (app, info) => { f = info["config"] == null ? null : info["config"].Text("installdir"); s = Depots(info["depots"]); }); } catch { }
    folder = f; size = s; return !string.IsNullOrEmpty(f) && f.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && f.Trim('.', ' ') != "";
  }
  static long Depots(Node depots) {
    long all = 0; if (depots == null) return 0;
    foreach (var d in depots.Children) {
      int n; if (!int.TryParse(d.Key, out n) || d.Value["manifests"] == null || d.Value.Text("dlcappid") != null || d.Value.Text("depotfromapp") != null) continue;
      var c = d.Value["config"]; if (c != null) { var os = c.Text("oslist"); var lang = c.Text("language"); if ((!string.IsNullOrEmpty(os) && !os.Contains("windows")) || (!string.IsNullOrEmpty(lang) && lang != "english") || c.Text("lowviolence") == "1" || c.Text("osarch") == (Environment.Is64BitOperatingSystem ? "32" : "64")) continue; }
      var p = d.Value["manifests"]["public"]; long x; if (p != null && long.TryParse(p.Text("size") ?? "", out x)) all += x; else if (long.TryParse(d.Value.Text("maxsize") ?? "", out x)) all += x;
    }
    return all;
  }
  static void ReadInto(string appinfoPath, HashSet<uint> wanted, Dictionary<string, Launch> result) { Each(appinfoPath, wanted, (app, info) => { var l = Pick(info); if (l != null) result[app] = l; }); }
  static void Each(string appinfoPath, HashSet<uint> wanted, Action<string, Node> found) {
    using (var f = new FileStream(appinfoPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
    using (var r = new BinaryReader(f)) {
      uint magic = r.ReadUInt32();
      if ((magic & 0xFFFFFF00) != 0x07564400) return;            // not an appinfo file
      int version = (int)(magic & 0xFF);
      if (version < 0x27 || version > 0x29) return;              // a format this code doesn't know
      r.ReadUInt32();                                               // universe
      string[] strings = null;
      long end = f.Length;
      if (version >= 0x29) {                                        // keys are stored once, in a table at the end
        long tableAt = r.ReadInt64();
        if (tableAt <= f.Position || tableAt >= f.Length) return;
        long back = f.Position;
        f.Position = tableAt;
        int count = (int)r.ReadUInt32();
        strings = new string[count];
        for (int i = 0; i < count; i++) strings[i] = CString(r);
        f.Position = back;
        end = tableAt;
      }
      while (f.Position + 8 <= end) {
        uint app = r.ReadUInt32();
        if (app == 0) break;
        uint size = r.ReadUInt32();
        long next = f.Position + size;
        if (next > end) break;
        if (wanted.Contains(app)) {
          try {
            r.ReadBytes(4 + 4 + 8 + 20 + 4);                       // state, last updated, access token, hash, change number
            if (version >= 0x28) r.ReadBytes(20);                   // hash of the binary data
            var root = ReadObject(r, strings, next);
            found(app.ToString(), root["appinfo"] ?? root);
          } catch { }
        }
        f.Position = next;
      }
    }
  }

  static string CString(BinaryReader r) {
    var bytes = new List<byte>();
    byte b;
    while ((b = r.ReadByte()) != 0) bytes.Add(b);
    return Encoding.UTF8.GetString(bytes.ToArray());
  }

  public static Node ReadObject(BinaryReader r, string[] strings, long limit) {
    var node = new Node();
    while (r.BaseStream.Position < limit) {
      byte type = r.ReadByte();
      if (type == 0x08) break;                                      // end of this object
      string key = strings != null ? strings[r.ReadInt32()] : CString(r);
      Node child;
      switch (type) {
        case 0x00: child = ReadObject(r, strings, limit); break;
        case 0x01: child = new Node { Value = CString(r) }; break;
        case 0x02: case 0x04: case 0x06: child = new Node { Value = r.ReadInt32().ToString() }; break;
        case 0x03: child = new Node { Value = r.ReadSingle().ToString(System.Globalization.CultureInfo.InvariantCulture) }; break;
        case 0x05: {
          var sb = new StringBuilder(); char c;
          while ((c = (char)r.ReadUInt16()) != 0) sb.Append(c);
          child = new Node { Value = sb.ToString() }; break;
        }
        case 0x07: child = new Node { Value = r.ReadUInt64().ToString() }; break;
        case 0x0A: child = new Node { Value = r.ReadInt64().ToString() }; break;
        default: throw new InvalidDataException("unknown value type " + type);
      }
      node.Children[key] = child;
    }
    return node;
  }

  // Steam's own choice: the Windows entry marked "default" (or with no type), skipping betas, VR, servers and tools
  public static Launch Pick(Node info) {
    var launch = info["config"] == null ? null : info["config"]["launch"];
    if (launch == null) return null;
    var options = launch.Children.OrderBy(kv => { int n; return int.TryParse(kv.Key, out n) ? n : 999; }).Select(kv => kv.Value).ToList();
    Func<Node, bool> usable = o => {
      var exe = o.Text("executable");
      if (string.IsNullOrEmpty(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || exe.Contains("://")) return false;
      var cfg = o["config"];
      if (cfg != null) {
        if (!string.IsNullOrEmpty(cfg.Text("BetaKey"))) return false;
        var os = cfg.Text("oslist");
        if (!string.IsNullOrEmpty(os) && os.IndexOf("windows", StringComparison.OrdinalIgnoreCase) < 0) return false;
        var arch = cfg.Text("osarch");
        if (arch == "64" && !Environment.Is64BitOperatingSystem) return false;
      }
      var type = (o.Text("type") ?? "").ToLowerInvariant();
      return type == "" || type == "default" || type == "none" || type.StartsWith("option");
    };
    Func<Node, int> rank = o => {
      var type = (o.Text("type") ?? "").ToLowerInvariant();
      int score = type == "default" ? 0 : type == "" || type == "none" ? 1 : 2;
      var cfg = o["config"];
      var arch = cfg == null ? null : cfg.Text("osarch");
      if (arch == "32" && Environment.Is64BitOperatingSystem && options.Any(x => x != o && usable(x) && x["config"] != null && x["config"].Text("osarch") == "64")) score += 3;
      return score;
    };
    var best = options.Where(usable).OrderBy(rank).FirstOrDefault();   // OrderBy is stable, so Steam's order breaks ties
    if (best == null) return null;
    return new Launch {
      Exe = Clean(best.Text("executable")),
      Args = best.Text("arguments") ?? "",
      Dir = Clean(best.Text("workingdir") ?? "")
    };
  }

  static string Clean(string path) {
    path = path.Replace('/', '\\');
    while (path.StartsWith(".\\")) path = path.Substring(2);
    return path.TrimStart('\\');
  }
}
