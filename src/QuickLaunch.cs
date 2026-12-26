// Netbeast - global quick-launch: a system-wide hotkey (Ctrl+Alt+Space) pops a small search box from
// anywhere in Windows; type a few letters and press Enter to launch any game across all your stores.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

class QuickLaunch : Form
{
    static QuickLaunch instance;
    readonly List<Game> all;
    readonly Action<Game> launch;
    TextBox search;
    RowList box;
    List<Game> shown = new List<Game>();

    public static void Toggle(List<Game> games, Action<Game> onLaunch)
    {
        if (Program.Linux)
            return;
        if (instance != null && !instance.IsDisposed)
        {
            Program.Try(instance.Close);
            return;
        }
        instance = new QuickLaunch(games ?? new List<Game>(), onLaunch);
        instance.Show();
        instance.Activate();
        instance.search.Focus();
    }

    QuickLaunch(List<Game> games, Action<Game> onLaunch)
    {
        all = games;
        launch = onLaunch;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Theme.Panel;
        Size = new Size(620, 438);
        var scr = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(scr.Left + (scr.Width - Width) / 2, scr.Top + (scr.Height - Height) / 3);
        Padding = new Padding(1);

        var head = new Panel
        {
            Dock = DockStyle.Top,
            Height = 54,
            BackColor = Theme.PanelHi,
            Padding = new Padding(16, 13, 14, 9),
        };
        search = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            Font = Theme.Font(15),
        };
        Theme.Placeholder(search, "Launch a game\u2026");
        head.Controls.Add(search);

        box = new RowList { Dock = DockStyle.Fill };
        box.Activate += delegate
        {
            LaunchSelected();
        };

        Controls.Add(box);
        Controls.Add(head);

        search.TextChanged += delegate
        {
            Refilter();
        };
        search.KeyDown += Keys_;
        Deactivate += delegate
        {
            Program.Try(Close);
        }; // click away or alt-tab closes it

        Refilter();
    }

    protected override bool ShowWithoutActivation
    {
        get { return false; }
    }

    void Keys_(object s, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Enter)
        {
            LaunchSelected();
            e.Handled = e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Down)
        {
            box.Move(1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Up)
        {
            box.Move(-1);
            e.Handled = true;
        }
    }

    void Refilter()
    {
        var q = search.Text.Trim();
        IEnumerable<Game> matches = all.Where(g => !Settings.HiddenGames.Contains(g.Key));
        if (q != "")
            matches = matches
                .Where(g => (g.Name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(g => (g.Name ?? "").StartsWith(q, StringComparison.OrdinalIgnoreCase));
        else
            matches = matches.OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue); // no query: most recently played first
        shown = matches.Take(8).ToList();
        box.Set(shown);
    }

    void LaunchSelected()
    {
        int i = box.Selected;
        if (i < 0 || i >= shown.Count)
            return;
        var g = shown[i];
        Close();
        if (launch != null)
            Program.Try(() => launch(g));
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (instance == this)
            instance = null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Theme.Accent, 1))
            e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }

    // Custom list (owner-drawn ListBox is unreliable under Mono; a plain double-buffered panel paints the same rows).
    class RowList : Panel
    {
        List<Game> items = new List<Game>();
        public int Selected = 0;
        public event EventHandler Activate;
        const int RowH = 44;

        public RowList()
        {
            DoubleBuffered = true;
            BackColor = Theme.Panel;
        }

        public void Set(List<Game> g)
        {
            items = g ?? new List<Game>();
            if (Selected >= items.Count)
                Selected = Math.Max(0, items.Count - 1);
            if (Selected < 0)
                Selected = 0;
            Invalidate();
        }

        public new void Move(int d)
        {
            if (items.Count == 0)
                return;
            Selected = Math.Max(0, Math.Min(items.Count - 1, Selected + d));
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = e.Y / RowH;
            if (i >= 0 && i < items.Count)
            {
                Selected = i;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int i = e.Y / RowH;
            if (i >= 0 && i < items.Count)
            {
                Selected = i;
                if (Activate != null)
                    Activate(this, EventArgs.Empty);
            }
            base.OnMouseDoubleClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Panel))
                g.FillRectangle(bg, ClientRectangle);
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var r = new Rectangle(0, i * RowH, Width, RowH);
                if (i == Selected)
                    using (var sb = new SolidBrush(Theme.Accent))
                        g.FillRectangle(sb, r);
                var chip = new Rectangle(r.Left + 14, r.Top + 11, 58, 22);
                using (var cb = new SolidBrush(Theme.StoreColor(it.Store)))
                    g.FillRectangle(cb, chip);
                string st = it.Store ?? "";
                var cf = Theme.Font(8, FontStyle.Bold); // cached & shared - do NOT dispose
                g.DrawString(st, cf, Brushes.White, chip.Left + Math.Max(2, (chip.Width - st.Length * 6.0f) / 2), chip.Top + 5);
                var nf = Theme.Font(12, FontStyle.Bold);
                g.DrawString(it.Name ?? "", nf, Brushes.White, r.Left + 84, r.Top + 12);
            }
        }
    }
}
