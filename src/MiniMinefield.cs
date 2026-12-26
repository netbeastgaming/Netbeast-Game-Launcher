// Netbeast - built-in game: the minefield
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// --- Minefield (original minesweeper) ---
class MinefieldGame : MiniGame
{
    const int N = 10,
        Mines = 14;
    bool[,] mine,
        open,
        flag;
    int cell,
        ox,
        oy,
        opened;
    bool won,
        firstClick;
    readonly Random rng = new Random();

    public MinefieldGame()
    {
        loop.Interval = 1000000;
    }

    public override string Title
    {
        get { return "Minefield"; }
    }
    public override string How
    {
        get { return "Left-click reveals a cell, right-click flags a mine. Clear every safe cell to win."; }
    }

    protected override void Reset()
    {
        mine = new bool[N, N];
        open = new bool[N, N];
        flag = new bool[N, N];
        won = false;
        opened = 0;
        score = 0;
        firstClick = true;
        int placed = 0;
        while (placed < Mines)
        {
            int x = rng.Next(N),
                y = rng.Next(N);
            if (!mine[x, y])
            {
                mine[x, y] = true;
                placed++;
            }
        }
    }

    int Count(int x, int y)
    {
        int c = 0;
        for (int dx = -1; dx <= 1; dx++)
        for (int dy = -1; dy <= 1; dy++)
        {
            int nx = x + dx,
                ny = y + dy;
            if (nx >= 0 && ny >= 0 && nx < N && ny < N && mine[nx, ny])
                c++;
        }
        return c;
    }

    void Reveal(int x, int y)
    {
        if (x < 0 || y < 0 || x >= N || y >= N || open[x, y] || flag[x, y])
            return;
        open[x, y] = true;
        opened++;
        if (!mine[x, y] && Count(x, y) == 0)
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                Reveal(x + dx, y + dy);
    }

    protected override void HandleKey(KeyEventArgs e) { }

    protected override void Step() { }

    protected override void HandleClick(MouseEventArgs e)
    {
        if (cell <= 0)
            return;
        int gx = (e.X - ox) / cell,
            gy = (e.Y - oy) / cell;
        if (gx < 0 || gy < 0 || gx >= N || gy >= N)
            return;
        if (e.Button == MouseButtons.Right)
        {
            if (!open[gx, gy])
                flag[gx, gy] = !flag[gx, gy];
            Invalidate();
            return;
        }
        if (flag[gx, gy])
            return;
        if (firstClick)
        {
            firstClick = false;
            if (mine[gx, gy])
            {
                mine[gx, gy] = false;
                for (int t = 0; t < 10000; t++)
                {
                    int rx = rng.Next(N),
                        ry = rng.Next(N);
                    if (!mine[rx, ry] && !(rx == gx && ry == gy))
                    {
                        mine[rx, ry] = true;
                        break;
                    }
                }
            }
        }
        if (mine[gx, gy])
        {
            for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++)
                if (mine[x, y])
                    open[x, y] = true;
            GameOver();
            return;
        }
        Reveal(gx, gy);
        score = opened * 10;
        if (opened >= N * N - Mines)
        {
            won = true;
            GameOver();
        }
        Invalidate();
    }

    static Brush NumBrush(int c)
    {
        switch (c)
        {
            case 1:
                return Brushes.CornflowerBlue;
            case 2:
                return Brushes.MediumSeaGreen;
            case 3:
                return Brushes.IndianRed;
            case 4:
                return Brushes.MediumPurple;
            default:
                return Brushes.Goldenrod;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            cell = Math.Min((Width - 20) / N, (Height - 54) / N);
            if (cell < 14)
                cell = 14;
            ox = (Width - cell * N) / 2;
            oy = (Height - cell * N) / 2 + 12;
            for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++)
            {
                var r = new Rectangle(ox + x * cell + 1, oy + y * cell + 1, cell - 2, cell - 2);
                if (open[x, y])
                {
                    if (mine[x, y])
                    {
                        using (var mb = new SolidBrush(Color.FromArgb(200, 70, 80)))
                            g.FillRectangle(mb, r);
                        using (var cb = new SolidBrush(Color.Black))
                            g.FillEllipse(cb, r.X + cell / 2 - 4, r.Y + cell / 2 - 4, 8, 8);
                    }
                    else
                    {
                        using (var ob = new SolidBrush(Color.FromArgb(32, 34, 48)))
                            g.FillRectangle(ob, r);
                        int c = Count(x, y);
                        if (c > 0)
                            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                                g.DrawString(c.ToString(), Theme.Font(cell / 2.2f, FontStyle.Bold), NumBrush(c), r, sf);
                    }
                }
                else
                {
                    using (var cb = new SolidBrush(Theme.PanelHi))
                        g.FillRectangle(cb, r);
                    if (flag[x, y])
                        using (var fb = new SolidBrush(Color.FromArgb(240, 170, 70)))
                            g.FillRectangle(fb, r.X + cell / 3, r.Y + cell / 4, cell / 3, cell / 2);
                }
            }
            g.DrawString(
                "Mines: " + Mines + "      Cleared: " + opened,
                Theme.Font(11, FontStyle.Bold),
                Brushes.White,
                ox,
                oy - 28 < 2 ? 4 : oy - 28
            );
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(
                g,
                won ? "Cleared!" : "Boom!",
                (won ? "You cleared the field" : "You hit a mine") + "  \u2014  press Enter to play again"
            );
    }
}
