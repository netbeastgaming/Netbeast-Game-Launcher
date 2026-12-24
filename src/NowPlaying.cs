// Netbeast - knowing which game is running, and the "Now playing" banner
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

static class PlayTracker {
  public static Game Current;
  public static DateTime Started;
  public static volatile bool Detected;
  public static volatile HashSet<string> GameNames = new HashSet<string>();   // program names of the game being played
  public static event Action Changed;
  public static volatile LaunchWait Wait;              // launched but not running yet: what it's waiting for, or null
  public static event Action WaitChanged;
  static void SetWait(LaunchWait w) { var was = Wait; if (w == null ? was == null : w.Same(was)) return; Wait = w; var c = WaitChanged; if (c != null) Program.Try(() => c()); }
  public static int Session { get { return session; } }
  static int session;
  static readonly string[] skip = { "setup", "crash", "redist", "unins", "prereq", "helper", "report", "anticheat", "launcher" };

  public static void Begin(Game g) {
    int mine = Interlocked.Increment(ref session);
    Current = g; Started = DateTime.Now; Detected = false; SetWait(null);
    PlayHistory.Started(g);
    AntiMicro.GameStarted(g);                              // its keyboard/mouse mapping, if it has one
    Display.GameStarted(g);                                // switch to the game's display profile (resolution/refresh), if it has one
    Plugins.GameStarted(g);                                // user-defined game tools (overlays, mappers, recorders\u2026)
    StreamerMode.GameStarted(g);                           // stream title and category, when streamer mode is on
    Discord.Playing(g);                                    // show "Playing <game>" on your Discord profile, if enabled
    Discord.Announce(g, true);                              // post "Now playing" to a Discord channel via webhook, if enabled (works without the Discord app)
    Raise();
    new Thread(() => Watch(g, mine)) { IsBackground = true }.Start();
  }

  public static void End() { Interlocked.Increment(ref session); var was = Current; Current = null; Detected = false; SetWait(null); AntiMicro.GameEnded(was); Display.GameEnded(was); Plugins.GameEnded(was); if (was != null) { StreamerMode.GameEnded(); Discord.Clear(); } Raise(); }

  static void Raise() { var c = Changed; if (c != null) Program.Try(() => c()); }

  // Program names that would show the game is running
  static HashSet<string> Names(Game g) {
    var names = new HashSet<string>();
    Action<string> add = n => {
      n = n.ToLowerInvariant();
      if (Program.Linux && n.Length > 15) n = n.Substring(0, 15);   // Linux shortens process names
      names.Add(n);
    };
    Program.Try(() => {
      var files = new List<string>();
      if (!string.IsNullOrEmpty(g.WatchExe)) files.Add(g.WatchExe);   // emulators: watch the emulator
      else if (g.Folder != null && Directory.Exists(g.Folder)) {
        files.AddRange(Directory.EnumerateFiles(g.Folder, "*.exe", SearchOption.AllDirectories));
        if (Program.Linux) files.AddRange(Directory.EnumerateFiles(g.Folder).Where(f => Path.GetExtension(f) == "" || f.EndsWith(".x86_64")));
      } else if (g.Target != null && File.Exists(g.Target)) files.Add(g.Target);
      foreach (var f in files) {
        var name = Path.GetFileName(f);
        if (skip.Any(s => name.ToLowerInvariant().Contains(s))) continue;
        add(Path.GetFileNameWithoutExtension(name)); add(name);
      }
    });
    return names;
  }

  static readonly HashSet<int> boosted = new HashSet<int>();

  // True if any of the game's programs is running; also raises their priority if that's turned on
  static bool Running(Game g, HashSet<string> names) {
    if (names.Count == 0) return false;
    bool found = false;
    foreach (var p in Process.GetProcesses()) {
      string n = null;
      try { n = p.ProcessName.ToLowerInvariant(); } catch { }
      if (n != null && names.Contains(n) && FromGame(p, g)) { found = true; Boost(p); }
      p.Dispose();
    }
    return found;
  }

