// Netbeast - "Game updates": installed games that have an update waiting, before you press Play.
// Steam: from the files Steam keeps beside each game. Epic: the installed version compared with the newest one, when signed in to Epic.
// Read only: the update itself is done by the game's own launcher.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

static class GameUpdates {
  static readonly object gate = new object();
  static Dictionary<string, string> epic; static DateTime epicAt = DateTime.MinValue;       // Epic app name -> newest version
  public static string EpicNote = "";
  static volatile Dictionary<string, LaunchWait> found = new Dictionary<string, LaunchWait>();
  public static event Action Changed;

  public static int Count(List<Game> games) { var f = found; return games.Count(g => f.ContainsKey(g.Key)); }
  public static LaunchWait For(Game g) { LaunchWait w; return found.TryGetValue(g.Key, out w) ? w : null; }

  // Background thread
  public static void Look(List<Game> games, bool askEpic) {
    lock (gate) {
      if (askEpic) AskEpic(games);
      var now = new Dictionary<string, LaunchWait>();
      foreach (var g in games) {
        if (g.NotInstalled) continue;
        if (g.Store == "Epic" && Behind(g, epic)) Reread(g);                 // may have been updated since the library was read
        var w = GameUpdate.Check(g); if (w == null && Behind(g, epic)) w = new LaunchWait { Game = g, What = LaunchWait.Kind.Queued };
        if (w != null) now[g.Key] = w;
      }
      var was = found; found = now;
      if (was.Count == now.Count && now.All(k => { LaunchWait o; return was.TryGetValue(k.Key, out o) && k.Value.Same(o); })) return;
    }
    var c = Changed; if (c != null) Program.Try(() => c());
  }
  internal static bool Behind(Game g, Dictionary<string, string> newest) {
    string v; return newest != null && g.Store == "Epic" && !string.IsNullOrEmpty(g.EpicVersion) && !string.IsNullOrEmpty(g.AppId) && newest.TryGetValue(g.AppId, out v) && v != "" && v != g.EpicVersion;
  }
  static void Reread(Game g) { Program.Try(() => { if (g.EpicFile != null && File.Exists(g.EpicFile)) { var v = Json.Text(File.ReadAllText(g.EpicFile), "AppVersionString"); if (v != "") g.EpicVersion = v; } }); }
  static void AskEpic(List<Game> games) {
    if (Program.Linux || !games.Any(g => g.Store == "Epic" && !string.IsNullOrEmpty(g.EpicVersion))) { EpicNote = ""; return; }
    if (!EpicAccount.SignedIn) { EpicNote = "Sign in to Epic in Settings \u2192 Games to check Epic games too."; return; }
    if (DateTime.UtcNow - epicAt < TimeSpan.FromMinutes(20)) return;
    try { var v = EpicAccount.Newest(); if (v.Count == 0) throw new Exception(); epic = v; epicAt = DateTime.UtcNow; EpicNote = ""; } catch { EpicNote = "Couldn't check Epic games right now."; }
  }
}

