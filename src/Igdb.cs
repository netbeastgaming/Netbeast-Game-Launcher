// Netbeast - game details and cover art from IGDB (igdb.com), using the person's own free Twitch developer keys
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

class IgdbGame
{
    public long Id;
    public string Name,
        Summary,
        Url,
        CoverId,
        Developer,
        Genres,
        Platforms;
    public DateTime? Released;
    public double Rating; // 0-100, 0 when unknown
    public int Votes;
    public double MainHours,
        FullHours; // how long it takes to finish: the main story, and everything. 0 when unknown
}

static class Igdb
{
    public const string KeysPage = "https://dev.twitch.tv/console/apps";
    static readonly string keyFile = Path.Combine(Program.DataDir, "igdb-keys.dat");
    static readonly string missFile = Path.Combine(Program.DataDir, "igdb-not-found-2.txt");
    static string CoverDir
    {
        get { return Path.Combine(Program.DataDir, "covers"); }
    }
    static readonly object gate = new object();
    static string clientId,
        secret,
        token;
    static DateTime tokenUntil;
    static volatile bool loaded;
    static long lastCall; // IGDB allows 4 requests a second
    static HashSet<string> misses;

    // ---------- keys ----------
    // Read once. With a lock of its own: whoever only asks "signed in?" never waits for a conversation with the server
    static readonly object reading = new object();

    static void Load()
    {
        if (loaded)
            return;
        lock (reading)
            if (!loaded)
                try
                {
                    ReadSaved();
                }
                finally
                {
                    loaded = true;
                }
    }

    static void ReadSaved()
    {
        try
        {
            if (!File.Exists(keyFile))
                return;
            var p = Encoding.UTF8.GetString(Protect(File.ReadAllBytes(keyFile), false)).Split('\n');
            if (p.Length >= 2)
            {
                clientId = p[0];
                secret = p[1];
            }
        }
        catch
        {
            clientId = secret = null;
        }
    }

    static byte[] Protect(byte[] data, bool protect)
    {
        return protect ? Secret.Protect(data) : Secret.Unprotect(data);
    }

    public static bool Ready
    {
        get
        {
            Load();
            return !string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(secret);
        }
    }

    // Saves the keys after checking them with Twitch; returns an error message, or null when they work
    public static string SetKeys(string id, string key)
    {
        id = (id ?? "").Trim();
        key = (key ?? "").Trim();
        if (id == "" || key == "")
            return "Enter both the Client ID and the Client Secret.";
        string t;
        DateTime until;
        try
        {
            t = NewToken(id, key, out until);
        }
        catch (WebException x)
        {
            var r = x.Response as HttpWebResponse;
            if (r != null && ((int)r.StatusCode == 400 || (int)r.StatusCode == 403))
                return "Twitch didn't accept those keys. Check the Client ID and Client Secret.";
            return "Couldn't reach Twitch: " + x.Message;
        }
        catch (Exception x)
        {
            return x.Message;
        }
        lock (gate)
        {
            clientId = id;
            secret = key;
            token = t;
            tokenUntil = until;
            loaded = true;
            Directory.CreateDirectory(Program.DataDir);
            File.WriteAllBytes(keyFile, Protect(Encoding.UTF8.GetBytes(id + "\n" + key), true));
            misses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Program.Try(() => File.Delete(missFile));
        }
        return null;
    }

    public static void ClearKeys()
    {
        lock (gate)
        {
            clientId = secret = token = null;
            loaded = true;
            Program.Try(() => File.Delete(keyFile));
        }
    }

