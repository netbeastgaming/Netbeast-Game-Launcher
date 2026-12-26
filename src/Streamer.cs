// Netbeast - streamer mode: when a game starts, the stream's title and category switch to that game;
// when it closes, they go back to Just Chatting. Twitch sign-in uses Twitch's device code flow (no password or secret kept).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class StreamerMode
{
    public static event Action<string> Status; // what just happened, for the status line
    static int round;

    // Non-game categories to pick from (the box also takes any other category name)
    public static readonly string[] IdleCategories =
    {
        "Just Chatting",
        "Music",
        "Art",
        "Talk Shows & Podcasts",
        "Science & Technology",
        "Software and Game Development",
        "ASMR",
        "Food & Drink",
        "Sports",
        "Fitness & Health",
        "Travel & Outdoors",
        "Makers & Crafting",
        "Special Events",
        "Games + Demos",
    };

    public static string IdleCategory
    {
        get
        {
            var c = (Settings.StreamIdleCategory ?? "").Trim();
            return c == "" ? "Just Chatting" : c;
        }
    }

    public static string TitleFor(Game g)
    {
        var t = StreamSetups.Get(g).Title;
        if (t == "")
            t = (Settings.StreamPlayingTitle ?? "").Trim(); // the game's own first
        if (t == "")
            t = "Playing {game}";
        t = t.Replace("{game}", g.Name);
        return t.Length > 140 ? t.Substring(0, 140) : t; // Twitch titles are limited to 140 characters
    }

    static string IdleTitle()
    {
        var t = (Settings.StreamIdleTitle ?? "").Trim();
        if (t == "")
            t = IdleCategory;
        return t.Length > 140 ? t.Substring(0, 140) : t;
    }

    static bool AnyConnected
    {
        get
        {
            return (Settings.StreamTwitch && TwitchStream.Connected)
                || (Settings.StreamKick && KickStream.Connected)
                || (Settings.StreamYouTube && YouTubeStream.Connected)
                || (Settings.StreamRumble && RumbleStream.Connected)
                || (Settings.StreamTikTok && SELiveTikTok.Found);
        }
    }

    // No game running: make sure every connected platform shows the not-playing category (Just Chatting by default)
    public static void EnsureIdle()
    {
        if (Settings.StreamerMode && PlayTracker.Current == null && AnyConnected)
            Switch(null);
    }

    public static void GameStarted(Game g)
    {
        if (Settings.StreamerMode && g != null)
            Obs.SceneFor(g);
        if (Settings.StreamerMode && g != null && AnyConnected)
            Switch(g);
    }

    // Switched on or off by hand. On during a game: the stream follows it straight away (with no game, Netbeast's regular look-round does it).
    public static bool NothingConnected
    {
        get { return !AnyConnected; }
    }

    public static void Turn(bool on)
    {
        Settings.StreamerMode = on;
        Settings.Save();
        if (!on)
            Interlocked.Increment(ref round); // a change still on its way stops here
        else if (PlayTracker.Shown != null)
            GameStarted(PlayTracker.Shown);
    }

    public static void GameEnded()
    {
        if (Settings.StreamerMode)
            Obs.SceneFor(null);
        if (Settings.StreamerMode && AnyConnected)
            Switch(null);
    }

    // Changes each connected platform's category (and title, if that's turned on) in the background; a later change wins
    public static void Switch(Game g)
    {
        Switch(g, null);
    }

    const string NotLive = "stream is not live";
    static readonly string[] order = { "Twitch", "Kick", "YouTube", "Rumble", "TikTok" };
    static Dictionary<string, string> last = new Dictionary<string, string>(); // what each platform said last time
    static DateTime lookAgain = DateTime.MaxValue;

    // A platform that wasn't live may be by now: look again every few minutes, at that platform only (a category changed by hand elsewhere stays)
    public static void LookAgainIfDue()
    {
        if (!Settings.StreamerMode || DateTime.UtcNow < lookAgain)
            return;
        lookAgain = DateTime.MaxValue;
        string[] off;
        lock (order)
            off = last.Where(x => x.Value == NotLive).Select(x => x.Key).ToArray();
        if (off.Length > 0)
            Switch(PlayTracker.Shown, off);
    }

    static void Switch(Game g, string[] only)
    {
        int mine = Interlocked.Increment(ref round);
        new Thread(() =>
        {
            var said = new Dictionary<string, string>();
            var failed = new List<string>();
            var done = new List<string>();
            if (only != null)
                lock (order)
                    foreach (var x in last)
                        said[x.Key] = x.Value;
            var own = StreamSetups.Get(g);
            string title =
                !Settings.StreamChangeTitle && own.Title == "" ? null
                : g != null ? TitleFor(g)
                : IdleTitle();
            string wanted = g != null ? g.Name : IdleCategory;
            Action<string, Func<string>> each = (platform, work) =>
            {
                if (mine != round || (only != null && !only.Contains(platform)))
                    return;
                try
                {
                    var r = work();
                    if (r != null)
                        said[platform] = r;
                }
                catch (Exception x)
                {
                    said[platform] = "couldn't update (" + x.Message + ")";
                    if (platform != "TikTok")
                        failed.Add(platform);
                }
            };
            foreach (var p in StreamHealth.NeedReconnecting())
                done.Add(p + ": needs reconnecting");
            if (Settings.StreamTwitch && TwitchStream.Connected)
                each(
                    "Twitch",
                    () =>
                    {
                        if (Settings.StreamOnlyLive && !TwitchStream.Live())
                            return NotLive;
                        string found = null;
                        var cat = g != null ? TwitchStream.CategoryFor(g.Name, out found) : TwitchStream.CategoryNamed(IdleCategory);
                        if (cat == null && title == null && own.Tags == "" && StreamSetups.Yours == null)
                            return "no category called " + wanted;
                        TwitchStream.SetChannel(title, cat, own, own.Title != "" && !Settings.StreamChangeTitle);
                        return cat == null ? "title only (no category called " + wanted + ")" : (found ?? wanted);
                    }
                );
            if (Settings.StreamKick && KickStream.Connected)
                each(
                    "Kick",
                    () =>
                    {
                        string found;
                        var cat = KickStream.CategoryFor(wanted, out found);
                        if (cat == null && title == null)
                            return "no category called " + wanted;
                        KickStream.SetChannel(title, cat);
                        return cat == null ? "title only (no category called " + wanted + ")" : (found ?? wanted);
                    }
                );
            if (Settings.StreamYouTube && YouTubeStream.Connected)
                each(
                    "YouTube",
                    () =>
                    {
                        var cat = YouTubeStream.CategoryId(IdleCategory, g != null);
                        // offline, YouTube still keeps the next stream ready: that one gets the category too, so it's right from the start
                        try
                        {
                            if (YouTubeStream.SetBroadcast(title, cat) == "active")
                                return g != null ? "Gaming" : "category for " + IdleCategory;
                        }
                        catch (Exception x)
                        {
                            if (x.Message != YouTubeStream.NotEnabled)
                                throw;
                        } // a channel that hasn't got live streaming can't be live either
                        return NotLive;
                    }
                );
            if (Settings.StreamRumble && RumbleStream.Connected)
                each(
                    "Rumble",
                    () =>
                    {
                        var set = RumbleStream.SetCategory(g != null ? g.Name : null, IdleCategory);
                        return set ?? NotLive;
                    }
                );
            if (Settings.StreamTikTok && SELiveTikTok.Found)
                each(
                    "TikTok",
                    () =>
                    {
                        string twitchId = null;
                        if (TwitchStream.Connected)
                            Program.Try(() =>
                            {
                                string f;
                                twitchId = g != null ? TwitchStream.CategoryFor(g.Name, out f) : TwitchStream.CategoryNamed(IdleCategory);
                            });
                        return SELiveTikTok.Switch(g, IdleCategory, title, twitchId);
                    }
                );
            if (failed.Count > 0)
                StreamHealth.Run(failed); // was it signed out?
            if (mine != round)
                return;
            lock (order)
            {
                last = said;
                lookAgain = said.ContainsValue(NotLive) ? DateTime.UtcNow.AddMinutes(5) : DateTime.MaxValue;
            }
            foreach (var p in order)
                if (said.ContainsKey(p))
                    done.Add(p + ": " + said[p]);
            if (done.Count > 0)
                Report(mine, "Streamer mode \u2014 " + string.Join("  \u00B7  ", done.ToArray()));
        })
        {
            IsBackground = true,
        }.Start();
    }

    static void Report(int mine, string message)
    {
        if (mine != round)
            return;
        var s = Status;
        if (s != null)
            Program.Try(() => s(message));
    }
}

