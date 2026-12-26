// Netbeast - Wishlist: games you'd like to get. Mark library games (right-click a game) or add free-text entries here.
// Stored locally in settings; nothing is uploaded.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

class WishlistWindow : Form
{
    readonly ListBox list = new ListBox();
    readonly TextBox entry = new TextBox();
    readonly List<Game> games;
    readonly List<object> rows = new List<object>(); // Game for library picks, string for manual entries

    readonly Action openSpace;
    readonly Action<string> arrived;

    WishlistWindow(List<Game> all, Action space)
    {
        openSpace = space;
        games = all ?? new List<Game>();
        Text = "Wishlist";
        ClientSize = new Size(520, 520);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(420, 400);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        ShowInTaskbar = false;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);

        var title = new Label
        {
            Text = "\uD83C\uDF81  Wishlist",
            Location = new Point(18, 14),
            AutoSize = true,
            Font = Theme.Font(16, FontStyle.Bold),
            UseMnemonic = false,
        };
        var sub = new Label
        {
            Text = "Games you want. Right-click a game in your library to add it, or type one below.",
            Location = new Point(20, 46),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(8.5f),
        };
        Controls.Add(title);
        Controls.Add(sub);

        list.Location = new Point(20, 76);
        list.Size = new Size(480, 348);
        list.BorderStyle = BorderStyle.FixedSingle;
        list.BackColor = Theme.PanelHi;
        list.ForeColor = Color.White;
        list.Font = Theme.Font(10.5f);
        list.IntegralHeight = false;
        list.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
        Controls.Add(list);

        entry.Location = new Point(20, 434);
        entry.Size = new Size(340, 28);
        entry.BorderStyle = BorderStyle.FixedSingle;
        entry.BackColor = Theme.PanelHi;
        entry.ForeColor = Color.White;
        entry.Font = Theme.Font(10);
        entry.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        Theme.Placeholder(entry, "Add a game to your wishlist\u2026");
        Controls.Add(entry);

        var addBtn = Theme.FlatButton("Add", 100, 28);
        addBtn.TextAlign = ContentAlignment.MiddleCenter;
        addBtn.Padding = Padding.Empty;
        addBtn.BackColor = Theme.Accent;
        addBtn.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        addBtn.Location = new Point(400, 434);
        addBtn.Click += delegate
        {
            AddManual();
        };
        Controls.Add(addBtn);

        var remove = Theme.FlatButton("Remove selected", 140, 34);
        remove.TextAlign = ContentAlignment.MiddleCenter;
        remove.Padding = Padding.Empty;
        remove.BackColor = Theme.PanelHi;
        remove.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        remove.Location = new Point(20, 474);
        remove.Click += delegate
        {
            RemoveSelected();
        };
        var close = Theme.FlatButton("Close", 80, 34);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        close.Location = new Point(520 - 20 - 80, 474);
        close.Click += delegate
        {
            Close();
        };
        CancelButton = close;
        var run = Theme.FlatButton("\uD83D\uDDA5  Can my PC run it?", 170, 34);
        run.TextAlign = ContentAlignment.MiddleCenter;
        run.Padding = Padding.Empty;
        run.BackColor = Theme.PanelHi;
        run.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        run.Location = new Point(166, 474);
        run.Click += delegate
        {
            CheckSelected();
        };
        var prices = Theme.FlatButton("Prices", 70, 34);
        prices.TextAlign = ContentAlignment.MiddleCenter;
        prices.Padding = Padding.Empty;
        prices.BackColor = Theme.PanelHi;
        prices.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        prices.Location = new Point(342, 474);
        Controls.Add(prices);
        prices.Click += delegate
        {
            int i = list.SelectedIndex;
            var r = i >= 0 && i < rows.Count ? NameOf(rows[i]) : null;
            Close();
            ShopDock.Open(() => games, r);
        }; // in the Store
        list.DoubleClick += delegate
        {
            CheckSelected();
        };
        Controls.Add(remove);
        Controls.Add(run);
        Controls.Add(close);
        // each game's verdict beside its name, as Steam answers
        arrived = id => Program.Try(() => BeginInvoke((Action)Verdicts));
        SteamNeeds.Arrived += arrived;
        FormClosed += delegate
        {
            SteamNeeds.Arrived -= arrived;
            SteamNeeds.StopWanting();
        };
        Shown += delegate
        {
            LookUp();
        };

