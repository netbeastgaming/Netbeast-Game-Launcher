// Netbeast - optional helper for real CPU temperature and game FPS.
// Set-up is a one-time thing: Windows asks permission ONCE, and Netbeast creates a scheduled task that
// runs this helper with administrator rights with no prompt (Task Scheduler launches a "highest
// privileges" task without a permission box - that is how we avoid a UAC prompt on every launch).
// The helper runs only while Netbeast is open: on launch Netbeast starts the task (no prompt), and the
// helper exits when Netbeast closes - so nothing is left running in the background. It writes the small
// files Netbeast reads from ProgramData.
//   CPU temperature: read through the PawnIO driver (namazso, GPL-2.0) and its signed modules (LGPL-2.1).
//   FPS: counted from the Present events Windows' graphics system already reports (Event Tracing for
//        Windows); nothing is added to or injected into games.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

static class Sensor
{
    // The helper needs administrator rights and a driver, which the Microsoft Store doesn't allow
    public static bool Offered
    {
        get { return !Program.Linux && (!Program.Store || addOn); }
    }

    // The Store edition has the helper only when the Sensor Helper add-on is installed (SensorAddOn.cs). Looked up at the
    // start and when Settings shows it, never while painting: asking Windows about the task is slow
    static volatile bool addOn;

    public static void LookForAddOn()
    {
        if (Program.Store)
            addOn = File.Exists(SensorAddOn.Home) && TaskExists();
    }

    public const string TaskName = "Netbeast Sensor Daemon"; // the current, in-place logon task
    const string OldTaskName = "Netbeast Sensor Helper"; // an earlier design kept a copy in Program Files; we clean it up
    const string MutexName = @"Global\NetbeastSensorHelper";

