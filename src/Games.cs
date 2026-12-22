// Netbeast - Built-in games: a few small, original arcade games playable right inside the launcher.
// Everything here is original code with original names; no third-party or trademarked games are bundled.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Shared base for the little games: a focusable, double-buffered panel with a game loop, score, and start/game-over overlay.
abstract class MiniGame : Panel {
  protected readonly Timer loop = new Timer();
  protected int score;
  protected bool over;
  protected bool started;

  protected MiniGame() {
    DoubleBuffered = true;
    BackColor = Theme.Bg;
    SetStyle(ControlStyles.Selectable, true);
    TabStop = true;
    loop.Tick += delegate { if (started && !over) { Step(); Invalidate(); } };
  }

  public abstract string Title { get; }
  public abstract string How { get; }
  protected abstract void Step();
  protected abstract void Reset();
  protected abstract void HandleKey(KeyEventArgs e);
  protected virtual void HandleClick(MouseEventArgs e) { }

  public void ShowStart() { started = false; over = false; Invalidate(); }

  public void Begin() {
    if (Width < 20 || Height < 20) return;
    Reset(); started = true; over = false; loop.Start(); Focus(); Invalidate();
  }

  protected void GameOver() { over = true; loop.Stop(); Invalidate(); }

  protected override bool IsInputKey(Keys keyData) {
    switch (keyData) {
      case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
      case Keys.W: case Keys.A: case Keys.S: case Keys.D: case Keys.Space: case Keys.Enter:
        return true;
    }
    return base.IsInputKey(keyData);
  }

  protected override void OnKeyDown(KeyEventArgs e) {
    if (!started || over) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) Begin(); return; }
    HandleKey(e);
    base.OnKeyDown(e);
  }

  protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (!started || over) { Begin(); base.OnMouseDown(e); return; } HandleClick(e); base.OnMouseDown(e); }

  protected override void Dispose(bool disposing) { if (disposing) loop.Dispose(); base.Dispose(disposing); }

  protected void Overlay(Graphics g, string big, string small) {
    using (var dim = new SolidBrush(Color.FromArgb(185, 0, 0, 0))) g.FillRectangle(dim, 0, 0, Width, Height);
    var f1 = Theme.Font(20, FontStyle.Bold);
    var f2 = Theme.Font(10);
    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) {
      g.DrawString(big, f1, Brushes.White, new RectangleF(0, Height / 2f - 36, Width, 40), sf);
      using (var b = new SolidBrush(Theme.Dim)) g.DrawString(small, f2, b, new RectangleF(0, Height / 2f + 6, Width, 30), sf);
    }
  }
}

// --- Serpent (grow-the-snake) ---
class SnakeGame : MiniGame {
  const int Cell = 20;
  int cols, rows, ox, oy;
  readonly List<Point> snake = new List<Point>();
  Point dir, nextDir, food;
  readonly Random rng = new Random();

  public SnakeGame() { loop.Interval = 110; }
  public override string Title { get { return "Serpent"; } }
  public override string How { get { return "Arrow keys (or WASD) to steer. Eat the dots to grow; don't hit the walls or yourself."; } }

  protected override void Reset() {
    cols = Math.Max(8, (Width - 20) / Cell); rows = Math.Max(8, (Height - 20) / Cell);
    ox = (Width - cols * Cell) / 2; oy = (Height - rows * Cell) / 2;
    snake.Clear();
    int cx = cols / 2, cy = rows / 2;
    snake.Add(new Point(cx, cy)); snake.Add(new Point(cx - 1, cy)); snake.Add(new Point(cx - 2, cy));
    dir = new Point(1, 0); nextDir = dir; score = 0; PlaceFood();
  }

  void PlaceFood() {
    for (int i = 0; i < 2000; i++) { var p = new Point(rng.Next(cols), rng.Next(rows)); if (!snake.Contains(p)) { food = p; return; } }
  }

  protected override void HandleKey(KeyEventArgs e) {
    if ((e.KeyCode == Keys.Left || e.KeyCode == Keys.A) && dir.X == 0) nextDir = new Point(-1, 0);
    else if ((e.KeyCode == Keys.Right || e.KeyCode == Keys.D) && dir.X == 0) nextDir = new Point(1, 0);
    else if ((e.KeyCode == Keys.Up || e.KeyCode == Keys.W) && dir.Y == 0) nextDir = new Point(0, -1);
    else if ((e.KeyCode == Keys.Down || e.KeyCode == Keys.S) && dir.Y == 0) nextDir = new Point(0, 1);
  }

  protected override void Step() {
    dir = nextDir;
    var h = snake[0];
    var nh = new Point(h.X + dir.X, h.Y + dir.Y);
    if (nh.X < 0 || nh.Y < 0 || nh.X >= cols || nh.Y >= rows || snake.Contains(nh)) { GameOver(); return; }
    snake.Insert(0, nh);
    if (nh == food) { score += 10; PlaceFood(); } else snake.RemoveAt(snake.Count - 1);
  }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      using (var board = new SolidBrush(Theme.Panel)) g.FillRectangle(board, ox, oy, cols * Cell, rows * Cell);
      using (var fb = new SolidBrush(Color.FromArgb(240, 95, 115))) g.FillEllipse(fb, ox + food.X * Cell + 3, oy + food.Y * Cell + 3, Cell - 6, Cell - 6);
      for (int i = 0; i < snake.Count; i++) {
        var col = i == 0 ? Theme.Accent : Color.FromArgb(96, 82, 200);
        using (var b = new SolidBrush(col)) g.FillRectangle(b, ox + snake[i].X * Cell + 1, oy + snake[i].Y * Cell + 1, Cell - 2, Cell - 2);
      }
      g.DrawString("Score: " + score, Theme.Font(11, FontStyle.Bold), Brushes.White, 10, 8);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, "Game over", "Score " + score + "  \u2014  press Enter to play again");
  }
}

// --- Brick Breaker (paddle + ball + bricks) ---
class BreakoutGame : MiniGame {
  float px, pw = 96, ph = 12;
  float bx, by, vx, vy, br = 7;
  int lives;
  bool left, right, won;
  readonly List<RectangleF> bricks = new List<RectangleF>();
  readonly List<Color> bcol = new List<Color>();

  public BreakoutGame() { loop.Interval = 16; }
  public override string Title { get { return "Brick Breaker"; } }
  public override string How { get { return "Move the paddle with the mouse or \u2190 \u2192. Clear every brick without dropping the ball."; } }

