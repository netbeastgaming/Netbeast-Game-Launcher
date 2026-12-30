// Netbeast - the Microsoft Store edition: starting games, launchers and links outside Netbeast's own package
using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

// Windows treats whatever a Store app starts as part of that app, and may keep the files it saves in the app's private storage,
// where they'd vanish with the app. A game's saves must never end up there. So the Store edition starts everything through
// a second, short-lived copy of itself that Windows is told to let out of the package; the ordinary edition starts things directly.
static class Outside
{
    const string Flag = "/outside";

    // Starts a program or opens a link. "whole" waits inside the go-between until the program ends, so the exit code can be read
    // (also for one that runs as administrator); otherwise the program's own process comes back, or null for a link.
    public static Process Start(ProcessStartInfo p, bool whole = false)
    {
        if (!Program.Store)
            return Process.Start(p);
        Program.Try(() => AllowSetForegroundWindow(-1)); // the game may come to the front
        var helper = Create("\"" + Updater.ExePath + "\" " + Flag + " " + Pack(p, whole), p.UseShellExecute ? null : Block(p));
        if (whole)
            return helper;
        using (helper)
        {
            helper.WaitForExit();
            int code = helper.ExitCode; // the new process's number, 0 when there's none (a link), or minus the error
            if (code < 0)
                throw new System.ComponentModel.Win32Exception(-code);
            if (code == 0)
                return null;
            try
            {
                return Process.GetProcessById(code);
            }
            catch (ArgumentException)
            {
                return null; // already over
            }
        }
    }

    // True when this copy was started only to start something else: exitCode is what it ends with
    public static bool GoBetween(string[] args, out int exitCode)
    {
        exitCode = 0;
        if (args.Length == 2 && (args[0] == MakeFlag || args[0] == SeenFlag))
        {
            exitCode = FilesAsked(args[0], args[1]);
            return true;
        }
        if (args.Length != 2 || args[0] != Flag)
            return false;
        try
        {
            bool whole;
            var p = Unpack(args[1], out whole);
            using (var x = Process.Start(p))
            {
                if (x != null && whole)
                {
                    x.WaitForExit();
                    exitCode = x.ExitCode;
                }
                else if (x != null)
                    exitCode = x.Id;
            }
        }
        catch (System.ComponentModel.Win32Exception x)
        {
            exitCode = -Math.Max(1, x.NativeErrorCode);
        }
        catch
        {
            exitCode = -2;
        }
        return true;
    }

    // ---------- files that must land where they say (Store edition) ----------
    // A NEW folder that a Store app makes straight under AppData (Roaming or Local) is kept by Windows in the app's private
    // storage, where no game and no other program sees it. Inside a folder that is really there, files land where they say.
    // So a folder that has to be real is made by the go-between, which runs outside the package, and afterwards the
    // go-between is asked whether the files are there. Nothing is taken on trust: what didn't arrive is said, and taken away.
    const string MakeFlag = "/outside-folders",
        SeenFlag = "/outside-seen";

    // Under AppData\Roaming or AppData\Local (LocalLow isn't fenced), in the Store edition
    public static bool Fenced(string path)
    {
        return Program.Store
            && FencedBy(
                path,
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            );
    }

