// Netbeast - which launchers start together with Windows. Only looked up, never changed.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

static class LauncherStartup
{
    const string Base = @"Software\Microsoft\Windows\CurrentVersion\",
        Base32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\";

    public static List<string> List()
    {
        return LauncherCloser.Stores.Where(Starts).Select(Title).ToList();
    }

    // Set to start with Windows, and not switched off in Task Manager
    public static bool Starts(string store)
    {
        if (Program.Linux)
            return false;
        var exe = Path.GetFileName(StoreIcons.LauncherExe(store) ?? "");
        if (exe == "")
            return false;
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        foreach (var run in new[] { "Run", "Run32" })
            try
            {
                using (var k = root.OpenSubKey((run == "Run" ? Base : Base32) + "Run"))
                    if (k != null)
                        foreach (var n in k.GetValueNames())
                            if (Is(k.GetValue(n) as string, exe))
                                using (var a = root.OpenSubKey(Base + @"Explorer\StartupApproved\" + run))
                                {
                                    var b = a == null ? null : a.GetValue(n) as byte[];
                                    if (b == null || b.Length == 0 || (b[0] & 1) == 0)
                                        return true;
                                }
            }
            catch { }
        return false;
    }

    internal static bool Is(string command, string exe)
    {
        return command != null && Regex.IsMatch(command, "(^|[\\\\/\"])" + Regex.Escape(exe) + "(\"|\\s|$)", RegexOptions.IgnoreCase);
    }

    public static string Title(string store)
    {
        return store == "Epic" ? "Epic Games Launcher"
            : store == "EA" ? "EA app"
            : store == "Ubisoft" ? "Ubisoft Connect"
            : store == "Rockstar" ? "Rockstar Games Launcher"
            : store == "GOG" ? "GOG Galaxy"
            : store;
    }
}