  protected override void Reset() {
    px = Width / 2f - pw / 2; lives = 3; score = 0; won = false;
    LaunchBall(); BuildBricks();
  }
  void LaunchBall() { bx = Width / 2f; by = Height - 54; vx = 3.1f; vy = -3.7f; }
  void BuildBricks() {
    bricks.Clear(); bcol.Clear();
    int cols = Math.Max(6, (Width - 40) / 66); float bw = (Width - 40f) / cols, bh = 24;
    Color[] rc = { Color.FromArgb(240, 95, 115), Color.FromArgb(240, 160, 70), Color.FromArgb(235, 205, 75), Color.FromArgb(120, 200, 120), Theme.Accent };
    for (int r = 0; r < 5; r++) for (int c = 0; c < cols; c++) { bricks.Add(new RectangleF(20 + c * bw + 2, 46 + r * (bh + 6) + 2, bw - 4, bh - 4)); bcol.Add(rc[r]); }
  }
  protected override void HandleKey(KeyEventArgs e) {
    if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A) left = true;
    if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D) right = true;
  }
  protected override void OnKeyUp(KeyEventArgs e) {
    if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A) left = false;
    if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D) right = false;
    base.OnKeyUp(e);
  }
  protected override void OnMouseMove(MouseEventArgs e) { if (started && !over) { px = e.X - pw / 2; Clamp(); } base.OnMouseMove(e); }
  void Clamp() { if (px < 10) px = 10; if (px > Width - 10 - pw) px = Width - 10 - pw; }

  protected override void Step() {
    if (left) px -= 7; if (right) px += 7; Clamp();
    bx += vx; by += vy;
    if (bx < br + 8) { bx = br + 8; vx = Math.Abs(vx); }
    if (bx > Width - br - 8) { bx = Width - br - 8; vx = -Math.Abs(vx); }
    if (by < br + 8) { by = br + 8; vy = Math.Abs(vy); }
    float py = Height - 30;
    if (vy > 0 && by + br >= py && by - br <= py + ph && bx >= px - br && bx <= px + pw + br) {
      vy = -Math.Abs(vy); float hit = (bx - (px + pw / 2)) / (pw / 2); vx = hit * 4.6f;
    }
    for (int i = 0; i < bricks.Count; i++) {
      if (new RectangleF(bx - br, by - br, br * 2, br * 2).IntersectsWith(bricks[i])) {
        bricks.RemoveAt(i); bcol.RemoveAt(i); score += 10; vy = -vy; break;
      }
    }
    if (by - br > Height) { lives--; if (lives <= 0) { GameOver(); return; } LaunchBall(); }
    if (bricks.Count == 0) { won = true; GameOver(); }
  }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      for (int i = 0; i < bricks.Count; i++) using (var b = new SolidBrush(bcol[i])) g.FillRectangle(b, bricks[i]);
      using (var pb = new SolidBrush(Theme.Accent)) g.FillRectangle(pb, px, Height - 30, pw, ph);
      using (var bb = new SolidBrush(Color.White)) g.FillEllipse(bb, bx - br, by - br, br * 2, br * 2);
      g.DrawString("Score: " + score, Theme.Font(11, FontStyle.Bold), Brushes.White, 12, 10);
      using (var sf = new StringFormat { Alignment = StringAlignment.Far })
        g.DrawString("Lives: " + lives, Theme.Font(11, FontStyle.Bold), Brushes.White, new RectangleF(0, 10, Width - 12, 20), sf);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, won ? "You cleared it!" : "Game over", "Score " + score + "  \u2014  press Enter to play again");
  }
}

// --- Paddle Duel (you vs a simple AI) ---
class PongGame : MiniGame {
  float ly, ry, pw = 12, ph = 74;
  float bx, by, vx, vy, br = 8;
  int ls, rs; bool up, down;
  readonly Random rng = new Random();

  public PongGame() { loop.Interval = 16; }
  public override string Title { get { return "Paddle Duel"; } }
  public override string How { get { return "\u2191 \u2193 (or the mouse) move your paddle. First to 7 points wins."; } }

  protected override void Reset() { ly = ry = Height / 2f; ls = rs = 0; score = 0; LaunchBall(1); }
  void LaunchBall(int dir) { bx = Width / 2f; by = Height / 2f; vx = 4.2f * dir; vy = (float)(rng.NextDouble() * 4 - 2); }

  protected override void HandleKey(KeyEventArgs e) {
    if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W) up = true;
    if (e.KeyCode == Keys.Down || e.KeyCode == Keys.S) down = true;
  }
  protected override void OnKeyUp(KeyEventArgs e) {
    if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W) up = false;
    if (e.KeyCode == Keys.Down || e.KeyCode == Keys.S) down = false;
    base.OnKeyUp(e);
  }
  protected override void OnMouseMove(MouseEventArgs e) { if (started && !over) { ly = e.Y; ClampPaddle(ref ly); } base.OnMouseMove(e); }
  void ClampPaddle(ref float y) { if (y < ph / 2 + 6) y = ph / 2 + 6; if (y > Height - ph / 2 - 6) y = Height - ph / 2 - 6; }

  protected override void Step() {
    if (up) ly -= 6.5f; if (down) ly += 6.5f; ClampPaddle(ref ly);
    float aim = by - ry; float ai = Math.Max(-4.6f, Math.Min(4.6f, aim)); ry += ai; ClampPaddle(ref ry);
    bx += vx; by += vy;
    if (by < br + 4) { by = br + 4; vy = Math.Abs(vy); }
    if (by > Height - br - 4) { by = Height - br - 4; vy = -Math.Abs(vy); }
    if (vx < 0 && bx - br <= 30 + pw && bx - br >= 24 && Math.Abs(by - ly) <= ph / 2 + br) { vx = Math.Abs(vx) * 1.03f; vy += (by - ly) / 14f; }
    if (vx > 0 && bx + br >= Width - 30 - pw && bx + br <= Width - 24 && Math.Abs(by - ry) <= ph / 2 + br) { vx = -Math.Abs(vx) * 1.03f; vy += (by - ry) / 14f; }
    if (bx < 0) { rs++; if (rs >= 7) { GameOver(); return; } LaunchBall(1); }
    if (bx > Width) { ls++; if (ls >= 7) { GameOver(); return; } LaunchBall(-1); }
  }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      using (var dash = new Pen(Color.FromArgb(60, 255, 255, 255), 2) { DashStyle = DashStyle.Dash }) g.DrawLine(dash, Width / 2, 6, Width / 2, Height - 6);
      using (var pb = new SolidBrush(Theme.Accent)) { g.FillRectangle(pb, 30, ly - ph / 2, pw, ph); g.FillRectangle(pb, Width - 30 - pw, ry - ph / 2, pw, ph); }
      using (var bb = new SolidBrush(Color.White)) g.FillEllipse(bb, bx - br, by - br, br * 2, br * 2);
      var bf = Theme.Font(22, FontStyle.Bold);
      using (var sf = new StringFormat { Alignment = StringAlignment.Center }) {
        g.DrawString(ls.ToString(), bf, Brushes.White, new RectangleF(0, 10, Width / 2f - 10, 34), sf);
        g.DrawString(rs.ToString(), bf, Brushes.White, new RectangleF(Width / 2f + 10, 10, Width / 2f - 10, 34), sf);
      }
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, ls > rs ? "You win!" : "AI wins", "Final " + ls + " \u2013 " + rs + "  \u2014  press Enter to play again");
  }
}

// --- Twos (slide and merge matching tiles) ---
class TwosGame : MiniGame {
  readonly int[,] grid = new int[4, 4];
  readonly Random rng = new Random();

  public TwosGame() { loop.Interval = 1000000; }
  public override string Title { get { return "Twos"; } }
  public override string How { get { return "Arrow keys (or WASD) slide the tiles; matching tiles merge and double. Get a high score!"; } }

  protected override void Reset() { Array.Clear(grid, 0, grid.Length); score = 0; Spawn(); Spawn(); }
  protected override void Step() { }

