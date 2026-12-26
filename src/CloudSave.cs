// Netbeast - cloud save: keeps settings, collections, ratings, notes and playtime the same on every PC, through a folder the person
// already syncs (OneDrive, Dropbox, Google Drive...). Netbeast has no server and no sign-in for this; it only reads and writes files there.
//
// Each PC writes one file of its own ("netbeast-<id>.txt"), so two PCs can never overwrite each other. Every value carries the time it was
// changed. When Netbeast starts it reads all the files and the newest change to each value wins; play time is counted per PC and added up.
// Never included: account sign-ins, webhooks, anything that names a program to run, and things that belong to one PC (microphone, display, folders).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class CloudSave
{
    class Val
    {
        public string V;
        public long T;
    } // V null = removed

    class State : Dictionary<string, Val>
    {
        public State()
            : base(StringComparer.OrdinalIgnoreCase) { }
    }

    const string Header = "netbeast-cloud-save 1",
        SubFolder = "Netbeast cloud save";

    static string DataFile(string name)
    {
        return Path.Combine(Program.DataDir, name);
    }

    static string ConfigFile
    {
        get { return DataFile("cloud.txt"); }
    }
    static string StateFile
    {
        get { return DataFile("cloud-state.txt"); }
    }

    // settings that make sense on every PC (one value each)
    static readonly HashSet<string> Single = new HashSet<string>
    {
        "city",
        "autoClose",
        "checkUpdates",
        "showNews",
        "driveRescan",
        "controller",
        "epicDirect",
        "steamDirect",
        "listView",
        "theme",
        "accent",
        "sort",
        "autoBackup",
        "hoverCard",
        "transparent",
        "opacity",
        "discordRpc",
        "discordIdle",
        "discordAppId",
        "overlayCorner",
        "minimizeLaunchers",
        "streamPlaying",
        "streamIdle",
        "streamIdleCategory",
        "streamChangeTitle",
        "streamOnlyLive",
        "tiktokCategories",
        "playerSpotify",
        "menuSounds",
        "introSound",
        "holidayThemes",
        "voiceStrictness",
        "voiceGames",
        "voiceConfirmOpen",
        "wrappedShown",
    };
    static readonly Dictionary<string, char> Sets = new Dictionary<string, char>
    {
        { "hidden", ',' },
        { "favorites", '|' },
        { "wishlist", '|' },
        { "hiddenGames", '|' },
        { "subscriptions", '|' },
    };
    static readonly HashSet<string> Maps = new HashSet<string> { "completion", "ratings" }; // key>value|key>value
    static readonly HashSet<string> Lines = new HashSet<string> { "wishlistExtra", "preset" }; // one line each
    const char S = '\u0001'; // between the parts of a name

    static readonly object gate = new object();
    static string folder = "",
        id = "",
        join = ""; // join: "cloud" or "pc" = joining a save at the next start
    static volatile bool loaded,
        pushedOnce;
    static string seen = "";
    public static string Note = "";
    public static DateTime LastSaved;

    // Read once. With a lock of its own: whoever only asks "signed in?" never waits for a conversation with the server
    static readonly object reading = new object();

    static void LoadConfig()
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
        Program.Try(() =>
        {
            if (!File.Exists(ConfigFile))
                return;
            foreach (var l in File.ReadAllLines(ConfigFile))
            {
                if (l.StartsWith("folder="))
                    folder = l.Substring(7);
                else if (l.StartsWith("id="))
                    id = l.Substring(3);
                else if (l.StartsWith("join="))
                    join = l.Substring(5);
            }
        });
        if (id.Length != 12 || !id.All(char.IsLetterOrDigit))
            id = Guid.NewGuid().ToString("N").Substring(0, 12);
    }

    static void SaveConfig()
    {
        Directory.CreateDirectory(Program.DataDir);
        File.WriteAllLines(ConfigFile, new[] { "folder=" + folder, "id=" + id, "join=" + join });
    }

    public static bool On
    {
        get
        {
            LoadConfig();
            return folder != "";
        }
    }
    public static string Folder
    {
        get
        {
            LoadConfig();
            return folder;
        }
    }
    static string MyFile
    {
        get { return Path.Combine(folder, "netbeast-" + id + ".txt"); }
    }

    internal static string InFolder(string chosen)
    {
        return string.Equals(Path.GetFileName(chosen.TrimEnd('\\', '/')), SubFolder, StringComparison.OrdinalIgnoreCase)
            ? chosen
            : Path.Combine(chosen, SubFolder);
    }

    // ---------- files ----------
    static string Esc(string s)
    {
        return s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n").Replace(S.ToString(), "\\1");
    }

    static string Unesc(string s)
    {
        if (s.IndexOf('\\') < 0)
            return s;
        var b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length)
            {
                b.Append(s[i]);
                continue;
            }
            char c = s[++i];
            b.Append(
                c == 't' ? '\t'
                : c == 'r' ? '\r'
                : c == 'n' ? '\n'
                : c == '1' ? S
                : c
            );
        }
        return b.ToString();
    }

    static string Text(State s)
    {
        var b = new StringBuilder(Header + "\n");
        foreach (var kv in s.OrderBy(k => k.Key, StringComparer.Ordinal))
            b.Append(Esc(kv.Key))
                .Append('\t')
                .Append(kv.Value.T)
                .Append('\t')
                .Append(kv.Value.V == null ? "-" : "=" + Esc(kv.Value.V))
                .Append('\n');
        return b.Append("end " + s.Count + "\n").ToString();
    }

    // null when the file is not a complete Netbeast save (half-synced, damaged, something else)
    static State Parse(string text)
    {
        var lines = text.Replace("\r", "").Split('\n');
        if (lines.Length < 3 || lines[0].TrimStart('\uFEFF') != Header || lines[lines.Length - 1] != "")
            return null;
        var s = new State();
        for (int i = 1; i < lines.Length - 2; i++)
        {
            var p = lines[i].Split('\t');
            long t;
            if (p.Length != 3 || p[2] == "" || !long.TryParse(p[1], out t))
                return null;
            s[Unesc(p[0])] = new Val { T = t, V = p[2][0] == '-' ? null : Unesc(p[2].Substring(1)) };
        }
        return lines[lines.Length - 2] == "end " + s.Count ? s : null;
    }

    static void WriteWhole(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        try
        {
            if (File.Exists(path))
                File.Replace(tmp, path, null);
            else
                File.Move(tmp, path);
        }
        catch
        {
            File.Copy(tmp, path, true);
            File.Delete(tmp);
        }
    }

    // Reads one of Netbeast's own files without getting in the way of a save; null = there is none
    static string[] ReadSteady(string name)
    {
        var path = DataFile(name);
        if (!File.Exists(path))
            return null;
        string last = null;
        for (int i = 0; i < 6; i++)
        {
            string now;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(f))
                now = r.ReadToEnd();
            if (now == last)
                return now.Replace("\r", "").Split('\n').Where(l => l != "").ToArray();
            last = now;
            Thread.Sleep(60);
        }
        throw new IOException(name + " is being written");
    }

    // ---------- this PC's files as single values ----------
    class Local
    {
        public readonly Dictionary<string, string> V = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, double> Minutes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); // "min|day" S name -> total
        public readonly HashSet<string> Whole = new HashSet<string>(); // the kinds that were read completely: something missing there was removed
    }

    static double Num(string s)
    {
        double d;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0 && d < 1e8 ? d : 0;
    }

    static string Num(double d)
    {
        return d.ToString("0.#", CultureInfo.InvariantCulture);
    }

    static Local ReadLocal()
    {
        var o = new Local();
        var lines = ReadSteady("settings.txt");
        if (lines != null)
        {
            foreach (var line in lines)
            {
                int i = line.IndexOf('=');
                if (i < 0)
                    continue;
                string k = line.Substring(0, i),
                    v = line.Substring(i + 1);
                char sep;
                if (Single.Contains(k))
                    o.V["one" + S + k] = v;
                else if (Sets.TryGetValue(k, out sep))
                {
                    o.Whole.Add(k);
                    foreach (var x in v.Split(sep))
                        if (x.Trim() != "")
                            o.V[k + S + x.Trim()] = "";
                }
                else if (Maps.Contains(k))
                {
                    o.Whole.Add(k);
                    foreach (var x in v.Split('|'))
                    {
                        int gt = x.LastIndexOf('>');
                        if (gt > 0)
                            o.V[k + S + x.Substring(0, gt)] = x.Substring(gt + 1);
                    }
                }
                else if (Lines.Contains(k))
                {
                    if (v.Trim() != "")
                        o.V[k + S + v] = "";
                }
                else if (k == "collection")
                {
                    var p = v.Split('\t');
                    if (p[0] != "")
                    {
                        o.V["collection" + S + p[0]] = "";
                        foreach (var g in p.Skip(1))
                            if (g != "")
                                o.V["collected" + S + p[0] + S + g] = "";
                    }
                }
            }
            if (o.Whole.Contains("favorites") && o.Whole.Contains("ratings"))
            {
                o.Whole.Add("wishlistExtra");
                o.Whole.Add("preset");
                o.Whole.Add("collection");
                o.Whole.Add("collected");
            }
        }
        lines = ReadSteady("notes.txt");
        if (lines != null)
        {
            o.Whole.Add("note");
            foreach (var l in lines)
            {
                int t = l.IndexOf('\t');
                if (t > 0)
                    o.V["note" + S + l.Substring(0, t)] = l.Substring(t + 1);
            }
        }
        lines = ReadSteady("played.txt");
        if (lines != null)
            foreach (var l in lines)
            {
                var p = l.Split('|');
                long ticks;
                if (p.Length < 3 || p[0] == "" || !long.TryParse(p[1], out ticks))
                    continue;
                o.V["last" + S + p[0]] = ticks.ToString(CultureInfo.InvariantCulture);
                o.Minutes["min" + S + p[0]] = Num(p[2]);
            }
        lines = ReadSteady("playdays.txt");
        if (lines != null)
            foreach (var l in lines)
            {
                var p = l.Split('|');
                if (p.Length >= 2 && p[0] != "")
                    o.Minutes["day" + S + p[0]] = Num(p[1]);
            }
        return o;
    }

    static string Kind(string key)
    {
        int i = key.IndexOf(S);
        return i < 0 ? key : key.Substring(0, i);
    }

    static string Rest(string key)
    {
        return key.Substring(key.IndexOf(S) + 1);
    }

    // play time is kept as "min" S <pc> S <game>, so every PC only ever counts its own
    static bool Counter(string kind)
    {
        return kind == "min" || kind == "day";
    }

    static Dictionary<string, double> Totals(State s)
    {
        var o = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in s)
        {
            var k = Kind(kv.Key);
            if (!Counter(k) || kv.Value.V == null)
                continue;
            var r = Rest(kv.Key);
            int i = r.IndexOf(S);
            if (i < 0)
                continue;
            var name = k + S + r.Substring(i + 1);
            double d;
            o.TryGetValue(name, out d);
            o[name] = d + Num(kv.Value.V);
        }
        return o;
    }

    // Notes what changed on this PC since 's' was saved. joining: "" normally; "cloud" = the cloud's values win; "pc" = this PC's values win.
    static void Scan(State s, Local l, string joining)
    {
        long now = DateTime.UtcNow.Ticks;
        bool fresh = s.Count == 0;
        foreach (var kv in l.V)
        {
            Val v;
            bool known = s.TryGetValue(kv.Key, out v);
            var kind = Kind(kv.Key);
            if (known && v.V == kv.Value)
                continue;
            if (kind == "last")
            {
                long a,
                    b = 0;
                if (long.TryParse(kv.Value, out a) && (!known || !long.TryParse(v.V, out b) || a > b))
                    s[kv.Key] = new Val { V = kv.Value, T = a };
                continue;
            }
            if (joining == "cloud" && known && v.V != null)
                continue; // the cloud's value is used
            long t = !known && kind == "one" && !fresh && joining == "" ? 1 : now; // a setting new in this version: whatever another PC chose wins
            if (known && t <= v.T)
                t = v.T + 1;
            s[kv.Key] = new Val { V = kv.Value, T = t };
        }
        if (joining == "")
            foreach (
                var key in s.Where(x => x.Value.V != null && l.Whole.Contains(Kind(x.Key)) && !l.V.ContainsKey(x.Key))
                    .Select(x => x.Key)
                    .ToList()
            )
                s[key] = new Val { V = null, T = Math.Max(now, s[key].T + 1) };
        var totals = Totals(s);
        foreach (var kv in l.Minutes)
        {
            double had;
            totals.TryGetValue(kv.Key, out had);
            double more = kv.Value - had;
            if (more < 0.049)
                continue;
            var key = Kind(kv.Key) + S + id + S + Rest(kv.Key);
            Val v;
            double mine = s.TryGetValue(key, out v) ? Num(v.V) : 0;
            s[key] = new Val { V = Num(mine + more), T = now };
        }
    }

    static bool Merge(State into, State from)
    {
        bool changed = false;
        foreach (var kv in from)
        {
            Val v;
            var n = kv.Value;
            if (into.TryGetValue(kv.Key, out v))
            {
                if (v.V == n.V && v.T >= n.T)
                    continue;
                if (Counter(Kind(kv.Key)))
                {
                    if (Num(n.V) <= Num(v.V))
                        continue;
                }
                else if (n.T < v.T || (n.T == v.T && string.CompareOrdinal(n.V ?? "", v.V ?? "") <= 0))
                    continue;
            }
            into[kv.Key] = new Val { V = n.V, T = n.T };
            changed = true;
        }
        return changed;
    }

    // ---------- writing what was merged into this PC's files ----------
    static bool Clean(string v)
    {
        return v.IndexOfAny(new[] { '\r', '\n' }) < 0;
    }

    static int Apply(State s, Local l)
    {
        int files = 0;
        var by = s.Where(x => x.Value.V != null && Clean(x.Key) && Clean(x.Value.V))
            .GroupBy(x => Kind(x.Key))
            .ToDictionary(
                g => g.Key,
                g =>
                    g.OrderBy(x => x.Key, StringComparer.Ordinal)
                        .Select(x => new KeyValuePair<string, string>(Rest(x.Key), x.Value.V))
                        .ToList()
            );
        Func<string, List<KeyValuePair<string, string>>> all = k => by.ContainsKey(k) ? by[k] : new List<KeyValuePair<string, string>>();

        var outp = new List<string>();
        var ones = all("one").Where(x => Single.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value);
        foreach (var line in ReadSteady("settings.txt") ?? new string[0])
        {
            int i = line.IndexOf('=');
            var k = i < 0 ? "" : line.Substring(0, i);
            if (Sets.ContainsKey(k) || Maps.Contains(k) || Lines.Contains(k) || k == "collection" || ones.ContainsKey(k))
                continue;
            outp.Add(line);
        }
        outp.AddRange(ones.Select(x => x.Key + "=" + x.Value));
        foreach (var set in Sets)
            outp.Add(
                set.Key
                    + "="
                    + string.Join(set.Value.ToString(), all(set.Key).Select(x => x.Key).Where(x => x.IndexOf(set.Value) < 0).ToArray())
            );
        foreach (var map in Maps)
            outp.Add(
                map
                    + "="
                    + string.Join(
                        "|",
                        all(map).Where(x => x.Key.IndexOf('|') < 0 && x.Value.IndexOf('|') < 0).Select(x => x.Key + ">" + x.Value).ToArray()
                    )
            );
        foreach (var k in Lines)
            outp.AddRange(all(k).Select(x => k + "=" + x.Key));
        var games = all("collected")
            .Where(x => x.Key.IndexOf(S) > 0)
            .ToLookup(
                x => x.Key.Substring(0, x.Key.IndexOf(S)),
                x => x.Key.Substring(x.Key.IndexOf(S) + 1),
                StringComparer.OrdinalIgnoreCase
            );
        outp.AddRange(
            all("collection")
                .Where(x => x.Key.IndexOf('\t') < 0)
                .Select(c => "collection=" + c.Key + "\t" + string.Join("\t", games[c.Key].ToArray()))
        );
        files += Replace("settings.txt", outp);

        files += Replace("notes.txt", all("note").Where(x => x.Key.IndexOf('\t') < 0).Select(x => x.Key + "\t" + x.Value));
        var totals = Totals(s);
        var last = all("last").ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
        var names = last
            .Keys.Union(totals.Keys.Where(k => Kind(k) == "min").Select(Rest), StringComparer.OrdinalIgnoreCase)
            .Where(n => n.IndexOf('|') < 0 && Clean(n))
            .OrderBy(n => n, StringComparer.Ordinal);
        files += Replace(
            "played.txt",
            names.Select(n =>
            {
                string t;
                long ticks;
                double m;
                if (!last.TryGetValue(n, out t) || !long.TryParse(t, out ticks) || ticks < 0 || ticks > DateTime.MaxValue.Ticks)
                    ticks = 0;
                totals.TryGetValue("min" + S + n, out m);
                return n + "|" + ticks + "|" + Num(m);
            })
        );
        files += Replace(
            "playdays.txt",
            totals
                .Where(k => Kind(k.Key) == "day" && Clean(k.Key) && k.Key.IndexOf('|') < 0)
                .OrderBy(k => k.Key, StringComparer.Ordinal)
                .Select(k => Rest(k.Key) + "|" + Num(k.Value))
        );
        return files;
    }

    // Rewrites a file only when something in it is different, keeping a copy of how it was
    static int Replace(string name, IEnumerable<string> lines)
    {
        var now = lines.ToList();
        var old = ReadSteady(name);
        if (old == null && now.Count == 0)
            return 0;
        if (old != null && old.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(now.OrderBy(x => x, StringComparer.Ordinal)))
            return 0;
        if (old != null)
        {
            var dir = DataFile("before-cloud-save");
            Directory.CreateDirectory(dir);
            File.Copy(DataFile(name), Path.Combine(dir, name), true);
        }
        WriteWhole(DataFile(name), string.Concat(now.Select(l => l + Environment.NewLine).ToArray()));
        return 1;
    }

    // ---------- syncing ----------
    static State LoadState()
    {
        try
        {
            return File.Exists(StateFile) ? Parse(File.ReadAllText(StateFile)) : null;
        }
        catch
        {
            return null;
        }
    }

    static State ReadCloud(out int others)
    {
        var s = new State();
        others = 0;
        foreach (var f in Directory.GetFiles(folder, "netbeast-*.txt"))
        {
            State one = null;
            var path = f;
            Program.Try(() => one = Parse(File.ReadAllText(path)));
            if (one == null)
                continue;
            Merge(s, one);
            if (!string.Equals(Path.GetFileName(f), Path.GetFileName(MyFile), StringComparison.OrdinalIgnoreCase))
                others++;
        }
        return s;
    }

    static string Stamp()
    {
        return string.Join(
            ";",
            new[] { "settings.txt", "notes.txt", "played.txt", "playdays.txt" }
                .Select(f =>
                {
                    var i = new FileInfo(DataFile(f));
                    return i.Exists ? i.LastWriteTimeUtc.Ticks + "/" + i.Length : "-";
                })
                .ToArray()
        );
    }

    static void WriteCloud(State s)
    {
        var text = Text(s);
        WriteWhole(StateFile, text);
        if (!Directory.Exists(folder))
        {
            if (!Directory.Exists(Path.GetDirectoryName(folder)))
                throw new DirectoryNotFoundException("The cloud folder isn't there right now");
            Directory.CreateDirectory(folder);
        }
        string had = null;
        Program.Try(() =>
        {
            if (File.Exists(MyFile))
                had = File.ReadAllText(MyFile);
        });
        if (had != text)
            WriteWhole(MyFile, text);
        LastSaved = DateTime.Now;
        pushedOnce = true;
        Note = "";
    }

    // At start-up, before the settings are read: bring in what other PCs changed. A cloud drive that doesn't answer never holds Netbeast up for long.
    public static void Start()
    {
        if (!On)
            return;
        bool late = false;
        var done = new ManualResetEvent(false);
        object turn = new object();
        var t = new Thread(() =>
        {
            try
            {
                int others;
                State cloud;
                lock (gate)
                {
                    if (!Directory.Exists(folder))
                    {
                        Note = "The cloud folder isn't there right now";
                        return;
                    }
                    cloud = ReadCloud(out others);
                }
                lock (turn)
                {
                    if (late)
                        return;
                    lock (gate)
                        Pull(cloud);
                }
            }
            catch (Exception x)
            {
                Note = x.Message;
            }
            finally
            {
                done.Set();
            }
        })
        {
            IsBackground = true,
        };
        t.Start();
        if (!done.WaitOne(6000))
        {
            lock (turn)
                late = true;
            Note = "The cloud folder was slow to answer; other PCs' changes come in at the next start";
        }
    }

    static void Pull(State cloud)
    {
        var l = ReadLocal();
        State s;
        if (join != "")
        {
            s = new State();
            Merge(s, cloud);
            Scan(s, l, join);
        }
        else
        {
            s = LoadState();
            if (s == null)
            {
                s = new State();
                Merge(s, cloud);
                Scan(s, l, "cloud");
            }
            else
            {
                Scan(s, l, "");
                Merge(s, cloud);
            }
        }
        Apply(s, l);
        // take in the files as they are now, so nothing written here looks like a new change
        if (join != "")
        {
            join = "";
            SaveConfig();
        }
        WriteCloud(s);
        seen = Stamp();
    }

    // While running and when closing: save this PC's changes. Other PCs' changes come in at the next start, because the settings are in use now.
    public static void Push()
    {
        lock (gate)
        {
            LoadConfig();
            if (folder == "" || join != "")
                return;
            try
            {
                var stamp = Stamp();
                if (pushedOnce && stamp == seen)
                    return;
                var s = LoadState();
                if (s == null)
                    return; // not set up yet; the next start does it
                Scan(s, ReadLocal(), "");
                WriteCloud(s);
                seen = stamp;
            }
            catch (Exception x)
            {
                Note = x.Message;
            }
        }
    }

    static int busy;

    public static void PushSoon()
    {
        if (!On || Interlocked.Exchange(ref busy, 1) == 1)
            return;
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                try
                {
                    Push();
                }
                finally
                {
                    busy = 0;
                }
            }
        );
    }

    // Closing Netbeast: save, but don't let a stuck cloud drive keep it open
    public static void Finish()
    {
        if (!On)
            return;
        var t = new Thread(() => Program.Try(Push)) { IsBackground = true };
        t.Start();
        t.Join(5000);
    }

    // Is there anything from other PCs that this one hasn't taken in yet?
    public static bool NewsWaiting()
    {
        lock (gate)
        {
            LoadConfig();
            if (folder == "" || !Directory.Exists(folder))
                return false;
            var s = LoadState();
            int n;
            return s != null && Merge(s, ReadCloud(out n));
        }
    }

    // How many other saves are already in this folder
    public static int Existing(string chosen)
    {
        var dir = InFolder(chosen);
        if (!Directory.Exists(dir))
            return 0;
        int n = 0;
        foreach (var f in Directory.GetFiles(dir, "netbeast-*.txt"))
        {
            var path = f;
            Program.Try(() =>
            {
                if (Parse(File.ReadAllText(path)) != null)
                    n++;
            });
        }
        return n;
    }

    // First PC: saves right away. Joining a save that's already there happens at the next start (joinAs "cloud" or "pc").
    public static void Connect(string chosen, string joinAs)
    {
        lock (gate)
        {
            LoadConfig();
            var was = folder;
            try
            {
                folder = InFolder(chosen);
                join = joinAs;
                Directory.CreateDirectory(folder);
                var test = Path.Combine(folder, "test-" + id + ".tmp");
                File.WriteAllText(test, "ok");
                File.Delete(test);
                if (File.Exists(StateFile))
                    File.Delete(StateFile);
                if (join == "")
                {
                    var s = new State();
                    Scan(s, ReadLocal(), "pc");
                    WriteCloud(s);
                    seen = Stamp();
                }
                SaveConfig();
            }
            catch
            {
                folder = was;
                join = "";
                throw;
            }
        }
    }

    public static void Disconnect()
    {
        lock (gate)
        {
            LoadConfig();
            folder = "";
            join = "";
            Note = "";
            pushedOnce = false;
            Program.Try(SaveConfig);
            Program.Try(() => File.Delete(StateFile));
        }
    }

    // Cloud drives found on this PC: name, folder
    public static List<string[]> Drives()
    {
        var o = new List<string[]>();
        Action<string, string> add = (name, dir) =>
            Program.Try(() =>
            {
                if (
                    !string.IsNullOrEmpty(dir)
                    && Directory.Exists(dir)
                    && !o.Any(x => string.Equals(x[1], dir, StringComparison.OrdinalIgnoreCase))
                )
                    o.Add(new[] { name, dir });
            });
        add("OneDrive", Environment.GetEnvironmentVariable("OneDriveConsumer"));
        add("OneDrive", Environment.GetEnvironmentVariable("OneDrive"));
        foreach (var root in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData })
        {
            var info = Path.Combine(Environment.GetFolderPath(root), "Dropbox", "info.json");
            Program.Try(() =>
            {
                if (File.Exists(info))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(
                        File.ReadAllText(info),
                        "\"path\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""
                    );
                    if (m.Success)
                        add("Dropbox", System.Text.RegularExpressions.Regex.Unescape(m.Groups[1].Value));
                }
            });
        }
        if (!Program.Linux)
            Program.Try(() =>
            {
                foreach (var d in DriveInfo.GetDrives())
                    if (d.DriveType != DriveType.Network && d.IsReady && d.VolumeLabel.StartsWith("Google Drive"))
                        add("Google Drive", Path.Combine(d.Name, "My Drive"));
            });
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        add("iCloud Drive", Path.Combine(home, "iCloudDrive"));
        return o;
    }
}
