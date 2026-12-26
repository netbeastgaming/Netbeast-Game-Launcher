// Netbeast - moving an installed game to another drive. It's copied first, compared with the original, and only then switched over and deleted from the old place:
// whatever goes wrong before that, the game is still where it was. What's been copied is kept through a pause or a restart.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

static class GameMove
{
    public const string Temp = ".netbeast-moving";

    // Can Netbeast move this one? Steam's games, and the Epic ones no launcher keeps a record of
    public static bool Can(Game g)
    {
        return !Program.Linux
            && !g.NotInstalled
            && g.Folder != null
            && ((g.Store == "Steam" && Library.SteamRoot != null && Lib(g) != null) || Installs.Ours(g));
    }

    // The Steam library a game is in: ...\steamapps\common\<game>
    public static string Lib(Game g)
    {
        try
        {
            var common = Path.GetDirectoryName(g.Folder.TrimEnd('\\', '/'));
            return Path.GetFileName(common).Equals("common", StringComparison.OrdinalIgnoreCase)
                ? Path.GetDirectoryName(Path.GetDirectoryName(common))
                : null;
        }
        catch
        {
            return null;
        }
    }

    internal static Func<string, string, bool> Drives; // swappable for tests

    static bool Drive(string a, string b)
    {
        if (Drives != null)
            return Drives(a, b);
        return string.Equals(
            Path.GetPathRoot(Path.GetFullPath(a)),
            Path.GetPathRoot(Path.GetFullPath(b)),
            StringComparison.OrdinalIgnoreCase
        );
    }

    public class Pair
    {
        public string From,
            To;
        public string Tmp
        {
            get { return To + Temp; }
        }
    }

    // What goes where. Steam: the game, and its Workshop items
    internal static List<Pair> Pairs(Install j)
    {
        var o = new List<Pair>();
        if (j.Game.Store != "Steam")
        {
            o.Add(new Pair { From = j.From, To = j.Folder });
            return o;
        }
        var apps = Path.Combine(j.Folder, "steamapps");
        o.Add(new Pair { From = j.From, To = Path.Combine(apps, "common", Path.GetFileName(j.From.TrimEnd('\\', '/'))) });
        var old = Path.Combine(OldApps(j), "workshop", "content", j.Game.AppId);
        if (Directory.Exists(old))
            o.Add(new Pair { From = old, To = Path.Combine(apps, "workshop", "content", j.Game.AppId) });
        return o;
    }

    static string OldApps(Install j)
    {
        return Path.GetDirectoryName(Path.GetDirectoryName(j.From.TrimEnd('\\', '/')));
    }

    static string[] Notes(Install j)
    {
        return new[] { "appmanifest_" + j.Game.AppId + ".acf", Path.Combine("workshop", "appworkshop_" + j.Game.AppId + ".acf") };
    }

