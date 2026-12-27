// Netbeast - a chat page (Discord, Steam chat) that opens docked in the main window, over the games (a Steam chat: in the friends panel, where it was asked for). "Undock" moves it to a window of its
// own and "Dock in Netbeast" moves it back, without reloading it: same chat, same call. (No WebView2 types in here, so it's safe to load anywhere.)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// What the main window offers, and which page is over the games right now
static class Docking
{
    public static Func<bool> Can; // is there a place for it at the moment
    public static Action<WebPane> In; // puts it there
    public static Action MakeRoom; // brings the main window forward, full size
    internal static readonly List<WebDock> All = new List<WebDock>();
    public static WebPane Shown
    {
        get { return All.Where(d => d.Docked).Select(d => d.Pane).FirstOrDefault(); }
    }
    public static bool Any
    {
        get { return Shown != null; }
    }

    // Back to the games: out of sight but still connected
    public static void Hide()
    {
        foreach (var d in All.ToArray())
            d.Hide();
    }
}

// The page with its thin bar on top: "Undock" and "Hide" while it's in the main window, "Dock in Netbeast" in its own window
class WebPane : Panel
{
    readonly Panel head = new Panel
    {
        Dock = DockStyle.Top,
        Height = 38,
        BackColor = Theme.Panel,
    };
    readonly Label title = new Label
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(12, 0, 0, 0),
        ForeColor = Color.White,
        Font = Theme.Font(10.5f, FontStyle.Bold),
        UseMnemonic = false,
        AutoEllipsis = true,
    };
    readonly Label note = new Label
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Theme.Dim,
        Font = Theme.Font(11),
        UseMnemonic = false,
    };
    readonly Button move,
        hide;
    readonly HoverTips tips = new HoverTips();
    readonly string name;
    readonly FlowLayoutPanel right = new FlowLayoutPanel
    {
        Dock = DockStyle.Right,
        Width = 252,
        FlowDirection = FlowDirection.RightToLeft,
        WrapContents = false,
    };
    bool inMain;
    public readonly int Narrowest; // the width it needs to share the main window with the friends list

    public WebPane(string name, Control web, Color back, int narrowest, Action<bool> undock, Action hideIt, bool closes)
    { // closes: the ✕ ends it instead of hiding it
        this.name = name;
        Narrowest = narrowest;
        BackColor = back;
        Visible = false;
        title.Text = name;
        note.Text = "Opening " + name + "\u2026";
        move = Theme.FlatButton("", 150, 28);
        hide = Theme.FlatButton(closes ? "\u2715  Close" : "\u2715  Hide", 84, 28);
        foreach (var b in new[] { move, hide })
        {
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.Margin = new Padding(0, 5, 6, 0);
            b.TabStop = false;
        }
        right.Controls.Add(hide);
        right.Controls.Add(move);
        head.Controls.Add(title);
        head.Controls.Add(right);
        Controls.Add(web);
        Controls.Add(note);
        Controls.Add(head);
        move.Click += delegate
        {
            Sfx.Select();
            undock(InMain);
        };
        hide.Click += delegate
        {
            Sfx.Select();
            hideIt();
        };
        tips.SetToolTip(hide, closes ? "Close " + name : "Back to your games. " + name + " stays connected, and so do calls.");
        Disposed += delegate
        {
            tips.Dispose();
        };
        InMain = true;
    }

    public bool InMain
    {
        get { return inMain; }
        set
        {
            inMain = value;
            hide.Visible = value;
            move.Text = value ? "\u2197  Undock" : "\u2199  Dock in Netbeast";
            move.Width = value ? 104 : 160;
            right.Width = value ? 204 : 172;
            tips.SetToolTip(
                move,
                value ? "Move " + name + " to its own window" : "Put " + name + " back in the main window, over the games"
            );
        }
    }

    // In a place of its own inside another panel (a chat in the friends panel): it can't be undocked there, only closed
    bool within;
    public bool Within
    {
        get { return within; }
        set
        {
            within = value;
            if (!value)
            {
                move.Visible = true;
                return;
            }
            inMain = false;
            move.Visible = false;
            hide.Visible = true;
            right.Width = 96;
        }
    }
    public string Title
    {
        set { title.Text = value; }
    }
    public string Note
    {
        set
        {
            note.Text = value;
            note.Visible = value != null;
        }
    }
    public bool BarShown
    {
        set { head.Visible = value; }
    }
}