class UpdatesWindow : Form {
  readonly List<Game> games; readonly FlowLayoutPanel flow; readonly Label sub = new Label(), foot = new Label(); bool closed, first = true; string shown = null;
  readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 3000 }; int busy;

  UpdatesWindow(List<Game> list) {
    games = list.Where(g => !Settings.Hidden.Contains(g.Store)).ToList();
    Text = "Game updates"; ClientSize = new Size(620, 560); FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10); Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath)); Native.BlackTitleBar(this);
    Controls.Add(new Label { Text = "\u2B07  Game updates", AutoSize = true, Location = new Point(20, 14), Font = Theme.Font(17, FontStyle.Bold), UseMnemonic = false });
    sub.Location = new Point(22, 50); sub.Size = new Size(576, 20); sub.ForeColor = Theme.Dim; sub.Font = Theme.Font(9); sub.UseMnemonic = false; sub.Text = "Looking\u2026"; Controls.Add(sub);
    var host = new Panel { Location = new Point(20, 82), Size = new Size(584, 366) }; flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true }; host.Controls.Add(flow); Controls.Add(host);
    foot.Location = new Point(22, 456); foot.Size = new Size(576, 36); foot.ForeColor = Theme.Dim; foot.Font = Theme.Font(8.5f); foot.UseMnemonic = false; Controls.Add(foot);
    int x = 20;
    Action<string, Game> open = (text, g) => {
      if (g == null || !LauncherCloser.CanShow(g)) return;
      var b = Theme.FlatButton(text, 190, 36); b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; b.BackColor = Theme.Accent; b.Location = new Point(x, 506); x += 200;
      b.Click += delegate { LauncherCloser.ShowIt(g); }; Controls.Add(b);
    };
    open("Open Steam downloads", games.FirstOrDefault(g => g.Store == "Steam" && !g.NotInstalled)); open("Open Epic Games", games.FirstOrDefault(g => g.Store == "Epic" && !g.NotInstalled));
    var close = Theme.FlatButton("Close", 100, 36); close.TextAlign = ContentAlignment.MiddleCenter; close.Padding = Padding.Empty; close.BackColor = Theme.PanelHi; close.Location = new Point(500, 506); close.DialogResult = DialogResult.OK; Controls.Add(close); AcceptButton = CancelButton = close;
    FormClosed += delegate { closed = true; tick.Dispose(); };
    Shown += delegate { Look(); tick.Start(); };
    tick.Tick += delegate { Look(); };                    // the progress, while it's open
  }
  void Look() {
    if (Interlocked.Exchange(ref busy, 1) == 1) return; bool ask = first; first = false;
    ThreadPool.QueueUserWorkItem(delegate {
      Program.Try(() => GameUpdates.Look(games, false)); if (ask) { Post(() => Fill(true)); Program.Try(() => GameUpdates.Look(games, true)); }
      Post(() => Fill(false)); busy = 0;
    });
  }
  void Post(Action a) { Program.Try(() => { if (!closed && IsHandleCreated) BeginInvoke((Action)(() => { if (!closed) a(); })); }); }

  void Fill(bool more) {
    var rows = games.Select(g => new KeyValuePair<Game, LaunchWait>(g, GameUpdates.For(g))).Where(k => k.Value != null)
      .OrderBy(k => k.Value.What == LaunchWait.Kind.Updating ? 0 : 1).ThenBy(k => k.Key.Name, StringComparer.OrdinalIgnoreCase).ToList();
    sub.Text = more && rows.Count == 0 ? "Checking\u2026" : rows.Count == 0 ? "Everything Netbeast can check is up to date." : rows.Count == 1 ? "1 game has an update." : rows.Count + " games have an update.";
    foot.Text = "Checks Steam and Epic games. Steam only notices new updates while it's running; other stores don't share this." + (GameUpdates.EpicNote != "" ? "\n" + GameUpdates.EpicNote : "");
    var now = string.Join("\n", rows.Select(k => k.Key.Key + k.Value.What + k.Value.Percent + k.Value.Got).ToArray()); if (now == shown) return; shown = now;
    var at = flow.AutoScrollPosition; flow.SuspendLayout(); foreach (Control c in flow.Controls.Cast<Control>().ToList()) c.Dispose(); flow.Controls.Clear();
    foreach (var k in rows) flow.Controls.Add(Row(k.Key, k.Value));
    flow.ResumeLayout(); flow.AutoScrollPosition = new Point(-at.X, -at.Y);
  }
  static Control Row(Game g, LaunchWait w) {
    var row = new Panel { Size = new Size(554, 54), BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 6) };
    row.Controls.Add(new Label { Text = g.Name, Location = new Point(14, 8), Size = new Size(330, 21), AutoEllipsis = true, UseMnemonic = false, Font = Theme.Font(10.5f, FontStyle.Bold) });
    row.Controls.Add(new Label { Text = g.Store + (g.Drive != null ? "  \u00B7  " + Storage.Short(g.Drive) : ""), Location = new Point(14, 30), AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Font(9), UseMnemonic = false });
    bool on = w.What == LaunchWait.Kind.Updating;
    row.Controls.Add(new Label { Text = on ? "Updating" + (w.Percent >= 0 ? "  " + w.Percent + "%" : "\u2026") + (w.Total > 0 ? "\n" + Storage.Size(w.Got) + " of " + Storage.Size(w.Total) : "") : "Update waiting", Location = new Point(350, 6), Size = new Size(190, 42), TextAlign = ContentAlignment.MiddleRight, ForeColor = on ? Color.FromArgb(70, 230, 140) : Theme.Gold, Font = Theme.Font(9.5f, FontStyle.Bold) });
    return row;
  }
  public static void Open(IWin32Window owner, List<Game> games) { using (var w = new UpdatesWindow(games)) w.ShowDialog(owner); }
}
