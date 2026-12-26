// Netbeast - games from Amazon (Prime Gaming), installed and started without Amazon's launcher, with your own Amazon sign-in. You sign in on Amazon's own page;
// Netbeast is then one of your Amazon devices, and signing out takes it off that list again. Windows only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

static class AmazonAccount
{
    internal static string Api = "https://api.amazon.com",
        Shop = "https://gaming.amazon.com/api/distribution/";
    const string Device = "A2UMVHOX7UP4V7",
        App = "\"app_name\":\"AGSLauncher for Windows\",\"app_version\":\"1.0.0\"";
    static readonly string file = Path.Combine(Program.DataDir, "amazon-account.dat");
    static readonly object gate = new object();
    static string refresh,
        access,
        serial = "";
    static DateTime until;
    static volatile bool loaded;
    public static string Name = "";
    static string verifier,
        newSerial;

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
        Program.Try(() =>
        {
            if (!File.Exists(file))
                return;
            var p = Encoding.UTF8.GetString(Secret.Unprotect(File.ReadAllBytes(file))).Split('\n');
            if (p.Length >= 3)
            {
                refresh = p[0];
                serial = p[1];
                Name = p[2];
            }
        });
    }

    static void Save()
    {
        Program.Try(() =>
        {
            Directory.CreateDirectory(Program.DataDir);
            File.WriteAllBytes(file, Secret.Protect(Encoding.UTF8.GetBytes(refresh + "\n" + serial + "\n" + Name.Replace("\n", " "))));
        });
    }

    public static bool SignedIn
    {
        get
        {
            Load();
            return !string.IsNullOrEmpty(refresh);
        }
    }

    static string Url64(byte[] b)
    {
        return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    static string ClientId(string s)
    {
        return string.Concat(Encoding.ASCII.GetBytes(s + "#" + Device).Select(b => b.ToString("x2")).ToArray());
    }

    // Amazon's own sign-in page. It ends at www.amazon.com with a one-time code in the address
    public static string Begin()
    {
        var r = new byte[32];
        using (var g = new RNGCryptoServiceProvider())
            g.GetBytes(r);
        verifier = Url64(r);
        newSerial = Guid.NewGuid().ToString("N").ToUpperInvariant();
        string challenge;
        using (var h = SHA256.Create())
            challenge = Url64(h.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        var q = new[]
        {
            "openid.ns",
            "http://specs.openid.net/auth/2.0",
            "openid.claimed_id",
            "http://specs.openid.net/auth/2.0/identifier_select",
            "openid.identity",
            "http://specs.openid.net/auth/2.0/identifier_select",
            "openid.mode",
            "checkid_setup",
            "openid.oa2.scope",
            "device_auth_access",
            "openid.ns.oa2",
            "http://www.amazon.com/ap/ext/oauth/2",
            "openid.oa2.response_type",
            "code",
            "openid.oa2.code_challenge_method",
            "S256",
            "openid.oa2.client_id",
            "device:" + ClientId(newSerial),
            "language",
            "en_US",
            "marketPlaceId",
            "ATVPDKIKX0DER",
            "openid.return_to",
            "https://www.amazon.com",
            "openid.pape.max_auth_age",
            "0",
            "openid.assoc_handle",
            "amzn_sonic_games_launcher",
            "pageId",
            "amzn_sonic_games_launcher",
            "openid.oa2.code_challenge",
            challenge,
        };
        var s = new StringBuilder("https://www.amazon.com/ap/signin?");
        for (int i = 0; i < q.Length; i += 2)
            s.Append(i > 0 ? "&" : "").Append(q[i]).Append('=').Append(Uri.EscapeDataString(q[i + 1]));
        return s.ToString();
    }

    // The code, once the page has got there; "" on every other page
    public static string CodeIn(string url)
    {
        Uri u;
        if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https" || u.Host != "www.amazon.com")
            return "";
        var m = Regex.Match(u.Query, @"[?&]openid\.oa2\.authorization_code=([^&]+)");
        return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : "";
    }

    static string Post(string url, string body, string bearer = null)
    {
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.ContentType] = "application/json";
            if (bearer != null)
                w.Headers[HttpRequestHeader.Authorization] = "bearer " + bearer;
            return w.UploadString(url, body);
        }
    }

    static string Q(string s)
    {
        return "\"" + StreamJson.Escape(s) + "\"";
    }

    public static void Finish(string code)
    {
        var j = Json.Parse(
            Post(
                Api + "/auth/register",
                "{\"auth_data\":{\"authorization_code\":"
                    + Q(code)
                    + ",\"client_domain\":\"DeviceLegacy\",\"client_id\":"
                    + Q(ClientId(newSerial))
                    + ",\"code_algorithm\":\"SHA-256\",\"code_verifier\":"
                    + Q(verifier)
                    + ",\"use_global_authentication\":false},"
                    + "\"registration_data\":{"
                    + App
                    + ",\"device_model\":\"Windows\",\"device_name\":null,\"device_serial\":"
                    + Q(newSerial)
                    + ",\"device_type\":\""
                    + Device
                    + "\",\"domain\":\"Device\",\"os_version\":\"10.0.19044.0\"},\"requested_extensions\":[\"customer_info\",\"device_info\"],\"requested_token_type\":[\"bearer\",\"mac_dms\"],\"user_context_map\":{}}"
            )
        );
        var t = Json.At(j, "response.success.tokens.bearer");
        var a = Json.At(t, "access_token") as string;
        var r = Json.At(t, "refresh_token") as string;
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(r))
            throw new Exception("Amazon didn\u2019t accept the sign-in.");
        lock (gate)
        {
            loaded = true;
            access = a;
            refresh = r;
            Until(Json.At(t, "expires_in"));
            serial = Json.At(j, "response.success.extensions.device_info.device_serial_number") as string ?? newSerial;
            Name =
                Json.At(j, "response.success.extensions.customer_info.given_name") as string
                ?? Json.At(j, "response.success.extensions.customer_info.name") as string
                ?? "";
            Save();
        }
    }

    static void Until(object secs)
    {
        double s;
        if (
            !double.TryParse(
                Convert.ToString(secs, System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture,
                out s
            )
        )
            s = 3600;
        until = DateTime.UtcNow.AddSeconds(Math.Max(60, s - 120));
    }

    static string Access()
    {
        lock (gate)
        {
            Load();
            if (string.IsNullOrEmpty(refresh))
                throw new Exception("Sign in to Amazon in Settings first.");
            if (access != null && DateTime.UtcNow < until)
                return access;
            string j;
            try
            {
                j = Post(
                    Api + "/auth/token",
                    "{\"source_token\":"
                        + Q(refresh)
                        + ",\"source_token_type\":\"refresh_token\",\"requested_token_type\":\"access_token\","
                        + App
                        + "}"
                );
            }
            catch (WebException x)
            {
                var r = x.Response as HttpWebResponse;
                if (r == null)
                    throw new Exception("Couldn\u2019t reach Amazon. Check your internet connection.");
                if ((int)r.StatusCode == 400 || (int)r.StatusCode == 401)
                {
                    Clear();
                    throw new Exception("Your Amazon sign-in has ended. Sign in again in Settings.");
                }
                throw new Exception("Amazon isn\u2019t answering right now (" + (int)r.StatusCode + ").");
            }
            var a = Json.Text(j, "access_token");
            if (a == "")
                throw new Exception("Amazon\u2019s answer made no sense.");
            access = a;
            Until(Json.At(Json.Parse(j), "expires_in"));
            return access;
        }
    }

    static void Clear()
    {
        refresh = access = null;
        Name = "";
        Program.Try(() => File.Delete(file));
    }

    public static void SignOut()
    {
        string t = null;
        Program.Try(() =>
        {
            if (SignedIn)
                t = Access();
        });
        lock (gate)
            Clear();
        if (t != null)
            Program.Try(() => Post(Api + "/auth/deregister", "{\"request_metadata\":{" + App + "}}", t));
    }

    static object Ask(string what, string body)
    {
        var t = Access();
        bool list = what.EndsWith(".GetEntitlements");
        using (var w = Web.Client())
        {
            w.Headers["X-Amz-Target"] = "com.amazon.animusdistributionservice." + what;
            w.Headers["x-amzn-token"] = t;
            w.Headers["UserAgent"] = "com.amazon.agslauncher.win/3.0.9202.1";
            w.Headers[HttpRequestHeader.ContentType] = "application/json";
            w.Headers[HttpRequestHeader.ContentEncoding] = "amz-1.0";
            return Json.Parse(w.UploadString(Shop + (list ? "entitlements" : "v2/public"), body));
        }
    }

    // Every game you've claimed. Item: Amazon's number for your copy, Ns: its code for the game
    public static List<StoreOwned.Own> Library()
    {
        var o = new List<StoreOwned.Own>();
        var seen = new HashSet<string>();
        string hash,
            next = null;
        Access();
        using (var h = SHA256.Create())
            hash = BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(serial))).Replace("-", "");
        for (int page = 0; page < 200; page++)
        {
            var j = Ask(
                "entitlement.AnimusEntitlementsService.GetEntitlements",
                "{\"Operation\":\"GetEntitlements\",\"clientId\":\"Sonic\",\"syncPoint\":null,\"nextToken\":"
                    + (next == null ? "null" : Q(next))
                    + ",\"maxResults\":50,\"productIdFilter\":null,\"keyId\":\"d5dc8b8b-86c8-4fc4-ae93-18c0def5314d\",\"hardwareHash\":\""
                    + hash
                    + "\"}"
            );
            var l = Json.At(j, "entitlements") as List<object>;
            if (l == null)
                throw new Exception("Amazon\u2019s answer made no sense.");
            foreach (var e in l)
            {
                var id = Json.At(e, "product.id") as string ?? "";
                var title = Json.At(e, "product.title") as string ?? "";
                if (id == "" || title == "" || Json.At(e, "product.productLine") as string == "Twitch:FuelEntitlement" || !seen.Add(id))
                    continue;
                o.Add(
                    new StoreOwned.Own
                    {
                        Id = id,
                        Name = Regex.Replace(title, "[\u00AE\u2122\u00A9]", ""),
                        Ns = Json.At(e, "product.sku") as string ?? "",
                        Item = Json.At(e, "id") as string ?? "",
                    }
                );
            }
            next = Json.At(j, "nextToken") as string;
            if (string.IsNullOrEmpty(next))
                break;
        }
        return o;
    }

    // Where the game's files are now, and which version that is
    public static string Download(Game g, out string version)
    {
        var item = g.EpicItem;
        if (string.IsNullOrEmpty(item))
        {
            var own = Library().FirstOrDefault(x => x.Id == g.AppId);
            if (own == null)
                throw new NotSupportedException("This game isn\u2019t in your Amazon library.");
            item = own.Item;
        }
        try
        {
            var j = Ask(
                "external.AnimusDistributionService.GetGameDownload",
                "{\"entitlementId\":" + Q(item) + ",\"Operation\":\"GetGameDownload\"}"
            );
            version = Json.At(j, "versionId") as string ?? "";
            var u = Json.At(j, "downloadUrl") as string ?? "";
            if (!u.StartsWith("http"))
                throw new Exception("Amazon didn\u2019t hand over this game.");
            return u;
        }
        catch (WebException x)
        {
            var r = x.Response as HttpWebResponse;
            if (r == null)
                throw new Exception("Couldn\u2019t reach Amazon. Check your internet connection.");
            throw new Exception("Amazon didn\u2019t hand over this game (" + (int)r.StatusCode + ").");
        }
    }

    public static Dictionary<string, string> Newest(IEnumerable<string> ids)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var d =
            Json.At(
                Ask(
                    "external.AnimusDistributionService.GetLiveVersionIds",
                    "{\"adgProductIds\":[" + string.Join(",", ids.Select(Q).ToArray()) + "],\"Operation\":\"GetLiveVersions\"}"
                ),
                "adgProductIdToVersionIdMap"
            ) as Dictionary<string, object>;
        if (d != null)
            foreach (var x in d)
                if (x.Value is string)
                    o[x.Key] = (string)x.Value;
        return o;
    }
}

