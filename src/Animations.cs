// Netbeast - opening intro and the launch animation
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

class Intro : Form {
  readonly Stopwatch clock = Stopwatch.StartNew();
  readonly Timer timer = new Timer { Interval = 16 };
  const float Length = 6f;

  public Intro() {
    FormBorderStyle = FormBorderStyle.None; ClientSize = new Size(800, 450);
    StartPosition = FormStartPosition.CenterScreen; DoubleBuffered = true; KeyPreview = true; ShowInTaskbar = false;
    BackColor = Color.Black;
    Click += delegate { Close(); };
    KeyDown += delegate { Close(); };
    timer.Tick += delegate { if (clock.Elapsed.TotalSeconds > Length) Close(); else Invalidate(); };
    timer.Start();
    FormClosed += delegate { timer.Dispose(); };
  }

  protected override void OnPaint(PaintEventArgs e) {
    try { Scene(e.Graphics, (float)clock.Elapsed.TotalSeconds); } catch { }
  }

  static PointF[] nodes;
  static float Ease(float x) { x = Math.Max(0, Math.Min(1, x)); return 1 - (float)Math.Pow(1 - x, 3); }

  public static void Scene(Graphics g, float t) {
    if (nodes == null) {
      var rnd = new Random(7);
      nodes = new PointF[34];
      for (int i = 0; i < nodes.Length; i++) nodes[i] = new PointF(rnd.Next(20, 780), rnd.Next(15, 235));
    }
    g.SmoothingMode = SmoothingMode.AntiAlias;
    const int horizon = 262;
    g.Clear(Color.FromArgb(6, 5, 18));
    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, 800, horizon), Color.FromArgb(6, 5, 18), Color.FromArgb(72, 20, 92), 90f))
      g.FillRectangle(sky, 0, 0, 800, horizon);

    // sun on the horizon with scrolling bands
    var clip = g.Clip; g.SetClip(new Rectangle(0, 0, 800, horizon));
    using (var sun = new LinearGradientBrush(new Rectangle(300, 160, 200, 110), Color.FromArgb(255, 70, 160), Color.FromArgb(255, 190, 60), 90f))
      g.FillEllipse(sun, 300, 170, 200, 200);
    using (var cut = new SolidBrush(Color.FromArgb(40, 10, 50)))
      for (int i = 0; i < 6; i++) g.FillRectangle(cut, 290, 206 + i * 10 + (t * 12) % 10, 220, 1 + i * 0.8f);
    g.Clip = clip;

    // moving neon floor
    using (var floor = new SolidBrush(Color.FromArgb(10, 6, 24))) g.FillRectangle(floor, 0, horizon, 800, 450 - horizon);
    for (int i = 0; i < 12; i++) {
      float z = ((i + t * 1.6f) % 12) / 12f, y = horizon + (450 - horizon) * z * z;
      using (var pen = new Pen(Color.FromArgb((int)(40 + 190 * z), 0, 220, 255), 1 + z * 1.5f)) g.DrawLine(pen, 0, y, 800, y);
    }
    using (var pen = new Pen(Color.FromArgb(150, 255, 60, 200), 1.5f))
      for (int x = -12; x <= 12; x++) g.DrawLine(pen, 400, horizon, 400 + x * 110, 450);
    using (var glow = new Pen(Color.FromArgb(220, 0, 220, 255), 2)) g.DrawLine(glow, 0, horizon, 800, horizon);

    // network of nodes that links up, then pulls to the centre
    float pull = Ease((t - 2.2f) / 1.2f), appear = Ease(t / 1.2f);
    var pts = new PointF[nodes.Length];
    for (int i = 0; i < nodes.Length; i++) {
      float x = nodes[i].X + (float)Math.Sin(t * 0.9f + i) * 18, y = nodes[i].Y + (float)Math.Cos(t * 0.7f + i * 1.3f) * 12;
      pts[i] = new PointF(x + (400 - x) * pull * 0.85f, y + (130 - y) * pull * 0.85f);
    }
    for (int i = 0; i < pts.Length; i++)
      for (int j = i + 1; j < pts.Length; j++) {
        float dx = pts[i].X - pts[j].X, dy = pts[i].Y - pts[j].Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
        if (d < 150) using (var pen = new Pen(Color.FromArgb((int)(120 * (1 - d / 150) * appear), 0, 220, 255))) g.DrawLine(pen, pts[i], pts[j]);
      }
    foreach (var p in pts) {
      using (var halo = new SolidBrush(Color.FromArgb((int)(60 * appear), 0, 220, 255))) g.FillEllipse(halo, p.X - 7, p.Y - 7, 14, 14);
      using (var dot = new SolidBrush(Color.FromArgb((int)(255 * appear), 220, 255, 255))) g.FillEllipse(dot, p.X - 2.5f, p.Y - 2.5f, 5, 5);
    }

    float ring = (t - 3f) / 0.9f;
    if (ring > 0 && ring < 1)
      using (var pen = new Pen(Color.FromArgb((int)(220 * (1 - ring)), 255, 255, 255), 3)) {
        float r = 30 + ring * 520; g.DrawEllipse(pen, 400 - r, 130 - r * 0.45f, r * 2, r * 0.9f);
      }

    // glitch title
    if (t > 2.6f) {
      float a = Math.Min(1, (t - 2.6f) * 2.2f);
      bool glitch = ((int)(t * 18)) % 9 == 0 || t < 3.3f;
      float jx = glitch ? 7 : 3;
      using (var f = new Font("Arial", 64, FontStyle.Bold))
      using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) {
        var box = new RectangleF(0, 70, 800, 100);
        using (var c = new SolidBrush(Color.FromArgb((int)(190 * a), 0, 220, 255))) g.DrawString("NETBEAST", f, c, new RectangleF(box.X - jx, box.Y, box.Width, box.Height), mid);
        using (var m = new SolidBrush(Color.FromArgb((int)(190 * a), 255, 40, 200))) g.DrawString("NETBEAST", f, m, new RectangleF(box.X + jx, box.Y + (glitch ? 3 : 0), box.Width, box.Height), mid);
        using (var w = new SolidBrush(Color.FromArgb((int)(255 * a), Color.White))) g.DrawString("NETBEAST", f, w, box, mid);
      }
      float scan = 60 + ((t - 2.6f) * 260) % 130;
      using (var pen = new Pen(Color.FromArgb((int)(70 * a), 255, 255, 255), 2)) g.DrawLine(pen, 150, scan, 650, scan);
    }
    if (t > 4f) {
      int a = (int)(255 * Math.Min(1, (t - 4f) * 1.5f));
      using (var f = new Font("Arial", 13, FontStyle.Bold))
      using (var ink = new SolidBrush(Color.FromArgb(a, 255, 190, 60)))
      using (var mid = new StringFormat { Alignment = StringAlignment.Center })
        g.DrawString("ALL YOUR GAMES.  ONE HUB.", f, ink, new RectangleF(0, 170, 800, 24), mid);
    }
    int dark = (int)(255 * Math.Max(Math.Max(0, 1 - t / 0.5f), Math.Max(0, (t - (Length - 0.5f)) / 0.5f)));
    if (dark > 0) using (var b = new SolidBrush(Color.FromArgb(Math.Min(255, dark), 0, 0, 0))) g.FillRectangle(b, 0, 0, 800, 450);
  }
}

