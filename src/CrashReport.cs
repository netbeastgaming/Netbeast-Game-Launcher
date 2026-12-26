// Netbeast - crash reporting. Any unhandled error is written to crash.log, shown to the person (so they know what happened
// and that a report is being sent), and posted to the developer's webhook so they can fix it. Nothing is sent if it's turned off.
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Windows.Forms;

static class CrashReport
{
    static readonly string LogFile = Path.Combine(Program.DataDir, "crash.log");
    static int handling; // guard: a crash while handling a crash must not loop

    public static string LogPath
    {
        get { return LogFile; }
    }

    // On Linux an older drawing library (Mono's, as Ubuntu 22.04 has it) can't draw some shapes. That one piece isn't drawn: it's
    // noted once in drawing.log, and it's not a crash
    public static bool DrawingOnly(Exception x)
    {
        return Program.OnMono && x != null && (x.Message ?? "").Contains("GDI+ status") && (x.StackTrace ?? "").Contains("OnPaint");
    }

    static bool drawingNoted;

    public static void Handle(Exception x, string source)
    {
        if (DrawingOnly(x))
        {
            if (!drawingNoted)
            {
                drawingNoted = true;
                Program.Try(() => Program.Log("drawing.log", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Scrub(x.ToString())));
            }
            return;
        }
        if (System.Threading.Interlocked.Exchange(ref handling, 1) == 1)
            return;
        string report = "";
        try
        {
            report = Build(x, source);
        }
        catch { }
        try
        {
            Save(report);
        }
        catch { }
        bool sent = false;
        if (Settings.SendCrashReports)
            try
            {
                sent = Send(report);
            }
            catch { }
        try
        {
            Show(x, sent);
        }
        catch { }
        handling = 0;
    }