    static string NewToken(string id, string key, out DateTime until)
    {
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded";
            var json = w.UploadString(
                "https://id.twitch.tv/oauth2/token",
                "client_id=" + Uri.EscapeDataString(id) + "&client_secret=" + Uri.EscapeDataString(key) + "&grant_type=client_credentials"
            );
            var t = Json.Text(json, "access_token");
            if (t == "")
                throw new Exception("Twitch didn't return a token.");
            double secs;
            double.TryParse(Json.Number(json, "expires_in"), NumberStyles.Float, CultureInfo.InvariantCulture, out secs);
            until = DateTime.UtcNow.AddSeconds(Math.Max(60, secs - 300));
            return t;
        }
    }

    // ---------- requests ----------
    static string Query(string endpoint, string body)
    {
        string id,
            t;
        lock (gate)
        {
            Load();
            if (string.IsNullOrEmpty(clientId))
                throw new InvalidOperationException("IGDB isn't set up.");
            if (token == null || DateTime.UtcNow > tokenUntil)
                token = NewToken(clientId, secret, out tokenUntil);
            id = clientId;
            t = token;
            // space requests out to stay under IGDB's limit
            long wait = lastCall + 260 - Environment.TickCount;
            if (wait > 0 && wait < 1000)
                Thread.Sleep((int)wait);
            lastCall = Environment.TickCount;
        }
        try
        {
            return Post(endpoint, body, id, t);
        }
        catch (WebException x)
        {
            var r = x.Response as HttpWebResponse;
            if (r == null || (int)r.StatusCode != 401)
                throw;
            lock (gate)
            {
                token = NewToken(clientId, secret, out tokenUntil);
                t = token;
            } // token ended early: get a new one once
            return Post(endpoint, body, id, t);
        }
    }

    static string Post(string endpoint, string body, string id, string t)
    {
        using (var w = Web.Client())
        {
            w.Headers["Client-ID"] = id;
            w.Headers[HttpRequestHeader.Authorization] = "Bearer " + t;
            w.Headers[HttpRequestHeader.Accept] = "application/json";
            return w.UploadString("https://api.igdb.com/v4/" + endpoint, body);
        }
    }

    const string Fields =
        "fields name,summary,url,first_release_date,total_rating,total_rating_count,cover.image_id,genres.name,platforms.name,involved_companies.developer,involved_companies.company.name;";

    // ---------- how long a game takes to finish (the times IGDB's own players sent in) ----------
    public static void TimeToBeat(IgdbGame g)
    {
        const string what = "fields normally,completely; limit 1; where ";
        string json;
        try
        {
            json = Query("game_time_to_beats", what + "game_id = " + g.Id + ";");
        }
        catch (WebException)
        {
            json = Query("game_time_to_beats", what + "game = " + g.Id + ";"); // (the game's field has gone by both names)
        }
        ReadTime(json, g);
    }

    // IGDB gives seconds: "normally" for the main story at an ordinary pace, "completely" for everything
    internal static void ReadTime(string json, IgdbGame g)
    {
        var all = Json.Parse(json) as List<object>;
        var d = all == null || all.Count == 0 ? null : all[0] as Dictionary<string, object>;
        if (d == null)
            return;
        g.MainHours = Num(d, "normally") / 3600.0;
        g.FullHours = Num(d, "completely") / 3600.0;
    }

    // "Time to finish:  about 12 hours (38 hours for everything)", or null when IGDB doesn't know
    internal static string TimeLine(IgdbGame g)
    {
        Func<double, string> hours = h =>
        {
            int n = Math.Max(1, (int)Math.Round(h));
            return n + (n == 1 ? " hour" : " hours");
        };
        if (g.MainHours <= 0 && g.FullHours <= 0)
            return null;
        if (g.MainHours <= 0)
            return "Time to finish:  about " + hours(g.FullHours) + " for everything";
        bool more = g.FullHours > 0 && Math.Round(g.FullHours) > Math.Round(g.MainHours);
        return "Time to finish:  about " + hours(g.MainHours) + (more ? " (" + hours(g.FullHours) + " for everything)" : "");
    }

    // The best IGDB match for a game name, or null
    public static IgdbGame Find(string name)
    {
        var clean = Clean(name);
        if (clean == "")
            return null;
        var json = Query("games", "search \"" + clean.Replace("\\", "").Replace("\"", "") + "\"; " + Fields + " limit 10;");
        return Best(Parse(json), clean);
    }

    public static IgdbGame Best(List<IgdbGame> list, string clean)
    {
        if (list.Count == 0)
            return null;
        var key = Key(clean);
        // an exact name match first (PC releases preferred), then IGDB's own best result
        return list.FirstOrDefault(g => Key(g.Name) == key && (g.Platforms ?? "").Contains("PC"))
            ?? list.FirstOrDefault(g => Key(g.Name) == key)
            ?? list.First();
    }

    public static List<IgdbGame> Parse(string json)
    {
        var result = new List<IgdbGame>();
        var all = Json.Parse(json) as List<object>;
        if (all == null)
            return result;
        foreach (var o in all)
        {
            var d = o as Dictionary<string, object>;
            if (d == null)
                continue;
            var g = new IgdbGame
            {
                Id = (long)Num(d, "id"),
                Name = Str(d, "name"),
                Summary = Str(d, "summary"),
                Url = Str(d, "url"),
                Rating = Num(d, "total_rating"),
                Votes = (int)Num(d, "total_rating_count"),
                CoverId = Json.At(d, "cover.image_id") as string,
            };
            double when = Num(d, "first_release_date");
            if (when > 0)
                g.Released = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(when).Date; // IGDB gives the day as midnight UTC
            g.Genres = string.Join(", ", Names(d, "genres").ToArray());
            g.Platforms = string.Join(", ", Names(d, "platforms").ToArray());
            var companies = Json.At(d, "involved_companies") as List<object>;
            if (companies != null)
            {
                var devs = companies
                    .Where(c => Json.At(c, "developer") is bool && (bool)Json.At(c, "developer"))
                    .Select(c => Json.At(c, "company.name") as string)
                    .Where(n => !string.IsNullOrEmpty(n))
                    .Distinct()
                    .ToArray();
                g.Developer = string.Join(", ", devs);
            }
            if (!string.IsNullOrEmpty(g.Name))
                result.Add(g);
        }
        return result;
    }

    static string Str(Dictionary<string, object> d, string k)
    {
        object v;
        return d.TryGetValue(k, out v) && v is string ? (string)v : "";
    }

    static double Num(Dictionary<string, object> d, string k)
    {
        object v;
        return d.TryGetValue(k, out v) && v is double ? (double)v : 0;
    }

    static IEnumerable<string> Names(Dictionary<string, object> d, string k)
    {
        var list = Json.At(d, k) as List<object>;
        if (list == null)
            yield break;
        foreach (var x in list)
        {
            var n = Json.At(x, "name") as string;
            if (!string.IsNullOrEmpty(n))
                yield return n;
        }
    }

    // Store names carry extras IGDB doesn't: trademark signs, "Game of the Year Edition" and so on
    public static string Clean(string name)
    {
        var s = Regex.Replace(name ?? "", "[\u00AE\u2122\u00A9]", "");
        s = Regex.Replace(
            s,
            @"\s*[-:\u2013]?\s*\b(Game of the Year|GOTY|Definitive|Deluxe|Ultimate|Complete|Enhanced|Remastered|Anniversary|Gold|Standard|Digital Deluxe|Director's Cut)\b( Edition)?\s*$",
            "",
            RegexOptions.IgnoreCase
        );
        s = Regex.Replace(s, @"\s*\((PC|Windows|Game Preview)\)\s*$", "", RegexOptions.IgnoreCase);
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    internal static string Key(string name)
    {
        return Regex.Replace((name ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
    }

    public static string CoverUrl(string imageId, string size = "t_cover_big")
    {
        return "https://images.igdb.com/igdb/image/upload/" + size + "/" + imageId + ".jpg";
    }

    // ---------- covers for games that have none ----------
    static string Slug(string name)
    {
        using (var sha = SHA1.Create())
            return "igdb-"
                + BitConverter
                    .ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Key(name))))
                    .Replace("-", "")
                    .Substring(0, 16)
                    .ToLowerInvariant();
    }

    // A cover for the game, from Netbeast's saved copy or IGDB; null when IGDB isn't set up or has none
    public static Image Cover(string name)
    {
        if (!Ready || string.IsNullOrWhiteSpace(name))
            return null;
        var file = Path.Combine(CoverDir, Slug(name) + ".jpg");
        if (File.Exists(file))
            return Library.FitCover(file);
        lock (gate)
        {
            if (misses == null)
                misses = new HashSet<string>(
                    File.Exists(missFile) ? File.ReadAllLines(missFile) : new string[0],
                    StringComparer.OrdinalIgnoreCase
                );
            if (misses.Contains(Key(name)))
                return null;
        }
        var g = Find(name);
        if (g == null || string.IsNullOrEmpty(g.CoverId))
        {
            lock (gate)
            {
                if (misses.Add(Key(name)))
                    Program.Try(() => File.AppendAllText(missFile, Key(name) + Environment.NewLine));
            }
            return null;
        }
        var bytes = Web.Bytes(CoverUrl(g.CoverId));
        Directory.CreateDirectory(CoverDir);
        File.WriteAllBytes(file, bytes);
        return Library.FitCover(file);
    }
}

