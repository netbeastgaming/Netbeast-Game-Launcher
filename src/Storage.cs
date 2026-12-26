// Netbeast - which drive games are on, duplicate installs, and the Storage window: drives, freeing up space, and duplicates
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class DriveSummary
{
    public string Root,
        Label;
    public long Total,
        Free;
    public int Games;
    public long GameBytes;
}

static class Storage
{
    // Drives worth showing (on Linux: the main disk and mounted data drives, not system mounts)
    public static List<DriveInfo> Drives()
    {
        var list = new List<DriveInfo>();
        foreach (var d in DriveInfo.GetDrives())
            Program.Try(() =>
            {
                if (!d.IsReady)
                    return;
                if (Program.Linux)
                {
                    var r = d.RootDirectory.FullName;
                    bool data =
                        r == "/"
                        || r.StartsWith("/mnt")
                        || r.StartsWith("/media")
                        || r.StartsWith("/run/media")
                        || r.StartsWith("/home")
                        || r.StartsWith("/data");
                    if (data && d.TotalSize > 1L << 30)
                        list.Add(d);
                }
                else if (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)
                    list.Add(d);
            });
        return list;
    }

    // A short signature that changes when a drive is plugged in or removed
    public static string Signature()
    {
        try
        {
            return string.Join(
                ",",
                DriveInfo
                    .GetDrives()
                    .Where(d =>
                    {
                        try
                        {
                            return d.IsReady;
                        }
                        catch
                        {
                            return false;
                        }
                    })
                    .Select(d => d.Name)
                    .OrderBy(n => n)
                    .ToArray()
            );
        }
        catch
        {
            return "";
        }
    }

    // The drive (or Linux mount point) a folder lives on
    public static string DriveOf(string folder, string[] mounts)
    {
        if (string.IsNullOrEmpty(folder))
            return null;
        if (!Program.Linux)
        {
            var root = Path.GetPathRoot(folder);
            return string.IsNullOrEmpty(root) ? null : root.ToUpperInvariant();
        }
        return mounts
            .Where(m => folder.StartsWith(m == "/" ? "/" : m + "/") || folder == m)
            .OrderByDescending(m => m.Length)
            .FirstOrDefault();
    }

    // Room left where this folder is, or will be. 0: can't be told
    public static long FreeAt(string folder)
    {
        long f = 0;
        Program.Try(() =>
        {
            var full = Path.GetFullPath(folder);
            f = new DriveInfo(Program.Linux ? DriveOf(full, Mounts()) : Path.GetPathRoot(full)).AvailableFreeSpace;
        });
        return f;
    }

    public static string[] Mounts()
    {
        try
        {
            return DriveInfo.GetDrives().Select(d => d.RootDirectory.FullName.TrimEnd('/')).Select(m => m == "" ? "/" : m).ToArray();
        }
        catch
        {
            return new[] { "/" };
        }
    }

    // "C:" on Windows; the mount's folder name on Linux
    public static string Short(string drive)
    {
        if (drive == null)
            return "";
        if (!Program.Linux)
            return drive.TrimEnd('\\');
        if (drive == "/")
            return "Main";
        var name = Path.GetFileName(drive.TrimEnd('/'));
        return name.Length > 10 ? name.Substring(0, 9) + "\u2026" : name;
    }

    public static void Mark(List<Game> games)
    {
        var mounts = Program.Linux ? Mounts() : null;
        foreach (var g in games)
            Program.Try(() => g.Drive = DriveOf(g.Folder, mounts));
        // the same game installed more than once (ROMs only match within the same system)
        foreach (var group in games.GroupBy(DuplicateKey))
        {
            var copies = group.ToList();
            foreach (var g in copies)
                g.Copies = copies.Count > 1 ? copies : null;
        }
    }

    static string DuplicateKey(Game g)
    {
        var n = g.Name.ToLowerInvariant().Replace("&", "and");
        n = Regex.Replace(n, "[\u2122\u00AE\u00A9]", "");
        n = Regex.Replace(n, "[^\\p{L}\\p{N}]", "");
        return (g.Store == "Emulators" ? "rom:" + g.Platform + ":" : "") + n;
    }