// One page and which of the two places it's in
class WebDock
{
    public readonly WebPane Pane;
    readonly string name;
    readonly Size size;
    readonly bool stay;
    readonly Func<bool> wanted;
    readonly Action<bool> setWanted;
    WebDockWindow window;
    bool screenFromDock; // a video is on full screen, and goes back to the main window afterwards
    string caption;
    public Action FocusPage; // gives the page the keyboard
    public Func<Control> Inside; // a place of its own to be in, in place of the main window's dock or a window (null, or it gives null: none)
    public event Action Gone;

    // stay: closing its own window only hides it, so a call carries on
    public WebDock(string name, Control web, Color back, int narrowest, Size size, bool stay, Func<bool> wanted, Action<bool> setWanted)
    {
        this.name = caption = name;
        this.size = size;
        this.stay = stay;
        this.wanted = wanted;
        this.setWanted = setWanted;
        Pane = new WebPane(name, web, back, narrowest, Move, stay ? (Action)Hide : () => Pane.BeginInvoke((Action)Quit), !stay);
        Pane.Disposed += delegate
        {
            Docking.All.Remove(this);
            screenFromDock = false;
            var w = window;
            window = null;
            if (w != null && !w.IsDisposed)
                w.CloseNow();
            var g = Gone;
            if (g != null)
                g();
        };
        Docking.All.Add(this);
    }

    public bool Alive
    {
        get { return !Pane.IsDisposed; }
    }
    public bool Docked
    {
        get { return Alive && Pane.InMain && Pane.Visible; }
    } // showing in the main window
    public string Caption
    {
        set
        {
            caption = value;
            if (window != null && !window.IsDisposed)
                window.Text = value;
        }
    }
    bool WantDock
    {
        get { return wanted() && Docking.Can != null && Docking.Can(); }
    }

    // Shows it: where it's open already, otherwise in the place the person picked last
    public void Show()
    {
        bool ownWindow = !Pane.InMain && window != null && !window.IsDisposed && window.Visible;
        Place(!ownWindow && WantDock);
    }

    public void Hide()
    {
        if (Docked)
            Pane.Visible = false;
    }

    // In its place in the main window without being shown, at the size it would have there: for a page that starts working
    // before anyone looks at it. False: there's no main window to be in
    public bool Background()
    {
        if (!Alive || Docking.In == null)
            return false;
        Pane.InMain = true;
        Pane.BarShown = true;
        Pane.Visible = false;
        Pane.Dock = DockStyle.None;
        Docking.In(Pane);
        if (Pane.Parent == null)
            return false;
        var room = Pane.Parent.ClientSize;
        Pane.Size = new Size(Math.Max(room.Width, size.Width), Math.Max(room.Height, size.Height));
        return true;
    }

    public void Move(bool undock)
    {
        if (!Alive || Pane.Within)
            return;
        setWanted(!undock);
        Settings.Save();
        screenFromDock = false;
        if (!undock && Docking.MakeRoom != null)
            Docking.MakeRoom();
        Place(!undock);
    }

    public Action Closing; // what else to close with it

    public void Quit()
    {
        if (!Alive)
            return;
        var c = Closing;
        Closing = null;
        if (c != null)
            Program.Try(c);
        Pane.Visible = false;
        Pane.Dispose();
    }

    public void PageClosed()
    {
        if (Pane.Within)
            Quit();
        else if (Pane.InMain)
            Hide();
        else if (window != null && !window.IsDisposed)
            window.Close();
    }