// Amazon's list of a game's files: a short head, then the packed list, signed by Amazon
static class AmazonList
{
    // Amazon's public key, to check that the list really comes from Amazon
    internal static string Key =
        "6fSRMUi3VpTtv9P4+KvMAcAIP4SYbTQfB1ns7vyUjsj8nrF2lGNtQTtGLnrNmM2ElZ2R7VmQtNiRtPMxToIWRajin0H0OyzGrHA8P6w96Mj4q1JeORCzJeVFgLOBClCCMmB+5bJBWnJcq/sEMwu9gGynCeiYNLt7ZMVpL1GOsNjl+yLk7OMMGpMj1JWCVFfgYE9Lud1QZJllFAWhRBoTwTctAUZTikObFUoBm+KEiCsKIcay4WOybvJwxTNBUl2GL8c+ihrT2ntLPpb9aIJE/gXU3Ihl5oXe/0P/QN0CRu/ybXWLiGzIYqKIok4nepkdo8V3gWR55K801pOuck0Baw==";

    // The parts of a message in Google's "protobuf" format: number, value, or bytes
    struct Part
    {
        public int No;
        public long Num;
        public int At,
            Len;
    }

    static List<Part> Parts(byte[] b, int at, int len)
    {
        var o = new List<Part>();
        int p = at,
            end = at + len;
        if (end > b.Length || len < 0)
            throw new InvalidDataException();
        Func<long> num = () =>
        {
            long v = 0;
            for (int s = 0; ; s += 7)
            {
                if (p >= end || s > 63)
                    throw new InvalidDataException();
                var x = b[p++];
                v |= (long)(x & 127) << s;
                if (x < 128)
                    return v;
            }
        };
        while (p < end)
        {
            long k = num();
            var a = new Part { No = (int)(k >> 3) };
            switch (k & 7)
            {
                case 0:
                    a.Num = num();
                    break;
                case 1:
                    p += 8;
                    break;
                case 5:
                    p += 4;
                    break;
                case 2:
                    long n = num();
                    if (n < 0 || n > end - p)
                        throw new InvalidDataException();
                    a.At = p;
                    a.Len = (int)n;
                    p += (int)n;
                    break;
                default:
                    throw new InvalidDataException();
            }
            o.Add(a);
        }
        return o;
    }

