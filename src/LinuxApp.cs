// Netbeast - its Linux file (an AppImage: one file with everything inside, nothing to install): starting itself again, and a place in the app menu.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class LinuxApp
{
    // The AppImage this copy runs from, or null (installed with install-linux.sh, or on Windows)
    public static string File
    {
        get
        {
            if (!Program.Linux)
                return null;
            var f = Environment.GetEnvironmentVariable("APPIMAGE");
            return
                !string.IsNullOrEmpty(f)
                && System.IO.File.Exists(f)
                && Updater.ExePath.StartsWith(Environment.GetEnvironmentVariable("APPDIR") ?? "\0")
                ? f
                : null;
        }
    }

    // What a menu or autostart entry runs
    public static string Command
    {
        get { return File != null ? "\"" + File + "\"" : "mono \"" + Updater.ExePath + "\""; }
    }

    // Starts another copy of Netbeast
    public static void Start(string exe, string args)
    {
        if (File != null)
            Process.Start(new ProcessStartInfo(File, args) { UseShellExecute = false });
        else
            Process.Start(new ProcessStartInfo("mono", "\"" + exe + "\" " + args) { UseShellExecute = false });
    }

    [DllImport("libfontconfig.so.1")]
    static extern IntPtr FcConfigGetCurrent();

    [DllImport("libfontconfig.so.1")]
    static extern int FcConfigAppFontAddFile(IntPtr config, string file);

    [DllImport("libc")]
    static extern int unsetenv(string name);

    // First thing at start: icons for systems without an emoji font, and AppRun's spare libraries are only for Netbeast, not for the games it starts
    public static void Begin()
    {
        if (!Program.Linux)
            return;
        if (Environment.GetEnvironmentVariable("NETBEAST_SPARES") != null)
            foreach (var v in new[] { "LD_LIBRARY_PATH", "NETBEAST_SPARES" })
            {
                Environment.SetEnvironmentVariable(v, null);
                Program.Try(() => unsetenv(v));
            }
        var app = Environment.GetEnvironmentVariable("APPDIR");
        if (string.IsNullOrEmpty(app))
            return;
        var fonts = Path.Combine(app, "usr/share/netbeast/fonts");
        Program.Try(() =>
        {
            if (Directory.Exists(fonts))
                foreach (var f in Directory.GetFiles(fonts, "*.ttf"))
                    FcConfigAppFontAddFile(FcConfigGetCurrent(), f);
        });
    }

    static string Share
    {
        get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
    }
    static string Entry
    {
        get { return Path.Combine(Share, "applications", "netbeast.desktop"); }
    }
    static string Asked
    {
        get { return Path.Combine(Program.DataDir, "app-menu.txt"); }
    }
    const string Mine = "X-Netbeast-AppImage=true";

    static void Write()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Entry));
        var icon = Path.Combine(Share, "icons/hicolor/256x256/apps/netbeast.png");
        Program.Try(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(icon));
            using (var s = typeof(LinuxApp).Assembly.GetManifestResourceStream("netbeast-logo.png"))
            using (var f = System.IO.File.Create(icon))
                s.CopyTo(f);
        });
        System.IO.File.WriteAllText(
            Entry,
            "[Desktop Entry]\nType=Application\nName=Netbeast\nComment=All your games, one hub\nExec="
                + Command
                + "\nIcon=netbeast\nCategories=Game;\nTerminal=false\nStartupWMClass=Netbeast.exe\n"
                + Mine
                + "\n"
        );
    }

    public static void AddToMenu(IWin32Window owner)
    {
        if (!Program.Try2(Write))
            MessageBox.Show(owner, "Netbeast couldn\u2019t write the menu entry in " + Path.GetDirectoryName(Entry) + ".", "Netbeast");
    }

    // Asked once. After that the entry follows the file when it's moved
    public static void Menu(IWin32Window owner)
    {
        if (File == null)
            return;
        Program.Try(() =>
        {
            var now = System.IO.File.Exists(Entry) ? System.IO.File.ReadAllText(Entry) : "";
            if (now.Contains(Mine))
            {
                if (!now.Contains("Exec=" + Command + "\n"))
                    Write();
                return;
            }
            if (System.IO.File.Exists(Asked))
                return;
            System.IO.File.WriteAllText(Asked, "asked\n");
            if (Settings.FirstRun)
                return; // it's one of the steps in the welcome window
            if (
                MessageBox.Show(
                    owner,
                    "Add Netbeast to your app menu?\n\nIt keeps running from the file you just opened, so put that file somewhere you want it to stay.",
                    "Netbeast",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question
                ) == DialogResult.Yes
            )
                Write();
        });
    }
}