        entry.KeyDown += (o, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                AddManual();
                e.SuppressKeyPress = true;
            }
        };
        AcceptButton = addBtn;
        Refill();
    }

    readonly Dictionary<string, string> ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // name -> Steam app id

    static string NameOf(object row)
    {
        var g = row as Game;
        return g != null ? g.Name : row as string;
    }

    void LookUp()
    {
        var names = rows.Where(r => r != null).Take(60).ToList();
        CanRun.Ready(() =>
        {
            foreach (var r in names)
            {
                if (IsDisposed)
                    return;
                var g = r as Game;
                string id = g != null && g.Store == "Steam" ? g.AppId : null;
                if (id == null)
                    Program.Try(() => id = EpicArt.SteamId(NameOf(r)));
                if (string.IsNullOrEmpty(id))
                    continue;
                lock (ids)
                    ids[NameOf(r)] = id;
                SteamNeeds.Want(new[] { id });
            }
            Program.Try(() => BeginInvoke((Action)Verdicts));
        });
    }

    string Line(object row)
    {
        var name = NameOf(row);
        string id;
        lock (ids)
            ids.TryGetValue(name, out id);
        var fit = CanRun.Quick(id);
        return (row is Game ? "\u2605  " : "\u2022  ")
            + name
            + (fit != null ? "   \u2014   " + fit.Title.ToLowerInvariant() + " on this PC" : "");
    }

    void Verdicts()
    {
        if (IsDisposed)
            return;
        for (int i = 0; i < rows.Count && i < list.Items.Count; i++)
            if (rows[i] != null)
            {
                var t = Line(rows[i]);
                if ((string)list.Items[i] != t)
                    list.Items[i] = t;
            }
    }

    void CheckSelected()
    {
        int i = list.SelectedIndex;
        var row = i >= 0 && i < rows.Count ? rows[i] : null;
        string id = null;
        if (row != null)
            lock (ids)
                ids.TryGetValue(NameOf(row), out id);
        CanRunWindow.Open(this, row == null ? null : NameOf(row), id, false, openSpace);
    }

    void Refill()
    {
        list.Items.Clear();
        rows.Clear();
        var byKey = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in games)
            if (g != null && !byKey.ContainsKey(g.Key))
                byKey[g.Key] = g;
        foreach (var key in Settings.Wishlist)
        {
            Game g;
            if (byKey.TryGetValue(key, out g))
            {
                rows.Add(g);
                list.Items.Add(Line(g));
            }
        }
        foreach (var s in Settings.WishlistExtra)
        {
            rows.Add(s);
            list.Items.Add(Line(s));
        }
        if (list.Items.Count == 0)
        {
            list.Items.Add(Lang.T("Your wishlist is empty."));
            rows.Add(null);
        }
    }

    void AddManual()
    {
        var t = entry.Text.Trim();
        if (t == "")
            return;
        if (!Settings.WishlistExtra.Any(x => x.Equals(t, StringComparison.OrdinalIgnoreCase)))
            Settings.WishlistExtra.Add(t);
        entry.Text = "";
        Settings.Save();
        Refill();
        LookUp();
    }

    void RemoveSelected()
    {
        int i = list.SelectedIndex;
        if (i < 0 || i >= rows.Count)
            return;
        var row = rows[i];
        if (row == null)
            return;
        var g = row as Game;
        if (g != null)
            Settings.Wishlist.Remove(g.Key);
        else
            Settings.WishlistExtra.RemoveAll(x => x.Equals((string)row, StringComparison.OrdinalIgnoreCase));
        Settings.Save();
        Refill();
    }

    public static void Open(IWin32Window owner, List<Game> games, Action openSpace)
    {
        using (var w = new WishlistWindow(games, openSpace))
            w.ShowDialog(owner);
    }
}
