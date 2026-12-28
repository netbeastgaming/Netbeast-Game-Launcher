// Netbeast - game controller input (XInput on Windows, the joystick device on Linux)
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

[Flags]
enum Pad
{
    None = 0,
    Up = 0x0001,
    Down = 0x0002,
    Left = 0x0004,
    Right = 0x0008,
    Start = 0x0010,
    Back = 0x0020,
    LB = 0x0100,
    RB = 0x0200,
    A = 0x1000,
    B = 0x2000,
    X = 0x4000,
    Y = 0x8000,
    Directions = Up | Down | Left | Right,
}

static class Gamepad
{
    const int Deadzone = 16000;

    // ---------- Windows: XInput ----------
    [StructLayout(LayoutKind.Sequential)]
    struct XState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger,
            RightTrigger;
        public short LX,
            LY,
            RX,
            RY;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    static extern int Get14(int index, out XState state);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    static extern int Get910(int index, out XState state);

    static int library; // 0: xinput1_4, 1: xinput9_1_0, 2: none available
    static int slot = -1; // the controller in use
    static int nextSearch; // asking empty slots is slow, so only look for a controller every 2 seconds

    static bool Get(int i, out XState s)
    {
        s = default(XState);
        if (library == 0)
        {
            try
            {
                return Get14(i, out s) == 0;
            }
            catch
            {
                library = 1;
            }
        }
        if (library == 1)
        {
            try
            {
                return Get910(i, out s) == 0;
            }
            catch
            {
                library = 2;
            }
        }
        return false;
    }

    public static bool Connected
    {
        get { return Program.Linux ? reader != null : slot >= 0; }
    }

    // How many XInput controllers are plugged in right now (Windows). At least 1 if one is known to be in use.
    public static int Count()
    {
        if (Program.Linux)
            return reader != null ? 1 : 0;
        int n = 0;
        XState s;
        for (int i = 0; i < 4; i++)
            if (Get(i, out s))
                n++;
        if (n == 0 && slot >= 0)
            n = slot + 1;
        return n;
    }

    public static Pad Read()
    {
        if (Program.Linux)
            return LinuxRead();
        XState s;
        if (slot >= 0 && Get(slot, out s))
            return From(s);
        slot = -1;
        if (Environment.TickCount - nextSearch < 0)
            return Pad.None;
        nextSearch = Environment.TickCount + 2000;
        for (int i = 0; i < 4; i++)
            if (Get(i, out s))
            {
                slot = i;
                return From(s);
            }
        return Pad.None;
    }

