// Netbeast - slim, rounded scroll bars in the theme's colours, in every window.
// Windows' own scroll bar stays underneath and keeps working (keyboard, mouse wheel, controller); Netbeast lays its own over it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class SlimScroll
{
    static readonly List<Bar> bars = new List<Bar>();
    static System.Windows.Forms.Timer timer;

    // Watches a window: every scrolling list, page or text box in it, now or added later, gets a slim bar
    public static void Hook(Control root)
    {
        root.ControlAdded += (o, e) => Hook(e.Control);
        if (CanScroll(root))
            Watch(root);
        foreach (Control c in root.Controls)
            Hook(c);
    }

    static bool CanScroll(Control c)
    {
        if (c is Bar || c is Form)
            return false;
        var t = c as TextBoxBase;
        return t != null ? t.Multiline || t is TextBox : c is ScrollableControl || c is ListBox || c is ListView;
    }

    static void Watch(Control c)
    {
        foreach (var b in bars)
            if (b.Target == c)
                return;
        bars.Add(new Bar(c));
        c.Disposed += delegate
        {
            bars.RemoveAll(b =>
            {
                if (b.Target != c)
                    return false;
                b.Dispose();
                return true;
            });
        };
        if (timer != null)
            return;
        timer = new System.Windows.Forms.Timer { Interval = 60 };
        timer.Tick += delegate
        {
            bool seen = false;
            foreach (Form f in Application.OpenForms)
                if (f.Visible && f.WindowState != FormWindowState.Minimized)
                {
                    seen = true;
                    break;
                }
            int want = seen && PlayTracker.Current == null ? 60 : 500;
            if (timer.Interval != want)
                timer.Interval = want; // next to nothing while Netbeast is out of sight or a game runs
            if (seen)
                foreach (var b in bars.ToArray())
                    Program.Try(b.Follow);
        };
        timer.Start();
    }

    struct Info
    {
        public Rectangle Where;
        public int Total,
            View,
            Pos;
    } // Where: in the target's parent; Total 0 = nothing to scroll

    class Bar : Control
    {
        public readonly Control Target;
        Info at;
        bool hover,
            themed;
        int grab = -1;

        public Bar(Control target)
        {
            Target = target;
            Visible = false;
            TabStop = false;
            Cursor = Cursors.Default;
            SetStyle(
                ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                true
            );
            SetStyle(ControlStyles.Selectable, false);
            EventHandler now = delegate
            {
                Program.Try(Follow);
            };
            target.MouseWheel += delegate
            {
                Program.Try(Follow);
            };
            target.SizeChanged += now;
            target.VisibleChanged += now;
            target.LocationChanged += now;
            var s = target as ScrollableControl;
            if (s != null)
                s.Scroll += delegate
                {
                    Program.Try(Follow);
                };
            target.HandleCreated += delegate
            {
                themed = false;
            };
        }

        // Goes where the scroll bar is, and shows how far it's scrolled
        public void Follow()
        {
            var s = Target as ScrollableControl;
            if (Target.IsDisposed || !Target.IsHandleCreated || (s != null && !s.AutoScroll) || !Target.Visible)
            {
                Hide2();
                return;
            }
            if (!themed)
            {
                themed = true;
                if (!Program.OnMono)
                    Program.Try(() => Win.Dark(Target.Handle));
            } // whatever Netbeast can't cover is at least dark
            var home = Target.Parent;
            if (home == null || home is TableLayoutPanel || home is FlowLayoutPanel)
            {
                Hide2();
                return;
            } // these would move the bar around
            var n = Read(s);
            if (n.Total <= n.View || n.View <= 0 || n.Where.Width < 6 || n.Where.Height < 30)
            {
                Hide2();
                return;
            }
            if (Parent != home)
            {
                home.Controls.Add(this);
                BringToFront();
            }
            else if (home.Controls.GetChildIndex(this) > home.Controls.GetChildIndex(Target))
                BringToFront();
            if (Bounds != n.Where)
                Bounds = n.Where;
            bool moved = n.Total != at.Total || n.View != at.View || n.Pos != at.Pos || BackColor != Target.BackColor;
            at = n;
            if (BackColor != Target.BackColor)
                BackColor = Target.BackColor;
            if (!Visible)
            {
                Visible = true;
                BringToFront();
            }
            if (moved)
                Invalidate();
        }

        void Hide2()
        {
            if (grab < 0 && Visible)
                Visible = false;
        }

        Info Read(ScrollableControl s)
        {
            var n = new Info();
            if (s != null)
            {
                n.Total = s.DisplayRectangle.Height;
                n.View = s.ClientSize.Height;
                n.Pos = -s.AutoScrollPosition.Y;
                int w = SystemInformation.VerticalScrollBarWidth;
                if (!s.VerticalScroll.Visible)
                {
                    n.Total = 0;
                    return n;
                }
                n.Where = new Rectangle(s.Right - w, s.Top, w, s.Height);
                if (!Program.OnMono)
                    Win.Place(s, ref n.Where);
            }
            else if (!Program.OnMono)
                Win.Read(Target, ref n);
            return n;
        }

        void ScrollTo(int pos)
        {
            pos = Math.Max(0, Math.Min(at.Total - at.View, pos));
            var s = Target as ScrollableControl;
            if (s != null)
                s.AutoScrollPosition = new Point(-s.AutoScrollPosition.X, pos);
            else if (!Program.OnMono)
                Win.Scroll(Target, at.Pos, pos);
            Follow();
            Update();
        }

        Rectangle Thumb()
        {
            int room = Height - 4,
                size = Math.Max(28, (int)((long)room * at.View / Math.Max(1, at.Total)));
            size = Math.Min(size, room);
            int span = Math.Max(1, at.Total - at.View),
                y = 2 + (int)((long)(room - size) * Math.Max(0, Math.Min(span, at.Pos)) / span);
            int w = hover || grab >= 0 ? 9 : 6;
            return new Rectangle(Width - w - 3, y, w, size);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var t = Thumb();
            if (hover || grab >= 0)
                using (var p = Theme.Round(new RectangleF(t.X, 2, t.Width, Height - 4), t.Width / 2f))
                using (var b = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
                    g.FillPath(b, p);
            using (var p = Theme.Round(t, t.Width / 2f))
            using (
                var b = new SolidBrush(
                    grab >= 0 ? Theme.Hover(Theme.Accent)
                    : hover ? Theme.Accent
                    : Color.FromArgb(95, 101, 130)
                )
            )
                g.FillPath(b, p);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;
            var t = Thumb();
            if (e.Y >= t.Top && e.Y < t.Bottom)
            {
                grab = e.Y - t.Top;
                Capture = true;
                Invalidate();
            }
            else
                ScrollTo(at.Pos + (e.Y < t.Top ? -1 : 1) * Math.Max(1, at.View * 9 / 10));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (grab < 0)
                return;
            int free = Height - 4 - Thumb().Height;
            if (free <= 0)
                return;
            ScrollTo((int)Math.Round((e.Y - grab - 2) * (double)(at.Total - at.View) / free));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            grab = -1;
            Capture = false;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && grab >= 0)
            {
                grab = -1;
                Invalidate();
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x020A && !Program.OnMono && !Target.IsDisposed)
            {
                Win.Pass(Target.Handle, ref m);
                Program.Try(Follow);
                return;
            } // the mouse wheel over the bar scrolls the list
            base.WndProc(ref m);
        }
    }

    // Asking Windows about its own scroll bars
    static class Win
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Rect
        {
            public int L,
                T,
                R,
                B;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BarInfo
        {
            public int Size;
            public Rect Box;
            public int Line,
                Top,
                Bottom,
                Reserved;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
            public int[] State;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ScrollInfo
        {
            public int Size,
                Mask,
                Min,
                Max,
                Page,
                Pos,
                Track;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Pt
        {
            public int X,
                Y;
        }

        [DllImport("user32.dll")]
        static extern bool GetScrollBarInfo(IntPtr h, int which, ref BarInfo i);

        [DllImport("user32.dll")]
        static extern bool GetScrollInfo(IntPtr h, int which, ref ScrollInfo i);

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        [DllImport("user32.dll", EntryPoint = "SendMessage")]
        static extern IntPtr SendPoint(IntPtr h, int msg, IntPtr w, ref Pt p);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr h, string app, string ids);

        public static void Dark(IntPtr h)
        {
            SetWindowTheme(h, "DarkMode_Explorer", null);
        }

        public static void Pass(IntPtr h, ref Message m)
        {
            m.Result = SendMessage(h, m.Msg, m.WParam, m.LParam);
        }

        // Exactly where Windows drew the bar; false when there isn't one to see
        public static bool Place(Control c, ref Rectangle r)
        {
            var i = new BarInfo { State = new int[6] };
            i.Size = Marshal.SizeOf(typeof(BarInfo));
            if (!GetScrollBarInfo(c.Handle, -5, ref i) || (i.State[0] & 0x18000) != 0 || i.Box.R <= i.Box.L)
            {
                r = Rectangle.Empty;
                return false;
            } // off or invisible
            r = c.Parent.RectangleToClient(Rectangle.FromLTRB(i.Box.L, i.Box.T, i.Box.R, i.Box.B));
            return true;
        }

        public static void Read(Control c, ref Info n)
        {
            if (!Place(c, ref n.Where))
                return;
            var i = new ScrollInfo { Mask = 0x17 };
            i.Size = Marshal.SizeOf(typeof(ScrollInfo));
            if (!GetScrollInfo(c.Handle, 1, ref i))
                return;
            n.Total = i.Max - i.Min + 1;
            n.View = i.Page;
            n.Pos = i.Pos - i.Min;
        }

        public static void Scroll(Control c, int from, int to)
        {
            if (c is ListBox)
                ((ListBox)c).TopIndex = to;
            else if (c is RichTextBox)
            {
                var p = new Pt();
                SendPoint(c.Handle, 0x04DD, IntPtr.Zero, ref p);
                p.Y = to;
                SendPoint(c.Handle, 0x04DE, IntPtr.Zero, ref p);
            }
            else if (c is TextBox)
                SendMessage(c.Handle, 0x00B6, IntPtr.Zero, (IntPtr)(to - from));
            else
            {
                var v = c as ListView;
                if (v != null && v.Items.Count > 0)
                    SendMessage(c.Handle, 0x1014, IntPtr.Zero, (IntPtr)((to - from) * v.GetItemRect(0).Height));
            }
        }
    }
}
