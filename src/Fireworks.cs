// Netbeast - fireworks over the games, for New Year and the 4th of July: rockets climb up the library and burst across it. The grid draws them between the covers,
// and each cover they cross draws its part on top of a copy of itself (so the cover isn't painted from scratch every frame).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

class Fireworks : IDisposable
{
    class Rocket
    {
        public float X,
            Y,
            Top,
            Speed;
        public int Hue;
    }

    struct Spark
    {
        public float X,
            Y,
            VX,
            VY,
            Age,
            Life,
            Drag,
            Fall;
        public int Hue;
        public bool Twinkle;
    }

    readonly List<Rocket> rockets = new List<Rocket>();
    readonly Spark[] sparks = new Spark[900];
    int count;
    readonly Random rnd = new Random();
    double next = 0.2;

    static readonly Color[] newYear =
    {
        Color.FromArgb(255, 205, 90),
        Color.FromArgb(255, 95, 110),
        Color.FromArgb(90, 200, 255),
        Color.FromArgb(190, 120, 255),
        Color.FromArgb(110, 240, 160),
        Color.FromArgb(255, 150, 60),
        Color.FromArgb(255, 245, 225),
    };
    static readonly Color[] july =
    {
        Color.FromArgb(255, 235, 200),
        Color.FromArgb(255, 60, 75),
        Color.FromArgb(80, 140, 255),
        Color.White,
        Color.FromArgb(255, 85, 85),
        Color.FromArgb(110, 175, 255),
        Color.FromArgb(255, 245, 225),
    }; // red, white and blue
    readonly Color[] hues;
    public readonly bool July;
    const int Fades = 10;
    readonly Pen[,] pens; // made once: every colour at every stage of fading

    public Fireworks(bool fourthOfJuly)
    {
        July = fourthOfJuly;
        hues = July ? july : newYear;
        pens = new Pen[hues.Length, Fades];
        for (int h = 0; h < hues.Length; h++)
        for (int f = 0; f < Fades; f++)
            pens[h, f] = new Pen(Color.FromArgb(30 + 225 * f / (Fades - 1), hues[h]), 1.6f + 1.6f * f / (Fades - 1))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };
    }

    public void Dispose()
    {
        foreach (var p in pens)
            p.Dispose();
    }

    float R(float from, float to)
    {
        return from + (float)rnd.NextDouble() * (to - from);
    }

    // Is any of it inside this area right now
    public bool Touches(Rectangle a)
    {
        a.Inflate(14, 14);
        for (int i = 0; i < count; i++)
            if (a.Contains((int)sparks[i].X, (int)sparks[i].Y))
                return true;
        return false;
    }

    // dt: seconds since the last step. big: the first minutes of the new year
    public void Step(float dt, int w, int h, bool big)
    {
        if (w < 60 || h < 60)
            return;
        next -= dt;
        if (next <= 0)
        {
            next = big ? R(0.12f, 0.45f) : R(0.35f, 0.95f);
            rockets.Add(
                new Rocket
                {
                    X = R(w * 0.06f, w * 0.94f),
                    Y = h + 6,
                    Top = R(h * 0.12f, h * 0.6f),
                    Hue = rnd.Next(hues.Length),
                    Speed = R(0.55f, 0.85f),
                }
            );
        }
        for (int i = rockets.Count - 1; i >= 0; i--)
        {
            var r = rockets[i];
            float left = r.Y - r.Top;
            r.Y -= Math.Max(60, left / r.Speed * 1.9f) * dt; // fast off the ground, slowing towards the top
            Add(r.X + R(-1, 1), r.Y + 5, R(-8, 8), R(20, 60), R(0.25f, 0.5f), 2, 40, 0, false);
            if (r.Y - r.Top < 8)
            {
                rockets.RemoveAt(i);
                Burst(r.X, r.Y, h, r.Hue);
            }
        }
        for (int i = 0; i < count; )
        {
            sparks[i].Age += dt;
            if (sparks[i].Age >= sparks[i].Life)
            {
                sparks[i] = sparks[--count];
                continue;
            }
            float keep = (float)Math.Exp(-sparks[i].Drag * dt);
            sparks[i].VX *= keep;
            sparks[i].VY = sparks[i].VY * keep + sparks[i].Fall * dt;
            sparks[i].X += sparks[i].VX * dt;
            sparks[i].Y += sparks[i].VY * dt;
            i++;
        }
    }

    void Add(float x, float y, float vx, float vy, float life, float drag, float fall, int hue, bool twinkle)
    {
        if (count < sparks.Length)
            sparks[count++] = new Spark
            {
                X = x,
                Y = y,
                VX = vx,
                VY = vy,
                Life = life,
                Drag = drag,
                Fall = fall,
                Hue = hue,
                Twinkle = twinkle,
            };
    }

    void Burst(float x, float y, int h, int hue)
    {
        int kind = rnd.Next(4),
            n = kind == 1 ? 40 : 80,
            second = rnd.Next(hues.Length);
        float reach = Math.Max(80, Math.Min(190, h * 0.26f)) * R(0.7f, 1.15f),
            drag = kind == 2 ? 1.6f : 2.4f,
            speed = reach * drag; // it travels speed / drag before stopping
        float tilt = R(0, 3.1f),
            flat = R(0.35f, 0.9f);
        for (int i = 0; i < n; i++)
        {
            double a = Math.PI * 2 * i / n + R(-0.05f, 0.05f);
            float v = speed,
                vx,
                vy;
            if (kind == 1)
            { // a tilted ring
                double ex = Math.Cos(a) * v,
                    ey = Math.Sin(a) * v * flat;
                vx = (float)(ex * Math.Cos(tilt) - ey * Math.Sin(tilt));
                vy = (float)(ex * Math.Sin(tilt) + ey * Math.Cos(tilt));
            }
            else
            {
                v *= (float)Math.Sqrt(R(0.06f, 1));
                vx = (float)Math.Cos(a) * v;
                vy = (float)Math.Sin(a) * v;
            }
            Add(
                x,
                y,
                vx,
                vy,
                kind == 2 ? R(1.5f, 2.3f) : R(0.9f, 1.6f),
                drag,
                kind == 2 ? 75 : 45,
                kind == 2 ? 0
                    : kind == 3 && i % 2 == 0 ? second
                    : hue,
                kind == 0 && i % 3 == 0
            ); // 2: a golden willow, 3: two colours
        }
        for (int i = 0; i < 6; i++)
            Add(x, y, R(-25, 25), R(-25, 25), 0.16f, 1, 0, 6, false); // the flash
    }

    public void Draw(Graphics g, Rectangle area)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < count; i++)
        {
            var s = sparks[i];
            if (s.X < area.Left - 20 || s.X > area.Right + 20 || s.Y < area.Top - 20 || s.Y > area.Bottom + 20)
                continue;
            float left = 1 - s.Age / s.Life;
            if (s.Twinkle && left < 0.6f && rnd.Next(3) == 0)
                continue;
            int f = Math.Max(0, Math.Min(Fades - 1, (int)(Math.Sqrt(left) * Fades)));
            float tx = s.VX * 0.08f,
                ty = s.VY * 0.08f;
            if (Math.Abs(tx) + Math.Abs(ty) < 1)
                ty = 1; // a short streak behind it
            g.DrawLine(pens[s.Hue, f], s.X - tx, s.Y - ty, s.X, s.Y);
        }
    }
}
