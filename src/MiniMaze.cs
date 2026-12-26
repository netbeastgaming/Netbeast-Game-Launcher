// Netbeast - built-in game: the maze
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// --- Maze Muncher (original maze dot-eater; eat the pips, dodge the chasers) ---
class MazeGame : MiniGame
{
    static readonly string[] Map =
    {
        "###################",
        "#........#........#",
        "#.##.##.....##.##.#",
        "#.................#",
        "#.##.#.#####.#.##.#",
        "#....#...#...#....#",
        "####.###.#.###.####",
        "#......#...#......#",
        "####.#.#####.#.####",
        "#....#.......#....#",
        "#.##.###.#.###.##.#",
        "#.................#",
        "#.##.##.....##.##.#",
        "#........#........#",
        "###################",
    };
    int cols,
        rows,
        cell,
        ox,
        oy,
        lives,
        tick;
    bool[,] wall,
        pip;
    int pips;
    bool won;
    Point pl,
        plDir,
        plNext,
        plStart;
    readonly List<Point> bots = new List<Point>();
    readonly List<Point> bdir = new List<Point>();
    readonly List<Point> botStart = new List<Point>();
    readonly Random rng = new Random();
    static readonly Point[] Dirs = { new Point(1, 0), new Point(-1, 0), new Point(0, 1), new Point(0, -1) };
    readonly Color[] botColors = { Color.FromArgb(240, 95, 115), Color.FromArgb(240, 170, 70), Color.FromArgb(90, 200, 150) };

    public MazeGame()
    {
        loop.Interval = 150;
    }

    public override string Title
    {
        get { return "Maze Muncher"; }
    }
    public override string How
    {
        get { return "Arrow keys (or WASD) to move. Eat every pip and don't get caught by the chasers."; }
    }

