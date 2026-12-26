// Netbeast - the clip button: one key, anywhere, that keeps the moment that just happened. A clip on Twitch when you're live there, OBS's replay when its
// replay buffer runs, a chapter in a recording - and always a line in your list of moments, so nothing is lost when none of those are on.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;

static class Clips
{
    public static string List
    {
        get { return Path.Combine(Program.DataDir, "moments.txt"); }
    }
    public static event Action KeyChanged;

    public static void Tell()
    {
        var h = KeyChanged;
        if (h != null)
            h();
    }

    public static bool KeyTaken; // another app has it
    static int busy;
    static DateTime last;

    // show: title, details
    public static void Take(Action<string, string> show)
    {
        if ((DateTime.UtcNow - last).TotalSeconds < 3 || Interlocked.Exchange(ref busy, 1) == 1)
            return;
        last = DateTime.UtcNow;
        var g = PlayTracker.Shown;
        var at = DateTime.Now;
        var into = g != null && PlayTracker.Started > DateTime.MinValue ? at - PlayTracker.Started : TimeSpan.Zero;
        var name = g != null ? g.Name : "";
        new Thread(() =>
        {
            try
            {
                var did = new List<string>();
                var notes = new List<string>();
                string link = "";
                bool clip = false;
                Exception obsSaid = null;
                var obs = new Thread(() =>
                {
                    if (Obs.On)
                        try
                        {
                            using (var o = new Obs())
                            {
                                if (o.Active("GetReplayBufferStatus"))
                                {
                                    o.Ask("SaveReplayBuffer");
                                    lock (did)
                                    {
                                        did.Add("Saved by OBS");
                                        clip = true;
                                    }
                                }
                                else if (o.Active("GetStreamStatus") || o.Active("GetRecordStatus"))
                                    try
                                    {
                                        o.Ask("StartReplayBuffer");
                                        lock (did)
                                            notes.Add("OBS\u2019s replay buffer was off. It\u2019s on now, for the next one.");
                                    }
                                    catch (Obs.Refused)
                                    {
                                        lock (did)
                                            notes.Add("Turn on the replay buffer in OBS (Settings \u2192 Output) to save clips there.");
                                    }
                                if (o.Active("GetRecordStatus"))
                                    try
                                    {
                                        o.Ask(
                                            "CreateRecordChapter",
                                            "{\"chapterName\":\""
                                                + StreamJson.Escape(at.ToString("HH.mm.ss") + (name != "" ? " " + name : ""))
                                                + "\"}"
                                        );
                                        lock (did)
                                            did.Add("Chapter in your recording");
                                    }
                                    catch (Obs.Refused) { } // (only Hybrid MP4 has chapters)
                            }
                        }
                        catch (Exception x)
                        {
                            obsSaid = x;
                        }
                })
                {
                    IsBackground = true,
                };
                obs.Start();
                if (TwitchStream.Connected)
                    try
                    {
                        if (TwitchStream.Live())
                        {
                            try
                            {
                                link = TwitchStream.Clip();
                                lock (did)
                                {
                                    did.Add("Clip on Twitch");
                                    clip = true;
                                }
                            }
                            catch (WebException x)
                            {
                                var r = x.Response as HttpWebResponse;
                                bool ask =
                                    r != null && (r.StatusCode == HttpStatusCode.Unauthorized || r.StatusCode == HttpStatusCode.Forbidden);
                                TwitchStream.Marker(name);
                                lock (did)
                                {
                                    did.Add("Marker on Twitch");
                                    if (ask)
                                        notes.Add("Disconnect and connect Twitch once in Settings \u2192 Streaming to make real clips.");
                                }
                            }
                        }
                    }
                    catch (Exception x)
                    {
                        Log("Twitch: " + x.Message);
                    }
                obs.Join(7000);
                if (obsSaid != null)
                    Log("OBS: " + obsSaid.Message);
                string[] all;
                string say;
                lock (did)
                {
                    all = did.ToArray();
                    say = string.Join(" ", notes.ToArray());
                }
                Program.Try(() =>
                {
                    Directory.CreateDirectory(Program.DataDir);
                    File.AppendAllText(
                        List,
                        at.ToString("yyyy-MM-dd HH:mm:ss")
                            + (
                                name != ""
                                    ? "   "
                                        + name
                                        + (into.TotalSeconds > 0 ? " (" + (int)into.TotalHours + into.ToString("':'mm':'ss") + " in)" : "")
                                    : ""
                            )
                            + "   "
                            + (all.Length > 0 ? string.Join(", ", all) : "Noted")
                            + (link != "" ? "   " + link : "")
                            + "\r\n"
                    );
                });
                show(
                    clip ? "Clip saved" : "Moment marked",
                    all.Length > 0 ? string.Join(" \u00B7 ", all) + (say != "" ? "\n" + say : "")
                        : say != "" ? say
                        : "Written down in your moments. You\u2019re not live, so there\u2019s no clip."
                );
            }
            catch (Exception x)
            {
                Log(x.Message);
            }
            finally
            {
                Interlocked.Exchange(ref busy, 0);
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    static void Log(string s)
    {
        Program.Log("obs.log", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s);
    }
}

// A few seconds in the corner, over the game. Clicks go through it and the game keeps the keyboard
class ClipNote : Form
{
    static readonly System.Collections.Generic.List<ClipNote> shown = new System.Collections.Generic.List<ClipNote>(); // one for each screen it's on
    readonly System.Windows.Forms.Timer end = new System.Windows.Forms.Timer { Interval = 3500 };

    ClipNote(string title, string text)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(18, 18, 24);
        ForeColor = Color.White;
        var t = new Label
        {
            Text = title,
            AutoSize = true,
            Location = new Point(18, 12),
            Font = Theme.Font(12, FontStyle.Bold),
            ForeColor = Color.FromArgb(120, 220, 140),
        };
        var f = Theme.Font(9.5f);
        int tall = TextRenderer.MeasureText(text, f, new Size(290, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 6;
        var d = new Label
        {
            Text = text,
            AutoSize = false,
            Bounds = new Rectangle(18, 38, 306, tall),
            Font = f,
            ForeColor = Color.Gainsboro,
            UseMnemonic = false,
        };
        Controls.Add(t);
        Controls.Add(d);
        ClientSize = new Size(336, 38 + tall + 12);
        using (var p = Theme.Round(new RectangleF(0, 0, Width, Height), 10))
            Region = new Region(p);
        end.Tick += delegate
        {
            Close();
        };
        FormClosed += delegate
        {
            end.Dispose();
            shown.Remove(this);
        };
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var c = base.CreateParams;
            c.ExStyle |= 0x20 | 0x80 | 0x08000000 | 0x8;
            return c;
        }
    }

    // On the screen you're working on, or on each of the ones that are asked for
    public static void Pop(string title, string text, params Screen[] on)
    {
        foreach (var old in shown.ToArray())
            old.Close();
        var areas = on.Select(s => s.WorkingArea).ToList();
        if (areas.Count == 0)
        {
            var a = Screen.PrimaryScreen.WorkingArea;
            Program.Try(() =>
            {
                if (!Program.Linux)
                    a = Screen.FromHandle(Native.Foreground()).WorkingArea;
            });
            areas.Add(a);
        }
        foreach (var a in areas)
        {
            var note = new ClipNote(title, text);
            shown.Add(note);
            note.Location = new Point(a.Right - note.Width - 20, a.Bottom - note.Height - 20);
            note.Show();
            note.end.Start();
        }
    }
}
