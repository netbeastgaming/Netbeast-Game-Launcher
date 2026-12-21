// Netbeast - opening intro and the launch animation
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

class Intro : Form {
  readonly Stopwatch clock = Stopwatch.StartNew();
  System.Media.SoundPlayer music;
  readonly Timer timer = new Timer { Interval = 16 };
  public const float Length = 7f;

  public Intro() {
    FormBorderStyle = FormBorderStyle.None; ClientSize = new Size(800, 450);
    StartPosition = FormStartPosition.Manual; DoubleBuffered = true; KeyPreview = true; ShowInTaskbar = false;
    Program.Try(() => Location = Displays.CenterFor(Size));
    BackColor = Color.Black;
    Click += delegate { Close(); };
    KeyDown += delegate { Close(); };
    timer.Tick += delegate { if (clock.Elapsed.TotalSeconds > Length) Close(); else Invalidate(); };
    if (Settings.IntroMusic) Program.Try(() => {
      music = new System.Media.SoundPlayer(new System.IO.MemoryStream(IntroMusic.Wav(Length)));
      music.Load();
    });
    Shown += delegate {
      Program.Try(() => { if (music != null) music.Play(); });
      clock.Restart();          // keep the pictures in step with the music
      timer.Start();
    };
    FormClosed += delegate {
      timer.Dispose();
      Program.Try(() => { if (music != null) { music.Stop(); music.Dispose(); } });
    };
  }

  protected override void OnPaint(PaintEventArgs e) {
    try { Scene(e.Graphics, (float)clock.Elapsed.TotalSeconds); } catch { }
  }

  // ---- fixed random layouts, made once ----
  static float[] starAngle, starStart, starSpeed, sparkAngle, sparkSpeed, sparkSize, emberX, emberSpeed, emberPhase;
  static FontFamily titleFont;
  const float Cx = 400, Cy = 220, Hit = 3.0f; // centre of the screen, moment of impact

  static void Setup() {
    var r = new Random(42);
    starAngle = new float[220]; starStart = new float[220]; starSpeed = new float[220];
    for (int i = 0; i < 220; i++) { starAngle[i] = (float)(r.NextDouble() * Math.PI * 2); starStart[i] = (float)r.NextDouble(); starSpeed[i] = 0.6f + (float)r.NextDouble(); }
    sparkAngle = new float[110]; sparkSpeed = new float[110]; sparkSize = new float[110];
    for (int i = 0; i < 110; i++) { sparkAngle[i] = (float)(r.NextDouble() * Math.PI * 2); sparkSpeed[i] = 160 + (float)r.NextDouble() * 520; sparkSize[i] = 1.5f + (float)r.NextDouble() * 3; }
    emberX = new float[60]; emberSpeed = new float[60]; emberPhase = new float[60];
    for (int i = 0; i < 60; i++) { emberX[i] = (float)r.NextDouble() * 800; emberSpeed[i] = 25 + (float)r.NextDouble() * 70; emberPhase[i] = (float)r.NextDouble() * 10; }
    try { titleFont = new FontFamily("Arial Black"); } catch { titleFont = new FontFamily("Arial"); }
  }