    static string Text(byte[] b, Part p)
    {
        return Encoding.UTF8.GetString(b, p.At, p.Len);
    }

    static byte[] Cut(byte[] b, Part p)
    {
        return b.Skip(p.At).Take(p.Len).ToArray();
    }

    public static EpicPlan Read(byte[] b)
    {
        if (b.Length < 8)
            throw new InvalidDataException("Amazon sent an empty file list.");
        int head = b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3];
        if (head < 0 || head > b.Length - 4)
            throw new InvalidDataException("Amazon sent a file list Netbeast can\u2019t read.");
        long pack = 0,
            how = 0;
        byte[] sign = null;
        foreach (var p in Parts(b, 4, head))
            if (p.No == 1)
            {
                foreach (var x in Parts(b, p.At, p.Len))
                    if (x.No == 1)
                        pack = x.Num;
            }
            else if (p.No == 3)
                foreach (var x in Parts(b, p.At, p.Len))
                    if (x.No == 1)
                        how = x.Num;
                    else if (x.No == 2)
                        sign = Cut(b, x);
        var raw = b.Skip(4 + head).ToArray();
        if (pack == 1)
            raw = Lzma.Unpack(raw, 400000000);
        else if (pack != 0)
            throw new NotSupportedException("Amazon packed this game\u2019s file list in a way Netbeast doesn\u2019t know.");
        if (how != 0 || sign == null)
            throw new Exception("Amazon\u2019s file list isn\u2019t signed.");
        using (var r = new RSACryptoServiceProvider())
        {
            r.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(Key), Exponent = new byte[] { 1, 0, 1 } });
            if (!r.VerifyData(raw, sign, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new Exception("The file list isn\u2019t really from Amazon, so nothing was installed.");
        }
        var o = new EpicPlan();
        var first = Parts(raw, 0, raw.Length).FirstOrDefault(p => p.No == 1);
        if (first.No == 0)
            throw new Exception("Amazon sent an empty file list.");
        foreach (var f in Parts(raw, first.At, first.Len))
            if (f.No == 2)
            {
                var i = new EpicPlan.Item
                {
                    Name = "",
                    Sha = new byte[0],
                    Tags = new string[0],
                };
                foreach (var x in Parts(raw, f.At, f.Len))
                    if (x.No == 1)
                        i.Name = Text(raw, x).Replace('\\', '/');
                    else if (x.No == 3)
                        i.Size = x.Num;
                    else if (x.No == 5)
                        foreach (var y in Parts(raw, x.At, x.Len))
                            if (y.No == 1 && y.Num != 0)
                                throw new NotSupportedException(
                                    "Netbeast can\u2019t check this game\u2019s files yet, so it doesn\u2019t install it."
                                );
                            else if (y.No == 2)
                                i.Sha = Cut(raw, y);
                if (i.Sha.Length != 32 || i.Size < 0)
                    throw new Exception("Amazon\u2019s file list is incomplete.");
                o.Files.Add(i);
            }
        if (o.Files.Count == 0)
            throw new Exception("Amazon sent an empty file list.");
        return o;
    }
}

