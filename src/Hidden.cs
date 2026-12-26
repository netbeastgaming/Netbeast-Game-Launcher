// Netbeast - manage hidden games and hidden stores (bring them back into the library).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

class HiddenWindow : Form
{
    readonly List<Game> all;
    readonly Action changed;
    FlowLayoutPanel flow;

    HiddenWindow(List<Game> games, Action onChange)
    {
        all = games;
        changed = onChange;
        Text = "Hidden games";
        ClientSize = new Size(520, 520);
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

        var title = new Label
        {
            Text = "Hidden games & stores",
            Location = new Point(20, 16),
            AutoSize = true,
            Font = Theme.Font(15, FontStyle.Bold),
            UseMnemonic = false,
        };
        var sub = new Label
        {
            Text = "Anything here is kept out of your library. Bring it back with Unhide.",
            Location = new Point(22, 46),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(9),
        };
        flow = new FlowLayoutPanel
        {
            Location = new Point(20, 78),
            Size = new Size(480, 392),
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Theme.Panel,
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(6),
        };
        var close = Theme.FlatButton("Close", 100, 32);
        close.Location = new Point(400, 478);
        close.BackColor = Theme.Accent;
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.Click += delegate
        {
            Close();
        };
        Controls.AddRange(new Control[] { title, sub, flow, close });
        CancelButton = close;
        Build();
    }

    void Header(string text)
    {
        flow.Controls.Add(
            new Label
            {
                Text = text,
                AutoSize = false,
                Size = new Size(452, 24),
                ForeColor = Theme.Dim,
                Font = Theme.Font(9, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(2, 8, 2, 2),
            }
        );
    }

    void Row(string label, Action unhide)
    {
        var row = new Panel
        {
            Size = new Size(452, 34),
            Margin = new Padding(2, 1, 2, 1),
            BackColor = Theme.Bg,
        };
        var name = new Label
        {
            Text = label,
            Location = new Point(10, 0),
            Size = new Size(330, 34),
            ForeColor = Color.White,
            Font = Theme.Font(10),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
        };
        var btn = Theme.FlatButton("Unhide", 92, 26);
        btn.Location = new Point(350, 4);
        btn.BackColor = Theme.PanelHi;
        btn.TextAlign = ContentAlignment.MiddleCenter;
        btn.Padding = Padding.Empty;
        btn.Click += delegate
        {
            unhide();
            Settings.Save();
            if (changed != null)
                changed();
            Build();
        };
        row.Controls.Add(name);
        row.Controls.Add(btn);
        flow.Controls.Add(row);
    }

    void Build()
    {
        flow.SuspendLayout();
        while (flow.Controls.Count > 0)
        {
            var c = flow.Controls[0];
            flow.Controls.RemoveAt(0);
            c.Dispose();
        }

        var stores = Settings.Hidden.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
        if (stores.Count > 0)
        {
            Header("Hidden stores");
            foreach (var s in stores)
            {
                var st = s;
                Row(
                    st + "  (whole store)",
                    delegate
                    {
                        Settings.Hidden.Remove(st);
                    }
                );
            }
        }

        var keys = Settings.HiddenGames.ToList();
        var byKey = all.GroupBy(g => g.Key).ToDictionary(gr => gr.Key, gr => gr.First(), StringComparer.OrdinalIgnoreCase);
        if (keys.Count > 0)
        {
            Header("Hidden games");
            foreach (var k in keys.OrderBy(k => byKey.ContainsKey(k) ? byKey[k].Name : k, StringComparer.OrdinalIgnoreCase))
            {
                var key = k;
                string label = byKey.ContainsKey(k) ? byKey[k].Name + "   \u2022   " + byKey[k].Store : k;
                Row(
                    label,
                    delegate
                    {
                        Settings.HiddenGames.Remove(key);
                    }
                );
            }
        }

        if (stores.Count == 0 && keys.Count == 0)
            flow.Controls.Add(
                new Label
                {
                    Text = "Nothing is hidden. Right-click a game \u2192 Hide game, or hide a whole store in Settings.",
                    AutoSize = false,
                    Size = new Size(452, 60),
                    ForeColor = Theme.Dim,
                    Font = Theme.Font(9),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Margin = new Padding(4, 10, 2, 2),
                }
            );

        flow.ResumeLayout();
    }

    public static void Open(IWin32Window owner, List<Game> games, Action onChange)
    {
        using (var w = new HiddenWindow(games, onChange))
            w.ShowDialog(owner);
    }
}