    static string Build(Exception x, string source)
    {
        var sb = new StringBuilder();
        sb.AppendLine("===== Netbeast crash =====");
        sb.AppendLine("Time:    " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("Version: " + Program.Version + (Program.OnMono ? " (Mono)" : ""));
        sb.AppendLine("OS:      " + Environment.OSVersion + (Environment.Is64BitProcess ? " 64-bit" : " 32-bit"));
        sb.AppendLine("CLR:     " + Environment.Version);
        sb.AppendLine("Source:  " + source);
        sb.AppendLine();
        sb.AppendLine(Scrub(x == null ? "Unknown error (no exception object)." : x.ToString()));
        var inner = x == null ? null : x.InnerException;
        while (inner != null)
        {
            sb.AppendLine();
            sb.AppendLine("-- inner exception --");
            sb.AppendLine(Scrub(inner.ToString()));
            inner = inner.InnerException;
        }
        return sb.ToString();
    }

    // Keeps the person's Windows user name out of the paths in the report
    static string Scrub(string s)
    {
        if (string.IsNullOrEmpty(s))
            return s;
        try
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(profile))
                s = s.Replace(profile, "%USER%");
            var user = Environment.UserName;
            if (!string.IsNullOrEmpty(user) && user.Length > 2)
                s = s.Replace(user, "%USER%");
        }
        catch { }
        return s;
    }

    static void Save(string report)
    {
        Program.Try(() => Directory.CreateDirectory(Program.DataDir));
        // keep the log from growing without bound: trim to roughly the most recent 100 KB
        Program.Try(() =>
        {
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 200000)
            {
                var all = File.ReadAllText(LogFile);
                File.WriteAllText(LogFile, all.Substring(all.Length - 100000));
            }
        });
        Program.Log(Path.GetFileName(LogFile), report + Environment.NewLine);
        Program.Try(
            () =>
                File.AppendAllText(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Netbeast-error.txt"),
                    report + Environment.NewLine + Environment.NewLine
                )
        );
    }

    // The developer's crash-report destination: a webhook the author set in Settings, or the one baked into this build
    static string Webhook
    {
        get
        {
            var w = (Settings.CrashWebhook ?? "").Trim();
            return w != "" ? w : (BuiltInKeys.CrashWebhook ?? "").Trim();
        }
    }

    // Posts the report to the developer's webhook (Discord-style JSON). Best-effort, short timeout. True if it went through.
    public static bool Send(string report)
    {
        var hook = Webhook;
        if (hook == "")
            return false;
        try
        {
            Program.Try(() => ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072);
            var content = report.Length > 1850 ? report.Substring(0, 1850) + "\n\u2026(truncated)" : report;
            var json = "{\"content\":" + JsonString("**Netbeast crash report**\n```\n" + content + "\n```") + NoPings + "}";
            var req = (HttpWebRequest)WebRequest.Create(hook);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Timeout = 8000;
            req.UserAgent = "Netbeast/" + Program.Version;
            var bytes = Encoding.UTF8.GetBytes(json);
            req.ContentLength = bytes.Length;
            using (var s = req.GetRequestStream())
                s.Write(bytes, 0, bytes.Length);
            using (var resp = (HttpWebResponse)req.GetResponse())
                return (int)resp.StatusCode < 400;
        }
        catch
        {
            return false;
        }
    }

    const string NoPings = ",\"allowed_mentions\":{\"parse\":[]}"; // nothing in a report can notify people
    public static bool CanSend
    {
        get { return Webhook != ""; }
    }

    // "Report a problem": what the person wrote, and the details they saw as a file with it
    public static bool Problem(string text, string from, string details)
    {
        var hook = Webhook;
        if (hook == "")
            return false;
        try
        {
            Program.Try(() => ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072);
            var say = "**Problem report** (Netbeast " + Program.Version + ")\n" + text + (from != "" ? "\n\nFrom: " + from : "");
            if (say.Length > 1900)
                say = say.Substring(0, 1900) + "\u2026";
            var cut = "netbeast" + Guid.NewGuid().ToString("N");
            var body = Encoding.UTF8.GetBytes(
                "--"
                    + cut
                    + "\r\nContent-Disposition: form-data; name=\"payload_json\"\r\nContent-Type: application/json\r\n\r\n{\"content\":"
                    + JsonString(say)
                    + NoPings
                    + "}\r\n--"
                    + cut
                    + "\r\nContent-Disposition: form-data; name=\"files[0]\"; filename=\"details.txt\"\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n"
                    + Scrub(details)
                    + "\r\n--"
                    + cut
                    + "--\r\n"
            );
            var req = (HttpWebRequest)WebRequest.Create(hook);
            req.Method = "POST";
            req.ContentType = "multipart/form-data; boundary=" + cut;
            req.Timeout = 15000;
            req.UserAgent = "Netbeast/" + Program.Version;
            req.ContentLength = body.Length;
            using (var s = req.GetRequestStream())
                s.Write(body, 0, body.Length);
            using (var resp = (HttpWebResponse)req.GetResponse())
                return (int)resp.StatusCode < 400;
        }
        catch
        {
            return false;
        }
    }

    // The newest crash in crash.log, if it's from the last days; null otherwise
    public static string Last(int days)
    {
        try
        {
            if (!File.Exists(LogFile) || File.GetLastWriteTime(LogFile) < DateTime.Now.AddDays(-days))
                return null;
            var t = File.ReadAllText(LogFile);
            int i = t.LastIndexOf("===== Netbeast crash =====", StringComparison.Ordinal);
            if (i < 0)
                return null;
            t = Scrub(t.Substring(i));
            return t.Length > 6000 ? t.Substring(0, 6000) + "\n(shortened)" : t;
        }
        catch
        {
            return null;
        }
    }

    static string JsonString(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in s)
        {
            if (c == '"' || c == '\\')
                sb.Append('\\').Append(c);
            else if (c == '\n')
                sb.Append("\\n");
            else if (c == '\r') { }
            else if (c == '\t')
                sb.Append("\\t");
            else if (c < 32)
                sb.Append("\\u").Append(((int)c).ToString("x4"));
            else
                sb.Append(c);
        }
        return sb.Append('"').ToString();
    }

    static void Show(Exception x, bool sent)
    {
        var reason = x == null ? "an unknown error" : x.Message;
        var what =
            sent ? "A crash report has just been sent to the developer to help get it fixed."
            : Settings.SendCrashReports ? "A crash report was saved, but couldn't be sent right now."
            : "Crash reporting is turned off, so nothing was sent.";
        var msg =
            "Netbeast ran into a problem.\n\nReason:\n"
            + reason
            + "\n\n"
            + what
            + "\n\nFull details are in crash.log in your Netbeast folder (and Netbeast-error.txt on your Desktop).";
        MessageBox.Show(msg, "Netbeast crashed", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
