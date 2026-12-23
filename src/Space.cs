// Netbeast - "Free up space": the biggest games that haven't been played for a while, with what removing them would give back.
// Netbeast never deletes a game itself: Uninstall runs Steam's or the game's own uninstaller, after asking.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

static class SpaceFinder {
  // How much room a folder takes. Links to other places aren't followed, so nothing is counted twice
  public static long Measure(string folder, Func<bool> stop) {
    long total = 0; var todo = new Stack<string>(); todo.Push(folder);
    while (todo.Count > 0) {
      if (stop()) return 0;
      var dir = todo.Pop();
      Program.Try(() => { foreach (var f in new DirectoryInfo(dir).GetFiles()) total += f.Length; });
      Program.Try(() => { foreach (var d in new DirectoryInfo(dir).GetDirectories()) if ((d.Attributes & FileAttributes.ReparsePoint) == 0) todo.Push(d.FullName); });
    }
    return total;
  }
  // A folder that belongs to this game alone (never a drive, a store's library or a folder other games are in)
  public static bool OwnFolder(Game g, List<Game> all) {
    if (string.IsNullOrEmpty(g.Folder) || !Directory.Exists(g.Folder)) return false;
    Func<string, string> tidy = p => { try { return Path.GetFullPath(p).TrimEnd('\\', '/') + Path.DirectorySeparatorChar; } catch { return ""; } };
    var mine = tidy(g.Folder); if (mine == "" || mine.Count(c => c == Path.DirectorySeparatorChar) < 3) return false;
    return !all.Any(o => o != g && !string.IsNullOrEmpty(o.Folder) && tidy(o.Folder).StartsWith(mine, StringComparison.OrdinalIgnoreCase));
  }
  public static bool Candidate(Game g) { return !g.NotInstalled && g.Store != "Emulators" && g != PlayTracker.Current && (g.Store == "Steam" || g.Folder != null); }
  public static DateTime? Installed(Game g) { DateTime? d = null; Program.Try(() => { if (g.Folder != null && Directory.Exists(g.Folder)) d = Directory.GetCreationTime(g.Folder); }); return d; }
  // Not played since the day given. Never played counts too, unless it was only just installed
  public static bool Unused(Game g, DateTime since, DateTime? installed) { return g.LastPlayed.HasValue ? g.LastPlayed.Value < since : !installed.HasValue || installed.Value < since; }
}

class SpaceWindow : Form {
  class Item { public Game G; public long Bytes; public DateTime? Installed; }
  readonly List<Item> items = new List<Item>(); readonly FlowLayoutPanel flow; readonly Label sum = new Label(), drives = new Label(), work = new Label(); readonly ComboBox when; readonly Action<Game> uninstall; readonly HashSet<string> ticked = new HashSet<string>(); volatile bool closed; int left; bool removed;
  static readonly int[] months = { 1, 3, 6, 12, 0 };