  static float Clamp(float x) { return Math.Max(0, Math.Min(1, x)); }
  static float EaseOut(float x) { x = Clamp(x); return 1 - (float)Math.Pow(1 - x, 3); }
  static float Back(float x) { x = Clamp(x); const float c = 2.2f; return 1 + (c + 1) * (float)Math.Pow(x - 1, 3) + c * (float)Math.Pow(x - 1, 2); }
  static Color A(int a, Color c) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }

  static readonly Color Purple = Color.FromArgb(140, 80, 255), Cyan = Color.FromArgb(0, 220, 255), Hot = Color.FromArgb(255, 60, 170), Gold = Color.FromArgb(255, 196, 40);

  public static void Scene(Graphics g, float t) {
    if (starAngle == null) Setup();
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.Clear(Color.Black);

    // camera shake: builds during the warp, kicks hard on impact
    float shake = t > 1.6f && t < Hit ? (t - 1.6f) / (Hit - 1.6f) * 5 : t >= Hit && t < Hit + 0.7f ? (Hit + 0.7f - t) / 0.7f * 16 : 0;
    var jolt = new Random((int)(t * 60));
    g.TranslateTransform((float)(jolt.NextDouble() * 2 - 1) * shake, (float)(jolt.NextDouble() * 2 - 1) * shake);

    // background glow that blooms after impact
    float bloom = t < Hit ? 0.25f * Clamp((t - 1.2f) / 1.8f) : 1 - 0.5f * Clamp((t - Hit) / 2);
    using (var path = new GraphicsPath()) {
      path.AddEllipse(Cx - 520, Cy - 340, 1040, 680);
      using (var glow = new PathGradientBrush(path) { CenterColor = A((int)(150 * bloom), Color.FromArgb(70, 25, 140)), SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) } })
        g.FillPath(glow, path);
    }

    Eyes(g, t);
    Warp(g, t);
    Impact(g, t);
    Embers(g, t);
    if (t >= Hit) Title(g, t);
    if (t > 4.3f) Tagline(g, t);

    g.ResetTransform();
    // white flash on impact
    if (t >= Hit && t < Hit + 0.4f) using (var b = new SolidBrush(A((int)(255 * (1 - (t - Hit) / 0.4f)), Color.White))) g.FillRectangle(b, 0, 0, 800, 450);
    // letterbox bars and fade to black
    using (var bars = new SolidBrush(Color.Black)) { g.FillRectangle(bars, 0, 0, 800, 28); g.FillRectangle(bars, 0, 422, 800, 28); }
    float dark = Math.Max(Clamp(1 - t / 0.3f), Clamp((t - (Length - 0.6f)) / 0.6f));
    if (dark > 0) using (var b = new SolidBrush(A((int)(255 * dark), Color.Black))) g.FillRectangle(b, 0, 0, 800, 450);
  }

  // Two glowing beast eyes open in the dark, blink once, then narrow as the warp starts
  static void Eyes(Graphics g, float t) {
    if (t < 0.25f || t > 2.4f) return;
    float open = EaseOut((t - 0.25f) / 0.35f);
    if (t > 0.95f && t < 1.15f) open = 1 - (float)Math.Sin((t - 0.95f) / 0.2f * Math.PI); // blink
    if (t > 1.6f) open *= 1 - 0.6f * Clamp((t - 1.6f) / 0.5f);                           // narrow
    float fade = 1 - Clamp((t - 2.0f) / 0.4f);
    foreach (var side in new[] { -1, 1 }) {
      float ex = Cx + side * 78, ey = Cy - 4, w = 58, h = 26 * open;
      for (int i = 4; i >= 1; i--)
        using (var halo = new SolidBrush(A((int)(26 * fade), Color.FromArgb(255, 90, 30)))) g.FillEllipse(halo, ex - w / 2 - i * 9, ey - h / 2 - i * 7, w + i * 18, h + i * 14);
      if (h < 1) continue;
      var eye = new RectangleF(ex - w / 2, ey - h / 2, w, h);
      using (var path = new GraphicsPath()) {
        path.AddArc(eye.X, eye.Y, eye.Width, eye.Height * 2, 180, 180);
        path.AddArc(eye.X, eye.Y - eye.Height, eye.Width, eye.Height * 2, 0, 180);
        using (var iris = new LinearGradientBrush(eye, A((int)(255 * fade), Color.FromArgb(255, 220, 80)), A((int)(255 * fade), Color.FromArgb(255, 70, 20)), 90f)) g.FillPath(iris, path);
      }
      using (var pupil = new SolidBrush(A((int)(255 * fade), Color.Black))) g.FillEllipse(pupil, ex - 4, ey - h / 2 + 1, 8, Math.Max(1, h - 2));
    }
    // two heartbeat pulses
    foreach (var beat in new[] { 0.35f, 0.7f, 1.35f, 1.7f }) {
      float p = (t - beat) / 0.6f;
      if (p < 0 || p > 1) continue;
      using (var pen = new Pen(A((int)(110 * (1 - p) * fade), Color.FromArgb(255, 90, 40)), 2)) { float r = 40 + p * 260; g.DrawEllipse(pen, Cx - r, Cy - r * 0.6f, r * 2, r * 1.2f); }
    }
  }

  // Hyperspace streaks that speed up into the impact, then drift slowly
  static void Warp(Graphics g, float t) {
    if (t < 1.3f) return;
    float speed = t < Hit ? 0.15f + 2.6f * (float)Math.Pow(Clamp((t - 1.3f) / (Hit - 1.3f)), 2) : 0.12f;
    float travel = t < Hit ? 0.15f * (t - 1.3f) + 0.87f * (float)Math.Pow(Clamp((t - 1.3f) / (Hit - 1.3f)), 3) : 1.02f + (t - Hit) * 0.12f;
    float alpha = t < 1.6f ? Clamp((t - 1.3f) / 0.3f) : t < Hit ? 1 : 0.35f;
    for (int i = 0; i < starAngle.Length; i++) {
      float d = (starStart[i] + travel * starSpeed[i] * 1.6f) % 1f;
      float r = 14 + d * d * 560, len = r * 0.06f + r * 0.5f * speed * d;
      float cos = (float)Math.Cos(starAngle[i]), sin = (float)Math.Sin(starAngle[i]);
      var col = i % 3 == 0 ? Color.White : i % 3 == 1 ? Cyan : Purple;
      using (var pen = new Pen(A((int)(255 * alpha * Math.Min(1, d * 2.2f)), col), 1 + d * 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        g.DrawLine(pen, Cx + cos * r, Cy + sin * r * 0.75f, Cx + cos * (r + len), Cy + sin * (r + len) * 0.75f);
    }
  }

  // Shockwave rings and a burst of sparks on impact
  static void Impact(Graphics g, float t) {
    float p = t - Hit;
    if (p < 0) return;
    for (int i = 0; i < 3; i++) {
      float q = (p - i * 0.12f) / 0.9f;
      if (q < 0 || q > 1) continue;
      float r = 20 + EaseOut(q) * 620;
      using (var pen = new Pen(A((int)(230 * (1 - q)), i == 1 ? Cyan : i == 2 ? Hot : Color.White), 6 * (1 - q) + 1)) g.DrawEllipse(pen, Cx - r, Cy - r * 0.42f, r * 2, r * 0.84f);
    }
    if (p > 1.8f) return;
    for (int i = 0; i < sparkAngle.Length; i++) {
      float dist = sparkSpeed[i] * p * (1 - p * 0.3f), drop = 140 * p * p;
      float x = Cx + (float)Math.Cos(sparkAngle[i]) * dist, y = Cy + (float)Math.Sin(sparkAngle[i]) * dist * 0.6f + drop;
      float fade = 1 - p / 1.8f;
      var col = i % 4 == 0 ? Gold : i % 4 == 1 ? Cyan : i % 4 == 2 ? Hot : Color.White;
      using (var b = new SolidBrush(A((int)(255 * fade), col))) g.FillEllipse(b, x - sparkSize[i], y - sparkSize[i], sparkSize[i] * 2, sparkSize[i] * 2);
    }
  }

  // Glowing embers rising from the bottom after impact
  static void Embers(Graphics g, float t) {
    if (t < Hit) return;
    float a = Clamp((t - Hit) / 0.6f);
    for (int i = 0; i < emberX.Length; i++) {
      float y = 450 - ((t - Hit) * emberSpeed[i] + emberPhase[i] * 40) % 460;
      float x = emberX[i] + (float)Math.Sin(t * 1.5f + emberPhase[i]) * 12;
      float s = 1.5f + (i % 3);
      using (var b = new SolidBrush(A((int)(170 * a * (y / 450f)), i % 2 == 0 ? Color.FromArgb(255, 120, 40) : Purple))) g.FillEllipse(b, x, y, s, s);
    }
  }

  // NETBEAST slams in, with glow, colour split, lightning and a shine sweep
  static void Title(Graphics g, float t) {
    float p = t - Hit;
    float scale = 3.4f - 2.4f * Back(p / 0.5f);
    using (var path = new GraphicsPath()) {
      using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        path.AddString("NETBEAST", titleFont, (int)FontStyle.Bold, 92, new RectangleF(0, Cy - 70, 800, 140), fmt);
      using (var m = new Matrix()) { m.Translate(Cx, Cy); m.Scale(scale, scale); m.Translate(-Cx, -Cy); path.Transform(m); }
      var bounds = path.GetBounds();
      float alpha = Clamp(p / 0.12f);

      // colour split right after impact
      float split = 14 * (1 - Clamp(p / 0.7f)) + (((int)(t * 14)) % 11 == 0 ? 6 : 0);
      if (split > 0.5f)
        foreach (var off in new[] { -split, split })
          using (var m = new Matrix()) using (var copy = (GraphicsPath)path.Clone()) {
            m.Translate(off, off * 0.2f); copy.Transform(m);
            using (var b = new SolidBrush(A((int)(170 * alpha), off < 0 ? Cyan : Hot))) g.FillPath(b, copy);
          }

      // outer glow
      foreach (var w in new[] { 26f, 14f, 6f })
        using (var pen = new Pen(A((int)((w > 20 ? 30 : w > 10 ? 55 : 110) * alpha), Purple), w) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);

      // metallic fill
      using (var fill = new LinearGradientBrush(new RectangleF(bounds.X, bounds.Y - 1, bounds.Width, bounds.Height + 2), Color.White, Purple, 90f)) {
        fill.InterpolationColors = new ColorBlend {
          Colors = new[] { A((int)(255 * alpha), Color.White), A((int)(255 * alpha), Color.FromArgb(225, 215, 255)), A((int)(255 * alpha), Color.FromArgb(150, 110, 255)), A((int)(255 * alpha), Color.FromArgb(90, 50, 220)) },
          Positions = new[] { 0f, 0.45f, 0.55f, 1f } };
        g.FillPath(fill, path);
      }
      using (var edge = new Pen(A((int)(255 * alpha), Cyan), 2) { LineJoin = LineJoin.Round }) g.DrawPath(edge, path);

      // shine sweeping across the letters
      float sweep = (t - 3.9f) / 0.7f;
      if (sweep > 0 && sweep < 1) {
        var old = g.Clip; g.SetClip(path, CombineMode.Intersect);
        float x = bounds.X - 120 + sweep * (bounds.Width + 240);
        using (var band = new GraphicsPath()) {
          band.AddPolygon(new[] { new PointF(x, bounds.Y - 10), new PointF(x + 50, bounds.Y - 10), new PointF(x + 10, bounds.Bottom + 10), new PointF(x - 40, bounds.Bottom + 10) });
          using (var b = new SolidBrush(Color.FromArgb(190, 255, 255, 255))) g.FillPath(b, band);
        }
        g.Clip = old;
      }

      // lightning crackling off the letters
      if (p > 0.15f && t < 5.6f) Lightning(g, t, bounds);
    }
  }

  static void Lightning(Graphics g, float t, RectangleF box) {
    int frame = (int)(t * 9);
    var r = new Random(frame * 7919);
    if (r.NextDouble() < 0.35) return; // flicker
    int bolts = 1 + r.Next(2);
    for (int b = 0; b < bolts; b++) {
      bool left = r.Next(2) == 0;
      var start = new PointF(left ? box.Left + 10 : box.Right - 10, box.Top + (float)r.NextDouble() * box.Height);
      float dir = left ? -1 : 1;
      var pts = new List<PointF> { start };
      var cur = start;
      for (int i = 0; i < 8; i++) {
        cur = new PointF(cur.X + dir * (12 + (float)r.NextDouble() * 22), cur.Y + ((float)r.NextDouble() * 2 - 1) * 26);
        pts.Add(cur);
      }
      var arr = pts.ToArray();
      using (var glow = new Pen(A(90, Cyan), 7) { LineJoin = LineJoin.Round }) g.DrawLines(glow, arr);
      using (var core = new Pen(Color.White, 1.8f) { LineJoin = LineJoin.Round }) g.DrawLines(core, arr);
    }
  }

  // Tagline typed out letter by letter with a blinking cursor
  static void Tagline(Graphics g, float t) {
    const string text = "ALL YOUR GAMES.  ONE HUB.";
    int n = Math.Min(text.Length, (int)((t - 4.3f) * 20));
    using (var f = new Font("Arial", 14, FontStyle.Bold)) {
      var full = g.MeasureString(text, f);
      float x = Cx - full.Width / 2, y = Cy + 72;
      using (var b = new SolidBrush(Gold)) g.DrawString(text.Substring(0, n), f, b, x, y);
      if (((int)(t * 3)) % 2 == 0 || n < text.Length) {
        float w = g.MeasureString(text.Substring(0, n) + ".", f).Width - g.MeasureString(".", f).Width;
        using (var b = new SolidBrush(Cyan)) g.FillRectangle(b, x + w + 4, y + 4, 10, 18);
      }
      // thin underline that grows with the text
      using (var pen = new Pen(A(160, Purple), 2)) g.DrawLine(pen, Cx - full.Width / 2 * n / text.Length, y + 30, Cx + full.Width / 2 * n / text.Length, y + 30);
    }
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