    internal void Place(bool dock)
    {
        var host = Inside != null ? Inside() : null;
        bool was = Pane.Within;
        if (host != null && !host.IsDisposed)
        {
            Pane.Within = true;
            Pane.BarShown = true;
            if (Pane.Parent != host)
            {
                Pane.Visible = false;
                host.Controls.Add(Pane);
                Pane.Dock = DockStyle.Fill;
            }
            var own = window;
            window = null;
            if (own != null && !own.IsDisposed)
                own.CloseNow(); // empty now
            Pane.Visible = true;
            Pane.BringToFront();
            if (FocusPage != null)
                Program.Try(FocusPage);
            return;
        }
        if (was)
        { // its place isn't showing any more: the usual places, then
            Pane.Visible = false;
            Pane.Within = false;
            if (Pane.Parent != null)
                Pane.Parent.Controls.Remove(Pane);
        }
        if (dock && Docking.In != null)
        {
            foreach (var d in Docking.All.ToArray())
                if (d != this)
                    d.Hide(); // one at a time over the games
            Pane.InMain = true;
            Pane.BarShown = true;
            if (Pane.Parent is WebDockWindow || Pane.Parent == null)
            {
                Pane.Visible = false;
                Pane.Dock = DockStyle.None;
                Docking.In(Pane);
            }
            var w = window;
            window = null;
            if (w != null && !w.IsDisposed)
                w.CloseNow(); // empty now
            Pane.Visible = true;
            Pane.BringToFront();
        }
        else
        {
            if (window == null || window.IsDisposed)
                window = new WebDockWindow(name, size, Pane.BackColor, stay, Quit) { Text = caption };
            if (Pane.Parent != window)
            {
                Pane.Visible = false;
                window.Controls.Add(Pane);
                Pane.Dock = DockStyle.Fill;
            }
            Pane.InMain = false;
            Pane.Visible = true;
            if (!window.Visible)
                window.Show();
            if (window.WindowState == FormWindowState.Minimized)
                window.WindowState = FormWindowState.Normal;
            window.Activate();
        }
        if (FocusPage != null)
            Program.Try(FocusPage);
    }

    // a stream or video put on full screen: the whole screen, not just the page's part of the main window
    public void FullScreen(bool on)
    {
        if (Pane.Within)
            return;
        if (on)
        {
            if (Pane.InMain)
            {
                if (!Pane.Visible)
                    return;
                var screen = Screen.FromControl(Pane);
                Place(false);
                screenFromDock = true;
                window.On(screen);
            }
            Pane.BarShown = false;
            window.FullScreen(true);
        }
        else
        {
            bool shown = window != null && !window.IsDisposed && window.Visible;
            Pane.BarShown = true;
            if (window != null && !window.IsDisposed)
                window.FullScreen(false);
            if (screenFromDock)
            {
                screenFromDock = false;
                if (shown)
                    Place(WantDock);
            }
        }
    }

    // from inside one of the page's own events: once that's over
    public void Later(Action a)
    {
        Program.Try(
            () =>
                Pane.BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (Alive)
                                Program.Try(a);
                        }
                    )
                )
        );
    }
}

// The page's own window, once undocked
class WebDockWindow : Form, IWebWindow
{
    static readonly Dictionary<string, Rectangle> last = new Dictionary<string, Rectangle>(); // where each was, for the next time it's undocked
    readonly string name;
    bool now,
        full;
    FormWindowState before;

    public WebDockWindow(string name, Size size, Color back, bool stay, Action quit)
    {
        this.name = name;
        MinimumSize = new Size(520, 420);
        ClientSize = size;
        StartPosition = FormStartPosition.CenterScreen;
        Rectangle was;
        if (last.TryGetValue(name, out was) && was.Width > 0 && SystemInformation.VirtualScreen.IntersectsWith(was))
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = was;
        }
        BackColor = back;
        ForeColor = Color.White;
        Font = Theme.Font(9.5f);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        FormClosing += (o, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing || now)
                return;
            e.Cancel = true;
            if (full)
                FullScreen(false);
            Remember();
            Hide(); // out of sight but still connected...
            if (!stay)
                BeginInvoke(quit); // ...or gone for good
        };
    }

    void Remember()
    {
        if (!full)
            last[name] = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
    }

    public void CloseNow()
    {
        if (Disposing)
            return;
        if (Visible)
            Remember();
        now = true;
        Close();
        Dispose();
    }

    public void On(Screen s)
    {
        if (Screen.FromControl(this).DeviceName == s.DeviceName)
            return;
        WindowState = FormWindowState.Normal;
        var a = s.WorkingArea;
        Location = new Point(a.Left + Math.Max(0, (a.Width - Width) / 2), a.Top + Math.Max(0, (a.Height - Height) / 2));
    }

    public void FullScreen(bool on)
    {
        if (on == full)
            return;
        if (on)
        {
            Remember();
            before = WindowState;
            full = true;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            full = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            WindowState = before;
        }
    }
}
