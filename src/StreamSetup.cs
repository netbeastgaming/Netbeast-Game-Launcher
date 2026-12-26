// Netbeast - how your stream looks for one game: its own title, tags and OBS scene. Everything left empty follows Settings > Streaming.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

class StreamSetup
{
    public string Title = "",
        Tags = "",
        Scene = "";
    public bool Any
    {
        get { return Title != "" || Tags != "" || Scene != ""; }
    }
}

static class StreamSetups
{
    static string File
    {
        get { return Path.Combine(Program.DataDir, "stream-setups.txt"); }
    }
    static Dictionary<string, StreamSetup> map;
    static readonly object gate = new object();

    static void Load()
    {
        if (map != null)
            return;
        map = new Dictionary<string, StreamSetup>();
        try
        {
            if (System.IO.File.Exists(File))
                foreach (var l in System.IO.File.ReadAllLines(File))
                {
                    var p = l.Split('\t');
                    if (p.Length >= 4)
                        map[p[0]] = new StreamSetup
                        {
                            Title = p[1],
                            Tags = p[2],
                            Scene = p[3],
                        };
                }
        }
        catch { }
    }

    static string One(string s)
    {
        return Regex.Replace(s ?? "", "[\\t\\r\\n]+", " ").Trim();
    }

    public static StreamSetup Get(string key)
    {
        lock (gate)
        {
            Load();
            StreamSetup o;
            return key != null && map.TryGetValue(key, out o) ? o : new StreamSetup();
        }
    }

    public static StreamSetup Get(Game g)
    {
        return Get(g == null ? null : g.Key);
    }

    public static void Set(string key, StreamSetup s)
    {
        lock (gate)
        {
            Load();
            if (s == null || !s.Any)
            {
                if (!map.Remove(key))
                    return;
            }
            else
                map[key] = new StreamSetup
                {
                    Title = One(s.Title),
                    Tags = One(s.Tags),
                    Scene = One(s.Scene),
                };
            Program.Try(() =>
            {
                Directory.CreateDirectory(Program.DataDir);
                System.IO.File.WriteAllLines(
                    File,
                    map.Select(x => string.Join("\t", new[] { x.Key, x.Value.Title, x.Value.Tags, x.Value.Scene })).ToArray()
                );
            });
        }
    }

    // Twitch's rules: at most 10, at most 25 characters each, only letters and numbers
    public static List<string> Tidy(string tags)
    {
        return (tags ?? "")
            .Split(',', ';', '#')
            .Select(t => Regex.Replace(t, "[^\\p{L}\\p{N}]", ""))
            .Where(t => t != "")
            .Select(t => t.Length > 25 ? t.Substring(0, 25) : t)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToList();
    }

    // Your own title and tags are kept while a game with its own is on, and put back afterwards. Kept in the file too, so a restart in between doesn't lose them
    const string Mine = "*yours",
        Set1 = "*set";
    public static StreamSetup Yours
    {
        get
        {
            var y = Get(Mine);
            return y.Any ? y : null;
        }
    }
    public static StreamSetup Last
    {
        get { return Get(Set1); }
        set { Set(Set1, value); }
    } // what Netbeast put there

    public static void KeepYours(StreamSetup now)
    {
        Set(
            Mine,
            new StreamSetup
            {
                Title = now.Title,
                Tags = now.Tags,
                Scene = "-",
            }
        );
    }

    public static void ForgetYours()
    {
        Set(Mine, null);
        Set(Set1, null);
    }
}

