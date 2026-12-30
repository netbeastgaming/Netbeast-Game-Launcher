// Netbeast - game save backups. Where each game keeps its saves comes from the Ludusavi manifest
// (github.com/mtkennerly/ludusavi-manifest, MIT), which is compiled from PCGamingWiki.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class SaveRule
{
    public string Path; // with placeholders such as <winAppData> and wildcards
    public readonly List<string> Tags = new List<string>();
    public readonly List<Dictionary<string, string>> When = new List<Dictionary<string, string>>(); // os / store / bit
}

class SaveEntry
{
    public string Name;
    public readonly List<SaveRule> Files = new List<SaveRule>();
    public readonly List<string> InstallDirs = new List<string>();
    public readonly List<string> SteamIds = new List<string>();
}

static class SaveManifest
{
    public const string Url = "https://raw.githubusercontent.com/mtkennerly/ludusavi-manifest/master/data/manifest.yaml";
    static string File
    {
        get { return Path.Combine(Program.DataDir, "save-locations.yaml"); }
    }
    static readonly object gate = new object();
    static Dictionary<string, SaveEntry> byName,
        bySteam,
        byFolder;

    // It's a big list (some 50 MB once read) that's needed only now and then: let go a minute after it was last used
    static System.Threading.Timer letGo;

    static void UsedNow()
    {
        if (letGo == null)
            letGo = new System.Threading.Timer(
                delegate
                {
                    lock (gate)
                        byName = bySteam = byFolder = null;
                    MemoryUse.Tidy();
                }
            );
        letGo.Change(60000, System.Threading.Timeout.Infinite);
    }

    // Downloads the list if it's missing or more than a week old (about 18 MB); returns an error message or null
    public static string Update(bool force = false)
    {
        try
        {
            var fi = new FileInfo(File);
            if (!force && fi.Exists && DateTime.UtcNow - fi.LastWriteTimeUtc < TimeSpan.FromDays(7))
                return null;
            Directory.CreateDirectory(Program.DataDir);
            using (var w = Web.Client())
                w.DownloadFile(Url, File + ".new");
            if (new FileInfo(File + ".new").Length < 1000000)
            {
                System.IO.File.Delete(File + ".new");
                return "The save location list didn't download completely.";
            }
            if (fi.Exists)
                System.IO.File.Delete(File);
            System.IO.File.Move(File + ".new", File);
            lock (gate)
                byName = null; // read the new copy next time
            return null;
        }
        catch (Exception x)
        {
            return System.IO.File.Exists(File) ? null : "Couldn't download the save location list: " + x.Message;
        }
    }

    public static bool Available
    {
        get { return System.IO.File.Exists(File); }
    }