    // ---------- everything the controller says, for a page that can't hear it itself (Xbox bridge while it isn't selected) ----------
    [StructLayout(LayoutKind.Sequential)]
    struct XStateAll
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger,
            RightTrigger;
        public short LX,
            LY,
            RX,
            RY;
        public uint Reserved;
    }

    // the same question, with the Xbox button in the answer
    [DllImport("xinput1_4.dll", EntryPoint = "#100")]
    static extern int GetAll(int index, out XStateAll state);

    static bool noAll;

    // Is a controller in this place (0 to 3) right now
    public static bool Plugged(int i)
    {
        XState s;
        return !Program.Linux && i >= 0 && i < 4 && Get(i, out s);
    }

    // A controller as the line the page is sent: the one in this place (0 to 3), or below zero for the one in use.
    // Null: there's none there. Any thread
    public static string Wire(int want)
    {
        int i = want >= 0 ? want : slot;
        if (Program.Linux || i < 0 || i > 3)
            return null;
        if (!noAll)
        {
            try
            {
                XStateAll a;
                if (GetAll(i, out a) != 0)
                    return null;
                return WireOf(a.Buttons, a.LeftTrigger, a.RightTrigger, a.LX, a.LY, a.RX, a.RY);
            }
            catch
            {
                noAll = true;
            }
        }
        XState s;
        return Get(i, out s) ? WireOf(s.Buttons, s.LeftTrigger, s.RightTrigger, s.LX, s.LY, s.RX, s.RY) : null;
    }

    // XInput's buttons, in the order a web page knows them: A B X Y LB RB LT RT View Menu LS RS Up Down Left Right Xbox
    static readonly int[] WebOrder =
    {
        0x1000,
        0x2000,
        0x4000,
        0x8000,
        0x0100,
        0x0200,
        0,
        0,
        0x0020,
        0x0010,
        0x0040,
        0x0080,
        0x0001,
        0x0002,
        0x0004,
        0x0008,
        0x0400,
    };

    // "pad:" buttons, left trigger, right trigger (0 to 255), then the sticks as a page has them: up and left are below zero
    public static string WireOf(int buttons, int lt, int rt, int lx, int ly, int rx, int ry)
    {
        int m = 0;
        for (int i = 0; i < WebOrder.Length; i++)
            if ((buttons & WebOrder[i]) != 0)
                m |= 1 << i;
        if (lt >= 30)
            m |= 1 << 6;
        if (rt >= 30)
            m |= 1 << 7;
        return "pad:" + m + "," + lt + "," + rt + "," + lx + "," + -ly + "," + rx + "," + -ry;
    }

    static Pad From(XState s)
    {
        var p = (Pad)s.Buttons & (Pad.Directions | Pad.Start | Pad.Back | Pad.LB | Pad.RB | Pad.A | Pad.B | Pad.X | Pad.Y);
        if (s.LX < -Deadzone)
            p |= Pad.Left;
        else if (s.LX > Deadzone)
            p |= Pad.Right;
        if (s.LY > Deadzone)
            p |= Pad.Up;
        else if (s.LY < -Deadzone)
            p |= Pad.Down;
        return p;
    }

    // ---------- Linux: /dev/input/js* ----------
    static Thread reader;
    static volatile int linuxButtons;
    static readonly short[] axes = new short[8];

    // standard gamepad layout: A, B, X, Y, LB, RB, Back, Start
    static readonly Pad[] buttonMap = { Pad.A, Pad.B, Pad.X, Pad.Y, Pad.LB, Pad.RB, Pad.Back, Pad.Start };

    static Pad LinuxRead()
    {
        if (reader == null)
        {
            reader = new Thread(ReadLoop) { IsBackground = true };
            reader.Start();
        }
        var p = (Pad)linuxButtons;
        short lx = axes[0],
            ly = axes[1],
            dx = axes[6],
            dy = axes[7];
        if (lx < -Deadzone || dx < -Deadzone)
            p |= Pad.Left;
        else if (lx > Deadzone || dx > Deadzone)
            p |= Pad.Right;
        if (ly < -Deadzone || dy < -Deadzone)
            p |= Pad.Up;
        else if (ly > Deadzone || dy > Deadzone)
            p |= Pad.Down; // down is positive here
        return p;
    }

    static void ReadLoop()
    {
        var buf = new byte[8];
        while (true)
        {
            try
            {
                var path = Environment.GetEnvironmentVariable("NETBEAST_JOYSTICK");
                if (string.IsNullOrEmpty(path))
                    for (int i = 0; i < 4 && path == null; i++)
                        if (File.Exists("/dev/input/js" + i))
                            path = "/dev/input/js" + i;
                if (path == null)
                {
                    Thread.Sleep(3000);
                    continue;
                }
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read))
                {
                    while (f.Read(buf, 0, 8) == 8)
                    {
                        short value = BitConverter.ToInt16(buf, 4);
                        int type = buf[6] & 0x7F,
                            number = buf[7]; // 0x80 marks the starting state
                        if (type == 1 && number < buttonMap.Length)
                        {
                            if (value != 0)
                                linuxButtons |= (int)buttonMap[number];
                            else
                                linuxButtons &= ~(int)buttonMap[number];
                        }
                        else if (type == 2 && number < axes.Length)
                            axes[number] = value;
                    }
                }
                linuxButtons = 0;
                Array.Clear(axes, 0, axes.Length); // unplugged
            }
            catch
            {
                linuxButtons = 0;
                Array.Clear(axes, 0, axes.Length);
            }
            Thread.Sleep(2000);
        }
    }
}
