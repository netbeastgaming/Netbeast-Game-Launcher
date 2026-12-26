// Netbeast - the library as it was last time: the games and their covers, so they're on screen straight away when Netbeast starts.
// The real scan runs behind them and puts right whatever has changed. library.txt has one game per line; library-art has their pictures.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

static class Remembered
{
    static readonly string file = Path.Combine(Program.DataDir, "library.txt"),
        art = Path.Combine(Program.DataDir, "library-art");
    const string First = "Netbeast library 1";
    static readonly object gate = new object();

    // everything a scan finds out about a game (its pictures and the list of copies are handled apart)
    static readonly FieldInfo[] fields = typeof(Game).GetFields(BindingFlags.Public | BindingFlags.Instance);
    static readonly FieldInfo[] plain = fields
        .Where(f =>
            f.FieldType == typeof(string)
            || f.FieldType == typeof(long)
            || f.FieldType == typeof(bool)
            || f.FieldType == typeof(double)
            || f.FieldType == typeof(DateTime?)
        )
        .ToArray();

    // ---------- the list ----------
    static string Write(object v)
    {
        if (v == null)
            return null;
        if (v is bool)
            return (bool)v ? "1" : null;
        if (v is long)
            return (long)v == 0 ? null : ((long)v).ToString(CultureInfo.InvariantCulture);
        if (v is double)
            return (double)v == 0 ? null : ((double)v).ToString("R", CultureInfo.InvariantCulture);
        if (v is DateTime)
            return ((DateTime)v).ToBinary().ToString(CultureInfo.InvariantCulture);
        return ((string)v).Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");
    }

