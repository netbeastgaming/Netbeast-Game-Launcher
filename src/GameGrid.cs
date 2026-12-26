// Netbeast - the grid the games are in, with snow and fireworks on holidays
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

class GameGrid : FlowLayoutPanel
{
    public GameGrid()
    {
        Dock = DockStyle.Fill;
        Padding = new Padding(13, 4, 13, 10);
        DoubleBuffered = true;
        HorizontalScroll.Maximum = 0;
        HorizontalScroll.Visible = false;
        HorizontalScroll.Enabled = false;
        AutoScroll = true; // up and down only
        Resize += delegate
        {
            FitRows();
            if (flakes != null)
            {
                int w = Math.Max(1, ClientSize.Width);
                for (int i = 0; i < flakes.Length; i++)
                    if (flakes[i].X > w)
                        flakes[i].X = (float)snowRnd.NextDouble() * w;
            }
        }; // keep snow within a resized grid
        ControlAdded += (o, e) =>
        {
            var t = e.Control as GameTile;
            if (t != null)
            {
                if (t.Row)
                    t.Width = RowWidth;
                else
                    t.Size = CoverSize;
            }
        };
        snowTimer = new System.Windows.Forms.Timer { Interval = 40 }; // snow or fireworks behind the covers, in their season
        snowTimer.Tick += delegate
        {
            int show = Season();
            if (show != shown)
            {
                shown = show;
                foreach (Control c in Controls)
                {
                    var t = c as GameTile;
                    if (t != null)
                        t.SparkFrame(null);
                }
                Invalidate();
            } // (the last of the snow goes when its days are over)
            bool falling = show != 0 && Showing(); // rests while nobody can see it (tray, minimized, a game over it) and outside the holidays
            // moved by the clock, so it falls evenly however busy the PC is; drawn a little less often beside a running game
            int want =
                !falling ? 500
                : PlayTracker.Current != null ? 46
                : 31;
            if (snowTimer.Interval != want)
                snowTimer.Interval = want;
            double now = snowClock.Elapsed.TotalSeconds,
                gone = snowAt > 0 ? Math.Min(0.15, now - snowAt) : 0.04;
            snowAt = falling ? now : 0;
            if (!falling)
                return;
            if (show == 1)
                Step((float)(gone / 0.04 * SnowSpeed));
            else
            {
                if (fireworks == null || fireworks.July != (show == 3))
                {
                    if (fireworks != null)
                        fireworks.Dispose();
                    fireworks = new Fireworks(show == 3);
                }
                fireworks.Step((float)gone, ClientSize.Width, ClientSize.Height, NewYearJustBegan);
                foreach (Control c in Controls)
                {
                    var t = c as GameTile;
                    if (t != null && t.Visible && t.Bottom > 0 && t.Top < ClientSize.Height)
                        t.SparkFrame(fireworks);
                }
            }
            Invalidate();
        };
        snowTimer.Start();
        Disposed += delegate
        {
            snowTimer.Dispose();
            if (fireworks != null)
                fireworks.Dispose();
        };
    }

    // ---------- holiday snow and New Year's fireworks ----------
    public bool Covered; // Discord or Steam chat is over the games

    bool Showing()
    {
        if (Covered || CouchWindow.IsOpen || PlayTracker.Resting)
            return false;
        var f = Visible ? FindForm() : null;
        return f != null && f.Visible && f.WindowState != FormWindowState.Minimized && (PlayTracker.Current == null || !GameOver(f));
    }

    // the game fills the screen Netbeast is on (looked at once a second)
    bool gameOver;
    int gameOverAt = Environment.TickCount - 2000;

    bool GameOver(Form f)
    {
        if (Environment.TickCount - gameOverAt > 1000)
        {
            gameOverAt = Environment.TickCount;
            gameOver = LaunchNotice.Hidden(f);
        }
        return gameOver;
    }

    const double SnowSpeed = 1.8;
    readonly Stopwatch snowClock = Stopwatch.StartNew();
    double snowAt;

    struct Flake
    {
        public float X,
            Y,
            R,
            Speed,
            Drift,
            Phase;
    }

    Flake[] flakes;
    readonly System.Windows.Forms.Timer snowTimer;
    static readonly Random snowRnd = new Random();
    Fireworks fireworks;
    int shown;

