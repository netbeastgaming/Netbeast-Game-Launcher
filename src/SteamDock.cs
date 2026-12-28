// Netbeast - the Steam app's own chat window, shown inside Netbeast. The Steam app is signed in already, so there's nothing to sign in to: Netbeast doesn't read, copy or need that sign-in.
// The window stays Steam's. It's only kept exactly over its place in Netbeast (docked, or in the undocked window), and put away when that place isn't showing.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class SteamDock
{
    static WebDock dock;
    static SteamPlace place;
    static string held; // the title of the chat window in its place
    static int asked;

    // Chat this way: when the Steam app is on this PC, unless you'd rather have the web page
    public static bool Use
    {
        get { return !Program.Linux && Settings.SteamChatApp && !string.IsNullOrEmpty(StoreIcons.LauncherExe("Steam")); }
    }
    public static bool Running
    {
        get { return dock != null && dock.Alive; }
    }

    // Does the chat need Steam? Not once it has been out of sight for 5 minutes
    static int hiddenAt;
    static bool hidden;
    public static bool InUse
    {
        get { return Running && (!hidden || Environment.TickCount - hiddenAt < 300000); }
    }

    public static void Quit()
    {
        if (Running)
            Program.Try(dock.Quit);
    }

    public static void LetGo()
    {
        if (Running)
        {
            dock.Closing = null;
            place.Release();
            Program.Try(dock.Quit);
        }
    } // stays open as Steam's own window

    internal static void Log(string s)
    {
        Program.Log("steam-chat.log", DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + s);
    } // (never who you talk to)

    // Window thread
    public static void Open(string id, string name)
    {
        if (!Running)
        {
            var back = Color.FromArgb(27, 28, 32);
            var p = place = new SteamPlace
            {
                Dock = DockStyle.Fill,
                BackColor = back,
                Visible = false,
            };
            var d = dock = new WebDock(
                "Steam chat",
                p,
                back,
                560,
                new Size(900, 640),
                false,
                () => Settings.SteamChatDocked,
                on => Settings.SteamChatDocked = on
            );
            d.Inside = FriendsPanel.ChatPlace; // in the friends panel, where the chat was asked for; over the games only when that isn't showing
            hidden = false;
            d.Pane.VisibleChanged += delegate
            {
                bool h = !d.Pane.Visible;
                if (h && !hidden)
                    hiddenAt = Environment.TickCount;
                hidden = h;
            };
            d.Closing = p.Close;
            d.FocusPage = p.Raise;
            d.Gone += delegate
            {
                p.Release();
                if (dock == d)
                {
                    dock = null;
                    place = null;
                }
            };
            p.Lost += age =>
            {
                Log("its window went away after " + age / 1000 + " s");
                // Steam now and then puts a chat in a new window of its own (or hides it for a moment), which then sat loose, outside
                // its place. So it's looked for a few seconds before the chat is taken as closed: the window with the same title, or,
                // shortly after it was opened, any chat window
                int tries = 0,
                    then = asked;
                var again = new System.Windows.Forms.Timer { Interval = 300 };
                again.Tick += delegate
                {
                    if (!d.Alive || p.Window != IntPtr.Zero || asked != then)
                    { // closed meanwhile, or another chat was asked for
                        again.Stop();
                        again.Dispose();
                        return;
                    }
                    var all = Chats(true);
                    var other = all.Where(w => held != null && w.Value == held).Select(w => w.Key).FirstOrDefault();
                    if (other == IntPtr.Zero && age < 15000)
                        other = all.Select(w => w.Key).FirstOrDefault();
                    if (other != IntPtr.Zero)
                    {
                        again.Stop();
                        again.Dispose();
                        Log("Steam has it in another window: back in its place");
                        held = all.Where(w => w.Key == other).Select(w => w.Value).FirstOrDefault();
                        p.Visible = true;
                        p.Take(other);
                    }
                    else if (++tries >= 12)
                    {
                        again.Stop();
                        again.Dispose();
                        Log("no chat window left: closed");
                        Program.Try(d.Quit);
                    }
                };
                again.Start();
            };
        }
        var dk = dock;
        var pl = place;
        int mine = ++asked;
        dk.Caption = "Steam chat" + (string.IsNullOrEmpty(name) ? "" : " \u2014 " + name);
        dk.Pane.Title = "Steam chat";
        if (pl.Window == IntPtr.Zero)
            dk.Pane.Note = LauncherCloser.IsOpen("Steam") ? "Opening Steam chat\u2026" : "Starting Steam out of sight\u2026";
        dk.Show();
        new Thread(() =>
        {
            var found = IntPtr.Zero;
            string why = "";
            try
            {
                if (!UpdateNow.SteamReady())
                    why = "Steam isn\u2019t signed in. Open the Steam app and sign in once, then try again.";
                else
                {
                    var before = new HashSet<IntPtr>(Chats().Select(w => w.Key));
                    var beforeAny = new HashSet<IntPtr>(Chats(true).Select(w => w.Key));
                    var had = pl.Window;
                    Program.Open("steam://friends/message/" + id);
                    for (int i = 0; i < 160 && found == IntPtr.Zero && mine == asked; i++)
                    {
                        Thread.Sleep(125);
                        var now = Chats();
                        var front = GetForegroundWindow();
                        if (i >= 2 && (now.Any(w => w.Key == front) || (i >= 6 && Chats(true).Any(w => w.Key == front))))
                            found = front; // the chat that just came to the front (also a narrow one, the shape it has in the friends panel)
                        else if (now.Any(w => !before.Contains(w.Key)))
                        {
                            Thread.Sleep(250);
                            found = Chats().Where(w => !before.Contains(w.Key)).Select(w => w.Key).FirstOrDefault();
                        }
                        else if (i >= 16)
                            found = now.Where(w =>
                                    !string.IsNullOrEmpty(name) && w.Value.StartsWith(name, StringComparison.OrdinalIgnoreCase)
                                )
                                .Select(w => w.Key)
                                .FirstOrDefault();
                        if (found == IntPtr.Zero && i >= 24 && had != IntPtr.Zero && now.Any(w => w.Key == had))
                            found = had; // the same window, on another tab
                        if (found == IntPtr.Zero && i >= 24)
                            found = Chats(true).Where(w => !beforeAny.Contains(w.Key)).Select(w => w.Key).FirstOrDefault(); // a new one that Steam opened tall and narrow
                    }
                    if (found == IntPtr.Zero)
                        why = "Steam didn\u2019t open its chat window. Try again in a moment.";
                }
            }
            catch (Exception x)
            {
                why = "Steam chat couldn\u2019t open: " + x.Message;
            }
            string title = null; // (kept to find the same chat again; never written down)
            if (found != IntPtr.Zero)
                Program.Try(() => title = Chats(true).Where(w => w.Key == found).Select(w => w.Value).FirstOrDefault());
            Log(
                found != IntPtr.Zero ? "opened"
                : mine != asked ? "another chat was asked for"
                : "didn't open: " + why
            );
            if (mine == asked)
                dk.Later(() =>
                {
                    if (found == IntPtr.Zero)
                    {
                        if (pl.Window == IntPtr.Zero)
                            dk.Pane.Note = why;
                        return;
                    }
                    dk.Pane.Note = null;
                    pl.Visible = true;
                    held = title;
                    pl.Take(found);
                });
        })
        {
            IsBackground = true,
        }.Start();
    }

    // Steam's windows that can be a chat: not Steam itself, and not the friends list (tall and narrow)
    // narrowToo: also a tall and narrow one (a chat that was in the friends panel is that shape, and Steam may open the next one so)
    static List<KeyValuePair<IntPtr, string>> Chats(bool narrowToo = false)
    {
        var mine = place != null ? place.Window : IntPtr.Zero;
        return LauncherCloser
            .SteamWindows()
            .Where(w =>
            {
                if (
                    w.Value == ""
                    || w.Value == "Steam"
                    || w.Value.StartsWith("Friends List")
                    || w.Value == "Special Offers"
                    || w.Value.StartsWith("Validating")
                    || w.Value.StartsWith("Install")
                )
                    return false;
                SteamPlace.RECT r;
                if (narrowToo || w.Key == mine || SteamPlace.IsIconic(w.Key) || !SteamPlace.GetWindowRect(w.Key, out r))
                    return true;
                int x = r.R - r.L,
                    y = r.B - r.T;
                return x > 200 && y > 200 && !(x < 420 && y > x * 1.3);
            })
            .ToList();
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
}

// The place in Netbeast that Steam's window is kept over
class SteamPlace : Control
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int L,
            T,
            R,
            B;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr h, out RECT r);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsWindow(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool ShowWindowAsync(IntPtr h, int cmd);

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr h, uint cmd);

    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr h, int msg, IntPtr a, IntPtr b);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int k);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);

    const uint Quiet = 0x10 | 0x4000,
        Same = 0x1 | 0x2; // doesn't take the keyboard, doesn't wait for Steam. Same: size and place stay
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 60 };
    IntPtr window,
        lastFront;
    bool away;
    int settle,
        missing,
        least, // the narrowest Steam lets its window be, once that's been seen
        wide,
        wideTimes;
    Size room;
    Rectangle want,
        got,
        first;
    Form form;
    public event Action<int> Lost;
    int since;
    public IntPtr Window
    {
        get { return window; }
    }

    public SteamPlace()
    {
        tick.Tick += delegate
        {
            Follow();
            int pace = away ? 500 : 60;
            if (tick.Interval != pace)
                tick.Interval = pace;
        };
    }

    public void Take(IntPtr h)
    {
        if (window != h)
        {
            Release();
            window = h;
            since = Environment.TickCount;
            var r = Now();
            first = r;
        }
        away = false;
        want = got = Rectangle.Empty;
        settle = missing = 0;
        room = Size.Empty;
        lastFront = IntPtr.Zero;
        if (IsZoomed(h) || IsIconic(h))
            ShowWindowAsync(h, 9);
        tick.Start();
        Follow();
    }

    Rectangle Now()
    {
        RECT r;
        return GetWindowRect(window, out r) ? Rectangle.FromLTRB(r.L, r.T, r.R, r.B) : Rectangle.Empty;
    }

    // Steam gets its window back the way it was
    public void Release()
    {
        tick.Stop();
        if (window != IntPtr.Zero && IsWindow(window) && first.Width > 200 && !IsIconic(window))
            SetWindowPos(window, IntPtr.Zero, first.X, first.Y, first.Width, first.Height, Quiet | 0x4);
        window = IntPtr.Zero;
        Watch(null);
    }

    public void Close()
    {
        var h = window;
        Release();
        if (h != IntPtr.Zero)
            PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
    }

    public void Raise()
    {
        if (window != IntPtr.Zero && !away)
            SetForegroundWindow(window);
    }

    void Watch(Form f)
    {
        if (form == f)
            return;
        if (form != null)
        {
            form.LocationChanged -= Moved;
            form.Activated -= Moved;
        }
        form = f;
        if (f != null)
        {
            f.LocationChanged += Moved;
            f.Activated += Moved;
        }
    }

    void Moved(object o, EventArgs e)
    {
        Follow();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Follow();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        Follow();
    }

    protected override void Dispose(bool all)
    {
        if (all)
        {
            Release();
            tick.Dispose();
        }
        base.Dispose(all);
    }

    void Follow()
    {
        if (window != IntPtr.Zero && !IsDisposed)
            Program.Try(Keep);
    }

    void Keep()
    {
        if (!IsWindow(window) || (!IsWindowVisible(window) && !away))
        {
            if (++missing < 8)
                return;
            window = IntPtr.Zero;
            tick.Stop();
            var l = Lost;
            if (l != null)
                l(Environment.TickCount - since);
            return;
        }
        missing = 0; // closed in Steam (or Steam was)
        var f = FindForm();
        Watch(f);
        bool showing =
            Visible && IsHandleCreated && f != null && f.Visible && f.WindowState != FormWindowState.Minimized && Width > 50 && Height > 50;
        if (!showing)
        {
            if (!away)
            {
                away = true;
                ShowWindowAsync(window, 7);
            }
            return;
        } // out of sight, still connected
        if (away || IsIconic(window))
        {
            if (away || settle == 0)
                ShowWindowAsync(window, 4);
            away = false;
            settle = 6;
            want = Rectangle.Empty;
            return;
        }
        var target = RectangleToScreen(ClientRectangle);
        if (target.Size != room)
        { // its place has another size: what Steam allows is found out again
            room = target.Size;
            least = wide = wideTimes = 0;
        }
        if (least > target.Width)
            target = new Rectangle(target.Right - least, target.Y, least, target.Height); // Steam won't make it narrower: its right edge stays in place
        var now = Now();
        bool dragging = (GetAsyncKeyState(1) & 0x8000) != 0;
        if (target != want)
        {
            want = target;
            settle = 6;
            Put(target);
        }
        else if (settle > 0)
        {
            if (--settle == 3 && now != target)
                Put(target);
            if (settle == 0)
            {
                got = now;
                if (now.Width > target.Width && now.Width < 2000)
                { // wider than its place. Slow, or as narrow as Steam lets it be? Asked twice more before that's taken as its narrowest
                    wideTimes = now.Width == wide ? wideTimes + 1 : 1;
                    wide = now.Width;
                    if (wideTimes >= 3)
                    {
                        least = wide;
                        SteamDock.Log("Steam keeps its window " + wide + " wide; its place is " + target.Width);
                        var panel = FriendsPanel.Now;
                        if (panel != null && !panel.IsDisposed && panel.Contains(this) && wide > FriendsPanel.ChatNeeds)
                        { // in the friends panel: the panel makes room, so the chat doesn't reach out over the games
                            FriendsPanel.ChatNeeds = wide;
                            panel.FitChat();
                        }
                    }
                    else
                    {
                        settle = 6;
                        Put(target);
                    }
                }
            }
        } // (it may have a smallest size of its own: that's accepted)
        else if (now != got && !dragging)
        {
            settle = 6;
            Put(target);
        } // moved by hand: back in its place
        var front = GetForegroundWindow();
        if (front == f.Handle && !Above(f.Handle))
            SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, Quiet | Same); // you clicked Netbeast: the chat stays on top of it
        else if (front == window && lastFront != window)
            SetWindowPos(f.Handle, window, 0, 0, 0, 0, Quiet | Same); // you clicked the chat: Netbeast comes along behind it
        else if (front != window && front != f.Handle && Loose(f.Handle))
        { // another app is in front: the chat belongs right on top of Netbeast, not on top of that app
            var over = GetWindow(f.Handle, 3);
            SetWindowPos(window, over == window ? IntPtr.Zero : over, 0, 0, 0, 0, Quiet | Same);
            if (told++ < 5)
                SteamDock.Log("its window was over another app: back on top of Netbeast only");
        }
        lastFront = front;
    }

    int told;

    [DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    // Is the chat somewhere else than straight on top of Netbeast: under it, or with another app's window in between?
    bool Loose(IntPtr mine)
    {
        int me,
            pid;
        GetWindowThreadProcessId(mine, out me);
        var h = window;
        for (int i = 0; i < 400 && (h = GetWindow(h, 2)) != IntPtr.Zero; i++)
        { // downwards from the chat
            if (h == mine)
                return false; // nothing of another app's in between
            if (!IsWindowVisible(h) || IsIconic(h))
                continue;
            GetWindowThreadProcessId(h, out pid);
            if (pid == me)
                continue; // one of Netbeast's own (a tip, a menu, a window of its own)
            RECT r;
            if (!GetWindowRect(h, out r) || r.R - r.L < 2 || r.B - r.T < 2)
                continue;
            return true;
        }
        return true; // Netbeast isn't below it at all
    }

    void Put(Rectangle r)
    {
        SetWindowPos(window, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, Quiet | 0x4);
    }

    bool Above(IntPtr mine)
    {
        var h = mine;
        for (int i = 0; i < 300 && (h = GetWindow(h, 3)) != IntPtr.Zero; i++)
            if (h == window)
                return true;
        return false;
    }
}
