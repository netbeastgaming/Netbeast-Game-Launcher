// Netbeast - "Install": where to put an Epic or Steam game, how big it is, and how far along it is. Closing the window doesn't stop anything.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

class InstallWindow : Form
{
    class Place
    {
        public string Folder,
            Show;
        public long Free;
    }

    readonly Game game;
    readonly bool steam,
        move;
    readonly CheckBox extras = new CheckBox();
    List<EpicAddon> addons = new List<EpicAddon>();
    readonly Label sub = new Label(),
        line = new Label(),
        head = new Label();
    readonly FlowLayoutPanel list = new FlowLayoutPanel();
    readonly CheckBox voices = new CheckBox();
    readonly Button go,
        other,
        close,
        pause,
        drop;
    readonly Bar bar = new Bar();
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 500 };
    List<Place> places = new List<Place>();
    Place chosen;
    long need = -1,
        extra;
    Install job;
    string problem;
    bool launcher,
        asked;
    volatile bool gone;

    class Bar : Control
    {
        public int Percent = -1;

        public Bar()
        {
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Theme.Line))
                g.FillRectangle(b, 0, 0, Width, Height);
            using (var a = new SolidBrush(Theme.Accent))
                if (Percent >= 0)
                    g.FillRectangle(a, 0, 0, Width * Percent / 100f, Height);
                else
                {
                    float t = (Environment.TickCount & 0x7fffffff) % 1600 / 1600f,
                        x = Math.Max(0, t * 1.3f - 0.3f),
                        z = Math.Min(1, t * 1.3f);
                    g.FillRectangle(a, Width * x, 0, Width * (z - x), Height);
                }
        }
    }

    static Button Make(string text, int width, Color back)
    {
        var b = Theme.FlatButton(text, width, 36);
        b.TextAlign = ContentAlignment.MiddleCenter;
        b.Padding = Padding.Empty;
        b.BackColor = back;
        b.UseMnemonic = false;
        return b;
    }

    InstallWindow(Game g)
        : this(g, false) { }

    InstallWindow(Game g, bool moving)
    {
        game = g;
        steam = g.Store == "Steam";
        job = Installs.For(g);
        move = job != null ? job.Move : moving;
        Text = (move ? "Move " : "Install ") + g.Name;
        ClientSize = new Size(600, 400);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        DoubleBuffered = true;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        head.SetBounds(156, 18, 424, 30);
        head.Font = Theme.Font(15, FontStyle.Bold);
        head.AutoEllipsis = true;
        head.UseMnemonic = false;
        head.Text = g.Name;
        sub.SetBounds(157, 50, 424, 40);
        sub.ForeColor = Color.Gainsboro;
        sub.Font = Theme.Font(9);
        sub.UseMnemonic = false;
        list.SetBounds(156, 96, 430, 174);
        list.FlowDirection = FlowDirection.TopDown;
        list.WrapContents = false;
        list.AutoScroll = true;
        extras.SetBounds(158, 274, 424, 22);
        extras.Font = Theme.Font(9);
        extras.ForeColor = Color.Gainsboro;
        extras.Visible = false;
        extras.UseMnemonic = false;
        voices.SetBounds(158, 298, 424, 22);
        voices.Font = Theme.Font(9);
        voices.ForeColor = Color.Gainsboro;
        voices.Visible = false;
        voices.CheckedChanged += delegate
        {
            Pick(chosen);
        };
        bar.SetBounds(158, 150, 418, 10);
        line.SetBounds(156, 172, 424, 80);
        line.ForeColor = Color.Gainsboro;
        line.UseMnemonic = false;
        close = Make("Close", 100, Theme.PanelHi);
        close.Location = new Point(480, 348);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        go = Make(move ? "Move" : "Install", 130, Theme.Accent);
        go.Location = new Point(342, 348);
        go.Click += delegate
        {
            Go();
        };
        pause = Make("Pause", 130, Theme.Accent);
        pause.Location = new Point(342, 348);
        pause.Click += delegate
        {
            PauseOrOpen();
        };
        other = Make("Other folder\u2026", 130, Theme.PanelHi);
        other.Location = new Point(20, 348);
        other.Click += delegate
        {
            Browse();
        };
        drop = Make(move ? "Cancel move" : "Cancel install", 130, Theme.PanelHi);
        drop.Location = new Point(20, 348);
        drop.Click += delegate
        {
            Drop();
        };
        foreach (var c in new Control[] { head, sub, list, extras, voices, bar, line, close, go, pause, other, drop })
            Controls.Add(c);
        tick.Tick += delegate
        {
            Look();
            if (bar.Visible && bar.Percent < 0)
                bar.Invalidate();
        };
        tick.Start();
        FormClosed += delegate
        {
            gone = true;
            tick.Dispose();
        };
        Shown += delegate
        {
            if (job == null)
                Ask();
        };
        Look();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var r = new Rectangle(20, 20, 116, 169);
        e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        if (game.Cover != null)
            Program.Try(() => e.Graphics.DrawImage(game.Cover, r));
        else
            using (var b = new SolidBrush(Theme.StoreColor(game.Store)))
                e.Graphics.FillRectangle(b, r);
        using (var p = new Pen(Theme.Line))
            e.Graphics.DrawRectangle(p, r);
    }

    // How big it is, and the places it can go. The size comes from Epic or from Steam's own files
    void Ask()
    {
        asked = true;
        places = Places();
        chosen = places.FirstOrDefault();
        Fill();
        Look();
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                long n = 0,
                    more = 0;
                string bad = null;
                bool own = false;
                try
                {
                    if (move)
                        n = GameMove.Size(game.Folder);
                    else if (steam)
                    {
                        string dir;
                        if (
                            !SteamInfo.Install(Path.Combine(Library.SteamRoot ?? "", "appcache", "appinfo.vdf"), game.AppId, out dir, out n)
                        )
                        {
                            bad =
                                "Steam hasn\u2019t told this PC enough about this game yet, so it has to be installed from Steam\u2019s own window.";
                            own = true;
                        }
                    }
                    else
                    {
                        var p = Installs.Prepare(game);
                        foreach (var f in p.Files)
                            if (EpicPlan.Foreign(f))
                                more += f.Size;
                            else
                                n += f.Size;
                    }
                    if (game.Store == "Epic" && !move)
                        Program.Try(() =>
                        {
                            var l = EpicAccount.Addons(game);
                            Post(() =>
                            {
                                addons = l;
                                extras.Text = l.Count == 1 ? "Also your add-on: " + l[0].Name : "Also your " + l.Count + " add-ons";
                                extras.Checked = l.Count > 0;
                                Look();
                            });
                        });
                }
                catch (Exception x)
                {
                    bad = x.Message;
                    own = x is NotSupportedException;
                }
                Post(() =>
                {
                    need = n;
                    extra = more;
                    problem = bad;
                    launcher = own;
                    voices.Text = "Also voices in other languages (" + Storage.Size(extra) + " more)";
                    if (bad == null)
                    {
                        var fits = places.FirstOrDefault(p => p.Free > need + 500000000L);
                        if (chosen == null || chosen.Free < need)
                            chosen = fits ?? chosen;
                    }
                    Fill();
                    Look();
                });
            }
        );
    }

    void Post(Action a)
    {
        Program.Try(() =>
        {
            if (!gone && IsHandleCreated)
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (!gone)
                                a();
                        }
                    )
                );
        });
    }

    static string Safe(string n)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            n = n.Replace(c.ToString(), c == ':' ? " -" : "");
        n = System
            .Text.RegularExpressions.Regex.Replace(n.Replace("\u2122", "").Replace("\u00AE", ""), " {2,}", " ")
            .Replace(" - -", " -")
            .Trim(' ', '.');
        return n == "" ? "Game" : n;
    }

    static long Free(string path)
    {
        return Storage.FreeAt(path);
    }

    List<Place> Places()
    {
        var o = new List<Place>();
        if (move)
        {
            if (steam)
            {
                var at = GameMove.Lib(game);
                foreach (var l in GameUpdate.SteamLibs())
                    if (
                        Directory.Exists(Path.Combine(l, "steamapps"))
                        && !string.Equals(
                            Path.GetFullPath(l).TrimEnd('\\'),
                            Path.GetFullPath(at).TrimEnd('\\'),
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                        o.Add(
                            new Place
                            {
                                Folder = l,
                                Show = l,
                                Free = Free(l),
                            }
                        );
            }
            else
                foreach (var d in Storage.Drives())
                    Program.Try(() =>
                    {
                        if (d.Name.Equals(Path.GetPathRoot(game.Folder), StringComparison.OrdinalIgnoreCase))
                            return;
                        var f = Path.Combine(
                            d.RootDirectory.FullName,
                            game.Store == "Amazon" ? "Amazon Games" : "Epic Games",
                            Path.GetFileName(game.Folder.TrimEnd('\\', '/'))
                        );
                        o.Add(
                            new Place
                            {
                                Folder = f,
                                Show = f,
                                Free = d.AvailableFreeSpace,
                            }
                        );
                    });
            return o.OrderByDescending(p => p.Free).ToList();
        }
        if (Program.Linux)
        {
            var f = Path.Combine(LinuxGames.Home, Safe(game.Name));
            o.Add(
                new Place
                {
                    Folder = f,
                    Show = f,
                    Free = Free(f),
                }
            );
            foreach (var d in Storage.Drives())
                Program.Try(() =>
                {
                    var r = d.RootDirectory.FullName;
                    if (r == "/" || r.TrimEnd('/') == "/home")
                        return;
                    var x = Path.Combine(r, "Games", Safe(game.Name));
                    o.Add(
                        new Place
                        {
                            Folder = x,
                            Show = x,
                            Free = d.AvailableFreeSpace,
                        }
                    );
                });
            return o;
        }
        if (steam)
            foreach (var l in GameUpdate.SteamLibs())
            {
                if (Directory.Exists(Path.Combine(l, "steamapps")))
                    o.Add(
                        new Place
                        {
                            Folder = l,
                            Show = l,
                            Free = Free(l),
                        }
                    );
            }
        else
            foreach (var d in Storage.Drives())
            {
                string f = null;
                long free = 0;
                Program.Try(() =>
                {
                    f = Path.Combine(d.RootDirectory.FullName, game.Store == "Amazon" ? "Amazon Games" : "Epic Games", Safe(game.Name));
                    free = d.AvailableFreeSpace;
                });
                if (f != null)
                    o.Add(
                        new Place
                        {
                            Folder = f,
                            Show = f,
                            Free = free,
                        }
                    );
            }
        o = o.OrderByDescending(p => p.Free).ToList();
        string left;
        if (game.Store == "Epic" && Library.EpicLeft.TryGetValue(game.AppId, out left) && Directory.Exists(left))
            o.Insert(
                0,
                new Place
                {
                    Folder = left,
                    Show = left + "   (files left there are used again)",
                    Free = Free(left),
                }
            );
        return o;
    }

    void Fill()
    {
        list.SuspendLayout();
        foreach (var c in list.Controls.Cast<Control>().ToList())
            c.Dispose();
        list.Controls.Clear();
        foreach (var x in places)
        {
            var p = x;
            bool tight = need > 0 && p.Free < need;
            var b = new RadioButton
            {
                Appearance = Appearance.Normal,
                AutoSize = false,
                Size = new Size(404, 44),
                Checked = p == chosen,
                Font = Theme.Font(9.5f),
                ForeColor = tight ? Theme.Dim : Color.White,
                Text = p.Show + "\n" + Storage.Size(p.Free) + " free" + (tight ? ", not enough" : ""),
                UseMnemonic = false,
                AutoEllipsis = true,
                Margin = new Padding(2, 0, 0, 2),
            };
            b.CheckedChanged += delegate
            {
                if (b.Checked)
                    Pick(p);
            };
            list.Controls.Add(b);
        }
        list.ResumeLayout();
    }

    void Pick(Place p)
    {
        chosen = p;
        Look();
    }

    void Browse()
    {
        using (var d = new FolderBrowserDialog { Description = "Where should " + game.Name + " go? A folder for it is made there." })
        {
            if (d.ShowDialog(this) != DialogResult.OK)
                return;
            var f = Path.Combine(d.SelectedPath, Safe(game.Name));
            var p = new Place
            {
                Folder = f,
                Show = f,
                Free = Free(d.SelectedPath),
            };
            places.Insert(0, p);
            chosen = p;
            Fill();
            Look();
        }
    }

    void Go()
    {
        if (launcher)
        {
            DialogResult = DialogResult.Retry;
            return;
        } // its own launcher's window
        if (problem != null)
        {
            problem = null;
            need = -1;
            Ask();
            return;
        }
        if (chosen == null)
            return;
        job = move
            ? new Install
            {
                Game = game,
                Move = true,
                From = game.Folder,
                Folder = chosen.Folder,
            }
            : new Install
            {
                Game = game,
                Folder = chosen.Folder,
                Voices = voices.Checked,
                Addons = !steam && extras.Checked ? addons.ToList() : new List<EpicAddon>(),
            };
        Installs.Add(job);
        Sfx.Select();
        Look();
    }

    void PauseOrOpen()
    {
        if (job == null)
            return;
        if (job.Now == Install.State.Failed && job.Launcher)
        {
            if (job.Steam)
                Installs.Forget(game);
            else
                Installs.Drop(job);
            DialogResult = DialogResult.Retry;
            return;
        }
        if (job.Now == Install.State.Paused || job.Now == Install.State.Failed)
            Installs.Resume(job);
        else if (job.Steam)
            LauncherCloser.ShowIt(game);
        else
            Installs.Pause(job);
        Look();
    }

    void Drop()
    {
        if (job != null && AskCancel(this, job))
            Close();
    }

    // "Cancel install", from here, a cover's menu or Downloads. True: it's being cancelled
    public static bool AskCancel(IWin32Window owner, Install j)
    {
        if (j == null || !j.CanDrop)
            return false;
        if (Installs.SteamBusy(j))
        {
            MessageBox.Show(
                owner,
                "Close the Steam game you\u2019re playing first. Steam has to restart to cancel this.",
                "Cancel install",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
            );
            return false;
        }
        if (j.Move)
        {
            if (
                MessageBox.Show(
                    owner,
                    "Stop moving " + j.Game.Name + "?\n\nThe game stays where it is. Only the unfinished copy is deleted.",
                    "Cancel move",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2
                ) != DialogResult.Yes
            )
                return false;
            Installs.Drop(j);
            return true;
        }
        if (
            MessageBox.Show(
                owner,
                "Stop installing "
                    + j.Game.Name
                    + "?\n\nWhat\u2019s been downloaded so far is deleted."
                    + (j.Steam && LauncherCloser.IsOpen("Steam") ? " Steam restarts once, out of sight." : ""),
                "Cancel install",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2
            ) != DialogResult.Yes
        )
            return false;
        Installs.Drop(j);
        return true;
    }

    void Look()
    {
        bool on = job != null;
        list.Visible = !on && problem == null; // (never greyed out: Windows writes that in black)
        other.Visible = !on && !steam && !launcher;
        extras.Visible = !on && problem == null && addons.Count > 0;
        go.Visible = !on;
        voices.Visible = !on && problem == null && extra > 0;
        bar.Visible = line.Visible = pause.Visible = on;
        drop.Visible = on && job.CanDrop;
        if (!on && move)
        {
            go.Enabled =
                need >= 0
                && chosen != null
                && (
                    chosen.Free > need + 500000000L
                    || string.Equals(Path.GetPathRoot(chosen.Folder), Path.GetPathRoot(game.Folder), StringComparison.OrdinalIgnoreCase)
                );
            sub.Text =
                places.Count == 0
                    ? (
                        steam
                            ? "Steam only has one library folder. Add one on another drive first: Steam \u2192 Settings \u2192 Storage."
                            : "There\u2019s no other drive to move it to."
                    )
                : need < 0 ? "Finding out how big it is\u2026"
                : Storage.Size(need)
                    + ".  It\u2019s copied and checked first, and only then deleted from "
                    + Path.GetPathRoot(game.Folder).TrimEnd('\\')
                    + "."
                    + (steam && LauncherCloser.IsOpen("Steam") ? " Steam restarts once at the end." : "");
            return;
        }
        if (!on)
        {
            long all = need + (voices.Checked ? extra : 0);
            go.Text =
                move ? "Move"
                : launcher ? "Open " + (steam ? "Steam" : "launcher")
                : problem != null ? "Try again"
                : "Install";
            go.Enabled =
                launcher
                || problem != null
                || (need >= 0 && chosen != null && (need == 0 || chosen.Free > all + 500000000L || !asked || chosen.Show != chosen.Folder));
            sub.Text =
                problem
                ?? (
                    need < 0
                        ? "Finding out how big it is\u2026"
                        : (need > 0 ? (steam ? "About " : "") + Storage.Size(all) + ".  " : "")
                            + (
                                steam
                                    ? "Steam downloads it, out of sight."
                                        + (LauncherCloser.IsOpen("Steam") ? " It restarts once." : "")
                                        + " You can go on using Netbeast."
                                    : "Netbeast downloads it from "
                                        + (
                                            game.Store == "Amazon"
                                                ? "Amazon itself, without Amazon\u2019s"
                                                : "Epic itself, without the Epic"
                                        )
                                        + " launcher."
                                        + (Settings.HoldPlaying ? " It waits while you play." : "")
                            )
                );
            sub.ForeColor = problem != null ? Color.FromArgb(255, 190, 70) : Color.Gainsboro;
            return;
        }
        bool done = job.Now == Install.State.Done;
        sub.ForeColor = Color.Gainsboro;
        sub.Text =
            done ? ""
            : job.Move ? "To " + job.Folder + ". You can close this window: it goes on."
            : (steam ? "Steam downloads it, out of sight. " : "")
                + "You can close this window: it goes on, and the game\u2019s cover shows how far it is.";
        if (bar.Percent != (done ? 100 : job.Percent))
        {
            bar.Percent = done ? 100 : job.Percent;
            bar.Invalidate();
        }
        line.ForeColor = job.Now == Install.State.Failed ? Color.FromArgb(255, 190, 70) : Color.Gainsboro;
        line.Text = done
            ? (job.Dropped ? "Cancelled." : "Ready to play.")
            : (job.Now == Install.State.Working && job.Percent >= 0 ? job.Percent + "%  \u00B7  " : "") + job.Line;
        pause.Visible = !done && !job.Dropped;
        pause.Text =
            job.Now == Install.State.Failed && job.Launcher ? "Open " + (steam ? "Steam" : "launcher")
            : job.Now == Install.State.Paused || job.Now == Install.State.Failed ? "Resume"
            : job.Steam ? "Show Steam"
            : "Pause";
    }

    // True: this game has to be installed from its own launcher's window
    public static new void Move(IWin32Window owner, Game g)
    {
        using (var f = new InstallWindow(g, true))
            f.ShowDialog(owner);
    }

    public static bool Open(IWin32Window owner, Game g)
    {
        using (var f = new InstallWindow(g))
            return f.ShowDialog(owner) == DialogResult.Retry;
    }
}

// "Add-ons (DLC)" of an Epic game that's here already
class AddonsWindow : Form
{
    readonly Game game;
    readonly FlowLayoutPanel list = new FlowLayoutPanel();
    readonly Label sub = new Label();
    readonly Button go;
    bool gone;

    AddonsWindow(Game g)
    {
        game = g;
        Text = "Add-ons for " + g.Name;
        ClientSize = new Size(520, 420);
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
        Controls.Add(
            new Label
            {
                Text = g.Name,
                Bounds = new Rectangle(20, 16, 480, 30),
                Font = Theme.Font(15, FontStyle.Bold),
                AutoEllipsis = true,
                UseMnemonic = false,
            }
        );
        sub.SetBounds(21, 48, 480, 36);
        sub.ForeColor = Color.Gainsboro;
        sub.Font = Theme.Font(9);
        sub.UseMnemonic = false;
        sub.Text = "Asking Epic which add-ons you own\u2026";
        Controls.Add(sub);
        list.SetBounds(20, 92, 484, 262);
        list.FlowDirection = FlowDirection.TopDown;
        list.WrapContents = false;
        list.AutoScroll = true;
        Controls.Add(list);
        go = Theme.FlatButton("Install", 130, 36);
        go.TextAlign = ContentAlignment.MiddleCenter;
        go.Padding = Padding.Empty;
        go.BackColor = Theme.Accent;
        go.Location = new Point(264, 370);
        go.Enabled = false;
        Controls.Add(go);
        var close = Theme.FlatButton("Close", 100, 36);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Location = new Point(402, 370);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        Controls.Add(close);
        go.Click += delegate
        {
            var l = list.Controls.OfType<CheckBox>().Where(c => c.Checked).Select(c => (EpicAddon)c.Tag).ToList();
            if (l.Count == 0)
                return;
            Installs.GetAddons(game, l);
            DialogResult = DialogResult.OK;
        };
        FormClosed += delegate
        {
            gone = true;
        };
        Shown += delegate
        {
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    List<EpicAddon> all = null;
                    string bad = null;
                    try
                    {
                        all = EpicAccount.Addons(game);
                    }
                    catch (Exception x)
                    {
                        bad = "Couldn\u2019t ask Epic: " + x.Message;
                    }
                    var here = Installs.AddonsIn(game.Folder);
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (!gone)
                                            Fill(all, here, bad);
                                    }
                                )
                            )
                    );
                }
            );
        };
    }

    void Fill(List<EpicAddon> all, List<EpicAddon> here, string bad)
    {
        if (bad != null)
        {
            sub.Text = bad;
            return;
        }
        var left = all.Where(a => !here.Any(h => h.App == a.App)).ToList();
        sub.Text =
            all.Count == 0
                ? "You don\u2019t own add-ons with files of their own for this game. Others work by themselves, there\u2019s nothing to download."
            : left.Count == 0 ? "They\u2019re all installed."
            : "Pick what to install. They\u2019re kept up to date with the game.";
        foreach (var a in here)
            list.Controls.Add(
                new Label
                {
                    Text = "\u2713  " + a.Name + "   (installed)",
                    Size = new Size(450, 26),
                    ForeColor = Color.FromArgb(70, 230, 140),
                    TextAlign = ContentAlignment.MiddleLeft,
                    UseMnemonic = false,
                    AutoEllipsis = true,
                }
            );
        foreach (var a in left)
        {
            var c = new CheckBox
            {
                Text = a.Name,
                Tag = a,
                Checked = true,
                Size = new Size(450, 26),
                UseMnemonic = false,
                AutoEllipsis = true,
            };
            c.CheckedChanged += delegate
            {
                go.Enabled = list.Controls.OfType<CheckBox>().Any(x => x.Checked);
            };
            list.Controls.Add(c);
        }
        go.Enabled = left.Count > 0;
    }

    public static bool Open(IWin32Window owner, Game g)
    {
        using (var f = new AddonsWindow(g))
            return f.ShowDialog(owner) == DialogResult.OK;
    }
}
