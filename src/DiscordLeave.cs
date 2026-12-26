// Netbeast - leaving Discord: one question for both sign-ins (your status, and Discord inside Netbeast), so neither has to be undone separately.
using System.Drawing;
using System.Windows.Forms;

class DiscordLeave : Form
{
    int picked; // 1: only what was asked for, 2: everything

    DiscordLeave(string only, string onlyMeans)
    {
        Text = "Discord";
        ClientSize = new Size(440, 226);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(9.5f);
        Native.BlackTitleBar(this);
        Controls.Add(
            new Label
            {
                Text = "What would you like to stop?",
                Font = Theme.Font(12, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(18, 16),
            }
        );
        Option(1, 52, only, onlyMeans, Theme.PanelHi);
        Option(2, 114, "Sign out of Discord completely", "Stops showing your games, and signs you out in Netbeast.", Theme.PanelHi);
        var no = Theme.FlatButton("Cancel", 100, 32);
        no.TextAlign = ContentAlignment.MiddleCenter;
        no.Padding = Padding.Empty;
        no.Location = new Point(322, 180);
        no.BackColor = Theme.Panel;
        no.DialogResult = DialogResult.Cancel;
        Controls.Add(no);
        CancelButton = no;
        ActiveControl = no;
    }

    void Option(int n, int y, string title, string means, Color back)
    {
        var b = Theme.FlatButton(title + "\n" + means, 404, 54);
        b.Location = new Point(18, y);
        b.BackColor = back;
        b.TextAlign = ContentAlignment.MiddleLeft;
        b.Padding = new Padding(10, 0, 6, 0);
        b.Font = Theme.Font(9);
        b.UseMnemonic = false;
        b.Click += delegate
        {
            picked = n;
            DialogResult = DialogResult.OK;
        };
        Controls.Add(b);
    }

    static int Ask(IWin32Window owner, string only, string means)
    {
        using (var f = new DiscordLeave(only, means))
            return f.ShowDialog(owner) == DialogResult.OK ? f.picked : 0;
    }

    // "Unlink" in Settings
    public static void Unlink(IWin32Window owner)
    {
        int n = DiscordChat.UsedBefore ? Ask(owner, "Just stop showing my games", "You stay signed in to Discord inside Netbeast.") : 1;
        if (n > 0)
            DiscordLink.Unlink();
        if (n == 2)
            DiscordChat.SignOut(owner);
    }

    // "Sign out" on the Discord button
    public static void SignOut(IWin32Window owner)
    {
        int n =
            DiscordLink.Linked ? Ask(owner, "Just sign out of Discord inside Netbeast", "Your profile still shows the games you play.")
            : MessageBox.Show(
                owner,
                "Sign out of Discord in Netbeast? You'll need to sign in again next time.",
                "Discord",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question
            ) == DialogResult.OK
                ? 1
            : 0;
        if (n == 2)
            DiscordLink.Unlink();
        if (n > 0)
            DiscordChat.SignOut(owner);
    }
}
