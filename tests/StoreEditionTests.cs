// The Microsoft Store edition: starting things outside the package (src/Outside.cs)
using System;
using System.Diagnostics;
using System.Linq;

static class StoreEditionTests
{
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
