// Netbeast - built-in games: tic-tac-toe, memory, echo and flutter
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// --- Tic-Tac-Toe (you are X, vs a simple AI) ---
class TicTacToeGame : MiniGame
{
    readonly int[] b = new int[9];
    int cell,
        ox,
        oy,
        winner;
    bool draw;

    public TicTacToeGame()
    {
        loop.Interval = 1000000;
    }

    public override string Title
    {
        get { return "Tic-Tac-Toe"; }
    }
    public override string How
    {
        get { return "Click a square to place your X. Get three in a row before the computer does."; }
    }

    protected override void Reset()
    {
        for (int i = 0; i < 9; i++)
            b[i] = 0;
        winner = 0;
        draw = false;
        score = 0;
    }

    protected override void HandleKey(KeyEventArgs e) { }

    protected override void Step() { }

    static readonly int[][] Lines =
    {
        new[] { 0, 1, 2 },
        new[] { 3, 4, 5 },
        new[] { 6, 7, 8 },
        new[] { 0, 3, 6 },
        new[] { 1, 4, 7 },
        new[] { 2, 5, 8 },
        new[] { 0, 4, 8 },
        new[] { 2, 4, 6 },
    };

    int Win()
    {
        foreach (var l in Lines)
            if (b[l[0]] != 0 && b[l[0]] == b[l[1]] && b[l[1]] == b[l[2]])
                return b[l[0]];
        return 0;
    }

    bool Full()
    {
        for (int i = 0; i < 9; i++)
            if (b[i] == 0)
                return false;
        return true;
    }

    int FindWin(int who)
    {
        for (int i = 0; i < 9; i++)
            if (b[i] == 0)
            {
                b[i] = who;
                bool w = Win() == who;
                b[i] = 0;
                if (w)
                    return i;
            }
        return -1;
    }

    void AiMove()
    {
        int m = FindWin(2);
        if (m < 0)
            m = FindWin(1);
        if (m < 0 && b[4] == 0)
            m = 4;
        if (m < 0)
        {
            int[] pref = { 0, 2, 6, 8, 1, 3, 5, 7 };
            foreach (var p in pref)
                if (b[p] == 0)
                {
                    m = p;
                    break;
                }
        }
        if (m >= 0)
            b[m] = 2;
    }

    protected override void HandleClick(MouseEventArgs e)
    {
        if (winner != 0 || draw || cell <= 0)
            return;
        int gx = (e.X - ox) / cell,
            gy = (e.Y - oy) / cell;
        if (gx < 0 || gy < 0 || gx >= 3 || gy >= 3)
            return;
        int i = gy * 3 + gx;
        if (b[i] != 0)
            return;
        b[i] = 1;
        winner = Win();
        if (winner != 0 || Full())
        {
            Finish();
            return;
        }
        AiMove();
        winner = Win();
        if (winner != 0 || Full())
            Finish();
        Invalidate();
    }

    void Finish()
    {
        if (winner == 0 && Full())
            draw = true;
        if (winner == 1)
            score = 1;
        GameOver();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            int sz = Math.Min(Width, Height) - 80;
            if (sz < 150)
                sz = 150;
            cell = sz / 3;
            ox = (Width - cell * 3) / 2;
            oy = (Height - cell * 3) / 2 + 6;
            using (var bg = new SolidBrush(Theme.Panel))
                g.FillRectangle(bg, ox - 6, oy - 6, cell * 3 + 12, cell * 3 + 12);
            using (var gp = new Pen(Color.FromArgb(70, 74, 100), 3))
                for (int i = 1; i < 3; i++)
                {
                    g.DrawLine(gp, ox + i * cell, oy, ox + i * cell, oy + cell * 3);
                    g.DrawLine(gp, ox, oy + i * cell, ox + cell * 3, oy + i * cell);
                }
            for (int i = 0; i < 9; i++)
            {
                int x = i % 3,
                    y = i / 3;
                var r = new Rectangle(ox + x * cell, oy + y * cell, cell, cell);
                if (b[i] == 1)
                {
                    using (var p = new Pen(Theme.Accent, 6))
                    {
                        g.DrawLine(p, r.X + cell * 0.25f, r.Y + cell * 0.25f, r.Right - cell * 0.25f, r.Bottom - cell * 0.25f);
                        g.DrawLine(p, r.Right - cell * 0.25f, r.Y + cell * 0.25f, r.X + cell * 0.25f, r.Bottom - cell * 0.25f);
                    }
                }
                else if (b[i] == 2)
                {
                    using (var p = new Pen(Color.FromArgb(240, 170, 70), 6))
                        g.DrawEllipse(p, r.X + cell * 0.22f, r.Y + cell * 0.22f, cell * 0.56f, cell * 0.56f);
                }
            }
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(
                g,
                winner == 1 ? "You win!"
                    : winner == 2 ? "Computer wins"
                    : "Draw",
                "Press Enter to play again"
            );
    }
}