    static object Read(Type t, string s)
    {
        if (t == typeof(bool))
            return s == "1";
        if (t == typeof(long))
            return long.Parse(s, CultureInfo.InvariantCulture);
        if (t == typeof(double))
            return double.Parse(s, CultureInfo.InvariantCulture);
        if (t == typeof(DateTime?))
            return (DateTime?)DateTime.FromBinary(long.Parse(s, CultureInfo.InvariantCulture));
        var b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 == s.Length)
            {
                b.Append(s[i]);
                continue;
            }
            char c = s[++i];
            b.Append(
                c == 't' ? '\t'
                : c == 'r' ? '\r'
                : c == 'n' ? '\n'
                : c
            );
        }
        return b.ToString();
    }

    internal static string Line(Game g)
    {
        return string.Join(
            "\t",
            plain
                .Select(f => new { f.Name, Value = Write(f.GetValue(g)) })
                .Where(x => x.Value != null)
                .Select(x => x.Name + "=" + x.Value)
                .ToArray()
        );
    }

    internal static Game Parse(string line)
    {
        var g = new Game();
        foreach (var part in line.Split('\t'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0)
                continue;
            var f = plain.FirstOrDefault(x => x.Name == part.Substring(0, eq));
            if (f != null)
                f.SetValue(g, Read(f.FieldType, part.Substring(eq + 1)));
        }
        return string.IsNullOrEmpty(g.Name) || string.IsNullOrEmpty(g.Store) ? null : g;
    }

    public static void Save(List<Game> games)
    {
        lock (gate)
            Program.Try(() =>
            {
                var text = First + "\n" + string.Join("\n", games.Select(Line).ToArray()) + "\n";
                if (File.Exists(file) && File.ReadAllText(file) == text)
                    return;
                var tmp = file + ".new";
                File.WriteAllText(tmp, text);
                if (File.Exists(file))
                    File.Delete(file);
                File.Move(tmp, file);
            });
        Program.Try(() =>
        { // pictures of games gone for two months
            if (!Directory.Exists(art))
                return;
            var keep = new HashSet<string>(games.Select(g => Name(g.Key)));
            foreach (var f in Directory.GetFiles(art))
                if (!keep.Contains(Path.GetFileNameWithoutExtension(f)) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays > 60)
                    File.Delete(f);
        });
    }

    // Last time's games with their pictures; an empty list the first time, or when the file can't be used
    public static List<Game> Load()
    {
        var list = new List<Game>();
        lock (gate)
            Program.Try(() =>
            {
                if (!File.Exists(file))
                    return;
                var lines = File.ReadAllLines(file);
                if (lines.Length == 0 || lines[0] != First)
                    return;
                foreach (var l in lines.Skip(1))
                    Program.Try(() =>
                    {
                        var g = l == "" ? null : Parse(l);
                        if (g == null || Settings.Hidden.Contains(g.Store) || (g.Store == "Added" && !Settings.Added.Contains(g.Target)))
                            return;
                        list.Add(g);
                    });
            });
        list = list.GroupBy(g => g.Key).Select(x => x.First()).ToList();
        foreach (var g in list)
        {
            var game = g;
            Program.Try(() =>
            {
                game.Cover = Picture(game, ".jpg");
                if (game.Cover == null)
                    game.Logo = Picture(game, ".png");
                game.OldArt = true;
            });
        }
        Program.Try(() => Storage.Mark(list));
        Program.Try(() => PlayHistory.Apply(list));
        return list;
    }

    // ---------- the pictures, at the size they're shown ----------
    static string Name(string key)
    {
        using (var sha = SHA1.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "").ToLowerInvariant();
    }

    static Image Picture(Game g, string kind)
    {
        var f = Path.Combine(art, Name(g.Key) + kind);
        if (!File.Exists(f))
            return null;
        try
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(f)))
            using (var img = Image.FromStream(ms))
                return new Bitmap(img);
        }
        catch
        {
            Program.Try(() => File.Delete(f));
            return null;
        } // damaged: made again after the scan
    }

    // Called before the picture is on screen: Windows can't save one that's being drawn
    static void Keep(Game g)
    {
        Program.Try(() =>
        {
            var pic = g.Cover ?? g.Logo;
            if (pic == null)
                return;
            byte[] data;
            using (var ms = new MemoryStream())
            {
                if (g.Cover == null)
                    pic.Save(ms, ImageFormat.Png);
                else
                    using (var how = new EncoderParameters(1))
                    {
                        how.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
                        pic.Save(ms, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), how);
                    }
                data = ms.ToArray();
            }
            var f = Path.Combine(art, Name(g.Key) + (g.Cover != null ? ".jpg" : ".png"));
            if (File.Exists(f) && File.ReadAllBytes(f).SequenceEqual(data))
                return;
            Directory.CreateDirectory(art);
            var tmp = f + ".new";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(f))
                File.Delete(f);
            File.Move(tmp, f);
        });
    }

    // Finds a game's picture again. The one it has stays until there's a better one, so a cover never turns back into a plain tile. True when it changed
    public static bool LoadArt(Game g)
    {
        var found = g.Bare();
        Library.LoadArt(found);
        g.OldArt = false;
        if (found.Cover == null && (found.Logo == null || g.Cover != null))
            return false;
        Keep(found);
        if (found.Cover != null)
            g.Cover = found.Cover;
        else
            g.Logo = found.Logo;
        return true;
    }

    // ---------- a new scan next to the list on screen ----------
    // Games that were there already stay the same objects (their tiles and pictures with them) and only take over what the scan found
    public static List<Game> Merge(List<Game> old, List<Game> now)
    {
        var was = old.GroupBy(g => g.Key).ToDictionary(x => x.Key, x => x.First());
        var same = new Dictionary<Game, Game>();
        foreach (var n in now)
        {
            Game o;
            if (was.TryGetValue(n.Key, out o) && o != n)
                same[n] = o;
        }
        Func<Game, Game> swap = g =>
        {
            Game o;
            return same.TryGetValue(g, out o) ? o : g;
        };
        foreach (var n in now)
            if (n.Copies != null)
                n.Copies = n.Copies.Select(swap).ToList();
        foreach (var p in same)
        foreach (var f in fields)
            if (f.Name != "Cover" && f.Name != "Logo")
                f.SetValue(p.Value, f.GetValue(p.Key));
        return now.Select(swap).ToList();
    }

    // What the tiles show and are sorted by: when this is the same, there's nothing to draw again
    public static string Look(List<Game> games)
    {
        return string.Join(
            "\n",
            games
                .Select(g =>
                    g.Key
                    + "\t"
                    + g.Name
                    + "\t"
                    + g.Drive
                    + "\t"
                    + g.Size
                    + "\t"
                    + (g.LastPlayed.HasValue ? g.LastPlayed.Value.Ticks : 0)
                    + "\t"
                    + Math.Round(g.MinutesPlayed, 1).ToString(CultureInfo.InvariantCulture)
                    + "\t"
                    + g.NoLauncher
                    + g.NotInstalled
                    + "\t"
                    + (g.Copies == null ? 0 : g.Copies.Count)
                    + "\t"
                    + g.Platform
                )
                .ToArray()
        );
    }
}
