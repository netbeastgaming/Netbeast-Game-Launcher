// Netbeast - the pop-ups about its own versions: "a new version is available", and after an update "see what's new"
using System.Drawing;
using System.Windows.Forms;

class UpdatePopup : Form
{
    // title, text: what it says. yes, no: its two buttons
    UpdatePopup(string title, string text, string yes, string no)
    {
        Text = "Netbeast update";
        ClientSize = new Size(440, 196);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        Controls.Add(
            new Label
            {
                Text = "\u2B06",
                Location = new Point(24, 22),
                Size = new Size(44, 44),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(46, 160, 90),
                Font = Theme.Font(18, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text = title,
                UseMnemonic = false,
                Location = new Point(84, 22),
                AutoSize = true,
                Font = Theme.Font(14, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text = text,
                UseMnemonic = false,
                Location = new Point(84, 56),
                Size = new Size(332, 60),
                ForeColor = Color.Gainsboro,
            }
        );
        var now = Theme.FlatButton(yes, 130, 38);
        now.TextAlign = ContentAlignment.MiddleCenter;
        now.Padding = Padding.Empty;
        now.Font = Theme.Font(10, FontStyle.Bold);
        now.BackColor = Color.FromArgb(46, 160, 90);
        now.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 190, 110);
        now.Location = new Point(440 - 24 - 130 - 10 - 100, 134);
        now.DialogResult = DialogResult.OK;
        var later = Theme.FlatButton(no, 100, 38);
        later.TextAlign = ContentAlignment.MiddleCenter;
        later.Padding = Padding.Empty;
        later.BackColor = Theme.PanelHi;
        later.Location = new Point(440 - 24 - 100, 134);
        later.DialogResult = DialogResult.Cancel;
        Controls.Add(now);
        Controls.Add(later);
        AcceptButton = now;
        CancelButton = later;
    }

    public static bool Ask(IWin32Window owner, string version)
    {
        using (
            var f = new UpdatePopup(
                "Netbeast " + version + " is available",
                "You have version "
                    + Program.Version
                    + ". Update now? It downloads in the background and Netbeast restarts on its own when it's done.",
                "Update now",
                "Later"
            )
        )
            return f.ShowDialog(owner) == DialogResult.OK;
    }

    // ---------- after an update: one look at what changed ----------
    public static string ReleasePage(string version)
    {
        return "https://github.com/netbeastgaming/Netbeast-Game-Launcher/releases/tag/V" + version;
    }

    // Is this the first start of a newer version than the last one that ran here? Never on the very first start of all.
    // An install from before Netbeast kept track (nothing seen) was updated to get here
    internal static bool IsNewer(string seen, string now, bool firstRun)
    {
        System.Version a,
            b;
        if (firstRun || !System.Version.TryParse(now, out b))
            return false;
        if (string.IsNullOrEmpty(seen))
            return true;
        return System.Version.TryParse(seen, out a) && b > a;
    }

    // Called once the main window is on screen. Says it once per version, and opens the release page if you want to read it
    public static void AfterUpdate(IWin32Window owner)
    {
        bool show = IsNewer(Settings.SeenVersion, Program.Version, Program.FirstRun);
        if (Settings.SeenVersion != Program.Version)
        {
            Settings.SeenVersion = Program.Version;
            Settings.Save();
        }
        if (!show)
            return;
        bool read;
        using (
            var f = new UpdatePopup(
                "Netbeast was updated",
                "You now have version " + Program.Version + ". Want to see what changed? The release page opens in your browser.",
                "What\u2019s new",
                "Close"
            )
        )
            read = f.ShowDialog(owner) == DialogResult.OK;
        if (read)
            Program.Try(() => Program.Open(ReleasePage(Program.Version)));
    }
}