// Amazon hands over whole files, named after their checksum. Six at a time; a stopped one goes on where it was
class AmazonDownload : Fetch
{
    readonly EpicPlan plan;
    readonly string folder,
        log,
        version;
    string from;
    readonly Func<bool> stop;
    readonly Func<string> again;
    readonly bool[] good;
    int next;
    int[] line;
    Exception failed;
    volatile bool lost;
    long fine = DateTime.UtcNow.Ticks,
        renewed;
    public override bool Offline
    {
        get { return lost && DateTime.UtcNow.Ticks - Interlocked.Read(ref fine) > 8 * TimeSpan.TicksPerSecond; }
    }

    // again: asks Amazon for a fresh address (they run out)
    public AmazonDownload(EpicPlan p, string folder, string log, string from, string version, Func<string> again, Func<bool> stop)
    {
        plan = p;
        this.folder = folder;
        this.log = log;
        this.from = from;
        this.version = version;
        this.again = again;
        this.stop = stop;
        good = new bool[p.Files.Count];
    }

    string At(int i)
    {
        return Path.Combine(folder, plan.Files[i].Name.Replace('/', Path.DirectorySeparatorChar));
    }

    bool Same(int i, string path)
    {
        var f = new FileInfo(path);
        if (!f.Exists || f.Length != plan.Files[i].Size)
            return false;
        using (var h = SHA256.Create())
        using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
        {
            var b = new byte[1 << 20];
            int n;
            while ((n = s.Read(b, 0, b.Length)) > 0)
            {
                if (stop())
                    return false;
                h.TransformBlock(b, 0, n, b, 0);
            }
            h.TransformFinalBlock(b, 0, 0);
            return h.Hash.SequenceEqual(plan.Files[i].Sha);
        }
    }