// "Game info" window: IGDB's details for one game
class GameInfoWindow : Form
{
    readonly Game game;
    readonly PictureBox cover = new PictureBox
    {
        Location = new Point(24, 24),
        Size = new Size(198, 280),
        SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.FromArgb(24, 26, 36),
    };
    readonly Label title = new Label
    {
        Location = new Point(244, 22),
        Size = new Size(470, 64),
        Font = Theme.Font(18, FontStyle.Bold),
        UseMnemonic = false,
    };
    readonly Label facts = new Label
    {
        Location = new Point(246, 90),
        Size = new Size(468, 114),
        ForeColor = Color.Gainsboro,
        UseMnemonic = false,
    };
    readonly Label rating = new Label
    {
        Location = new Point(246, 206),
        Size = new Size(468, 26),
        Font = Theme.Font(11, FontStyle.Bold),
        ForeColor = Theme.Gold,
        UseMnemonic = false,
    };
    readonly TextBox summary = new TextBox
    {
        Location = new Point(24, 324),
        Size = new Size(690, 190),
        Multiline = true,
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        ScrollBars = ScrollBars.Vertical,
    };
    readonly LinkLabel link = new LinkLabel
    {
        Location = new Point(246, 246),
        AutoSize = true,
        LinkColor = Theme.Cyan,
        ActiveLinkColor = Color.White,
        Visible = false,
    };
    string url;

