// Netbeast - opening intro and the launch animation
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

class Intro : Form
{
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Timer timer = new Timer { Interval = 16 };
    public const float Length = Hit + 3.55f; // the last strike of lightning is over by then
    bool finished,
        over;
    public event Action Over; // the movie has played: its last picture stays up while the main window loads behind it
    double movie,
        lastTick; // how far into the movie (seconds), and when the timer last ticked

    public Intro()
    {
        FormBorderStyle = FormBorderStyle.None;
        ClientSize = new Size(Wide, Wide * 9 / 16);
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        KeyPreview = true;
        ShowInTaskbar = false;
        Program.Try(() => Location = Displays.CenterFor(Size));
        BackColor = Color.Black;
        timer.Tick += delegate
        {
            double now = clock.Elapsed.TotalSeconds,
                dt = Math.Max(0, Math.Min(0.1, now - lastTick));
            lastTick = now;
            movie += dt;
            if (movie <= Length)
            {
                Invalidate();
                return;
            }
            if (over)
                return;
            over = true;
            timer.Stop();
            movie = Length;
            Invalidate();
            Update();
            if (Over == null)
            {
                Finish();
                return;
            }
            if (!Program.Linux)
                TopMost = true;
            Over();
        };
        // the intro always plays to the end: Alt+F4 doesn't cut it short (Windows shutting down still closes it)
        FormClosing += (o, e) =>
        {
            if (!finished && e.CloseReason == CloseReason.UserClosing)
                e.Cancel = true;
        };
        Setup();
        Shown += delegate
        {
            Sound();
            clock.Restart();
            lastTick = 0;
            movie = 0;
            timer.Start();
        };
        FormClosed += delegate
        {
            timer.Dispose();
            if (frame != null)
                frame.Dispose();
        };
    }

    public void Finish()
    {
        finished = true;
        if (!IsDisposed)
            Close();
    }

    // The movie is drawn at 960 x 540 and shown smaller; the loading bar is drawn at the size it's shown, so its words stay sharp and readable
    const int Wide = 640;
    Bitmap frame;

    protected override void OnPaint(PaintEventArgs e)
    {
        float t = (float)movie;
        var g = e.Graphics;
        try
        {
            if (frame == null)
                frame = new Bitmap((int)W, (int)H, PixelFormat.Format32bppPArgb);
            using (var f = Graphics.FromImage(frame))
                try
                {
                    Scene(f, t);
                }
                catch { }
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(frame, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), 0, 0, W, H, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            g.PixelOffsetMode = PixelOffsetMode.Default;
        }
        catch { }
        try
        {
            Progress(g, t, ClientSize.Width / W);
        }
        catch { }
    }

    // Its own sound, in step with the picture (Netbeast's own, made for this intro). Off with one setting
    static System.Media.SoundPlayer sound;

    static void Sound()
    {
        if (!Settings.IntroSound || Program.Linux)
            return;
        Program.Try(() =>
        {
            sound = new System.Media.SoundPlayer(typeof(Intro).Assembly.GetManifestResourceStream("intro.wav"));
            sound.Play();
        });
    }

    // Loading bar along the bottom: how far through the intro Netbeast is, until the main window opens
    public static void Progress(Graphics g, float t, float s = 1)
    {
        g.ResetTransform();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float p = Clamp(t / Length),
            fade = Clamp(t / 0.4f);
        var track = new RectangleF(230 * s, 540 * s - (s < 0.8f ? 22 : 32), 500 * s, s < 0.8f ? 4 : 5);
        using (var shape = Theme.Round(track, 2.5f))
        using (var b = new SolidBrush(A((int)(60 * fade), Color.White)))
            g.FillPath(b, shape);
        if (p > 0.005f)
        {
            var fill = new RectangleF(track.X, track.Y, Math.Max(6, track.Width * p), track.Height);
            using (var shape = Theme.Round(fill, 2.5f))
            using (var b = new LinearGradientBrush(new RectangleF(track.X - 1, track.Y, track.Width + 2, track.Height), Red, Violet, 0f))
                g.FillPath(b, shape);
            using (var glow = new SolidBrush(A((int)(120 * fade), Violet)))
                g.FillEllipse(glow, fill.Right - 6, track.Y - 3.5f, 12, 12);
        }
        using (var font = new Font("Segoe UI", 8.5f))
        using (var dim = new SolidBrush(A((int)(190 * fade), Color.FromArgb(205, 210, 226))))
        {
            string stage =
                p < 0.3f ? "Booting up"
                : p < 0.6f ? "Loading your library"
                : p < 0.95f ? "Almost ready"
                : "Ready";
            g.DrawString(stage + "\u2026", font, dim, track.X - 3, track.Y - 20);
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString((int)Math.Round(p * 100) + "%", font, dim, new RectangleF(track.X, track.Y - 20, track.Width + 3, 18), right);
        }
    }