// --- Memory Match (flip cards to find pairs) ---
class MemoryGame : MiniGame
{
    readonly int[] val = new int[16];
    readonly bool[] shown = new bool[16];
    readonly bool[] done = new bool[16];
    int first = -1,
        second = -1,
        flipTimer,
        cell,
        ox,
        oy,
        moves,
        pairs;
    readonly Random rng = new Random();
    static readonly Color[] Pal =
    {
        Color.FromArgb(240, 95, 115),
        Color.FromArgb(240, 170, 70),
        Color.FromArgb(235, 215, 80),
        Color.FromArgb(120, 200, 120),
        Color.FromArgb(90, 180, 230),
        Theme.Accent,
        Color.FromArgb(220, 120, 210),
        Color.FromArgb(120, 210, 195),
    };

    public MemoryGame()
    {
        loop.Interval = 30;
    }

    public override string Title
    {
        get { return "Memory Match"; }
    }
    public override string How
    {
        get { return "Click two cards to flip them. Find all eight matching pairs in as few moves as you can."; }
    }

    protected override void Reset()
    {
        for (int i = 0; i < 16; i++)
        {
            val[i] = i / 2;
            shown[i] = false;
            done[i] = false;
        }
        for (int i = 15; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            int t = val[i];
            val[i] = val[j];
            val[j] = t;
        }
        first = second = -1;
        flipTimer = 0;
        moves = 0;
        pairs = 0;
        score = 0;
    }

    protected override void HandleKey(KeyEventArgs e) { }

    protected override void Step()
    {
        if (flipTimer > 0)
        {
            flipTimer--;
            if (flipTimer == 0)
            {
                if (val[first] != val[second])
                {
                    shown[first] = false;
                    shown[second] = false;
                }
                else
                {
                    done[first] = true;
                    done[second] = true;
                    pairs++;
                    score = pairs * 100;
                    if (pairs >= 8)
                    {
                        GameOver();
                    }
                }
                first = second = -1;
            }
        }
    }

