// Netbeast - per-game custom launch options: extra arguments, an alternate program to run, and a working folder.
// Stored by game key in launchopts.txt (one game per line, tab-separated, newlines not allowed in fields).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

class LaunchOpt
{
    public string Exe = "",
        Args = "",
        Dir = "";
    public bool Any
    {
        get { return (Exe ?? "").Trim() != "" || (Args ?? "").Trim() != ""; }
    }
}

static class LaunchOpts
{
    static readonly string File = Path.Combine(Program.DataDir, "launchopts.txt");
    static Dictionary<string, LaunchOpt> map;

    static void Load()
    {
        if (map != null)
            return;
        map = new Dictionary<string, LaunchOpt>();
        try
        {
            if (!System.IO.File.Exists(File))
                return;
            foreach (var line in System.IO.File.ReadAllLines(File))
            {
                var p = line.Split('\t');
                if (p.Length < 4 || p[0] == "")
                    continue;
                map[p[0]] = new LaunchOpt
                {
                    Exe = Un(p[1]),
                    Args = Un(p[2]),
                    Dir = Un(p[3]),
                };
            }
        }
        catch { }
    }

    static string Es(string s)
    {
        return (s ?? "").Replace("\\", "\\\\").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
    }

    static string Un(string s)
    {
        return (s ?? "").Replace("\\\\", "\\");
    }

    public static LaunchOpt Get(Game g)
    {
        Load();
        LaunchOpt o;
        return g != null && map.TryGetValue(g.Key, out o) ? o : null;
    }

    public static bool Has(Game g)
    {
        var o = Get(g);
        return o != null && o.Any;
    }

    public static void Set(Game g, LaunchOpt o)
    {
        Load();
        if (o == null || !o.Any)
            map.Remove(g.Key);
        else
            map[g.Key] = o;
        try
        {
            Directory.CreateDirectory(Program.DataDir);
            var lines = new List<string>();
            foreach (var kv in map)
                lines.Add(kv.Key + "\t" + Es(kv.Value.Exe) + "\t" + Es(kv.Value.Args) + "\t" + Es(kv.Value.Dir));
            System.IO.File.WriteAllLines(File, lines.ToArray());
        }
        catch { }
    }
}

class LaunchOptsWindow : Form
{
    LaunchOptsWindow(Game g)
    {
        Text = "Launch options \u2014 " + g.Name;
        ClientSize = new Size(540, 378);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        ShowInTaskbar = false;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        var o = LaunchOpts.Get(g) ?? new LaunchOpt();

        var intro = new Label
        {
            Text =
                "Run the game your own way \u2014 add command-line arguments, or point to a different\nprogram (a mod loader, config tool or alternate .exe) to launch instead.",
            Location = new Point(18, 16),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(9),
        };
        Controls.Add(intro);

        var argLbl = new Label
        {
            Text = "Arguments",
            Location = new Point(18, 66),
            AutoSize = true,
            Font = Theme.Font(9, FontStyle.Bold),
        };
        var argBox = new TextBox
        {
            Location = new Point(20, 88),
            Width = 500,
            BackColor = Theme.Panel,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Text = o.Args,
        };
        var argHint = new Label
        {
            Text = "e.g.  -windowed -novid   (added when the game launches)",
            Location = new Point(20, 114),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(8),
        };

        var exeLbl = new Label
        {
            Text = "Alternate program (optional)",
            Location = new Point(18, 142),
            AutoSize = true,
            Font = Theme.Font(9, FontStyle.Bold),
        };
        var exeBox = new TextBox
        {
            Location = new Point(20, 164),
            Width = 410,
            BackColor = Theme.Panel,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Text = o.Exe,
        };
        var browse = Theme.FlatButton("Browse\u2026", 80, 26);
        browse.Location = new Point(440, 163);
        browse.BackColor = Theme.PanelHi;
        browse.TextAlign = ContentAlignment.MiddleCenter;
        browse.Padding = Padding.Empty;
        browse.Click += delegate
        {
            using (var d = new OpenFileDialog { Filter = "Programs (*.exe;*.bat;*.cmd)|*.exe;*.bat;*.cmd|All files (*.*)|*.*" })
            {
                if (!string.IsNullOrEmpty(exeBox.Text))
                    Program.Try(() => d.InitialDirectory = Path.GetDirectoryName(exeBox.Text));
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    exeBox.Text = d.FileName;
                    if (string.IsNullOrEmpty(dirBox.Text))
                        dirBox.Text = Path.GetDirectoryName(d.FileName);
                }
            }
        };
        var exeHint = new Label
        {
            Text = "Leave blank to launch the game normally.",
            Location = new Point(20, 190),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(8),
        };