    static void Load()
    {
        if (byName != null)
            return;
        var all = System.IO.File.Exists(File) ? Parse(System.IO.File.ReadLines(File)) : new List<SaveEntry>();
        byName = new Dictionary<string, SaveEntry>();
        bySteam = new Dictionary<string, SaveEntry>();
        byFolder = new Dictionary<string, SaveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in all)
        {
            if (e.Files.Count == 0)
                continue;
            var k = Key(e.Name);
            if (!byName.ContainsKey(k))
                byName[k] = e;
            foreach (var id in e.SteamIds)
                if (!bySteam.ContainsKey(id))
                    bySteam[id] = e;
            foreach (var d in e.InstallDirs)
                if (!byFolder.ContainsKey(d))
                    byFolder[d] = e;
        }
    }

    public static string Key(string name)
    {
        return Regex.Replace(Regex.Replace(name ?? "", "[\u00AE\u2122\u00A9]", "").ToLowerInvariant(), "[^a-z0-9]", "");
    }

    // The manifest's entry for one of the person's games: by Steam id, then name, then install folder
    public static SaveEntry For(Game g)
    {
        lock (gate)
        {
            Load();
            UsedNow();
            SaveEntry e;
            if (g.Store == "Steam" && g.AppId != null && bySteam.TryGetValue(g.AppId, out e))
                return e;
            if (byName.TryGetValue(Key(g.Name), out e))
                return e;
            if (byName.TryGetValue(Key(Igdb.Clean(g.Name)), out e))
                return e;
            var folder = g.Folder == null ? null : Path.GetFileName(g.Folder.TrimEnd('\\', '/'));
            if (!string.IsNullOrEmpty(folder) && byFolder.TryGetValue(folder, out e))
                return e;
            return null;
        }
    }

    // ---------- reading the YAML (machine-written with fixed 2-space indents, so a line reader is enough) ----------
    public static List<SaveEntry> Parse(IEnumerable<string> lines)
    {
        var list = new List<SaveEntry>();
        SaveEntry cur = null;
        SaveRule rule = null;
        Dictionary<string, string> when = null;
        string section = null,
            sub = null,
            idSub = null;
        foreach (var raw in lines)
        {
            if (raw.Length == 0 || raw == "---")
                continue;
            int indent = 0;
            while (indent < raw.Length && raw[indent] == ' ')
                indent++;
            var line = raw.Substring(indent);
            if (indent == 0)
            {
                cur = new SaveEntry { Name = KeyOf(line) };
                list.Add(cur);
                section = null;
                rule = null;
                continue;
            }
            if (cur == null)
                continue;
            if (indent == 2)
            {
                section = KeyOf(line);
                rule = null;
                idSub = null;
                continue;
            }
            if (section == "files")
            {
                if (indent == 4)
                {
                    rule = new SaveRule { Path = KeyOf(line) };
                    cur.Files.Add(rule);
                    sub = null;
                    continue;
                }
                if (rule == null)
                    continue;
                if (indent == 6)
                {
                    sub = KeyOf(line);
                    continue;
                }
                if (sub == "tags" && indent == 8 && line.StartsWith("- "))
                {
                    rule.Tags.Add(line.Substring(2).Trim());
                    continue;
                }
                if (sub == "when")
                {
                    if (indent == 8 && line.StartsWith("- "))
                    {
                        when = new Dictionary<string, string>();
                        rule.When.Add(when);
                        line = line.Substring(2);
                    }
                    else if (indent != 10 || when == null)
                        continue;
                    int c = line.IndexOf(':');
                    if (c > 0)
                        when[line.Substring(0, c).Trim()] = Unquote(line.Substring(c + 1).Trim());
                }
            }
            else if (section == "installDir" && indent == 4)
            {
                cur.InstallDirs.Add(KeyOf(line));
            }
            else if (section == "steam" && indent == 4 && line.StartsWith("id:"))
            {
                cur.SteamIds.Add(line.Substring(3).Trim());
            }
            else if (section == "id")
            {
                if (indent == 4)
                    idSub = KeyOf(line);
                else if (indent == 6 && idSub == "steamExtra" && line.StartsWith("- "))
                    cur.SteamIds.Add(line.Substring(2).Trim());
            }
        }
        return list;
    }

    // "key": or key: or "key": {} -> key
    static string KeyOf(string line)
    {
        line = line.TrimEnd();
        if (line.StartsWith("\"") || line.StartsWith("'"))
        {
            char q = line[0];
            var sb = new StringBuilder();
            for (int i = 1; i < line.Length; i++)
            {
                char c = line[i];
                if (q == '"' && c == '\\' && i + 1 < line.Length)
                {
                    char n = line[++i];
                    if (n == 'u' && i + 4 < line.Length)
                    {
                        sb.Append((char)Convert.ToInt32(line.Substring(i + 1, 4), 16));
                        i += 4;
                    }
                    else
                        sb.Append(
                            n == 'n' ? '\n'
                            : n == 't' ? '\t'
                            : n
                        );
                }
                else if (q == '\'' && c == '\'' && i + 1 < line.Length && line[i + 1] == '\'')
                {
                    sb.Append('\'');
                    i++;
                }
                else if (c == q)
                    break;
                else
                    sb.Append(c);
            }
            return sb.ToString();
        }
        if (line.EndsWith(": {}"))
            line = line.Substring(0, line.Length - 4);
        else if (line.EndsWith(":"))
            line = line.Substring(0, line.Length - 1);
        return line.Trim();
    }

    static string Unquote(string v)
    {
        return v.Length >= 2 && (v[0] == '"' || v[0] == '\'') && v[v.Length - 1] == v[0] ? v.Substring(1, v.Length - 2) : v;
    }
}

static class Saves
{
    public static string BackupRoot
    {
        get
        {
            return Settings.BackupDir != ""
                ? Settings.BackupDir
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Netbeast Save Backups");
        }
    }
    public const int Keep = 5; // backups kept per game; older ones are removed

    static string StoreName(string store)
    {
        switch (store)
        {
            case "Steam":
                return "steam";
            case "Epic":
                return "epic";
            case "GOG":
                return "gog";
            case "Ubisoft":
                return "uplay";
            case "EA":
                return "origin";
            case "Xbox":
                return "microsoft";
            case "Amazon":
                return "prime";
            default:
                return "other";
        }
    }

