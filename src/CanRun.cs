// Netbeast - "Can my PC run it?": a game's requirements from its Steam page next to this PC's own parts. A rough guide: graphics cards and
// processors are compared by a rough speed figure for each model (below), and publishers' requirements are often loose to begin with.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// ---------- how fast a part is, roughly ----------
static class PartSpeed
{
    // graphics cards; about 50 = GeForce GTX 1060. Written as "family model:figure"
    static readonly Dictionary<string, double> gpus = Table(
        "g 460:11,g 550 ti:9,g 560:13,g 560 ti:15,g 570:16,g 580:18,g 650:9,g 650 ti:13,g 660:18,g 660 ti:20,g 670:23,g 680:25,g 710:3,g 730:5,g 740:8,g 745:12,g 750:15,g 750 ti:17,g 760:23,g 770:28,g 780:35,g 780 ti:41,"
            + "g 950:24,g 960:28,g 970:43,g 980:50,g 980 ti:61,g 1010:6,g 1030:10,g 1050:24,g 1050 ti:30,g 1060:48,g 1070:64,g 1070 ti:73,g 1080:79,g 1080 ti:102,g 1630:22,g 1650:39,g 1650 super:51,g 1660:56,g 1660 super:64,g 1660 ti:65,"
            + "g 2050:40,g 2060:75,g 2060 super:84,g 2070:86,g 2070 super:99,g 2080:105,g 2080 super:112,g 2080 ti:127,g 3050:62,g 3050 ti:62,g 3060:95,g 3060 ti:117,g 3070:133,g 3070 ti:142,g 3080:168,g 3080 ti:186,g 3090:190,g 3090 ti:207,"
            + "g 4050:75,g 4060:107,g 4060 ti:130,g 4070:167,g 4070 super:192,g 4070 ti:205,g 4070 ti super:225,g 4080:255,g 4080 super:259,g 4090:330,g 5050:90,g 5060:125,g 5060 ti:150,g 5070:200,g 5070 ti:250,g 5080:285,g 5090:420,"
            + "hd 5670:4,hd 5750:7,hd 5770:8,hd 5850:12,hd 5870:14,hd 6670:4,hd 6770:8,hd 6790:10,hd 6850:12,hd 6870:14,hd 6950:16,hd 6970:18,hd 7750:8,hd 7770:11,hd 7790:14,hd 7850:18,hd 7870:22,hd 7950:26,hd 7970:31,"
            + "r7 240:4,r7 250:7,r7 250x:11,r7 260:14,r7 260x:15,r7 265:19,r7 360:14,r7 370:19,r9 270:22,r9 270x:24,r9 280:27,r9 280x:32,r9 285:29,r9 290:41,r9 290x:45,r9 380:31,r9 380x:34,r9 390:45,r9 390x:49,r9 fury:54,r9 nano:52,"
            + "rx 460:19,rx 470:40,rx 480:47,rx 550:11,rx 560:21,rx 570:43,rx 580:50,rx 590:55,rx vega 56:66,rx vega 64:74,rx 5300:40,rx 5500:46,rx 5500 xt:51,rx 5600:70,rx 5600 xt:76,rx 5700:85,rx 5700 xt:96,"
            + "rx 6300:22,rx 6400:35,rx 6500 xt:45,rx 6600:88,rx 6600 xt:103,rx 6650 xt:106,rx 6700:110,rx 6700 xt:125,rx 6750 xt:131,rx 6800:155,rx 6800 xt:178,rx 6900 xt:190,rx 6950 xt:205,"
            + "rx 7600:110,rx 7600 xt:118,rx 7700:140,rx 7700 xt:152,rx 7800 xt:180,rx 7900 gre:200,rx 7900 xt:235,rx 7900 xtx:270,rx 9060:115,rx 9060 xt:140,rx 9070 gre:190,rx 9070:215,rx 9070 xt:245,"
            + "arc 310:25,arc 350:20,arc 370:26,arc 380:35,arc 550:45,arc 580:78,arc 750:85,arc 770:92,arc 570b:100,arc 580b:113,m 610:4,m 660:12,m 680:18,m 760:15,m 780:22,m 880:26,m 890:30"
    );

    static Dictionary<string, double> Table(string s)
    {
        return s.Split(',').Select(x => x.Split(':')).ToDictionary(p => p[0], p => double.Parse(p[1], CultureInfo.InvariantCulture));
    }

    public static string Tidy(string s)
    {
        s = Regex.Replace(s ?? "", "[\u00AE\u2122\u00A9]|\\((R|TM)\\)", " ", RegexOptions.IgnoreCase);
        return Regex.Replace(s, "\\s+", " ").Trim();
    }

