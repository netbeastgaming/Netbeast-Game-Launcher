// Netbeast - built-in game: Pong
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// --- Paddle Duel (you vs a simple AI) ---
class PongGame : MiniGame
{
    float ly,
        ry,
        pw = 12,
        ph = 74;
    float bx,
        by,
        vx,
        vy,
        br = 8;
    int ls,
        rs;
    bool up,
        down;
    readonly Random rng = new Random();

    public PongGame()
    {
        loop.Interval = 16;
    }

    public override string Title
    {
        get { return "Paddle Duel"; }
    }
    public override string How
    {
        get { return "\u2191 \u2193 (or the mouse) move your paddle. First to 7 points wins."; }
    }

    protected override void Reset()
    {
        ly = ry = Height / 2f;
        ls = rs = 0;
        score = 0;
        LaunchBall(1);
    }

    void LaunchBall(int dir)
    {
        bx = Width / 2f;
        by = Height / 2f;
        vx = 4.2f * dir;
        vy = (float)(rng.NextDouble() * 4 - 2);
    }

    protected override void HandleKey(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W)
            up = true;
        if (e.KeyCode == Keys.Down || e.KeyCode == Keys.S)
            down = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W)
            up = false;
        if (e.KeyCode == Keys.Down || e.KeyCode == Keys.S)
            down = false;
        base.OnKeyUp(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (started && !over)
        {
            ly = e.Y;
            ClampPaddle(ref ly);
        }
        base.OnMouseMove(e);
    }

    void ClampPaddle(ref float y)
    {
        if (y < ph / 2 + 6)
            y = ph / 2 + 6;
        if (y > Height - ph / 2 - 6)
            y = Height - ph / 2 - 6;
    }

    protected override void Step()
    {
        if (up)
            ly -= 6.5f;
        if (down)
            ly += 6.5f;
        ClampPaddle(ref ly);
        float aim = by - ry;
        float ai = Math.Max(-4.6f, Math.Min(4.6f, aim));
        ry += ai;
        ClampPaddle(ref ry);
        bx += vx;
        by += vy;
        if (by < br + 4)
        {
            by = br + 4;
            vy = Math.Abs(vy);
        }
        if (by > Height - br - 4)
        {
            by = Height - br - 4;
            vy = -Math.Abs(vy);
        }
        if (vx < 0 && bx - br <= 30 + pw && bx - br >= 24 && Math.Abs(by - ly) <= ph / 2 + br)
        {
            vx = Math.Abs(vx) * 1.03f;
            vy += (by - ly) / 14f;
        }
        if (vx > 0 && bx + br >= Width - 30 - pw && bx + br <= Width - 24 && Math.Abs(by - ry) <= ph / 2 + br)
        {
            vx = -Math.Abs(vx) * 1.03f;
            vy += (by - ry) / 14f;
        }
        if (bx < 0)
        {
            rs++;
            if (rs >= 7)
            {
                GameOver();
                return;
            }
            LaunchBall(1);
        }
        if (bx > Width)
        {
            ls++;
            if (ls >= 7)
            {
                GameOver();
                return;
            }
            LaunchBall(-1);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (started || over)
        {
            using (var dash = new Pen(Color.FromArgb(60, 255, 255, 255), 2) { DashStyle = DashStyle.Dash })
                g.DrawLine(dash, Width / 2, 6, Width / 2, Height - 6);
            using (var pb = new SolidBrush(Theme.Accent))
            {
                g.FillRectangle(pb, 30, ly - ph / 2, pw, ph);
                g.FillRectangle(pb, Width - 30 - pw, ry - ph / 2, pw, ph);
            }
            using (var bb = new SolidBrush(Color.White))
                g.FillEllipse(bb, bx - br, by - br, br * 2, br * 2);
            var bf = Theme.Font(22, FontStyle.Bold);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
            {
                g.DrawString(ls.ToString(), bf, Brushes.White, new RectangleF(0, 10, Width / 2f - 10, 34), sf);
                g.DrawString(rs.ToString(), bf, Brushes.White, new RectangleF(Width / 2f + 10, 10, Width / 2f - 10, 34), sf);
            }
        }
        if (!started)
            Overlay(g, Title, "Press Enter or click to start");
        else if (over)
            Overlay(g, ls > rs ? "You win!" : "AI wins", "Final " + ls + " \u2013 " + rs + "  \u2014  press Enter to play again");
    }
}