  SpaceWindow(List<Game> games, Action<Game> uninstallGame) {
    uninstall = uninstallGame;
    Text = "Free up space"; ClientSize = new Size(720, 640); FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10); Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath)); Native.BlackTitleBar(this);
    Controls.Add(new Label { Text = "\uD83E\uDDF9  Free up space", AutoSize = true, Location = new Point(20, 14), Font = Theme.Font(17, FontStyle.Bold), UseMnemonic = false });
    drives.Location = new Point(22, 50); drives.Size = new Size(676, 20); drives.ForeColor = Theme.Dim; drives.Font = Theme.Font(9); drives.UseMnemonic = false; drives.AutoEllipsis = true; Controls.Add(drives);
    Controls.Add(new Label { Text = "Not played in", AutoSize = true, Location = new Point(22, 84) });
    when = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Location = new Point(118, 80), Width = 170, BackColor = Theme.PanelHi, ForeColor = Color.White };
    when.Items.AddRange(new object[] { "a month", "3 months", "6 months", "a year", "any time (all games)" }); when.SelectedIndex = 1; when.SelectedIndexChanged += delegate { Fill(); }; Controls.Add(when);
    work.Location = new Point(304, 84); work.Size = new Size(394, 20); work.ForeColor = Theme.Dim; work.Font = Theme.Font(9); work.TextAlign = ContentAlignment.TopRight; Controls.Add(work);
    var host = new Panel { Location = new Point(20, 116), Size = new Size(684, 440) }; flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true }; host.Controls.Add(flow); Controls.Add(host);
    sum.Location = new Point(22, 570); sum.Size = new Size(560, 54); sum.UseMnemonic = false; Controls.Add(sum);
    var close = Theme.FlatButton("Close", 100, 36); close.TextAlign = ContentAlignment.MiddleCenter; close.Padding = Padding.Empty; close.BackColor = Theme.PanelHi; close.Location = new Point(598, 584); close.DialogResult = DialogResult.Cancel; Controls.Add(close); CancelButton = close;

    var all = games.ToList();
    foreach (var g in all.Where(SpaceFinder.Candidate)) items.Add(new Item { G = g, Bytes = g.Size });
    FormClosed += delegate { closed = true; };
    Shown += delegate { Fill(); ThreadPool.QueueUserWorkItem(delegate { Program.Try(() => MeasureRest(all)); }); };
  }

  // Stores that don't say how big a game is: its folder is added up here, one at a time
  void MeasureRest(List<Game> all) {
    foreach (var i in items) i.Installed = SpaceFinder.Installed(i.G);
    var free = string.Join("     ", Storage.Summaries(all).Select(d => Storage.Short(d.Root) + " " + Storage.Size(d.Free) + " free of " + Storage.Size(d.Total)).ToArray()); Post(() => { drives.Text = free; Fill(); });
    var rest = items.Where(i => i.Bytes <= 0).ToList(); left = rest.Count;
    foreach (var i in rest) {
      if (closed) return;
      long b = SpaceFinder.OwnFolder(i.G, all) ? SpaceFinder.Measure(i.G.Folder, () => closed) : 0; if (closed) return;
      i.Bytes = b; left--; Post(Fill);
    }
    Post(Fill);
  }
  void Post(Action a) { Program.Try(() => { if (!closed && IsHandleCreated) BeginInvoke(a); }); }

  void Fill() {
    int m = months[when.SelectedIndex]; var since = m == 0 ? DateTime.MaxValue : DateTime.Now.AddMonths(-m);
    var show = items.Where(i => i.Bytes > 0 && SpaceFinder.Unused(i.G, since, i.Installed)).OrderByDescending(i => i.Bytes).Take(60).ToList();
    var at = flow.AutoScrollPosition; flow.SuspendLayout(); foreach (Control c in flow.Controls.Cast<Control>().ToList()) c.Dispose(); flow.Controls.Clear();
    foreach (var i in show) flow.Controls.Add(Row(i));
    if (show.Count == 0) flow.Controls.Add(new Label { Text = left > 0 ? "Working out how big your games are\u2026" : "Nothing here: you\u2019ve played everything recently.", AutoSize = false, Size = new Size(640, 60), TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Dim, Margin = new Padding(0, 120, 0, 0) });
    flow.ResumeLayout(); flow.AutoScrollPosition = new Point(-at.X, -at.Y);
    work.Text = left > 0 ? "Still measuring " + left + (left == 1 ? " game\u2026" : " games\u2026") : "";
    ticked.RemoveWhere(k => !show.Any(i => i.G.Key == k)); Total(show);
  }
  void Total(List<Item> show) {
    var on = show.Where(i => ticked.Contains(i.G.Key)).ToList();
    sum.Text = (on.Count > 0 ? "Removing the " + on.Count + " you ticked would free " + Storage.Size(on.Sum(i => i.Bytes)) + "." : show.Count > 0 ? "These " + show.Count + " take " + Storage.Size(show.Sum(i => i.Bytes)) + " in all. Tick some to add them up." : "") + "\nYou can install a game again later. Back up its saves first: Tools \u2192 Saves & shader cache.";
  }

  Panel Row(Item i) {
    var g = i.G; var row = new Panel { Size = new Size(654, 58), BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 6) };
    var tick = new CheckBox { Location = new Point(12, 21), Size = new Size(18, 18), Checked = ticked.Contains(g.Key) }; tick.CheckedChanged += delegate { if (tick.Checked) ticked.Add(g.Key); else ticked.Remove(g.Key); int m = months[when.SelectedIndex]; var since = m == 0 ? DateTime.MaxValue : DateTime.Now.AddMonths(-m); Total(items.Where(x => x.Bytes > 0 && SpaceFinder.Unused(x.G, since, x.Installed)).OrderByDescending(x => x.Bytes).Take(60).ToList()); };
    var name = new Label { Text = g.Name, Location = new Point(38, 9), Size = new Size(380, 21), AutoEllipsis = true, UseMnemonic = false, Font = Theme.Font(10.5f, FontStyle.Bold) };
    var sub = new Label { Text = g.Store + (g.Drive != null ? "  \u00B7  " + Storage.Short(g.Drive) : "") + "  \u00B7  " + (g.LastPlayed.HasValue ? PlayHistory.Relative(g.LastPlayed.Value) : g.Store == "Steam" ? "Never played" : "Not played from Netbeast yet"), Location = new Point(39, 32), Size = new Size(380, 18), ForeColor = Theme.Dim, Font = Theme.Font(8.75f), AutoEllipsis = true, UseMnemonic = false };
    var size = new Label { Text = Storage.Size(i.Bytes), Location = new Point(424, 17), Size = new Size(100, 24), TextAlign = ContentAlignment.MiddleRight, Font = Theme.Font(12, FontStyle.Bold), ForeColor = i.Bytes > 50L << 30 ? Theme.Gold : Color.White };
    var un = Theme.FlatButton("Uninstall\u2026", 104, 32); un.TextAlign = ContentAlignment.MiddleCenter; un.Padding = Padding.Empty; un.BackColor = Theme.PanelHi; un.Location = new Point(538, 13); un.Visible = !Program.Linux || Program.OnMono;
    un.Click += delegate {
      if (MessageBox.Show(this, "Uninstall " + g.Name + "?\n\nThis runs the game's own uninstaller (or opens where you can remove it). Netbeast won't delete anything itself.", "Uninstall " + g.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
      removed = true; un.Text = "Opened"; un.Enabled = false; uninstall(g);
    };
    row.Controls.AddRange(new Control[] { tick, name, sub, size, un }); return row;
  }
  // true when something may have been removed, so the library should be looked at again
  public static bool Open(IWin32Window owner, List<Game> games, Action<Game> uninstall) { using (var w = new SpaceWindow(games, uninstall)) { w.ShowDialog(owner); return w.removed; } }
}
