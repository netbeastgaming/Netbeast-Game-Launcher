// Netbeast's tests: the small part they all share. How to run them is in tests/README.md
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

static class Check
{
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
    static int good,
        bad;

    // Each group runs in a Netbeast of its own, so one can't disturb the next. The ones marked "linux" use shell scripts or tests/servers
    static readonly Dictionary<string, Action> groups = new Dictionary<string, Action>
    {
        { "rules", RuleTests.Run },
        { "languages", LanguageTests.Run },
        { "themes", ThemeTests.Run },
        { "parts", PartTests.Run },
        { "store links", StoreLinkTests.Run },
        { "store page", StorePageTests.Run },
        { "docked windows", DockTests.Run },
        { "main window", MainWindowTests.Run },
        { "memory", MemoryTests.Run },
        { "store edition", StoreEditionTests.Run },
        { "add-ons (linux)", AddOnTests.Run },
        { "gog saves (linux)", GogSaveTests.Run },
        { "amazon installs (linux)", AmazonTests.Run },
    };

    public static void That(string what, bool ok)
    {
        if (ok)
            good++;
        else
            bad++;
        Console.WriteLine((ok ? "  ok   " : "  BAD  ") + what);
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "/group")
            return One(args[1]);
        int failed = 0,
            checks = 0;
        foreach (var name in groups.Keys)
        {
            if (args.Length > 0 && !args.Any(a => name.Contains(a)))
                continue;
            Console.WriteLine(name);
            if (!Program.Linux && name.EndsWith("(linux)"))
            {
                Console.WriteLine("  left out on Windows");
                continue;
            }
            var exe = Assembly.GetEntryAssembly().Location;
            var ask = "/group \"" + name + "\"";
            var p = Process.Start(
                new ProcessStartInfo(Program.OnMono ? "mono" : exe, Program.OnMono ? "\"" + exe + "\" " + ask : ask)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                }
            );
            p.OutputDataReceived += (o, e) =>
            {
                if (e.Data == null)
                    return;
                Console.WriteLine(e.Data);
                if (e.Data.StartsWith("  ok") || e.Data.StartsWith("  BAD"))
                    checks++;
            };
            p.BeginOutputReadLine();
            if (!p.WaitForExit(240000))
            {
                Program.Try(p.Kill);
                Console.WriteLine("  BAD  still busy after 4 minutes");
                failed++;
                continue;
            }
            p.WaitForExit(); // and the last lines
            if (p.ExitCode != 0)
                failed++;
        }
        Console.WriteLine();
        Console.WriteLine(checks + " checks, " + (failed == 0 ? "all fine" : failed + " group(s) with something wrong"));
        return failed == 0 && checks > 0 ? 0 : 1;
    }

    static int One(string name)
    {
        // An empty folder of its own: a test never reads or changes your Netbeast's settings
        var dir = Path.Combine(Path.GetTempPath(), "netbeast-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Set(typeof(Program), "DataDir", dir);
        return Go(name, dir);
    }

    // Apart from One, so nothing of Netbeast is touched before the folder is set
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Go(string name, string dir)
    {
        if (Program.DataDir != dir || !((string)Get(typeof(Settings), "file")).StartsWith(dir))
        {
            Console.WriteLine("  BAD  the tests need a folder of their own");
            Environment.Exit(1);
        }
        Settings.AutoClose = Settings.CheckUpdates = Settings.HolidayThemes = Settings.AutoBackup = false;
        Settings.DefenderAsked = true;
        int code;
        try
        {
            groups[name]();
            code = bad == 0 && good > 0 ? 0 : 1;
        }
        catch (Exception x)
        {
            Console.WriteLine("  BAD  stopped: " + (x is TargetInvocationException ? x.InnerException : x));
            code = 1;
        }
        Console.Out.Flush();
        Program.Try(() => Directory.Delete(dir, true));
        Environment.Exit(code);
        return code;
    }

    // Shows what Windows would show, also when the tests run on Linux
    public static void AsWindows()
    {
        Set(typeof(Program), "Linux", false);
    }

    public static void Wait(int ms)
    {
        var from = Environment.TickCount;
        while (Environment.TickCount - from < ms)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    public static bool Until(Func<bool> done, int seconds)
    {
        for (int i = 0; i < seconds * 20; i++)
        {
            if (done())
                return true;
            Thread.Sleep(50);
        }
        return false;
    }

    public static object Get(object from, string name)
    {
        var type = from as Type ?? from.GetType();
        return type.GetField(name, Any).GetValue(from is Type ? null : from);
    }

    public static void Set(object on, string name, object value)
    {
        var type = on as Type ?? on.GetType();
        type.GetField(name, Any).SetValue(on is Type ? null : on, value);
    }

    public static object Call(object on, string name, params object[] args)
    {
        var type = on as Type ?? on.GetType();
        return type.GetMethod(name, Any).Invoke(on is Type ? null : on, args);
    }

    // A window with its constructor's arguments (none: every argument is left empty)
    public static Form Window(Type type, params object[] args)
    {
        var make = type.GetConstructors(Any).First(c => !c.IsStatic && (args.Length == 0 || c.GetParameters().Length == args.Length));
        return (Form)make.Invoke(args.Length == 0 ? new object[make.GetParameters().Length] : args);
    }

    public static IEnumerable<Control> Inside(Control c)
    {
        return c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Inside(x)));
    }
}
