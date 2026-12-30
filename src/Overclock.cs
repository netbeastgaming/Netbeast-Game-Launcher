// Netbeast - controller polling rate: measure how many updates a second a controller really sends,
// and work alongside HIDUSBF (github.com/LordOfMice/hidusbf), which the person downloads and runs themselves.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class HidUsbf
{
    public const string Page = "https://github.com/LordOfMice/hidusbf";

    // Its filter driver registers a Windows service called "hidusbf"
    public static bool Installed
    {
        get
        {
            if (Program.Linux)
                return false;
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\hidusbf"))
                    return k != null;
            }
            catch
            {
                return false;
            }
        }
    }

    // Starts the person's own copy of HIDUSBF's setup program (Windows asks for permission)
    public static void OpenSetup(IWin32Window owner)
    {
        var path = Settings.HidusbfSetup;
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
        {
            using (
                var d = new OpenFileDialog
                {
                    Title = "Find HIDUSBF's SETUP.EXE (in the folder you downloaded and unzipped)",
                    Filter = "HIDUSBF setup (SETUP.EXE)|setup.exe|Programs (*.exe)|*.exe",
                }
            )
            {
                if (d.ShowDialog(owner) != DialogResult.OK)
                    return;
                path = d.FileName;
                Settings.HidusbfSetup = path;
                Settings.Save();
            }
        }
        try
        {
            // through Outside: the Store edition may not start a program as administrator itself
            using (
                Outside.Start(
                    new ProcessStartInfo(path)
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                        WorkingDirectory = System.IO.Path.GetDirectoryName(path),
                    }
                )
            ) { }
        }
        catch (System.ComponentModel.Win32Exception x)
        {
            if (x.NativeErrorCode != 1223)
                MessageBox.Show(owner, x.Message, "HIDUSBF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}

// Shows each controller's real update rate, measured live
class PollingTester : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct RawDevice
    {
        public ushort UsagePage,
            Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RawHeader
    {
        public uint Type,
            Size;
        public IntPtr Device,
            WParam;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices(RawDevice[] devices, uint count, uint size);

    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr input, uint command, out RawHeader data, ref uint size, uint headerSize);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, StringBuilder data, ref uint size);

    [StructLayout(LayoutKind.Sequential)]
    struct XState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LT,
            RT;
        public short LX,
            LY,
            RX,
            RY;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    static extern int XGet(int index, out XState state);

    const int WM_INPUT = 0x00FF;
    const uint RID_HEADER = 0x10000005,
        RIDI_DEVICENAME = 0x20000007,
        RIDEV_INPUTSINK = 0x100,
        RIDEV_REMOVE = 0x1;

    class Meter
    {
        public string Name,
            Link;
        public int Count,
            Rate,
            Peak;
    }

    readonly Dictionary<IntPtr, Meter> raw = new Dictionary<IntPtr, Meter>();
    readonly Meter[] xbox = new Meter[4];
    readonly ListView list;
    readonly System.Windows.Forms.Timer second = new System.Windows.Forms.Timer { Interval = 1000 };
    readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch(); // the WinForms timer drifts, so measure the real elapsed time
    volatile bool running = true;

    PollingTester()
    {
        Text = "Controller polling rate";
        Size = new Size(720, 440);
        MinimumSize = new Size(560, 340);
        StartPosition = FormStartPosition.CenterParent;
        Font = Theme.Font(10);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
        Native.BlackTitleBar(this);
        var top = new Label
        {
            Dock = DockStyle.Top,
            Height = 74,
            Padding = new Padding(20, 14, 20, 0),
            ForeColor = Theme.Dim,
            Text =
                "Keep moving both sticks in circles. Most controllers only send an update when something changes, so a still controller reads low. "
                + "The peak is the best second so far: that's your controller's real polling rate (125 is the usual USB default, 1000 is the most USB allows).",
        };
        list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Panel,
            ForeColor = Color.White,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
        };
        list.Columns.Add("Controller", 300);
        list.Columns.Add("Connection", 120);
        list.Columns.Add("Now (per second)", 130);
        list.Columns.Add("Peak", 100);
        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 4, 20, 20) };
        host.Controls.Add(list);
        Controls.Add(host);
        Controls.Add(top);
        second.Tick += delegate
        {
            Tally();
        };
        Shown += delegate
        {
            Start();
        };
        FormClosed += delegate
        {
            Stop();
        };
    }

    public static void Open(IWin32Window owner)
    {
        new PollingTester().Show(owner);
    }

    // ---------- Linux: the kernel's joystick devices (/dev/input/js0 and so on), one small record for every change ----------
    readonly List<Meter> pads = new List<Meter>();
    readonly Dictionary<string, System.IO.Stream> padFiles = new Dictionary<string, System.IO.Stream>();

    void StartLinux()
    {
        var folder = Environment.GetEnvironmentVariable("NETBEAST_JSDIR") ?? "/dev/input";
        new Thread(() =>
        {
            while (running)
            {
                Program.Try(() =>
                {
                    foreach (var file in System.IO.Directory.GetFiles(folder, "js*").OrderBy(f => f))
                    {
                        lock (xbox)
                            if (padFiles.ContainsKey(file))
                                continue;
                        System.IO.Stream s;
                        try
                        {
                            s = new System.IO.FileStream(
                                file,
                                System.IO.FileMode.Open,
                                System.IO.FileAccess.Read,
                                System.IO.FileShare.ReadWrite,
                                8
                            );
                        }
                        catch
                        {
                            continue; // not ours to read
                        }
                        var meter = DescribeLinux(file);
                        lock (xbox)
                        {
                            padFiles[file] = s;
                            pads.Add(meter);
                        }
                        string f = file;
                        new Thread(() =>
                        {
                            var b = new byte[8];
                            try
                            {
                                while (running)
                                {
                                    int got = 0;
                                    while (got < 8)
                                    {
                                        int n = s.Read(b, got, 8 - got);
                                        if (n <= 0)
                                            throw new System.IO.EndOfStreamException();
                                        got += n;
                                    }
                                    if ((b[6] & 0x80) == 0) // not the records that only tell where everything stood at the start
                                        lock (xbox)
                                            meter.Count++;
                                }
                            }
                            catch { } // unplugged, or the window closed
                            lock (xbox)
                            {
                                pads.Remove(meter);
                                padFiles.Remove(f);
                            }
                            Program.Try(s.Dispose);
                        })
                        {
                            IsBackground = true,
                            Priority = ThreadPriority.AboveNormal,
                        }.Start();
                    }
                });
                Thread.Sleep(1000);
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    // The controller's own name and how it's connected, as the kernel tells them
    static Meter DescribeLinux(string file)
    {
        var sys =
            (Environment.GetEnvironmentVariable("NETBEAST_JSSYS") ?? "/sys/class/input")
            + "/"
            + System.IO.Path.GetFileName(file)
            + "/device/";
        string name = null,
            bus = null;
        Program.Try(() => name = System.IO.File.ReadAllText(sys + "name").Trim());
        Program.Try(() => bus = System.IO.File.ReadAllText(sys + "id/bustype").Trim());
        return new Meter
        {
            Name = string.IsNullOrEmpty(name) ? "Game controller" : name,
            Link =
                bus == "0003" ? "USB"
                : bus == "0005" ? "Bluetooth"
                : "",
        };
    }

    void Start()
    {
        if (Program.Linux)
        {
            StartLinux();
            clock.Restart();
            second.Start();
            return;
        }
        // HID controllers (PlayStation, Switch Pro, 8BitDo and others): Windows hands every report to this window
        var devices = new[]
        {
            new RawDevice
            {
                UsagePage = 1,
                Usage = 4,
                Flags = RIDEV_INPUTSINK,
                Target = Handle,
            }, // joysticks
            new RawDevice
            {
                UsagePage = 1,
                Usage = 5,
                Flags = RIDEV_INPUTSINK,
                Target = Handle,
            },
        }; // gamepads
        RegisterRawInputDevices(devices, 2, (uint)Marshal.SizeOf(typeof(RawDevice)));
        // Xbox controllers use Microsoft's XInput driver: watch their state for changes as fast as possible
        new Thread(() =>
        {
            var last = new uint[4];
            var seen = new bool[4];
            var connected = new bool[4];
            int nextLook = 0;
            try
            {
                while (running)
                {
                    if (Environment.TickCount - nextLook >= 0)
                    { // asking an empty slot is slow, so look for controllers once a second
                        nextLook = Environment.TickCount + 1000;
                        for (int i = 0; i < 4; i++)
                        {
                            XState probe;
                            connected[i] = XGet(i, out probe) == 0;
                        }
                    }
                    for (int i = 0; i < 4; i++)
                    {
                        if (!connected[i])
                            continue;
                        XState s;
                        if (XGet(i, out s) != 0)
                        {
                            connected[i] = false;
                            continue;
                        }
                        lock (xbox)
                        {
                            if (xbox[i] == null)
                                xbox[i] = new Meter { Name = "Xbox controller " + (i + 1), Link = "XInput" };
                            if (seen[i] && s.Packet != last[i])
                                xbox[i].Count++;
                        }
                        last[i] = s.Packet;
                        seen[i] = true;
                    }
                    Thread.SpinWait(2000);
                }
            }
            catch { } // no XInput on this PC
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
        }.Start();
        clock.Restart();
        second.Start();
    }

    void Stop()
    {
        running = false;
        second.Stop();
        if (Program.Linux)
        {
            lock (xbox)
                foreach (var f in padFiles.Values.ToList())
                    Program.Try(f.Dispose); // the readers end with it
            return;
        }
        Program.Try(
            () =>
                RegisterRawInputDevices(
                    new[]
                    {
                        new RawDevice
                        {
                            UsagePage = 1,
                            Usage = 4,
                            Flags = RIDEV_REMOVE,
                        },
                        new RawDevice
                        {
                            UsagePage = 1,
                            Usage = 5,
                            Flags = RIDEV_REMOVE,
                        },
                    },
                    2,
                    (uint)Marshal.SizeOf(typeof(RawDevice))
                )
        );
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_INPUT)
        {
            RawHeader h;
            uint size = (uint)Marshal.SizeOf(typeof(RawHeader));
            if (GetRawInputData(m.LParam, RID_HEADER, out h, ref size, (uint)Marshal.SizeOf(typeof(RawHeader))) != uint.MaxValue)
            {
                Meter meter;
                if (!raw.TryGetValue(h.Device, out meter))
                    raw[h.Device] = meter = Describe(h.Device);
                meter.Count++;
            }
        }
        base.WndProc(ref m);
    }

    // A readable name from the device path's maker and product numbers
    static Meter Describe(IntPtr device)
    {
        uint size = 512;
        var sb = new StringBuilder(512);
        GetRawInputDeviceInfo(device, RIDI_DEVICENAME, sb, ref size);
        string link,
            name = NameFor(sb.ToString(), out link);
        return new Meter { Name = name, Link = link };
    }

    public static string NameFor(string devicePath, out string link)
    {
        var path = devicePath.ToUpperInvariant();
        var vid = Regex.Match(path, @"VID[_&](?:0002)?([0-9A-F]{4})").Groups[1].Value;
        var pid = Regex.Match(path, @"PID[_&]([0-9A-F]{4})").Groups[1].Value;
        bool bluetooth = path.Contains("00001124-0000-1000-8000-00805F9B34FB") || path.Contains("BTHLE") || path.Contains("BTH");
        string name;
        switch (vid + ":" + pid)
        {
            case "054C:05C4":
            case "054C:09CC":
                name = "Sony DualShock 4";
                break;
            case "054C:0CE6":
                name = "Sony DualSense";
                break;
            case "054C:0DF2":
                name = "Sony DualSense Edge";
                break;
            case "057E:2009":
                name = "Nintendo Switch Pro Controller";
                break;
            default:
                name =
                    vid == "054C" ? "Sony controller"
                    : vid == "057E" ? "Nintendo controller"
                    : vid == "045E" ? "Microsoft controller (HID view)"
                    : vid == "2DC8" ? "8BitDo controller"
                    : vid == "3537" ? "GameSir controller"
                    : vid == "0F0D" ? "HORI controller"
                    : vid == "28DE" ? "Valve / Steam controller"
                    : "Game controller";
                if (vid != "")
                    name += " (" + vid + ":" + pid + ")";
                break;
        }
        link = bluetooth ? "Bluetooth" : "USB";
        return name;
    }

    void Tally()
    {
        double secs = clock.Elapsed.TotalSeconds;
        clock.Restart();
        if (secs < 0.2)
            return; // too soon to be meaningful
        var all = new List<Meter>(raw.Values);
        lock (xbox)
        {
            foreach (var x in xbox)
                if (x != null)
                    all.Add(x);
            all.AddRange(pads);
        }
        foreach (var m in all)
        {
            int c;
            lock (xbox)
            {
                c = m.Count;
                m.Count = 0;
            }
            m.Rate = (int)Math.Round(c / secs); // updates per real second, not per (drifting) timer tick
            m.Peak = Math.Max(m.Peak, m.Rate);
        }
        list.BeginUpdate();
        list.Items.Clear();
        if (all.Count == 0)
            list.Items.Add(new ListViewItem(new[] { "No controller found yet \u2014 plug one in or press a button", "", "", "" }));
        foreach (var m in all)
            list.Items.Add(new ListViewItem(new[] { m.Name, m.Link, m.Rate.ToString(), m.Peak > 0 ? m.Peak + " Hz" : "\u2014" }));
        list.EndUpdate();
    }
}