  void Spawn() {
    var free = new List<Point>();
    for (int x = 0; x < 4; x++) for (int y = 0; y < 4; y++) if (grid[x, y] == 0) free.Add(new Point(x, y));
    if (free.Count == 0) return;
    var p = free[rng.Next(free.Count)]; grid[p.X, p.Y] = rng.NextDouble() < 0.1 ? 4 : 2;
  }

  bool Move(int dx, int dy) {
    bool changed = false; var merged = new bool[4, 4];
    int[] order = { 0, 1, 2, 3 }; int[] rev = { 3, 2, 1, 0 };
    int[] xs = dx > 0 ? rev : order; int[] ys = dy > 0 ? rev : order;
    for (int yi = 0; yi < 4; yi++) for (int xi = 0; xi < 4; xi++) {
      int x = xs[xi], y = ys[yi];
      if (grid[x, y] == 0) continue;
      int nx = x, ny = y;
      while (true) {
        int tx = nx + dx, ty = ny + dy;
        if (tx < 0 || ty < 0 || tx > 3 || ty > 3) break;
        if (grid[tx, ty] == 0) { grid[tx, ty] = grid[nx, ny]; grid[nx, ny] = 0; nx = tx; ny = ty; changed = true; }
        else if (grid[tx, ty] == grid[nx, ny] && !merged[tx, ty] && !merged[nx, ny]) {
          grid[tx, ty] *= 2; score += grid[tx, ty]; grid[nx, ny] = 0; merged[tx, ty] = true; changed = true; break;
        } else break;
      }
    }
    return changed;
  }

  bool CanMove() {
    for (int x = 0; x < 4; x++) for (int y = 0; y < 4; y++) {
      if (grid[x, y] == 0) return true;
      if (x < 3 && grid[x, y] == grid[x + 1, y]) return true;
      if (y < 3 && grid[x, y] == grid[x, y + 1]) return true;
    }
    return false;
  }

  protected override void HandleKey(KeyEventArgs e) {
    bool m = false;
    if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A) m = Move(-1, 0);
    else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D) m = Move(1, 0);
    else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W) m = Move(0, -1);
    else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.S) m = Move(0, 1);
    if (m) { Spawn(); if (!CanMove()) GameOver(); Invalidate(); }
  }

  static Color TileColor(int v) {
    switch (v) {
      case 2: return Color.FromArgb(58, 62, 84);
      case 4: return Color.FromArgb(72, 78, 116);
      case 8: return Color.FromArgb(92, 92, 190);
      case 16: return Color.FromArgb(122, 92, 232);
      case 32: return Color.FromArgb(152, 90, 222);
      case 64: return Color.FromArgb(190, 92, 198);
      case 128: return Color.FromArgb(232, 150, 70);
      case 256: return Color.FromArgb(236, 176, 60);
      case 512: return Color.FromArgb(240, 200, 60);
      case 1024: return Color.FromArgb(240, 214, 72);
      default: return Color.FromArgb(240, 226, 92);
    }
  }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      int size = Math.Min(Width, Height) - 70; if (size < 160) size = 160;
      int cell = size / 4; int ox = (Width - cell * 4) / 2, oy = (Height - cell * 4) / 2 + 14;
      using (var bg = new SolidBrush(Theme.Panel)) g.FillRectangle(bg, ox - 6, oy - 6, cell * 4 + 12, cell * 4 + 12);
      for (int x = 0; x < 4; x++) for (int y = 0; y < 4; y++) {
        var cellRect = new Rectangle(ox + x * cell + 4, oy + y * cell + 4, cell - 8, cell - 8);
        int v = grid[x, y];
        using (var cb = new SolidBrush(v == 0 ? Color.FromArgb(40, 43, 58) : TileColor(v)))
        using (var path = Theme.Round(new RectangleF(cellRect.X, cellRect.Y, cellRect.Width, cellRect.Height), 8)) g.FillPath(cb, path);
        if (v != 0) {
          var tf = Theme.Font(v >= 1024 ? 15 : 19, FontStyle.Bold);
          using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(v.ToString(), tf, v <= 4 ? Brushes.White : Brushes.Black, cellRect, sf);
        }
      }
      g.DrawString("Score: " + score, Theme.Font(12, FontStyle.Bold), Brushes.White, ox - 2, oy - 34 < 2 ? 4 : oy - 34);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, "No moves left", "Score " + score + "  \u2014  press Enter to play again");
  }
}

// --- Maze Muncher (original maze dot-eater; eat the pips, dodge the chasers) ---
class MazeGame : MiniGame {
  static readonly string[] Map = {
    "###################",
    "#........#........#",
    "#.##.##.....##.##.#",
    "#.................#",
    "#.##.#.#####.#.##.#",
    "#....#...#...#....#",
    "####.###.#.###.####",
    "#......#...#......#",
    "####.#.#####.#.####",
    "#....#.......#....#",
    "#.##.###.#.###.##.#",
    "#.................#",
    "#.##.##.....##.##.#",
    "#........#........#",
    "###################",
  };
  int cols, rows, cell, ox, oy, lives, tick;
  bool[,] wall, pip; int pips; bool won;
  Point pl, plDir, plNext, plStart;
  readonly List<Point> bots = new List<Point>();
  readonly List<Point> bdir = new List<Point>();
  readonly List<Point> botStart = new List<Point>();
  readonly Random rng = new Random();
  static readonly Point[] Dirs = { new Point(1, 0), new Point(-1, 0), new Point(0, 1), new Point(0, -1) };
  readonly Color[] botColors = { Color.FromArgb(240, 95, 115), Color.FromArgb(240, 170, 70), Color.FromArgb(90, 200, 150) };

  public MazeGame() { loop.Interval = 150; }
  public override string Title { get { return "Maze Muncher"; } }
  public override string How { get { return "Arrow keys (or WASD) to move. Eat every pip and don't get caught by the chasers."; } }

  protected override void Reset() {
    rows = Map.Length; cols = Map[0].Length;
    wall = new bool[cols, rows]; pip = new bool[cols, rows];
    for (int y = 0; y < rows; y++) for (int x = 0; x < cols; x++) wall[x, y] = Map[y][x] == '#';
    plStart = new Point(cols / 2, rows - 2);
    if (wall[plStart.X, plStart.Y]) for (int y = rows - 2; y >= 1; y--) { bool f = false; for (int x = 1; x < cols - 1; x++) if (!wall[x, y]) { plStart = new Point(x, y); f = true; break; } if (f) break; }
    var reach = new bool[cols, rows]; var q = new Queue<Point>(); q.Enqueue(plStart); reach[plStart.X, plStart.Y] = true;
    while (q.Count > 0) { var p = q.Dequeue(); foreach (var d in Dirs) { int nx = p.X + d.X, ny = p.Y + d.Y; if (nx >= 0 && ny >= 0 && nx < cols && ny < rows && !wall[nx, ny] && !reach[nx, ny]) { reach[nx, ny] = true; q.Enqueue(new Point(nx, ny)); } } }
    pips = 0;
    for (int y = 0; y < rows; y++) for (int x = 0; x < cols; x++) if (reach[x, y] && !(x == plStart.X && y == plStart.Y)) { pip[x, y] = true; pips++; }
    pl = plStart; plDir = new Point(0, 0); plNext = plDir;
    bots.Clear(); bdir.Clear(); botStart.Clear();
    var cand = new List<Point>();
    for (int y = 0; y < rows; y++) for (int x = 0; x < cols; x++) if (reach[x, y] && Dist(new Point(x, y), plStart) > (cols + rows) / 3) cand.Add(new Point(x, y));
    for (int i = 0; i < 3; i++) { Point b = cand.Count > 0 ? cand[rng.Next(cand.Count)] : plStart; bots.Add(b); botStart.Add(b); bdir.Add(new Point(0, 0)); }
    lives = 3; score = 0; tick = 0; won = false;
  }