    public static long Size(string folder)
    {
        long n = 0;
        try
        {
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories))
                n += f.Length;
        }
        catch { }
        return n;
    }

    public static bool Begun(Install j)
    {
        try
        {
            return Pairs(j).Any(p => Directory.Exists(p.Tmp)) || File.Exists(j.Mark);
        }
        catch
        {
            return false;
        }
    }

    // Cancelled: only the copy goes
    public static void Undo(Install j)
    {
        if (File.Exists(j.Mark))
            return;
        foreach (var p in Pairs(j))
            if (p.Tmp.EndsWith(Temp) && Directory.Exists(p.Tmp))
                Program.Try(() =>
                {
                    foreach (var f in Directory.GetFiles(p.Tmp, "*", SearchOption.AllDirectories))
                        File.SetAttributes(f, FileAttributes.Normal);
                    Directory.Delete(p.Tmp, true);
                });
    }

    // Background thread. False: paused
    public static bool Run(Install j, Func<bool> stop, Action<string> phase)
    {
        var pairs = Pairs(j);
        bool steam = j.Game.Store == "Steam";
        if (!File.Exists(j.Mark))
        { // (the mark: everything is copied and the switch has begun)
            if (!Directory.Exists(j.From))
                throw new Exception("The game isn\u2019t in " + j.From + " anymore.");
            if (steam)
                Settled(j);
            foreach (var p in pairs)
            {
                if (Directory.Exists(p.To) && Directory.EnumerateFileSystemEntries(p.To).Any())
                    throw new Exception("There\u2019s already something in " + p.To + ". Move or delete that first.");
                if (Links(p.From))
                    throw new Exception("Part of this game is a link to another folder, so Netbeast leaves it where it is.");
            }
            bool rename = pairs.All(p => Drive(p.From, p.To));
            if (!rename)
            {
                long total = 0,
                    there = 0,
                    free = long.MaxValue;
                foreach (var p in pairs)
                {
                    total += Size(p.From);
                    if (Directory.Exists(p.Tmp))
                        there += Size(p.Tmp);
                }
                j.Total = total;
                j.Got = 0;
                Program.Try(() => free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(j.Folder))).AvailableFreeSpace);
                if (free < total - there + 500000000L)
                    throw new Exception(
                        "There isn\u2019t enough room on "
                            + Path.GetPathRoot(Path.GetFullPath(j.Folder)).TrimEnd('\\')
                            + ": it needs "
                            + Storage.Size(total - there)
                            + " and has "
                            + Storage.Size(free)
                            + "."
                    );
                phase("Copying");
                foreach (var p in pairs)
                    if (!Copy(p, j, stop, phase, true))
                        return false;
            }
            phase("Checking the copy");
            bool open = false;
            try
            {
                if (steam)
                {
                    if (Installs.SteamPlaying())
                        throw new Exception("Close the Steam game you\u2019re playing first: Steam has to restart.");
                    Settled(j);
                    open = LauncherCloser.IsOpen("Steam");
                    if (open)
                    {
                        phase("Restarting Steam out of sight");
                        if (!Installs.CloseSteam())
                            throw new Exception("Steam didn\u2019t close. Close it yourself, then press Resume.");
                    }
                    Settled(j);
                }
                if (!rename)
                    foreach (var p in pairs)
                    {
                        if (!Copy(p, j, stop, phase, false))
                            return false;
                        if (!Equal(p))
                            throw new Exception("The copy didn\u2019t come out the same. The game is still where it was; try again.");
                    } // anything that changed meanwhile
                phase("Switching over");
                Directory.CreateDirectory(Path.GetDirectoryName(j.Mark));
                File.WriteAllText(j.Mark, "switching");
                Switch(j, pairs, rename);
            }
            finally
            {
                if (open)
                {
                    LauncherCloser.OpenHidden("Steam");
                    LauncherCloser.KeepSteamDown();
                }
            }
        }
        else
        {
            bool open = steam && LauncherCloser.IsOpen("Steam");
            if (open && !Installs.CloseSteam())
                throw new Exception("Steam didn\u2019t close. Close it yourself, then press Resume.");
            try
            {
                Switch(j, pairs, pairs.All(p => Drive(p.From, p.To)));
            }
            finally
            {
                if (open)
                {
                    LauncherCloser.OpenHidden("Steam");
                    LauncherCloser.KeepSteamDown();
                }
            }
        }
        phase("Tidying up the old place");
        foreach (var p in pairs)
            if (Directory.Exists(p.From))
                Tidy(p);
        return true;
    }

    // Every step can be done again if it was cut off halfway
    static void Switch(Install j, List<Pair> pairs, bool rename)
    {
        foreach (var p in pairs)
        {
            var from = rename ? p.From : p.Tmp;
            if (!Directory.Exists(from))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(p.To));
            if (Directory.Exists(p.To) && !Directory.EnumerateFileSystemEntries(p.To).Any())
                Directory.Delete(p.To);
            Directory.Move(from, p.To);
        }
        if (j.Game.Store == "Steam")
            foreach (var n in Notes(j))
            {
                var a = Path.Combine(OldApps(j), n);
                var b = Path.Combine(j.Folder, "steamapps", n);
                if (!File.Exists(a))
                    continue;
                Directory.CreateDirectory(Path.GetDirectoryName(b));
                File.Copy(a, b, true);
                File.Delete(a);
            }
        Program.Try(() =>
        {
            var lo = LaunchOpts.Get(j.Game);
            if (lo == null)
                return;
            var a = j.From.TrimEnd('\\', '/');
            var b = pairs[0].To;
            Func<string, string> at = s =>
                s != null && s.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    ? b + s.Substring(a.Length)
                    : s;
            lo.Exe = at(lo.Exe);
            lo.Dir = at(lo.Dir);
            LaunchOpts.Set(j.Game, lo);
        }); // your own launch options go along
    }

    static void Settled(Install j)
    {
        var t = Installs.Read(Path.Combine(OldApps(j), Notes(j)[0]));
        if (t == "")
            throw new Exception("Steam\u2019s note about this game is missing. Check its files in Steam first.");
        if ((int)GameUpdate.Number(t, "StateFlags") != 4)
            throw new Exception("Steam still has to update this game. Let that finish first, then press Resume.");
    }

    static bool Links(string folder)
    {
        return new DirectoryInfo(folder)
            .EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
            .Any(f => (f.Attributes & FileAttributes.ReparsePoint) != 0 && (f.Attributes & (FileAttributes)0x400000) == 0);
    } // (0x400000: a file kept in the cloud, not a link)

    static IEnumerable<KeyValuePair<FileInfo, string>> Files(string from, string to)
    {
        var root = Path.GetFullPath(from).TrimEnd('\\', '/');
        return new DirectoryInfo(root)
            .EnumerateFiles("*", SearchOption.AllDirectories)
            .Select(f => new KeyValuePair<FileInfo, string>(f, Path.Combine(to, f.FullName.Substring(root.Length + 1))));
    }

    static bool Match(FileInfo a, string b)
    {
        var x = new FileInfo(b);
        return x.Exists && x.Length == a.Length && Math.Abs((x.LastWriteTimeUtc - a.LastWriteTimeUtc).TotalSeconds) < 3;
    }

    static bool Copy(Pair p, Install j, Func<bool> stop, Action<string> phase, bool count)
    {
        var buffer = new byte[1 << 20];
        Directory.CreateDirectory(p.Tmp);
        foreach (var d in Directory.GetDirectories(p.From, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(p.Tmp, d.Substring(p.From.TrimEnd('\\', '/').Length + 1)));
        foreach (var k in Files(p.From, p.Tmp).ToList())
        {
            if (stop())
                return false;
            var f = k.Key;
            f.Refresh();
            if (!f.Exists)
                continue;
            if (Match(f, k.Value))
            {
                if (count)
                    j.Got += f.Length;
                continue;
            }
            if (k.Value.Length > 255)
                throw new Exception("That folder\u2019s name is too long for this game\u2019s files. Pick a shorter place.");
            if (File.Exists(k.Value))
                File.SetAttributes(k.Value, FileAttributes.Normal);
            using (
                var a = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, FileOptions.SequentialScan)
            )
            using (var b = new FileStream(k.Value, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                int n;
                while ((n = a.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (!Traffic.Rest(stop, phase == null ? null : (Action<string>)(s => phase(s ?? "Copying"))))
                        return false;
                    b.Write(buffer, 0, n);
                    if (count)
                        j.Got += n;
                }
                b.Flush(true);
            }
            File.SetLastWriteTimeUtc(k.Value, f.LastWriteTimeUtc);
        }
        return true;
    }

    static bool Equal(Pair p)
    {
        var want = Files(p.From, p.Tmp).ToList();
        if (want.Any(k => !Match(k.Key, k.Value)))
            return false;
        var names = new HashSet<string>(want.Select(k => Path.GetFullPath(k.Value)), StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.GetFiles(p.Tmp, "*", SearchOption.AllDirectories))
            if (!names.Contains(Path.GetFullPath(f)))
                File.Delete(f); // gone from the original since it was copied
        return true;
    }

    // The old copy: only files that really are in the new place, then the folders left empty
    static void Tidy(Pair p)
    {
        foreach (var k in Files(p.From, p.To).ToList())
            Program.Try(() =>
            {
                if (!Match(k.Key, k.Value))
                    return;
                k.Key.Attributes = FileAttributes.Normal;
                k.Key.Delete();
            });
        foreach (
            var d in Directory
                .GetDirectories(p.From, "*", SearchOption.AllDirectories)
                .Concat(new[] { p.From })
                .OrderByDescending(d => d.Length)
        )
            Program.Try(() =>
            {
                if (!Directory.EnumerateFileSystemEntries(d).Any())
                    Directory.Delete(d);
            });
    }
}