    public static bool FencedBy(string path, params string[] roots)
    {
        if (string.IsNullOrEmpty(path))
            return false;
        string full;
        try
        {
            full = System.IO.Path.GetFullPath(path);
        }
        catch
        {
            return false;
        }
        foreach (var r in roots)
        {
            if (string.IsNullOrEmpty(r))
                continue;
            var root = r.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && full.Length > root.Length)
                return true;
        }
        return false;
    }

    // Makes these folders for real, before anything is written in them. Only asks the go-between for the ones that are
    // fenced and not there yet. False: it couldn't be asked (Landed then tells what didn't arrive)
    public static bool Real(params string[] folders)
    {
        if (!Program.Store)
            return true;
        var need = folders.Where(f => Fenced(f) && !System.IO.Directory.Exists(f)).ToArray();
        if (need.Length == 0)
            return true;
        try
        {
            return Batches(need).All(b => Ask(MakeFlag, b) == 0);
        }
        catch
        {
            return false;
        }
    }

    // After writing: are these files where they say, as a program outside Netbeast sees it? The ones that aren't are
    // taken away again (they'd be copies only Netbeast can see), and the first one is named in the error
    public static void Landed(System.Collections.Generic.IEnumerable<string> files)
    {
        if (!Program.Store)
            return;
        var mine = files.Where(Fenced).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (mine.Length == 0 || Batches(mine).All(b => Ask(SeenFlag, b) == 0))
            return;
        var lost = mine.Where(f => Ask(SeenFlag, new[] { f }) != 0).ToArray();
        foreach (var f in lost)
            Program.Try(() => System.IO.File.Delete(f));
        if (lost.Length > 0)
            throw new System.IO.IOException(
                "The Microsoft Store edition couldn't put this file where the game looks for it: "
                    + lost[0]
                    + ". Start the game once so its folder is there, then try again, or use the edition from GitHub."
            );
    }

    // Lists short enough for one command line each
    internal static System.Collections.Generic.List<string[]> Batches(string[] paths)
    {
        var all = new System.Collections.Generic.List<string[]>();
        var one = new System.Collections.Generic.List<string>();
        int size = 0;
        foreach (var p in paths)
        {
            if (one.Count > 0 && size + p.Length > 6000)
            {
                all.Add(one.ToArray());
                one.Clear();
                size = 0;
            }
            one.Add(p);
            size += p.Length + 1;
        }
        if (one.Count > 0)
            all.Add(one.ToArray());
        return all;
    }

    internal static string PackPaths(string[] paths)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\0", paths)));
    }

    internal static string[] UnpackPaths(string packed)
    {
        return Encoding.UTF8.GetString(Convert.FromBase64String(packed)).Split('\0').Where(x => x != "").ToArray();
    }

    static int Ask(string flag, string[] paths)
    {
        using (var helper = Create("\"" + Updater.ExePath + "\" " + flag + " " + PackPaths(paths), null))
        {
            helper.WaitForExit();
            return helper.ExitCode;
        }
    }

    // What the go-between does when asked: 0 for done (or all there), 3 for not all there, below zero for an error
    internal static int FilesAsked(string flag, string packed)
    {
        try
        {
            var paths = UnpackPaths(packed);
            if (flag == MakeFlag)
            {
                foreach (var p in paths)
                    System.IO.Directory.CreateDirectory(p);
                return 0;
            }
            return paths.All(System.IO.File.Exists) ? 0 : 3;
        }
        catch
        {
            return -2;
        }
    }

    internal static string Pack(ProcessStartInfo p, bool whole)
    {
        var parts = new[]
        {
            p.FileName,
            p.Arguments,
            p.WorkingDirectory,
            p.Verb,
            p.UseShellExecute ? "1" : "0",
            p.CreateNoWindow ? "1" : "0",
            ((int)p.WindowStyle).ToString(),
            whole ? "1" : "0",
        };
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\0", parts.Select(x => x ?? "").ToArray())));
    }

    internal static ProcessStartInfo Unpack(string packed, out bool whole)
    {
        var x = Encoding.UTF8.GetString(Convert.FromBase64String(packed)).Split('\0');
        whole = x[7] == "1";
        return new ProcessStartInfo(x[0], x[1])
        {
            WorkingDirectory = x[2],
            Verb = x[3],
            UseShellExecute = x[4] == "1",
            CreateNoWindow = x[5] == "1",
            WindowStyle = (ProcessWindowStyle)int.Parse(x[6]),
        };
    }

    // The environment as Windows wants it: sorted name=value pairs with a zero after each, and one more at the end
    internal static string Block(ProcessStartInfo p)
    {
        var l = p
            .EnvironmentVariables.Cast<DictionaryEntry>()
            .Select(e => e.Key + "=" + e.Value)
            .OrderBy(e => e, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return string.Join("\0", l) + "\0\0";
    }

    static Process Create(string command, string environment)
    {
        const int PolicyAttribute = 0x00020012; // PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY
        const int BreakAway = 1; // PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_ENABLE_PROCESS_TREE
        const uint ExtendedStartupInfo = 0x00080000,
            UnicodeEnvironment = 0x00000400;
        var size = IntPtr.Zero;
        InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size); // asks how much room the list needs
        IntPtr list = Marshal.AllocHGlobal(size),
            policy = Marshal.AllocHGlobal(4),
            env = environment == null ? IntPtr.Zero : Marshal.StringToHGlobalUni(environment);
        bool made = false;
        try
        {
            Marshal.WriteInt32(policy, BreakAway);
            made = InitializeProcThreadAttributeList(list, 1, 0, ref size);
            // never start anything inside the package by accident: without the policy, nothing starts and the error is shown
            if (!made || !UpdateProcThreadAttribute(list, 0, (IntPtr)PolicyAttribute, policy, (IntPtr)4, IntPtr.Zero, IntPtr.Zero))
                throw new System.ComponentModel.Win32Exception();
            var si = new StartupInfoEx { List = list };
            si.Info.cb = Marshal.SizeOf(typeof(StartupInfoEx));
            si.Info.dwFlags = 0x80; // no busy pointer for the go-between
            ProcessInformation pi;
            if (
                !CreateProcess(
                    null,
                    new StringBuilder(command),
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    ExtendedStartupInfo | UnicodeEnvironment,
                    env,
                    null,
                    ref si,
                    out pi
                )
            )
                throw new System.ComponentModel.Win32Exception();
            try
            {
                var p = Process.GetProcessById(pi.dwProcessId);
                GC.KeepAlive(p.Handle); // hold on to it, so its exit code can still be read after it ends
                return p;
            }
            finally
            {
                CloseHandle(pi.hThread);
                CloseHandle(pi.hProcess);
            }
        }
        finally
        {
            if (made)
                DeleteProcThreadAttributeList(list);
            Marshal.FreeHGlobal(list);
            Marshal.FreeHGlobal(policy);
            if (env != IntPtr.Zero)
                Marshal.FreeHGlobal(env);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfo
    {
        public int cb;
        public IntPtr lpReserved,
            lpDesktop,
            lpTitle;
        public int dwX,
            dwY,
            dwXSize,
            dwYSize,
            dwXCountChars,
            dwYCountChars,
            dwFillAttribute,
            dwFlags;
        public short wShowWindow,
            cbReserved2;
        public IntPtr lpReserved2,
            hStdInput,
            hStdOutput,
            hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfoEx
    {
        public StartupInfo Info;
        public IntPtr List;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation
    {
        public IntPtr hProcess,
            hThread;
        public int dwProcessId,
            dwThreadId;
    }

    [DllImport("kernel32", SetLastError = true)]
    static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);

    [DllImport("kernel32", SetLastError = true)]
    static extern bool UpdateProcThreadAttribute(
        IntPtr list,
        uint flags,
        IntPtr attribute,
        IntPtr value,
        IntPtr size,
        IntPtr previous,
        IntPtr returned
    );

    [DllImport("kernel32")]
    static extern void DeleteProcThreadAttributeList(IntPtr list);

    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateProcessW")]
    static extern bool CreateProcess(
        string app,
        StringBuilder command,
        IntPtr processSecurity,
        IntPtr threadSecurity,
        bool inherit,
        uint flags,
        IntPtr environment,
        string folder,
        ref StartupInfoEx info,
        out ProcessInformation made
    );

    [DllImport("kernel32")]
    static extern bool CloseHandle(IntPtr h);

    [DllImport("user32")]
    static extern bool AllowSetForegroundWindow(int process);
}

// "Start with Windows" for the Store edition: a start-up task declared in the package (AppxManifest.xml), which Windows lists in
// its own Startup settings. Windows' newer parts are reached by name, so nothing more is needed to build Netbeast.
static class StoreStartup
{
    const string TaskId = "NetbeastStartup"; // the same as in AppxManifest.xml

    // Windows' StartupTaskState: 0 off, 1 turned off by the person in Windows, 2 on, 3 blocked by a policy, 4 on by a policy
    public static int State()
    {
        try
        {
            return Read(Task());
        }
        catch
        {
            return 0;
        }
    }

    public static void Set(bool on)
    {
        Program.Try(() =>
        {
            var task = Task();
            if (on)
                Wait(task.GetType().GetMethod("RequestEnableAsync").Invoke(task, null), Find("Windows.ApplicationModel.StartupTaskState"));
            else
                task.GetType().GetMethod("Disable").Invoke(task, null);
        });
    }

    static int Read(object task)
    {
        return Convert.ToInt32(task.GetType().GetProperty("State").GetValue(task, null));
    }

    static Type Find(string name)
    {
        return Type.GetType(name + ", Windows.ApplicationModel, ContentType=WindowsRuntime", true);
    }

    static object Task()
    {
        var type = Find("Windows.ApplicationModel.StartupTask");
        return Wait(type.GetMethod("GetAsync").Invoke(null, new object[] { TaskId }), type);
    }

    // Waits for one of Windows' own asynchronous answers (at most 5 seconds)
    static object Wait(object operation, Type result)
    {
        var ext = System
            .Reflection.Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089")
            .GetType("System.WindowsRuntimeSystemExtensions", true);
        var asTask = ext.GetMethods()
            .First(m =>
                m.Name == "AsTask"
                && m.IsGenericMethodDefinition
                && m.GetGenericArguments().Length == 1
                && m.GetParameters().Length == 1
                && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1"
            )
            .MakeGenericMethod(result);
        var task = (System.Threading.Tasks.Task)asTask.Invoke(null, new[] { operation });
        if (!task.Wait(5000))
            throw new TimeoutException();
        return task.GetType().GetProperty("Result").GetValue(task, null);
    }
}