class StreamSetupWindow : Form
{
    StreamSetupWindow(Game g)
    {
        var o = StreamSetups.Get(g);
        Text = "Stream setup \u2014 " + g.Name;
        ClientSize = new Size(500, 390);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        Controls.Add(
            new Label
            {
                Text =
                    "For your stream while you play "
                    + g.Name
                    + ". Leave a box empty to use what\u2019s in Settings \u2192 Streaming. The category always follows the game.",
                UseMnemonic = false,
                AutoEllipsis = true,
                Location = new Point(18, 14),
                Size = new Size(464, 40),
                ForeColor = Theme.Dim,
                Font = Theme.Font(9),
            }
        );
        int y = 64;
        Func<string, string, Label> head = (text, note) =>
        {
            Controls.Add(
                new Label
                {
                    Text = text,
                    Location = new Point(18, y),
                    AutoSize = true,
                    Font = Theme.Font(9, FontStyle.Bold),
                }
            );
            var n = new Label
            {
                Text = note,
                Location = new Point(18, y + 48),
                Size = new Size(464, 18),
                ForeColor = Theme.Dim,
                Font = Theme.Font(8),
                AutoEllipsis = true,
                UseMnemonic = false,
            };
            Controls.Add(n);
            return n;
        };
        head("Title", "{game} becomes the game\u2019s name. Used on every platform you\u2019ve connected.");
        var title = new TextBox
        {
            Location = new Point(20, y + 22),
            Width = 460,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            MaxLength = 140,
            Text = o.Title,
        };
        Controls.Add(title);
        y += 82;
        head("Tags", "Up to 10, with commas between them. For Twitch; your own come back afterwards.");
        var tags = new TextBox
        {
            Location = new Point(20, y + 22),
            Width = 460,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            MaxLength = 280,
            Text = o.Tags,
        };
        Controls.Add(tags);
        y += 82;
        var said = head("OBS scene", "");
        var scene = new ComboBox
        {
            Location = new Point(20, y + 22),
            Width = 460,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
        };
        Controls.Add(scene);
        const string none = "Don\u2019t change the scene";
        scene.Items.Add(none);
        if (o.Scene != "")
            scene.Items.Add(o.Scene);
        scene.SelectedIndex = o.Scene != "" ? 1 : 0;
        scene.Enabled = Obs.On;
        said.Text = Obs.On ? "Looking up your scenes\u2026" : "Connect OBS in Settings \u2192 Streaming to pick a scene.";
        if (Obs.On)
            Shown += delegate
            {
                ThreadPool.QueueUserWorkItem(
                    delegate
                    {
                        List<string> l = null;
                        string why = "";
                        try
                        {
                            using (var b = new Obs())
                                l = b.Scenes();
                        }
                        catch (Exception x)
                        {
                            why = x.Message;
                        }
                        Program.Try(
                            () =>
                                BeginInvoke(
                                    (Action)(
                                        () =>
                                        {
                                            if (l != null)
                                                foreach (var n in l)
                                                    if (!scene.Items.Contains(n))
                                                        scene.Items.Add(n);
                                            said.Text = l != null ? "OBS goes back to the scene it was on when the game closes." : why;
                                        }
                                    )
                                )
                        );
                    }
                );
            };
        var save = Theme.FlatButton("Save", 100, 34);
        save.TextAlign = ContentAlignment.MiddleCenter;
        save.Padding = Padding.Empty;
        save.BackColor = Theme.Accent;
        save.Location = new Point(272, 340);
        save.Click += delegate
        {
            StreamSetups.Set(
                g.Key,
                new StreamSetup
                {
                    Title = title.Text.Trim(),
                    Tags = string.Join(", ", StreamSetups.Tidy(tags.Text).ToArray()),
                    Scene = scene.SelectedIndex > 0 ? (string)scene.SelectedItem : "",
                }
            );
            if (PlayTracker.Shown != null && PlayTracker.Shown.Key == g.Key)
                StreamerMode.GameStarted(g);
            DialogResult = DialogResult.OK;
        };
        var cancel = Theme.FlatButton("Cancel", 100, 34);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(380, 340);
        cancel.DialogResult = DialogResult.Cancel;
        var clear = Theme.FlatButton("Clear", 100, 34);
        clear.TextAlign = ContentAlignment.MiddleCenter;
        clear.Padding = Padding.Empty;
        clear.BackColor = Theme.PanelHi;
        clear.Location = new Point(20, 340);
        clear.Visible = o.Any;
        clear.Click += delegate
        {
            title.Text = tags.Text = "";
            scene.SelectedIndex = 0;
        };
        Controls.AddRange(new Control[] { save, cancel, clear });
        CancelButton = cancel;
        AcceptButton = save;
    }

    public static bool Open(IWin32Window owner, Game g)
    {
        using (var f = new StreamSetupWindow(g))
            return f.ShowDialog(owner) == DialogResult.OK;
    }
}
