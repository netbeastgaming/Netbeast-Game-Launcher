// Netbeast - "Install": where to put an Epic or Steam game, how big it is, and how far along it is. Closing the window doesn't stop anything.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

class InstallWindow : Form {
  class Place { public string Folder, Show; public long Free; }
  readonly Game game; readonly bool steam; readonly Label sub = new Label(), line = new Label(), head = new Label(); readonly FlowLayoutPanel list = new FlowLayoutPanel(); readonly CheckBox voices = new CheckBox();
  readonly Button go, other, close, pause, drop; readonly Bar bar = new Bar(); readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 500 };
  List<Place> places = new List<Place>(); Place chosen; long need = -1, extra; Install job; string problem; bool launcher, asked; volatile bool gone;

  class Bar : Control {
    public int Percent = -1; public Bar() { DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics; using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, 0, 0, Width, Height); using (var a = new SolidBrush(Theme.Accent))
        if (Percent >= 0) g.FillRectangle(a, 0, 0, Width * Percent / 100f, Height); else { float t = (Environment.TickCount & 0x7fffffff) % 1600 / 1600f, x = Math.Max(0, t * 1.3f - 0.3f), z = Math.Min(1, t * 1.3f); g.FillRectangle(a, Width * x, 0, Width * (z - x), Height); }
    }
  }
  static Button Make(string text, int width, Color back) { var b = Theme.FlatButton(text, width, 36); b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; b.BackColor = back; b.UseMnemonic = false; return b; }

  InstallWindow(Game g) {
    game = g; steam = g.Store == "Steam"; job = Installs.For(g);
    Text = "Install " + g.Name; ClientSize = new Size(600, 400); FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10); DoubleBuffered = true; Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath)); Native.BlackTitleBar(this);
    head.SetBounds(156, 18, 424, 30); head.Font = Theme.Font(15, FontStyle.Bold); head.AutoEllipsis = true; head.UseMnemonic = false; head.Text = g.Name;
    sub.SetBounds(157, 50, 424, 40); sub.ForeColor = Color.Gainsboro; sub.Font = Theme.Font(9); sub.UseMnemonic = false;
    list.SetBounds(156, 96, 430, 196); list.FlowDirection = FlowDirection.TopDown; list.WrapContents = false; list.AutoScroll = true;
    voices.SetBounds(158, 296, 424, 22); voices.Font = Theme.Font(9); voices.ForeColor = Color.Gainsboro; voices.Visible = false; voices.CheckedChanged += delegate { Pick(chosen); };
    bar.SetBounds(158, 150, 418, 10); line.SetBounds(156, 172, 424, 80); line.ForeColor = Color.Gainsboro; line.UseMnemonic = false;
    close = Make("Close", 100, Theme.PanelHi); close.Location = new Point(480, 348); close.DialogResult = DialogResult.Cancel; CancelButton = close;
    go = Make("Install", 130, Theme.Accent); go.Location = new Point(342, 348); go.Click += delegate { Go(); };
    pause = Make("Pause", 130, Theme.Accent); pause.Location = new Point(342, 348); pause.Click += delegate { PauseOrOpen(); };
    other = Make("Other folder\u2026", 130, Theme.PanelHi); other.Location = new Point(20, 348); other.Click += delegate { Browse(); };
    drop = Make("Cancel install", 130, Theme.PanelHi); drop.Location = new Point(20, 348); drop.Click += delegate { Drop(); };
    foreach (var c in new Control[] { head, sub, list, voices, bar, line, close, go, pause, other, drop }) Controls.Add(c);
    tick.Tick += delegate { Look(); if (bar.Visible && bar.Percent < 0) bar.Invalidate(); }; tick.Start();
    FormClosed += delegate { gone = true; tick.Dispose(); }; Shown += delegate { if (job == null) Ask(); }; Look();
  }
  protected override void OnPaint(PaintEventArgs e) {
    base.OnPaint(e); var r = new Rectangle(20, 20, 116, 169); e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
    if (game.Cover != null) Program.Try(() => e.Graphics.DrawImage(game.Cover, r)); else using (var b = new SolidBrush(Theme.StoreColor(game.Store))) e.Graphics.FillRectangle(b, r);
    using (var p = new Pen(Theme.Line)) e.Graphics.DrawRectangle(p, r);
  }

  // How big it is, and the places it can go. The size comes from Epic or from Steam's own files
  void Ask() {
    asked = true; places = Places(); chosen = places.FirstOrDefault(); Fill(); Look();
    ThreadPool.QueueUserWorkItem(delegate {
      long n = 0, more = 0; string bad = null; bool own = false;
      try {
        if (steam) { string dir; if (!SteamInfo.Install(Path.Combine(Library.SteamRoot ?? "", "appcache", "appinfo.vdf"), game.AppId, out dir, out n)) { bad = "Steam hasn\u2019t told this PC enough about this game yet, so it has to be installed from Steam\u2019s own window."; own = true; } }
        else { var p = Installs.Prepare(game); foreach (var f in p.Files) if (EpicPlan.Foreign(f)) more += f.Size; else n += f.Size; }
      } catch (Exception x) { bad = x.Message; own = x is NotSupportedException; }
      Post(() => { need = n; extra = more; problem = bad; launcher = own; voices.Text = "Also voices in other languages (" + Storage.Size(extra) + " more)"; if (bad == null) { var fits = places.FirstOrDefault(p => p.Free > need + 500000000L); if (chosen == null || chosen.Free < need) chosen = fits ?? chosen; } Fill(); Look(); });
    });
  }
  void Post(Action a) { Program.Try(() => { if (!gone && IsHandleCreated) BeginInvoke((Action)(() => { if (!gone) a(); })); }); }
  static string Safe(string n) { foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c.ToString(), c == ':' ? " -" : ""); n = System.Text.RegularExpressions.Regex.Replace(n.Replace("\u2122", "").Replace("\u00AE", ""), " {2,}", " ").Replace(" - -", " -").Trim(' ', '.'); return n == "" ? "Game" : n; }
  static long Free(string path) { long f = 0; Program.Try(() => f = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace); return f; }
  List<Place> Places() {
    var o = new List<Place>();
    if (steam) foreach (var l in GameUpdate.SteamLibs()) { if (Directory.Exists(Path.Combine(l, "steamapps"))) o.Add(new Place { Folder = l, Show = l, Free = Free(l) }); }
    else foreach (var d in Storage.Drives()) { string f = null; long free = 0; Program.Try(() => { f = Path.Combine(d.RootDirectory.FullName, "Epic Games", Safe(game.Name)); free = d.AvailableFreeSpace; }); if (f != null) o.Add(new Place { Folder = f, Show = f, Free = free }); }
    o = o.OrderByDescending(p => p.Free).ToList(); string left;
    if (!steam && Library.EpicLeft.TryGetValue(game.AppId, out left) && Directory.Exists(left)) o.Insert(0, new Place { Folder = left, Show = left + "   (files left there are used again)", Free = Free(left) });
    return o;
  }
  void Fill() {
    list.SuspendLayout(); foreach (var c in list.Controls.Cast<Control>().ToList()) c.Dispose(); list.Controls.Clear();
    foreach (var x in places) {
      var p = x; bool tight = need > 0 && p.Free < need; var b = new RadioButton { Appearance = Appearance.Normal, AutoSize = false, Size = new Size(404, 44), Checked = p == chosen, Font = Theme.Font(9.5f), ForeColor = tight ? Theme.Dim : Color.White, Text = p.Show + "\n" + Storage.Size(p.Free) + " free" + (tight ? ", not enough" : ""), UseMnemonic = false, AutoEllipsis = true, Margin = new Padding(2, 0, 0, 2) };
      b.CheckedChanged += delegate { if (b.Checked) Pick(p); }; list.Controls.Add(b);
    }
    list.ResumeLayout();
  }
  void Pick(Place p) { chosen = p; Look(); }
  void Browse() {
    using (var d = new FolderBrowserDialog { Description = "Where should " + game.Name + " go? A folder for it is made there." }) {
      if (d.ShowDialog(this) != DialogResult.OK) return; var f = Path.Combine(d.SelectedPath, Safe(game.Name)); var p = new Place { Folder = f, Show = f, Free = Free(d.SelectedPath) }; places.Insert(0, p); chosen = p; Fill(); Look();
    }
  }
  void Go() {
    if (launcher) { DialogResult = DialogResult.Retry; return; }                        // its own launcher's window
    if (problem != null) { problem = null; need = -1; Ask(); return; }
    if (chosen == null) return; job = new Install { Game = game, Folder = chosen.Folder, Voices = voices.Checked }; Installs.Add(job); Sfx.Select(); Look();
  }
  void PauseOrOpen() {
    if (job == null) return; if (job.Now == Install.State.Failed && job.Launcher) { if (steam) Installs.Forget(game); else Installs.Drop(job); DialogResult = DialogResult.Retry; return; }
    if (job.Now == Install.State.Paused || job.Now == Install.State.Failed) Installs.Resume(job); else if (steam) LauncherCloser.ShowIt(game); else Installs.Pause(job); Look();
  }
  void Drop() { if (job != null && AskCancel(this, job)) Close(); }
  // "Cancel install", from here, a cover's menu or Game updates. True: it's being cancelled
  public static bool AskCancel(IWin32Window owner, Install j) {
    if (j == null || !j.CanDrop) return false;
    if (Installs.SteamBusy(j)) { MessageBox.Show(owner, "Close the Steam game you\u2019re playing first. Steam has to restart to cancel this.", "Cancel install", MessageBoxButtons.OK, MessageBoxIcon.Information); return false; }
    if (MessageBox.Show(owner, "Stop installing " + j.Game.Name + "?\n\nWhat\u2019s been downloaded so far is deleted." + (j.Steam && LauncherCloser.IsOpen("Steam") ? " Steam restarts once, out of sight." : ""), "Cancel install", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
    Installs.Drop(j); return true;
  }
  void Look() {
    bool on = job != null; list.Visible = !on && problem == null;       // (never greyed out: Windows writes that in black)
    other.Visible = !on && !steam && !launcher; go.Visible = !on; voices.Visible = !on && problem == null && extra > 0; bar.Visible = line.Visible = pause.Visible = on; drop.Visible = on && job.CanDrop;
    if (!on) {
      long all = need + (voices.Checked ? extra : 0); go.Text = launcher ? "Open " + (steam ? "Steam" : "launcher") : problem != null ? "Try again" : "Install"; go.Enabled = launcher || problem != null || (need >= 0 && chosen != null && (need == 0 || chosen.Free > all + 500000000L || !asked || chosen.Show != chosen.Folder));
      sub.Text = problem ?? (need < 0 ? "Finding out how big it is\u2026" : (need > 0 ? (steam ? "About " : "") + Storage.Size(all) + ".  " : "") + (steam ? "Steam downloads it, out of sight." + (LauncherCloser.IsOpen("Steam") ? " It restarts once." : "") + " You can go on using Netbeast." : "Netbeast downloads it from Epic itself, without the Epic launcher. You can go on playing meanwhile."));
      sub.ForeColor = problem != null ? Color.FromArgb(255, 190, 70) : Color.Gainsboro; return;
    }
    bool done = job.Now == Install.State.Done; sub.ForeColor = Color.Gainsboro; sub.Text = done ? "" : (steam ? "Steam downloads it, out of sight. " : "") + "You can close this window: it goes on, and the game\u2019s cover shows how far it is.";
    if (bar.Percent != (done ? 100 : job.Percent)) { bar.Percent = done ? 100 : job.Percent; bar.Invalidate(); }
    line.ForeColor = job.Now == Install.State.Failed ? Color.FromArgb(255, 190, 70) : Color.Gainsboro; line.Text = done ? (job.Dropped ? "Cancelled." : "Ready to play.") : (job.Now == Install.State.Working && job.Percent >= 0 ? job.Percent + "%  \u00B7  " : "") + job.Line;
    pause.Visible = !done && !job.Dropped; pause.Text = job.Now == Install.State.Failed && job.Launcher ? "Open " + (steam ? "Steam" : "launcher") : job.Now == Install.State.Paused || job.Now == Install.State.Failed ? "Resume" : steam ? "Show Steam" : "Pause";
  }
  // True: this game has to be installed from its own launcher's window
  public static bool Open(IWin32Window owner, Game g) { using (var f = new InstallWindow(g)) return f.ShowDialog(owner) == DialogResult.Retry; }
}