  static int Dist(Point a, Point b) { return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y); }
  bool Free(int x, int y) { return x >= 0 && y >= 0 && x < cols && y < rows && !wall[x, y]; }

  protected override void HandleKey(KeyEventArgs e) {
    if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A) plNext = new Point(-1, 0);
    else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D) plNext = new Point(1, 0);
    else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W) plNext = new Point(0, -1);
    else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.S) plNext = new Point(0, 1);
  }

  protected override void Step() {
    tick++;
    if (Free(pl.X + plNext.X, pl.Y + plNext.Y)) plDir = plNext;
    if (Free(pl.X + plDir.X, pl.Y + plDir.Y)) { pl = new Point(pl.X + plDir.X, pl.Y + plDir.Y); if (pip[pl.X, pl.Y]) { pip[pl.X, pl.Y] = false; pips--; score += 10; } }
    if (Caught()) { Hit(); return; }
    if (tick % 2 == 0) {
      for (int i = 0; i < bots.Count; i++) {
        var b = bots[i]; var best = bdir[i]; int bestD = int.MaxValue; var opts = new List<Point>();
        foreach (var d in Dirs) { if (d.X == -bdir[i].X && d.Y == -bdir[i].Y) continue; if (Free(b.X + d.X, b.Y + d.Y)) opts.Add(d); }
        if (opts.Count == 0) foreach (var d in Dirs) if (Free(b.X + d.X, b.Y + d.Y)) opts.Add(d);
        if (opts.Count > 0) {
          if (rng.NextDouble() < 0.72) { foreach (var d in opts) { int dd = Dist(new Point(b.X + d.X, b.Y + d.Y), pl); if (dd < bestD) { bestD = dd; best = d; } } }
          else best = opts[rng.Next(opts.Count)];
          bdir[i] = best; bots[i] = new Point(b.X + best.X, b.Y + best.Y);
        }
      }
    }
    if (Caught()) { Hit(); return; }
    if (pips <= 0) { won = true; GameOver(); }
  }
  bool Caught() { foreach (var b in bots) if (b == pl) return true; return false; }
  void Hit() { lives--; if (lives <= 0) { GameOver(); return; } pl = plStart; plDir = new Point(0, 0); plNext = plDir; for (int i = 0; i < bots.Count; i++) { bots[i] = botStart[i]; bdir[i] = new Point(0, 0); } }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      cell = Math.Min((Width - 20) / cols, (Height - 44) / rows); if (cell < 6) cell = 6;
      ox = (Width - cell * cols) / 2; oy = (Height - cell * rows) / 2 + 10;
      for (int y = 0; y < rows; y++) for (int x = 0; x < cols; x++) {
        if (wall[x, y]) { using (var wb = new SolidBrush(Color.FromArgb(44, 48, 86))) g.FillRectangle(wb, ox + x * cell, oy + y * cell, cell, cell); }
        else if (pip[x, y]) { using (var pb = new SolidBrush(Color.FromArgb(235, 220, 140))) g.FillEllipse(pb, ox + x * cell + cell / 2 - 2, oy + y * cell + cell / 2 - 2, 4, 4); }
      }
      using (var p2 = new SolidBrush(Theme.Accent)) g.FillEllipse(p2, ox + pl.X * cell + 2, oy + pl.Y * cell + 2, cell - 4, cell - 4);
      for (int i = 0; i < bots.Count; i++) using (var bb = new SolidBrush(botColors[i % botColors.Length])) g.FillEllipse(bb, ox + bots[i].X * cell + 2, oy + bots[i].Y * cell + 2, cell - 4, cell - 4);
      g.DrawString("Score: " + score + "     Lives: " + lives, Theme.Font(11, FontStyle.Bold), Brushes.White, 10, 6);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, won ? "Maze cleared!" : "Caught!", "Score " + score + "  \u2014  press Enter to play again");
  }
}

// --- Star Defender (original fixed-screen alien shooter) ---
class ShooterGame : MiniGame {
  float shipX, shipW = 46;
  readonly List<RectangleF> aliens = new List<RectangleF>();
  readonly List<PointF> shots = new List<PointF>();
  readonly List<PointF> bombs = new List<PointF>();
  float adx; int lives, fireCd, tick; bool left, right, won;
  readonly Random rng = new Random();

  public ShooterGame() { loop.Interval = 16; }
  public override string Title { get { return "Star Defender"; } }
  public override string How { get { return "\u2190 \u2192 (or A/D) to move, Space to fire. Clear the aliens before they reach you."; } }

  protected override void Reset() {
    shipX = Width / 2f; lives = 3; score = 0; adx = 1.1f; won = false; fireCd = 0; tick = 0;
    aliens.Clear(); shots.Clear(); bombs.Clear();
    int cols = 8, rows = 4; float aw = 34, ah = 22, gap = 14; float startX = (Width - (cols * (aw + gap) - gap)) / 2f;
    for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) aliens.Add(new RectangleF(startX + c * (aw + gap), 50 + r * (ah + gap), aw, ah));
  }
  protected override void HandleKey(KeyEventArgs e) {
    if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A) left = true;
    if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D) right = true;
    if (e.KeyCode == Keys.Space && fireCd <= 0) { shots.Add(new PointF(shipX, Height - 42)); fireCd = 12; }
  }
  protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A) left = false; if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D) right = false; base.OnKeyUp(e); }

  protected override void Step() {
    tick++; if (fireCd > 0) fireCd--;
    if (left) shipX -= 6; if (right) shipX += 6; if (shipX < shipW / 2 + 6) shipX = shipW / 2 + 6; if (shipX > Width - shipW / 2 - 6) shipX = Width - shipW / 2 - 6;
    float minx = 1e9f, maxx = -1e9f;
    for (int i = 0; i < aliens.Count; i++) { var a = aliens[i]; a.X += adx; aliens[i] = a; if (a.X < minx) minx = a.X; if (a.X + a.Width > maxx) maxx = a.X + a.Width; }
    if (aliens.Count > 0 && (minx < 10 || maxx > Width - 10)) { adx = -adx; for (int i = 0; i < aliens.Count; i++) { var a = aliens[i]; a.Y += 18; a.X += adx; aliens[i] = a; if (a.Y + a.Height >= Height - 44) { GameOver(); return; } } }
    if (aliens.Count > 0 && tick % 45 == 0) { var a = aliens[rng.Next(aliens.Count)]; bombs.Add(new PointF(a.X + a.Width / 2, a.Y + a.Height)); }
    for (int i = bombs.Count - 1; i >= 0; i--) { var b = bombs[i]; b.Y += 5; bombs[i] = b; if (b.Y > Height) bombs.RemoveAt(i); else if (Math.Abs(b.X - shipX) < shipW / 2 && b.Y > Height - 44) { bombs.RemoveAt(i); lives--; if (lives <= 0) { GameOver(); return; } } }
    for (int i = shots.Count - 1; i >= 0; i--) { var s = shots[i]; s.Y -= 9; shots[i] = s; if (s.Y < 0) { shots.RemoveAt(i); continue; } for (int j = 0; j < aliens.Count; j++) if (aliens[j].Contains(s.X, s.Y)) { aliens.RemoveAt(j); shots.RemoveAt(i); score += 20; break; } }
    if (aliens.Count == 0) { won = true; GameOver(); }
  }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      using (var ab = new SolidBrush(Color.FromArgb(120, 200, 150))) foreach (var a in aliens) g.FillRectangle(ab, a);
      using (var sb = new SolidBrush(Color.White)) foreach (var s in shots) g.FillRectangle(sb, s.X - 1.5f, s.Y - 6, 3, 10);
      using (var bb = new SolidBrush(Color.FromArgb(240, 120, 120))) foreach (var b in bombs) g.FillRectangle(bb, b.X - 1.5f, b.Y, 3, 9);
      using (var pb = new SolidBrush(Theme.Accent)) g.FillPolygon(pb, new[] { new PointF(shipX, Height - 44), new PointF(shipX - shipW / 2, Height - 28), new PointF(shipX + shipW / 2, Height - 28) });
      g.DrawString("Score: " + score + "     Lives: " + lives, Theme.Font(11, FontStyle.Bold), Brushes.White, 10, 8);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, won ? "Wave cleared!" : "Game over", "Score " + score + "  \u2014  press Enter to play again");
  }
}

