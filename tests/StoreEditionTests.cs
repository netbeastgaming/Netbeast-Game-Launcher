// The Microsoft Store edition: starting things outside the package (src/Outside.cs)
using System;
using System.Diagnostics;
using System.Linq;

static class StoreEditionTests
{
    static string Root(string name)
    {
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AppData", name));
    }

    static int Hand(ProcessStartInfo p, bool whole)
    {
        int code;
        if (!Outside.GoBetween(new[] { "/outside", Outside.Pack(p, whole) }, out code))
            throw new Exception("not taken");
        return code;
    }

    static ProcessStartInfo Tool(string command)
    {
        return Program.Linux
            ? new ProcessStartInfo("sh", "-c \"" + command + "\"") { UseShellExecute = false }
            : new ProcessStartInfo("cmd.exe", "/c " + command) { UseShellExecute = false, CreateNoWindow = true };
    }

    public static void Run()
    {
        Check.That("the ordinary edition isn't the Store one", !Program.Store);
        var p = new ProcessStartInfo("C:\\Games\\\u00DCn\u00EF \"q\"\\a b.exe", "-x \"one two\" %20 & | \u00FC")
        {
            WorkingDirectory = "C:\\Games\\\u00E9",
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Minimized,
        };
        bool whole;
        var q = Outside.Unpack(Outside.Pack(p, true), out whole);
        Check.That(
            "name, arguments and folder arrive as they were",
            q.FileName == p.FileName
                && q.Arguments == p.Arguments
                && q.WorkingDirectory == p.WorkingDirectory
                && q.WindowStyle == p.WindowStyle
                && whole
        );
        Check.That("safe on a command line", Outside.Pack(p, true).All(c => char.IsLetterOrDigit(c) || "+/=".IndexOf(c) >= 0));
        int code;
        Check.That(
            "Netbeast's other arguments pass by",
            !Outside.GoBetween(new[] { "/tray" }, out code) && !Outside.GoBetween(new string[0], out code)
        );
        Check.That(
            "AppData's Roaming and Local are fenced, and a folder deep inside one",
            Outside.FencedBy(System.IO.Path.Combine(Root("Roaming"), "Game", "save.dat"), Root("Roaming"), Root("Local"))
                && Outside.FencedBy(System.IO.Path.Combine(Root("Local"), "X"), Root("Roaming"), Root("Local"))
        );
        Check.That(
            "Documents, LocalLow and the roots themselves are not",
            !Outside.FencedBy(Root("LocalLow") + System.IO.Path.DirectorySeparatorChar + "Game", Root("Roaming"), Root("Local"))
                && !Outside.FencedBy(Root("Roaming"), Root("Roaming"), Root("Local"))
                && !Outside.FencedBy(Root("Roamingx") + System.IO.Path.DirectorySeparatorChar + "y", Root("Roaming"), Root("Local"))
                && !Outside.FencedBy("", Root("Roaming"))
        );
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nb-fence-" + Guid.NewGuid().ToString("N"));
        var deep = System.IO.Path.Combine(dir, "a b", "c");
        var names = new[] { deep, System.IO.Path.Combine(dir, "d\u00E9j\u00E0") };
        Check.That(
            "paths go over a command line and come back, spaces and accents too",
            Outside.UnpackPaths(Outside.PackPaths(names)).SequenceEqual(names)
                && Outside.PackPaths(names).All(c => char.IsLetterOrDigit(c) || "+/=".IndexOf(c) >= 0)
        );
        Check.That(
            "asked to make folders, the go-between makes them",
            Outside.GoBetween(new[] { "/outside-folders", Outside.PackPaths(names) }, out code)
                && code == 0
                && names.All(System.IO.Directory.Exists)
        );
        var file = System.IO.Path.Combine(deep, "save.dat");
        Check.That(
            "asked whether a file is there, it says no before",
            Outside.GoBetween(new[] { "/outside-seen", Outside.PackPaths(new[] { file }) }, out code) && code == 3
        );
        System.IO.File.WriteAllText(file, "x");
        Check.That(
            "and yes after it's written",
            Outside.GoBetween(new[] { "/outside-seen", Outside.PackPaths(new[] { file }) }, out code) && code == 0
        );
        Check.That(
            "many long paths are split over several command lines, none lost",
            Outside.Batches(Enumerable.Range(0, 300).Select(i => new string('p', 100) + i).ToArray()).Count > 1
                && Outside.Batches(Enumerable.Range(0, 300).Select(i => new string('p', 100) + i).ToArray()).Sum(b => b.Length) == 300
        );
        Check.That(
            "the ordinary edition asks nobody: nothing is fenced",
            !Outside.Fenced(Root("Roaming") + System.IO.Path.DirectorySeparatorChar + "x") && Outside.Real(deep)
        );
        System.IO.Directory.Delete(dir, true);
        Check.That(
            "this program is the Sensor Helper add-on by its file name only, a numbered download too",
            SensorAddOn.NameIs(@"C:\Users\a\Downloads\Netbeast-Sensor-Helper.exe")
                && SensorAddOn.NameIs("/x/netbeast-sensor-helper (1).exe")
                && !SensorAddOn.NameIs(@"C:\Program Files\Netbeast\Netbeast.exe")
                && !SensorAddOn.NameIs("Netbeast-Setup.exe")
                && !SensorAddOn.NameIs("")
        );
        Check.That(
            "installed, the add-on lives in a folder of its own, not the one an old helper used",
            SensorAddOn.HomeIn("PF").Replace('\\', '/') == "PF/Netbeast Sensor Add-on/Netbeast-Sensor-Helper.exe"
                && SensorAddOn.Link.EndsWith("/releases/latest/download/" + SensorAddOn.FileName)
        );
        Check.That(
            "the ordinary edition offers the helper as before and never waits for an add-on",
            (Sensor.Offered == !Program.Linux) && !SensorAddOn.Missing
        );
        Check.That("the exit code comes back", Hand(Tool("exit 7"), true) == 7);
        Check.That(
            "a missing program gives its error",
            Hand(new ProcessStartInfo("no-such-game-here") { UseShellExecute = false }, false) == -2
        );
        Outside.GoBetween(new[] { "/outside", "junk!" }, out code);
        Check.That("junk gives an error", code == -2);
        var e = new ProcessStartInfo("x") { UseShellExecute = false };
        e.EnvironmentVariables["SteamAppId"] = "570";
        var block = Outside.Block(e);
        Check.That("the environment goes along", block.Contains("\0SteamAppId=570\0") && block.EndsWith("\0\0"));
        using (var x = Outside.Start(Tool("exit 3"), true))
        {
            x.WaitForExit();
            Check.That("the ordinary edition starts things directly", x.ExitCode == 3);
        }
    }
}