    public override bool Run()
    {
        for (int i = 0; i < good.Length; i++)
        {
            Total += plan.Files[i].Size;
            if (At(i).Length > 247)
                throw new Exception(
                    "That folder\u2019s name is too long for this game\u2019s files. Pick a shorter place, like D:\\Games."
                );
        }
        // the notes: "F 3" was right before anything was downloaded, "D 3" was downloaded
        bool on = File.Exists(log);
        if (on)
        {
            var l = File.ReadAllLines(log);
            if (l.Length == 0 || l[0] != "M " + version)
            {
                File.Delete(log);
                on = false;
            }
            else
                foreach (var x in l.Skip(1))
                {
                    int i;
                    if (
                        x.Length > 2
                        && int.TryParse(x.Substring(2), out i)
                        && i >= 0
                        && i < good.Length
                        && new FileInfo(At(i)).Exists
                        && new FileInfo(At(i)).Length == plan.Files[i].Size
                    )
                        good[i] = true;
                }
        }
        if (!on)
        {
            Phase = "Checking the files";
            for (int i = 0; i < good.Length; i++)
            {
                if (stop())
                    return false;
                good[i] = Same(i, At(i));
                Checked += plan.Files[i].Size;
            }
            if (stop())
                return false;
            File.WriteAllLines(
                log,
                new[] { "M " + version }.Concat(Enumerable.Range(0, good.Length).Where(i => good[i]).Select(i => "F " + i)).ToArray()
            );
        }
        long left = 0;
        for (int i = 0; i < good.Length; i++)
            if (good[i])
                Got += plan.Files[i].Size;
            else
            {
                left += plan.Files[i].Size;
                var part = new FileInfo(At(i) + ".nbpart");
                if (part.Exists)
                {
                    long n = Math.Min(part.Length, plan.Files[i].Size);
                    left -= n;
                    Got += n;
                }
            }
        long free = long.MaxValue;
        Program.Try(() => free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))).AvailableFreeSpace);
        if (free < left + 200000000L)
            throw new Exception("There isn\u2019t enough room: " + Storage.Size(left) + " more is needed.");
        line = Enumerable.Range(0, good.Length).Where(i => !good[i]).OrderByDescending(i => plan.Files[i].Size).ToArray();
        Phase = "Downloading";
        ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 16);
        using (var w = new StreamWriter(new FileStream(log, FileMode.Append, FileAccess.Write, FileShare.Read)))
        {
            var all = Enumerable.Range(0, Math.Min(6, line.Length)).Select(k => new Thread(() => Work(w)) { IsBackground = true }).ToList();
            all.ForEach(t => t.Start());
            all.ForEach(t => t.Join());
        }
        if (failed != null)
            throw failed;
        return !stop();
    }

    void Work(StreamWriter w)
    {
        try
        {
            while (failed == null && !stop())
            {
                if (!Traffic.Rest(stop, s => Held = s))
                    return;
                int k = Interlocked.Increment(ref next) - 1;
                if (k >= line.Length)
                    return;
                int i = line[k];
                if (!One(i))
                    return;
                good[i] = true;
                lock (w)
                {
                    w.WriteLine("D " + i);
                    w.Flush();
                }
            }
        }
        catch (Exception x)
        {
            if (failed == null)
                failed = x;
        }
    }

    // One file, checked before it takes the old one's place. False: stopped
    bool One(int i)
    {
        var f = plan.Files[i];
        var path = At(i);
        var part = path + ".nbpart";
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var until = DateTime.UtcNow.AddMinutes(10);
        int bad = 0,
            tries = 0;
        Exception last = null;
        while (true)
        {
            if (stop() || failed != null)
                return false;
            long have = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (have > f.Size)
            {
                File.Delete(part);
                Interlocked.Add(ref Got, -Math.Min(have, f.Size));
                have = 0;
            }
            try
            {
                if (have < f.Size || f.Size == 0)
                    Fill(f, part, have);
                if (stop() && new FileInfo(part).Length < f.Size)
                    return false;
                if (Same(i, part))
                {
                    if (File.Exists(path))
                    {
                        File.SetAttributes(path, FileAttributes.Normal);
                        File.Delete(path);
                    }
                    File.Move(part, path);
                    return true;
                }
                if (stop())
                    return false;
                Interlocked.Add(ref Got, -new FileInfo(part).Length);
                File.Delete(part);
                if (++bad >= 3)
                    throw new Exception(
                        "A file of the game keeps coming in damaged (" + Path.GetFileName(path) + "). Press Resume to try again."
                    );
                continue;
            }
            catch (WebException x)
            {
                last = x;
                var r = x.Response as HttpWebResponse;
                if (r == null)
                    lost = true;
                else
                {
                    int c = (int)r.StatusCode;
                    r.Close();
                    if (c == 416)
                    {
                        if (File.Exists(part))
                        {
                            Interlocked.Add(ref Got, -new FileInfo(part).Length);
                            File.Delete(part);
                        }
                    }
                    else if (c == 401 || c == 403)
                        Renew();
                    if (++tries > 12)
                        break;
                }
            }
            catch (IOException x)
            {
                if (x is DirectoryNotFoundException || x is PathTooLongException || (x.HResult & 0xFFFF) == 112)
                    throw;
                last = x;
                lost = true;
            }
            if (DateTime.UtcNow > until)
                break;
            for (int k = 0; k < 12; k++)
            {
                if (stop() || failed != null)
                    return false;
                Thread.Sleep(250);
            }
        }
        throw new Exception(
            lost
                ? "The connection to Amazon was lost. Press Resume to go on from here."
                : "Amazon didn\u2019t hand over a file of the game (" + (last != null ? last.Message : "") + ")."
        );
    }

    void Renew()
    {
        lock (good)
        {
            if (DateTime.UtcNow.Ticks - renewed < TimeSpan.TicksPerMinute)
                return;
            renewed = DateTime.UtcNow.Ticks;
            Program.Try(() =>
            {
                var u = again();
                if (!string.IsNullOrEmpty(u))
                    from = u;
            });
        }
    }

    internal static string Join(string url, string tail)
    {
        int q = url.IndexOf('?');
        return q < 0 ? url.TrimEnd('/') + tail : url.Substring(0, q).TrimEnd('/') + tail + url.Substring(q);
    }

    void Fill(EpicPlan.Item f, string part, long have)
    {
        var q = (HttpWebRequest)WebRequest.Create(Join(from, "/files/" + BitConverter.ToString(f.Sha).Replace("-", "").ToLowerInvariant()));
        q.UserAgent = "Netbeast";
        q.Timeout = 30000;
        q.ReadWriteTimeout = 30000;
        if (have > 0)
            q.AddRange(have);
        using (var a = (HttpWebResponse)q.GetResponse())
        using (var s = a.GetResponseStream())
        {
            if (have > 0 && a.StatusCode != HttpStatusCode.PartialContent)
            {
                Interlocked.Add(ref Got, -have);
                have = 0;
            }
            using (var o = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 18))
            {
                var b = new byte[65536];
                int n;
                long all = have;
                while ((n = s.Read(b, 0, b.Length)) > 0)
                {
                    if ((all += n) > f.Size)
                        throw new IOException("too much");
                    o.Write(b, 0, n);
                    Interlocked.Add(ref Wire, n);
                    Interlocked.Add(ref Got, n);
                    lost = false;
                    Interlocked.Exchange(ref fine, DateTime.UtcNow.Ticks);
                    if (stop() || failed != null)
                        return;
                    Traffic.Take(n);
                    if (Settings.HoldPlaying && !Traffic.Rest(stop, x => Held = x))
                        return;
                }
                if (all < f.Size)
                    throw new IOException("cut short");
            }
        }
    }
}