    // The speeds of every graphics card named in the text
    public static List<double> Gpus(string text)
    {
        var t = " " + Tidy(text).ToLowerInvariant() + " ";
        var found = new List<double>();
        bool laptop = Regex.IsMatch(t, "laptop|mobile|max-q");
        Action<string, string, string> add = (family, model, tail) =>
        {
            tail = Regex.Replace(tail ?? "", "[^a-z ]", " ");
            tail = Regex.Replace(tail, "\\s+", " ").Trim();
            double v;
            foreach (var name in new[] { family + " " + model + " " + tail, family + " " + model + tail, family + " " + model })
                if (gpus.TryGetValue(name.Trim(), out v))
                {
                    found.Add(laptop ? v * 0.8 : v);
                    return;
                }
        };
        const string nvTail = "(?:[ -]*\\(?(ti super|ti|super)\\b\\)?)?",
            rxTail = "(?:[ -]*(xtx|xt|gre|x)\\b)?";
        foreach (
            Match m in Regex.Matches(
                t,
                "\\b(?:geforce(?: gtx| rtx| gts| gt)?|gtx|rtx|gts|gt) ?-?(\\d{3,4})(?!\\d)"
                    + nvTail
                    + "((?: ?/ ?\\d{3,4}(?! ?[gm]b)(?: ?(?:ti|super))?)*)"
            )
        )
        {
            add("g", m.Groups[1].Value, m.Groups[2].Value);
            foreach (Match n in Regex.Matches(m.Groups[3].Value, "(\\d{3,4}) ?(ti|super)?"))
                add("g", n.Groups[1].Value, n.Groups[2].Value); // "GTX 970 / 1060"
        }
        foreach (Match m in Regex.Matches(t, "\\b(?:rx )?vega ?-?(56|64)\\b"))
            add("rx vega", m.Groups[1].Value, "");
        foreach (Match m in Regex.Matches(t, "\\brx ?-?(\\d{3,4})(?!\\d)" + rxTail))
            add("rx", m.Groups[1].Value, m.Groups[2].Value);
        foreach (Match m in Regex.Matches(t, "\\b(r[79]) ?-?(\\d{3}|fury|nano)" + rxTail))
            add(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value);
        foreach (Match m in Regex.Matches(t, "\\b(?:hd|radeon) ?-?([5-7]\\d{3})\\b" + rxTail))
            add("hd", m.Groups[1].Value, "");
        foreach (Match m in Regex.Matches(t, "\\b(?:arc ?)?([ab]) ?([357]\\d0)m?\\b"))
            if (t.Contains("arc") || t.Contains("intel"))
                add("arc", m.Groups[2].Value + (m.Groups[1].Value == "b" ? "b" : ""), "");
        foreach (Match m in Regex.Matches(t, "\\bradeon(?: graphics)? (6[1-9]0|7[4-9]0|8[89]0)m\\b"))
            add("m", m.Groups[1].Value, "");
        if (found.Count == 0)
        {
            if (Regex.IsMatch(t, "iris xe|arc graphics"))
                found.Add(14);
            else if (Regex.IsMatch(t, "iris"))
                found.Add(6);
            else if (Regex.IsMatch(t, "uhd graphics|\\buhd ?\\d"))
                found.Add(4);
            else if (Regex.IsMatch(t, "hd graphics|intel hd"))
                found.Add(2.5);
            else if (Regex.IsMatch(t, "radeon graphics|vega 8|vega 7|vega 11"))
                found.Add(8);
        }
        return found;
    }