    protected override void HandleClick(MouseEventArgs e)
    {
        if (flipTimer > 0 || cell <= 0)
            return;
        int gx = (e.X - ox) / cell,
            gy = (e.Y - oy) / cell;
        if (gx < 0 || gy < 0 || gx >= 4 || gy >= 4)
            return;
        int i = gy * 4 + gx;
        if (shown[i] || done[i])
            return;
        shown[i] = true;
        if (first < 0)
            first = i;
        else
        {
            second = i;
            moves++;
            flipTimer = 18;
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            int sz = Math.Min(Width, Height) - 70;
            if (sz < 200)
                sz = 200;
            cell = sz / 4;
            ox = (Width - cell * 4) / 2;
            oy = (Height - cell * 4) / 2 + 10;
            for (int i = 0; i < 16; i++)
            {
                int x = i % 4,
                    y = i / 4;
                var r = new RectangleF(ox + x * cell + 5, oy + y * cell + 5, cell - 10, cell - 10);
                bool face = shown[i] || done[i];
                using (var cb = new SolidBrush(face ? Pal[val[i]] : Theme.PanelHi))
                using (var path = Theme.Round(r, 8))
                    g.FillPath(cb, path);
                if (done[i])
                {
                    using (var ov = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                    using (var path = Theme.Round(r, 8))
                        g.FillPath(ov, path);
                }
                if (face)
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(
                            (char)('A' + val[i]) + "",
                            Theme.Font(cell / 3f, FontStyle.Bold),
                            Brushes.White,
                            new RectangleF(r.X, r.Y, r.Width, r.Height),
                            sf
                        );
            }
            g.DrawString(
                "Pairs: " + pairs + " / 8      Moves: " + moves,
                Theme.Font(11, FontStyle.Bold),
                Brushes.White,
                ox,
                oy - 28 < 2 ? 4 : oy - 28
            );
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, "All matched!", "Done in " + moves + " moves  \u2014  press Enter to play again");
    }
}

// --- Echo (repeat the growing sequence) ---
class EchoGame : MiniGame
{
    readonly List<int> seq = new List<int>();
    int inputIdx,
        phase,
        playIdx,
        playTimer,
        flash = -1,
        flashTimer;
    readonly Random rng = new Random();
    static readonly Color[] Pads =
    {
        Color.FromArgb(230, 90, 100),
        Color.FromArgb(120, 200, 130),
        Color.FromArgb(90, 170, 230),
        Color.FromArgb(235, 200, 80),
    };

    public EchoGame()
    {
        loop.Interval = 60;
    }

    public override string Title
    {
        get { return "Echo"; }
    }
    public override string How
    {
        get { return "Watch the pattern, then click the pads back in the same order. It grows each round."; }
    }

    protected override void Reset()
    {
        seq.Clear();
        score = 0;
        seq.Add(rng.Next(4));
        StartPlayback();
    }

    void StartPlayback()
    {
        phase = 0;
        playIdx = 0;
        playTimer = 10;
        flash = -1;
        inputIdx = 0;
    }

    protected override void HandleKey(KeyEventArgs e) { }

    protected override void Step()
    {
        if (phase == 0)
        {
            playTimer--;
            if (playTimer <= 0)
            {
                if (flash >= 0)
                {
                    flash = -1;
                    playTimer = 5;
                    if (playIdx >= seq.Count)
                        phase = 1;
                }
                else if (playIdx < seq.Count)
                {
                    flash = seq[playIdx];
                    playIdx++;
                    playTimer = 10;
                }
                else
                    phase = 1;
            }
        }
        else if (phase == 1 && flashTimer > 0)
        {
            flashTimer--;
            if (flashTimer == 0)
                flash = -1;
        }
    }

    protected override void HandleClick(MouseEventArgs e)
    {
        if (phase != 1)
            return;
        int pad = PadAt(e.X, e.Y);
        if (pad < 0)
            return;
        flash = pad;
        flashTimer = 6;
        if (pad == seq[inputIdx])
        {
            inputIdx++;
            if (inputIdx >= seq.Count)
            {
                score = seq.Count * 10;
                seq.Add(rng.Next(4));
                StartPlayback();
            }
        }
        else
            GameOver();
        Invalidate();
    }

