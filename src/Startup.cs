// Netbeast - starting with Windows (or your Linux desktop)
using System;
using Microsoft.Win32;

// "Start with Windows" is a value in the current user's Run key
static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    // Task Manager's Startup tab turns entries off here without deleting them (first byte 3 = off)
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    static string Command()
    {
        return "\"" + Updater.ExePath + "\" /tray";
    }

    // Linux: a launcher file in ~/.config/autostart
    static string AutostartFile
    {
        get
        {
            return System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "autostart",
                "netbeast.desktop"
            );
        }
    }

    // The saved start-up command, or null when there's no entry
    static string Entry()
    {
        if (Program.Linux)
        {
            try
            {
                return System.IO.File.Exists(AutostartFile) ? System.IO.File.ReadAllText(AutostartFile) : null;
            }
            catch
            {
                return null;
            }
        }
        try
        {
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey))
                return run == null ? null : run.GetValue("Netbeast") as string;
        }
        catch
        {
            return null;
        }
    }

    static bool TurnedOffInTaskManager()
    {
        if (Program.Linux)
            return false;
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey))
            {
                var v = k == null ? null : k.GetValue("Netbeast") as byte[];
                return v != null && v.Length > 0 && (v[0] & 1) == 1;
            }
        }
        catch
        {
            return false;
        }
    }

    // Ticked whenever Netbeast is set to start with Windows, whichever copy of Netbeast the entry opens.
    // Netbeast never changes the entry by itself: only ticking or unticking "Start with Windows" writes it.
    public static bool IsOn()
    {
        if (Program.Store)
            return StoreStartup.State() == 2 || StoreStartup.State() == 4;
        return !string.IsNullOrEmpty(Entry()) && !TurnedOffInTaskManager();
    }

    // The entry opens a different copy of Netbeast (moved, renamed or downloaded again): that copy's path, else null
    public static string OtherCopy()
    {
        if (Program.Store)
            return null;
        var e = Entry();
        if (string.IsNullOrEmpty(e))
            return null;
        if (e.IndexOf(LinuxApp.File ?? Updater.ExePath, StringComparison.OrdinalIgnoreCase) >= 0)
            return null;
        if (Program.Linux)
            return "another copy";
        var m = System.Text.RegularExpressions.Regex.Match(e, "^\"([^\"]+)\"");
        return m.Success ? m.Groups[1].Value : e;
    }

    // Store edition: once it's turned off in Windows' own Startup settings, only the person can turn it on there again
    public static bool Blocked
    {
        get { return Program.Store && (StoreStartup.State() & 1) == 1; }
    }

    public static void Set(bool on)
    {
        if (Program.Store)
        {
            StoreStartup.Set(on);
            return;
        }
        if (Program.Linux)
        {
            Program.Try(() =>
            {
                if (!on)
                {
                    System.IO.File.Delete(AutostartFile);
                    return;
                }
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AutostartFile));
                System.IO.File.WriteAllText(
                    AutostartFile,
                    "[Desktop Entry]\nType=Application\nName=Netbeast\nExec="
                        + LinuxApp.Command
                        + " /tray\nIcon=netbeast\nX-GNOME-Autostart-enabled=true\n"
                );
            });
            return;
        }
        Program.Try(() =>
        {
            using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on)
                    run.SetValue("Netbeast", Command());
                else
                    run.DeleteValue("Netbeast", false);
            }
        });
        // clear Task Manager's on/off mark too, so a ticked box really starts Netbeast and an unticked one leaves nothing behind
        Program.Try(() =>
        {
            using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                if (k != null)
                    k.DeleteValue("Netbeast", false);
        });
    }
}