    protected override void Reset()
    {
        rows = Map.Length;
        cols = Map[0].Length;
        wall = new bool[cols, rows];
        pip = new bool[cols, rows];
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < cols; x++)
            wall[x, y] = Map[y][x] == '#';
        plStart = new Point(cols / 2, rows - 2);
        if (wall[plStart.X, plStart.Y])
            for (int y = rows - 2; y >= 1; y--)
            {
                bool f = false;
                for (int x = 1; x < cols - 1; x++)
                    if (!wall[x, y])
                    {
                        plStart = new Point(x, y);
                        f = true;
                        break;
                    }
                if (f)
                    break;
            }
        var reach = new bool[cols, rows];
        var q = new Queue<Point>();
        q.Enqueue(plStart);
        reach[plStart.X, plStart.Y] = true;
        while (q.Count > 0)
        {
            var p = q.Dequeue();
            foreach (var d in Dirs)
            {
                int nx = p.X + d.X,
                    ny = p.Y + d.Y;
                if (nx >= 0 && ny >= 0 && nx < cols && ny < rows && !wall[nx, ny] && !reach[nx, ny])
                {
                    reach[nx, ny] = true;
                    q.Enqueue(new Point(nx, ny));
                }
            }
        }
        pips = 0;
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < cols; x++)
            if (reach[x, y] && !(x == plStart.X && y == plStart.Y))
            {
                pip[x, y] = true;
                pips++;
            }
        pl = plStart;
        plDir = new Point(0, 0);
        plNext = plDir;
        bots.Clear();
        bdir.Clear();
        botStart.Clear();
        var cand = new List<Point>();
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < cols; x++)
            if (reach[x, y] && Dist(new Point(x, y), plStart) > (cols + rows) / 3)
                cand.Add(new Point(x, y));
        for (int i = 0; i < 3; i++)
        {
            Point b = cand.Count > 0 ? cand[rng.Next(cand.Count)] : plStart;
            bots.Add(b);
            botStart.Add(b);
            bdir.Add(new Point(0, 0));
        }
        lives = 3;
        score = 0;
        tick = 0;
        won = false;
    }

    static int Dist(Point a, Point b)
    {
        return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
    }

    bool Free(int x, int y)
    {
        return x >= 0 && y >= 0 && x < cols && y < rows && !wall[x, y];
    }

    protected override void HandleKey(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A)
            plNext = new Point(-1, 0);
        else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D)
            plNext = new Point(1, 0);
        else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W)
            plNext = new Point(0, -1);
        else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.S)
            plNext = new Point(0, 1);
    }

    protected override void Step()
    {
        tick++;
        if (Free(pl.X + plNext.X, pl.Y + plNext.Y))
            plDir = plNext;
        if (Free(pl.X + plDir.X, pl.Y + plDir.Y))
        {
            pl = new Point(pl.X + plDir.X, pl.Y + plDir.Y);
            if (pip[pl.X, pl.Y])
            {
                pip[pl.X, pl.Y] = false;
                pips--;
                score += 10;
            }
        }
        if (Caught())
        {
            Hit();
            return;
        }
        if (tick % 2 == 0)
        {
            for (int i = 0; i < bots.Count; i++)
            {
                var b = bots[i];
                var best = bdir[i];
                int bestD = int.MaxValue;
                var opts = new List<Point>();
                foreach (var d in Dirs)
                {
                    if (d.X == -bdir[i].X && d.Y == -bdir[i].Y)
                        continue;
                    if (Free(b.X + d.X, b.Y + d.Y))
                        opts.Add(d);
                }
                if (opts.Count == 0)
                    foreach (var d in Dirs)
                        if (Free(b.X + d.X, b.Y + d.Y))
                            opts.Add(d);
                if (opts.Count > 0)
                {
                    if (rng.NextDouble() < 0.72)
                    {
                        foreach (var d in opts)
                        {
                            int dd = Dist(new Point(b.X + d.X, b.Y + d.Y), pl);
                            if (dd < bestD)
                            {
                                bestD = dd;
                                best = d;
                            }
                        }
                    }
                    else
                        best = opts[rng.Next(opts.Count)];
                    bdir[i] = best;
                    bots[i] = new Point(b.X + best.X, b.Y + best.Y);
                }
            }
        }
        if (Caught())
        {
            Hit();
            return;
        }
        if (pips <= 0)
        {
            won = true;
            GameOver();
        }
    }

    bool Caught()
    {
        foreach (var b in bots)
            if (b == pl)
                return true;
        return false;
    }

    void Hit()
    {
        lives--;
        if (lives <= 0)
        {
            GameOver();
            return;
        }
        pl = plStart;
        plDir = new Point(0, 0);
        plNext = plDir;
        for (int i = 0; i < bots.Count; i++)
        {
            bots[i] = botStart[i];
            bdir[i] = new Point(0, 0);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            cell = Math.Min((Width - 20) / cols, (Height - 44) / rows);
            if (cell < 6)
                cell = 6;
            ox = (Width - cell * cols) / 2;
            oy = (Height - cell * rows) / 2 + 10;
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                if (wall[x, y])
                {
                    using (var wb = new SolidBrush(Color.FromArgb(44, 48, 86)))
                        g.FillRectangle(wb, ox + x * cell, oy + y * cell, cell, cell);
                }
                else if (pip[x, y])
                {
                    using (var pb = new SolidBrush(Color.FromArgb(235, 220, 140)))
                        g.FillEllipse(pb, ox + x * cell + cell / 2 - 2, oy + y * cell + cell / 2 - 2, 4, 4);
                }
            }
            using (var p2 = new SolidBrush(Theme.Accent))
                g.FillEllipse(p2, ox + pl.X * cell + 2, oy + pl.Y * cell + 2, cell - 4, cell - 4);
            for (int i = 0; i < bots.Count; i++)
                using (var bb = new SolidBrush(botColors[i % botColors.Length]))
                    g.FillEllipse(bb, ox + bots[i].X * cell + 2, oy + bots[i].Y * cell + 2, cell - 4, cell - 4);
            g.DrawString("Score: " + score + "     Lives: " + lives, Theme.Font(11, FontStyle.Bold), Brushes.White, 10, 6);
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, won ? "Maze cleared!" : "Caught!", "Score " + score + "  \u2014  press Enter to play again");
    }
}