    // Processors: speed of one core for the generation, times a little for how many there are. About 135 = Ryzen 5 1600 / Core i5-8400
    public static List<double> Cpus(string text)
    {
        var t = " " + Tidy(text).ToLowerInvariant() + " ";
        var found = new List<double>();
        foreach (Match m in Regex.Matches(t, "\\bi([3579])[ -]*(\\d{3,5})([a-z]{0,2})\\b"))
        {
            int tier = int.Parse(m.Groups[1].Value);
            var n = m.Groups[2].Value;
            var tail = m.Groups[3].Value;
            int gen =
                n.Length == 3 ? 1
                : n.Length == 5 ? int.Parse(n.Substring(0, 2))
                : int.Parse(n.Substring(0, 1));
            if (gen > 14)
                continue;
            double[] core = { 0, 82, 100, 106, 115, 120, 125, 132, 136, 140, 146, 160, 190, 205, 210 };
            double many =
                gen < 8
                    ? (
                        tier == 3 ? .75
                        : tier == 5 ? 1
                        : 1.15
                    )
                : tier == 3 ? 1
                : tier == 5 ? 1.2
                : tier == 7 ? 1.32
                : 1.42;
            found.Add(
                core[gen]
                    * many
                    * (
                        tail.StartsWith("u") || tail.StartsWith("y") || tail.StartsWith("g") ? .7
                        : tail.StartsWith("h") ? .9
                        : 1
                    )
            );
        }
        foreach (Match m in Regex.Matches(t, "\\bultra ?([579]) (\\d{3})([a-z]*)"))
            found.Add(
                205
                    * (
                        m.Groups[1].Value == "5" ? 1.2
                        : m.Groups[1].Value == "7" ? 1.32
                        : 1.42
                    )
                    * (m.Groups[3].Value.StartsWith("u") || m.Groups[3].Value.StartsWith("v") ? .7 : 1)
            );
        foreach (Match m in Regex.Matches(t, "\\b(?:ryzen )?(?:r)?([3579])[ -]*(?:pro )?([1-9]\\d00)(x3d|xt|x|ge|g|hx|hs|h|u|f)?\\b"))
        {
            if (!t.Contains("ryzen") && !Regex.IsMatch(m.Value, "r[3579]"))
                continue;
            int tier = int.Parse(m.Groups[1].Value),
                series = int.Parse(m.Groups[2].Value.Substring(0, 1));
            var tail = m.Groups[3].Value;
            double[] core = { 0, 110, 118, 138, 137, 165, 170, 195, 180, 212 };
            found.Add(
                core[series]
                    * (
                        tier == 3 ? 1
                        : tier == 5 ? 1.2
                        : tier == 7 ? 1.32
                        : 1.42
                    )
                    * (
                        tail == "x3d" ? 1.15
                        : tail == "u" ? .7
                        : tail.StartsWith("h") ? .9
                        : tail.StartsWith("g") ? .93
                        : 1
                    )
            );
        }
        foreach (Match m in Regex.Matches(t, "\\b(?:ryzen )?[3579] ?([1-9]\\d[1-9]0)(x3d|x|g|hx|hs|h|u)\\b"))
            if (t.Contains("ryzen"))
                found.Add(
                    (m.Groups[1].Value[0] >= '7' ? 190 : 165)
                        * 1.2
                        * (
                            m.Groups[2].Value == "u" ? .7
                            : m.Groups[2].Value[0] == 'h' ? .9
                            : 1
                        )
                ); // 7640HS, 3750H...
        foreach (Match m in Regex.Matches(t, "\\bfx[ -]*([4689])\\d{3}"))
            found.Add(
                m.Groups[1].Value == "4" ? 62
                : m.Groups[1].Value == "6" ? 72
                : m.Groups[1].Value == "8" ? 80
                : 90
            );
        if (Regex.IsMatch(t, "phenom ii x[46]"))
            found.Add(58);
        else if (Regex.IsMatch(t, "phenom"))
            found.Add(45);
        if (Regex.IsMatch(t, "core ?2 quad|\\bq[689]\\d{3}"))
            found.Add(52);
        else if (Regex.IsMatch(t, "core ?2(?![\\d.,])|\\be[678]\\d{3}\\b"))
            found.Add(38);
        if (Regex.IsMatch(t, "athlon|\\ba(?:4|6|8|10|12)-\\d"))
            found.Add(45);
        if (found.Count == 0)
        {
            // no model, only a kind: "Ryzen 5 CPU", "Intel Core i5 or better"
            foreach (Match m in Regex.Matches(t, "\\b(ryzen ?|core ?i|i)([3579])\\b"))
            {
                int n = int.Parse(m.Groups[2].Value);
                double by =
                    n == 3 ? .8
                    : n == 5 ? 1
                    : n == 7 ? 1.15
                    : 1.25;
                found.Add((m.Groups[1].Value.StartsWith("ryzen") ? 128 : 100) * by);
            }
            if (found.Count == 0 && Regex.IsMatch(t, "pentium|celeron"))
                found.Add(38);
            if (found.Count == 0)
            {
                var many = Regex.Match(t, "(\\d+) ?(?:hardware |physical |cpu |logical )*(?:core|thread)");
                int cores;
                int.TryParse(many.Groups[1].Value, out cores);
                if (cores == 0)
                    cores =
                        t.Contains("quad") ? 4
                        : t.Contains("dual") ? 2
                        : Regex.IsMatch(t, "hexa|six[ -]core") ? 6
                        : t.Contains("octa") ? 8
                        : 0;
                var ghz = Regex.Match(t, "(\\d(?:[.,]\\d+)?) ?\\+? ?ghz");
                if (cores > 0 || ghz.Success)
                    found.Add(
                        cores >= 8 ? 125
                        : cores >= 6 ? 110
                        : cores >= 4 ? 85
                        : 55
                    );
            }
        }
        return found;
    }

    // "12 GB RAM", "500 MB available space" -> gigabytes; 0 = none given
    public static double Gb(string text)
    {
        var m = Regex.Match(Tidy(text), "(\\d+(?:[.,]\\d+)?)\\s*(TB|GB|MB|G\\b)", RegexOptions.IgnoreCase);
        double v;
        if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
            return 0;
        var u = m.Groups[2].Value.ToUpperInvariant();
        return u == "TB" ? v * 1024
            : u == "MB" ? v / 1024
            : v;
    }
}

