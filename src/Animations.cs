// Netbeast - opening intro and the launch animation
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

class Intro : Form {
  readonly Stopwatch clock = Stopwatch.StartNew();
  System.Media.SoundPlayer music;
  SongPlayer song;
  readonly Timer timer = new Timer { Interval = 16 };
  public const float Length = 7f;
  bool finished, waiting;
  DateTime waitSince;
  double movie, lastTick;        // how far into the movie (seconds), and when the timer last ticked

  public Intro() {
    FormBorderStyle = FormBorderStyle.None; ClientSize = new Size(800, 450);
    StartPosition = FormStartPosition.Manual; DoubleBuffered = true; KeyPreview = true; ShowInTaskbar = false;
    Program.Try(() => Location = Displays.CenterFor(Size));
    BackColor = Color.Black;
    timer.Tick += delegate {
      double now = clock.Elapsed.TotalSeconds, dt = Math.Max(0, Math.Min(0.1, now - lastTick)); lastTick = now;
      if (waiting) {
        var sp = song as SpotifySong;
        if (sp == null || sp.Audible || sp.failed || (DateTime.Now - waitSince).TotalSeconds > 10) waiting = false;
      }
      // A Spotify song takes a few seconds to be heard. The movie starts at once anyway, in slow motion until the music
      // comes in, so the music still plays over most of it (and after 10 seconds without it, the movie goes on at full speed)
      double rate = !waiting ? 1 : movie < 1.5 ? 0.6 : movie < 3.0 ? 0.35 : 0.15;
      movie += dt * rate;
      if (movie > Length) { finished = true; Close(); } else Invalidate();
    };
    // the intro always plays to the end: Alt+F4 doesn't cut it short (Windows shutting down still closes it)
    FormClosing += (o, e) => { if (!finished && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
    OpenMusic();
    MusicMenu();
    Shown += delegate { StartMusic(); timer.Start(); };
    FormClosed += delegate {
      timer.Dispose();
      if (finished && !muted) { IntroAudio.Hold(music, song); return; }      // keep playing until the main window opens
      CloseMusic();
    };
  }

  // The song: a Spotify song (Windows), one chosen in Settings, or a file called intro.mp3 / intro.wav / intro.wma next to Netbeast.exe
  void OpenMusic() {
    if (!Settings.IntroMusic) return;
    string songFile = Settings.IntroSong != "" && System.IO.File.Exists(Settings.IntroSong) ? Settings.IntroSong : null;
    if (songFile == null) Program.Try(() => {
      var dir = System.IO.Path.GetDirectoryName(Updater.ExePath);
      foreach (var name in new[] { "intro.mp3", "intro.wav", "intro.wma" })
        if (songFile == null && System.IO.File.Exists(System.IO.Path.Combine(dir, name))) songFile = System.IO.Path.Combine(dir, name);
    });
    if (Settings.IntroSpotify != "" && !Program.Linux) Program.Try(() => song = SpotifyIntro.Open(Settings.IntroSpotify));
    if (song != null || songFile == null) return;
    if (!Program.Linux) Program.Try(() => song = SongPlayer.Open(songFile));
    else if (songFile.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) Program.Try(() => { music = new System.Media.SoundPlayer(songFile); music.Load(); });
  }

  // Plays the song and starts the movie from the beginning, in step with it (a Spotify song: once it can be heard)
  void StartMusic() {
    Program.Try(() => { if (song != null) song.Play(); else if (music != null) music.Play(); });
    clock.Restart(); lastTick = 0; movie = 0;
    waiting = song is SpotifySong;
    waitSince = DateTime.Now;
  }

  void CloseMusic() {
    var m = music; music = null; var s = song; song = null;
    Program.Try(() => { if (m != null) { m.Stop(); m.Dispose(); } });
    Program.Try(() => { if (s != null) s.Close(); });
  }

  // ---- the mute button in the corner: quiet for this intro (the music settings are in Settings) ----
  Button muteButton;
  ToolTip muteTip;
  bool muted;
  void MusicMenu() {
    muteButton = new Button { Size = new Size(36, 32), Location = new Point(ClientSize.Width - 48, 12), FlatStyle = FlatStyle.Flat,
                              BackColor = Color.FromArgb(28, 28, 34), ForeColor = Color.FromArgb(220, 225, 240), Font = new Font("Segoe UI Symbol", 12f),
                              TextAlign = ContentAlignment.MiddleCenter, Padding = Padding.Empty,
                              Cursor = Cursors.Hand, TabStop = false };
    muteButton.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 84);
    muteButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 48, 58);
    muteButton.Click += delegate { SetMuted(!muted); };
    ShowMute();
    Controls.Add(muteButton);
    // a Spotify song: Spotify's icon beside it (see StoreIcons.Spotify for where it comes from)
    var icon = song is SpotifySong ? StoreIcons.Spotify() : null;
    if (icon != null) {
      var badge = new Button { Size = new Size(36, 32), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(28, 28, 34), Cursor = Cursors.Hand, TabStop = false,
                               ForeColor = Color.FromArgb(30, 215, 96), Font = new Font("Segoe UI", 9f, FontStyle.Bold), Padding = Padding.Empty };
      badge.Location = new Point(muteButton.Left - badge.Width - 6, 12);
      badge.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 84);
      badge.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 48, 58);
      badge.Image = icon; badge.ImageAlign = ContentAlignment.MiddleCenter;
      if (muteTip == null) muteTip = new ToolTip();
      muteTip.SetToolTip(badge, "Playing from Spotify. Click to open the song in Spotify.");
      var uri = Settings.IntroSpotify;
      badge.Click += delegate { Program.Try(() => Program.Open(SpotifyLinks.Url(SpotifyLinks.TrackUri(uri) ?? uri))); };
      Controls.Add(badge);
    }
  }
  void ShowMute() {
    muteButton.Text = muted ? "\uD83D\uDD07" : "\uD83D\uDD0A";          // speaker crossed out / speaker
    if (muteTip == null) muteTip = new ToolTip();
    muteTip.SetToolTip(muteButton, muted ? "Unmute the music" : "Mute the music");
    muteButton.Visible = song != null || music != null;          // nothing to mute without a song
  }
  void SetMuted(bool on) {
    muted = on;
    Program.Try(() => {
      if (song != null) song.Volume(on ? 0 : 1000);
      else if (music != null) { if (on) music.Stop(); else music.Play(); }
    });
    ShowMute();
  }

  protected override void OnPaint(PaintEventArgs e) {
    float t = (float)movie;
    try { Scene(e.Graphics, t); } catch { }
    try { Progress(e.Graphics, t); } catch { }
  }

  // Loading bar along the bottom: how far through the intro Netbeast is, until the main window opens
  public static void Progress(Graphics g, float t) {
    g.ResetTransform();
    g.SmoothingMode = SmoothingMode.AntiAlias;
    float p = Math.Max(0, Math.Min(1, t / Length));
    float fade = Math.Min(1, t / 0.4f);
    var track = new RectangleF(150, 408, 500, 6);
    using (var shape = Theme.Round(track, 3)) using (var b = new SolidBrush(Color.FromArgb((int)(70 * fade), 255, 255, 255))) g.FillPath(b, shape);
    if (p > 0.005f) {
      var fill = new RectangleF(track.X, track.Y, Math.Max(6, track.Width * p), track.Height);
      using (var shape = Theme.Round(fill, 3))
      using (var b = new LinearGradientBrush(new RectangleF(track.X - 1, track.Y, track.Width + 2, track.Height), Cyan, Purple, 0f)) g.FillPath(b, shape);
      // a soft glow at the leading edge
      using (var glow = new SolidBrush(Color.FromArgb((int)(140 * fade), Cyan))) g.FillEllipse(glow, fill.Right - 7, track.Y - 4, 14, 14);
    }
    using (var font = new Font("Segoe UI", 8.5f, FontStyle.Bold))
    using (var dim = new SolidBrush(Color.FromArgb((int)(200 * fade), 205, 220, 240))) {
      string stage = p < 0.3f ? "Booting up" : p < 0.6f ? "Loading your library" : p < 0.95f ? "Almost ready" : "Ready";
      g.DrawString(stage + "\u2026", font, dim, track.X, track.Y - 20);
      using (var right = new StringFormat { Alignment = StringAlignment.Far })
        g.DrawString((int)Math.Round(p * 100) + "%", font, dim, new RectangleF(track.X, track.Y - 20, track.Width, 18), right);
    }
  }

  // ---- fixed random layouts, made once ----
  static float[] wX, wY, wZ, wL, sparkAngle, sparkSpeed, sparkSize;   // warp particles (transverse x,y, depth phase, luminance) + lock sparks
  static FontFamily titleFont;
  const float Cx = 400, Cy = 220, Hit = 3.0f;   // centre of the screen, and the moment the logo locks in
  const float Focal = 320f, VX = 400f, VY = 202f;   // perspective focal length and the vanishing point (= the logo's centre)
  // kept for the music beat sync (the glow and core breathe with Netbeast's own track)
  public static readonly float[] PlateTimes = { 1.55f, 1.75f, 1.95f, 2.15f, 2.35f, 2.5f, 2.65f, 2.8f };

  static void Setup() {
    var r = new Random(42);
    int nw = 240; wX = new float[nw]; wY = new float[nw]; wZ = new float[nw]; wL = new float[nw];
    for (int i = 0; i < nw; i++) {
      double ang = r.NextDouble() * Math.PI * 2, rad = 0.1 + r.NextDouble() * 1.05;
      wX[i] = (float)(Math.Cos(ang) * rad); wY[i] = (float)(Math.Sin(ang) * rad * 0.82); wZ[i] = (float)r.NextDouble(); wL[i] = 0.55f + (float)r.NextDouble() * 0.45f;
    }
    sparkAngle = new float[120]; sparkSpeed = new float[120]; sparkSize = new float[120];
    for (int i = 0; i < 120; i++) { sparkAngle[i] = (float)(r.NextDouble() * Math.PI * 2); sparkSpeed[i] = 220 + (float)r.NextDouble() * 640; sparkSize[i] = 1.2f + (float)r.NextDouble() * 2.4f; }
    try { titleFont = new FontFamily("Arial Black"); } catch { titleFont = new FontFamily("Arial"); }
  }

  static float Clamp(float x) { return Math.Max(0, Math.Min(1, x)); }
  static float EaseOut(float x) { x = Clamp(x); return 1 - (float)Math.Pow(1 - x, 3); }
  static float EaseIn(float x) { x = Clamp(x); return x * x * x; }
  static float Back(float x) { x = Clamp(x); const float c = 2.2f; return 1 + (c + 1) * (float)Math.Pow(x - 1, 3) + c * (float)Math.Pow(x - 1, 2); }
  static float Frac(float x) { return x - (float)Math.Floor(x); }
  static Color A(int a, Color c) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }

  // neon palette
  static readonly Color Cyan = Color.FromArgb(0, 224, 255), Purple = Color.FromArgb(150, 90, 255), Pink = Color.FromArgb(255, 54, 150),
    Gold = Color.FromArgb(255, 200, 60), HotWhite = Color.FromArgb(240, 250, 255);

  // How far the camera has flown: it accelerates toward the logo, then halts as the logo locks in
  static float Travel(float t) { float a = Math.Min(t, Hit + 0.3f); return 2.4f * (a * a * 0.5f) * 3.2f; }
  // How fast it's flying right now (drives the length of the light streaks); ramps up, then eases to a stop at the lock
  static float WarpSpeed(float t) { return EaseOut(Clamp(t / 1.6f)) * Math.Max(0.1f, Clamp((Hit + 0.3f - t) / 0.9f)); }

  static PointF[] Hexagon(float cx, float cy, float r, float turn) {
    var pts = new PointF[6];
    for (int i = 0; i < 6; i++) { double a = turn + i * Math.PI / 3; pts[i] = new PointF(cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r); }
    return pts;
  }

  // "Flythrough": the camera accelerates through a tunnel of neon light gates and a warping starfield toward a point of light,
  // out of which the NETBEAST logo rushes forward and locks in with a shockwave.
  public static void Scene(Graphics g, float t) {
    if (wX == null) Setup();
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.Clear(Color.FromArgb(6, 6, 16));

    // the whole frame rolls very slightly as it flies, with a hard kick when the logo locks in
    float shake = 0;
    if (t >= Hit && t < Hit + 0.6f) shake = (Hit + 0.6f - t) / 0.6f * 14;
    float roll = (float)Math.Sin(t * 0.7f) * 1.2f * Clamp(t / 1.0f) * Clamp((Hit - t) / 0.6f + 1);
    var jolt = new Random((int)(t * 60));
    g.TranslateTransform((float)(jolt.NextDouble() * 2 - 1) * shake, (float)(jolt.NextDouble() * 2 - 1) * shake + roll);

    Core3D(g, t);
    Tunnel(g, t);
    Warp(g, t);
    Shock(g, t);
    if (t > Hit - 1.1f) Title(g, t);
    if (t > 4.3f) Tagline(g, t);
    if (t > 4.6f) PoweredBy(g, t);
    Version(g, t);

    g.ResetTransform();
    // white flash as the logo locks in
    if (t >= Hit && t < Hit + 0.35f) using (var b = new SolidBrush(A((int)(235 * (1 - (t - Hit) / 0.35f)), HotWhite))) g.FillRectangle(b, 0, 0, 800, 450);
    // soft vignette, cinematic letterbox bars, and the fades (black at the very start and end -> fades out to the main window)
    using (var path = new GraphicsPath()) {
      path.AddEllipse(-180, -130, 1160, 710);
      using (var pg = new PathGradientBrush(path) { CenterColor = Color.FromArgb(0, 0, 0, 0), SurroundColors = new[] { Color.FromArgb(150, 0, 0, 0) } }) g.FillPath(pg, path);
    }
    using (var bars = new SolidBrush(Color.Black)) { g.FillRectangle(bars, 0, 0, 800, 24); g.FillRectangle(bars, 0, 426, 800, 24); }
    float dark = Math.Max(Clamp(1 - t / 0.3f), Clamp((t - (Length - 0.6f)) / 0.6f));
    if (dark > 0) using (var b = new SolidBrush(A((int)(255 * dark), Color.Black))) g.FillRectangle(b, 0, 0, 800, 450);
  }

  // The point of light at the end of the tunnel that the camera flies toward, swelling with the beat (the logo emerges from it)
  static void Core3D(Graphics g, float t) {
    float a = Clamp((t - 0.2f) / 1.2f);
    if (t >= Hit) a *= Clamp((Hit + 0.5f - t) / 0.5f);
    if (a <= 0) return;
    float grow = 0.3f + 0.7f * EaseIn(Clamp(t / Hit));
    float r = 44 + 130 * grow * (1 + 0.15f * Beat(t));
    using (var path = new GraphicsPath()) {
      path.AddEllipse(VX - r, VY - r, r * 2, r * 2);
      using (var glow = new PathGradientBrush(path) { CenterColor = A((int)(200 * a), Blend(Cyan, HotWhite, 0.4f)), SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) } }) g.FillPath(glow, path);
    }
    float r2 = r * 0.4f;
    using (var path = new GraphicsPath()) {
      path.AddEllipse(VX - r2, VY - r2, r2 * 2, r2 * 2);
      using (var glow = new PathGradientBrush(path) { CenterColor = A((int)(230 * a), HotWhite), SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) } }) g.FillPath(glow, path);
    }
  }

  // A tunnel of hexagonal light gates rushing past the camera, twisting as they come
  static void Tunnel(Graphics g, float t) {
    float a = Clamp((t - 0.1f) / 0.9f);
    if (a <= 0) return;
    int K = 16; float spacing = 1.5f, span = K * spacing, travel = Travel(t), rWorld = 2.1f;
    for (int k = 0; k < K; k++) {
      float z = Frac(((k + 1) * spacing - travel) / span) * span;
      if (z < 0.22f) continue;
      float rad = rWorld * Focal / z;
      if (rad > 1700) continue;
      int al = (int)(150 * a * Clamp(z / 1.2f) * Clamp((span - z) / 4f));
      if (al <= 3) continue;
      var col = Blend(k % 2 == 0 ? Purple : Cyan, Pink, 0.2f);
      float twist = z * 16f;
      using (var pen = new Pen(A(al, col), Math.Max(1f, rad * 0.009f)))
        g.DrawPolygon(pen, Hexagon(VX, VY, rad, (float)(twist * Math.PI / 180)));
    }
  }

  // The warping starfield: points of light streaming out from the vanishing point as the camera flies into them
  static void Warp(Graphics g, float t) {
    float a = Clamp(t / 0.6f);
    if (a <= 0) return;
    float sp = WarpSpeed(t), Zf = 10f, travel = Travel(t);
    for (int i = 0; i < wX.Length; i++) {
      float z = Zf * (1 - Frac(wZ[i] + travel / Zf)) + 0.05f;
      float zp = z + (0.3f + sp * 2.4f);
      float s1 = Focal / z, s0 = Focal / zp;
      float x1 = VX + wX[i] * s1, y1 = VY + wY[i] * s1, x0 = VX + wX[i] * s0, y0 = VY + wY[i] * s0;
      int al = (int)(235 * a * Clamp((Zf - z) / Zf) * Clamp(z / 0.6f) * Clamp((Zf - z) / 1.5f) * wL[i]);
      if (al <= 3) continue;
      var col = i % 3 == 0 ? Cyan : i % 3 == 1 ? Pink : Color.White;
      using (var pen = new Pen(A(al, col), Math.Max(1f, s1 * 0.016f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        g.DrawLine(pen, x0, y0, x1, y1);
    }
  }

  // Shockwave rings and a burst of pixel sparks the moment the logo locks in
  static void Shock(Graphics g, float t) {
    float p = t - Hit;
    if (p < 0) return;
    for (int i = 0; i < 3; i++) {
      float q = (p - i * 0.09f) / 0.7f;
      if (q < 0 || q > 1) continue;
      float r = 30 + EaseOut(q) * 640;
      using (var pen = new Pen(A((int)(220 * (1 - q)), i == 0 ? HotWhite : i == 1 ? Cyan : Pink), 5 * (1 - q) + 1)) g.DrawEllipse(pen, VX - r, VY - r, r * 2, r * 2);
    }
    if (p > 1.0f) return;
    for (int i = 0; i < sparkAngle.Length; i++) {
      float dist = sparkSpeed[i] * p * (1 - p * 0.4f);
      float x = VX + (float)Math.Cos(sparkAngle[i]) * dist, y = VY + (float)Math.Sin(sparkAngle[i]) * dist * 0.85f;
      float fade = 1 - p / 1.0f, s = sparkSize[i];
      var col = i % 3 == 0 ? Cyan : i % 3 == 1 ? Pink : HotWhite;
      using (var b = new SolidBrush(A((int)(255 * fade), col))) g.FillRectangle(b, x - s, y - s, s * 2, s * 2);
    }
  }

  static float Beat(float t) {
    if (!BuiltInMusic) return 0;
    double p = 0;
    foreach (var hb in IntroMusic.Heart) {
      double d = t - hb, d2 = t - hb - IntroMusic.HeartGap(hb);
      if (d >= 0 && d < 0.5) p += Math.Exp(-d * 9);
      if (d2 >= 0 && d2 < 0.5) p += 0.7 * Math.Exp(-d2 * 9);
    }
    foreach (var pt in PlateTimes) { double d = t - pt; if (d >= 0 && d < 0.4) p += 0.8 * Math.Exp(-d * 12); }
    if (t >= IntroMusic.GrooveStart) {
      double bar = (t - IntroMusic.GrooveStart) % (8 * IntroMusic.E8);
      foreach (var k in new[] { 0.0, 3.0 }) { double d = bar - k * IntroMusic.E8; if (d >= 0 && d < 0.4) p += 0.75 * Math.Exp(-d * 10); }   // kick
      double ds = bar - 4 * IntroMusic.E8; if (ds >= 0 && ds < 0.4) p += 0.55 * Math.Exp(-ds * 10);                                       // snare
    }
    return (float)Math.Min(1.6, p);
  }
  internal static bool BuiltInMusic = false;    // the picture leaps with the beats of Netbeast's own track only (another song can't be followed)

  // ---- the NETBEAST logo spawns in ----
  const float LogoSize = 236;
  static Region logoShape;          // where the logo isn't see-through, at its size on screen (for the shine)
  static RectangleF LogoBox(float scale) {
    float size = LogoSize * scale;
    return new RectangleF(Cx - size / 2, Cy - 18 - size / 2, size, size);
  }
  static Region LogoShape(Image logo, RectangleF box) {
    var region = new Region(); region.MakeEmpty();
    int n = (int)box.Width;
    using (var small = new Bitmap(logo, n, n)) {
      for (int y = 0; y < n; y++) {
        int start = -1;
        for (int x = 0; x <= n; x++) {
          bool solid = x < n && small.GetPixel(x, y).A > 100;
          if (solid && start < 0) start = x;
          if (!solid && start >= 0) { region.Union(new RectangleF(box.X + start, box.Y + y, x - start, 1)); start = -1; }
        }
      }
    }
    return region;
  }

  // brief glitch pulses just after the logo lands, dying away
  static float Glitch(float t) {
    float p = t - Hit;
    if (p < 0 || p > 2.2f) return 0;
    if (p > 0.50f && p < 0.60f) return 1;
    if (p > 1.08f && p < 1.15f) return 1;
    if (p > 1.68f && p < 1.73f) return 1;
    return 0;
  }

  static RectangleF Offset(RectangleF b, float dx, float dy) { return new RectangleF(b.X + dx, b.Y + dy, b.Width, b.Height); }
  static void DrawLogoTinted(Graphics g, Image logo, RectangleF box, int a, float rM, float gM, float bM) {
    var m = new ColorMatrix(new[] {
      new[] { rM, 0f, 0f, 0f, 0f }, new[] { 0f, gM, 0f, 0f, 0f }, new[] { 0f, 0f, bM, 0f, 0f },
      new[] { 0f, 0f, 0f, a / 255f, 0f }, new[] { 0f, 0f, 0f, 0f, 1f } });
    using (var look = new ImageAttributes()) {
      look.SetColorMatrix(m);
      var mode = g.InterpolationMode; g.InterpolationMode = InterpolationMode.HighQualityBilinear;
      g.DrawImage(logo, Rectangle.Round(box), 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, look);
      g.InterpolationMode = mode;
    }
  }

  // The Netbeast logo spawns like a boss entering: slams in with a white flash, an RGB-split glitch that settles, a neon glow, and a shine sweep
  static void Title(Graphics g, float t) {
    var logo = AppLogo.Image;
    if (logo == null) { TitleText(g, t); return; }
    float p = t - Hit;
    float q = Clamp((t - (Hit - 1.1f)) / 1.1f);                                   // 0..1 as the logo rushes forward out of the light
    float scale = p < 0 ? 1f / (1f + 9f * (1 - q) * (1 - q)) : 1f + 0.10f * Clamp(1 - p / 0.22f);   // perspective growth, then a small lock-in punch
    var box = LogoBox(scale);
    float alpha = p < 0 ? Clamp((t - (Hit - 1.0f)) / 0.45f) : 1f;
    float settle = Clamp(p / 0.9f);

    // neon glow behind the logo, breathing with the beat
    using (var path = new GraphicsPath()) {
      path.AddEllipse(RectangleF.Inflate(box, box.Width * 0.22f, box.Height * 0.16f));
      using (var glow = new PathGradientBrush(path) { CenterColor = A((int)(150 * alpha * (0.5f + 0.5f * settle) + 40 * Beat(t)), Blend(Cyan, Purple, 0.5f)), SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) } })
        g.FillPath(glow, path);
    }

    // chromatic (RGB) split: strong while it's flying in, settling as it locks, with a kick on each glitch pulse
    float split = (p < 0 ? (1 - q) * 8 : (1 - Clamp(p / 0.5f)) * 6) + Glitch(t) * 5;
    if (split > 0.6f) {
      DrawLogoTinted(g, logo, Offset(box, -split, 0), (int)(150 * alpha), 0f, 1f, 1f);   // cyan copy to the left
      DrawLogoTinted(g, logo, Offset(box, split, 0), (int)(150 * alpha), 1f, 0f, 0f);    // red copy to the right
    }

    // the logo itself: a white flash on lock-in, settling to its own colours
    float hot = p < 0 ? 0.3f * (1 - q) : 0.8f * (1 - Clamp(p / 0.4f));
    var m = new ColorMatrix(new[] {
      new[] { 1f, 0f, 0f, 0f, 0f }, new[] { 0f, 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 1f, 0f, 0f },
      new[] { 0f, 0f, 0f, alpha, 0f }, new[] { hot, hot, hot, 0f, 1f } });
    using (var look = new ImageAttributes()) {
      look.SetColorMatrix(m);
      var mode = g.InterpolationMode; g.InterpolationMode = InterpolationMode.HighQualityBilinear;
      g.DrawImage(logo, Rectangle.Round(box), 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, look);
      g.InterpolationMode = mode;
    }

    // shine sweeping across the logo (only where the logo is)
    float sweep = (t - 4.0f) / 0.7f;
    if (sweep > 0 && sweep < 1 && scale <= 1.001f) {
      if (logoShape == null) Program.Try(() => logoShape = LogoShape(logo, LogoBox(1)));
      if (logoShape != null) {
        var old = g.Clip;
        g.SetClip(logoShape, CombineMode.Intersect);
        float x = box.X - 120 + sweep * (box.Width + 240);
        using (var band = new GraphicsPath()) {
          band.AddPolygon(new[] { new PointF(x, box.Y - 10), new PointF(x + 50, box.Y - 10), new PointF(x + 10, box.Bottom + 10), new PointF(x - 40, box.Bottom + 10) });
          using (var b = new SolidBrush(Color.FromArgb(150, 255, 255, 255))) g.FillPath(b, band);
        }
        g.Clip = old;
      }
    }
  }

  // NETBEAST in neon (when the logo image cannot be loaded): spawns in with an RGB-split glitch, a neon glow and a shine sweep
  static void TitleText(Graphics g, float t) {
    float p = t - Hit;
    float q = Clamp((t - (Hit - 1.1f)) / 1.1f);
    float scale = p < 0 ? 1f / (1f + 9f * (1 - q) * (1 - q)) : 1f + 0.10f * Clamp(1 - p / 0.22f);
    using (var path = new GraphicsPath()) {
      using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        path.AddString("NETBEAST", titleFont, (int)FontStyle.Bold, 88, new RectangleF(0, Cy - 84, 800, 132), fmt);
      using (var mx = new Matrix()) { mx.Translate(Cx, Cy - 18); mx.Scale(scale, scale); mx.Translate(-Cx, -(Cy - 18)); path.Transform(mx); }
      var bounds = path.GetBounds();
      float alpha = p < 0 ? Clamp((t - (Hit - 1.0f)) / 0.45f) : 1f;
      float settle = Clamp(p / 0.9f);

      // neon outer glow
      foreach (var w in new[] { 26f, 15f, 7f })
        using (var pen = new Pen(A((int)((w > 20 ? 45 : w > 10 ? 80 : 150) * alpha * (0.5f + 0.5f * settle)), Blend(Cyan, Purple, 0.4f)), w) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);

      // chromatic split
      float split = (1 - settle) * 8 + Glitch(t) * 5;
      if (split > 0.6f) {
        var old = g.Transform;
        using (var b = new SolidBrush(A((int)(130 * alpha), Cyan))) { g.TranslateTransform(-split, 0); g.FillPath(b, path); g.Transform = old; }
        using (var b = new SolidBrush(A((int)(130 * alpha), Pink))) { g.TranslateTransform(split, 0); g.FillPath(b, path); g.Transform = old; }
      }

      // fill: white-hot flash settling to cyan/purple
      var top = Blend(HotWhite, Color.FromArgb(210, 245, 255), settle);
      var low = Blend(Color.FromArgb(120, 200, 255), Purple, settle);
      using (var fill = new LinearGradientBrush(new RectangleF(bounds.X, bounds.Y - 1, bounds.Width, bounds.Height + 2), A((int)(255 * alpha), top), A((int)(255 * alpha), low), 90f))
        g.FillPath(fill, path);
      using (var edge = new Pen(A((int)(255 * alpha), Cyan), 1.6f) { LineJoin = LineJoin.Round }) g.DrawPath(edge, path);

      // shine sweeping across the letters
      float sweep = (t - 4.0f) / 0.7f;
      if (sweep > 0 && sweep < 1) {
        var old = g.Clip; g.SetClip(path, CombineMode.Intersect);
        float x = bounds.X - 120 + sweep * (bounds.Width + 240);
        using (var band = new GraphicsPath()) {
          band.AddPolygon(new[] { new PointF(x, bounds.Y - 10), new PointF(x + 50, bounds.Y - 10), new PointF(x + 10, bounds.Bottom + 10), new PointF(x - 40, bounds.Bottom + 10) });
          using (var b = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.FillPath(b, band);
        }
        g.Clip = old;
      }
    }
  }

  static Color Blend(Color a, Color b, float k) {
    k = Clamp(k);
    return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
  }

  // "POWERED BY" and a row of the real app icons installed on this PC (Spotify + the game launchers). Null/empty = nothing shown.
  internal static List<Bitmap> Powered;
  internal static bool poweredLoaded;
  static void EnsurePowered() {
    if (poweredLoaded) return;
    poweredLoaded = true;
    var list = new List<Bitmap>();
    Program.Try(() => {
      var sp = StoreIcons.Spotify(); if (sp != null) list.Add(sp);
      foreach (var s in new[] { "Steam", "Epic", "Xbox", "EA", "Ubisoft", "GOG", "Battle.net", "Rockstar", "Amazon" }) {
        var ic = StoreIcons.Real(s); if (ic != null) list.Add(ic);
      }
    });
    Powered = list;
  }
  static void PoweredBy(Graphics g, float t) {
    EnsurePowered();
    if (Powered == null || Powered.Count == 0) return;
    float fade = Clamp((t - 4.7f) / 0.5f);
    if (fade <= 0) return;
    float y = AppLogo.Image != null ? Cy + 138 : Cy + 112;
    using (var f = new Font("Arial", 7.5f, FontStyle.Bold))
    using (var fmt = new StringFormat { Alignment = StringAlignment.Center })
    using (var b = new SolidBrush(A((int)(170 * fade), Color.FromArgb(205, 215, 240))))
      g.DrawString("P O W E R E D   B Y", f, b, Cx, y, fmt);
    int size = 20, gap = 10, n = Powered.Count;
    float totalW = n * size + (n - 1) * gap;
    float ix = Cx - totalW / 2, iy = y + 18;
    var mode = g.InterpolationMode; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    using (var look = new ImageAttributes()) {
      look.SetColorMatrix(new ColorMatrix { Matrix33 = fade });
      foreach (var icon in Powered) {
        if (icon != null) g.DrawImage(icon, new Rectangle((int)ix, (int)iy, size, size), 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, look);
        ix += size + gap;
      }
    }
    g.InterpolationMode = mode;
  }

  // The version, as a small neon build tag in the top-left corner
  static void Version(Graphics g, float t) {
    float a = Clamp((t - 0.4f) / 0.8f) * 0.85f;
    if (a <= 0) return;
    using (var f = new Font("Consolas", 8.5f, FontStyle.Bold))
    using (var b = new SolidBrush(A((int)(200 * a), Blend(Cyan, Purple, 0.4f))))
      g.DrawString("v" + Program.Version, f, b, 26, 30);
  }

  // Tagline typed out letter by letter, HUD/terminal style, with a blinking cursor and a neon underline
  static void Tagline(Graphics g, float t) {
    const string text = "ALL YOUR GAMES.  ONE HUB.";
    int n = Math.Min(text.Length, (int)((t - 4.3f) * 22));
    using (var f = new Font("Consolas", 13.5f, FontStyle.Bold)) {
      var full = g.MeasureString(text, f);
      float x = Cx - full.Width / 2, y = AppLogo.Image != null ? Cy + 104 : Cy + 78;
      using (var glow = new SolidBrush(A(90, Cyan))) g.DrawString(text.Substring(0, n), f, glow, x + 0.8f, y + 0.8f);
      using (var b = new SolidBrush(Color.FromArgb(222, 236, 255))) g.DrawString(text.Substring(0, n), f, b, x, y);
      if (((int)(t * 3)) % 2 == 0 || n < text.Length) {
        float w = g.MeasureString(text.Substring(0, n) + ".", f).Width - g.MeasureString(".", f).Width;
        using (var b = new SolidBrush(Pink)) g.FillRectangle(b, x + w + 3, y + 3, 9, 17);
      }
      using (var pen = new Pen(A(170, Blend(Cyan, Purple, 0.5f)), 2)) g.DrawLine(pen, Cx - full.Width / 2 * n / text.Length, y + 28, Cx + full.Width / 2 * n / text.Length, y + 28);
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

// Plays a music file the person chose (MP3, WAV or WMA) with Windows' own media player service
class SongPlayer {
  [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
  static extern int mciSendString(string command, System.Text.StringBuilder result, int length, IntPtr callback);
  const string Alias = "netbeastintro";

  public static SongPlayer Open(string file) {
    mciSendString("close " + Alias, null, 0, IntPtr.Zero);
    if (mciSendString("open \"" + file + "\" type mpegvideo alias " + Alias, null, 0, IntPtr.Zero) != 0) return null;
    return new SongPlayer();
  }
  // (a Spotify song plays through Spotify's own player instead: see SpotifySong)
  public virtual void Play() { mciSendString("play " + Alias + " from 0", null, 0, IntPtr.Zero); }
  public virtual bool IsPlaying {
    get {
      var sb = new System.Text.StringBuilder(64);
      return mciSendString("status " + Alias + " mode", sb, sb.Capacity, IntPtr.Zero) == 0 && sb.ToString().Trim().Equals("playing", StringComparison.OrdinalIgnoreCase);
    }
  }
  public virtual void Volume(int level) { mciSendString("setaudio " + Alias + " volume to " + Math.Max(0, Math.Min(1000, level)), null, 0, IntPtr.Zero); }
  public virtual void Close() { mciSendString("stop " + Alias, null, 0, IntPtr.Zero); mciSendString("close " + Alias, null, 0, IntPtr.Zero); }
}

// Keeps the intro music going after the movie ends, in the main window, until the song ends or you press the music button.
// Windows' media service only answers the thread that opened the song, so everything here runs on the window thread (UI timers).
static class IntroAudio {
  public const double MaxSeconds = 40;        // the built-in track's length
  static System.Media.SoundPlayer player;
  static SongPlayer song;
  static System.Windows.Forms.Timer watch, fade;
  static DateTime started;
  static int volume;
  public static bool Playing { get; private set; }

  public static void Hold(System.Media.SoundPlayer p, SongPlayer s) {
    if (p == null && s == null) return;
    player = p; song = s; Playing = true; started = DateTime.Now;
    watch = new System.Windows.Forms.Timer { Interval = 500 };
    watch.Tick += delegate {
      if (!Playing) return;
      // a song through the media service: notice when it has played to the end; the built-in fallback can't be asked, but its length is known
      bool over = song != null ? (DateTime.Now - started).TotalSeconds > 2 && !song.IsPlaying : (DateTime.Now - started).TotalSeconds > MaxSeconds;
      if (over) Stop(false);
    };
    watch.Start();
  }

  // Fades out over about a second (when called from the window)
  public static void Finish() { Stop(true); }

  static void Stop(bool smooth) {
    if (!Playing) return;
    Playing = false;
    if (watch != null) { watch.Stop(); watch.Dispose(); watch = null; }
    var p = player; player = null;
    Program.Try(() => { if (p != null) { p.Stop(); p.Dispose(); } });
    var s = song; song = null;
    if (s == null) return;
    if (!smooth) { Program.Try(s.Close); return; }
    volume = 1000;
    fade = new System.Windows.Forms.Timer { Interval = 40 };
    fade.Tick += delegate {
      volume -= 50;
      Program.Try(() => s.Volume(volume));
      if (volume > 0) return;
      fade.Stop(); fade.Dispose();
      Program.Try(s.Close);
    };
    fade.Start();
  }

  // Netbeast is closing: stop at once
  public static void StopNow() { if (fade != null) Program.Try(fade.Stop); Stop(false); Program.Try(() => new SongPlayer().Close()); }
}
