// Netbeast - built-in game: asteroids
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// --- Asteroid Field (original drifting-rock shooter with wrap-around) ---
class AsteroidGame : MiniGame
{
    float x,
        y,
        ang,
        vx,
        vy;
    bool thrust,
        tl,
        tr;
    int fireCd,
        lives;
    bool won;
    readonly List<float[]> rocks = new List<float[]>();
    readonly List<float[]> shots = new List<float[]>();
    readonly Random rng = new Random();

    public AsteroidGame()
    {
        loop.Interval = 16;
    }

    public override string Title
    {
        get { return "Asteroid Field"; }
    }
    public override string How
    {
        get { return "\u2190 \u2192 rotate, \u2191 thrust, Space to shoot. Blast the rocks \u2014 big ones split in two."; }
    }

    protected override void Reset()
    {
        x = Width / 2f;
        y = Height / 2f;
        ang = -90;
        vx = vy = 0;
        lives = 3;
        score = 0;
        won = false;
        fireCd = 0;
        rocks.Clear();
        shots.Clear();
        for (int i = 0; i < 5; i++)
            SpawnRock(28, RandEdge());
    }

    PointF RandEdge()
    {
        double a = rng.NextDouble() * Math.PI * 2;
        return new PointF((float)(x + Math.Cos(a) * 230), (float)(y + Math.Sin(a) * 170));
    }

    void SpawnRock(float r, PointF p)
    {
        double a = rng.NextDouble() * Math.PI * 2;
        float sp = (float)(0.6 + rng.NextDouble() * 1.3);
        rocks.Add(new float[] { p.X, p.Y, (float)Math.Cos(a) * sp, (float)Math.Sin(a) * sp, r });
    }

    protected override void HandleKey(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A)
            tl = true;
        if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D)
            tr = true;
        if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W)
            thrust = true;
        if (e.KeyCode == Keys.Space && fireCd <= 0)
        {
            double r = ang * Math.PI / 180;
            shots.Add(new float[] { x, y, (float)Math.Cos(r) * 7 + vx, (float)Math.Sin(r) * 7 + vy, 60 });
            fireCd = 10;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A)
            tl = false;
        if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D)
            tr = false;
        if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W)
            thrust = false;
        base.OnKeyUp(e);
    }

    float Wrap(float v, float max)
    {
        if (v < 0)
            v += max;
        if (v > max)
            v -= max;
        return v;
    }

    protected override void Step()
    {
        if (fireCd > 0)
            fireCd--;
        if (tl)
            ang -= 5;
        if (tr)
            ang += 5;
        if (thrust)
        {
            double r = ang * Math.PI / 180;
            vx += (float)Math.Cos(r) * 0.18f;
            vy += (float)Math.Sin(r) * 0.18f;
        }
        vx *= 0.99f;
        vy *= 0.99f;
        x = Wrap(x + vx, Width);
        y = Wrap(y + vy, Height);
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s[0] = Wrap(s[0] + s[2], Width);
            s[1] = Wrap(s[1] + s[3], Height);
            s[4] -= 1;
            if (s[4] <= 0)
                shots.RemoveAt(i);
        }
        for (int i = 0; i < rocks.Count; i++)
        {
            var rk = rocks[i];
            rk[0] = Wrap(rk[0] + rk[2], Width);
            rk[1] = Wrap(rk[1] + rk[3], Height);
        }
        for (int i = rocks.Count - 1; i >= 0; i--)
        for (int j = shots.Count - 1; j >= 0; j--)
        {
            float dx = rocks[i][0] - shots[j][0],
                dy = rocks[i][1] - shots[j][1];
            if (dx * dx + dy * dy < rocks[i][4] * rocks[i][4])
            {
                float rr = rocks[i][4];
                var pp = new PointF(rocks[i][0], rocks[i][1]);
                rocks.RemoveAt(i);
                shots.RemoveAt(j);
                score += 20;
                if (rr > 16)
                {
                    SpawnRock(rr * 0.55f, pp);
                    SpawnRock(rr * 0.55f, pp);
                }
                break;
            }
        }
        for (int i = 0; i < rocks.Count; i++)
        {
            float dx = rocks[i][0] - x,
                dy = rocks[i][1] - y;
            if (dx * dx + dy * dy < (rocks[i][4] + 8) * (rocks[i][4] + 8))
            {
                lives--;
                if (lives <= 0)
                {
                    GameOver();
                    return;
                }
                x = Width / 2f;
                y = Height / 2f;
                vx = vy = 0;
                break;
            }
        }
        if (rocks.Count == 0)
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
            using (var rp = new Pen(Color.FromArgb(180, 190, 210), 2))
                foreach (var rk in rocks)
                    g.DrawEllipse(rp, rk[0] - rk[4], rk[1] - rk[4], rk[4] * 2, rk[4] * 2);
            using (var sp = new SolidBrush(Color.White))
                foreach (var s in shots)
                    g.FillEllipse(sp, s[0] - 2, s[1] - 2, 4, 4);
            double r = ang * Math.PI / 180;
            var nose = new PointF(x + (float)Math.Cos(r) * 14, y + (float)Math.Sin(r) * 14);
            var l = new PointF(x + (float)Math.Cos(r + 2.5) * 11, y + (float)Math.Sin(r + 2.5) * 11);
            var rt = new PointF(x + (float)Math.Cos(r - 2.5) * 11, y + (float)Math.Sin(r - 2.5) * 11);
            using (var pb = new Pen(Theme.Accent, 2))
                g.DrawPolygon(pb, new[] { nose, l, rt });
            g.DrawString("Score: " + score + "     Lives: " + lives, Theme.Font(11, FontStyle.Bold), Brushes.White, 10, 8);
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, won ? "Field cleared!" : "Game over", "Score " + score + "  \u2014  press Enter to play again");
    }
}
