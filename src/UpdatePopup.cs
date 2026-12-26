// Netbeast - the "a new version is available" pop-up
using System.Drawing;
using System.Windows.Forms;

// "A new version is available" pop-up
class UpdatePopup : Form
{
    UpdatePopup(string version)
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
                Text = "Netbeast " + version + " is available",
                UseMnemonic = false,
                Location = new Point(84, 22),
                AutoSize = true,
                Font = Theme.Font(14, FontStyle.Bold),
            }
        );
        Controls.Add(
            new Label
            {
                Text =
                    "You have version "
                    + Program.Version
                    + ". Update now? It downloads in the background and Netbeast restarts on its own when it's done.",
                UseMnemonic = false,
                Location = new Point(84, 56),
                Size = new Size(332, 60),
                ForeColor = Color.Gainsboro,
            }
        );
        var now = Theme.FlatButton("Update now", 130, 38);
        now.TextAlign = ContentAlignment.MiddleCenter;
        now.Padding = Padding.Empty;
        now.Font = Theme.Font(10, FontStyle.Bold);
        now.BackColor = Color.FromArgb(46, 160, 90);
        now.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 190, 110);
        now.Location = new Point(440 - 24 - 130 - 10 - 100, 134);
        now.DialogResult = DialogResult.OK;
        var later = Theme.FlatButton("Later", 100, 38);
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
        using (var f = new UpdatePopup(version))
            return f.ShowDialog(owner) == DialogResult.OK;
    }
}