  // A process whose name matches a game exe only counts if it actually runs from that game's folder.
  // This stops an unrelated or background process that merely shares a name from leaving the "now playing"
  // badge stuck on after the game has closed. If the path can't be read (access denied), trust the name.
  static bool FromGame(Process p, Game g) {
    if (Program.Linux) return true;
    try {
      string path = null;
      try { if (p.MainModule != null) path = p.MainModule.FileName; } catch { }
      if (string.IsNullOrEmpty(path)) return true;                       // can't see it: fall back to the name match
      path = path.ToLowerInvariant();
      if (!string.IsNullOrEmpty(g.Folder)) return path.StartsWith(g.Folder.ToLowerInvariant());
      if (!string.IsNullOrEmpty(g.WatchExe)) return path.EndsWith("\\" + g.WatchExe.ToLowerInvariant()) || path.Contains(g.WatchExe.ToLowerInvariant());
      if (!string.IsNullOrEmpty(g.Target)) return path == g.Target.ToLowerInvariant();
      return true;
    } catch { return true; }
  }

  static void Boost(Process p) {
    if (Program.Linux || Settings.Priority == "Normal") return;
    lock (boosted) { if (boosted.Contains(p.Id)) return; boosted.Add(p.Id); }
    // some games (often ones with anti-cheat) don't allow this; they're simply left as they are
    Program.Try(() => p.PriorityClass = Settings.Priority == "High" ? ProcessPriorityClass.High : ProcessPriorityClass.AboveNormal);
  }

  static void Watch(Game g, int mine) {
    try {
      var names = Names(g);
      PlayTracker.GameNames = names;
      // wait up to 3 minutes for the game to start (sign-ins, first-time setup), and for as long as its launcher is updating it
      DateTime began = DateTime.UtcNow, quiet = began; DateTime? done = null; bool updated = false;
      while (!Running(g, names)) {
        if (session != mine) return;
        var now = DateTime.UtcNow; var w = GameUpdate.Check(g);
        if (w != null && w.What == LaunchWait.Kind.Updating) { updated = true; done = null; quiet = now; }
        else if (w != null) { if ((now - began).TotalMinutes < 20) quiet = now; }                    // waiting its turn
        else if (updated && done == null) { done = quiet = now; names = Names(g); PlayTracker.GameNames = names; }      // (an update can bring new program files)
        if ((now - quiet).TotalMinutes > 3) break;
        if (w == null && done != null) w = new LaunchWait { Game = g, What = LaunchWait.Kind.Done };
        else if (w == null && names.Count > 0 && (now - began).TotalSeconds > 25) w = new LaunchWait { Game = g, What = LaunchWait.Kind.Slow };
        if (w == null || !w.Busy || (now - began).TotalSeconds > 3) SetWait(w);
        Thread.Sleep(2000);
      }
      if (session != mine) return;
      if (!Running(g, names)) {                      // never saw it start
        End();
        if (names.Count > 0 && session == mine + 1) { SetWait(new LaunchWait { Game = g, What = LaunchWait.Kind.GaveUp }); }
        return;
      }
      if (updated) Started = DateTime.Now;             // the update isn't time played
      SetWait(null);
      Detected = true; PerfReport.Begin(g); Raise();
      // then until it has been closed for about 4 seconds
      var seen = DateTime.Now;
      // poll every 2s and clear after 2 misses (~4s) so the app reflects a closed game quickly, with a small buffer against brief gaps
      for (int gone = 0; session == mine && gone < 2; ) { Thread.Sleep(2000); if (Running(g, names)) { gone = 0; seen = DateTime.Now; } else gone++; }
      PerfReport.End(g, seen - Started);
      PlayHistory.Finished(g, seen - Started);          // record time played, even if the banner was closed early
      Discord.Clear();                                   // remove the Discord presence now the game has closed
      Discord.Announce(g, false);                         // post "Finished playing" to the Discord channel, if that's on
      Saves.AfterPlaying(g);                             // back up its saves, when that's turned on
      if (session == mine) End();
    } catch { }
  }
}

class NowPlayingBar : Control {
  readonly System.Windows.Forms.Timer pulse = new System.Windows.Forms.Timer { Interval = 50 };
  RectangleF closeBox;
  bool overClose;

  public NowPlayingBar() {
    Dock = DockStyle.Top; Height = 84; DoubleBuffered = true; Visible = false;
    Padding = new Padding(22, 8, 22, 6);
    SetStyle(ControlStyles.ResizeRedraw, true);
    pulse.Tick += delegate { Invalidate(); };
  }

  protected override void Dispose(bool disposing) { if (disposing) pulse.Dispose(); base.Dispose(disposing); }

  public void Refresh2() {
    Visible = PlayTracker.Current != null;
    if (Visible) pulse.Start(); else pulse.Stop();
    Invalidate();
  }

