// Netbeast - built-in game: Snake
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// --- Serpent (grow-the-snake) ---
class SnakeGame : MiniGame
{
    const int Cell = 20;
    int cols,
        rows,
        ox,
        oy;
    readonly List<Point> snake = new List<Point>();
    Point dir,
        nextDir,
        food;
    readonly Random rng = new Random();

    public SnakeGame()
    {
        loop.Interval = 110;
    }

    public override string Title
    {
        get { return "Serpent"; }
    }
    public override string How
    {
        get { return "Arrow keys (or WASD) to steer. Eat the dots to grow; don't hit the walls or yourself."; }
    }

    protected override void Reset()
    {
        cols = Math.Max(8, (Width - 20) / Cell);
        rows = Math.Max(8, (Height - 20) / Cell);
        ox = (Width - cols * Cell) / 2;
        oy = (Height - rows * Cell) / 2;
        snake.Clear();
        int cx = cols / 2,
            cy = rows / 2;
        snake.Add(new Point(cx, cy));
        snake.Add(new Point(cx - 1, cy));
        snake.Add(new Point(cx - 2, cy));
        dir = new Point(1, 0);
        nextDir = dir;
        score = 0;
        PlaceFood();
    }

    void PlaceFood()
    {
        for (int i = 0; i < 2000; i++)
        {
            var p = new Point(rng.Next(cols), rng.Next(rows));
            if (!snake.Contains(p))
            {
                food = p;
                return;
            }
        }
    }

    protected override void HandleKey(KeyEventArgs e)
    {
        if ((e.KeyCode == Keys.Left || e.KeyCode == Keys.A) && dir.X == 0)
            nextDir = new Point(-1, 0);
        else if ((e.KeyCode == Keys.Right || e.KeyCode == Keys.D) && dir.X == 0)
            nextDir = new Point(1, 0);
        else if ((e.KeyCode == Keys.Up || e.KeyCode == Keys.W) && dir.Y == 0)
            nextDir = new Point(0, -1);
        else if ((e.KeyCode == Keys.Down || e.KeyCode == Keys.S) && dir.Y == 0)
            nextDir = new Point(0, 1);
    }

    protected override void Step()
    {
        dir = nextDir;
        var h = snake[0];
        var nh = new Point(h.X + dir.X, h.Y + dir.Y);
        if (nh.X < 0 || nh.Y < 0 || nh.X >= cols || nh.Y >= rows || snake.Contains(nh))
        {
            GameOver();
            return;
        }
        snake.Insert(0, nh);
        if (nh == food)
        {
            score += 10;
            PlaceFood();
        }
        else
            snake.RemoveAt(snake.Count - 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            using (var board = new SolidBrush(Theme.Panel))
                g.FillRectangle(board, ox, oy, cols * Cell, rows * Cell);
            using (var fb = new SolidBrush(Color.FromArgb(240, 95, 115)))
                g.FillEllipse(fb, ox + food.X * Cell + 3, oy + food.Y * Cell + 3, Cell - 6, Cell - 6);
            for (int i = 0; i < snake.Count; i++)
            {
                var col = i == 0 ? Theme.Accent : Color.FromArgb(96, 82, 200);
                using (var b = new SolidBrush(col))
                    g.FillRectangle(b, ox + snake[i].X * Cell + 1, oy + snake[i].Y * Cell + 1, Cell - 2, Cell - 2);
            }
            g.DrawString("Score: " + score, Theme.Font(11, FontStyle.Bold), Brushes.White, 10, 8);
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, "Game over", "Score " + score + "  \u2014  press Enter to play again");
    }
}
