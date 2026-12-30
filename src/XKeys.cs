// Netbeast - a key that works anywhere on a Linux desktop that runs X11: Netbeast asks the X server to hand it that key, whatever
// window is in front. A Wayland desktop doesn't let apps do this, so there the key isn't offered.
// It has its own connection to the X server and its own thread, apart from the windows' one.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class XKeys
{
    [DllImport("libX11.so.6")]
    static extern IntPtr XOpenDisplay(IntPtr name);

    [DllImport("libX11.so.6")]
    static extern int XCloseDisplay(IntPtr d);

    [DllImport("libX11.so.6")]
    static extern IntPtr XDefaultRootWindow(IntPtr d);

    [DllImport("libX11.so.6")]
    static extern byte XKeysymToKeycode(IntPtr d, UIntPtr keysym);

    [DllImport("libX11.so.6")]
    static extern int XGrabKey(IntPtr d, int keycode, uint modifiers, IntPtr window, int ownerEvents, int pointerMode, int keyboardMode);

    [DllImport("libX11.so.6")]
    static extern int XUngrabKey(IntPtr d, int keycode, uint modifiers, IntPtr window);

    [DllImport("libX11.so.6")]
    static extern int XSync(IntPtr d, int discard);

    [DllImport("libX11.so.6")]
    static extern int XPending(IntPtr d);

    [DllImport("libX11.so.6")]
    static extern int XNextEvent(IntPtr d, IntPtr ev);

    delegate int ErrorHandler(IntPtr d, IntPtr error);

    [DllImport("libX11.so.6")]
    static extern IntPtr XSetErrorHandler(ErrorHandler h);

    [DllImport("libX11.so.6")]
    static extern IntPtr XSetErrorHandler(IntPtr h);

    const uint ShiftMask = 1,
        LockMask = 2,
        ControlMask = 4,
        Mod1Mask = 8,
        Mod2Mask = 16; // Mod1: Alt. Lock and Mod2: Caps Lock and Num Lock, which must not stop the key from working
    const int KeyPress = 2;

    static volatile bool stop;
    static Thread thread;
    static volatile bool refused;
    static readonly ErrorHandler onError = (d, e) =>
    {
        refused = true;
        return 0;
    };

    public static bool Possible
    {
        get
        {
            return Program.Linux
                && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
                && !string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase);
        }
    }

    // What X calls the key (0: a key Netbeast has no X name for)
    internal static uint Keysym(Keys k)
    {
        if (k >= Keys.A && k <= Keys.Z)
            return (uint)('a' + (k - Keys.A));
        if (k >= Keys.D0 && k <= Keys.D9)
            return (uint)('0' + (k - Keys.D0));
        if (k >= Keys.F1 && k <= Keys.F24)
            return (uint)(0xFFBE + (k - Keys.F1));
        if (k >= Keys.NumPad0 && k <= Keys.NumPad9)
            return (uint)(0xFFB0 + (k - Keys.NumPad0));
        switch (k)
        {
            case Keys.Space:
                return 0x20;
            case Keys.Home:
                return 0xFF50;
            case Keys.Left:
                return 0xFF51;
            case Keys.Up:
                return 0xFF52;
            case Keys.Right:
                return 0xFF53;
            case Keys.Down:
                return 0xFF54;
            case Keys.PageUp:
                return 0xFF55;
            case Keys.PageDown:
                return 0xFF56;
            case Keys.End:
                return 0xFF57;
            case Keys.Insert:
                return 0xFF63;
            case Keys.Pause:
                return 0xFF13;
            case Keys.Scroll:
                return 0xFF14;
        }
        return 0;
    }

    // Ctrl, Alt and Shift as HotKeys.Parse gives them (2, 1, 4), as X wants them
    internal static uint Modifiers(uint mod)
    {
        return ((mod & 2) != 0 ? ControlMask : 0) | ((mod & 1) != 0 ? Mod1Mask : 0) | ((mod & 4) != 0 ? ShiftMask : 0);
    }

    // Takes the key (the one before is given back). False: this desktop doesn't allow it, or another program has the key
    public static bool Take(uint mod, uint vk, Action pressed)
    {
        Release();
        uint sym = Keysym((Keys)vk);
        if (!Possible || sym == 0)
            return false;
        bool ok = false;
        var known = new ManualResetEvent(false);
        stop = false;
        thread = new Thread(() =>
        {
            IntPtr d = IntPtr.Zero,
                ev = IntPtr.Zero;
            int code = 0;
            uint mods = Modifiers(mod);
            var with = new uint[] { 0, LockMask, Mod2Mask, LockMask | Mod2Mask };
            try
            {
                d = XOpenDisplay(IntPtr.Zero);
                if (d != IntPtr.Zero)
                {
                    code = XKeysymToKeycode(d, (UIntPtr)sym);
                    var root = XDefaultRootWindow(d);
                    if (code != 0)
                    {
                        // a key another program has is refused a moment later, through the error handler: listen for that, then put
                        // the handler that was there back
                        refused = false;
                        var before = XSetErrorHandler(onError);
                        foreach (var extra in with)
                            XGrabKey(d, code, mods | extra, root, 0, 1, 1);
                        XSync(d, 0);
                        XSetErrorHandler(before);
                        ok = !refused;
                        if (!ok)
                            foreach (var extra in with)
                                XUngrabKey(d, code, mods | extra, root);
                    }
                }
            }
            catch { }
            known.Set();
            try
            {
                if (ok)
                {
                    ev = Marshal.AllocHGlobal(256); // room for any XEvent
                    while (!stop)
                    {
                        if (XPending(d) == 0)
                        {
                            Thread.Sleep(40);
                            continue;
                        }
                        XNextEvent(d, ev);
                        if (Marshal.ReadInt32(ev) == KeyPress)
                            Program.Try(pressed);
                    }
                    var root = XDefaultRootWindow(d);
                    foreach (var extra in with)
                        XUngrabKey(d, code, mods | extra, root);
                    XSync(d, 0);
                }
            }
            catch { }
            finally
            {
                if (ev != IntPtr.Zero)
                    Marshal.FreeHGlobal(ev);
                if (d != IntPtr.Zero)
                    Program.Try(() => XCloseDisplay(d));
            }
        })
        {
            IsBackground = true,
            Name = "X hotkey",
        };
        thread.Start();
        known.WaitOne(3000);
        return ok;
    }

    public static void Release()
    {
        var t = thread;
        thread = null;
        if (t == null)
            return;
        stop = true;
        t.Join(1000);
    }
}