// --- Asteroid Field (original drifting-rock shooter with wrap-around) ---
class AsteroidGame : MiniGame {
  float x, y, ang, vx, vy; bool thrust, tl, tr; int fireCd, lives; bool won;
  readonly List<float[]> rocks = new List<float[]>();
  readonly List<float[]> shots = new List<float[]>();
  readonly Random rng = new Random();

  public AsteroidGame() { loop.Interval = 16; }
  public override string Title { get { return "Asteroid Field"; } }
  public override string How { get { return "\u2190 \u2192 rotate, \u2191 thrust, Space to shoot. Blast the rocks \u2014 big ones split in two."; } }

  protected override void Reset() {
    x = Width / 2f; y = Height / 2f; ang = -90; vx = vy = 0; lives = 3; score = 0; won = false; fireCd = 0;
    rocks.Clear(); shots.Clear();
    for (int i = 0; i < 5; i++) SpawnRock(28, RandEdge());
  }
  PointF RandEdge() { double a = rng.NextDouble() * Math.PI * 2; return new PointF((float)(x + Math.Cos(a) * 230), (float)(y + Math.Sin(a) * 170)); }
  void SpawnRock(float r, PointF p) { double a = rng.NextDouble() * Math.PI * 2; float sp = (float)(0.6 + rng.NextDouble() * 1.3); rocks.Add(new float[] { p.X, p.Y, (float)Math.Cos(a) * sp, (float)Math.Sin(a) * sp, r }); }

  protected override void HandleKey(KeyEventArgs e) {
    if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A) tl = true;
    if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D) tr = true;
    if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W) thrust = true;
    if (e.KeyCode == Keys.Space && fireCd <= 0) { double r = ang * Math.PI / 180; shots.Add(new float[] { x, y, (float)Math.Cos(r) * 7 + vx, (float)Math.Sin(r) * 7 + vy, 60 }); fireCd = 10; }
  }
  protected override void OnKeyUp(KeyEventArgs e) {
    if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A) tl = false;
    if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D) tr = false;
    if (e.KeyCode == Keys.Up || e.KeyCode == Keys.W) thrust = false;
    base.OnKeyUp(e);
  }
  float Wrap(float v, float max) { if (v < 0) v += max; if (v > max) v -= max; return v; }

  protected override void Step() {
    if (fireCd > 0) fireCd--;
    if (tl) ang -= 5; if (tr) ang += 5;
    if (thrust) { double r = ang * Math.PI / 180; vx += (float)Math.Cos(r) * 0.18f; vy += (float)Math.Sin(r) * 0.18f; }
    vx *= 0.99f; vy *= 0.99f; x = Wrap(x + vx, Width); y = Wrap(y + vy, Height);
    for (int i = shots.Count - 1; i >= 0; i--) { var s = shots[i]; s[0] = Wrap(s[0] + s[2], Width); s[1] = Wrap(s[1] + s[3], Height); s[4] -= 1; if (s[4] <= 0) shots.RemoveAt(i); }
    for (int i = 0; i < rocks.Count; i++) { var rk = rocks[i]; rk[0] = Wrap(rk[0] + rk[2], Width); rk[1] = Wrap(rk[1] + rk[3], Height); }
    for (int i = rocks.Count - 1; i >= 0; i--) for (int j = shots.Count - 1; j >= 0; j--) { float dx = rocks[i][0] - shots[j][0], dy = rocks[i][1] - shots[j][1]; if (dx * dx + dy * dy < rocks[i][4] * rocks[i][4]) { float rr = rocks[i][4]; var pp = new PointF(rocks[i][0], rocks[i][1]); rocks.RemoveAt(i); shots.RemoveAt(j); score += 20; if (rr > 16) { SpawnRock(rr * 0.55f, pp); SpawnRock(rr * 0.55f, pp); } break; } }
    for (int i = 0; i < rocks.Count; i++) { float dx = rocks[i][0] - x, dy = rocks[i][1] - y; if (dx * dx + dy * dy < (rocks[i][4] + 8) * (rocks[i][4] + 8)) { lives--; if (lives <= 0) { GameOver(); return; } x = Width / 2f; y = Height / 2f; vx = vy = 0; break; } }
    if (rocks.Count == 0) { won = true; GameOver(); }
  }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      using (var rp = new Pen(Color.FromArgb(180, 190, 210), 2)) foreach (var rk in rocks) g.DrawEllipse(rp, rk[0] - rk[4], rk[1] - rk[4], rk[4] * 2, rk[4] * 2);
      using (var sp = new SolidBrush(Color.White)) foreach (var s in shots) g.FillEllipse(sp, s[0] - 2, s[1] - 2, 4, 4);
      double r = ang * Math.PI / 180;
      var nose = new PointF(x + (float)Math.Cos(r) * 14, y + (float)Math.Sin(r) * 14);
      var l = new PointF(x + (float)Math.Cos(r + 2.5) * 11, y + (float)Math.Sin(r + 2.5) * 11);
      var rt = new PointF(x + (float)Math.Cos(r - 2.5) * 11, y + (float)Math.Sin(r - 2.5) * 11);
      using (var pb = new Pen(Theme.Accent, 2)) g.DrawPolygon(pb, new[] { nose, l, rt });
      g.DrawString("Score: " + score + "     Lives: " + lives, Theme.Font(11, FontStyle.Bold), Brushes.White, 10, 8);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, won ? "Field cleared!" : "Game over", "Score " + score + "  \u2014  press Enter to play again");
  }
}