    static string Dir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Netbeast"); }
    }
    static string TempFile
    {
        get { return Path.Combine(Dir, "cputemp.txt"); }
    }
    static string FpsFile
    {
        get { return Path.Combine(Dir, "fps.txt"); }
    }
    static string StopFile
    {
        get { return Path.Combine(Dir, "helper.stop"); }
    }

    // Netbeast keeps this file fresh while a game is running; frames are only counted then (counting every app's frames all the time cost CPU)
    static string WantFile
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netbeast", "fps-wanted.txt"); }
    }
    static DateTime wantTouched;

    public static void WantFps(bool on)
    {
        if (Program.Linux)
            return;
        if (!on)
        {
            if (wantTouched != DateTime.MinValue)
            {
                wantTouched = DateTime.MinValue;
                Program.Try(() => File.Delete(WantFile));
            }
            StopLocalFps();
            return;
        }
        if ((DateTime.UtcNow - wantTouched).TotalSeconds < 2)
            return;
        wantTouched = DateTime.UtcNow;
        Program.Try(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(WantFile));
            File.WriteAllText(WantFile, DateTime.UtcNow.Ticks.ToString());
        });
    }

    static bool Wanted
    {
        get
        {
            try
            {
                return File.Exists(WantFile) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(WantFile)).TotalSeconds < 6;
            }
            catch
            {
                return false;
            }
        }
    }
    static string MarkerFile
    {
        get { return Path.Combine(Dir, "pawnio-installed-by-netbeast"); }
    }
    static string HelperDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Netbeast"); }
    }
    static string HelperExe
    {
        get { return Path.Combine(HelperDir, "NetbeastHelper.exe"); }
    }

    // ---------- read by the normal Netbeast ----------
    static bool Fresh(string f)
    {
        try
        {
            return File.Exists(f) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalSeconds < 10;
        }
        catch
        {
            return false;
        }
    }

    public static bool Running
    {
        get { return !Program.Linux && Fresh(TempFile); }
    }

    // ---------- game FPS without any permission prompt ----------
    // Windows lets members of its "Performance Log Users" group (and administrators) read frame events directly
    const string PerfLogUsers = "S-1-5-32-559";
    public static bool CanReadFpsDirectly
    {
        get
        {
            if (Program.Linux)
                return false;
            try
            {
                var me = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent());
                return me.IsInRole(new System.Security.Principal.SecurityIdentifier(PerfLogUsers))
                    || me.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }
    }
    static FpsCounter local;
    static bool localFailed;
    static readonly object localGate = new object();

    static Dictionary<int, int> LocalFps()
    {
        lock (localGate)
        {
            if (local == null)
            {
                if (localFailed || !CanReadFpsDirectly)
                    return null;
                try
                {
                    var c = new FpsCounter();
                    c.Start();
                    local = c;
                }
                catch
                {
                    localFailed = true;
                    return null;
                }
            }
            local.Flush();
            return local.Snapshot().Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
        }
    }

    public static void StopLocalFps()
    {
        lock (localGate)
        {
            if (local != null)
                Program.Try(local.Stop);
            local = null;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MemberInfo3
    {
        public string DomainAndName;
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    static extern int NetLocalGroupAddMembers(string server, string group, int level, ref MemberInfo3 members, int count);

    // Run with administrator rights: adds the given account to Performance Log Users (0 = done, 1 = already in, else an error code)
    public static int JoinPerfGroup(string account)
    {
        if (!IsAdmin() || string.IsNullOrEmpty(account))
            return 2;
        var name = (
            (System.Security.Principal.NTAccount)
                new System.Security.Principal.SecurityIdentifier(PerfLogUsers).Translate(typeof(System.Security.Principal.NTAccount))
        ).Value;
        var group = name.Contains("\\") ? name.Substring(name.LastIndexOf('\\') + 1) : name; // the group's name in this Windows language
        var info = new MemberInfo3 { DomainAndName = account };
        int r = NetLocalGroupAddMembers(null, group, 3, ref info, 1);
        return r == 0 ? 0
            : r == 1378 ? 1
            : r; // 1378: already a member
    }

    public static int CpuTemp()
    {
        if (!Running)
            return -1;
        try
        {
            int v;
            return int.TryParse(File.ReadAllText(TempFile).Trim(), out v) ? v : -1;
        }
        catch
        {
            return -1;
        }
    }

    // process id -> frames per second, for programs drawing frames right now
    static Dictionary<int, int> lastFps = new Dictionary<int, int>();

    public static Dictionary<int, int> Fps()
    {
        var d = new Dictionary<int, int>();
        if (Program.Linux)
            return d;
        if (!Fresh(FpsFile))
        { // no helper: read FPS in Netbeast itself when Windows lets this account
            var own = LocalFps();
            return own ?? d;
        }
        try
        {
            foreach (var line in File.ReadAllLines(FpsFile))
            {
                var p = line.Split(' ');
                int pid,
                    fps;
                if (p.Length == 2 && int.TryParse(p[0], out pid) && int.TryParse(p[1], out fps))
                    d[pid] = fps;
            }
        }
        catch
        {
            return new Dictionary<int, int>(lastFps);
        } // the helper was swapping the file in: keep the last reading
        lastFps = d;
        return new Dictionary<int, int>(d);
    }

    static string VersionFile
    {
        get { return Path.Combine(Dir, "helper-version.txt"); }
    }

    // Netbeast is closing: ask the helper to stop now, so nothing is left running in the background.
    // (The helper also exits on its own when it sees the app is gone; this just makes it immediate.)
    public static void RequestStop()
    {
        if (Program.Linux)
            return;
        Program.Try(() =>
        {
            if (Directory.Exists(Dir) && Running)
                File.WriteAllText(StopFile, "stop");
        });
    }

    public static bool TaskExists()
    {
        return !Program.Linux && Program.Run("schtasks.exe", "/Query /TN \"" + TaskName + "\"") != null;
    }

    static bool OldTaskExists()
    {
        return !Program.Linux && Program.Run("schtasks.exe", "/Query /TN \"" + OldTaskName + "\"") != null;
    }

    public static void StartTask()
    {
        if (!Program.Linux)
            Program.Run("schtasks.exe", "/Run /TN \"" + TaskName + "\"");
    }

    // Has the one-time setup been done (so the helper starts itself with no prompt)?
    public static bool IsSetUp
    {
        get { return !Program.Linux && TaskExists(); }
    }

    // On a normal launch: make sure the helper is running for this Windows session, with NO permission prompt.
    // Returns true if it's running (or was started); false if setup hasn't been done yet.
    public static bool EnsureSilent()
    {
        if (Program.Linux)
            return false;
        if (Running)
            return true;
        if (!TaskExists())
            return false;
        StartTask(); // running our own task needs no elevation; the task itself runs elevated
        for (int i = 0; i < 20 && !Running; i++)
            Thread.Sleep(250);
        return Running;
    }

    public static bool PawnInstalled()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            try
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                    if (k != null && k.GetValue("DisplayVersion") != null)
                        return true;
            }
            catch { }
        return false;
    }

    // Runs this program again with administrator rights (Windows shows its permission prompt).
    // Returns the exit code; throws Win32Exception 1223 if the person said no.
    public static int Elevated(string arg)
    {
        if (Program.Store)
        {
            // the Store edition can't run itself as administrator: the add-on does the work, and without it its download opens
            if (!File.Exists(SensorAddOn.Home))
            {
                Program.Try(() => Program.Open(SensorAddOn.Link));
                throw new InvalidOperationException(SensorAddOn.Ask);
            }
            using (var p = Outside.Start(new ProcessStartInfo(SensorAddOn.Home, arg) { UseShellExecute = true, Verb = "runas" }, true))
            {
                p.WaitForExit();
                int code = p.ExitCode;
                if (code == -1223)
                    throw new Win32Exception(1223); // the person said no
                LookForAddOn();
                return code;
            }
        }
        using (var p = Process.Start(new ProcessStartInfo(Updater.ExePath, arg) { UseShellExecute = true, Verb = "runas" }))
        {
            p.WaitForExit();
            return p.ExitCode;
        }
    }

    static bool IsAdmin()
    {
        try
        {
            return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    // ---------- turning it off (run with administrator rights) ----------
    public static int Remove()
    {
        if (!IsAdmin())
            return 2;
        StopHelper();
        Program.Run("schtasks.exe", "/Delete /TN \"" + TaskName + "\" /F"); // the sign-in task, so it won't come back
        if (File.Exists(SensorAddOn.Home))
            Program.Try(SensorAddOn.Unsettle);
        CleanOldSetup();
        Program.Try(() => File.Delete(TempFile));
        Program.Try(() => File.Delete(FpsFile));
        if (File.Exists(MarkerFile))
        { // only remove PawnIO if Netbeast installed it
            Program.Try(UninstallPawn);
            Program.Try(() => File.Delete(MarkerFile));
        }
        return 0;
    }

    // Earlier versions kept a copy in Program Files started by a scheduled task. Netbeast doesn't use that any more.
    public static bool OldSetupExists
    {
        get
        {
            try
            {
                return !Program.Linux && File.Exists(HelperExe);
            }
            catch
            {
                return false;
            }
        }
    }

    static void CleanOldSetup()
    {
        if (!OldSetupExists && !OldTaskExists())
            return;
        Program.Run("schtasks.exe", "/Delete /TN \"" + OldTaskName + "\" /F");
        for (int i = 0; i < 10 && File.Exists(HelperExe); i++)
        {
            Program.Try(() => File.Delete(HelperExe));
            if (File.Exists(HelperExe))
                Thread.Sleep(500);
        }
        Program.Try(() => Directory.Delete(HelperDir));
        Program.Try(() => File.Delete(VersionFile));
    }

    // ---------- one-time setup (run once with administrator rights: Windows asks permission a single time) ----------
    // Creates the scheduled task that runs the helper, with administrator rights, automatically at every sign-in.
    static bool CreateTask()
    {
        if (!IsAdmin())
            return false;
        Program.Run("schtasks.exe", "/Delete /TN \"" + TaskName + "\" /F"); // replace any earlier one
        // /TR value is: "<full path to Netbeast.exe>" /sensor /logon   (inner quotes escaped for the command line).
        // The add-on first copies itself to Program Files, so the task doesn't point into a Downloads folder
        string exe = SensorAddOn.IsThis ? SensorAddOn.Settle() : Updater.ExePath;
        string tr = "\\\"" + exe + "\\\" /sensor /logon";
        string args = "/Create /TN \"" + TaskName + "\" /SC ONLOGON /RL HIGHEST /TR \"" + tr + "\" /F";
        Program.Run("schtasks.exe", args);
        return TaskExists();
    }

    // The whole one-time setup. Returns 0 on success, non-zero otherwise.
    public static int Setup()
    {
        if (!IsAdmin())
            return 2;
        Program.Try(CleanOldSetup);
        Program.Try(InstallPawn); // the CPU-temperature driver (for FPS alone this is a no-op if it's not supported)
        Program.Try(() => JoinPerfGroup(WindowsIdentity.GetCurrent().Name)); // lets Netbeast read FPS on its own too, with no helper
        if (!CreateTask())
            return 3;
        StartTask(); // start it for this session right away
        return 0;
    }

    // Installs the PawnIO driver from the copy inside Netbeast, if it isn't there yet (run with administrator rights)
    static void InstallPawn()
    {
        if (PawnInstalled())
            return;
        var setup = Path.Combine(Path.GetTempPath(), "PawnIO_setup_" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(setup, Resource("PawnIO_setup.exe"));
        try
        {
            using (var p = Process.Start(new ProcessStartInfo(setup, "-install") { UseShellExecute = false }))
                p.WaitForExit();
        }
        finally
        {
            Program.Try(() => File.Delete(setup));
        }
        if (PawnInstalled())
            File.WriteAllText(MarkerFile, DateTime.Now.ToString("o"));
    }

    static void UninstallPawn()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
            {
                var cmd = k == null ? null : (k.GetValue("UninstallString") as string ?? "").Trim();
                if (string.IsNullOrEmpty(cmd))
                    continue;
                string exe,
                    args;
                if (cmd.StartsWith("\""))
                {
                    int end = cmd.IndexOf('"', 1);
                    exe = cmd.Substring(1, end - 1);
                    args = cmd.Substring(end + 1).Trim();
                }
                else
                {
                    int end = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) + 4;
                    exe = cmd.Substring(0, end);
                    args = cmd.Substring(end).Trim();
                }
                using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false }))
                    p.WaitForExit();
                return;
            }
    }

    static void StopHelper()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(StopFile, "stop");
        for (int i = 0; i < 30; i++)
        {
            Mutex m;
            if (!Mutex.TryOpenExisting(MutexName, out m))
                break;
            m.Dispose();
            Thread.Sleep(200);
        }
        Program.Try(() => File.Delete(StopFile));
    }

    public static byte[] Resource(string name)
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var ms = new MemoryStream())
        {
            if (s == null)
                throw new FileNotFoundException(name);
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    // Replaces a file in one step, so Netbeast never reads it half written
    static void WriteWhole(string path, string[] lines)
    {
        var tmp = path + ".new";
        File.WriteAllLines(tmp, lines);
        if (File.Exists(path))
            File.Replace(tmp, path, null);
        else
            File.Move(tmp, path);
    }

    // ---------- the helper itself (run with administrator rights by the scheduled task) ----------
    // Two ways in:
    //   /sensor /logon            - started by the sign-in task; runs only while Netbeast is open, then exits
    //   /sensor <process id>      - older per-session mode; runs until that Netbeast closes
    // In logon mode it watches for the main Netbeast app (another Netbeast.exe process) and exits when that
    // closes - so nothing is left running in the background after you quit Netbeast.
    static bool MainAppRunning(int myId)
    {
        var ps = Process.GetProcessesByName("Netbeast");
        try
        {
            return ps.Any(p => p.Id != myId);
        }
        finally
        {
            foreach (var p in ps)
                Program.Try(p.Dispose);
        }
    }

    public static void RunHelper(string[] args)
    {
        if (!IsAdmin())
            return;
        bool logon = args.Contains("/logon");
        int parentId = 0;
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "/sensor")
                int.TryParse(args[i + 1], out parentId);
        Process parent = null;
        if (!logon)
        {
            try
            {
                if (parentId > 0)
                    parent = Process.GetProcessById(parentId);
            }
            catch
            {
                return;
            } // Netbeast already gone
            if (parent == null)
                return;
        }
        bool first;
        using (var mutex = new Mutex(true, MutexName, out first))
        {
            if (!first)
                return;
            Directory.CreateDirectory(Dir);
            Program.Try(() => File.Delete(StopFile));
            Program.Try(CleanOldSetup);
            if (args.Contains("/install"))
                Program.Try(InstallPawn);
            FpsCounter fps = null; // started only while Netbeast says a game is running
            var cpu = new CpuReader();
            int failures = 0;
            int myId = Process.GetCurrentProcess().Id,
                noApp = 0;
            for (int tick = 0; !File.Exists(StopFile); tick++)
            {
                if (!logon && tick % 10 == 0)
                {
                    bool gone = true;
                    Program.Try(() =>
                    {
                        parent.Refresh();
                        gone = parent.HasExited;
                    });
                    if (gone)
                        break;
                }
                if (logon && tick % 10 == 0)
                { // exit when the main Netbeast app has been gone for ~6 s
                    bool app = true;
                    Program.Try(() => app = MainAppRunning(myId));
                    if (app)
                        noApp = 0;
                    else if (++noApp >= 6)
                        break;
                }
                if (tick % 10 == 0)
                { // CPU temperature once a second
                    int t = -1;
                    if (failures < 5 || failures % 30 == 0)
                    { // stop hammering a missing driver; try again every ~30 s
                        try
                        {
                            t = cpu.Read();
                            failures = 0;
                        }
                        catch
                        {
                            cpu.Close();
                            failures++;
                        }
                    }
                    else
                        failures++;
                    Program.Try(() => File.WriteAllText(TempFile, t.ToString()));
                }
                bool want = Wanted;
                if (want && fps == null)
                {
                    var c = new FpsCounter();
                    try
                    {
                        c.Start();
                        fps = c;
                    }
                    catch { }
                }
                else if (!want && fps != null)
                {
                    Program.Try(fps.Stop);
                    fps = null;
                }
                if (fps != null)
                {
                    Program.Try(fps.Flush);
                    var lines = fps.Snapshot().Where(kv => kv.Value > 0).Select(kv => kv.Key + " " + kv.Value).ToArray();
                    Program.Try(() => WriteWhole(FpsFile, lines));
                }
                else if (tick % 10 == 0)
                    Program.Try(() => WriteWhole(FpsFile, new string[0])); // still here, just not counting
                Thread.Sleep(fps != null ? 100 : 250); // FPS ten times a second while playing; otherwise mostly asleep
            }
            if (fps != null)
                Program.Try(fps.Stop);
            cpu.Close();
            Program.Try(() => File.Delete(TempFile));
            Program.Try(() => File.Delete(FpsFile));
            Program.Try(() => File.Delete(FpsFile + ".new"));
        }
    }
}

