// Netbeast - streamer mode's connection check: asks each connected platform whether Netbeast's sign-in still works (nothing on
// the stream is changed), and remembers a platform that signed Netbeast out so the person can be asked to connect it again.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;

static class StreamHealth
{
    public enum State
    {
        Off,
        Ok,
        Lost,
        Unknown,
    } // Unknown: couldn't be reached, so nobody can say

    public class Result
    {
        public State State;
        public string Note = "";
        public DateTime At = DateTime.Now;
    }

    public static readonly string[] Platforms = { "Twitch", "Kick", "Rumble", "YouTube" };
    public static event Action Changed; // after a check (on a background thread)
    static readonly Dictionary<string, Result> last = new Dictionary<string, Result>();
    static int busy;
    static DateTime lastRun = DateTime.MinValue;
    public static bool Checking
    {
        get { return busy != 0; }
    }

    public static bool Ticked(string p)
    {
        return p == "Twitch" ? Settings.StreamTwitch
            : p == "Kick" ? Settings.StreamKick
            : p == "Rumble" ? Settings.StreamRumble
            : Settings.StreamYouTube;
    }

    public static bool Connected(string p)
    {
        return p == "Twitch" ? TwitchStream.Connected
            : p == "Kick" ? KickStream.Connected
            : p == "Rumble" ? RumbleStream.Connected
            : YouTubeStream.Connected;
    }

    // ---------- platforms that signed Netbeast out (kept until they're connected again, or disconnected on purpose) ----------
    public static void MarkLost(string p)
    {
        StreamAccounts.Set("lost." + p, "1");
        Keep(p, State.Lost, "signed Netbeast out");
    }

    public static void Forget(string p)
    {
        if (StreamAccounts.Get("lost." + p) != "")
            StreamAccounts.Set("lost." + p, null);
        lock (last)
            last.Remove(p);
    }

    public static bool IsLost(string p)
    {
        return StreamAccounts.Get("lost." + p) != "" && !Connected(p);
    }

    public static List<string> NeedReconnecting()
    {
        return Platforms.Where(p => Ticked(p) && IsLost(p)).ToList();
    }

    public static Result Last(string p)
    {
        lock (last)
        {
            Result r;
            return last.TryGetValue(p, out r) ? r : null;
        }
    }

    static void Keep(string p, State s, string note)
    {
        lock (last)
            last[p] = new Result { State = s, Note = note };
    }

    // True when a sign-in was turned down, rather than the platform or the internet having trouble
    public static bool Refused(WebException x)
    {
        var r = x.Response as HttpWebResponse;
        return r != null && ((int)r.StatusCode == 400 || (int)r.StatusCode == 401);
    }

    public static bool Unauthorized(WebException x)
    {
        var r = x.Response as HttpWebResponse;
        return r != null && (int)r.StatusCode == 401;
    }

    // ---------- checking ----------
    public static Result Check(string p)
    {
        if (!Connected(p))
        {
            if (IsLost(p))
                Keep(p, State.Lost, "signed Netbeast out");
            else
                Keep(p, State.Off, "");
            return Last(p);
        }
        try
        {
            if (p == "Twitch")
                TwitchStream.Check();
            else if (p == "Kick")
                KickStream.Check();
            else if (p == "Rumble")
                RumbleStream.Check();
            else
                YouTubeStream.Check();
            Keep(p, State.Ok, "");
        }
        catch (Exception x)
        {
            if (!Connected(p))
                Keep(p, State.Lost, "signed Netbeast out");
            else
            {
                var w = x as WebException;
                var r = w == null ? null : w.Response as HttpWebResponse;
                Keep(
                    p,
                    State.Unknown,
                    w != null && r == null ? "couldn't be reached"
                        : r != null ? "had a problem (error " + (int)r.StatusCode + ")"
                        : x.Message
                );
            }
        }
        return Last(p);
    }

    // Checks in the background, one platform beside the other. Does nothing while a check is already running
    public static bool Run(IEnumerable<string> only = null)
    {
        if (Interlocked.Exchange(ref busy, 1) != 0)
            return false;
        lastRun = DateTime.UtcNow;
        var list = (only ?? Platforms).ToList();
        new Thread(() =>
        {
            try
            {
                var all = list.Select(p =>
                    {
                        var t = new Thread(() => Program.Try(() => Check(p))) { IsBackground = true };
                        t.Start();
                        return t;
                    })
                    .ToList();
                foreach (var t in all)
                    t.Join(60000);
            }
            finally
            {
                Interlocked.Exchange(ref busy, 0);
            }
            var c = Changed;
            if (c != null)
                Program.Try(c);
        })
        {
            IsBackground = true,
            Name = "Stream check",
        }.Start();
        return true;
    }

    // Called now and then: checks every 30 minutes, sooner when something couldn't be reached last time
    public static void RunIfDue()
    {
        if (!Settings.StreamerMode)
        {
            lastRun = DateTime.MinValue;
            return;
        } // turned on again later: check right away
        bool unsure;
        lock (last)
            unsure = last.Any(r => r.Value.State == State.Unknown && Ticked(r.Key));
        if ((DateTime.UtcNow - lastRun).TotalMinutes >= (unsure ? 5 : 30))
            Run();
    }

    public static string Names(List<string> p)
    {
        return p.Count < 2 ? string.Join("", p.ToArray()) : string.Join(", ", p.Take(p.Count - 1).ToArray()) + " and " + p[p.Count - 1];
    }
}

// "Kick needs reconnecting": sits over Netbeast's own window until it's answered. Never takes the keyboard.
class ReconnectPrompt : Form
{
    public ReconnectPrompt(List<string> platforms, Action reconnect)
    {
        Text = "Reconnect";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        BackColor = Theme.Panel;
        ForeColor = Color.White;
        Size = new Size(430, 164);
        var names = StreamHealth.Names(platforms);
        bool one = platforms.Count == 1;
        Controls.Add(
            new Label
            {
                Text = "\u26A0  " + names + (one ? " needs reconnecting" : " need reconnecting"),
                UseMnemonic = false,
                AutoEllipsis = true,
                Location = new Point(16, 16),
                Size = new Size(398, 26),
                Font = Theme.Font(12, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text =
                    (one ? "It" : "They")
                    + " signed Netbeast out, so your stream category won\u2019t change there until you connect again.",
                UseMnemonic = false,
                Location = new Point(16, 50),
                Size = new Size(398, 42),
                ForeColor = Theme.Dim,
                Font = Theme.Font(9.5f),
            }
        );
        var yes = Theme.FlatButton(one ? "Reconnect " + names : "Reconnect", 193, 36);
        yes.Location = new Point(16, 110);
        yes.BackColor = Theme.Accent;
        var no = Theme.FlatButton("Later", 193, 36);
        no.Location = new Point(221, 110);
        no.BackColor = Theme.PanelHi;
        foreach (var b in new[] { yes, no })
        {
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.TabStop = false;
            Controls.Add(b);
        }
        yes.Click += delegate
        {
            Close();
            reconnect();
        };
        no.Click += delegate
        {
            Close();
        };
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Theme.Gold))
            e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}