    // "Every game. One launcher.": windows of too many launchers pile up, get pulled into the middle, and the logo lands there, struck by
    // lightning from both sides, with games flying out behind it. Everything keeps to the beat of its sound (112 a minute).
    const float Beat = 60f / 112,
        Hit = 5 * Beat,
        W = 960,
        H = 540,
        Cx = 480,
        Cy = 235;
    static readonly Color Red = Color.FromArgb(240, 70, 90),
        Violet = Color.FromArgb(150, 110, 255),
        Ice = Color.FromArgb(150, 190, 255);

    // the windows: when (beats), where, tilt, size
    static readonly float[][] Pops =
    {
        new[] { 0.05f, 480, 270, -3, 0.94f },
        new[] { 1.1f, 240, 160, 5, 0.86f },
        new[] { 1.9f, 730, 175, -6, 0.9f },
        new[] { 2.4f, 700, 400, 4, 0.92f },
        new[] { 2.75f, 225, 395, -5, 0.9f },
        new[] { 3.05f, 480, 125, 3, 0.82f },
        new[] { 3.3f, 505, 425, -4, 0.87f },
        new[] { 3.55f, 465, 280, 2, 1f },
    };

    // the strikes: when (beats after the logo lands), side, strength, how long (seconds)
    static readonly float[][] Strikes =
    {
        new[] { 0, -1, 1, 0.5f },
        new[] { 0, 1, 1, 0.5f },
        new[] { 1, -1, 0.8f, 0.34f },
        new[] { 1.5f, 1, 0.8f, 0.34f },
        new[] { 3, -1, 1, 0.5f },
        new[] { 3, 1, 1, 0.5f },
        new[] { 5, -1, 0.75f, 0.42f },
        new[] { 5.25f, 1, 0.75f, 0.42f },
    };
    static readonly int[][] Rows = { new[] { 0, 1, 2, 3, 4, 9, 6, 10, 8 }, new[] { 11, 5, 10, 8, 7, 6, 0, 2, 3 } };

    static float Clamp(float x)
    {
        return Math.Max(0, Math.Min(1, x));
    }

    static float EaseOut(float x)
    {
        x = Clamp(x);
        return 1 - (float)Math.Pow(1 - x, 3);
    }

    static float Smooth(float x)
    {
        x = Clamp(x);
        return x * x * (3 - 2 * x);
    }

    static float Exp(float x)
    {
        return (float)Math.Exp(x);
    }

    static float Sin(double x)
    {
        return (float)Math.Sin(x);
    }

    static float Cos(double x)
    {
        return (float)Math.Cos(x);
    }

