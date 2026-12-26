// Netbeast - built-in game: Breakout
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// --- Brick Breaker (paddle + ball + bricks) ---
class BreakoutGame : MiniGame
{
    float px,
        pw = 96,
        ph = 12;
    float bx,
        by,
        vx,
        vy,
        br = 7;
    int lives;
    bool left,
        right,
        won;
    readonly List<RectangleF> bricks = new List<RectangleF>();
    readonly List<Color> bcol = new List<Color>();

    public BreakoutGame()
    {
        loop.Interval = 16;
    }

    public override string Title
    {
        get { return "Brick Breaker"; }
    }
    public override string How
    {
        get { return "Move the paddle with the mouse or \u2190 \u2192. Clear every brick without dropping the ball."; }
    }

    protected override void Reset()
    {
        px = Width / 2f - pw / 2;
        lives = 3;
        score = 0;
        won = false;
        LaunchBall();
        BuildBricks();
    }

    void LaunchBall()
    {
        bx = Width / 2f;
        by = Height - 54;
        vx = 3.1f;
        vy = -3.7f;
    }

    void BuildBricks()
    {
        bricks.Clear();
        bcol.Clear();
        int cols = Math.Max(6, (Width - 40) / 66);
        float bw = (Width - 40f) / cols,
            bh = 24;
        Color[] rc =
        {
            Color.FromArgb(240, 95, 115),
            Color.FromArgb(240, 160, 70),
            Color.FromArgb(235, 205, 75),
            Color.FromArgb(120, 200, 120),
            Theme.Accent,
        };
        for (int r = 0; r < 5; r++)
        for (int c = 0; c < cols; c++)
        {
            bricks.Add(new RectangleF(20 + c * bw + 2, 46 + r * (bh + 6) + 2, bw - 4, bh - 4));
            bcol.Add(rc[r]);
        }
    }

    protected override void HandleKey(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A)
            left = true;
        if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D)
            right = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A)
            left = false;
        if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D)
            right = false;
        base.OnKeyUp(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (started && !over)
        {
            px = e.X - pw / 2;
            Clamp();
        }
        base.OnMouseMove(e);
    }

    void Clamp()
    {
        if (px < 10)
            px = 10;
        if (px > Width - 10 - pw)
            px = Width - 10 - pw;
    }

    protected override void Step()
    {
        if (left)
            px -= 7;
        if (right)
            px += 7;
        Clamp();
        bx += vx;
        by += vy;
        if (bx < br + 8)
        {
            bx = br + 8;
            vx = Math.Abs(vx);
        }
        if (bx > Width - br - 8)
        {
            bx = Width - br - 8;
            vx = -Math.Abs(vx);
        }
        if (by < br + 8)
        {
            by = br + 8;
            vy = Math.Abs(vy);
        }
        float py = Height - 30;
        if (vy > 0 && by + br >= py && by - br <= py + ph && bx >= px - br && bx <= px + pw + br)
        {
            vy = -Math.Abs(vy);
            float hit = (bx - (px + pw / 2)) / (pw / 2);
            vx = hit * 4.6f;
        }
        for (int i = 0; i < bricks.Count; i++)
        {
            if (new RectangleF(bx - br, by - br, br * 2, br * 2).IntersectsWith(bricks[i]))
            {
                bricks.RemoveAt(i);
                bcol.RemoveAt(i);
                score += 10;
                vy = -vy;
                break;
            }
        }
        if (by - br > Height)
        {
            lives--;
            if (lives <= 0)
            {
                GameOver();
                return;
            }
            LaunchBall();
        }
        if (bricks.Count == 0)
        {
            won = true;
            GameOver();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            for (int i = 0; i < bricks.Count; i++)
                using (var b = new SolidBrush(bcol[i]))
                    g.FillRectangle(b, bricks[i]);
            using (var pb = new SolidBrush(Theme.Accent))
                g.FillRectangle(pb, px, Height - 30, pw, ph);
            using (var bb = new SolidBrush(Color.White))
                g.FillEllipse(bb, bx - br, by - br, br * 2, br * 2);
            g.DrawString("Score: " + score, Theme.Font(11, FontStyle.Bold), Brushes.White, 12, 10);
            using (var sf = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString("Lives: " + lives, Theme.Font(11, FontStyle.Bold), Brushes.White, new RectangleF(0, 10, Width - 12, 20), sf);
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, won ? "You cleared it!" : "Game over", "Score " + score + "  \u2014  press Enter to play again");
    }
}