// ---------- this PC ----------
class MyPc
{
    public string Cpu = "",
        Gpu = "",
        Ram = "",
        Os = "";
    public double CpuSpeed,
        GpuSpeed,
        RamGb;
    static MyPc one;
    static readonly object gate = new object();

    // Reads the parts once (takes a moment: call it off the window thread)
    public static MyPc Get()
    {
        lock (gate)
        {
            if (one == null || one.Cpu == "")
                one = From(Environment.GetEnvironmentVariable("NB_SPECS") ?? SystemInfo.Specs());
            return one;
        }
    }

    public static MyPc From(string specs)
    {
        var p = new MyPc();
        foreach (var raw in specs.Split('\u2502'))
        {
            var s = raw.Trim();
            if (s == "")
                continue;
            if (Regex.IsMatch(s, "^\\d+ GB RAM$"))
            {
                p.Ram = s;
                p.RamGb = PartSpeed.Gb(s);
            }
            else if (Regex.IsMatch(s, "^(Windows|Ubuntu|Debian|Fedora|Arch|Linux|.*Linux)", RegexOptions.IgnoreCase))
                p.Os = s;
            else if (
                p.Cpu == ""
                && Regex.IsMatch(s, "\\(\\d*C?/?\\d+T\\)$|Ryzen|Core|Intel.*CPU|FX|Xeon", RegexOptions.IgnoreCase)
                && !Regex.IsMatch(s, "GeForce|Radeon RX|Arc ")
            )
                p.Cpu = s;
            else if (p.Gpu == "")
                p.Gpu = s;
        }
        var c = PartSpeed.Cpus(Regex.Replace(p.Cpu, "\\(.*?\\)", ""));
        if (c.Count > 0)
            p.CpuSpeed = c.Max();
        var g = PartSpeed.Gpus(p.Gpu);
        if (g.Count > 0)
            p.GpuSpeed = g.Max();
        return p;
    }
}

// ---------- the requirements on a game's Steam page ----------
class Needs
{
    public string Name = "";
    public DateTime Got;
    public Dictionary<string, string> Min = new Dictionary<string, string>(),
        Rec = new Dictionary<string, string>(); // Processor, Graphics, Memory, Storage, OS
    public bool Any
    {
        get { return Min.Count + Rec.Count > 0; }
    }

    public string Of(bool rec, string part)
    {
        string v;
        return (rec ? Rec : Min).TryGetValue(part, out v) ? v : "";
    }
}

static class SteamNeeds
{
    static readonly string file = Path.Combine(Program.DataDir, "requirements.txt");
    static readonly object gate = new object();
    static Dictionary<string, Needs> known;
    static readonly string[] parts = { "Processor", "Graphics", "Memory", "Storage", "OS" };
    public static event Action<string> Arrived; // app id; background thread

