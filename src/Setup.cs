// Netbeast - first-run setup checklist. Shown once, the first time the app runs. Every step is optional and there's a Skip button.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

class SetupStep
{
    public string Icon,
        Title,
        Desc,
        Button;
    public Action Do;
}

class SetupWindow : Form
{
    readonly Func<List<SetupStep>> steps;
    readonly Label title,
        sub;
    readonly List<Control> page = new List<Control>();

    SetupWindow(Func<List<SetupStep>> next)
    {
        steps = next;
        Text = "Welcome to Netbeast";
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
        title = new Label
        {
            Location = new Point(24, 20),
            AutoSize = true,
            Font = Theme.Font(16, FontStyle.Bold),
            UseMnemonic = false,
        };
        sub = new Label
        {
            Location = new Point(26, 52),
            Size = new Size(510, 34),
            ForeColor = Theme.Dim,
            Font = Theme.Font(9),
        };
        Controls.Add(title);
        Controls.Add(sub);
        Pick();
        FormClosed += delegate
        {
            Program.Try(Settings.Save);
        }; // persist so this only appears once
    }

    void Put(Control c)
    {
        page.Add(c);
        Controls.Add(c);
    }

    Button Foot(string text, bool main, int y, Action act)
    {
        var b = Theme.FlatButton(text, 150, 36);
        b.TextAlign = ContentAlignment.MiddleCenter;
        b.Padding = Padding.Empty;
        b.BackColor = main ? Theme.Accent : Theme.PanelHi;
        b.Location = new Point(main ? 560 - 24 - 150 : 24, y);
        b.Click += delegate
        {
            act();
        };
        Put(b);
        return b;
    }

    // First: what do you use? The rest stays out of sight
    void Pick()
    {
        title.Text = "What do you use?";
        sub.Text = "Pick what you want to see. The rest stays out of the way, and you can bring it back any time in Settings, Plugins.";
        var tiles = new List<PartTile>();
        int i = 0;
        foreach (var p in Parts.All)
        {
            var t = new PartTile(p) { Location = new Point(24 + i % 2 * 262, 96 + i / 2 * 72) };
            tiles.Add(t);
            Put(t);
            i++;
        }
        int y = 96 + (i + 1) / 2 * 72 + 8;
        Action<bool> go = every =>
        {
            foreach (var t in tiles)
                Parts.Set(t.Part.Id, every || t.On);
            Settings.Save();
            foreach (var c in page)
            {
                Controls.Remove(c);
                c.Dispose();
            }
            page.Clear();
            Steps();
        };
        CancelButton = null;
        Foot("Show everything", false, y, () => go(true));
        AcceptButton = Foot("Next", true, y, () => go(false));
        ClientSize = new Size(560, y + 60);
    }

    void Steps()
    {
        title.Text = "A few quick things";
        sub.Text = "All optional. You can skip any or all of them.";
        int y = 92;
        foreach (var step in steps())
        {
            var s = step;
            var row = new Card
            {
                Location = new Point(24, y),
                Size = new Size(512, 68),
                BackColor = Theme.Panel,
            };
            var done = new Label
            {
                Text = "",
                Location = new Point(12, 10),
                Size = new Size(26, 48),
                Font = Theme.Font(16, FontStyle.Bold),
                ForeColor = Color.FromArgb(70, 210, 130),
                TextAlign = ContentAlignment.MiddleCenter,
            };
            var name = new Label
            {
                Text = s.Icon + "  " + s.Title,
                Location = new Point(44, 10),
                AutoSize = true,
                Font = Theme.Font(11, FontStyle.Bold),
                UseMnemonic = false,
            };
            var desc = new Label
            {
                Text = s.Desc,
                Location = new Point(46, 34),
                AutoSize = false,
                Size = new Size(308, 20),
                AutoEllipsis = true,
                ForeColor = Theme.Dim,
                Font = Theme.Font(8.5f),
            };
            var act = Theme.FlatButton(s.Button, 130, 34);
            act.TextAlign = ContentAlignment.MiddleCenter;
            act.Padding = Padding.Empty;
            act.BackColor = Theme.Accent;
            act.Location = new Point(512 - 12 - 130, 17);
            act.Click += delegate
            {
                Program.Try(s.Do);
                done.Text = "\u2713";
            };
            row.Controls.AddRange(new Control[] { done, name, desc, act });
            Put(row);
            y += 78;
        }
        CancelButton = Foot("Skip setup", false, y + 8, Close);
        AcceptButton = Foot("Done", true, y + 8, Close);
        ClientSize = new Size(560, y + 60);
        Program.Try(CenterToParent);
    }

    public static void Open(IWin32Window owner, Func<List<SetupStep>> steps)
    {
        using (var w = new SetupWindow(steps))
            w.ShowDialog(owner);
    }
}
