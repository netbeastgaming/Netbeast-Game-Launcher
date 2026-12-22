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
    var track = new RectangleF(150, 422, 500, 6);
    using (var shape = Theme.Round(track, 3)) using (var b = new SolidBrush(Color.FromArgb((int)(70 * fade), 255, 255, 255))) g.FillPath(b, shape);
    if (p > 0.005f) {
      var fill = new RectangleF(track.X, track.Y, Math.Max(6, track.Width * p), track.Height);
      using (var shape = Theme.Round(fill, 3))
      using (var b = new LinearGradientBrush(new RectangleF(track.X - 1, track.Y, track.Width + 2, track.Height), Molten, Gold, 0f)) g.FillPath(b, shape);
      // a soft glow at the leading edge
      using (var glow = new SolidBrush(Color.FromArgb((int)(120 * fade), Gold))) g.FillEllipse(glow, fill.Right - 7, track.Y - 4, 14, 14);
    }
    using (var font = new Font("Segoe UI", 8.5f, FontStyle.Bold))
    using (var dim = new SolidBrush(Color.FromArgb((int)(200 * fade), 205, 210, 230))) {
      string stage = p < 0.3f ? "Starting up" : p < 0.6f ? "Loading your library" : p < 0.95f ? "Almost ready" : "Ready";
      g.DrawString(stage + "\u2026", font, dim, track.X, track.Y - 20);
      using (var right = new StringFormat { Alignment = StringAlignment.Far })
        g.DrawString((int)Math.Round(p * 100) + "%", font, dim, new RectangleF(track.X, track.Y - 20, track.Width, 18), right);
    }
  }

  // ---- fixed random layouts, made once ----
  static float[] sparkAngle, sparkSpeed, sparkSize, emberX, emberSpeed, emberPhase, inAngle, inStart, inDist;
  static FontFamily titleFont;
  const float Cx = 400, Cy = 220, Hit = 3.0f; // centre of the screen, moment of impact
  // the eight armour plates lock in on these beats (the music's anvil strikes land on the same times)
  public static readonly float[] PlateTimes = { 1.55f, 1.75f, 1.95f, 2.15f, 2.35f, 2.5f, 2.65f, 2.8f };

  static void Setup() {
    var r = new Random(42);
    sparkAngle = new float[130]; sparkSpeed = new float[130]; sparkSize = new float[130];
    for (int i = 0; i < 130; i++) { sparkAngle[i] = (float)(r.NextDouble() * Math.PI * 2); sparkSpeed[i] = 160 + (float)r.NextDouble() * 560; sparkSize[i] = 1.2f + (float)r.NextDouble() * 3; }
    emberX = new float[70]; emberSpeed = new float[70]; emberPhase = new float[70];
    for (int i = 0; i < 70; i++) { emberX[i] = (float)r.NextDouble() * 800; emberSpeed[i] = 25 + (float)r.NextDouble() * 80; emberPhase[i] = (float)r.NextDouble() * 10; }
    inAngle = new float[160]; inStart = new float[160]; inDist = new float[160];
    for (int i = 0; i < 160; i++) { inAngle[i] = (float)(r.NextDouble() * Math.PI * 2); inStart[i] = 1.0f + (float)r.NextDouble() * 1.8f; inDist[i] = 260 + (float)r.NextDouble() * 260; }
    try { titleFont = new FontFamily("Arial Black"); } catch { titleFont = new FontFamily("Arial"); }
  }

  static float Clamp(float x) { return Math.Max(0, Math.Min(1, x)); }
  static float EaseOut(float x) { x = Clamp(x); return 1 - (float)Math.Pow(1 - x, 3); }
  static float EaseIn(float x) { x = Clamp(x); return x * x * x; }
  static float Back(float x) { x = Clamp(x); const float c = 2.2f; return 1 + (c + 1) * (float)Math.Pow(x - 1, 3) + c * (float)Math.Pow(x - 1, 2); }
  static Color A(int a, Color c) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }

  static readonly Color Purple = Color.FromArgb(140, 80, 255), Cyan = Color.FromArgb(0, 220, 255), Gold = Color.FromArgb(255, 196, 40),
    Molten = Color.FromArgb(255, 110, 20), Steel = Color.FromArgb(150, 160, 180), HotWhite = Color.FromArgb(255, 240, 210);

  // "The forge": a power core ignites, molten sparks rush in, armour plates slam around it, and NETBEAST is struck from steel
  public static void Scene(Graphics g, float t) {
    if (sparkAngle == null) Setup();
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.Clear(Color.FromArgb(6, 7, 10));

    // camera shake: a knock on each plate, a big kick on impact
    float shake = 0;
    foreach (var pt in PlateTimes) if (t >= pt && t < pt + 0.12f) shake = Math.Max(shake, 4 * (1 - (t - pt) / 0.12f));
    if (t >= Hit && t < Hit + 0.7f) shake = Math.Max(shake, (Hit + 0.7f - t) / 0.7f * 16);
    var jolt = new Random((int)(t * 60));
    g.TranslateTransform((float)(jolt.NextDouble() * 2 - 1) * shake, (float)(jolt.NextDouble() * 2 - 1) * shake);

    // furnace glow behind everything
    float heat = t < Hit ? 0.15f + 0.6f * EaseIn((t - 0.4f) / (Hit - 0.4f)) : 1 - 0.45f * Clamp((t - Hit) / 2);
    heat = Math.Min(1, heat * (1 + 0.35f * Beat(t)));                                   // the whole furnace breathes with the music
    using (var path = new GraphicsPath()) {
      path.AddEllipse(Cx - 520, Cy - 330, 1040, 660);
      using (var glow = new PathGradientBrush(path) { CenterColor = A((int)(160 * heat), Color.FromArgb(150, 50, 10)), SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) } })
        g.FillPath(glow, path);
    }

    Grid(g, t);
    Fire(g, t);
    Core(g, t);
    Inflow(g, t);
    Plates(g, t);
    Impact(g, t);
    Embers(g, t);
    if (t >= Hit) Title(g, t);
    if (t > 4.3f) Tagline(g, t);
    if (t > 4.6f) PoweredBy(g, t);

    g.ResetTransform();
    // white-hot flash on impact
    if (t >= Hit && t < Hit + 0.4f) using (var b = new SolidBrush(A((int)(255 * (1 - (t - Hit) / 0.4f)), HotWhite))) g.FillRectangle(b, 0, 0, 800, 450);
    // letterbox bars and fades
    using (var bars = new SolidBrush(Color.Black)) { g.FillRectangle(bars, 0, 0, 800, 28); g.FillRectangle(bars, 0, 422, 800, 28); }
    float dark = Math.Max(Clamp(1 - t / 0.3f), Clamp((t - (Length - 0.6f)) / 0.6f));
    if (dark > 0) using (var b = new SolidBrush(A((int)(255 * dark), Color.Black))) g.FillRectangle(b, 0, 0, 800, 450);
  }

  static PointF[] Hexagon(float cx, float cy, float r, float turn) {
    var pts = new PointF[6];
    for (int i = 0; i < 6; i++) { double a = turn + i * Math.PI / 3; pts[i] = new PointF(cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r); }
    return pts;
  }

  // A faint hexagon grid that fades in, then pulses away from the centre on impact
  static void Grid(Graphics g, float t) {
    float a = t < Hit ? Clamp((t - 0.2f) / 1.2f) * 0.5f : Math.Max(0.12f, 0.5f - (t - Hit) * 0.3f);
    if (a <= 0) return;
    float size = 34, w = size * 1.732f;
    for (int row = -1; row < 16; row++)
      for (int col = -1; col < 14; col++) {
        float x = col * w + (row % 2 == 0 ? 0 : w / 2), y = row * size * 1.5f;
        float d = (float)Math.Sqrt((x - Cx) * (x - Cx) + (y - Cy) * (y - Cy));
        float wave = t >= Hit ? Math.Max(0, 1 - Math.Abs(d - (t - Hit) * 700) / 60) : 0;   // impact ring travelling outwards
        int alpha = (int)(255 * a * (0.25f + 0.75f * Math.Max(0, 1 - d / 520)) * 0.35f + 200 * wave);
        using (var pen = new Pen(A(alpha, wave > 0.05f ? Molten : Steel), 1))
          g.DrawPolygon(pen, Hexagon(x, y, size, (float)Math.PI / 6));
      }
  }

  // The power core: six segments light up one by one, rings turn around it, and it heats to white
  static void Core(Graphics g, float t) {
    if (t < 0.3f || t > Hit + 0.15f) return;
    float lit = Clamp((t - 0.4f) / 1.0f) * 6;        // segments lit
    float hot = EaseIn((t - 1.4f) / (Hit - 1.4f));    // orange to white-hot
    var col = Color.FromArgb(255, (int)(110 + 140 * hot), (int)(20 + 200 * hot));
    float r = 46;
    // turning HUD rings
    for (int i = 0; i < 3; i++) {
      float rr = r + 26 + i * 18, spin = t * (i % 2 == 0 ? 70 : -50) + i * 40;
      using (var pen = new Pen(A((int)(150 * Clamp((t - 0.3f) / 0.5f)), i == 1 ? Steel : col), i == 0 ? 3 : 1.5f))
        for (int k = 0; k < 3; k++) g.DrawArc(pen, Cx - rr, Cy - rr, rr * 2, rr * 2, spin + k * 120, 70);
    }
    // segments
    var outer = Hexagon(Cx, Cy, r, -(float)Math.PI / 2);
    var inner = Hexagon(Cx, Cy, r * 0.55f, -(float)Math.PI / 2);
    for (int i = 0; i < 6; i++) {
      float on = Clamp(lit - i);
      var seg = new[] { outer[i], outer[(i + 1) % 6], inner[(i + 1) % 6], inner[i] };
      using (var b = new SolidBrush(on > 0 ? A((int)(80 + 175 * on), col) : Color.FromArgb(40, 44, 54))) g.FillPolygon(b, seg);
      using (var pen = new Pen(Color.FromArgb(20, 22, 28), 3)) g.DrawPolygon(pen, seg);
    }
    // the centre glows hotter as the forge fills
    float glow = 8 + 30 * hot;
    using (var b = new SolidBrush(A((int)(120 + 135 * hot), HotWhite))) g.FillEllipse(b, Cx - glow / 2, Cy - glow / 2, glow, glow);
    for (int i = 1; i <= 3; i++) using (var b = new SolidBrush(A((int)(40 * Clamp(lit / 6) + 30 * hot), Molten))) g.FillEllipse(b, Cx - r - i * 16, Cy - r - i * 16, (r + i * 16) * 2, (r + i * 16) * 2);
  }

  // Molten sparks streaming in towards the core, faster as the impact nears
  static void Inflow(Graphics g, float t) {
    if (t < 1.0f || t > Hit) return;
    for (int i = 0; i < inAngle.Length; i++) {
      float p = (t - inStart[i]) / 0.55f;
      if (p < 0 || p > 1) continue;
      float d = inDist[i] * (1 - EaseIn(p)), tail = 18 + 40 * p;
      float cos = (float)Math.Cos(inAngle[i]), sin = (float)Math.Sin(inAngle[i]) * 0.7f;
      using (var pen = new Pen(A((int)(230 * Math.Min(1, p * 3)), i % 3 == 0 ? HotWhite : i % 3 == 1 ? Gold : Molten), 1.5f + p * 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        g.DrawLine(pen, Cx + cos * d, Cy + sin * d, Cx + cos * (d + tail), Cy + sin * (d + tail));
    }
  }

  // Eight steel plates fly in from the edges and lock around the core, each with a spark flash
  static void Plates(Graphics g, float t) {
    if (t < 1.25f || t > Hit + 0.05f) return;
    for (int i = 0; i < PlateTimes.Length; i++) {
      float lockAt = PlateTimes[i], p = (t - (lockAt - 0.3f)) / 0.3f;
      if (p < 0) continue;
      double a = i * Math.PI / 4 - Math.PI / 2;
      float fly = (1 - EaseIn(Clamp(p))) * 420;
      float r0 = 112 + fly, r1 = 150 + fly, half = 0.33f;
      var plate = new[] {
        new PointF(Cx + (float)Math.Cos(a - half) * r0, Cy + (float)Math.Sin(a - half) * r0),
        new PointF(Cx + (float)Math.Cos(a - half * 0.8) * r1, Cy + (float)Math.Sin(a - half * 0.8) * r1),
        new PointF(Cx + (float)Math.Cos(a + half * 0.8) * r1, Cy + (float)Math.Sin(a + half * 0.8) * r1),
        new PointF(Cx + (float)Math.Cos(a + half) * r0, Cy + (float)Math.Sin(a + half) * r0) };
      using (var b = new LinearGradientBrush(new RectangleF(Cx - r1, Cy - r1, r1 * 2, r1 * 2), Color.FromArgb(205, 212, 225), Color.FromArgb(70, 76, 92), (float)(a * 180 / Math.PI))) g.FillPolygon(b, plate);
      using (var pen = new Pen(Color.FromArgb(230, 240, 250), 1.2f)) g.DrawPolygon(pen, plate);
      float since = t - lockAt;
      if (since >= 0 && since < 0.18f) {   // spark flash where it locks
        float x = Cx + (float)Math.Cos(a) * 112, y = Cy + (float)Math.Sin(a) * 112, k = 1 - since / 0.18f;
        using (var b = new SolidBrush(A((int)(120 * k), Gold))) g.FillEllipse(b, x - 14 * k, y - 14 * k, 28 * k, 28 * k);
        using (var b = new SolidBrush(A((int)(255 * k), HotWhite))) g.FillEllipse(b, x - 5 * k, y - 5 * k, 10 * k, 10 * k);
      }
    }
  }

  // Shockwave rings and a burst of molten sparks on impact
  static void Impact(Graphics g, float t) {
    float p = t - Hit;
    if (p < 0) return;
    for (int i = 0; i < 3; i++) {
      float q = (p - i * 0.12f) / 0.9f;
      if (q < 0 || q > 1) continue;
      float r = 20 + EaseOut(q) * 620;
      using (var pen = new Pen(A((int)(230 * (1 - q)), i == 1 ? Molten : i == 2 ? Steel : HotWhite), 6 * (1 - q) + 1)) g.DrawEllipse(pen, Cx - r, Cy - r * 0.42f, r * 2, r * 0.84f);
    }
    if (p > 1.8f) return;
    for (int i = 0; i < sparkAngle.Length; i++) {
      float dist = sparkSpeed[i] * p * (1 - p * 0.3f), drop = 160 * p * p;
      float x = Cx + (float)Math.Cos(sparkAngle[i]) * dist, y = Cy + (float)Math.Sin(sparkAngle[i]) * dist * 0.6f + drop;
      float fade = 1 - p / 1.8f;
      var col = i % 4 == 0 ? Gold : i % 4 == 1 ? Molten : i % 4 == 2 ? HotWhite : Color.FromArgb(255, 70, 30);
      using (var b = new SolidBrush(A((int)(255 * fade), col))) g.FillEllipse(b, x - sparkSize[i], y - sparkSize[i], sparkSize[i] * 2, sparkSize[i] * 2);
    }
  }

  // Glowing embers rising from the bottom after impact
  // Forge fire along the bottom: low flames that grow with the heat, a burst up the screen on impact, then a steady burn.
  // Three layers (deep red, orange, white-hot core), each a flickering row of flame tongues.
  // How hard the music is hitting right now: the heartbeat's lub-dub, each anvil strike, and the groove's kick and snare.
  // Built from the same timings the music uses, so the picture moves with what you hear.
  internal static bool BuiltInMusic = false;    // the fire leaps with the beats of Netbeast's own track only (another song can't be followed)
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

  static void Fire(Graphics g, float t) {
    if (t < 0.35f) return;
    float beat = Beat(t);
    float grow = t < Hit ? 0.25f + 0.75f * EaseIn((t - 0.35f) / (Hit - 0.35f)) : 0;
    float burst = t >= Hit ? (float)Math.Exp(-(t - Hit) * 2.2f) : 0;              // the blast, dying down
    float size = (t < Hit ? grow : 0.55f + 1.6f * burst) * (1 + (t < Hit ? 0.45f : 0.9f) * beat);   // steady burn afterwards; every beat makes it leap
    float fadeIn = Clamp((t - 0.35f) / 0.5f);
    const float floor = 424;
    var layers = new[] {
      new { Scale = 1.00f, Speed = 1.0f, Top = Color.FromArgb(0, 150, 20, 0), Bottom = Color.FromArgb(200, 190, 40, 5) },
      new { Scale = 0.70f, Speed = 1.35f, Top = Color.FromArgb(0, 255, 110, 20), Bottom = Color.FromArgb(225, 255, 120, 20) },
      new { Scale = 0.40f, Speed = 1.8f, Top = Color.FromArgb(0, 255, 220, 120), Bottom = Color.FromArgb(235, 255, 236, 180) } };
    foreach (var L in layers) {
      float maxH = 150 * size * L.Scale;
      if (maxH < 2) continue;
      var pts = new List<PointF> { new PointF(-10, floor) };
      for (float x = -10; x <= 810; x += 8) {
        double tt = t * L.Speed;
        // tongues: sharp peaks that drift and flicker, a slow swell across the width, and a hint of the core's position
        double tongues = Math.Pow(Math.Max(0, Math.Sin(x * 0.045 + tt * 6.1 + L.Scale * 3)), 3) * 0.55
                       + Math.Pow(Math.Max(0, Math.Sin(x * 0.083 - tt * 8.7 + 1.3)), 4) * 0.35
                       + Math.Pow(Math.Max(0, Math.Sin(x * 0.021 + tt * 3.3 + 2.1)), 2) * 0.30;
        double swell = 0.55 + 0.45 * Math.Sin(x * 0.006 + tt * 1.7) * Math.Sin(tt * 2.3 + x * 0.002);
        double centre = 1 + 0.6 * Math.Exp(-Math.Pow((x - Cx) / 170.0, 2));            // hottest under the core
        float h = (float)(maxH * (0.25 + tongues) * swell * centre);
        pts.Add(new PointF(x, floor - h));
      }
      pts.Add(new PointF(810, floor));
      var box = new RectangleF(0, floor - maxH * 2.2f - 2, 800, maxH * 2.2f + 4);
      using (var brush = new LinearGradientBrush(box, A((int)(L.Top.A * fadeIn), L.Top), A((int)(L.Bottom.A * fadeIn), L.Bottom), 90f))
        g.FillPolygon(brush, pts.ToArray());
    }
    // heat glow on the floor of the frame
    using (var path = new GraphicsPath()) {
      path.AddEllipse(Cx - 460, floor - 90, 920, 180);
      using (var glow = new PathGradientBrush(path) { CenterColor = A((int)((110 + 90 * Math.Min(1, beat)) * fadeIn * Math.Min(1, size)), Color.FromArgb(255, 120, 30)), SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) } })
        g.FillPath(glow, path);
    }
  }

  static void Embers(Graphics g, float t) {
    if (t < 0.6f) return;
    float a = t < Hit ? 0.45f * Clamp((t - 0.6f) / 0.8f) : 0.45f + 0.55f * Clamp((t - Hit) / 0.6f);   // a few sparks rise from the fire from the start
    for (int i = 0; i < emberX.Length; i++) {
      if (t < Hit && i % 2 == 1) continue;                                          // fewer before the impact
      float y = 450 - ((t - 0.6f) * emberSpeed[i] + emberPhase[i] * 40) % 460;
      float x = emberX[i] + (float)Math.Sin(t * 1.5f + emberPhase[i]) * 12;
      float s = 1.5f + (i % 3);
      using (var b = new SolidBrush(A((int)(190 * a * (y / 450f)), i % 3 == 0 ? Gold : Molten))) g.FillEllipse(b, x, y, s, s);
    }
  }

  // The Netbeast logo is struck in the forge: slams in, glows white-hot, cools to its own colours, and a shine sweeps across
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

  static void Title(Graphics g, float t) {
    var logo = AppLogo.Image;
    if (logo == null) { TitleText(g, t); return; }
    float p = t - Hit;
    float scale = 3.4f - 2.4f * Back(p / 0.5f);
    var box = LogoBox(scale);
    float alpha = Clamp(p / 0.12f);
    float cool = Clamp((p - 0.2f) / 1.4f);           // 0 = glowing hot, 1 = cooled

    // heat glow behind the logo, fading as it cools
    using (var path = new GraphicsPath()) {
      path.AddEllipse(RectangleF.Inflate(box, box.Width * 0.18f, box.Height * 0.12f));
      using (var glow = new PathGradientBrush(path) { CenterColor = A((int)(150 * alpha * (1 - 0.65f * cool)), Molten), SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) } })
        g.FillPath(glow, path);
    }
    // the logo itself: white-hot at first, cooling to its own colours
    float hot = 0.85f * (1 - cool);
    var heat = Blend(HotWhite, Color.FromArgb(255, 150, 50), Clamp(p / 0.6f));
    var m = new System.Drawing.Imaging.ColorMatrix(new[] {
      new[] { 1 - hot, 0f, 0f, 0f, 0f }, new[] { 0f, 1 - hot, 0f, 0f, 0f }, new[] { 0f, 0f, 1 - hot, 0f, 0f },
      new[] { 0f, 0f, 0f, alpha, 0f }, new[] { heat.R / 255f * hot, heat.G / 255f * hot, heat.B / 255f * hot, 0f, 1f } });
    using (var look = new System.Drawing.Imaging.ImageAttributes()) {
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

    // molten drips falling from the bottom of the logo while it's still hot
    if (p > 0.2f && p < 2.6f) {
      var r = new Random(7);
      float bottom = box.Y + box.Height * 0.86f;
      for (int i = 0; i < 9; i++) {
        float x = box.X + box.Width * 0.2f + (float)r.NextDouble() * box.Width * 0.6f, start = 0.2f + (float)r.NextDouble() * 1.2f, q = p - start;
        if (q < 0 || q > 1.1f) continue;
        float y = bottom + 160 * q * q;
        using (var b = new SolidBrush(A((int)(230 * (1 - q / 1.1f)), i % 2 == 0 ? Gold : Molten))) g.FillEllipse(b, x - 2.5f, y, 5, 8);
      }
    }
  }

  // NETBEAST is struck from steel: slams in, glows molten at the edges, cools to chrome, and a shine sweeps across
  static void TitleText(Graphics g, float t) {     // (when the logo cannot be loaded)
    float p = t - Hit;
    float scale = 3.4f - 2.4f * Back(p / 0.5f);
    using (var path = new GraphicsPath()) {
      using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        path.AddString("NETBEAST", titleFont, (int)FontStyle.Bold, 92, new RectangleF(0, Cy - 70, 800, 140), fmt);
      using (var m = new Matrix()) { m.Translate(Cx, Cy); m.Scale(scale, scale); m.Translate(-Cx, -Cy); path.Transform(m); }
      var bounds = path.GetBounds();
      float alpha = Clamp(p / 0.12f);
      float cool = Clamp((p - 0.2f) / 1.4f);           // 0 = glowing hot, 1 = cooled steel

      // heat glow around the letters, fading as the metal cools
      foreach (var w in new[] { 28f, 16f, 7f })
        using (var pen = new Pen(A((int)((w > 20 ? 40 : w > 10 ? 70 : 130) * alpha * (1 - 0.6f * cool)), Molten), w) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);

      // steel fill: white-hot at first, cooling to brushed chrome
      var top = Blend(HotWhite, Color.FromArgb(245, 248, 255), cool);
      var mid = Blend(Color.FromArgb(255, 170, 60), Color.FromArgb(170, 180, 200), cool);
      var low = Blend(Color.FromArgb(220, 70, 10), Color.FromArgb(70, 78, 98), cool);
      using (var fill = new LinearGradientBrush(new RectangleF(bounds.X, bounds.Y - 1, bounds.Width, bounds.Height + 2), top, low, 90f)) {
        fill.InterpolationColors = new ColorBlend {
          Colors = new[] { A((int)(255 * alpha), top), A((int)(255 * alpha), mid), A((int)(255 * alpha), low), A((int)(255 * alpha), mid) },
          Positions = new[] { 0f, 0.48f, 0.52f, 1f } };
        g.FillPath(fill, path);
      }
      using (var edge = new Pen(A((int)(255 * alpha), Blend(Gold, Molten, cool)), 2) { LineJoin = LineJoin.Round }) g.DrawPath(edge, path);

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

      // molten drips falling from the bottom of the letters while they're still hot
      if (p > 0.2f && p < 2.6f) {
        var r = new Random(7);
        for (int i = 0; i < 9; i++) {
          float x = bounds.X + 20 + (float)r.NextDouble() * (bounds.Width - 40), start = 0.2f + (float)r.NextDouble() * 1.2f, q = p - start;
          if (q < 0 || q > 1.1f) continue;
          float y = bounds.Bottom - 6 + 180 * q * q;
          using (var b = new SolidBrush(A((int)(230 * (1 - q / 1.1f)), i % 2 == 0 ? Gold : Molten))) g.FillEllipse(b, x - 2.5f, y, 5, 8);
        }
      }
    }
  }

  static Color Blend(Color a, Color b, float k) {
    k = Clamp(k);
    return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
  }

  // Tagline typed out letter by letter with a blinking cursor
  // "POWERED BY" and a row of the real app icons installed on this PC (Spotify + the game launchers). Null/empty = nothing shown.
  internal static List<Bitmap> Powered;
  internal static bool poweredLoaded;
  static void EnsurePowered() {
    if (poweredLoaded) return;
    poweredLoaded = true;
    var list = new List<Bitmap>();
    Program.Try(() => {
      var sp = StoreIcons.Spotify(); if (sp != null) list.Add(sp);
      foreach (var s in new[] { "Steam", "Epic", "EA", "Ubisoft", "GOG", "Battle.net", "Rockstar", "Amazon" }) {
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
    float y = AppLogo.Image != null ? Cy + 138 : Cy + 100;
    using (var f = new Font("Arial", 7.5f, FontStyle.Bold))
    using (var fmt = new StringFormat { Alignment = StringAlignment.Center })
    using (var b = new SolidBrush(A((int)(170 * fade), Color.FromArgb(205, 210, 230))))
      g.DrawString("P O W E R E D   B Y", f, b, Cx, y, fmt);
    int size = 20, gap = 10, n = Powered.Count;
    float totalW = n * size + (n - 1) * gap;
    float ix = Cx - totalW / 2, iy = y + 18;
    var mode = g.InterpolationMode; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    using (var look = new System.Drawing.Imaging.ImageAttributes()) {
      look.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = fade });
      foreach (var icon in Powered) {
        if (icon != null) g.DrawImage(icon, new Rectangle((int)ix, (int)iy, size, size), 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, look);
        ix += size + gap;
      }
    }
    g.InterpolationMode = mode;
  }

  static void Tagline(Graphics g, float t) {
    const string text = "ALL YOUR GAMES.  ONE HUB.";
    int n = Math.Min(text.Length, (int)((t - 4.3f) * 20));
    using (var f = new Font("Arial", 14, FontStyle.Bold)) {
      var full = g.MeasureString(text, f);
      float x = Cx - full.Width / 2, y = AppLogo.Image != null ? Cy + 108 : Cy + 72;      // below the logo
      using (var b = new SolidBrush(Gold)) g.DrawString(text.Substring(0, n), f, b, x, y);
      if (((int)(t * 3)) % 2 == 0 || n < text.Length) {
        float w = g.MeasureString(text.Substring(0, n) + ".", f).Width - g.MeasureString(".", f).Width;
        using (var b = new SolidBrush(Molten)) g.FillRectangle(b, x + w + 4, y + 4, 10, 18);
      }
      using (var pen = new Pen(A(170, Molten), 2)) g.DrawLine(pen, Cx - full.Width / 2 * n / text.Length, y + 30, Cx + full.Width / 2 * n / text.Length, y + 30);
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
