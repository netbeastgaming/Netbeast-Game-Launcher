// Netbeast - Steam achievements, read from the data Steam already saves on this PC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class Achievement { public string Id, Name, About; public bool Done; }

class AchievementsWindow : Form {
  readonly ListBox list = new ListBox { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 72, BorderStyle = BorderStyle.None, IntegralHeight = false };
  readonly TextBox search = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Font = Theme.Font(11) };
  readonly Panel header = new Panel { Dock = DockStyle.Top, Height = 120 };
  readonly Label message = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Dim, Visible = false, Font = Theme.Font(11) };
  readonly List<Button> tabs = new List<Button>();
  List<Achievement> items = new List<Achievement>();
  readonly string game;
  string filter = "All";
  int done, total;

  internal AchievementsWindow(string name) {
    game = name;
    Text = name + " - Achievements"; Size = new Size(780, 660); MinimumSize = new Size(560, 420);
    StartPosition = FormStartPosition.CenterParent; DoubleBuffered = true;
    Font = Theme.Font(10); BackColor = Theme.Bg; ForeColor = Color.White;
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
    Native.BlackTitleBar(this);
    list.BackColor = Theme.Bg; list.ForeColor = Color.White;
    list.DrawItem += DrawRow;
    header.Paint += (o, e) => { try { DrawHeader(e.Graphics); } catch { } };
    header.Resize += delegate { header.Invalidate(); };

    var bar = new Panel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(18, 8, 18, 8) };
    var searchBox = new Panel { Dock = DockStyle.Fill, BackColor = Theme.PanelHi, Padding = new Padding(10, 6, 10, 4) };
    search.BackColor = Theme.PanelHi; search.ForeColor = Color.White;
    Theme.Placeholder(search, "Search achievements");
    search.TextChanged += delegate { Refill(); };
    searchBox.Controls.Add(search);
    var tabRow = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 316 };
    foreach (var t in new[] { "All", "Unlocked", "Locked" }) {
      var which = t;
      var b = Theme.FlatButton(t, 96, 34); b.TextAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; b.Tag = t;
      b.Margin = new Padding(0, 0, 8, 0);
      b.Click += delegate { filter = which; Refill(); };
      tabs.Add(b); tabRow.Controls.Add(b);
    }
    bar.Controls.Add(searchBox); bar.Controls.Add(tabRow);
    var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 4, 18, 14) };
    host.Controls.Add(list); host.Controls.Add(message);
    Controls.Add(host); Controls.Add(bar); Controls.Add(header);
  }

  public static void Open(IWin32Window owner, Game g) {
    var w = new AchievementsWindow(g.Name);
    try { w.LoadFrom(g.AppId); } catch (Exception x) { w.Say("Couldn't read Steam's saved data.\n" + x.Message); }
    w.Show(owner);
  }

  void Say(string text) { message.Text = text; message.Visible = true; list.Visible = false; header.Invalidate(); }

  void LoadFrom(string appId) {
    if (Library.SteamRoot == null || !Directory.Exists(Path.Combine(Library.SteamRoot, "userdata"))) { Say("Steam data folder not found."); return; }
    // Steam keeps one file per game for each account on this PC; use the newest
    var file = Directory.GetDirectories(Path.Combine(Library.SteamRoot, "userdata"))
      .Select(d => Path.Combine(d, "config", "librarycache", appId + ".json"))
      .Where(File.Exists).OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
    var json = file == null ? "" : File.ReadAllText(file, System.Text.Encoding.UTF8);
    var found = Json.Objects(json, "strID").Select(o => new Achievement {
        Id = Json.Text(o, "strID"), Name = Json.Text(o, "strName"), About = Json.Text(o, "strDescription"),
        Done = Regex.IsMatch(o, "\"bAchieved\"\\s*:\\s*true") })
      .Where(a => a.Id != "").GroupBy(a => a.Id).Select(x => x.First()).ToList();
    if (found.Count == 0) { Say("Nothing saved yet.\nOpen this game's page in your Steam library, then try again."); return; }
    Populate(found);
  }

  internal void Populate(List<Achievement> found) {
    items = found.OrderByDescending(a => a.Done).ToList();
    done = items.Count(a => a.Done); total = items.Count;
    Refill(); header.Invalidate();
  }

  void Refill() {
    foreach (var t in tabs) t.BackColor = (string)t.Tag == filter ? Theme.Accent : Theme.Panel;
    list.BeginUpdate(); list.Items.Clear();
    foreach (var a in items)
      if ((filter == "All" || (filter == "Unlocked") == a.Done) &&
          (a.Name + " " + a.About).IndexOf(search.Text, StringComparison.OrdinalIgnoreCase) >= 0) list.Items.Add(a);
    list.EndUpdate();
    if (items.Count > 0) {
      message.Visible = list.Items.Count == 0;
      if (message.Visible) message.Text = "No achievements match.";
      list.Visible = !message.Visible;
    }
  }

  void DrawHeader(Graphics g) {
    g.SmoothingMode = SmoothingMode.AntiAlias;
    using (var back = new LinearGradientBrush(header.ClientRectangle, Color.FromArgb(52, 40, 120), Theme.Bg, 90f)) g.FillRectangle(back, header.ClientRectangle);
    using (var gold = new SolidBrush(Theme.Gold)) {  // trophy
      g.FillPie(gold, 26, 22, 44, 50, 0, 180);
      g.FillRectangle(gold, 43, 62, 10, 12); g.FillRectangle(gold, 33, 74, 30, 7);
      using (var pen = new Pen(Theme.Gold, 4)) { g.DrawArc(pen, 16, 28, 18, 18, 90, 180); g.DrawArc(pen, 62, 28, 18, 18, 270, 180); }
    }
    using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) {
      g.DrawString(game, Theme.Font(18, FontStyle.Bold), Brushes.White, new RectangleF(94, 16, header.Width - 112, 34), fmt);
      var pct = total == 0 ? 0 : 100 * done / total;
      g.DrawString(total == 0 ? "Achievements" : done + " of " + total + " unlocked  \u00B7  " + pct + "%", Theme.Font(10), Brushes.Gainsboro, 96, 52);
    }
    var track = new RectangleF(96, 84, Math.Max(40, header.Width - 132), 14);
    using (var p = Theme.Round(track, 7)) using (var b = new SolidBrush(Color.FromArgb(55, 255, 255, 255))) g.FillPath(b, p);
    if (total > 0 && done > 0) {
      var fill = new RectangleF(track.X, track.Y, Math.Max(14, track.Width * done / total), track.Height);
      using (var p = Theme.Round(fill, 7)) using (var b = new LinearGradientBrush(track, Theme.Accent, Theme.Gold, 0f)) g.FillPath(b, p);
    }
  }

  void DrawRow(object o, DrawItemEventArgs e) {
    if (e.Index < 0) return;
    try {
      var a = (Achievement)list.Items[e.Index];
      var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
      using (var bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, e.Bounds);
      var card = new RectangleF(e.Bounds.X, e.Bounds.Y + 4, e.Bounds.Width - 2, e.Bounds.Height - 8);
      using (var p = Theme.Round(card, 10)) {
        using (var b = new SolidBrush(a.Done ? Color.FromArgb(40, 37, 72) : Theme.Panel)) g.FillPath(b, p);
        if (a.Done) using (var pen = new Pen(Color.FromArgb(120, Theme.Gold))) g.DrawPath(pen, p);
      }
      var ic = new RectangleF(card.X + 12, card.Y + 10, 44, 44);
      using (var b = new SolidBrush(a.Done ? Theme.Gold : Color.FromArgb(52, 56, 74))) g.FillEllipse(b, ic);
      if (a.Done)
        using (var pen = new Pen(Color.FromArgb(40, 30, 0), 4) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
          g.DrawLines(pen, new[] { new PointF(ic.X + 12, ic.Y + 23), new PointF(ic.X + 20, ic.Y + 31), new PointF(ic.X + 33, ic.Y + 14) });
      else {
        using (var pen = new Pen(Color.FromArgb(150, 156, 178), 3)) g.DrawArc(pen, ic.X + 15, ic.Y + 9, 14, 16, 180, 180);
        using (var b = new SolidBrush(Color.FromArgb(150, 156, 178))) g.FillRectangle(b, ic.X + 12, ic.Y + 22, 20, 14);
      }
      float left = card.X + 70, width = card.Width - 70 - 110;
      using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
      using (var wrap = new StringFormat { Trimming = StringTrimming.EllipsisWord })
      using (var dim = new SolidBrush(Theme.Dim))
      using (var tag = new SolidBrush(a.Done ? Theme.Gold : Theme.Dim))
      using (var right = new StringFormat { Alignment = StringAlignment.Far }) {
        g.DrawString(a.Name, Theme.Font(11, FontStyle.Bold), a.Done ? Brushes.White : Brushes.Gainsboro, new RectangleF(left, card.Y + 8, width, 24), one);
        g.DrawString(string.IsNullOrEmpty(a.About) ? "Hidden achievement" : a.About, Theme.Font(9), dim, new RectangleF(left, card.Y + 32, width, 32), wrap);
        g.DrawString(a.Done ? "UNLOCKED" : "LOCKED", Theme.Font(8.5f, FontStyle.Bold), tag, new RectangleF(card.Right - 104, card.Y + 24, 92, 20), right);
      }
    } catch { }
  }
}