// Reads the CPU's own temperature sensor through PawnIO
class CpuReader
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(
        string name,
        uint access,
        uint share,
        IntPtr security,
        uint disposition,
        uint flags,
        IntPtr template
    );

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(
        SafeFileHandle device,
        uint code,
        byte[] input,
        int inputSize,
        byte[] output,
        int outputSize,
        out int returned,
        IntPtr overlapped
    );

    const uint DeviceType = 41394u << 16;
    const uint LoadBinary = DeviceType | (0x821u << 2);
    const uint Execute = DeviceType | (0x841u << 2);

    SafeFileHandle device;
    string vendor = "",
        name = "";
    int family = -1;
    double offset;

    void Detect()
    {
        using (var q = new ManagementObjectSearcher("SELECT Manufacturer, Name, Caption FROM Win32_Processor"))
            foreach (ManagementObject o in q.Get())
            {
                vendor = (o["Manufacturer"] as string ?? "").Trim();
                name = (o["Name"] as string ?? "").Trim();
                var m = Regex.Match(o["Caption"] as string ?? "", @"Family (\d+)");
                family = m.Success ? int.Parse(m.Groups[1].Value) : 0;
                break;
            }
        // a few early Ryzen chips report a raised value (Tctl); this gives the real die temperature (Linux k10temp table)
        if (name.Contains("1600X") || name.Contains("1700X") || name.Contains("1800X"))
            offset = -20;
        else if (name.Contains("2700X"))
            offset = -10;
        else if (name.Contains("Threadripper 19") || name.Contains("Threadripper 29"))
            offset = -27;
    }

    void Open()
    {
        if (family < 0)
            Detect();
        string module =
            vendor == "AuthenticAMD" && family >= 0x17 && family <= 0x1A ? "AMDFamily17.bin"
            : vendor == "GenuineIntel" ? "IntelMSR.bin"
            : null;
        if (module == null)
            throw new NotSupportedException("CPU not supported");
        device = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (device.IsInvalid)
        {
            device.Dispose();
            device = null;
            throw new IOException("PawnIO isn't available");
        }
        var bin = Sensor.Resource(module);
        int got;
        if (!DeviceIoControl(device, LoadBinary, bin, bin.Length, null, 0, out got, IntPtr.Zero))
        {
            Close();
            throw new IOException("Couldn't load the PawnIO module");
        }
    }

    long Call(string function, long argument)
    {
        var input = new byte[32 + 8]; // function name (31 chars max), then the argument
        var fn = Encoding.ASCII.GetBytes(function);
        Array.Copy(fn, input, Math.Min(31, fn.Length));
        BitConverter.GetBytes(argument).CopyTo(input, 32);
        var output = new byte[8];
        int got;
        if (!DeviceIoControl(device, Execute, input, input.Length, output, output.Length, out got, IntPtr.Zero) || got < 8)
            throw new IOException(function + " failed");
        return BitConverter.ToInt64(output, 0);
    }

    public int Read()
    {
        if (device == null)
            Open();
        double c;
        if (vendor == "AuthenticAMD")
        {
            uint v = (uint)Call("ioctl_read_smn", 0x00059800); // THM_TCON_CUR_TMP
            c = (v >> 21) * 0.125; // bits 31:21, in 1/8 °C
            if ((v & 0x80000) != 0 || (v & 0x30000) == 0x30000)
                c -= 49; // range-select flag
            c += offset;
        }
        else
        {
            long target = Call("ioctl_read_msr", 0x1A2); // IA32_TEMPERATURE_TARGET
            long status = Call("ioctl_read_msr", 0x1B1); // IA32_PACKAGE_THERM_STATUS
            int tjMax = (int)((target >> 16) & 0xFF);
            if (tjMax == 0)
                tjMax = 100;
            c = tjMax - ((status >> 16) & 0x7F);
        }
        return c >= 1 && c <= 125 ? (int)Math.Round(c) : -1;
    }

    public void Close()
    {
        if (device != null)
        {
            device.Dispose();
            device = null;
        }
    }
}