// --- Minefield (original minesweeper) ---
class MinefieldGame : MiniGame {
  const int N = 10, Mines = 14;
  bool[,] mine, open, flag; int cell, ox, oy, opened; bool won, firstClick;
  readonly Random rng = new Random();

  public MinefieldGame() { loop.Interval = 1000000; }
  public override string Title { get { return "Minefield"; } }
  public override string How { get { return "Left-click reveals a cell, right-click flags a mine. Clear every safe cell to win."; } }

  protected override void Reset() { mine = new bool[N, N]; open = new bool[N, N]; flag = new bool[N, N]; won = false; opened = 0; score = 0; firstClick = true; int placed = 0; while (placed < Mines) { int x = rng.Next(N), y = rng.Next(N); if (!mine[x, y]) { mine[x, y] = true; placed++; } } }
  int Count(int x, int y) { int c = 0; for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) { int nx = x + dx, ny = y + dy; if (nx >= 0 && ny >= 0 && nx < N && ny < N && mine[nx, ny]) c++; } return c; }
  void Reveal(int x, int y) { if (x < 0 || y < 0 || x >= N || y >= N || open[x, y] || flag[x, y]) return; open[x, y] = true; opened++; if (!mine[x, y] && Count(x, y) == 0) for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) Reveal(x + dx, y + dy); }
  protected override void HandleKey(KeyEventArgs e) { }
  protected override void Step() { }
  protected override void HandleClick(MouseEventArgs e) {
    if (cell <= 0) return; int gx = (e.X - ox) / cell, gy = (e.Y - oy) / cell; if (gx < 0 || gy < 0 || gx >= N || gy >= N) return;
    if (e.Button == MouseButtons.Right) { if (!open[gx, gy]) flag[gx, gy] = !flag[gx, gy]; Invalidate(); return; }
    if (flag[gx, gy]) return;
    if (firstClick) { firstClick = false; if (mine[gx, gy]) { mine[gx, gy] = false; for (int t = 0; t < 10000; t++) { int rx = rng.Next(N), ry = rng.Next(N); if (!mine[rx, ry] && !(rx == gx && ry == gy)) { mine[rx, ry] = true; break; } } } }
    if (mine[gx, gy]) { for (int x = 0; x < N; x++) for (int y = 0; y < N; y++) if (mine[x, y]) open[x, y] = true; GameOver(); return; }
    Reveal(gx, gy); score = opened * 10;
    if (opened >= N * N - Mines) { won = true; GameOver(); }
    Invalidate();
  }
  static Brush NumBrush(int c) { switch (c) { case 1: return Brushes.CornflowerBlue; case 2: return Brushes.MediumSeaGreen; case 3: return Brushes.IndianRed; case 4: return Brushes.MediumPurple; default: return Brushes.Goldenrod; } }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      cell = Math.Min((Width - 20) / N, (Height - 54) / N); if (cell < 14) cell = 14;
      ox = (Width - cell * N) / 2; oy = (Height - cell * N) / 2 + 12;
      for (int x = 0; x < N; x++) for (int y = 0; y < N; y++) {
        var r = new Rectangle(ox + x * cell + 1, oy + y * cell + 1, cell - 2, cell - 2);
        if (open[x, y]) {
          if (mine[x, y]) { using (var mb = new SolidBrush(Color.FromArgb(200, 70, 80))) g.FillRectangle(mb, r); using (var cb = new SolidBrush(Color.Black)) g.FillEllipse(cb, r.X + cell / 2 - 4, r.Y + cell / 2 - 4, 8, 8); }
          else { using (var ob = new SolidBrush(Color.FromArgb(32, 34, 48))) g.FillRectangle(ob, r); int c = Count(x, y); if (c > 0) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(c.ToString(), Theme.Font(cell / 2.2f, FontStyle.Bold), NumBrush(c), r, sf); }
        } else { using (var cb = new SolidBrush(Theme.PanelHi)) g.FillRectangle(cb, r); if (flag[x, y]) using (var fb = new SolidBrush(Color.FromArgb(240, 170, 70))) g.FillRectangle(fb, r.X + cell / 3, r.Y + cell / 4, cell / 3, cell / 2); }
      }
      g.DrawString("Mines: " + Mines + "      Cleared: " + opened, Theme.Font(11, FontStyle.Bold), Brushes.White, ox, oy - 28 < 2 ? 4 : oy - 28);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, won ? "Cleared!" : "Boom!", (won ? "You cleared the field" : "You hit a mine") + "  \u2014  press Enter to play again");
  }
}

// --- Tic-Tac-Toe (you are X, vs a simple AI) ---
class TicTacToeGame : MiniGame {
  readonly int[] b = new int[9]; int cell, ox, oy, winner; bool draw;
  public TicTacToeGame() { loop.Interval = 1000000; }
  public override string Title { get { return "Tic-Tac-Toe"; } }
  public override string How { get { return "Click a square to place your X. Get three in a row before the computer does."; } }
  protected override void Reset() { for (int i = 0; i < 9; i++) b[i] = 0; winner = 0; draw = false; score = 0; }
  protected override void HandleKey(KeyEventArgs e) { }
  protected override void Step() { }
  static readonly int[][] Lines = { new[] { 0, 1, 2 }, new[] { 3, 4, 5 }, new[] { 6, 7, 8 }, new[] { 0, 3, 6 }, new[] { 1, 4, 7 }, new[] { 2, 5, 8 }, new[] { 0, 4, 8 }, new[] { 2, 4, 6 } };
  int Win() { foreach (var l in Lines) if (b[l[0]] != 0 && b[l[0]] == b[l[1]] && b[l[1]] == b[l[2]]) return b[l[0]]; return 0; }
  bool Full() { for (int i = 0; i < 9; i++) if (b[i] == 0) return false; return true; }
  int FindWin(int who) { for (int i = 0; i < 9; i++) if (b[i] == 0) { b[i] = who; bool w = Win() == who; b[i] = 0; if (w) return i; } return -1; }
  void AiMove() { int m = FindWin(2); if (m < 0) m = FindWin(1); if (m < 0 && b[4] == 0) m = 4; if (m < 0) { int[] pref = { 0, 2, 6, 8, 1, 3, 5, 7 }; foreach (var p in pref) if (b[p] == 0) { m = p; break; } } if (m >= 0) b[m] = 2; }
  protected override void HandleClick(MouseEventArgs e) {
    if (winner != 0 || draw || cell <= 0) return;
    int gx = (e.X - ox) / cell, gy = (e.Y - oy) / cell; if (gx < 0 || gy < 0 || gx >= 3 || gy >= 3) return; int i = gy * 3 + gx;
    if (b[i] != 0) return; b[i] = 1; winner = Win(); if (winner != 0 || Full()) { Finish(); return; }
    AiMove(); winner = Win(); if (winner != 0 || Full()) Finish();
    Invalidate();
  }
  void Finish() { if (winner == 0 && Full()) draw = true; if (winner == 1) score = 1; GameOver(); }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      int sz = Math.Min(Width, Height) - 80; if (sz < 150) sz = 150; cell = sz / 3;
      ox = (Width - cell * 3) / 2; oy = (Height - cell * 3) / 2 + 6;
      using (var bg = new SolidBrush(Theme.Panel)) g.FillRectangle(bg, ox - 6, oy - 6, cell * 3 + 12, cell * 3 + 12);
      using (var gp = new Pen(Color.FromArgb(70, 74, 100), 3)) for (int i = 1; i < 3; i++) { g.DrawLine(gp, ox + i * cell, oy, ox + i * cell, oy + cell * 3); g.DrawLine(gp, ox, oy + i * cell, ox + cell * 3, oy + i * cell); }
      for (int i = 0; i < 9; i++) { int x = i % 3, y = i / 3; var r = new Rectangle(ox + x * cell, oy + y * cell, cell, cell);
        if (b[i] == 1) { using (var p = new Pen(Theme.Accent, 6)) { g.DrawLine(p, r.X + cell * 0.25f, r.Y + cell * 0.25f, r.Right - cell * 0.25f, r.Bottom - cell * 0.25f); g.DrawLine(p, r.Right - cell * 0.25f, r.Y + cell * 0.25f, r.X + cell * 0.25f, r.Bottom - cell * 0.25f); } }
        else if (b[i] == 2) { using (var p = new Pen(Color.FromArgb(240, 170, 70), 6)) g.DrawEllipse(p, r.X + cell * 0.22f, r.Y + cell * 0.22f, cell * 0.56f, cell * 0.56f); }
      }
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, winner == 1 ? "You win!" : winner == 2 ? "Computer wins" : "Draw", "Press Enter to play again");
  }
}