    int PadAt(int mx, int my)
    {
        int sz = Math.Min(Width, Height) - 80;
        if (sz < 200)
            sz = 200;
        int ox = (Width - sz) / 2,
            oy = (Height - sz) / 2 + 10;
        if (mx < ox || my < oy || mx > ox + sz || my > oy + sz)
            return -1;
        int c = mx < ox + sz / 2 ? 0 : 1,
            r = my < oy + sz / 2 ? 0 : 1;
        return r * 2 + c;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            int sz = Math.Min(Width, Height) - 80;
            if (sz < 200)
                sz = 200;
            int ox = (Width - sz) / 2,
                oy = (Height - sz) / 2 + 10,
                h = sz / 2;
            for (int i = 0; i < 4; i++)
            {
                int c = i % 2,
                    r = i / 2;
                var rect = new RectangleF(ox + c * h + 4, oy + r * h + 4, h - 8, h - 8);
                var col = Pads[i];
                if (flash != i)
                    col = Color.FromArgb(90, col.R, col.G, col.B);
                using (var cb = new SolidBrush(col))
                using (var path = Theme.Round(rect, 12))
                    g.FillPath(cb, path);
            }
            g.DrawString(
                phase == 0 ? "Watch\u2026" : "Your turn",
                Theme.Font(12, FontStyle.Bold),
                Brushes.White,
                ox,
                oy - 30 < 2 ? 4 : oy - 30
            );
            using (var sf = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString(
                    "Round " + seq.Count,
                    Theme.Font(12, FontStyle.Bold),
                    Brushes.White,
                    new RectangleF(0, oy - 30 < 2 ? 4 : oy - 30, ox + sz, 22),
                    sf
                );
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, "Missed it!", "You reached round " + seq.Count + "  \u2014  press Enter to play again");
    }
}

// --- Flutter (one-button flyer through gaps) ---
class FlutterGame : MiniGame
{
    float by,
        bv;
    readonly List<float[]> pipes = new List<float[]>();
    float gap = 158,
        pipeW = 60,
        speed = 3.2f;
    int tick;
    readonly Random rng = new Random();

    public FlutterGame()
    {
        loop.Interval = 16;
    }

    public override string Title
    {
        get { return "Flutter"; }
    }
    public override string How
    {
        get { return "Click or press Space to flap. Fly through the gaps \u2014 don't hit a pipe or the ground."; }
    }

    protected override void Reset()
    {
        by = Height / 2f;
        bv = 0;
        pipes.Clear();
        tick = 0;
        score = 0;
    }

    void Flap()
    {
        bv = -7.0f;
    }

    protected override void HandleKey(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Up || e.KeyCode == Keys.W)
            Flap();
    }

    protected override void HandleClick(MouseEventArgs e)
    {
        Flap();
    }

    protected override void Step()
    {
        tick++;
        bv += 0.45f;
        by += bv;
        if (by > Height - 14 || by < 0)
        {
            GameOver();
            return;
        }
        if (tick % 92 == 0 || pipes.Count == 0)
        {
            float c = rng.Next(90, Math.Max(120, Height - 90 - (int)gap)) + gap / 2;
            pipes.Add(new float[] { Width, c, 0 });
        }
        float bx = Width * 0.28f;
        for (int i = pipes.Count - 1; i >= 0; i--)
        {
            pipes[i][0] -= speed;
            if (
                bx + 12 > pipes[i][0]
                && bx - 12 < pipes[i][0] + pipeW
                && (by - 12 < pipes[i][1] - gap / 2 || by + 12 > pipes[i][1] + gap / 2)
            )
            {
                GameOver();
                return;
            }
            if (pipes[i][2] == 0 && pipes[i][0] + pipeW < bx)
            {
                pipes[i][2] = 1;
                score += 1;
            }
            if (pipes[i][0] < -pipeW)
                pipes.RemoveAt(i);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            using (var pp = new SolidBrush(Color.FromArgb(110, 190, 120)))
                foreach (var p in pipes)
                {
                    g.FillRectangle(pp, p[0], 0, pipeW, p[1] - gap / 2);
                    g.FillRectangle(pp, p[0], p[1] + gap / 2, pipeW, Height - (p[1] + gap / 2) - 10);
                }
            using (var gr = new SolidBrush(Color.FromArgb(60, 64, 90)))
                g.FillRectangle(gr, 0, Height - 10, Width, 10);
            float bx = Width * 0.28f;
            using (var bb = new SolidBrush(Theme.Accent))
                g.FillEllipse(bb, bx - 13, by - 13, 26, 26);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString(score.ToString(), Theme.Font(22, FontStyle.Bold), Brushes.White, new RectangleF(0, 12, Width, 34), sf);
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, "Down you go", "Score " + score + "  \u2014  press Enter to play again");
    }
}