    static Color A(int a, Color c)
    {
        return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c);
    }

    // ---- pictures, made or read once ----
    static Bitmap[] windows,
        covers,
        words;
    static Bitmap back,
        rays,
        core,
        halo,
        rim,
        dark,
        spot,
        logo;
    static float[][] sparks;
    static bool ready;

    static Image Res(string name)
    {
        using (var st = typeof(Intro).Assembly.GetManifestResourceStream(name))
        using (var raw = Image.FromStream(st))
            return new Bitmap(raw);
    }

    // A soft picture from a formula: how strong (0-1) the colour is at each point
    static Bitmap Soft(int w, int h, Func<int, int, double> strength, Color c)
    {
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        var row = new int[w];
        try
        {
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    double a = Math.Max(0, Math.Min(1, strength(x, y)));
                    row[x] = (int)(a * 255) << 24 | c.R << 16 | c.G << 8 | c.B;
                }
                System.Runtime.InteropServices.Marshal.Copy(row, 0, new IntPtr(d.Scan0.ToInt64() + y * (long)d.Stride), w);
            }
        }
        finally
        {
            b.UnlockBits(d);
        }
        return b;
    }

    static Bitmap Scaled(Image from, int w, int h, PixelFormat kind = PixelFormat.Format32bppPArgb)
    {
        var b = new Bitmap(w, h, kind);
        using (var g = Graphics.FromImage(b))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var wrap = new ImageAttributes())
            {
                wrap.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(from, new Rectangle(0, 0, w, h), 0, 0, from.Width, from.Height, GraphicsUnit.Pixel, wrap);
            }
        }
        return b;
    }

    static float[] Blur(float[] a, int n, int r)
    { // three box blurs each way: as good as a round one
        var o = a;
        for (int pass = 0; pass < 6; pass++)
        {
            var q = new float[n * n];
            bool across = pass % 2 == 0;
            for (int i = 0; i < n; i++)
            {
                float sum = 0;
                for (int k = -r; k < n; k++)
                {
                    if (k + r < n)
                        sum += o[across ? i * n + k + r : (k + r) * n + i];
                    if (k - r - 1 >= 0)
                        sum -= o[across ? i * n + k - r - 1 : (k - r - 1) * n + i];
                    if (k >= 0)
                        q[across ? i * n + k : k * n + i] = sum / (2 * r + 1);
                }
            }
            o = q;
        }
        float top = 0.0001f;
        foreach (var v in o)
            top = Math.Max(top, v);
        for (int i = 0; i < o.Length; i++)
            o[i] /= top;
        return o;
    }

    static void Setup()
    {
        if (ready)
            return;
        ready = true;
        Program.Try(() =>
        {
            using (var sheet = Res("intro-windows.png"))
            {
                windows = new Bitmap[8];
                for (int i = 0; i < 8; i++)
                {
                    windows[i] = new Bitmap(344, 204, PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(windows[i]))
                        g.DrawImage(sheet, new Rectangle(0, 0, 344, 204), i % 4 * 344, i / 4 * 204, 344, 204, GraphicsUnit.Pixel);
                }
            }
            using (var sheet = Res("intro-covers.jpg"))
            {
                covers = new Bitmap[12];
                for (int i = 0; i < 12; i++)
                {
                    covers[i] = new Bitmap(102, 153, PixelFormat.Format32bppPArgb);
                    using (var one = new Bitmap(120, 180))
                    {
                        using (var g = Graphics.FromImage(one))
                            g.DrawImage(sheet, new Rectangle(0, 0, 120, 180), i % 4 * 120, i / 4 * 180, 120, 180, GraphicsUnit.Pixel);
                        using (var fit = Scaled(one, 102, 153))
                        using (var g = Graphics.FromImage(covers[i]))
                        using (var tex = new TextureBrush(fit))
                        using (var shape = Theme.Round(new RectangleF(1, 1, 100, 151), 7))
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.FillPath(tex, shape);
                        }
                    }
                }
            }
            using (var sheet = Res("intro-text.png"))
            {
                words = new[] { new Bitmap(330, 73, PixelFormat.Format32bppPArgb), new Bitmap(367, 73, PixelFormat.Format32bppPArgb) };
                for (int i = 0; i < 2; i++)
                    using (var g = Graphics.FromImage(words[i]))
                        g.DrawImage(sheet, new Rectangle(0, 0, words[i].Width, 73), 0, i * 80, words[i].Width, 73, GraphicsUnit.Pixel);
            }
        });
        // the dark background: a little red at the top left, a little violet at the bottom right
        // (worked out coarsely, then spread over every pixel with a little grain, so its dark shades don't show steps)
        var tones = new float[121 * 69 * 3];
        for (int y = 0; y < 69; y++)
        for (int x = 0; x < 121; x++)
        {
            double u = x / 120.0,
                v = y / 68.0,
                r1 = Math.Exp(-((u - .08) * (u - .08) * 3.2 + (v - .1) * (v - .1)) * 5),
                r2 = Math.Exp(-((u - .97) * (u - .97) * 3.2 + (v - .96) * (v - .96)) * 6),
                k = .5 * Math.Max(0, Math.Min(1, 1.12 - 1.05 * Math.Sqrt((u - .5) * (u - .5) + (v - .5) * (v - .5))));
            int q = (y * 121 + x) * 3;
            tones[q] = (float)((13 + 70 * r1 + 24 * r2) * k);
            tones[q + 1] = (float)((11 + 16 * r1 + 16 * r2) * k);
            tones[q + 2] = (float)((16 + 26 * r1 + 62 * r2) * k);
        }
        back = new Bitmap((int)W, (int)H, PixelFormat.Format32bppRgb);
        var bd = back.LockBits(new Rectangle(0, 0, (int)W, (int)H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        var line = new int[(int)W];
        var grain = new Random(5);
        try
        {
            for (int y = 0; y < (int)H; y++)
            {
                float fy = y * 68f / H;
                int y0 = (int)fy;
                fy -= y0;
                for (int x = 0; x < (int)W; x++)
                {
                    float fx = x / 8f;
                    int x0 = (int)fx,
                        c = 0;
                    fx -= x0;
                    float n = (float)grain.NextDouble();
                    for (int m = 0; m < 3; m++)
                    {
                        int q = (y0 * 121 + x0) * 3 + m;
                        float top = tones[q] + (tones[q + 3] - tones[q]) * fx,
                            low = tones[q + 363] + (tones[q + 366] - tones[q + 363]) * fx;
                        c = c << 8 | Math.Min(255, (int)(top + (low - top) * fy + n));
                    }
                    line[x] = c;
                }
                System.Runtime.InteropServices.Marshal.Copy(line, 0, new IntPtr(bd.Scan0.ToInt64() + y * (long)bd.Stride), (int)W);
            }
        }
        finally
        {
            back.UnlockBits(bd);
        }
        using (
            var small = Soft(
                240,
                135,
                (x, y) =>
                {
                    double dx = x - Cx / 4,
                        dy = y - Cy / 4,
                        d = Math.Sqrt(dx * dx + dy * dy),
                        an = Math.Atan2(dy, dx),
                        s = (Math.Cos(an * 9 + .3) + Math.Cos(an * 14 + 1.1) + Math.Cos(an * 23 + 2)) / 3;
                    return Math.Pow(Math.Max(0, s), 1.5) * Math.Exp(-d / 95) * .9;
                },
                Color.FromArgb(255, 88, 108)
            )
        )
            rays = Scaled(small, (int)W, (int)H, PixelFormat.Format32bppArgb);
        Func<double, Func<int, int, double>> ball = p =>
            (x, y) =>
            {
                double d = Math.Sqrt((x - 79.5) * (x - 79.5) + (y - 79.5) * (y - 79.5)) / 80;
                return d >= 1 ? 0 : Math.Pow((1 + Math.Cos(d * Math.PI)) / 2, p);
            };
        core = Soft(160, 160, ball(1.6), Color.FromArgb(255, 92, 112));
        spot = Soft(
            64,
            64,
            (x, y) =>
            {
                double d = Math.Sqrt((x - 31.5) * (x - 31.5) + (y - 31.5) * (y - 31.5)) / 32;
                return d >= 1 ? 0 : Math.Min(1, 1.5 * Math.Pow(1 - d, 1.6));
            },
            Color.White
        );
        dark = Soft(
            (int)W,
            200,
            (x, y) =>
            {
                double u = (x - W / 2) / 470,
                    v = (y - 100) / 100.0;
                return .85 * Math.Exp(-u * u * u * u * 1.4) * Math.Pow(Math.Max(0, 1 - v * v), 1.3);
            },
            Color.Black
        );
        // the logo, and its outline spread out for the glow
        if (AppLogo.Image != null)
        {
            logo = Scaled(AppLogo.Image, 236, 236);
            const int n = 160;
            var a = new float[n * n];
            using (var tiny = Scaled(AppLogo.Image, 64, 64))
                for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                    a[(y + 48) * n + x + 48] = tiny.GetPixel(x, y).A / 255f;
            var wide = Blur(a, n, 9);
            var near = Blur(a, n, 2);
            halo = Soft(n, n, (x, y) => Math.Pow(wide[y * n + x], 1.15), Color.FromArgb(188, 92, 255));
            rim = Soft(n, n, (x, y) => near[y * n + x], Color.FromArgb(150, 196, 255));
        }
        var r = new Random(42);
        sparks = new float[110][];
        for (int i = 0; i < sparks.Length; i++)
            sparks[i] = new[]
            {
                (float)(r.NextDouble() * Math.PI * 2),
                250 + 900 * (float)r.NextDouble(),
                0.35f + 0.8f * (float)r.NextDouble(),
                1 + 2 * (float)r.NextDouble(),
                r.Next(4),
            };
    }

    // One picture, by its middle: size, tilt, see-through and brighter
    static void Put(Graphics g, Image im, float cx, float cy, float w, float h, float tilt = 0, float a = 1, float light = 0)
    {
        if (im == null || a <= 0.004f || w < 1 || h < 1)
            return;
        var was = g.Save();
        g.TranslateTransform(cx, cy);
        if (tilt != 0)
            g.RotateTransform(tilt);
        g.ScaleTransform(w / im.Width, h / im.Height);
        var to = new Rectangle(-im.Width / 2, -im.Height / 2, im.Width, im.Height); // (sized by the transform, so it can sit between pixels)
        if (a >= 0.996f && light <= 0)
            g.DrawImage(im, to, 0, 0, im.Width, im.Height, GraphicsUnit.Pixel);
        else
            using (var look = new ImageAttributes())
            {
                look.SetColorMatrix(
                    new ColorMatrix
                    {
                        Matrix33 = Math.Min(1, a),
                        Matrix00 = 1 + light * .7f,
                        Matrix11 = 1 + light * .9f,
                        Matrix22 = 1 + light * 1.2f,
                    }
                );
                g.DrawImage(im, to, 0, 0, im.Width, im.Height, GraphicsUnit.Pixel, look);
            }
        g.Restore(was);
    }

    public static void Scene(Graphics g, float t)
    {
        Setup();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
        g.CompositingQuality = CompositingQuality.HighSpeed;
        g.Clear(Color.Black);
        g.DrawImage(back, new Rectangle(0, 0, (int)W, (int)H), 0, 0, W, H, GraphicsUnit.Pixel);
        if (t < Hit)
            Pile(g, t);
        else
            Landed(g, t - Hit);
        g.ResetTransform();
        float a = Clamp((t - 0.3f) / 0.8f);
        if (a > 0)
            using (var f = new Font("Segoe UI", 8.5f))
            using (var b = new SolidBrush(A((int)(110 * a), Color.White)))
                g.DrawString("v" + Program.Version, f, b, 14, 10);
        if (t < 0.12f)
            using (var b = new SolidBrush(A((int)(255 * (1 - t / 0.12f)), Color.Black)))
                g.FillRectangle(b, 0, 0, W, H);
    }

    static void Pile(Graphics g, float t)
    {
        float pull = Clamp((t - 3.6f * Beat) / (1.4f * Beat)),
            p = (float)Math.Pow(pull, 2.6);
        float k = Clamp((t - 2.6f * Beat) / (2.4f * Beat));
        if (k > 0)
        {
            Put(g, rays, Cx, H / 2, W, H, 0, .75f * k * k);
            float r = 180 + 330 * k;
            Put(g, core, Cx, Cy, r, r, 0, .8f * k * k);
        }
        var jit = new Random((int)(t * 45));
        float j = t > 2.4f * Beat ? (pull > 0 ? 2.6f : 1.1f) : 0;
        for (int i = 0; i < Pops.Length; i++)
        {
            var w = Pops[i];
            float u = Clamp((t - w[0] * Beat) / 0.22f);
            if (u <= 0 || windows == null)
                continue;
            float pop = 1 + 1.9f * (u - 1) * (u - 1) * (u - 1) + 0.9f * (u - 1) * (u - 1),
                dx = w[1] - Cx,
                dy = w[2] - Cy;
            double th = p * (2.4 + 0.2 * i);
            float far = 1 - p,
                s = w[4] * pop * (1 - p * 0.96f);
            Put(
                g,
                windows[i],
                Cx + (dx * Cos(th) - dy * Sin(th)) * far + (float)(jit.NextDouble() - .5) * j,
                Cy + (dx * Sin(th) + dy * Cos(th)) * far + (float)(jit.NextDouble() - .5) * j,
                344 * s,
                204 * s,
                w[3] + p * 200,
                Math.Min(1, u * 2.5f) * (p < .93f ? 1 : (1 - p) / .07f)
            );
        }
    }

    static float Surge(float u)
    {
        float s = 0;
        foreach (var k in Strikes)
        {
            float v = u - k[0] * Beat;
            if (v >= 0)
                s += k[2] * Exp(-v * 4.2f) * (.8f + .2f * Sin(u * 70));
        }
        return Math.Min(1.3f, s);
    }

    static void Landed(Graphics g, float u)
    {
        float shake = 11 * Exp(-u * 7);
        var jolt = new Random((int)(u * 60));
        if (shake > .3f)
            g.TranslateTransform((float)(jolt.NextDouble() * 2 - 1) * shake, (float)(jolt.NextDouble() * 2 - 1) * shake);
        float wave = 1 - Exp(-u * 2.6f),
            surge = Surge(u);
        // the games
        if (covers != null)
            for (int row = 0; row < 2; row++)
            {
                int di = row == 0 ? -1 : 1;
                float y = (row == 0 ? 75 : 452) - Cy;
                for (int j = 0; j < 9; j++)
                {
                    float x = (j - 4) * 150 + di * (30 + u * 17) + (di > 0 ? 75 : 0),
                        s = .25f + .75f * wave;
                    Put(
                        g,
                        covers[Rows[row][j]],
                        Cx + x * wave,
                        Cy + y * wave,
                        102 * s,
                        153 * s,
                        (1 - wave) * (j % 2 == 1 ? 120 : -120) - di * 4,
                        .62f * Math.Min(1, u * 5)
                    );
                }
            }
        Put(g, dark, Cx, 338, W, 200, 0, Clamp(u / .7f)); // quieter behind the words, and at the bottom
        float low = Math.Max(.62f * Clamp(u / .6f), Smooth((u - 2.6f * Beat) / .4f));
        if (low > 0)
            using (var b = new LinearGradientBrush(new RectangleF(-20, 366, W + 40, 200), Color.Transparent, Color.Black, 90f))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Positions = new[] { 0f, .35f, 1f },
                    Colors = new[] { Color.FromArgb(0, 0, 0, 0), A((int)(205 * low), Color.Black), A((int)(245 * low), Color.Black) },
                };
                g.FillRectangle(b, -20, 367, W + 40, 198);
            }
        // light behind the logo, and the two waves that go out from it
        Put(g, rays, Cx, H / 2, W, H, 0, Math.Min(1, .5f + .5f * Exp(-u * 2.5f)));
        for (int i = 0; i < 2; i++)
        {
            float v = u - i * .12f;
            if (v <= 0 || v >= .9f)
                continue;
            float q = 1 - v / .9f,
                r = (1 - q * q * q) * 640;
            for (int n = 0; n < 3; n++)
                using (
                    var pen = new Pen(
                        A((int)((i == 0 ? 230 : 140) * Math.Pow(q, 1.4) / (1 + n * 2.2)), Color.FromArgb(255, 205, 218)),
                        (i == 0 ? 5 : 3) + n * 9
                    )
                )
                    g.DrawEllipse(pen, Cx - r, Cy - r, r * 2, r * 2);
        }
        Color[] tint = { Color.FromArgb(255, 90, 70), Color.White, Color.FromArgb(255, 190, 110), Color.FromArgb(150, 110, 255) };
        foreach (var s in sparks)
        {
            if (u >= s[2])
                continue;
            float d = s[1] * (1 - Exp(-u * 3)) / 3 * 1.6f,
                e = d + s[1] * Exp(-u * 3) * .05f + 2,
                a = 1 - u / s[2],
                fall = 70 * u * u;
            using (var pen = new Pen(A((int)(255 * a), tint[(int)s[4]]), Math.Max(1, s[3] * a)))
                g.DrawLine(pen, Cx + Cos(s[0]) * d, Cy + Sin(s[0]) * d + fall, Cx + Cos(s[0]) * e, Cy + Sin(s[0]) * e + fall);
        }
        // the logo: it lands, then makes room for the words
        float up = Smooth((u - 1.5f * Beat) / .45f),
            size = (1 + 1.5f * Exp(-u * 13) - .1f * Exp(-u * 5) * Sin(u * 17)) * (1 - .12f * up),
            lx = Cx,
            ly = Cy - up * 60 + Sin(u * 1.8) * 2 * up,
            full = 236 * size;
        Put(g, halo, lx, ly, full * 2.5f, full * 2.5f, 0, .5f + .5f * Math.Min(1, surge));
        Put(g, rim, lx, ly, full * 2.5f, full * 2.5f, 0, .45f + .55f * Math.Min(1, surge));
        Lightning(g, u, lx, ly, size, false);
        if (logo != null)
            Put(g, logo, lx, ly, full, full, 0, Math.Min(1, u * 14 + .4f), surge > .05f ? .28f * surge : 0);
        else
            using (var f = new Font("Segoe UI", 54 * size, FontStyle.Bold))
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(Lang.T("NETBEAST"), f, Brushes.White, lx, ly, mid);
        Lightning(g, u, lx, ly, size, true);
        // the words
        if (words != null)
            for (int i = 0; i < 2; i++)
            {
                float q = Clamp((u - (2 + i) * Beat) / .22f),
                    e = EaseOut(q),
                    z = 1.35f - .35f * e;
                Put(g, words[i], i == 0 ? 295 : 653, 348, words[i].Width * z, 73 * z, 0, q);
            }
        Launchers(g, u);
        float flash = .8f * Exp(-u * 9);
        if (flash > .02f)
            using (var b = new SolidBrush(A((int)(255 * flash), Color.White)))
                g.FillRectangle(b, -20, -20, W + 40, H + 40);
    }

    // ---- lightning ----
    static List<PointF> Bolt(Random r, PointF a, PointF b, double spread, int depth)
    {
        var p = new List<PointF> { a, b };
        for (int d = 0; d < depth; d++, spread *= .54)
        {
            var q = new List<PointF> { p[0] };
            for (int i = 1; i < p.Count; i++)
            {
                PointF u = p[i - 1],
                    v = p[i];
                double k = (r.NextDouble() + r.NextDouble() + r.NextDouble() - 1.5) * 2 * spread,
                    dx = v.X - u.X,
                    dy = v.Y - u.Y,
                    len = Math.Sqrt(dx * dx + dy * dy) + 1e-6;
                q.Add(new PointF((float)((u.X + v.X) / 2 - dy / len * k), (float)((u.Y + v.Y) / 2 + dx / len * k)));
                q.Add(v);
            }
            p = q;
        }
        return p;
    }

    static void Glowing(Graphics g, List<PointF> p, float a, float w)
    {
        var line = p.ToArray();
        float[] wide = { 11, 6.5f, 3.4f, 1.9f };
        int[] al = { 24, 44, 78, 105 };
        for (int i = 0; i < 4; i++)
            using (
                var pen = new Pen(A((int)(al[i] * a), i < 2 ? Violet : Ice), w * wide[i])
                {
                    LineJoin = LineJoin.Round,
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                }
            )
                g.DrawLines(pen, line);
        using (
            var pen = new Pen(A((int)(255 * a), w > 1.6f ? Color.FromArgb(236, 246, 255) : Color.FromArgb(176, 204, 255)), w)
            {
                LineJoin = LineJoin.Round,
            }
        )
            g.DrawLines(pen, line);
    }

    // Behind the logo: the bolts with their branches. In front of it: small arcs around its edge, and sparks where it was struck
    static void Lightning(Graphics g, float u, float cx, float cy, float s, bool front)
    {
        int tick = (int)(u * 15); // a new shape 15 times a second
        for (int n = 0; n < Strikes.Length; n++)
        {
            var k = Strikes[n];
            float v = u - k[0] * Beat;
            if (v < 0 || v >= k[3])
                continue;
            int sd = (int)k[1];
            float a = k[2] * (float)Math.Pow(1 - v / k[3], .7) * ((tick + n) % 3 != 0 ? 1 : .55f);
            var r = new Random(1000 * n + tick);
            Func<double, double, float> any = (lo, hi) => (float)(lo + (hi - lo) * r.NextDouble());
            var at = new PointF(cx + sd * 104 * s, cy + any(20, 45) * s);
            var bolt = Bolt(r, new PointF(W / 2 + sd * (W / 2 + 16), cy + any(-95, 30)), at, 40, 6);
            if (!front)
            {
                for (int i = 0; i < 4; i++)
                {
                    var from = bolt[r.Next(10, bolt.Count - 12)];
                    Glowing(
                        g,
                        Bolt(r, from, new PointF(from.X - sd * any(45, 130), from.Y + (r.Next(2) * 2 - 1) * any(30, 95)), 13, 4),
                        a * .55f,
                        1.3f
                    );
                }
                Glowing(g, bolt, a, 3.2f);
            }
            else
            {
                for (int i = 0; i < 3; i++)
                {
                    double an = (sd > 0 ? 0 : Math.PI) + any(-1.2, 1.2),
                        to = an + any(.35, .8) * (r.Next(2) * 2 - 1);
                    Func<double, PointF> edge = q => new PointF(cx + Cos(q) * 102 * s, cy + 10 * s + Sin(q) * 89 * s);
                    Glowing(g, Bolt(r, edge(an), edge(to), 7, 4), a * .8f, 1.3f);
                }
                Put(g, core, at.X, at.Y, 120 * s, 120 * s, 0, .8f * a);
                Put(g, spot, at.X, at.Y, 74 * s, 74 * s, 0, a);
                if (a > .35f)
                    using (var pen = new Pen(A((int)(255 * a), Color.FromArgb(205, 235, 255)), 1.3f))
                        for (int i = 0; i < 16; i++)
                        {
                            double an = (sd > 0 ? 0 : Math.PI) + any(-1.3, 1.3);
                            float d = any(5, 35 + 130 * v);
                            g.DrawLine(pen, at.X + Cos(an) * d, at.Y + Sin(an) * d, at.X + Cos(an) * (d + 7), at.Y + Sin(an) * (d + 7));
                        }
            }
        }
    }

    // "WORKS WITH" and a row of the real app icons installed on this PC (Spotify + the game launchers). Null/empty = nothing shown.
    internal static List<Bitmap> Powered;
    internal static bool poweredLoaded;

    static void EnsurePowered()
    {
        if (poweredLoaded)
            return;
        poweredLoaded = true;
        var list = new List<Bitmap>();
        Program.Try(() =>
        {
            var sp = StoreIcons.Spotify();
            if (sp != null)
                list.Add(sp);
            foreach (var s in new[] { "Steam", "Epic", "Xbox", "EA", "Ubisoft", "GOG", "Battle.net", "Rockstar", "Amazon" })
            {
                var ic = StoreIcons.Real(s);
                if (ic != null)
                    list.Add(ic);
            }
        });
        Powered = list;
    }

    static void Launchers(Graphics g, float u)
    {
        EnsurePowered();
        if (Powered == null || Powered.Count == 0)
            return;
        float fade = Clamp((u - 3.4f * Beat) / .3f);
        if (fade <= 0)
            return;
        using (var f = new Font("Segoe UI", 8f, FontStyle.Bold))
        using (var fmt = new StringFormat { Alignment = StringAlignment.Center })
        using (var b = new SolidBrush(A((int)(255 * fade), Color.FromArgb(255, 122, 134))))
            g.DrawString(Lang.T("WORKS WITH"), f, b, Cx, 410, fmt);
        const int size = 30,
            gap = 18;
        float x = Cx - (Powered.Count * (size + gap) - gap) / 2f;
        var mode = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        for (int i = 0; i < Powered.Count; i++, x += size + gap)
        {
            float q = Smooth((u - 3.4f * Beat - .05f * i) / .25f);
            Put(g, Powered[i], x + size / 2f, 448 + (1 - q) * 9, size, size, 0, q);
        }
        g.InterpolationMode = mode;
    }
}