// Counts frames per program from Windows' graphics Present events (DXGI for DirectX 10/11/12, and Direct3D 9)
class FpsCounter
{
    static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"); // Microsoft-Windows-DXGI
    static readonly Guid D3D9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9"); // Microsoft-Windows-D3D9
    const string SessionName = "NetbeastFps";
    const int PropsSize = 120 + 128; // EVENT_TRACE_PROPERTIES (x64) plus room for the session name
    const int LogfileSize = 448; // EVENT_TRACE_LOGFILEW (x64)

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern uint StartTraceW(out ulong handle, string name, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern uint ControlTraceW(ulong handle, string name, IntPtr properties, uint code);

    [DllImport("advapi32.dll")]
    static extern uint EnableTraceEx2(
        ulong handle,
        ref Guid provider,
        uint control,
        byte level,
        ulong anyKeyword,
        ulong allKeyword,
        uint timeout,
        IntPtr parameters
    );

    [DllImport("advapi32.dll")]
    static extern ulong OpenTraceW(IntPtr logfile);

    [DllImport("advapi32.dll")]
    static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);

    [DllImport("advapi32.dll")]
    static extern uint CloseTrace(ulong handle);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate void RecordCallback(IntPtr record);

    RecordCallback callback; // kept here so it isn't collected while Windows calls it
    ulong session,
        trace;
    IntPtr properties,
        logfile,
        sessionName;

