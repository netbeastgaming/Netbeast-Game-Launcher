// Netbeast - one game in the grid
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

class GameTile : Control {
  public readonly Game Game;
  public event Action<Game> Play;
  public bool Selected;      // highlighted with a controller
  bool hover;

  public GameTile(Game g) {
    Game = g;
    Size = new Size(Library.CoverW, Library.CoverH);
    Margin = new Padding(9);
    Cursor = Cursors.Hand;
    DoubleBuffered = true;
    BackColor = Theme.Bg;
  }

  protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnMouseClick(MouseEventArgs e) {
    base.OnMouseClick(e);
    if (e.Button == MouseButtons.Left && Play != null) Play(Game);
  }

  protected override void OnPaint(PaintEventArgs e) {
    try { Draw(e.Graphics); } catch { }
  }

  void Draw(Graphics g) {
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    g.Clear(Theme.Bg);
    var box = new RectangleF(1, 1, Width - 3, Height - 3);
    using (var shape = Theme.Round(box, 12)) {
      g.SetClip(shape);
      if (Game.Cover != null) g.DrawImage(Game.Cover, 0, 0, Width, Height);
      else {
        using (var back = new LinearGradientBrush(ClientRectangle, Theme.StoreColor(Game.Store), Theme.Panel, 90f)) g.FillRectangle(back, ClientRectangle);
        if (Game.Logo != null) g.DrawImage(Game.Logo, (Width - 96) / 2, 58, 96, 96);
        else {
          using (var ring = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillEllipse(ring, (Width - 96) / 2, 58, 96, 96);
          using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(Game.Name.Substring(0, 1).ToUpper(), Theme.Font(34, FontStyle.Bold), Brushes.White, new RectangleF((Width - 96) / 2, 58, 96, 96), mid);
        }
      }
      using (var shade = new LinearGradientBrush(new RectangleF(0, Height - 116, Width, 117), Color.FromArgb(0, 8, 9, 14), Color.FromArgb(240, 8, 9, 14), 90f))
        g.FillRectangle(shade, 0, Height - 116, Width, 116);
      if (Game.LastPlayed.HasValue)
        using (var dim = new SolidBrush(Color.FromArgb(200, 205, 215)))
          g.DrawString("\u25F7 " + PlayHistory.Relative(Game.LastPlayed.Value), Theme.Font(8, FontStyle.Bold), dim, 10, Height - 72);
      using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        g.DrawString(Game.Name, Theme.Font(10, FontStyle.Bold), Brushes.White, new RectangleF(10, Height - 54, Width - 20, 20), fmt);
      // store chip
      var chipText = Game.Store == "Emulators" && !string.IsNullOrEmpty(Game.Platform) ? Game.Platform : Game.Store;
      var size = g.MeasureString(chipText, Theme.Font(7.5f, FontStyle.Bold));
      var chip = new RectangleF(10, Height - 29, size.Width + 10, 18);
      using (var p = Theme.Round(chip, 9)) using (var b = new SolidBrush(Theme.StoreColor(Game.Store))) g.FillPath(b, p);
      g.DrawString(chipText, Theme.Font(7.5f, FontStyle.Bold), Brushes.White, chip.X + 5, chip.Y + 2);

      if (hover || Selected) {
        using (var dim = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(dim, ClientRectangle);
        float cx = Width / 2f, cy = Height / 2f - 22;
        using (var glow = new SolidBrush(Color.FromArgb(90, Theme.Accent))) g.FillEllipse(glow, cx - 38, cy - 38, 76, 76);
        using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, cx - 30, cy - 30, 60, 60);
        g.FillPolygon(Brushes.White, new[] { new PointF(cx - 9, cy - 14), new PointF(cx - 9, cy + 14), new PointF(cx + 15, cy) });
      }
      g.ResetClip();
      using (var pen = new Pen(hover || Selected ? Theme.Accent : Theme.Line, hover || Selected ? 3 : 1)) g.DrawPath(pen, shape);
    }
    if (PlayTracker.Current == Game) {
      var chip = new RectangleF(10, 10, 84, 22);
      using (var p = Theme.Round(chip, 11)) using (var b = new SolidBrush(Color.FromArgb(235, 40, 170, 100))) g.FillPath(b, p);
      g.FillEllipse(Brushes.White, chip.X + 9, chip.Y + 8, 6, 6);
      g.DrawString("PLAYING", Theme.Font(8, FontStyle.Bold), Brushes.White, chip.X + 20, chip.Y + 3);
    }
    if (Game.Copies != null) {
      var chip = new RectangleF(10, PlayTracker.Current == Game ? 38 : 10, 72, 22);
      using (var p = Theme.Round(chip, 11)) using (var b = new SolidBrush(Color.FromArgb(235, 230, 140, 30))) g.FillPath(b, p);
      using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        g.DrawString(Game.Copies.Count + " copies", Theme.Font(8, FontStyle.Bold), Brushes.White, chip, mid);
    }
    if (Game.Drive != null) {
      var tag = Storage.Short(Game.Drive);
      using (var dim = new SolidBrush(Color.FromArgb(170, 180, 195)))
      using (var right = new StringFormat { Alignment = StringAlignment.Far })
        g.DrawString("\u25A0 " + tag, Theme.Font(7.5f, FontStyle.Bold), dim, new RectangleF(0, Height - 27, Width - 10, 16), right);
    }
    if (Game.NoLauncher) {
      var badge = new RectangleF(Width - 36, 9, 26, 26);
      using (var b = new SolidBrush(Color.FromArgb(220, 10, 10, 16))) g.FillEllipse(b, badge);
      using (var b = new SolidBrush(Theme.Gold))
      using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
      using (var star = new Font("Segoe UI Symbol", 11, FontStyle.Bold))
        g.DrawString("\u2605", star, b, new RectangleF(badge.X, badge.Y + 1, badge.Width, badge.Height), mid);
    }
  }
}
