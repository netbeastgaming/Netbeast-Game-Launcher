// Netbeast - built-in game: sliding numbers
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// --- Twos (slide and merge matching tiles) ---
class TwosGame : MiniGame
{
    readonly int[,] grid = new int[4, 4];
    readonly Random rng = new Random();

    public TwosGame()
    {
        loop.Interval = 1000000;
    }

    public override string Title
    {
        get { return "Twos"; }
    }
    public override string How
    {
        get { return "Arrow keys (or WASD) slide the tiles; matching tiles merge and double. Get a high score!"; }
    }

    protected override void Reset()
    {
        Array.Clear(grid, 0, grid.Length);
        score = 0;
        Spawn();
        Spawn();
    }

    protected override void Step() { }

    void Spawn()
    {
        var free = new List<Point>();
        for (int x = 0; x < 4; x++)
        for (int y = 0; y < 4; y++)
            if (grid[x, y] == 0)
                free.Add(new Point(x, y));
        if (free.Count == 0)
            return;
        var p = free[rng.Next(free.Count)];
        grid[p.X, p.Y] = rng.NextDouble() < 0.1 ? 4 : 2;
    }

    new bool Move(int dx, int dy)
    {
        bool changed = false;
        var merged = new bool[4, 4];
        int[] order = { 0, 1, 2, 3 };
        int[] rev = { 3, 2, 1, 0 };
        int[] xs = dx > 0 ? rev : order;
        int[] ys = dy > 0 ? rev : order;
        for (int yi = 0; yi < 4; yi++)
        for (int xi = 0; xi < 4; xi++)
        {
            int x = xs[xi],
                y = ys[yi];
            if (grid[x, y] == 0)
                continue;
            int nx = x,
                ny = y;
            while (true)
            {
                int tx = nx + dx,
                    ty = ny + dy;
                if (tx < 0 || ty < 0 || tx > 3 || ty > 3)
                    break;
                if (grid[tx, ty] == 0)
                {
                    grid[tx, ty] = grid[nx, ny];
                    grid[nx, ny] = 0;
                    nx = tx;
                    ny = ty;
                    changed = true;
                }
                else if (grid[tx, ty] == grid[nx, ny] && !merged[tx, ty] && !merged[nx, ny])
                {
                    grid[tx, ty] *= 2;
                    score += grid[tx, ty];
                    grid[nx, ny] = 0;
                    merged[tx, ty] = true;
                    changed = true;
                    break;
                }
                else
                    break;
            }
        }
        return changed;
    }

    bool CanMove()
    {
        for (int x = 0; x < 4; x++)
        for (int y = 0; y < 4; y++)
        {
            if (grid[x, y] == 0)
                return true;
            if (x < 3 && grid[x, y] == grid[x + 1, y])
                return true;
            if (y < 3 && grid[x, y] == grid[x, y + 1])
                return true;
        }
        return false;
    }

    protected override void HandleKey(KeyEventArgs e)
    {
        bool m = false;
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A)
            m = Move(-1, 0);
        else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D)
            m = Move(1, 0);
        else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W)
            m = Move(0, -1);
        else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.S)
            m = Move(0, 1);
        if (m)
        {
            Spawn();
            if (!CanMove())
                GameOver();
            Invalidate();
        }
    }

    static Color TileColor(int v)
    {
        switch (v)
        {
            case 2:
                return Color.FromArgb(58, 62, 84);
            case 4:
                return Color.FromArgb(72, 78, 116);
            case 8:
                return Color.FromArgb(92, 92, 190);
            case 16:
                return Color.FromArgb(122, 92, 232);
            case 32:
                return Color.FromArgb(152, 90, 222);
            case 64:
                return Color.FromArgb(190, 92, 198);
            case 128:
                return Color.FromArgb(232, 150, 70);
            case 256:
                return Color.FromArgb(236, 176, 60);
            case 512:
                return Color.FromArgb(240, 200, 60);
            case 1024:
                return Color.FromArgb(240, 214, 72);
            default:
                return Color.FromArgb(240, 226, 92);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            int size = Math.Min(Width, Height) - 70;
            if (size < 160)
                size = 160;
            int cell = size / 4;
            int ox = (Width - cell * 4) / 2,
                oy = (Height - cell * 4) / 2 + 14;
            using (var bg = new SolidBrush(Theme.Panel))
                g.FillRectangle(bg, ox - 6, oy - 6, cell * 4 + 12, cell * 4 + 12);
            for (int x = 0; x < 4; x++)
            for (int y = 0; y < 4; y++)
            {
                var cellRect = new Rectangle(ox + x * cell + 4, oy + y * cell + 4, cell - 8, cell - 8);
                int v = grid[x, y];
                using (var cb = new SolidBrush(v == 0 ? Color.FromArgb(40, 43, 58) : TileColor(v)))
                using (var path = Theme.Round(new RectangleF(cellRect.X, cellRect.Y, cellRect.Width, cellRect.Height), 8))
                    g.FillPath(cb, path);
                if (v != 0)
                {
                    var tf = Theme.Font(v >= 1024 ? 15 : 19, FontStyle.Bold);
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(v.ToString(), tf, v <= 4 ? Brushes.White : Brushes.Black, cellRect, sf);
                }
            }
            g.DrawString("Score: " + score, Theme.Font(12, FontStyle.Bold), Brushes.White, ox - 2, oy - 34 < 2 ? 4 : oy - 34);
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, "No moves left", "Score " + score + "  \u2014  press Enter to play again");
    }
}
