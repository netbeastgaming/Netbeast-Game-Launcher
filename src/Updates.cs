// Netbeast - "Game updates": installed games that have an update waiting, before you press Play, and buttons to update them (UpdateNow.cs).
// Steam: from the files Steam keeps beside each game. Epic, GOG and Battle.net: the installed version compared with the newest one.
// EA, Ubisoft, Rockstar, Amazon and Xbox don't tell other programs, so for those there's only their launcher.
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
  static readonly Dictionary<string, DateTime> busyAt = new Dictionary<string, DateTime>();
  public static event Action Changed;

  public static int Count(List<Game> games) { var f = found; return games.Count(g => f.ContainsKey(g.Key)); }
  public static LaunchWait For(Game g) { LaunchWait w; return found.TryGetValue(g.Key, out w) ? w : null; }

  // Background thread
  public static void Look(List<Game> games, bool askEpic) {
    lock (gate) {
      if (askEpic) { AskEpic(games); AskOthers(games); }
      var now = new Dictionary<string, LaunchWait>();
      foreach (var g in games) {
        if (g.NotInstalled) continue;
        if (g.Store == "Epic" && Behind(g, epic)) Reread(g);                 // may have been updated since the library was read
        var ours = Installs.For(g); var w = ours != null ? new LaunchWait { Game = g, What = LaunchWait.Kind.Updating, Percent = ours.Now == Install.State.Waiting ? -1 : ours.Percent, Got = ours.Got, Total = ours.Now == Install.State.Waiting ? 0 : ours.Total } : UpdateNow.Gog(g) ?? GameUpdate.Check(g); if (w == null && (Behind(g, epic) || (behind.Contains(g.Key) && !(g.Store == "Battle.net" && Caught(g))))) w = new LaunchWait { Game = g, What = LaunchWait.Kind.Queued };
        // Steam stops for a second or two between steps: that isn't "waiting" yet
        if (w != null && w.What == LaunchWait.Kind.Updating) busyAt[g.Key] = DateTime.UtcNow; else { DateTime d; LaunchWait old; if (w != null && busyAt.TryGetValue(g.Key, out d) && DateTime.UtcNow - d < TimeSpan.FromSeconds(6) && found.TryGetValue(g.Key, out old) && old.What == LaunchWait.Kind.Updating) w = old; }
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
  // GOG (needs its sign-in) and Battle.net games with something newer, looked up every 20 minutes at most
  static readonly HashSet<string> behind = new HashSet<string>(); static readonly Dictionary<string, DateTime> buildAt = new Dictionary<string, DateTime>(); static DateTime othersAt = DateTime.MinValue;
  static DateTime Built(Game g) { try { return File.GetLastWriteTimeUtc(Path.Combine(g.Folder, ".build.info")); } catch { return DateTime.MinValue; } }
  static bool Caught(Game g) { DateTime d; return buildAt.TryGetValue(g.Key, out d) && d != Built(g); }          // Battle.net wrote a new version since: checked again next time round
  static void AskOthers(List<Game> games) {
    if (Program.Linux || (DateTime.UtcNow - othersAt < TimeSpan.FromMinutes(20) && !behind.Any(k => games.Any(g => g.Key == k && g.Store == "Battle.net" && Caught(g))))) return; othersAt = DateTime.UtcNow;
    foreach (var g in games) {
      if (g.NotInstalled || !(g.Store == "Battle.net" || (g.Store == "GOG" && GogAccount.SignedIn))) continue;
      try { buildAt[g.Key] = Built(g); if (g.Store == "GOG" ? NewerVersion.Gog(g) : NewerVersion.BattleNet(g)) behind.Add(g.Key); else behind.Remove(g.Key); } catch (Exception x) { UpdateNow.Log("version of " + g.Name + ": " + x.Message); }
    }
  }
  public static void Updated(Game g, string version) { lock (gate) { behind.Remove(g.Key); g.GogVersion = version; } }
  static void Reread(Game g) { Program.Try(() => { if (g.EpicFile != null && File.Exists(g.EpicFile)) { var v = Json.Text(File.ReadAllText(g.EpicFile), "AppVersionString"); if (v != "") g.EpicVersion = v; } }); }
  static void AskEpic(List<Game> games) {
    if (Program.Linux || !games.Any(g => g.Store == "Epic" && !string.IsNullOrEmpty(g.EpicVersion))) { EpicNote = ""; return; }
    if (!EpicAccount.SignedIn) { EpicNote = "Sign in to Epic in Settings \u2192 Games to check Epic games too."; return; }
    if (DateTime.UtcNow - epicAt < TimeSpan.FromMinutes(20)) return;
    try { var v = EpicAccount.Newest(); if (v.Count == 0) throw new Exception(); epic = v; epicAt = DateTime.UtcNow; EpicNote = ""; } catch { EpicNote = "Couldn't check Epic games right now."; }
  }
}

class UpdatesWindow : Form {
  readonly List<Game> games; readonly FlowLayoutPanel flow; readonly Label sub = new Label(), foot = new Label(); readonly Button all; bool closed, first = true;
  readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 2000 }; int busy;
  static readonly string[] order = { "Steam", "Epic", "Battle.net", "EA", "Ubisoft", "Rockstar", "Amazon" };
  volatile Dictionary<string, bool> launchers = new Dictionary<string, bool>();                       // the launchers here with games: open or not
  static readonly HashSet<string> starting = new HashSet<string>();

  UpdatesWindow(List<Game> list) {
    games = list.Where(g => !Settings.Hidden.Contains(g.Store) && !g.NotInstalled).ToList();
    Text = "Game updates"; ClientSize = new Size(640, 640); FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10); Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath)); Native.BlackTitleBar(this);
    Controls.Add(new Label { Text = "\u2B07  Game updates", AutoSize = true, Location = new Point(20, 14), Font = Theme.Font(17, FontStyle.Bold), UseMnemonic = false });
    sub.Location = new Point(22, 50); sub.Size = new Size(596, 20); sub.ForeColor = Theme.Dim; sub.Font = Theme.Font(9); sub.UseMnemonic = false; sub.Text = "Looking\u2026"; Controls.Add(sub);
    var host = new Panel { Location = new Point(20, 82), Size = new Size(604, 444) }; flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true }; host.Controls.Add(flow); Controls.Add(host);
    foot.Location = new Point(22, 534); foot.Size = new Size(596, 48); foot.ForeColor = Theme.Dim; foot.Font = Theme.Font(8.5f); foot.UseMnemonic = false; Controls.Add(foot);
    all = Small("Update all", 150, Theme.Accent); all.Height = 36; all.Location = new Point(20, 590); all.Enabled = !Program.Linux; Controls.Add(all);
    all.Click += delegate {
      foreach (var g in games) { var w = GameUpdates.For(g); if (w != null && w.What == LaunchWait.Kind.Queued && !g.GogAddOns) UpdateNow.Start(g); }
      foreach (var l in launchers.Where(k => !k.Value).Select(k => k.Key).ToList()) OpenLauncher(l);
      Fill(false);
    };
    var close = Small("Close", 100, Theme.PanelHi); close.Height = 36; close.Location = new Point(520, 590); close.DialogResult = DialogResult.OK; Controls.Add(close); AcceptButton = CancelButton = close;
    FormClosed += delegate { closed = true; tick.Dispose(); };
    Shown += delegate { Look(); tick.Start(); };
    tick.Tick += delegate { Look(); };                    // the progress, while it's open
  }
  static Button Small(string text, int width, Color back) { var b = Theme.FlatButton(text, width, 30); b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; b.BackColor = back; return b; }
  void Look() {
    if (Interlocked.Exchange(ref busy, 1) == 1) return; bool ask = first; first = false;
    ThreadPool.QueueUserWorkItem(delegate {
      Program.Try(() => { var now = new Dictionary<string, bool>(); if (!Program.Linux) foreach (var s in order) if (games.Any(g => g.Store == s) && !string.IsNullOrEmpty(StoreIcons.LauncherExe(s))) now[s] = LauncherCloser.IsOpen(s); launchers = now; });
      Program.Try(() => GameUpdates.Look(games, false)); if (ask) { Post(() => Fill(true)); Program.Try(() => GameUpdates.Look(games, true)); }
      Post(() => Fill(false)); busy = 0;
    });
  }
  void Post(Action a) { Program.Try(() => { if (!closed && IsHandleCreated) BeginInvoke((Action)(() => { if (!closed) a(); })); }); }
  void OpenLauncher(string store) {
    lock (starting) if (!starting.Add(store)) return;
    ThreadPool.QueueUserWorkItem(delegate { Program.Try(() => LauncherCloser.OpenHidden(store)); Thread.Sleep(5000); lock (starting) starting.Remove(store); });
  }

  void Fill(bool more) {
    var rows = games.Select(g => new KeyValuePair<Game, LaunchWait>(g, GameUpdates.For(g))).Where(k => k.Value != null)
      .OrderBy(k => k.Value.What != LaunchWait.Kind.Updating ? 2 : Stage(k.Key) != null ? 1 : 0).ThenBy(k => k.Key.Name, StringComparer.OrdinalIgnoreCase).ToList();
    sub.Text = more && rows.Count == 0 ? "Checking\u2026" : rows.Count == 0 ? "Everything Netbeast can check is up to date." : rows.Count == 1 ? "1 game has an update." : rows.Count + " games have an update.";
    foot.Text = "Netbeast can see updates for Steam, Epic, GOG and Battle.net games. " + (games.Any(g => g.Store == "Xbox") ? "Xbox games update through the Microsoft Store." : "")
      + (GameUpdates.EpicNote != "" ? "\n" + GameUpdates.EpicNote : "") + (!Program.Linux && games.Any(g => g.Store == "GOG") && !GogAccount.SignedIn ? "\nSign in to GOG in Settings \u2192 Games to check and update GOG games." : "");
    var jobs = Installs.List().Where(j => !j.Update).ToList(); if (jobs.Count > 0) sub.Text = jobs.Count + (jobs.Count == 1 ? " game is being installed.  " : " games are being installed.  ") + (rows.Count == 0 ? "" : sub.Text);
    var ls = launchers; HashSet<string> st; lock (starting) st = new HashSet<string>(starting); bool bad;
    // Rows stay where they are and only their words change: making them again every time flashes. Shape: what a row is made of. When that changes, that one row is made again
    var want = new List<Entry>();
    foreach (var x in jobs) { var j = x; want.Add(new Entry { Id = "job " + j.Game.Key, Shape = "" + j.CanDrop + (j.Now == Install.State.Failed), Texts = InstallTexts(j), Make = () => InstallRow(j) }); }
    foreach (var x in rows) { var k = x; var said = UpdateNow.Said(k.Key, out bad); want.Add(new Entry { Id = "game " + k.Key.Key, Shape = "" + (k.Value.What == LaunchWait.Kind.Updating) + string.IsNullOrEmpty(said) + bad, Texts = RowTexts(k.Key, k.Value), Make = () => Row(k.Key, k.Value) }); }
    if (ls.Count > 0) want.Add(new Entry { Id = "launchers", Shape = "" + (rows.Count + jobs.Count > 0), Texts = new string[0], Make = () => new Label { Text = "Launchers", Size = new Size(570, 28), TextAlign = ContentAlignment.BottomLeft, ForeColor = Theme.Accent, Font = Theme.Font(11, FontStyle.Bold), Margin = new Padding(0, rows.Count + jobs.Count > 0 ? 6 : 0, 0, 6) } });
    foreach (var x in order.Where(ls.ContainsKey)) { var l = x; bool open = ls[l], begun = st.Contains(l); want.Add(new Entry { Id = "store " + l, Shape = "" + open + begun, Texts = new string[0], Make = () => LauncherRow(l, open, begun) }); }
    bool offer = rows.Any(k => k.Value.What == LaunchWait.Kind.Queued) || ls.Any(l => !l.Value); if (all.Visible != offer) all.Visible = offer;
    if (want.Count == made.Count && want.Zip(made, (n, o) => n.Same(o)).All(x => x)) { for (int i = 0; i < want.Count; i++) made[i].Say(want[i].Texts); return; }
    var at = flow.AutoScrollPosition; flow.SuspendLayout();
    foreach (var o in made.Where(o => !want.Any(n => n.Same(o))).ToList()) { flow.Controls.Remove(o.Row); o.Row.Dispose(); made.Remove(o); }
    for (int i = 0; i < want.Count; i++) { var n = want[i]; var o = made.FirstOrDefault(x => x.Same(n)); if (o != null) { n.Row = o.Row; n.Say(n.Texts); } else flow.Controls.Add(n.Row = n.Make()); if (flow.Controls.GetChildIndex(n.Row) != i) flow.Controls.SetChildIndex(n.Row, i); }
    made = want; flow.ResumeLayout(); flow.AutoScrollPosition = new Point(-at.X, -at.Y);
  }
  class Entry {
    public string Id, Shape; public string[] Texts; public Func<Control> Make; public Control Row;
    public bool Same(Entry o) { return Id == o.Id && Shape == o.Shape; }
    public void Say(string[] t) { var l = Row.Controls.OfType<Label>().ToList(); for (int i = 0; i < t.Length && i < l.Count; i++) if (l[i].Text != t[i]) l[i].Text = t[i]; }
  }
  List<Entry> made = new List<Entry>();
  static string[] InstallTexts(Install j) { return new[] { j.Game.Name + (j.Now == Install.State.Working && j.Percent >= 0 ? "  \u00B7  " + j.Percent + "%" : ""), j.Line }; }
  static string Stage(Game g) { var j = Installs.For(g); return j == null || j.Now == Install.State.Working ? null : j.Now == Install.State.Waiting ? "Waiting its turn" : j.Now == Install.State.Paused ? "Paused" : "Needs you"; }
  static string[] RowTexts(Game g, LaunchWait w) {
    bool bad; var said = UpdateNow.Said(g, out bad); return new[] { g.Name, !string.IsNullOrEmpty(said) ? said : g.Store + (g.Drive != null ? "  \u00B7  " + Storage.Short(g.Drive) : ""), Stage(g) ?? "Updating" + (w.Percent >= 0 ? "  " + w.Percent + "%" : "\u2026") + (w.Total > 0 ? "\n" + Storage.Size(w.Got) + " of " + Storage.Size(w.Total) : "") };
  }
  Control InstallRow(Install j) {
    var row = new Card { Size = new Size(576, 54), BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 6) };
    row.Controls.Add(new Label { Text = InstallTexts(j)[0], Location = new Point(14, 8), Size = new Size(356, 21), AutoEllipsis = true, UseMnemonic = false, Font = Theme.Font(10.5f, FontStyle.Bold) });
    row.Controls.Add(new Label { Text = j.Line, Location = new Point(14, 30), Size = new Size(360, 20), AutoEllipsis = true, UseMnemonic = false, ForeColor = j.Now == Install.State.Failed ? Color.FromArgb(255, 190, 70) : Theme.Dim, Font = Theme.Font(8.5f) });
    var b = Small("Show", 96, Theme.PanelHi); b.Location = new Point(466, 12); b.Click += delegate { InstallWindow.Open(this, j.Game); BeginInvoke((Action)(() => Fill(false))); }; row.Controls.Add(b);
    if (j.CanDrop) { var c = Small("Cancel", 84, Theme.PanelHi); c.Location = new Point(376, 12); c.Click += delegate { InstallWindow.AskCancel(this, Installs.For(j.Game)); BeginInvoke((Action)(() => Fill(false))); }; row.Controls.Add(c); }
    return row;
  }
  Control Row(Game g, LaunchWait w) {
    var row = new Card { Size = new Size(576, 54), BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 6) }; bool bad; var said = UpdateNow.Said(g, out bad); bool on = w.What == LaunchWait.Kind.Updating;
    row.Controls.Add(new Label { Text = g.Name, Location = new Point(14, 8), Size = new Size(330, 21), AutoEllipsis = true, UseMnemonic = false, Font = Theme.Font(10.5f, FontStyle.Bold) });
    row.Controls.Add(new Label { Text = RowTexts(g, w)[1], Location = new Point(14, 30), Size = new Size(on ? 330 : 440, 20), AutoEllipsis = true, ForeColor = bad ? Color.FromArgb(255, 150, 110) : !string.IsNullOrEmpty(said) ? Theme.Cyan : Theme.Dim, Font = Theme.Font(9), UseMnemonic = false });
    if (on) row.Controls.Add(new Label { Text = RowTexts(g, w)[2], Location = new Point(352, 6), Size = new Size(210, 42), TextAlign = ContentAlignment.MiddleRight, ForeColor = Color.FromArgb(70, 230, 140), Font = Theme.Font(9.5f, FontStyle.Bold) });
    else if (!Program.Linux && (said == null || said == "" || bad)) { var b = Small(bad ? "Try again" : "Update", 96, Theme.Accent); b.Location = new Point(466, 12); b.Click += delegate { UpdateNow.Start(g); BeginInvoke((Action)(() => Fill(false))); }; row.Controls.Add(b); }
    return row;
  }
  Control LauncherRow(string store, bool open, bool start) {
    var row = new Card { Size = new Size(576, 54), BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 6) }; var g = games.First(x => x.Store == store); int n = games.Count(x => x.Store == store); bool sees = store == "Steam" || store == "Epic" || store == "Battle.net";
    row.Controls.Add(new Label { Text = store + "  \u00B7  " + n + (n == 1 ? " game" : " games"), Location = new Point(14, 8), Size = new Size(400, 21), UseMnemonic = false, Font = Theme.Font(10.5f, FontStyle.Bold) });
    row.Controls.Add(new Label { Text = start ? "Opening it out of the way\u2026" : open ? "Open: it can update its games" : "Closed" + (sees ? "" : ": it updates its games while it's open"), Location = new Point(14, 30), Size = new Size(420, 20), ForeColor = open || start ? Color.FromArgb(70, 230, 140) : Theme.Dim, Font = Theme.Font(9), UseMnemonic = false });
    if (start || (open && !LauncherCloser.CanShow(g))) return row;
    var b = Small(open ? "Show" : "Open hidden", 116, Theme.PanelHi); b.Location = new Point(446, 12); b.Click += delegate { if (open) LauncherCloser.ShowIt(g); else { OpenLauncher(store); BeginInvoke((Action)(() => Fill(false))); } }; row.Controls.Add(b); return row;
  }
  public static void Open(IWin32Window owner, List<Game> games) { using (var w = new UpdatesWindow(games)) w.ShowDialog(owner); }
}
