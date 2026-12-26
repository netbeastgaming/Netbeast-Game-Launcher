// Netbeast - built-in game: the space shooter
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// --- Star Defender (original fixed-screen alien shooter) ---
class ShooterGame : MiniGame
{
    float shipX,
        shipW = 46;
    readonly List<RectangleF> aliens = new List<RectangleF>();
    readonly List<PointF> shots = new List<PointF>();
    readonly List<PointF> bombs = new List<PointF>();
    float adx;
    int lives,
        fireCd,
        tick;
    bool left,
        right,
        won;
    readonly Random rng = new Random();

    public ShooterGame()
    {
        loop.Interval = 16;
    }

    public override string Title
    {
        get { return "Star Defender"; }
    }
    public override string How
    {
        get { return "\u2190 \u2192 (or A/D) to move, Space to fire. Clear the aliens before they reach you."; }
    }

    protected override void Reset()
    {
        shipX = Width / 2f;
        lives = 3;
        score = 0;
        adx = 1.1f;
        won = false;
        fireCd = 0;
        tick = 0;
        aliens.Clear();
        shots.Clear();
        bombs.Clear();
        int cols = 8,
            rows = 4;
        float aw = 34,
            ah = 22,
            gap = 14;
        float startX = (Width - (cols * (aw + gap) - gap)) / 2f;
        for (int r = 0; r < rows; r++)
        for (int c = 0; c < cols; c++)
            aliens.Add(new RectangleF(startX + c * (aw + gap), 50 + r * (ah + gap), aw, ah));
    }

    protected override void HandleKey(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A)
            left = true;
        if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D)
            right = true;
        if (e.KeyCode == Keys.Space && fireCd <= 0)
        {
            shots.Add(new PointF(shipX, Height - 42));
            fireCd = 12;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A)
            left = false;
        if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D)
            right = false;
        base.OnKeyUp(e);
    }

    protected override void Step()
    {
        tick++;
        if (fireCd > 0)
            fireCd--;
        if (left)
            shipX -= 6;
        if (right)
            shipX += 6;
        if (shipX < shipW / 2 + 6)
            shipX = shipW / 2 + 6;
        if (shipX > Width - shipW / 2 - 6)
            shipX = Width - shipW / 2 - 6;
        float minx = 1e9f,
            maxx = -1e9f;
        for (int i = 0; i < aliens.Count; i++)
        {
            var a = aliens[i];
            a.X += adx;
            aliens[i] = a;
            if (a.X < minx)
                minx = a.X;
            if (a.X + a.Width > maxx)
                maxx = a.X + a.Width;
        }
        if (aliens.Count > 0 && (minx < 10 || maxx > Width - 10))
        {
            adx = -adx;
            for (int i = 0; i < aliens.Count; i++)
            {
                var a = aliens[i];
                a.Y += 18;
                a.X += adx;
                aliens[i] = a;
                if (a.Y + a.Height >= Height - 44)
                {
                    GameOver();
                    return;
                }
            }
        }
        if (aliens.Count > 0 && tick % 45 == 0)
        {
            var a = aliens[rng.Next(aliens.Count)];
            bombs.Add(new PointF(a.X + a.Width / 2, a.Y + a.Height));
        }
        for (int i = bombs.Count - 1; i >= 0; i--)
        {
            var b = bombs[i];
            b.Y += 5;
            bombs[i] = b;
            if (b.Y > Height)
                bombs.RemoveAt(i);
            else if (Math.Abs(b.X - shipX) < shipW / 2 && b.Y > Height - 44)
            {
                bombs.RemoveAt(i);
                lives--;
                if (lives <= 0)
                {
                    GameOver();
                    return;
                }
            }
        }
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s.Y -= 9;
            shots[i] = s;
            if (s.Y < 0)
            {
                shots.RemoveAt(i);
                continue;
            }
            for (int j = 0; j < aliens.Count; j++)
                if (aliens[j].Contains(s.X, s.Y))
                {
                    aliens.RemoveAt(j);
                    shots.RemoveAt(i);
                    score += 20;
                    break;
                }
        }
        if (aliens.Count == 0)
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
            using (var ab = new SolidBrush(Color.FromArgb(120, 200, 150)))
                foreach (var a in aliens)
                    g.FillRectangle(ab, a);
            using (var sb = new SolidBrush(Color.White))
                foreach (var s in shots)
                    g.FillRectangle(sb, s.X - 1.5f, s.Y - 6, 3, 10);
            using (var bb = new SolidBrush(Color.FromArgb(240, 120, 120)))
                foreach (var b in bombs)
                    g.FillRectangle(bb, b.X - 1.5f, b.Y, 3, 9);
            using (var pb = new SolidBrush(Theme.Accent))
                g.FillPolygon(
                    pb,
                    new[]
                    {
                        new PointF(shipX, Height - 44),
                        new PointF(shipX - shipW / 2, Height - 28),
                        new PointF(shipX + shipW / 2, Height - 28),
                    }
                );
            g.DrawString("Score: " + score + "     Lives: " + lives, Theme.Font(11, FontStyle.Bold), Brushes.White, 10, 8);
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, won ? "Wave cleared!" : "Game over", "Score " + score + "  \u2014  press Enter to play again");
    }
}