    public static string Size(long bytes)
    {
        if (bytes <= 0)
            return "";
        double gb = bytes / 1073741824.0;
        return gb >= 1000 ? (gb / 1024).ToString("0.#") + " TB"
            : gb >= 10 ? Math.Round(gb) + " GB"
            : gb >= 1 ? gb.ToString("0.#") + " GB"
            : Math.Max(1, Math.Round(bytes / 1048576.0)) + " MB";
    }

    public static List<DriveSummary> Summaries(List<Game> games)
    {
        var result = new List<DriveSummary>();
        foreach (var d in Drives())
            Program.Try(() =>
            {
                var root = Program.Linux
                    ? (d.RootDirectory.FullName.TrimEnd('/') == "" ? "/" : d.RootDirectory.FullName.TrimEnd('/'))
                    : d.Name.ToUpperInvariant();
                var on = games.Where(g => g.Drive == root).ToList();
                string label = "";
                Program.Try(() => label = d.VolumeLabel);
                result.Add(
                    new DriveSummary
                    {
                        Root = root,
                        Label = label,
                        Total = d.TotalSize,
                        Free = d.AvailableFreeSpace,
                        Games = on.Count,
                        GameBytes = on.Sum(g => g.Size),
                    }
                );
            });
        return result;
    }
}

// ---------- the window ----------
class StorageWindow : Form
{
    public string ChosenDrive; // set when a drive card is clicked
    public bool ShowAll;
    readonly List<List<Game>> dupes;

    readonly SpacePage space;
    readonly Control[] pages;
    readonly Button[] tabs;

    // games: the library; the drive cards and duplicates leave out the launchers hidden in Settings
    StorageWindow(List<Game> everything, Action<Game> uninstall, int page)
    {
        var games = everything.Where(g => !Settings.Hidden.Contains(g.Store)).ToList();
        Text = "Storage";
        ClientSize = new Size(720, 700);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        dupes = games.Where(g => g.Copies != null).Select(g => g.Copies).Distinct().OrderBy(c => c[0].Name).ToList();

        space = new SpacePage(everything, uninstall);
        pages = new Control[] { Drives(games), space, Duplicates() };
        var names = new[]
        {
            "\uD83D\uDDC4\uFE0F  Drives",
            "\uD83E\uDDF9  Free up space",
            "\uD83D\uDCBE  Duplicates" + (dupes.Count > 0 ? "  (" + dupes.Count + ")" : ""),
        };
        tabs = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            int n = i;
            pages[i].Location = new Point(0, 74);
            pages[i].Size = new Size(720, 560);
            pages[i].Visible = false;
            Controls.Add(pages[i]);
            var t = tabs[i] = Theme.FlatButton(names[i], 176, 38);
            t.TextAlign = ContentAlignment.MiddleCenter;
            t.Padding = Padding.Empty;
            t.Location = new Point(22 + i * 184, 20);
            t.Click += delegate
            {
                Turn(n);
            };
            Controls.Add(t);
        }