    // 1: snow, December 20th to Christmas Day. 2: fireworks, New Year's Eve and New Year's Day. 3: fireworks in red, white and blue, the 4th of July. 0: none. Only while holiday themes are on.
    static int Season()
    {
        var test = Environment.GetEnvironmentVariable("NB_SNOW");
        if (test == "1")
            return 1;
        if (test == "2")
            return 2;
        if (test == "3")
            return 3;
        return Settings.HolidayThemes ? SeasonOn(DateTime.Today) : 0;
    }

    internal static int SeasonOn(DateTime d)
    {
        return d.Month == 12 && d.Day >= 20 && d.Day <= 25 ? 1
            : (d.Month == 12 && d.Day == 31) || (d.Month == 1 && d.Day == 1) ? 2
            : d.Month == 7 && d.Day == 4 ? 3
            : 0;
    }

    static bool NewYearJustBegan
    {
        get
        {
            var n = DateTime.Now;
            return n.Month == 1 && n.Day == 1 && n.Hour == 0 && n.Minute < 3;
        }
    } // midnight: a lot more of them

    Flake NewFlake(bool anywhere)
    {
        int w = Math.Max(1, ClientSize.Width),
            ht = Math.Max(1, ClientSize.Height);
        return new Flake
        {
            X = (float)snowRnd.NextDouble() * w,
            Y = anywhere ? (float)snowRnd.NextDouble() * ht : -6,
            R = 1.5f + (float)snowRnd.NextDouble() * 2.6f,
            Speed = 1.6f + (float)snowRnd.NextDouble() * 3.0f,
            Drift = ((float)snowRnd.NextDouble() - 0.5f) * 0.6f,
            Phase = (float)snowRnd.NextDouble() * 6.28f,
        };
    }

    void Step(float by)
    {
        if (ClientSize.Width < 60 || ClientSize.Height < 60)
            return; // wait until the grid is laid out, so flakes spread across the real width
        if (flakes == null)
        {
            flakes = new Flake[320];
            for (int i = 0; i < flakes.Length; i++)
                flakes[i] = NewFlake(true);
        }
        int ht = ClientSize.Height;
        for (int i = 0; i < flakes.Length; i++)
        {
            flakes[i].Y += flakes[i].Speed * by;
            flakes[i].Phase += 0.05f * by;
            flakes[i].X += (flakes[i].Drift + (float)Math.Sin(flakes[i].Phase) * 0.4f) * by;
            if (flakes[i].Y > ht + 6)
                flakes[i] = NewFlake(false);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        int show = Season();
        var g = e.Graphics;
        if (show >= 2 && fireworks != null)
        {
            fireworks.Draw(g, e.ClipRectangle);
            return;
        }
        if (show != 1 || flakes == null)
            return;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            foreach (var f in flakes)
                g.FillEllipse(b, f.X - f.R, f.Y - f.R, f.R * 2, f.R * 2);
    }

    // list rows stretch across the whole width (leaving room for the scroll bar)
    int RowWidth
    {
        get { return Math.Max(300, Width - Padding.Horizontal - 18 - SystemInformation.VerticalScrollBarWidth); }
    }

    // covers grow or shrink a little so a row of them always fills the width
    Size CoverSize
    {
        get
        {
            const int gap = 18;
            int room = Math.Max(Library.CoverW + gap, Width - Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 2);
            int n = Math.Max(1, (int)Math.Round(room / (double)(Library.CoverW + gap)));
            int w = Math.Min(Library.CoverW + 60, room / n - gap);
            return new Size(w, w * Library.CoverH / Library.CoverW);
        }
    }

    public void FitRows()
    {
        int w = RowWidth;
        var cover = CoverSize;
        SuspendLayout();
        foreach (Control c in Controls)
        {
            var t = c as GameTile;
            if (t == null)
                continue;
            if (t.Row)
            {
                if (t.Width != w)
                    t.Width = w;
            }
            else if (t.Size != cover)
                t.Size = cover;
        }
        ResumeLayout();
    }

    public void Repaint(Game g)
    {
        if (InvokeRequired)
        {
            BeginInvoke((Action)(() => Repaint(g)));
            return;
        }
        foreach (Control c in Controls)
        {
            var t = c as GameTile;
            if (t != null && t.Game == g)
                t.Invalidate();
        }
    }
}