        var dirLbl = new Label
        {
            Text = "Start in (optional)",
            Location = new Point(18, 212),
            AutoSize = true,
            Font = Theme.Font(9, FontStyle.Bold),
        };
        dirBox = new TextBox
        {
            Location = new Point(20, 234),
            Width = 500,
            BackColor = Theme.Panel,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Text = o.Dir,
        };

        // Per-game display profile: switch resolution/refresh on launch, restore on exit (Windows only).
        var dpLbl = new Label
        {
            Text = "Display profile (optional)",
            Location = new Point(18, 272),
            AutoSize = true,
            Font = Theme.Font(9, FontStyle.Bold),
        };
        var dpBox = new ComboBox
        {
            Location = new Point(20, 294),
            Width = 500,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.Panel,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.Font(10),
        };
        var dpModes = Display.Modes();
        dpBox.Items.Add("Don\u2019t change my display");
        foreach (var m in dpModes)
            dpBox.Items.Add(m.Label);
        var curProfile = Settings.DisplayProfile(g);
        int sel = 0;
        for (int mi = 0; mi < dpModes.Count; mi++)
            if (dpModes[mi].ToString() == curProfile)
                sel = mi + 1;
        dpBox.SelectedIndex = Math.Min(sel, dpBox.Items.Count - 1);
        var dpHint = new Label
        {
            Text =
                Program.Linux && dpModes.Count == 0
                    ? "Needs the xrandr tool on an X11 desktop. A Wayland desktop doesn\u2019t let apps switch the display."
                    : (
                        dpModes.Count == 0
                            ? "No extra display modes detected."
                            : "Switches your monitor when the game starts, then restores it. Turn on \u201CDisplay profiles\u201D in Settings \u2192 Plugins."
                    ),
            Location = new Point(20, 322),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(8),
        };

        var save = Theme.FlatButton("Save", 100, 32);
        save.Location = new Point(420, 340);
        save.BackColor = Theme.Accent;
        save.TextAlign = ContentAlignment.MiddleCenter;
        save.Padding = Padding.Empty;
        save.Click += delegate
        {
            LaunchOpts.Set(
                g,
                new LaunchOpt
                {
                    Exe = exeBox.Text.Trim(),
                    Args = argBox.Text.Trim(),
                    Dir = dirBox.Text.Trim(),
                }
            );
            int di = dpBox.SelectedIndex;
            Settings.SetDisplayProfile(g, (di >= 1 && di - 1 < dpModes.Count) ? dpModes[di - 1].ToString() : "");
            DialogResult = DialogResult.OK;
            Close();
        };
        var cancel = Theme.FlatButton("Cancel", 90, 32);
        cancel.Location = new Point(320, 340);
        cancel.BackColor = Theme.PanelHi;
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.Click += delegate
        {
            Close();
        };

        Controls.AddRange(
            new Control[] { argLbl, argBox, argHint, exeLbl, exeBox, browse, exeHint, dirLbl, dirBox, dpLbl, dpBox, dpHint, save, cancel }
        );
        AcceptButton = save;
        CancelButton = cancel;
    }

    TextBox dirBox;

    public static bool Open(IWin32Window owner, Game g)
    {
        using (var w = new LaunchOptsWindow(g))
            return w.ShowDialog(owner) == DialogResult.OK;
    }
}