class LaunchAnimation : Form
{
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Timer timer = new Timer { Interval = 16 };
    readonly Game game;
    const float Length = 1.8f;

    public LaunchAnimation(Game g)
    {
        game = g;
        FormBorderStyle = FormBorderStyle.None;
        ClientSize = new Size(420, 520);
        StartPosition = FormStartPosition.CenterParent;
        DoubleBuffered = true;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        Opacity = 0;
        timer.Tick += delegate
        {
            double t = clock.Elapsed.TotalSeconds;
            Opacity = Math.Max(0, Math.Min(1, Math.Min(t * 5, (Length - t) * 4)));
            if (t > Length)
                Close();
            else
                Invalidate();
        };
        timer.Start();
        FormClosed += delegate
        {
            timer.Dispose();
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Draw(e.Graphics, (float)clock.Elapsed.TotalSeconds);
        }
        catch { }
    }

    void Draw(Graphics g, float t)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        for (int i = 0; i < 3; i++)
        {
            float p = (t * 1.2f + i / 3f) % 1;
            using (var pen = new Pen(Color.FromArgb((int)(180 * (1 - p)), Theme.Accent), 4))
                g.DrawEllipse(pen, 110 - p * 120, 90 - p * 120, 200 + p * 240, 200 + p * 240);
        }
        float grow = 1 - (float)Math.Pow(1 - Math.Min(1, t * 1.6f), 3);
        float w = 100 + 110 * grow,
            h = w * Library.CoverH / Library.CoverW;
        var box = new RectangleF(210 - w / 2, 190 - h / 2, w, h);
        using (var shape = Theme.Round(box, 12))
        {
            g.SetClip(shape);
            if (game.Cover != null)
                g.DrawImage(game.Cover, box);
            else
            {
                using (var fill = new LinearGradientBrush(box, Theme.StoreColor(game.Store), Theme.Panel, 90f))
                    g.FillRectangle(fill, box);
                if (game.Logo != null)
                    g.DrawImage(game.Logo, box.X + box.Width / 2 - 40, box.Y + box.Height / 2 - 40, 80, 80);
            }
            g.ResetClip();
            using (var pen = new Pen(Theme.Accent, 3))
                g.DrawPath(pen, shape);
        }
        using (var mid = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
        {
            g.DrawString(
                Lang.T("Launching" + new string('.', (int)(t * 4) % 4)),
                Theme.Font(13, FontStyle.Bold),
                Brushes.Gainsboro,
                new RectangleF(0, 388, 420, 28),
                mid
            );
            g.DrawString(game.Name, Theme.Font(15, FontStyle.Bold), Brushes.White, new RectangleF(15, 420, 390, 30), mid);
        }
        var track = new RectangleF(60, 476, 300, 8);
        using (var p = Theme.Round(track, 4))
        using (var b = new SolidBrush(Theme.Line))
            g.FillPath(b, p);
        var fillBar = new RectangleF(60, 476, Math.Max(8, 300 * Math.Min(1, t / (Length - 0.3f))), 8);
        using (var p = Theme.Round(fillBar, 4))
        using (var b = new LinearGradientBrush(track, Theme.Accent, Theme.Cyan, 0f))
            g.FillPath(b, p);
    }
}