class LaunchAnimation : Form {
  readonly Stopwatch clock = Stopwatch.StartNew();
  readonly Timer timer = new Timer { Interval = 16 };
  readonly Game game;
  const float Length = 1.8f;

  public LaunchAnimation(Game g) {
    game = g;
    FormBorderStyle = FormBorderStyle.None; ClientSize = new Size(420, 520);
    StartPosition = FormStartPosition.CenterParent; DoubleBuffered = true; ShowInTaskbar = false;
    BackColor = Theme.Bg; Opacity = 0;
    timer.Tick += delegate {
      double t = clock.Elapsed.TotalSeconds;
      Opacity = Math.Max(0, Math.Min(1, Math.Min(t * 5, (Length - t) * 4)));
      if (t > Length) Close(); else Invalidate();
    };
    timer.Start();
    FormClosed += delegate { timer.Dispose(); };
  }

  protected override void OnPaint(PaintEventArgs e) {
    try { Draw(e.Graphics, (float)clock.Elapsed.TotalSeconds); } catch { }
  }

  void Draw(Graphics g, float t) {
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    for (int i = 0; i < 3; i++) {
      float p = (t * 1.2f + i / 3f) % 1;
      using (var pen = new Pen(Color.FromArgb((int)(180 * (1 - p)), Theme.Accent), 4))
        g.DrawEllipse(pen, 110 - p * 120, 90 - p * 120, 200 + p * 240, 200 + p * 240);
    }
    float grow = 1 - (float)Math.Pow(1 - Math.Min(1, t * 1.6f), 3);
    float w = 100 + 110 * grow, h = w * Library.CoverH / Library.CoverW;
    var box = new RectangleF(210 - w / 2, 190 - h / 2, w, h);
    using (var shape = Theme.Round(box, 12)) {
      g.SetClip(shape);
      if (game.Cover != null) g.DrawImage(game.Cover, box);
      else {
        using (var fill = new LinearGradientBrush(box, Theme.StoreColor(game.Store), Theme.Panel, 90f)) g.FillRectangle(fill, box);
        if (game.Logo != null) g.DrawImage(game.Logo, box.X + box.Width / 2 - 40, box.Y + box.Height / 2 - 40, 80, 80);
      }
      g.ResetClip();
      using (var pen = new Pen(Theme.Accent, 3)) g.DrawPath(pen, shape);
    }
    using (var mid = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter }) {
      g.DrawString("Launching" + new string('.', (int)(t * 4) % 4), Theme.Font(13, FontStyle.Bold), Brushes.Gainsboro, new RectangleF(0, 388, 420, 28), mid);
      g.DrawString(game.Name, Theme.Font(15, FontStyle.Bold), Brushes.White, new RectangleF(15, 420, 390, 30), mid);
    }
    var track = new RectangleF(60, 476, 300, 8);
    using (var p = Theme.Round(track, 4)) using (var b = new SolidBrush(Theme.Line)) g.FillPath(b, p);
    var fillBar = new RectangleF(60, 476, Math.Max(8, 300 * Math.Min(1, t / (Length - 0.3f))), 8);
    using (var p = Theme.Round(fillBar, 4)) using (var b = new LinearGradientBrush(track, Theme.Accent, Theme.Cyan, 0f)) g.FillPath(b, p);
  }
}