    // per program: the times (performance-counter ticks) of its recent frames
    readonly Dictionary<int, Queue<long>> frames = new Dictionary<int, Queue<long>>();

    // per thread: when its current Present call started (some games report one frame through two nested events)
    readonly Dictionary<int, long> openPresent = new Dictionary<int, long>();
    static readonly long Freq = Stopwatch.Frequency;

    static IntPtr Zeroed(int size)
    {
        var p = Marshal.AllocHGlobal(size);
        Marshal.Copy(new byte[size], 0, p, size);
        return p;
    }

    static IntPtr NewProperties()
    {
        var p = Zeroed(PropsSize);
        Marshal.WriteInt32(p, 0, PropsSize); // Wnode.BufferSize
        Marshal.Copy(Guid.NewGuid().ToByteArray(), 0, IntPtr.Add(p, 24), 16); // Wnode.Guid
        Marshal.WriteInt32(p, 40, 1); // Wnode.ClientContext: performance counter clock
        Marshal.WriteInt32(p, 44, 0x00020000); // Wnode.Flags: WNODE_FLAG_TRACED_GUID
        Marshal.WriteInt32(p, 48, 4); // BufferSize (KB): small, so events arrive quickly
        Marshal.WriteInt32(p, 64, 0x10000100); // LogFileMode: real time, one shared buffer (no per-CPU batching)
        Marshal.WriteInt32(p, 68, 1); // FlushTimer: 1 second
        Marshal.WriteInt32(p, 116, 120); // LoggerNameOffset
        return p;
    }

