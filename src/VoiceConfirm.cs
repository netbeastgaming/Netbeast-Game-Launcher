// Netbeast - a small countdown shown before a game heard by voice is opened: the game opens when it runs out, unless
// Cancel is clicked. It never takes the keyboard, so typing can't answer it by accident.
using System;
using System.Drawing;
using System.Windows.Forms;

class VoiceConfirm : Form
{
    const int Seconds = 7;
    static VoiceConfirm current;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 100 };
    readonly DateTime started = DateTime.UtcNow;

    // Must be called on the UI thread. A newer request replaces an unanswered one.
    public static void Ask(Game g, Action onYes, Action onNo)
    {
        if (g == null)
            return;
        if (current != null && !current.IsDisposed)
            Program.Try(current.Close);
        current = new VoiceConfirm(g, onYes, onNo);
        current.Show();
    }

    VoiceConfirm(Game g, Action onYes, Action onNo)
    {
        Text = "Opening by voice";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        BackColor = Theme.Panel;
        ForeColor = Color.White;
        Size = new Size(400, 138);
        var area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + 40);

        var head = new Label
        {
            Text = Head(Seconds),
            AutoSize = true,
            Location = new Point(16, 14),
            ForeColor = Theme.Dim,
            Font = Theme.Font(9.5f),
        };
        Controls.Add(head);
        Controls.Add(
            new Label
            {
                Text = g.Name,
                UseMnemonic = false,
                AutoEllipsis = true,
                Location = new Point(16, 38),
                Size = new Size(368, 28),
                ForeColor = Color.White,
                Font = Theme.Font(13, FontStyle.Bold),
            }
        );

        var yes = Theme.FlatButton("Open now", 178, 36);
        yes.Location = new Point(16, 80);
        yes.BackColor = Theme.Accent;
        var no = Theme.FlatButton("Cancel", 178, 36);
        no.Location = new Point(206, 80);
        no.BackColor = Theme.PanelHi;
        foreach (var b in new[] { yes, no })
        {
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.TabStop = false;
            Controls.Add(b);
        }

        yes.Click += delegate
        {
            Close();
            if (onYes != null)
                onYes();
        };
        no.Click += delegate
        {
            Close();
            if (onNo != null)
                onNo();
        };
        timer.Tick += delegate
        {
            var left = Seconds - (DateTime.UtcNow - started).TotalSeconds;
            if (left <= 0)
            {
                timer.Stop();
                Close();
                if (onYes != null)
                    onYes();
                return;
            }
            var t = Head((int)Math.Ceiling(left));
            if (head.Text != t)
                head.Text = t;
            Invalidate(new Rectangle(0, Height - 5, Width, 5));
        };
        timer.Start();
    }

    static string Head(int s)
    {
        return "\uD83C\uDFA4  Opening in " + s + (s == 1 ? " second" : " seconds");
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var c = base.CreateParams;
            c.ExStyle |= 0x08000000 | 0x80 | 0x8;
            return c;
        } // no-activate, tool window, topmost
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        timer.Dispose();
        if (current == this)
            current = null;
        base.OnFormClosed(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var left = Math.Max(0, 1 - (DateTime.UtcNow - started).TotalSeconds / Seconds);
        using (var b = new SolidBrush(Theme.Accent))
            e.Graphics.FillRectangle(b, 1, Height - 4, (int)((Width - 2) * left), 3);
        using (var p = new Pen(Theme.Accent))
            e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}
