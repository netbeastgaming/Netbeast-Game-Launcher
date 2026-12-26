// Netbeast - the text that shows when the mouse rests on something. Windows' own only shows in the window you're working in, starts over when its text changes and gives up after a click:
// with a chat or page docked in Netbeast it came and went. This one only looks at where the mouse is.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class HoverTips : IDisposable
{
    readonly Dictionary<Control, string> texts = new Dictionary<Control, string>();
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 80 };
    Control over;
    int since;
    bool pressed;
    TipWindow window;

    public HoverTips()
    {
        tick.Tick += delegate
        {
            Program.Try(Look);
        };
    }

    public void SetToolTip(Control c, string text)
    {
        if (c == null || c.IsDisposed)
            return;
        text = Lang.T(text);
        if (!texts.ContainsKey(c))
        {
            if (string.IsNullOrEmpty(text))
                return;
            c.MouseEnter += Enter;
            c.MouseMove += Enter;
            c.MouseDown += Press;
            c.Disposed += Gone;
        }
        texts[c] = text;
        if (c == over && Shown)
        {
            if (string.IsNullOrEmpty(text))
                window.Hide();
            else
                window.Say(text);
        } // the text changed while it's showing: it stays where it is
    }

    bool Shown
    {
        get { return window != null && !window.IsDisposed && window.Visible; }
    }

    void Enter(object o, EventArgs e)
    {
        var c = (Control)o;
        if (c == over)
            return;
        HideNow();
        over = c;
        since = Environment.TickCount;
        pressed = false;
        tick.Start();
    }

    void Press(object o, EventArgs e)
    {
        pressed = true;
        since = Environment.TickCount;
        if (Shown)
            window.Hide();
    } // out of the way for a moment

    void Gone(object o, EventArgs e)
    {
        var c = (Control)o;
        texts.Remove(c);
        if (over == c)
            HideNow();
    }

    void HideNow()
    {
        over = null;
        tick.Stop();
        if (Shown)
            window.Hide();
    }

    void Look()
    {
        if (over == null || !On(over))
        {
            HideNow();
            return;
        }
        string text;
        if (
            Shown
            || Environment.TickCount - since < (pressed ? 2500 : 450)
            || !texts.TryGetValue(over, out text)
            || string.IsNullOrEmpty(text)
            || Control.MouseButtons != MouseButtons.None
        )
            return;
        if (window == null || window.IsDisposed)
            window = new TipWindow();
        window.Say(text);
        window.At(Cursor.Position, over.RectangleToScreen(over.ClientRectangle));
        window.Visible = true;
    }

    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point p);

    // Is the mouse really on this control, with no other window over it there? Whichever window is the active one
    public static bool On(Control c)
    {
        if (c == null || c.IsDisposed || !c.IsHandleCreated || !c.Visible)
            return false;
        var p = Cursor.Position;
        if (!c.RectangleToScreen(c.ClientRectangle).Contains(p))
            return false;
        if (Program.Linux)
            return true;
        Control at;
        try
        {
            at = Control.FromChildHandle(WindowFromPoint(p));
        }
        catch (EntryPointNotFoundException)
        {
            return true;
        }
        return at != null && (at == c || c.Contains(at) || at is TipWindow);
    }

    public void Dispose()
    {
        HideNow();
        tick.Dispose();
        if (window != null)
            window.Dispose();
    }

    class TipWindow : Form
    {
        string text = "";
        const TextFormatFlags F = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left;

        public TipWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            BackColor = Theme.PanelHi;
            ForeColor = Color.White;
            Font = Theme.Font(9);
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
                c.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8;
                return c;
            }
        } // never takes the keyboard or clicks, always on top

        public void Say(string t)
        {
            if (t == text)
                return;
            text = t;
            var s = TextRenderer.MeasureText(t, Font, new Size(440, 2000), F);
            BackColor = Theme.PanelHi;
            Size = new Size(s.Width + 18, s.Height + 14);
            if (Visible)
            {
                Keep();
                Invalidate();
            }
        }

        // Under the mouse. Near the bottom of the screen: above what it's about
        Rectangle area; // the monitor the mouse is on: it never leaves that one

        public void At(Point p, Rectangle on)
        {
            At(p, on, Screen.FromPoint(p).Bounds);
        }

        internal void At(Point p, Rectangle on, Rectangle screen)
        {
            area = screen;
            int y = p.Y + 22;
            if (y + Height > area.Bottom - 4)
                y = Math.Min(p.Y, on.Top) - Height - 6;
            Location = new Point(p.X + 8, y);
            Keep();
        }

        void Keep()
        {
            var a = area;
            if (a.Width == 0)
                return;
            Location = new Point(
                Math.Max(a.Left + 4, Math.Min(Left, a.Right - Width - 4)),
                Math.Max(a.Top + 4, Math.Min(Top, a.Bottom - Height - 4))
            );
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var p = new Pen(Theme.Line))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(9, 7, Width - 14, Height - 10), ForeColor, F);
        }
    }
}
