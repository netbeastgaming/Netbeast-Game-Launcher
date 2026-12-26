// Netbeast - TikTok for streamer mode, through StreamElements SE.Live. TikTok has no API that other apps can use, but
// SE.Live (which streams to TikTok with TikTok's permission) keeps each platform's title and category in a settings file
// on this PC. Netbeast changes only the TikTok title/category there, and SE.Live sends them to TikTok when you go live.
// TikTok's categories are codes, so Netbeast learns them: pick a game's category in SE.Live once and it's remembered.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

static class SELiveTikTok
{
    internal static string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "obs-studio",
        "plugin_config",
        "obs-streamelements-core",
        "scoped_config_storage",
        "streamelements_multi-streaming"
    );
    static readonly object gate = new object();
    static string lastWritten,
        lastSeen;

    // SE.Live's destinations file that has a TikTok account in it (the newest, if there are several)
    public static string FindFile()
    {
        try
        {
            if (!Directory.Exists(Root))
                return null;
            return Directory
                .GetDirectories(Root)
                .Select(d => Path.Combine(d, "destinations.json"))
                .Where(File.Exists)
                .Where(f =>
                {
                    try
                    {
                        return File.ReadAllText(f).Contains("\"provider\":\"tiktok\"");
                    }
                    catch
                    {
                        return false;
                    }
                })
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    public static bool Found
    {
        get { return FindFile() != null; }
    }

    // ---------- reading and writing just the TikTok part ----------
    // The TikTok output's settings block: {"broadcastId":..,"destinationId":"<tiktok id>",..,"streamCategory":"..","streamTitle":".."}
    internal static Match Block(string json, string provider = "tiktok")
    {
        var all = Json.Parse(json) as List<object>;
        var dest = all == null ? null : all.FirstOrDefault(d => Json.At(d, "provider") as string == provider);
        var id = dest == null ? null : Json.At(dest, "id") as string;
        if (string.IsNullOrEmpty(id))
            return null;
        foreach (Match m in Regex.Matches(json, "\"auxiliaryData\":\\{([^{}]*)\\}"))
            if (m.Groups[1].Value.Contains("\"destinationId\":\"" + id + "\""))
                return m;
        return null;
    }

    internal static string Get(string block, string key)
    {
        var m = Regex.Match(block, "\"" + key + "\":\"((?:\\\\.|[^\"\\\\])*)\"");
        if (!m.Success)
            return null;
        try
        {
            return Regex.Unescape(m.Groups[1].Value);
        }
        catch
        {
            return m.Groups[1].Value;
        }
    }

    internal static string Put(string block, string key, string value)
    {
        var pair = "\"" + key + "\":\"" + StreamJson.Escape(value) + "\"";
        var rx = new Regex("\"" + key + "\":\"(?:\\\\.|[^\"\\\\])*\"");
        if (rx.IsMatch(block))
            return rx.Replace(block, pair.Replace("$", "$$"), 1);
        return block.Trim().Length == 0 ? pair : block + "," + pair;
    }

    // TikTok titles are limited to 32 bytes
    internal static string Fit(string title)
    {
        if (title == null)
            return null;
        var t = title;
        while (Encoding.UTF8.GetByteCount(t) > 32)
            t = t.Substring(0, t.Length - 1);
        if (t.Length > 0 && char.IsHighSurrogate(t[t.Length - 1]))
            t = t.Substring(0, t.Length - 1);
        return t;
    }

    public class Current
    {
        public string Category,
            Title,
            TwitchCategory;
    }

    public static Current Read()
    {
        var file = FindFile();
        if (file == null)
            return null;
        var json = File.ReadAllText(file, Encoding.UTF8).TrimStart('\uFEFF');
        var b = Block(json);
        if (b == null)
            return null;
        var tw = Block(json, "twitch");
        return new Current
        {
            Category = Get(b.Groups[1].Value, "streamCategory"),
            Title = Get(b.Groups[1].Value, "streamTitle"),
            TwitchCategory = tw == null ? null : Get(tw.Groups[1].Value, "streamCategory"),
        };
    }

    // Changes the TikTok category and/or title (null = leave it). Everything else in the file stays byte-for-byte the same.
    public static void Write(string category, string title, string twitchCategory = null)
    {
        lock (gate)
        {
            var file = FindFile();
            if (file == null)
                throw new InvalidOperationException("StreamElements SE.Live with TikTok wasn't found.");
            var bytes = File.ReadAllBytes(file);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var json = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            var b = Block(json);
            if (b == null)
                throw new InvalidOperationException("SE.Live's TikTok settings weren't found.");
            var inner = b.Groups[1].Value;
            if (category != null)
                inner = Put(inner, "streamCategory", category);
            if (title != null)
                inner = Put(inner, "streamTitle", Fit(title));
            var updated = json.Substring(0, b.Groups[1].Index) + inner + json.Substring(b.Groups[1].Index + b.Groups[1].Length);
            if (twitchCategory != null)
            { // keep SE.Live's saved Twitch category in step, so Go Live doesn't put back an old one
                var tw = Block(updated, "twitch");
                if (tw != null && Get(tw.Groups[1].Value, "streamCategory") != null)
                    updated =
                        updated.Substring(0, tw.Groups[1].Index)
                        + Put(tw.Groups[1].Value, "streamCategory", twitchCategory)
                        + updated.Substring(tw.Groups[1].Index + tw.Groups[1].Length);
            }
            if (updated == json)
                return;
            Json.Parse(updated); // never write anything that isn't valid JSON
            var backup = file + ".netbeast-backup";
            if (!File.Exists(backup))
                File.Copy(file, backup);
            var tmp = file + ".netbeast-tmp";
            var outBytes = Encoding.UTF8.GetBytes(updated);
            using (var f = File.Create(tmp))
            {
                if (bom)
                    f.Write(new byte[] { 0xEF, 0xBB, 0xBF }, 0, 3);
                f.Write(outBytes, 0, outBytes.Length);
            }
            File.Copy(tmp, file, true);
            File.Delete(tmp);
            if (category != null)
            {
                lastWritten = lastSeen = category;
                Remember("_written", category);
            }
        }
    }

    // ---------- remembering TikTok's category codes ----------
    static string IdleKey(string idle)
    {
        return "idle:" + (idle ?? "").Trim().ToLowerInvariant();
    }

    static Dictionary<string, string> Known()
    {
        var d = new Dictionary<string, string>();
        foreach (var part in (Settings.TikTokCategories ?? "").Split('&'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0)
                continue;
            try
            {
                var k = Uri.UnescapeDataString(part.Substring(0, eq));
                if (k.StartsWith("twitch:"))
                    continue; // matches learned by version 1.2's first TikTok build could be wrong: dropped
                d[k] = Uri.UnescapeDataString(part.Substring(eq + 1));
            }
            catch { }
        }
        return d;
    }

    static void Remember(string key, string code)
    {
        var d = Known();
        d[key] = code;
        Settings.TikTokCategories = string.Join(
            "&",
            d.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value)).ToArray()
        );
        Settings.Save();
    }

    internal static string KnownFor(Game g, string idle)
    {
        string c;
        return Known().TryGetValue(g != null ? g.Key : IdleKey(idle), out c) ? c : null;
    }

    // Called every few seconds. Netbeast only learns when YOU change the TikTok category in SE.Live: never from its own
    // changes and never from an old value left over. The pick is remembered for what's running now, and for the Twitch
    // category SE.Live has with it (Netbeast keeps that one matching the game), so other copies of the game are known too.
    public static void Learn(Game playing, string idle)
    {
        try
        {
            var now = Read();
            if (now == null || string.IsNullOrEmpty(now.Category))
                return;
            if (lastSeen == null)
            {
                lastSeen = now.Category;
                return;
            } // first look: just note it, learn nothing
            if (now.Category == lastSeen)
                return;
            lastSeen = now.Category;
            if (now.Category == lastWritten || now.Category == KnownKey("_written"))
                return; // Netbeast's own change
            Remember(playing != null ? playing.Key : IdleKey(idle), now.Category);
            if (!string.IsNullOrEmpty(now.TwitchCategory))
                Remember("tw:" + now.TwitchCategory, now.Category);
        }
        catch { }
    }

    static string KnownKey(string key)
    {
        string c;
        return Known().TryGetValue(key, out c) ? c : null;
    }

    // Streamer mode: set TikTok's category (when known) and title for the game, or for "not playing".
    // twitchCategory: the game's Twitch category ID when Twitch is connected (links to TikTok picks learned from SE.Live).
    public static string Switch(Game g, string idle, string title, string twitchCategory = null)
    {
        var code = KnownFor(g, idle) ?? (twitchCategory != null ? KnownKey("tw:" + twitchCategory) : null);
        var what = g != null ? g.Name : idle;
        if (code != null || title != null || twitchCategory != null)
            Write(code, title, twitchCategory);
        var now = Read();
        lastSeen = now != null ? now.Category : null; // only a change after this counts as your pick
        return code != null
            ? "category set for " + what + " in SE.Live (used at your next Go Live)"
            : "Netbeast doesn't know TikTok's category for " + what + " yet: pick it in SE.Live once and Netbeast will remember it";
    }
}
