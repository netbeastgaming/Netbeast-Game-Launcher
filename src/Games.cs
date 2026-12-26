// Netbeast - Built-in games: a few small, original arcade games playable right inside the launcher.
// Everything here is original code with original names; no third-party or trademarked games are bundled.
using System;
using System.Drawing;
using System.Windows.Forms;

// Shared base for the little games: a focusable, double-buffered panel with a game loop, score, and start/game-over overlay.
abstract class MiniGame : Panel
{
    protected readonly Timer loop = new Timer();
    protected int score;
    protected bool over;
    protected bool started;

    protected MiniGame()
    {
        DoubleBuffered = true;
        BackColor = Theme.Bg;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        loop.Tick += delegate
        {
            if (started && !over)
            {
                Step();
                Invalidate();
            }
        };
    }

    public abstract string Title { get; }
    public abstract string How { get; }
    protected abstract void Step();
    protected abstract void Reset();
    protected abstract void HandleKey(KeyEventArgs e);

    protected virtual void HandleClick(MouseEventArgs e) { }

    public void ShowStart()
    {
        started = false;
        over = false;
        Invalidate();
    }

    public void Begin()
    {
        if (Width < 20 || Height < 20)
            return;
        Reset();
        started = true;
        over = false;
        loop.Start();
        Focus();
        Invalidate();
    }

    protected void GameOver()
    {
        over = true;
        loop.Stop();
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
            case Keys.W:
            case Keys.A:
            case Keys.S:
            case Keys.D:
            case Keys.Space:
            case Keys.Enter:
                return true;
        }
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!started || over)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
                Begin();
            return;
        }
        HandleKey(e);
        base.OnKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (!started || over)
        {
            Begin();
            base.OnMouseDown(e);
            return;
        }
        HandleClick(e);
        base.OnMouseDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            loop.Dispose();
        base.Dispose(disposing);
    }

    protected void Overlay(Graphics g, string big, string small)
    {
        using (var dim = new SolidBrush(Color.FromArgb(185, 0, 0, 0)))
            g.FillRectangle(dim, 0, 0, Width, Height);
        var f1 = Theme.Font(20, FontStyle.Bold);
        var f2 = Theme.Font(10);
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.DrawString(big, f1, Brushes.White, new RectangleF(0, Height / 2f - 36, Width, 40), sf);
            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(small, f2, b, new RectangleF(0, Height / 2f + 6, Width, 30), sf);
        }
    }
}

// The Built-in Games window: pick a game on the left, play it on the right.
class GamesWindow : Form
{
    readonly ListBox list = new ListBox();
    readonly Panel host = new Panel();
    readonly Label how = new Label();
    MiniGame current;
    static readonly Func<MiniGame>[] Factories =
    {
        () => new SnakeGame(),
        () => new MazeGame(),
        () => new BreakoutGame(),
        () => new ShooterGame(),
        () => new AsteroidGame(),
        () => new PongGame(),
        () => new FlutterGame(),
        () => new TwosGame(),
        () => new MinefieldGame(),
        () => new TicTacToeGame(),
        () => new MemoryGame(),
        () => new EchoGame(),
    };

    GamesWindow()
    {
        Text = "Built-in Games";
        ClientSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(720, 520);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        ShowInTaskbar = false;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);

        var title = new Label
        {
            Text = "Built-in Games",
            Location = new Point(20, 16),
            AutoSize = true,
            Font = Theme.Font(16, FontStyle.Bold),
            UseMnemonic = false,
        };
        var sub = new Label
        {
            Text = "A few quick, original arcade games \u2014 no download needed.",
            Location = new Point(22, 46),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(8.5f),
        };
        Controls.Add(title);
        Controls.Add(sub);

        list.Location = new Point(20, 76);
        list.Size = new Size(210, 462);
        list.BorderStyle = BorderStyle.FixedSingle;
        list.BackColor = Theme.PanelHi;
        list.ForeColor = Color.White;
        list.Font = Theme.Font(11);
        list.IntegralHeight = false;
        list.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom;
        foreach (var f in Factories)
        {
            var g = f();
            list.Items.Add("  " + g.Title);
            g.Dispose();
        }
        list.SelectedIndexChanged += delegate
        {
            if (list.SelectedIndex >= 0)
                LoadGame(list.SelectedIndex);
        };
        Controls.Add(list);

        host.Location = new Point(246, 76);
        host.Size = new Size(634, 430);
        host.BorderStyle = BorderStyle.FixedSingle;
        host.BackColor = Theme.Bg;
        host.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
        Controls.Add(host);

        how.Location = new Point(248, 514);
        how.Size = new Size(520, 44);
        how.ForeColor = Theme.Dim;
        how.Font = Theme.Font(9);
        how.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        Controls.Add(how);

        var close = Theme.FlatButton("Close", 100, 34);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        close.Location = new Point(900 - 20 - 100, 554);
        close.Click += delegate
        {
            Close();
        };
        CancelButton = close;
        Controls.Add(close);

        Shown += delegate
        {
            if (list.Items.Count > 0)
                list.SelectedIndex = 0;
        };
    }

    void LoadGame(int i)
    {
        if (current != null)
        {
            host.Controls.Remove(current);
            current.Dispose();
            current = null;
        }
        current = Factories[i]();
        current.Dock = DockStyle.Fill;
        host.Controls.Add(current);
        how.Text = current.How;
        current.ShowStart();
        BeginInvoke(
            (Action)(
                () =>
                {
                    if (current != null)
                        current.Focus();
                }
            )
        );
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (current != null)
            current.Dispose();
        base.OnFormClosed(e);
    }

    public static void Open(IWin32Window owner)
    {
        using (var w = new GamesWindow())
            w.ShowDialog(owner);
    }
}