        var done = Theme.FlatButton("Done", 110, 36);
        done.TextAlign = ContentAlignment.MiddleCenter;
        done.Padding = Padding.Empty;
        done.BackColor = Theme.PanelHi;
        done.Location = new Point(ClientSize.Width - 22 - 110, 650);
        done.DialogResult = DialogResult.Cancel;
        Controls.Add(done);
        CancelButton = done;
        FormClosed += delegate
        {
            space.Stop();
        };
        Shown += delegate
        {
            Turn(page);
        };
    }

    void Turn(int n)
    {
        for (int i = 0; i < 3; i++)
        {
            pages[i].Visible = i == n;
            tabs[i].BackColor = i == n ? Theme.Accent : Theme.PanelHi;
        }
        if (n == 1)
            space.Begin();
    }

    Control Drives(List<Game> games)
    {
        var flow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoScroll = true,
            Padding = new Padding(22, 0, 10, 0),
        };
        flow.Controls.Add(
            new Label
            {
                Text = "Click a drive to show only the games on it.",
                AutoSize = false,
                Size = new Size(660, 26),
                ForeColor = Theme.Dim,
            }
        );
        foreach (var d in Storage.Summaries(games))
        {
            var card = new DriveCard(d) { Margin = new Padding(0, 0, 12, 12) };
            var root = d.Root;
            card.Click += delegate
            {
                ChosenDrive = root;
                DialogResult = DialogResult.OK;
            };
            flow.Controls.Add(card);
        }
        var all = Theme.FlatButton("Show games on all drives", 220, 34);
        all.TextAlign = ContentAlignment.MiddleCenter;
        all.Padding = Padding.Empty;
        all.BackColor = Theme.PanelHi;
        all.Margin = new Padding(0, 0, 400, 16);
        all.Click += delegate
        {
            ShowAll = true;
            DialogResult = DialogResult.OK;
        };
        flow.Controls.Add(all);

        var auto = new CheckBox
        {
            Text = "Rescan automatically when a drive is plugged in or removed",
            Checked = Settings.DriveRescan,
            AutoSize = true,
            ForeColor = Color.White,
            UseMnemonic = false,
        };
        auto.CheckedChanged += delegate
        {
            Settings.DriveRescan = auto.Checked;
            Settings.Save();
        };
        flow.Controls.Add(auto);
        return flow;
    }

    Control Duplicates()
    {
        var flow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoScroll = true,
            Padding = new Padding(22, 0, 10, 0),
        };
        if (dupes.Count == 0)
            flow.Controls.Add(
                new Label
                {
                    Text = "No duplicate games found.",
                    AutoSize = false,
                    Size = new Size(660, 30),
                    ForeColor = Theme.Dim,
                }
            );
        else
        {
            flow.Controls.Add(
                new Label
                {
                    Text =
                        "These games are installed more than once. To free up space, uninstall the extra copy from its launcher. Right-click a row to open a copy's folder.",
                    AutoSize = false,
                    Size = new Size(660, 40),
                    ForeColor = Theme.Dim,
                    Font = Theme.Font(9),
                }
            );
            var list = new ListBox
            {
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 64,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                Size = new Size(660, Math.Min(7, dupes.Count) * 64 + 4),
                BackColor = Theme.Bg,
                ForeColor = Color.White,
            };
            foreach (var c in dupes)
                list.Items.Add(c);
            list.DrawItem += DrawDupe;
            list.MouseDown += (o, e) =>
            {
                int i = list.IndexFromPoint(e.Location);
                if (i < 0 || e.Button != MouseButtons.Right)
                    return;
                list.SelectedIndex = i;
                var menu = new ContextMenuStrip { Renderer = new DarkMenu() };
                foreach (var copy in (List<Game>)list.Items[i])
                {
                    var g = copy;
                    var item = menu.Items.Add(
                        "Open " + g.Store + " folder" + (g.Drive != null ? " (" + Storage.Short(g.Drive) + ")" : ""),
                        null,
                        delegate
                        {
                            Program.Try(() => Program.Open(g.Folder));
                        }
                    );
                    item.Enabled = g.Folder != null && Directory.Exists(g.Folder);
                }
                menu.Closed += delegate
                {
                    BeginInvoke((Action)menu.Dispose);
                };
                menu.Show(list, e.Location);
            };
            flow.Controls.Add(list);
        }

        return flow;
    }

    void DrawDupe(object o, DrawItemEventArgs e)
    {
        if (e.Index < 0)
            return;
        try
        {
            var copies = (List<Game>)((ListBox)o).Items[e.Index];
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Bg))
                g.FillRectangle(bg, e.Bounds);
            var card = new RectangleF(e.Bounds.X, e.Bounds.Y + 3, e.Bounds.Width - 4, e.Bounds.Height - 6);
            using (var p = Theme.Round(card, 9))
            using (var b = new SolidBrush(Theme.Panel))
                g.FillPath(b, p);
            var badge = new RectangleF(card.X + 10, card.Y + 10, 38, 38);
            using (var p = Theme.Round(badge, 8))
            using (var b = new SolidBrush(Color.FromArgb(230, 140, 30)))
                g.FillPath(b, p);
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(copies.Count + "\u00D7", Theme.Font(11, FontStyle.Bold), Brushes.White, badge, mid);
            using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var dim = new SolidBrush(Theme.Dim))
            {
                g.DrawString(
                    copies[0].Name,
                    Theme.Font(11, FontStyle.Bold),
                    Brushes.White,
                    new RectangleF(card.X + 60, card.Y + 7, card.Width - 70, 22),
                    one
                );
                var parts = copies.Select(c =>
                    (c.Store == "Emulators" ? c.Platform + " \u00B7 " + Path.GetFileName(c.RomFile) : c.Store)
                    + (c.Drive != null ? " \u00B7 " + Storage.Short(c.Drive) : "")
                    + (c.Size > 0 ? " \u00B7 " + Storage.Size(c.Size) : "")
                );
                g.DrawString(
                    string.Join("      ", parts.ToArray()),
                    Theme.Font(9),
                    dim,
                    new RectangleF(card.X + 61, card.Y + 32, card.Width - 72, 20),
                    one
                );
            }
        }
        catch { }
    }

    // Opens on a page (0 drives, 1 free up space, 2 duplicates). Returns the drive chosen, "" for all drives, or null if just closed.
    // removed: something may have been uninstalled, so the library should be looked at again
    public static string Open(IWin32Window owner, List<Game> games, Action<Game> uninstall, int page, out bool removed)
    {
        using (var f = new StorageWindow(games, uninstall, page))
        {
            f.ShowDialog(owner);
            removed = f.space.Removed;
            return f.ChosenDrive ?? (f.ShowAll ? "" : null);
        }
    }
}