// --- Memory Match (flip cards to find pairs) ---
class MemoryGame : MiniGame {
  readonly int[] val = new int[16]; readonly bool[] shown = new bool[16]; readonly bool[] done = new bool[16];
  int first = -1, second = -1, flipTimer, cell, ox, oy, moves, pairs; bool won;
  readonly Random rng = new Random();
  static readonly Color[] Pal = { Color.FromArgb(240,95,115), Color.FromArgb(240,170,70), Color.FromArgb(235,215,80), Color.FromArgb(120,200,120), Color.FromArgb(90,180,230), Theme.Accent, Color.FromArgb(220,120,210), Color.FromArgb(120,210,195) };

  public MemoryGame() { loop.Interval = 30; }
  public override string Title { get { return "Memory Match"; } }
  public override string How { get { return "Click two cards to flip them. Find all eight matching pairs in as few moves as you can."; } }

  protected override void Reset() {
    for (int i = 0; i < 16; i++) { val[i] = i / 2; shown[i] = false; done[i] = false; }
    for (int i = 15; i > 0; i--) { int j = rng.Next(i + 1); int t = val[i]; val[i] = val[j]; val[j] = t; }
    first = second = -1; flipTimer = 0; moves = 0; pairs = 0; score = 0; won = false;
  }
  protected override void HandleKey(KeyEventArgs e) { }
  protected override void Step() {
    if (flipTimer > 0) { flipTimer--; if (flipTimer == 0) {
      if (val[first] != val[second]) { shown[first] = false; shown[second] = false; }
      else { done[first] = true; done[second] = true; pairs++; score = pairs * 100; if (pairs >= 8) { won = true; GameOver(); } }
      first = second = -1;
    } }
  }
  protected override void HandleClick(MouseEventArgs e) {
    if (flipTimer > 0 || cell <= 0) return;
    int gx = (e.X - ox) / cell, gy = (e.Y - oy) / cell; if (gx < 0 || gy < 0 || gx >= 4 || gy >= 4) return; int i = gy * 4 + gx;
    if (shown[i] || done[i]) return; shown[i] = true;
    if (first < 0) first = i; else { second = i; moves++; flipTimer = 18; }
    Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      int sz = Math.Min(Width, Height) - 70; if (sz < 200) sz = 200; cell = sz / 4;
      ox = (Width - cell * 4) / 2; oy = (Height - cell * 4) / 2 + 10;
      for (int i = 0; i < 16; i++) { int x = i % 4, y = i / 4; var r = new RectangleF(ox + x * cell + 5, oy + y * cell + 5, cell - 10, cell - 10);
        bool face = shown[i] || done[i];
        using (var cb = new SolidBrush(face ? Pal[val[i]] : Theme.PanelHi)) using (var path = Theme.Round(r, 8)) g.FillPath(cb, path);
        if (done[i]) { using (var ov = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) using (var path = Theme.Round(r, 8)) g.FillPath(ov, path); }
        if (face) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString((char)('A' + val[i]) + "", Theme.Font(cell / 3f, FontStyle.Bold), Brushes.White, new RectangleF(r.X, r.Y, r.Width, r.Height), sf);
      }
      g.DrawString("Pairs: " + pairs + " / 8      Moves: " + moves, Theme.Font(11, FontStyle.Bold), Brushes.White, ox, oy - 28 < 2 ? 4 : oy - 28);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, "All matched!", "Done in " + moves + " moves  \u2014  press Enter to play again");
  }
}

// --- Echo (repeat the growing sequence) ---
class EchoGame : MiniGame {
  readonly List<int> seq = new List<int>(); int inputIdx, phase, playIdx, playTimer, flash = -1, flashTimer;
  readonly Random rng = new Random();
  static readonly Color[] Pads = { Color.FromArgb(230,90,100), Color.FromArgb(120,200,130), Color.FromArgb(90,170,230), Color.FromArgb(235,200,80) };

  public EchoGame() { loop.Interval = 60; }
  public override string Title { get { return "Echo"; } }
  public override string How { get { return "Watch the pattern, then click the pads back in the same order. It grows each round."; } }

  protected override void Reset() { seq.Clear(); score = 0; seq.Add(rng.Next(4)); StartPlayback(); }
  void StartPlayback() { phase = 0; playIdx = 0; playTimer = 10; flash = -1; inputIdx = 0; }
  protected override void HandleKey(KeyEventArgs e) { }
  protected override void Step() {
    if (phase == 0) {
      playTimer--; if (playTimer <= 0) {
        if (flash >= 0) { flash = -1; playTimer = 5; if (playIdx >= seq.Count) phase = 1; }
        else if (playIdx < seq.Count) { flash = seq[playIdx]; playIdx++; playTimer = 10; }
        else phase = 1;
      }
    } else if (phase == 1 && flashTimer > 0) { flashTimer--; if (flashTimer == 0) flash = -1; }
  }
  protected override void HandleClick(MouseEventArgs e) {
    if (phase != 1) return;
    int pad = PadAt(e.X, e.Y); if (pad < 0) return; flash = pad; flashTimer = 6;
    if (pad == seq[inputIdx]) { inputIdx++; if (inputIdx >= seq.Count) { score = seq.Count * 10; seq.Add(rng.Next(4)); StartPlayback(); } }
    else GameOver();
    Invalidate();
  }
  int PadAt(int mx, int my) {
    int sz = Math.Min(Width, Height) - 80; if (sz < 200) sz = 200; int ox = (Width - sz) / 2, oy = (Height - sz) / 2 + 10;
    if (mx < ox || my < oy || mx > ox + sz || my > oy + sz) return -1;
    int c = mx < ox + sz / 2 ? 0 : 1, r = my < oy + sz / 2 ? 0 : 1; return r * 2 + c;
  }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      int sz = Math.Min(Width, Height) - 80; if (sz < 200) sz = 200; int ox = (Width - sz) / 2, oy = (Height - sz) / 2 + 10, h = sz / 2;
      for (int i = 0; i < 4; i++) { int c = i % 2, r = i / 2; var rect = new RectangleF(ox + c * h + 4, oy + r * h + 4, h - 8, h - 8);
        var col = Pads[i]; if (flash != i) col = Color.FromArgb(90, col.R, col.G, col.B);
        using (var cb = new SolidBrush(col)) using (var path = Theme.Round(rect, 12)) g.FillPath(cb, path);
      }
      g.DrawString(phase == 0 ? "Watch\u2026" : "Your turn", Theme.Font(12, FontStyle.Bold), Brushes.White, ox, oy - 30 < 2 ? 4 : oy - 30);
      using (var sf = new StringFormat { Alignment = StringAlignment.Far }) g.DrawString("Round " + seq.Count, Theme.Font(12, FontStyle.Bold), Brushes.White, new RectangleF(0, oy - 30 < 2 ? 4 : oy - 30, ox + sz, 22), sf);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, "Missed it!", "You reached round " + seq.Count + "  \u2014  press Enter to play again");
  }
}