    public void Start()
    {
        var old = NewProperties(); // end a session left behind by a crash
        ControlTraceW(0, SessionName, old, 1);
        Marshal.FreeHGlobal(old);

        properties = NewProperties();
        uint r = StartTraceW(out session, SessionName, properties);
        if (r != 0)
            throw new Win32Exception((int)r);
        var g = Dxgi;
        EnableTraceEx2(session, ref g, 1, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
        g = D3D9;
        EnableTraceEx2(session, ref g, 1, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);

        callback = OnEvent;
        logfile = Zeroed(LogfileSize);
        sessionName = Marshal.StringToHGlobalUni(SessionName);
        Marshal.WriteIntPtr(logfile, 8, sessionName); // LoggerName
        Marshal.WriteInt32(logfile, 28, 0x10000100); // ProcessTraceMode: real time + event records
        Marshal.WriteIntPtr(logfile, 424, Marshal.GetFunctionPointerForDelegate(callback)); // EventRecordCallback
        trace = OpenTraceW(logfile);
        if (trace == ulong.MaxValue || trace == 0xFFFFFFFFUL)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        var t = new Thread(() => ProcessTrace(new[] { trace }, 1, IntPtr.Zero, IntPtr.Zero)) { IsBackground = true };
        t.Start();
    }

    void OnEvent(IntPtr record)
    {
        try
        {
            int id = (ushort)Marshal.ReadInt16(record, 40); // EventHeader.EventDescriptor.Id
            var b = new byte[16];
            Marshal.Copy(IntPtr.Add(record, 24), b, 0, 16); // EventHeader.ProviderId
            var provider = new Guid(b);
            bool start,
                stop;
            if (provider == Dxgi)
            {
                start = id == 42 || id == 55;
                stop = id == 43 || id == 56;
            } // Present / PresentMultiplaneOverlay
            else if (provider == D3D9)
            {
                start = id == 1;
                stop = id == 2;
            }
            else
                return;
            if (!start && !stop)
                return;
            int pid = Marshal.ReadInt32(record, 12); // EventHeader.ProcessId
            int tid = Marshal.ReadInt32(record, 8); // EventHeader.ThreadId
            long when = Marshal.ReadInt64(record, 16); // EventHeader.TimeStamp (performance counter, see ClientContext)
            lock (frames)
            {
                if (stop)
                {
                    if (id == 43)
                        openPresent.Remove(tid);
                    return;
                }
                if (provider == Dxgi && id == 55)
                {
                    // an overlay present inside a normal Present call on the same thread is the same frame
                    long opened;
                    if (openPresent.TryGetValue(tid, out opened) && when - opened >= 0 && when - opened < Freq / 20)
                        return;
                }
                else if (provider == Dxgi)
                    openPresent[tid] = when; // a normal Present always counts
                Queue<long> q;
                if (!frames.TryGetValue(pid, out q))
                    frames[pid] = q = new Queue<long>();
                q.Enqueue(when);
                while (q.Count > 1 && when - q.Peek() > Freq * 2)
                    q.Dequeue();
            }
        }
        catch { }
    }

    // Frames per second per program, from its newest frames: the last half second, or its last 4 frames when it runs slower
    public Dictionary<int, int> Snapshot()
    {
        var result = new Dictionary<int, int>();
        long now = Stopwatch.GetTimestamp();
        lock (frames)
        {
            foreach (var pid in frames.Keys.ToList())
            {
                var q = frames[pid];
                if (q.Count == 0 || now - q.Last() > Freq * 2)
                {
                    frames.Remove(pid);
                    continue;
                } // stopped drawing
                long last = q.Last(),
                    from = last - Freq / 2; // the half second ending at the newest frame
                var all = q.ToList();
                var recent = all.Where(t => t >= from).ToList();
                if (recent.Count < 4)
                    recent = all.Skip(Math.Max(0, all.Count - 4)).ToList();
                if (recent.Count < 2)
                    continue;
                double span = (double)(recent[recent.Count - 1] - recent[0]) / Freq;
                if (span <= 0)
                    continue;
                result[pid] = (int)Math.Round((recent.Count - 1) / span);
            }
            if (openPresent.Count > 4096)
                openPresent.Clear();
        }
        return result;
    }

    // Hands over the events Windows is still holding in its buffer, so frames are counted right away
    public void Flush()
    {
        if (session == 0)
            return;
        var p = NewProperties();
        try
        {
            ControlTraceW(session, null, p, 3);
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        } // EVENT_TRACE_CONTROL_FLUSH
    }

    public void Stop()
    {
        if (session != 0)
            ControlTraceW(session, null, properties, 1);
        if (trace != 0)
            CloseTrace(trace);
    }
}