class DriveCard : Control
{
    readonly DriveSummary d;
    bool hover;

    public DriveCard(DriveSummary summary)
    {
        d = summary;
        Size = new Size(318, 104);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            var card = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var p = Theme.Round(card, 12))
            {
                using (var b = new SolidBrush(hover ? Theme.PanelHi : Theme.Panel))
                    g.FillPath(b, p);
                using (var pen = new Pen(hover ? Theme.Accent : Theme.Line))
                    g.DrawPath(pen, p);
            }
            // drive icon
            var icon = new RectangleF(14, 16, 38, 28);
            using (var p = Theme.Round(icon, 5))
            using (var b = new LinearGradientBrush(icon, Color.FromArgb(120, 130, 160), Color.FromArgb(70, 76, 100), 90f))
                g.FillPath(b, p);
            using (var led = new SolidBrush(Color.FromArgb(70, 230, 140)))
                g.FillEllipse(led, icon.Right - 10, icon.Bottom - 10, 5, 5);
            var name = Storage.Short(d.Root) + (string.IsNullOrEmpty(d.Label) ? "" : "  " + d.Label);
            using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(name, Theme.Font(11.5f, FontStyle.Bold), Brushes.White, new RectangleF(62, 12, Width - 74, 22), one);
            using (var dim = new SolidBrush(Theme.Dim))
                g.DrawString(Storage.Size(d.Free) + " free of " + Storage.Size(d.Total), Theme.Font(9), dim, 63, 34);
            // usage bar
            float used = d.Total > 0 ? 1 - (float)d.Free / d.Total : 0;
            var track = new RectangleF(14, 60, Width - 28, 9);
            using (var p = Theme.Round(track, 4.5f))
            using (var b = new SolidBrush(Theme.Line))
                g.FillPath(b, p);
            var col =
                used < 0.75f ? Color.FromArgb(70, 210, 140)
                : used < 0.9f ? Theme.Gold
                : Color.FromArgb(255, 90, 90);
            if (used > 0)
                using (var p = Theme.Round(new RectangleF(track.X, track.Y, Math.Max(9, track.Width * used), track.Height), 4.5f))
                using (var b = new SolidBrush(col))
                    g.FillPath(b, p);
            var games =
                d.Games == 0
                    ? "No games"
                    : d.Games
                        + (d.Games == 1 ? " game" : " games")
                        + (d.GameBytes > 0 ? "  \u00B7  about " + Storage.Size(d.GameBytes) : "");
            g.DrawString(games, Theme.Font(9, FontStyle.Bold), Brushes.Gainsboro, 13, 77);
        }
        catch { }
    }
}