// --- Flutter (one-button flyer through gaps) ---
class FlutterGame : MiniGame {
  float by, bv; readonly List<float[]> pipes = new List<float[]>(); float gap = 158, pipeW = 60, speed = 3.2f; int tick; bool won;
  readonly Random rng = new Random();

  public FlutterGame() { loop.Interval = 16; }
  public override string Title { get { return "Flutter"; } }
  public override string How { get { return "Click or press Space to flap. Fly through the gaps \u2014 don't hit a pipe or the ground."; } }

  protected override void Reset() { by = Height / 2f; bv = 0; pipes.Clear(); tick = 0; score = 0; won = false; }
  void Flap() { bv = -7.0f; }
  protected override void HandleKey(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Up || e.KeyCode == Keys.W) Flap(); }
  protected override void HandleClick(MouseEventArgs e) { Flap(); }
  protected override void Step() {
    tick++; bv += 0.45f; by += bv;
    if (by > Height - 14 || by < 0) { GameOver(); return; }
    if (tick % 92 == 0 || pipes.Count == 0) { float c = rng.Next(90, Math.Max(120, Height - 90 - (int)gap)) + gap / 2; pipes.Add(new float[] { Width, c, 0 }); }
    float bx = Width * 0.28f;
    for (int i = pipes.Count - 1; i >= 0; i--) {
      pipes[i][0] -= speed;
      if (bx + 12 > pipes[i][0] && bx - 12 < pipes[i][0] + pipeW && (by - 12 < pipes[i][1] - gap / 2 || by + 12 > pipes[i][1] + gap / 2)) { GameOver(); return; }
      if (pipes[i][2] == 0 && pipes[i][0] + pipeW < bx) { pipes[i][2] = 1; score += 1; }
      if (pipes[i][0] < -pipeW) pipes.RemoveAt(i);
    }
  }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
    if (started || over) {
      using (var pp = new SolidBrush(Color.FromArgb(110, 190, 120))) foreach (var p in pipes) { g.FillRectangle(pp, p[0], 0, pipeW, p[1] - gap / 2); g.FillRectangle(pp, p[0], p[1] + gap / 2, pipeW, Height - (p[1] + gap / 2) - 10); }
      using (var gr = new SolidBrush(Color.FromArgb(60, 64, 90))) g.FillRectangle(gr, 0, Height - 10, Width, 10);
      float bx = Width * 0.28f;
      using (var bb = new SolidBrush(Theme.Accent)) g.FillEllipse(bb, bx - 13, by - 13, 26, 26);
      using (var sf = new StringFormat { Alignment = StringAlignment.Center }) g.DrawString(score.ToString(), Theme.Font(22, FontStyle.Bold), Brushes.White, new RectangleF(0, 12, Width, 34), sf);
    }
    if (!started) Overlay(g, Title, "Press Enter or click to start");
    else if (over) Overlay(g, "Down you go", "Score " + score + "  \u2014  press Enter to play again");
  }
}

// The Built-in Games window: pick a game on the left, play it on the right.
class GamesWindow : Form {
  readonly ListBox list = new ListBox();
  readonly Panel host = new Panel();
  readonly Label how = new Label();
  MiniGame current;
  static readonly Func<MiniGame>[] Factories = {
    () => new SnakeGame(), () => new MazeGame(), () => new BreakoutGame(), () => new ShooterGame(),
    () => new AsteroidGame(), () => new PongGame(), () => new FlutterGame(), () => new TwosGame(),
    () => new MinefieldGame(), () => new TicTacToeGame(), () => new MemoryGame(), () => new EchoGame()
  };

  GamesWindow() {
    Text = "Built-in Games"; ClientSize = new Size(900, 600); StartPosition = FormStartPosition.CenterParent;
    MinimumSize = new Size(720, 520); BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10); ShowInTaskbar = false;
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
    Native.BlackTitleBar(this);

    var title = new Label { Text = "Built-in Games", Location = new Point(20, 16), AutoSize = true, Font = Theme.Font(16, FontStyle.Bold), UseMnemonic = false };
    var sub = new Label { Text = "A few quick, original arcade games \u2014 no download needed.", Location = new Point(22, 46), AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Font(8.5f) };
    Controls.Add(title); Controls.Add(sub);

    list.Location = new Point(20, 76); list.Size = new Size(210, 462); list.BorderStyle = BorderStyle.FixedSingle;
    list.BackColor = Theme.PanelHi; list.ForeColor = Color.White; list.Font = Theme.Font(11); list.IntegralHeight = false;
    list.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom;
    foreach (var f in Factories) { var g = f(); list.Items.Add("  " + g.Title); g.Dispose(); }
    list.SelectedIndexChanged += delegate { if (list.SelectedIndex >= 0) LoadGame(list.SelectedIndex); };
    Controls.Add(list);

    host.Location = new Point(246, 76); host.Size = new Size(634, 430); host.BorderStyle = BorderStyle.FixedSingle;
    host.BackColor = Theme.Bg; host.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
    Controls.Add(host);

    how.Location = new Point(248, 514); how.Size = new Size(520, 44); how.ForeColor = Theme.Dim; how.Font = Theme.Font(9);
    how.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
    Controls.Add(how);

    var close = Theme.FlatButton("Close", 100, 34); close.TextAlign = ContentAlignment.MiddleCenter; close.Padding = Padding.Empty; close.BackColor = Theme.PanelHi;
    close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right; close.Location = new Point(900 - 20 - 100, 554);
    close.Click += delegate { Close(); }; CancelButton = close; Controls.Add(close);

    Shown += delegate { if (list.Items.Count > 0) list.SelectedIndex = 0; };
  }

  void LoadGame(int i) {
    if (current != null) { host.Controls.Remove(current); current.Dispose(); current = null; }
    current = Factories[i]();
    current.Dock = DockStyle.Fill;
    host.Controls.Add(current);
    how.Text = current.How;
    current.ShowStart();
    BeginInvoke((Action)(() => { if (current != null) current.Focus(); }));
  }

  protected override void OnFormClosed(FormClosedEventArgs e) { if (current != null) current.Dispose(); base.OnFormClosed(e); }

  public static void Open(IWin32Window owner) { using (var w = new GamesWindow()) w.ShowDialog(owner); }
}
