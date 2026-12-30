// Netbeast - the Sensor Helper add-on: real CPU temperature and game FPS for the Microsoft Store edition.
// The Store doesn't allow an app to carry a driver or ask for administrator rights, so the Store edition leaves the helper out.
// This is that same helper as a download of its own: this very program under another file name (Netbeast-Sensor-Helper.exe).
// Run once, it copies itself to Program Files and sets up what Settings > Performance sets up in the ordinary edition:
// the PawnIO driver and a sign-in task. The Store edition then reads the helper's numbers like the ordinary edition does.
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

static class SensorAddOn
{
    public const string FileName = "Netbeast-Sensor-Helper.exe";
    public const string Link = "https://github.com/netbeastgaming/Netbeast-Game-Launcher/releases/latest/download/" + FileName;
    public const string Why =
        "Windows doesn't share CPU temperature or game FPS with apps, and an app from the Microsoft Store may not read them itself. The Netbeast Sensor Helper, a small free add-on from Netbeast's GitHub page, does: download it, run it once (Windows asks permission), then come back here.";
    public const string Ask = "The Sensor Helper's download has opened in your browser. Run it once, then come back here.";

    // Is this program running as the add-on (by its file name)?
    public static bool IsThis
    {
        get { return !Program.Linux && NameIs(Updater.ExePath); }
    }

    public static bool NameIs(string path)
    {
        var name = string.IsNullOrEmpty(path) ? "" : path.Substring(path.LastIndexOfAny(new[] { '\\', '/' }) + 1);
        return name.StartsWith("Netbeast-Sensor-Helper", StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    // Where the add-on lives once it's installed
    public static string Home
    {
        get { return HomeIn(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)); }
    }

    public static string HomeIn(string programFiles)
    {
        return Path.Combine(programFiles, "Netbeast Sensor Add-on", FileName);
    }

    // The Store edition without the add-on: Settings offers the download
    public static bool Missing
    {
        get { return Program.Store && !File.Exists(Home); }
    }

    // Copies this program to its home (administrator rights), so the sign-in task doesn't point into a Downloads folder.
    // An older copy that's in use stays as it is
    public static string Settle()
    {
        var me = Updater.ExePath;
        if (string.Equals(Path.GetFullPath(me), Path.GetFullPath(Home), StringComparison.OrdinalIgnoreCase))
            return Home;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Home));
            File.Copy(me, Home, true);
        }
        catch (IOException)
        {
            if (!File.Exists(Home))
                throw;
        }
        return Home;
    }

    // After the helper was turned off: the copy goes too, unless it's the one running
    public static void Unsettle()
    {
        if (string.Equals(Path.GetFullPath(Updater.ExePath), Path.GetFullPath(Home), StringComparison.OrdinalIgnoreCase))
            return;
        Program.Try(() => File.Delete(Home));
        Program.Try(() => Directory.Delete(Path.GetDirectoryName(Home)));
    }

    // Started by a double click: a small window to install or remove it
    public static void Show()
    {
        Application.EnableVisualStyles();
        Themes.Apply();
        var f = new Form
        {
            Text = "Netbeast Sensor Helper",
            ClientSize = new Size(520, 250),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen,
            BackColor = Theme.Bg,
            ForeColor = Color.White,
            Font = Theme.Font(10),
        };
        Program.Try(() => f.Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Lang.Begin(); // in the language Windows is set to
        Lang.Hook(f);
        Func<string, int, int, Color, Label> say = (text, y, tall, color) =>
        {
            var l = new Label
            {
                Text = text,
                Location = new Point(20, y),
                Size = new Size(480, tall),
                ForeColor = color,
                Font = Theme.Font(9.5f),
                UseMnemonic = false,
            };
            f.Controls.Add(l);
            return l;
        };
        say(
            "Gives Netbeast from the Microsoft Store real CPU temperature and game FPS. It installs the free, signed PawnIO driver (by namazso, GPL-2.0) and a task that starts the helper when you sign in. The helper only runs while Netbeast is open.",
            16,
            84,
            Color.Gainsboro
        );
        var state = say("", 106, 44, Theme.Dim);
        Func<string, int, Button> button = (text, x) =>
        {
            var b = Theme.FlatButton(text, 150, 36);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.Location = new Point(x, 190);
            f.Controls.Add(b);
            return b;
        };
        var install = button("Install", 20);
        install.BackColor = Theme.Accent;
        var remove = button("Remove", 180);
        remove.BackColor = Theme.PanelHi;
        var close = button("Close", 350);
        close.BackColor = Theme.PanelHi;
        close.Click += delegate
        {
            f.Close();
        };
        Action show = () =>
        {
            bool on = Sensor.IsSetUp;
            state.Text = on ? "Installed. Open Netbeast: the temperature and FPS show there." : "Not installed yet.";
            install.Text = on ? "Install again" : "Install";
            remove.Enabled = on;
        };
        Action<string, string> run = (arg, done) =>
        {
            install.Enabled = remove.Enabled = false;
            state.Text = "Waiting for permission\u2026";
            Application.DoEvents();
            string message = done;
            try
            {
                int code = Sensor.Elevated(arg);
                if (code != 0)
                    message = Lang.T("It didn't finish. Please try again.") + " (" + code + ")";
            }
            catch (System.ComponentModel.Win32Exception x)
            {
                message = x.NativeErrorCode == 1223 ? "Permission wasn't given, so nothing was changed." : x.Message;
            }
            catch (Exception x)
            {
                message = x.Message;
            }
            install.Enabled = true;
            show();
            if (message != null)
                state.Text = message;
        };
        install.Click += delegate
        {
            run("/setupsensor", null);
        };
        remove.Click += delegate
        {
            run("/remove-sensor", "Removed.");
        };
        show();
        Application.Run(f);
    }
}
