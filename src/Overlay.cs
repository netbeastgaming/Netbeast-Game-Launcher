// Netbeast - a small always-on-top overlay that shows CPU temperature and FPS over a running game.
// It is click-through (never steals input or focus) and shows only while a game is running.
// It draws over borderless/windowed games; it can't draw over a game in exclusive full-screen (Windows limitation).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Overlay {
  static OverlayForm form;

  // Called from the UI thread as FPS updates. gameOn false (or the feature off) hides it.
  public static void Update(bool gameOn, int fps, int cpuTemp) {
    if (Program.Linux) return;
    if (!Settings.Overlay || !gameOn || (fps < 0 && cpuTemp < 0)) { Hide(); return; }
    Program.Try(() => {
      if (form == null || form.IsDisposed) form = new OverlayForm();
      form.Set(fps, cpuTemp);
      form.Place();
      if (!form.Visible) form.ShowNoActivate();
    });
  }

  public static void Hide() {
    if (form != null && !form.IsDisposed && form.Visible) Program.Try(() => form.Hide());
  }

  // Flash the overlay with sample values for a few seconds, so you can see it works and where it appears.
  public static void Preview() {
    if (Program.Linux || !Settings.Overlay) return;
    Program.Try(() => {
      if (form == null || form.IsDisposed) form = new OverlayForm();
      form.Set(55, 120);
      form.Place();
      if (!form.Visible) form.ShowNoActivate();
      var t = new System.Windows.Forms.Timer { Interval = 4000 };
      t.Tick += delegate { t.Stop(); t.Dispose(); if (PlayTracker.Current == null) Hide(); };   // keep it up if a game is actually running
      t.Start();
    });
  }

  public static void Close() {
    if (form != null && !form.IsDisposed) Program.Try(() => { form.Hide(); form.Dispose(); });
    form = null;
  }
}

class OverlayForm : Form {
  const int WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8;
  const int SW_SHOWNOACTIVATE = 4;
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte alpha, uint flags);
  const uint LWA_ALPHA = 2;

  int fps = -1, temp = -1;

  public OverlayForm() {
    FormBorderStyle = FormBorderStyle.None;
    StartPosition = FormStartPosition.Manual;
    ShowInTaskbar = false;
    TopMost = true;
    DoubleBuffered = true;
    BackColor = Color.FromArgb(18, 18, 24);
    Size = new Size(132, 64);
    SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
  }

  protected override bool ShowWithoutActivation { get { return true; } }

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    // A WS_EX_LAYERED window is invisible until its alpha is set. Make it fully opaque (the box paints its own look).
    Program.Try(() => SetLayeredWindowAttributes(Handle, 0, 255, LWA_ALPHA));
  }

  protected override CreateParams CreateParams {
    get {
      var cp = base.CreateParams;
      cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
      return cp;
    }
  }

  public void ShowNoActivate() { if (!Visible) Visible = true; }   // ShowWithoutActivation keeps focus on the game

  public void Set(int newFps, int newTemp) {
    if (newFps == fps && newTemp == temp) return;
    fps = newFps; temp = newTemp;
    if (IsHandleCreated) Invalidate();
  }

  // Put it in a corner of the screen the game is on (the screen under the foreground window).
  public void Place() {
    var scr = Screen.FromHandle(GetForegroundWindow()) ?? Screen.PrimaryScreen;
    var a = scr.Bounds; int m = 16;
    int x, y;
    switch (Settings.OverlayCorner) {
      case 1: x = a.Right - Width - m; y = a.Top + m; break;               // top-right
      case 2: x = a.Left + m; y = a.Bottom - Height - m; break;            // bottom-left
      case 3: x = a.Right - Width - m; y = a.Bottom - Height - m; break;   // bottom-right
      default: x = a.Left + m; y = a.Top + m; break;                       // top-left
    }
    if (Location.X != x || Location.Y != y) Location = new Point(x, y);
    if (TopMost) { TopMost = false; TopMost = true; }                      // keep above the game
  }

  static Color FpsColor(int f) {
    return f >= 60 ? Color.FromArgb(80, 230, 150) : f >= 30 ? Color.FromArgb(240, 200, 90) : Color.FromArgb(255, 105, 105);
  }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics;
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    g.Clear(BackColor);
    using (var accent = new Pen(Color.FromArgb(70, 70, 90), 1)) g.DrawRectangle(accent, 0, 0, Width - 1, Height - 1);

    using (var label = new Font("Segoe UI", 8.5f, FontStyle.Regular))
    using (var value = new Font("Segoe UI", 13f, FontStyle.Bold))
    using (var dim = new SolidBrush(Color.FromArgb(150, 160, 175))) {
      int x = 12, y = 8;
      if (temp >= 0) {
        g.DrawString("CPU", label, dim, x, y + 3);
        using (var hot = new SolidBrush(temp >= 85 ? Color.FromArgb(255, 105, 105) : temp >= 70 ? Color.FromArgb(240, 200, 90) : Color.White))
          g.DrawString(temp + "\u00B0", value, hot, x + 38, y - 2);
        y += 26;
      }
      if (fps >= 0) {
        g.DrawString("FPS", label, dim, x, y + 3);
        using (var fb = new SolidBrush(FpsColor(fps)))
          g.DrawString(fps.ToString(), value, fb, x + 38, y - 2);
      }
    }
  }
}