  protected override void OnMouseMove(MouseEventArgs e) {
    base.OnMouseMove(e);
    bool over = closeBox.Contains(e.Location);
    if (over != overClose) { overClose = over; Cursor = over ? Cursors.Hand : Cursors.Default; Invalidate(); }
  }
  protected override void OnMouseClick(MouseEventArgs e) {
    base.OnMouseClick(e);
    if (closeBox.Contains(e.Location)) PlayTracker.End();
  }

  protected override void OnPaint(PaintEventArgs e) {
    try { Draw(e.Graphics); } catch { }
  }

  void Draw(Graphics g) {
    var game = PlayTracker.Current; var wait = PlayTracker.Wait;
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    g.Clear(Theme.Bg);
    if (game == null) return;
    var card = new RectangleF(22, 8, Width - 44, Height - 16);
    using (var shape = Theme.Round(card, 12)) {
      using (var back = new LinearGradientBrush(card, Color.FromArgb(28, 70, 52), Color.FromArgb(30, 26, 60), 0f)) g.FillPath(back, shape);
      using (var pen = new Pen(Color.FromArgb(120, 60, 220, 130))) g.DrawPath(pen, shape);
    }
    // cover thumbnail
    var thumb = new RectangleF(card.X + 10, card.Y + 6, 39, card.Height - 12);
    using (var p = Theme.Round(thumb, 6)) {
      g.SetClip(p);
      if (game.Cover != null) g.DrawImage(game.Cover, thumb);
      else {
        using (var b = new LinearGradientBrush(thumb, Theme.StoreColor(game.Store), Theme.Panel, 90f)) g.FillRectangle(b, thumb);
        if (game.Logo != null) g.DrawImage(game.Logo, thumb.X + 4, thumb.Y + thumb.Height / 2 - 15, 31, 31);
        else using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
          g.DrawString(game.Name.Substring(0, 1).ToUpper(), Theme.Font(14, FontStyle.Bold), Brushes.White, thumb, mid);
      }
      g.ResetClip();
    }
    // pulsing "now playing"
    float x = thumb.Right + 16;
    double wave = (Math.Sin(Environment.TickCount / 180.0) + 1) / 2;
    var green = Color.FromArgb(70, 230, 140);
    using (var glow = new SolidBrush(Color.FromArgb((int)(60 + 80 * wave), green))) g.FillEllipse(glow, x - 3, card.Y + 13, 14, 14);
    using (var dot = new SolidBrush(green)) g.FillEllipse(dot, x + 1, card.Y + 17, 6, 6);
    using (var b = new SolidBrush(green)) g.DrawString(PlayTracker.Detected ? "NOW PLAYING" : wait != null ? wait.Word : "STARTING\u2026", Theme.Font(8.5f, FontStyle.Bold), b, x + 14, card.Y + 11);
    using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
      g.DrawString(game.Name, Theme.Font(14, FontStyle.Bold), Brushes.White, new RectangleF(x - 2, card.Y + 28, card.Right - x - 240, 28), fmt);

    // right side: time played, store, close
    var span = DateTime.Now - PlayTracker.Started;
    string time = span.TotalHours >= 1 ? (int)span.TotalHours + "h " + span.Minutes + "m" : span.Minutes + "m " + span.Seconds.ToString("00") + "s";
    using (var right = new StringFormat { Alignment = StringAlignment.Far }) {
      using (var dim = new SolidBrush(Color.FromArgb(200, 210, 225))) g.DrawString(PlayTracker.Detected ? "Playing for" : "Launched", Theme.Font(8.5f), dim, card.Right - 52, card.Y + 14, right);
      g.DrawString(time, Theme.Font(13, FontStyle.Bold), Brushes.White, card.Right - 52, card.Y + 30, right);
    }
    closeBox = new RectangleF(card.Right - 40, card.Y + card.Height / 2 - 14, 28, 28);
    using (var b = new SolidBrush(overClose ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(30, 255, 255, 255))) g.FillEllipse(b, closeBox);
    using (var pen = new Pen(Color.White, 2)) {
      g.DrawLine(pen, closeBox.X + 9, closeBox.Y + 9, closeBox.Right - 9, closeBox.Bottom - 9);
      g.DrawLine(pen, closeBox.Right - 9, closeBox.Y + 9, closeBox.X + 9, closeBox.Bottom - 9);
    }
  }
}
