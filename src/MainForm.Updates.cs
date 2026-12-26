// Netbeast - the main window: updating Netbeast itself
using System;
using System.Linq;
using System.Windows.Forms;

partial class MainForm
{
    // ---------- updates: a green "Update to x.y" button appears in the top bar when GitHub has a newer version ----------
    Button updateButton;

    Panel updateHolder;

    Updater.Release update;

    bool updating;

    void ShowUpdate(Updater.Release r)
    {
        bool isNew = update == null || update.Version != r.Version;
        update = r;
        if (updating)
            return;
        updateButton.Text = "\u2B06  Update to " + r.Version;
        updateHolder.Visible = true;
        tips.SetToolTip(updateButton, "Netbeast " + r.Version + " is out \u2014 click to download and install it");
        if (isNew)
            PopUpUpdate();
    }

    // The pop-up: asks once per new version. "Later" leaves the green button in the top bar.
    void PopUpUpdate()
    {
        if (!Visible || WindowState == FormWindowState.Minimized)
        { // in the tray or minimized: pop up when the window is back
            tray.ShowBalloonTip(
                6000,
                "Update available",
                "Netbeast " + update.Version + " is ready. Open Netbeast to install it.",
                ToolTipIcon.Info
            );
            EventHandler later = null;
            later = delegate
            {
                if (!Visible || WindowState == FormWindowState.Minimized)
                    return;
                VisibleChanged -= later;
                Resize -= later;
                BeginInvoke((Action)PopUpUpdate);
            };
            VisibleChanged += later;
            Resize += later;
            return;
        }
        if (updating || OwnedForms.Any(o => o is UpdatePopup))
            return;
        if (UpdatePopup.Ask(this, update.Version))
            InstallUpdate();
    }

    void InstallUpdate()
    {
        if (update == null || updating)
            return;
        updating = true;
        updateButton.Text = "Downloading\u2026";
        Updater.Download(
            update,
            pct => updateButton.Text = "Downloading " + Math.Max(0, pct) + "%",
            (error, file) =>
            {
                string problem = null;
                if (error != null)
                    problem = "The download failed: " + error.Message;
                else
                {
                    updateButton.Text = "Installing\u2026";
                    try
                    {
                        Updater.Install(file);
                        return;
                    }
                    catch (Exception x)
                    {
                        problem =
                            "Couldn't install the update: "
                            + x.Message
                            + (Program.Linux ? "" : "\n\nTry moving Netbeast to a folder like C:\\Netbeast.");
                    }
                }
                updating = false;
                updateButton.Text = "\u2B06  Update to " + update.Version;
                MessageBox.Show(this, problem, "Netbeast update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        );
    }
}