    static bool Applies(SaveRule r, Game g)
    {
        if (r.When.Count == 0)
            return true;
        string os = Program.Linux ? "linux" : "windows",
            store = StoreName(g.Store);
        foreach (var w in r.When)
        {
            string v;
            if (w.TryGetValue("os", out v) && v != os)
                continue;
            if (w.TryGetValue("store", out v) && v != store && !(store == "origin" && v == "ea"))
                continue;
            return true;
        }
        return false;
    }

    // Replaces the manifest's placeholders with real folders; null when a placeholder can't be known
    public static string Resolve(string path, Game g)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(home))
            home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var map = new Dictionary<string, string>
        {
            { "<home>", home },
            { "<winAppData>", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) },
            { "<winLocalAppData>", local },
            { "<winLocalAppDataLow>", Path.Combine(Path.GetDirectoryName(local.TrimEnd('\\', '/')) ?? local, "LocalLow") },
            { "<winDocuments>", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
            { "<winPublic>", Environment.GetEnvironmentVariable("PUBLIC") ?? "" },
            { "<winProgramData>", Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) },
            { "<winDir>", Environment.GetFolderPath(Environment.SpecialFolder.Windows) },
            { "<xdgConfig>", Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? Path.Combine(home, ".config") },
            { "<xdgData>", Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? Path.Combine(home, ".local", "share") },
            { "<osUserName>", Environment.UserName },
            { "<storeUserId>", "*" },
            { "<base>", g.Folder ?? "" },
            { "<game>", g.Folder == null ? "" : Path.GetFileName(g.Folder.TrimEnd('\\', '/')) },
            { "<root>", g.Store == "Steam" ? Library.SteamRoot ?? "" : "" },
        };
        foreach (Match m in Regex.Matches(path, "<[A-Za-z]+>"))
        {
            string v;
            if (!map.TryGetValue(m.Value, out v) || string.IsNullOrEmpty(v))
                return null;
        }
        foreach (var kv in map)
            path = path.Replace(kv.Key, kv.Value);
        return path.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
    }

    // Every file the game's save rules point at, on this PC
    public static List<string> FilesFor(Game g, SaveEntry e)
    {
        var found = new HashSet<string>(Program.Linux ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        if (e == null)
            return new List<string>();
        foreach (var r in e.Files)
        {
            if (!Applies(r, g))
                continue;
            var p = Resolve(r.Path, g);
            if (p == null || TooBroad(p, g))
                continue;
            foreach (var hit in Expand(p))
            {
                if (File.Exists(hit))
                    found.Add(hit);
                else if (Directory.Exists(hit))
                    Program.Try(() =>
                    {
                        foreach (var f in Directory.EnumerateFiles(hit, "*", SearchOption.AllDirectories))
                            found.Add(f);
                    });
            }
        }
        // never back up the game's own program files by mistake (a rule like "<base>" alone would)
        return found
            .Where(f => !f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f)
            .ToList();
    }

    // A rule that would sweep up a whole game folder, the home folder or a drive is skipped
    static bool TooBroad(string p, Game g)
    {
        var t = p.TrimEnd('\\', '/', '*', Path.DirectorySeparatorChar);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\', '/');
        if (t.Length <= 3)
            return true; // a drive, or "/"
        var cmp = Program.Linux ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (g.Folder != null && string.Equals(t, g.Folder.TrimEnd('\\', '/'), cmp))
            return true;
        return string.Equals(t, home, cmp);
    }

    // Wildcards: * inside a part of the path, ** for any number of folders
    static IEnumerable<string> Expand(string path)
    {
        var sep = Path.DirectorySeparatorChar;
        var parts = path.Split(sep);
        var current = new List<string> { parts[0] + (parts[0].EndsWith(":") || parts[0] == "" ? sep.ToString() : "") };
        for (int i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part == "")
                continue;
            var next = new List<string>();
            foreach (var dir in current)
            {
                if (part == "**")
                {
                    if (!Directory.Exists(dir))
                        continue;
                    next.Add(dir);
                    Program.Try(() => next.AddRange(Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories)));
                }
                else if (part.IndexOfAny(new[] { '*', '?' }) >= 0)
                {
                    if (!Directory.Exists(dir))
                        continue;
                    Program.Try(() => next.AddRange(Directory.EnumerateFileSystemEntries(dir, part)));
                }
                else
                    next.Add(Path.Combine(dir, part));
            }
            current = next.Distinct().ToList();
            if (current.Count == 0 || current.Count > 5000)
                break;
        }
        return current;
    }

    public static string SafeName(string name)
    {
        var s = Regex.Replace(Regex.Replace(name ?? "Game", "[^A-Za-z0-9 ._-]", ""), " {2,}", " ").Trim();
        return s == "" ? "Game" : s;
    }

    public static string FolderFor(Game g)
    {
        return Path.Combine(BackupRoot, SafeName(g.Name));
    }

    public static List<string> Backups(Game g)
    {
        var dir = FolderFor(g);
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.zip").OrderByDescending(f => f).ToList() : new List<string>();
    }

    // Zips the game's save files. The zip holds a list of where each file came from, so it can be put back.
    public static string Backup(Game g, out int count)
    {
        count = 0;
        var e = SaveManifest.For(g);
        var files = FilesFor(g, e);
        if (files.Count == 0)
            return null;
        if (Size(files) > 4L << 30)
            throw new IOException("Over 4 GB of files matched, which is far more than saves usually take, so nothing was backed up.");
        var dir = FolderFor(g);
        Directory.CreateDirectory(dir);
        var zip = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".zip");
        var index = new StringBuilder();
        using (var fs = new FileStream(zip + ".new", FileMode.Create))
        using (var archive = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            int n = 0;
            foreach (var f in files)
            {
                try
                {
                    var name = "files/" + n + "/" + Path.GetFileName(f);
                    var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                    entry.LastWriteTime = File.GetLastWriteTime(f);
                    using (var src = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var dst = entry.Open())
                        src.CopyTo(dst);
                    index.Append(name).Append('\t').Append(f).Append('\n');
                    n++;
                }
                catch { } // a file the game has locked: skip it rather than fail the whole backup
            }
            count = n;
            var list = archive.CreateEntry("netbeast-backup.txt");
            using (var w = new StreamWriter(list.Open(), new UTF8Encoding(false)))
                w.Write("Netbeast save backup\ngame\t" + g.Name + "\nmade\t" + DateTime.Now.ToString("o") + "\n" + index);
        }
        if (count == 0)
        {
            File.Delete(zip + ".new");
            return null;
        }
        if (File.Exists(zip))
            File.Delete(zip); // two backups in the same second: keep the newer
        File.Move(zip + ".new", zip);
        foreach (var old in Backups(g).Skip(Keep))
            Program.Try(() => File.Delete(old));
        return zip;
    }

    // Puts a backup's files back where they came from. The current saves are backed up first.
    public static int Restore(Game g, string zip)
    {
        // read from a copy: the safety backup below may tidy away old backups, including this one
        var copy = Path.Combine(Path.GetTempPath(), "netbeast-restore-" + Guid.NewGuid().ToString("N") + ".zip");
        File.Copy(zip, copy);
        try
        {
            using (var check = ZipFile.OpenRead(copy))
                if (check.GetEntry("netbeast-backup.txt") == null)
                    throw new InvalidDataException("This isn't a Netbeast save backup.");
            int dummy;
            Program.Try(() => Backup(g, out dummy));
            return RestoreFrom(copy);
        }
        finally
        {
            Program.Try(() => File.Delete(copy));
        }
    }

    static int RestoreFrom(string zip)
    {
        int restored = 0;
        var put = new List<string>();
        using (var archive = ZipFile.OpenRead(zip))
        {
            var list = archive.GetEntry("netbeast-backup.txt");
            if (list == null)
                throw new InvalidDataException("This isn't a Netbeast save backup.");
            string text;
            using (var r = new StreamReader(list.Open(), Encoding.UTF8))
                text = r.ReadToEnd();
            foreach (var line in text.Split('\n'))
            {
                var p = line.Split('\t');
                if (p.Length != 2 || !p[0].StartsWith("files/"))
                    continue;
                var entry = archive.GetEntry(p[0]);
                if (entry == null)
                    continue;
                var target = p[1];
                Outside.Real(Path.GetDirectoryName(target)); // Store edition: a save folder that isn't there yet is made for real
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using (var src = entry.Open())
                using (var dst = new FileStream(target, FileMode.Create))
                    src.CopyTo(dst);
                Program.Try(() => File.SetLastWriteTime(target, entry.LastWriteTime.LocalDateTime));
                restored++;
                put.Add(target);
            }
        }
        Outside.Landed(put); // Store edition: checked from outside that the game can see them
        return restored;
    }

    public static long Size(IEnumerable<string> files)
    {
        long n = 0;
        foreach (var f in files)
            Program.Try(() => n += new FileInfo(f).Length);
        return n;
    }

    // After a game closes: back it up in the background when automatic backups are on
    public static void AfterPlaying(Game g)
    {
        if (!Settings.AutoBackup || g == null)
            return;
        new Thread(
            () =>
                Program.Try(() =>
                {
                    Thread.Sleep(15000); // let the game finish writing its files
                    SaveManifest.Update();
                    int n;
                    Backup(g, out n);
                })
        )
        {
            IsBackground = true,
        }.Start();
    }
}