    GameInfoWindow(Game g)
    {
        game = g;
        Text = g.Name + " - Game info";
        ClientSize = new Size(740, 590);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        summary.BackColor = Theme.Bg;
        summary.ForeColor = Color.Gainsboro;
        summary.Font = Theme.Font(10.5f);
        if (g.Cover != null)
            cover.Image = g.Cover;
        title.Text = g.Name;
        facts.Text = Igdb.Ready ? "Looking up " + g.Name + " on IGDB\u2026" : "";
        link.Text = "Open on IGDB.com";
        link.LinkClicked += delegate
        {
            if (url != null)
                Program.Try(() => Program.Open(url));
        };
        var close = Theme.FlatButton("Close", 110, 36);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Location = new Point(740 - 24 - 110, 534);
        close.DialogResult = DialogResult.OK;
        AcceptButton = close;
        CancelButton = close;
        Controls.AddRange(new Control[] { cover, title, facts, rating, link, summary, close });
        if (!Igdb.Ready)
        {
            facts.Text =
                "Game details come from IGDB.com. To turn this on, add your free Twitch developer keys in Settings \u2192 Games \u2192 IGDB.";
            facts.Height = 70;
            var open = Theme.FlatButton("Open Settings", 150, 36);
            open.TextAlign = ContentAlignment.MiddleCenter;
            open.Padding = Padding.Empty;
            open.BackColor = Theme.Accent;
            open.Location = new Point(246, 170);
            open.DialogResult = DialogResult.Retry;
            Controls.Add(open);
            summary.Visible = false;
            return;
        }
        Shown += delegate
        {
            Lookup();
        };
    }

    void Lookup()
    {
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                IgdbGame found = null;
                string error = null;
                Image art = null;
                try
                {
                    found = Igdb.Find(game.Name);
                    if (found != null)
                        Program.Try(() => Igdb.TimeToBeat(found)); // (the rest shows without it)
                    if (found != null && !string.IsNullOrEmpty(found.CoverId))
                        Program.Try(() =>
                        {
                            using (var ms = new MemoryStream(Web.Bytes(Igdb.CoverUrl(found.CoverId))))
                                art = new Bitmap(Image.FromStream(ms));
                        });
                }
                catch (Exception x)
                {
                    error = x.Message;
                }
                Program.Try(() => BeginInvoke((Action)(() => Show(found, error, art))));
            }
        );
    }

    void Show(IgdbGame g, string error, Image art)
    {
        if (error != null)
        {
            facts.Text = "Couldn't reach IGDB: " + error;
            return;
        }
        if (g == null)
        {
            facts.Text = "IGDB has no game called \u201C" + Igdb.Clean(game.Name) + "\u201D.";
            return;
        }
        if (art != null)
            cover.Image = art;
        title.Text = g.Name;
        var lines = new List<string>();
        if (g.Released.HasValue)
            lines.Add("Released:  " + g.Released.Value.ToString("D"));
        if (!string.IsNullOrEmpty(g.Developer))
            lines.Add("Developer:  " + g.Developer);
        if (!string.IsNullOrEmpty(g.Genres))
            lines.Add("Genres:  " + g.Genres);
        var time = Igdb.TimeLine(g);
        if (time != null)
            lines.Add(time);
        if (!string.IsNullOrEmpty(g.Platforms))
            lines.Add("Platforms:  " + g.Platforms);
        facts.Text = string.Join("\n", lines.ToArray());
        rating.Text = g.Rating > 0 ? "\u2605 " + Math.Round(g.Rating) + " / 100" + (g.Votes > 0 ? "   (" + g.Votes + " ratings)" : "") : "";
        summary.Text = string.IsNullOrEmpty(g.Summary) ? "No description on IGDB." : g.Summary.Replace("\n", "\r\n");
        url = g.Url;
        link.Visible = !string.IsNullOrEmpty(url);
    }

    // Returns true when the person asked to open Settings
    public static bool Open(IWin32Window owner, Game g)
    {
        using (var w = new GameInfoWindow(g))
            return w.ShowDialog(owner) == DialogResult.Retry;
    }
}