// ---------- shared: sign-in through the browser for Kick and YouTube ----------
// Their apps are made by the person (free) and need a Client ID and Client Secret, kept encrypted for this Windows account.
static class StreamAccounts
{
    static string File
    {
        get { return Path.Combine(Program.DataDir, "stream-accounts.dat"); }
    }
    static readonly object gate = new object();
    static Dictionary<string, string> values;

    static void Load()
    {
        if (values != null)
            return;
        values = new Dictionary<string, string>();
        try
        {
            if (!System.IO.File.Exists(File))
                return;
            var bytes = System.IO.File.ReadAllBytes(File);
            bytes = Secret.Unprotect(bytes);
            foreach (var line in Encoding.UTF8.GetString(bytes).Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq > 0)
                    values[line.Substring(0, eq)] = line.Substring(eq + 1);
            }
        }
        catch
        {
            values = new Dictionary<string, string>();
        }
    }

    public static string Get(string key)
    {
        lock (gate)
        {
            Load();
            string v;
            return values.TryGetValue(key, out v) ? v : "";
        }
    }

    public static void Set(params string[] pairs)
    {
        lock (gate)
        {
            Load();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                if (pairs[i + 1] == null)
                    values.Remove(pairs[i]);
                else
                    values[pairs[i]] = pairs[i + 1].Replace("\n", "");
            }
            var bytes = Encoding.UTF8.GetBytes(string.Join("\n", values.Select(kv => kv.Key + "=" + kv.Value).ToArray()));
            bytes = Secret.Protect(bytes);
            Directory.CreateDirectory(Program.DataDir);
            System.IO.File.WriteAllBytes(File, bytes);
        }
    }
}

static class StreamJson
{
    public static string Escape(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s ?? "")
        {
            if (c == '"' || c == '\\')
                sb.Append('\\').Append(c);
            else if (c < ' ')
                sb.AppendFormat("\\u{0:x4}", (int)c);
            else
                sb.Append(c);
        }
        return sb.ToString();
    }
}