// Amazon games on this PC that Netbeast installed, or Amazon's own launcher
static class AmazonGames
{
    static string Dir
    {
        get { return Path.Combine(Program.DataDir, "amazon"); }
    }

    static string Note(string id)
    {
        return Path.Combine(Dir, Regex.Replace(id ?? "", "[^A-Za-z0-9_-]", "_") + ".txt");
    }

    static string ListOf(string id)
    {
        return Path.ChangeExtension(Note(id), ".list");
    }

    static string[] ReadNote(string f)
    {
        try
        {
            var p = File.ReadAllText(f).Split('\t');
            return p.Length >= 6 ? p : null;
        }
        catch
        {
            return null;
        }
    } // id, folder, version, name, code, copy

    public static bool Has(Game g)
    {
        return !Program.Linux && g != null && g.Store == "Amazon" && !g.NotInstalled && g.AppId != null && File.Exists(Note(g.AppId));
    }

    static void Write(string id, string folder, string version, string name, string sku, string item)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(
            Note(id) + ".new",
            string.Join("\t", new[] { id, folder, version, name, sku, item }.Select(x => Regex.Replace(x ?? "", "[\t\r\n]", " ")).ToArray())
        );
        if (File.Exists(Note(id)))
            File.Delete(Note(id));
        File.Move(Note(id) + ".new", Note(id));
    }

    public static List<string> Names(Game g)
    {
        return AmazonList.Read(File.ReadAllBytes(ListOf(g.AppId))).Files.Select(f => f.Name).ToList();
    }

    public static void Installed(Game g, string folder, string version, byte[] list)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllBytes(ListOf(g.AppId), list);
        Write(g.AppId, folder, version, g.Name, g.EpicNs, g.EpicItem);
    }

    public static void Moved(Game g, string folder)
    {
        var p = ReadNote(Note(g.AppId));
        if (p != null)
            Write(p[0], folder, p[2], p[3], p[4], p[5]);
    }

    public static void Gone(Game g)
    {
        File.Delete(Note(g.AppId));
        Program.Try(() => File.Delete(ListOf(g.AppId)));
    }

    // fuel.json says what starts the game. It may have notes in it, which plain JSON hasn't
    internal static object Loose(string t)
    {
        var s = new StringBuilder();
        bool text = false;
        for (int i = 0; i < t.Length; i++)
        {
            char c = t[i];
            if (text)
            {
                s.Append(c);
                if (c == '\\' && i + 1 < t.Length)
                    s.Append(t[++i]);
                else if (c == '"')
                    text = false;
                continue;
            }
            if (c == '"')
            {
                text = true;
                s.Append(c);
                continue;
            }
            if (c == '/' && i + 1 < t.Length && t[i + 1] == '/')
            {
                while (i < t.Length && t[i] != '\n')
                    i++;
                continue;
            }
            if (c == '/' && i + 1 < t.Length && t[i + 1] == '*')
            {
                i = t.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (i < 0)
                    break;
                i++;
                continue;
            }
            if (c == ',')
            {
                int k = i + 1;
                while (k < t.Length && char.IsWhiteSpace(t[k]))
                    k++;
                if (k < t.Length && (t[k] == '}' || t[k] == ']'))
                    continue;
            }
            s.Append(c);
        }
        return Json.Parse(s.ToString().TrimStart('\uFEFF'));
    }

    internal static string Inside(string folder, string part)
    {
        try
        {
            var root = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var f = Path.GetFullPath(
                Path.Combine(
                    folder,
                    (part ?? "")
                        .Replace('\\', Path.DirectorySeparatorChar)
                        .Replace('/', Path.DirectorySeparatorChar)
                        .TrimStart(Path.DirectorySeparatorChar)
                )
            );
            return f.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? f : null;
        }
        catch
        {
            return null;
        }
    }

    internal static string Line(object args)
    {
        return string.Join(
            " ",
            (args as List<object> ?? new List<object>())
                .Select(a => a as string ?? "")
                .Where(a => a != "")
                .Select(a => a.IndexOfAny(new[] { ' ', '\t' }) >= 0 && !a.Contains("\"") ? "\"" + a + "\"" : a)
                .ToArray()
        );
    }

    static object Fuel(string folder)
    {
        try
        {
            var f = Path.Combine(folder, "fuel.json");
            return File.Exists(f) ? Loose(File.ReadAllText(f)) : null;
        }
        catch
        {
            return null;
        }
    }

    static bool Fill(Game g)
    {
        var m = Json.At(Fuel(g.Folder), "Main");
        var exe = Inside(g.Folder, Json.At(m, "Command") as string);
        if (exe == null || !File.Exists(exe))
            return false;
        g.DirectExe = exe;
        g.DirectArgs = Line(Json.At(m, "Args"));
        var wd = Json.At(m, "WorkingSubdirOverride") as string;
        g.DirectDir = string.IsNullOrEmpty(wd) ? g.Folder : Inside(g.Folder, wd) ?? g.Folder;
        return true;
    }

    public static void Read(List<Game> games)
    {
        if (Directory.Exists(Dir))
            foreach (var f in Directory.GetFiles(Dir, "*.txt"))
            {
                var p = ReadNote(f);
                if (p == null || !Directory.Exists(p[1]))
                    continue;
                var g = new Game
                {
                    Store = "Amazon",
                    AppId = p[0],
                    Folder = p[1],
                    EpicVersion = p[2],
                    Name = p[3],
                    EpicNs = p[4],
                    EpicItem = p[5],
                };
                if (!Fill(g))
                    continue;
                g.Target = g.DirectExe;
                games.Add(g);
            }
        // and the ones Amazon's own launcher installed: it leaves a line in Windows' list of programs
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
            Program.Try(() =>
            {
                using (var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                    if (k != null)
                        foreach (var top in k.GetSubKeyNames())
                            Program.Try(() =>
                            {
                                if (top.StartsWith("AmazonGames", StringComparison.OrdinalIgnoreCase))
                                    using (var a = k.OpenSubKey(top))
                                    {
                                        One(games, a);
                                        if (a != null)
                                            foreach (var n in a.GetSubKeyNames())
                                                using (var x = a.OpenSubKey(n))
                                                    One(games, x);
                                    }
                                else
                                    using (var x = k.OpenSubKey(top))
                                        One(games, x);
                            });
            });
    }

    static void One(List<Game> games, Microsoft.Win32.RegistryKey k)
    {
        if (k == null)
            return;
        var how = k.GetValue("UninstallString") as string ?? "";
        if (how.IndexOf("Amazon Game Remover.exe", StringComparison.OrdinalIgnoreCase) < 0)
            return;
        var m = Regex.Match(how, @"-p\s+(\S+)");
        var name = k.GetValue("DisplayName") as string;
        var dir = (k.GetValue("InstallLocation") as string ?? "").Trim('"');
        if (
            !m.Success
            || string.IsNullOrEmpty(name)
            || !Directory.Exists(dir)
            || games.Any(g => g.Store == "Amazon" && string.Equals(g.AppId, m.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
        )
            return;
        var o = new Game
        {
            Store = "Amazon",
            AppId = m.Groups[1].Value,
            Name = name,
            Folder = dir,
            Target = "amazon-games://play/" + m.Groups[1].Value,
        };
        Fill(o);
        games.Add(o);
    }

    // A few games look for these when they start
    public static void Around(ProcessStartInfo p, Game g)
    {
        var kit = Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.CommonApplicationData),
            "Amazon Games Services"
        );
        p.EnvironmentVariables["FUEL_DIR"] = Path.Combine(kit, "Legacy");
        p.EnvironmentVariables["AMAZON_GAMES_SDK_PATH"] = Path.Combine(kit, "AmazonGamesSDK");
        if (!string.IsNullOrEmpty(g.EpicItem))
            p.EnvironmentVariables["AMAZON_GAMES_FUEL_ENTITLEMENT_ID"] = g.EpicItem;
        if (!string.IsNullOrEmpty(g.EpicNs))
            p.EnvironmentVariables["AMAZON_GAMES_FUEL_PRODUCT_SKU"] = g.EpicNs;
        if (AmazonAccount.Name != "")
            p.EnvironmentVariables["AMAZON_GAMES_FUEL_DISPLAY_NAME"] = AmazonAccount.Name;
    }

    // Windows parts the game needs (like Visual C++): their own setup, from the game's own folder, once
    public static void Extras(Game g, string folder)
    {
        var l = (Json.At(Fuel(folder), "PostInstall") as List<object> ?? new List<object>())
            .Select(x => new { Exe = Inside(folder, Json.At(x, "Command") as string), Args = Line(Json.At(x, "Args")) })
            .Where(x => x.Exe != null && File.Exists(x.Exe))
            .ToList();
        if (l.Count == 0 || Program.Linux)
            return;
        new Thread(
            () =>
                Program.Try(() =>
                {
                    while (PlayTracker.Current != null)
                        Thread.Sleep(10000);
                    foreach (var x in l)
                        Program.Try(() =>
                        {
                            Installs.Log("extras for " + g.Name + ": " + Path.GetFileName(x.Exe));
                            using (
                                var p = Outside.Start(
                                    new ProcessStartInfo(x.Exe, x.Args)
                                    {
                                        UseShellExecute = true,
                                        WorkingDirectory = Path.GetDirectoryName(x.Exe),
                                    },
                                    true
                                )
                            )
                                if (p != null)
                                    p.WaitForExit(600000);
                        });
                })
        )
        {
            IsBackground = true,
        }.Start();
    }
}