    internal static Dictionary<string, string> Parse(string html)
    {
        var d = new Dictionary<string, string>();
        foreach (
            Match m in Regex.Matches(
                html ?? "",
                "<li>\\s*<strong>(.*?)</strong>(.*?)(?=<li>|</ul>|$)",
                RegexOptions.Singleline | RegexOptions.IgnoreCase
            )
        )
        {
            var name = Regex.Replace(WebUtility.HtmlDecode(m.Groups[1].Value), "[^A-Za-z ]", "").Trim();
            if (name == "Hard Drive" || name == "Hard Disk Space")
                name = "Storage";
            if (name == "Video Card" || name == "Video")
                name = "Graphics";
            var text = PartSpeed.Tidy(WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ")));
            if (text != "" && parts.Contains(name) && !d.ContainsKey(name))
                d[name] = text.Length > 220 ? text.Substring(0, 219) + "\u2026" : text;
        }
        return d;
    }

    internal static Needs Read(string json, string appId)
    {
        var data = Json.At(Json.Parse(json), appId + ".data");
        var n = new Needs { Got = DateTime.UtcNow };
        if (data == null)
            return n;
        n.Name = Json.At(data, "name") as string ?? "";
        n.Min = Parse(Json.At(data, "pc_requirements.minimum") as string);
        n.Rec = Parse(Json.At(data, "pc_requirements.recommended") as string);
        return n;
    }

    static void Load()
    {
        if (known != null)
            return;
        known = new Dictionary<string, Needs>();
        Program.Try(() =>
        {
            if (!File.Exists(file))
                return;
            foreach (var l in File.ReadAllLines(file))
            {
                var p = l.Split('\t');
                long t;
                if (p.Length != 13 || !long.TryParse(p[1], out t))
                    continue;
                var n = new Needs { Got = new DateTime(t, DateTimeKind.Utc), Name = p[2] };
                for (int i = 0; i < 5; i++)
                {
                    if (p[3 + i] != "")
                        n.Min[parts[i]] = p[3 + i];
                    if (p[8 + i] != "")
                        n.Rec[parts[i]] = p[8 + i];
                }
                known[p[0]] = n;
            }
        });
    }

    static void Save()
    {
        Program.Try(() =>
        {
            Directory.CreateDirectory(Program.DataDir);
            var old = DateTime.UtcNow.AddDays(-60);
            Func<string, string> c = s => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
            File.WriteAllLines(
                file,
                known
                    .Where(k => k.Value.Got > old)
                    .Select(k =>
                        k.Key
                        + "\t"
                        + k.Value.Got.Ticks
                        + "\t"
                        + c(k.Value.Name)
                        + "\t"
                        + string.Join(
                            "\t",
                            parts.Select(p => c(k.Value.Of(false, p))).Concat(parts.Select(p => c(k.Value.Of(true, p)))).ToArray()
                        )
                    )
                    .ToArray()
            );
        });
    }

    // What's already known; null = not looked up yet (or too long ago)
    public static Needs Known(string appId)
    {
        lock (gate)
        {
            Load();
            Needs n;
            return known.TryGetValue(appId, out n) && DateTime.UtcNow - n.Got < TimeSpan.FromDays(n.Any ? 10 : 1) ? n : null;
        }
    }

    public static Needs Get(string appId)
    {
        var n = Known(appId);
        if (n != null)
            return n;
        n = Read(Web.Get("https://store.steampowered.com/api/appdetails?appids=" + appId + "&cc=us&l=english"), appId);
        lock (gate)
        {
            Load();
            known[appId] = n;
            Save();
        }
        var a = Arrived;
        if (a != null)
            Program.Try(() => a(appId));
        return n;
    }

    // Looking many up: one at a time with a pause between, because Steam only answers so many a minute
    static readonly List<string> queue = new List<string>();
    static bool working;

    public static void Want(IEnumerable<string> ids)
    {
        lock (queue)
        {
            foreach (var id in ids)
                if (!string.IsNullOrEmpty(id) && !queue.Contains(id) && Known(id) == null)
                    queue.Add(id);
            if (working || queue.Count == 0)
                return;
            working = true;
        }
        new Thread(() =>
        {
            while (true)
            {
                string id;
                lock (queue)
                {
                    if (queue.Count == 0)
                    {
                        working = false;
                        return;
                    }
                    id = queue[0];
                    queue.RemoveAt(0);
                }
                int wait = 1700;
                try
                {
                    Get(id);
                }
                catch (WebException x)
                {
                    var r = x.Response as HttpWebResponse;
                    if (r != null && (int)r.StatusCode == 429)
                    {
                        wait = 180000;
                        lock (queue)
                            queue.Insert(0, id);
                    }
                }
                catch { }
                Thread.Sleep(wait);
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    public static void StopWanting()
    {
        lock (queue)
            queue.Clear();
    }
}

// ---------- the comparison ----------
enum Fit
{
    Unknown,
    Below,
    Close,
    Ok,
    Good,
}

class FitRow
{
    public string Part,
        Mine,
        Min,
        Rec;
    public Fit Fit;
}

class FitResult
{
    public Fit Overall;
    public List<FitRow> Rows = new List<FitRow>();
    public string SpaceNote = "";
    public string Title
    {
        get
        {
            return Overall == Fit.Good ? "Should run well"
                : Overall == Fit.Ok ? "Should run"
                : Overall == Fit.Close ? "Might struggle"
                : Overall == Fit.Below ? "Below the minimum"
                : "Can\u2019t tell";
        }
    }

    public static Color Tint(Fit f)
    {
        return f == Fit.Good ? Color.FromArgb(46, 160, 90)
            : f == Fit.Ok ? Color.FromArgb(70, 140, 60)
            : f == Fit.Close ? Color.FromArgb(200, 130, 20)
            : f == Fit.Below ? Color.FromArgb(190, 50, 60)
            : Color.FromArgb(80, 86, 106);
    }
}

static class CanRun
{
    static Fit Judge(double mine, double min, double rec)
    {
        if (mine <= 0 || (min <= 0 && rec <= 0))
            return Fit.Unknown;
        if (rec > 0 && mine >= rec * .96)
            return Fit.Good;
        if (min <= 0)
            return mine >= rec * .7 ? Fit.Ok : Fit.Unknown;
        if (mine < min * .85)
            return Fit.Below;
        if (mine < min * .96)
            return Fit.Close;
        return rec <= 0 && mine >= min * 1.5 ? Fit.Good : Fit.Ok;
    }

    static double Least(List<double> l)
    {
        return l.Count == 0 ? 0 : l.Min();
    } // "GTX 1060 or RX 580": either will do

    // A graphics requirement with no model in it: "DirectX 11 compatible", "256 mb video memory"
    static double GpuNeed(string text)
    {
        var named = Least(PartSpeed.Gpus(text));
        if (named > 0 || text == "")
            return named;
        var gb = PartSpeed.Gb(text);
        if (gb > 0)
            return gb <= .3 ? 2
                : gb <= .6 ? 4
                : gb <= 1.1 ? 8
                : gb <= 2.1 ? 17
                : gb <= 4.1 ? 35
                : gb <= 6.1 ? 55
                : gb <= 8.1 ? 85
                : 130;
        return Regex.IsMatch(text, "directx|direct3d|opengl|shader|integrated|vulkan|any|dx ?1", RegexOptions.IgnoreCase)
            ? (Regex.IsMatch(text, "12|vulkan", RegexOptions.IgnoreCase) ? 8 : 4)
            : 0;
    }

    public static FitResult Compare(Needs n, MyPc pc, List<DriveSummary> drives, bool installed)
    {
        var r = new FitResult();
        if (n == null || !n.Any)
            return r;
        Action<string, string, string, Fit> row = (part, key, mine, fit) =>
        {
            if (n.Of(false, key) + n.Of(true, key) != "")
                r.Rows.Add(
                    new FitRow
                    {
                        Part = part,
                        Mine = mine == "" ? "Unknown" : mine,
                        Min = n.Of(false, key),
                        Rec = n.Of(true, key),
                        Fit = fit,
                    }
                );
        };
        var gpu = Judge(pc.GpuSpeed, GpuNeed(n.Of(false, "Graphics")), GpuNeed(n.Of(true, "Graphics")));
        var cpu = Judge(pc.CpuSpeed, Least(PartSpeed.Cpus(n.Of(false, "Processor"))), Least(PartSpeed.Cpus(n.Of(true, "Processor"))));
        double mem = pc.RamGb * 1.07; // Windows keeps a little back: 32 GB shows as 31
        double mMin = PartSpeed.Gb(n.Of(false, "Memory")),
            mRec = PartSpeed.Gb(n.Of(true, "Memory"));
        var ram =
            pc.RamGb <= 0 || mMin + mRec <= 0 ? Fit.Unknown
            : mRec > 0 && mem >= mRec ? Fit.Good
            : mMin > 0 && mem < mMin ? (mem >= mMin * .75 ? Fit.Close : Fit.Below)
            : mRec <= 0 && mem >= mMin * 1.5 ? Fit.Good
            : Fit.Ok;
        row("Graphics card", "Graphics", pc.Gpu, gpu);
        row("Processor", "Processor", Regex.Replace(pc.Cpu, "\\s*\\(.*\\)$", ""), cpu);
        row("Memory", "Memory", pc.Ram, ram);

        var os = Fit.Unknown;
        var win = Regex.Match(pc.Os, "Windows (\\d+)");
        int have;
        if (win.Success && int.TryParse(win.Groups[1].Value, out have))
        {
            var wants = Regex
                .Matches(n.Of(false, "OS"), "(?:Windows |Win ?|/ ?)(7|8|10|11)\\b", RegexOptions.IgnoreCase)
                .Cast<Match>()
                .Select(m => int.Parse(m.Groups[1].Value))
                .ToList();
            os =
                wants.Count == 0 ? (n.Of(false, "OS") == "" ? Fit.Unknown : Fit.Good)
                : have >= wants.Min() ? Fit.Good
                : Fit.Below;
        }
        row("Windows", "OS", pc.Os, os);

        double need = Math.Max(PartSpeed.Gb(n.Of(false, "Storage")), PartSpeed.Gb(n.Of(true, "Storage")));
        if (need > 0)
        {
            var best = drives == null ? null : drives.OrderByDescending(d => d.Free).FirstOrDefault();
            double free = best == null ? 0 : best.Free / 1073741824.0;
            var fit =
                installed ? Fit.Good
                : best == null ? Fit.Unknown
                : free >= need ? Fit.Good
                : Fit.Close;
            row(
                "Free space",
                "Storage",
                installed ? "Already installed"
                    : best == null ? ""
                    : Storage.Size(best.Free) + " free on " + Storage.Short(best.Root),
                fit
            );
            if (fit == Fit.Close)
                r.SpaceNote = "It needs " + Storage.Size((long)(need * 1073741824)) + ", more than any drive has free.";
        }
        var main = new[] { gpu, cpu, ram };
        if (main.Contains(Fit.Below) || os == Fit.Below)
            r.Overall = Fit.Below;
        else if (main.Contains(Fit.Close))
            r.Overall = Fit.Close;
        else if (gpu == Fit.Unknown && cpu == Fit.Unknown)
            r.Overall = Fit.Unknown;
        else
            r.Overall = main.All(f => f == Fit.Good) ? Fit.Good : Fit.Ok;
        return r;
    }

    // The verdict alone, from what's already known (null = not looked up yet, or nothing to say)
    public static FitResult Quick(string appId)
    {
        if (string.IsNullOrEmpty(appId) || !pcReady)
            return null;
        var n = SteamNeeds.Known(appId);
        if (n == null || !n.Any)
            return null;
        var r = Compare(n, MyPc.Get(), null, true);
        return r.Overall == Fit.Unknown ? null : r;
    }

    static volatile bool pcReady;

    public static void Ready(Action then)
    {
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                Program.Try(() => MyPc.Get());
                pcReady = true;
                if (then != null)
                    Program.Try(then);
            }
        );
    }
}

// ---------- the window ----------
class CanRunWindow : Form
{
    readonly TextBox box = new TextBox { BorderStyle = BorderStyle.FixedSingle };
    readonly Panel body = new Panel();
    readonly Action freeUp;
    string note = "Type a game\u2019s name to check it against this PC.";
    FitResult result;
    string shownName = "",
        shownId;
    int round;

    CanRunWindow(Action openSpace)
    {
        freeUp = openSpace;
        Text = "Can my PC run it?";
        ClientSize = new Size(760, 560);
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
        Controls.Add(
            new Label
            {
                Text = "\uD83D\uDDA5  Can my PC run it?",
                AutoSize = true,
                Location = new Point(20, 16),
                Font = Theme.Font(17, FontStyle.Bold),
                UseMnemonic = false,
            }
        );
        box.Location = new Point(24, 62);
        box.Width = 590;
        box.Font = Theme.Font(11);
        box.BackColor = Theme.PanelHi;
        box.ForeColor = Color.White;
        Theme.Placeholder(box, "Any game on Steam");
        var go = Theme.FlatButton("Check", 112, 30);
        go.TextAlign = ContentAlignment.MiddleCenter;
        go.Padding = Padding.Empty;
        go.BackColor = Theme.Accent;
        go.Location = new Point(624, 61);
        go.Click += delegate
        {
            Check(box.Text.Trim(), null, false);
        };
        AcceptButton = go;
        body.Location = new Point(24, 104);
        body.Size = new Size(712, 386);
        body.Paint += (o, e) => Program.Try(() => Draw(e.Graphics));
        var page = Theme.FlatButton("Steam page", 130, 34);
        page.TextAlign = ContentAlignment.MiddleCenter;
        page.Padding = Padding.Empty;
        page.BackColor = Theme.PanelHi;
        page.Location = new Point(24, 508);
        page.Visible = false;
        page.Click += delegate
        {
            if (shownId != null)
                Program.Try(() => Program.Open("https://store.steampowered.com/app/" + shownId + "/"));
        };
        var space = Theme.FlatButton("Free up space\u2026", 150, 34);
        space.TextAlign = ContentAlignment.MiddleCenter;
        space.Padding = Padding.Empty;
        space.BackColor = Theme.PanelHi;
        space.Location = new Point(164, 508);
        space.Visible = false;
        space.Click += delegate
        {
            Close();
            if (freeUp != null)
                freeUp();
        };
        var close = Theme.FlatButton("Close", 100, 34);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Location = new Point(636, 508);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        Controls.AddRange(new Control[] { box, go, body, page, space, close });
        changed = () =>
        {
            page.Visible = shownId != null;
            space.Visible = result != null && result.SpaceNote != "" && freeUp != null;
            body.Invalidate();
        };
    }

    readonly Action changed;

    void Say(string text)
    {
        note = text;
        result = null;
        shownId = null;
        changed();
    }

    void Check(string name, string appId, bool installed)
    {
        if (string.IsNullOrEmpty(name))
            return;
        int mine = ++round;
        Say("Looking up " + name + " on Steam\u2026");
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                string problem = null,
                    id = appId,
                    title = name;
                FitResult r = null;
                try
                {
                    if (id == null)
                    {
                        id = EpicArt.SteamId(name);
                        if (id == null)
                        {
                            string near;
                            id = Nearest(name, out near);
                            if (id != null)
                                title = near;
                        }
                    }
                    if (id == null)
                        problem =
                            "Steam has no game called \u201C"
                            + name
                            + "\u201D. Check the spelling. Games that aren\u2019t on Steam can\u2019t be checked.";
                    else
                    {
                        var n = SteamNeeds.Get(id);
                        if (n.Name != "")
                            title = n.Name;
                        if (!n.Any)
                            problem =
                                title
                                + " doesn\u2019t list any PC requirements on Steam"
                                + (n.Name == "" ? " (or its page isn\u2019t open to everyone)" : " yet")
                                + ".";
                        else
                            r = CanRun.Compare(n, MyPc.Get(), Storage.Summaries(new List<Game>()), installed);
                    }
                }
                catch (WebException x)
                {
                    var h = x.Response as HttpWebResponse;
                    problem =
                        h != null && (int)h.StatusCode == 429
                            ? "Steam is busy with too many questions. Try again in a few minutes."
                            : "Couldn\u2019t reach Steam. Check your internet connection and try again.";
                }
                catch (Exception x)
                {
                    problem = "Couldn\u2019t check this game: " + x.Message;
                }
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (mine != round)
                                        return;
                                    if (problem != null)
                                    {
                                        Say(problem);
                                        return;
                                    }
                                    result = r;
                                    shownName = title;
                                    shownId = id;
                                    changed();
                                }
                            )
                        )
                );
            }
        );
    }

    // The first game Steam's own search gives for a name that isn't written exactly as Steam has it
    static string Nearest(string name, out string title)
    {
        title = name;
        var items =
            Json.At(
                Json.Parse(Web.Get("https://store.steampowered.com/api/storesearch/?l=english&cc=US&term=" + Uri.EscapeDataString(name))),
                "items"
            ) as List<object>;
        var hit = items == null ? null : items.FirstOrDefault(i => Json.At(i, "id") is double);
        if (hit == null)
            return null;
        title = Json.At(hit, "name") as string ?? name;
        return ((long)(double)Json.At(hit, "id")).ToString();
    }

    void Draw(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Bg);
        using (var wrap = new StringFormat { Trimming = StringTrimming.EllipsisWord })
        using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (var dim = new SolidBrush(Theme.Dim))
        using (var soft = new SolidBrush(Color.FromArgb(214, 218, 230)))
        {
            if (result == null)
            {
                g.DrawString(note, Theme.Font(11), dim, new RectangleF(20, 90, body.Width - 40, 120), mid);
                return;
            }
            var banner = new RectangleF(0, 0, body.Width - 1, 54);
            using (var p = Theme.Round(banner, 10))
            using (var b = new SolidBrush(FitResult.Tint(result.Overall)))
                g.FillPath(b, p);
            g.DrawString(result.Title, Theme.Font(15, FontStyle.Bold), Brushes.White, 16, 12);
            float w = g.MeasureString(result.Title, Theme.Font(15, FontStyle.Bold)).Width;
            using (
                var right = new StringFormat
                {
                    Alignment = StringAlignment.Far,
                    LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter,
                    FormatFlags = StringFormatFlags.NoWrap,
                }
            )
                g.DrawString(
                    shownName,
                    Theme.Font(11, FontStyle.Bold),
                    Brushes.White,
                    new RectangleF(w + 36, 0, body.Width - w - 54, 54),
                    right
                );
            g.DrawString(Lang.T("YOUR PC"), Theme.Font(8, FontStyle.Bold), dim, 150, 64);
            g.DrawString(Lang.T("MINIMUM"), Theme.Font(8, FontStyle.Bold), dim, 340, 64);
            g.DrawString(Lang.T("RECOMMENDED"), Theme.Font(8, FontStyle.Bold), dim, 528, 64);
            float y = 84;
            foreach (var r in result.Rows)
            {
                var card = new RectangleF(0, y, body.Width - 1, 48);
                using (var p = Theme.Round(card, 8))
                using (var b = new SolidBrush(Theme.Panel))
                    g.FillPath(b, p);
                var dot = new RectangleF(12, y + 13, 22, 22);
                using (var b = new SolidBrush(FitResult.Tint(r.Fit)))
                    g.FillEllipse(b, dot);
                g.DrawString(
                    r.Fit == Fit.Good || r.Fit == Fit.Ok ? "\u2713"
                        : r.Fit == Fit.Unknown ? "?"
                        : r.Fit == Fit.Close ? "!"
                        : "\u2715",
                    Theme.Font(9, FontStyle.Bold),
                    Brushes.White,
                    new RectangleF(dot.X, dot.Y + 1, dot.Width, dot.Height),
                    mid
                );
                g.DrawString(r.Part, Theme.Font(9.5f, FontStyle.Bold), Brushes.White, new RectangleF(42, y + 15, 106, 20), one);
                g.DrawString(r.Mine, Theme.Font(8.75f), Brushes.White, new RectangleF(150, y + 8, 180, 34), wrap);
                g.DrawString(r.Min == "" ? "\u2014" : r.Min, Theme.Font(8.25f), soft, new RectangleF(340, y + 8, 180, 34), wrap);
                g.DrawString(r.Rec == "" ? "\u2014" : r.Rec, Theme.Font(8.25f), soft, new RectangleF(528, y + 8, 178, 34), wrap);
                y += 53;
            }
            g.DrawString(
                Lang.T(
                    (result.SpaceNote != "" ? result.SpaceNote + " " : "")
                        + "A rough guide from the game\u2019s Steam page. Settings, resolution and updates change how a game really runs."
                ),
                Theme.Font(8.5f),
                dim,
                new RectangleF(0, y + 2, body.Width, 34),
                wrap
            );
        }
    }

    public static void Open(IWin32Window owner, string name, string appId, bool installed, Action openSpace)
    {
        using (var w = new CanRunWindow(openSpace))
        {
            if (!string.IsNullOrEmpty(name))
            {
                w.box.Text = name;
                w.Shown += delegate
                {
                    w.Check(name, appId, installed);
                };
            }
            w.ShowDialog(owner);
        }
    }
}
