// Netbeast - the main window: the streamer mode button, and asking to connect a platform again
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class MainForm
{
    Button streamBadge;

    string streamNote = "";

    string lastStreamerMsg = "";

    bool badgeShown;

    // ---------- a platform signed Netbeast out: ask to connect it again ----------
    readonly HashSet<string> toldLost = new HashSet<string>();

    bool askReconnect;

    ReconnectPrompt reconnectPrompt;

    void StreamChecked()
    {
        if (IsDisposed)
            return;
        ShowStreamBadge();
        if (!Settings.StreamerMode)
            return;
        var lost = StreamHealth.NeedReconnecting();
        toldLost.RemoveWhere(p => !lost.Contains(p));
        if (lost.All(p => toldLost.Contains(p)))
            return; // told once per run; the badge stays until it's fixed
        foreach (var p in lost)
            toldLost.Add(p);
        askReconnect = true;
        if (!CanAsk())
            Program.Try(
                () =>
                    tray.ShowBalloonTip(
                        8000,
                        StreamHealth.Names(lost) + (lost.Count == 1 ? " needs reconnecting" : " need reconnecting"),
                        "Your stream category won't change there until you connect again in Netbeast.",
                        ToolTipIcon.Warning
                    )
            );
        AskReconnect();
    }

    // never on top of a game, and only when Netbeast's window is there to be seen
    bool CanAsk()
    {
        return PlayTracker.Current == null && Visible && WindowState != FormWindowState.Minimized && CanFocus;
    } // CanFocus: false while a dialog of ours is open

    void AskReconnect()
    {
        var lost = StreamHealth.NeedReconnecting();
        if (lost.Count == 0 || !Settings.StreamerMode)
        {
            askReconnect = false;
            return;
        }
        if (!CanAsk())
            return; // asked again by the timer
        askReconnect = false;
        if (reconnectPrompt != null && !reconnectPrompt.IsDisposed)
            reconnectPrompt.Close();
        reconnectPrompt = new ReconnectPrompt(lost, () => Reconnect(lost[0]));
        reconnectPrompt.Location = new Point(Left + (Width - reconnectPrompt.Width) / 2, Top + 90);
        reconnectPrompt.Show(this);
    }

    void Reconnect(string platform)
    {
        SettingsWindow.NextPage = "Streaming";
        SettingsWindow.ReconnectOnOpen = platform;
        OpenSettings();
        StreamChecked();
    }

    void StreamerSwitched()
    {
        if (!Settings.StreamerMode)
        {
            streamNote = "";
            lastStreamerMsg = "";
        }
        ShowStreamBadge();
        OnAir.Tell(); // your town and friends' names come back, or are covered, straight away
        if (!Settings.StreamerMode && !scanning)
            ShowGames();
    }

    void ShowStreamBadge()
    {
        badgeShown = Settings.StreamerMode;
        var lost = Settings.StreamerMode ? StreamHealth.NeedReconnecting() : new List<string>();
        bool on = Settings.StreamerMode;
        streamBadge.Text = on ? "\u25CF  STREAMER MODE ON" : "\u25CB  STREAMER MODE OFF";
        streamBadge.Width = 180;
        streamBadge.BackColor = on ? Color.FromArgb(200, 30, 60) : Theme.Panel;
        streamBadge.ForeColor = on ? Color.White : Theme.Dim;
        streamBadge.FlatAppearance.MouseOverBackColor = Theme.Hover(streamBadge.BackColor);
        streamBadge.Visible = !Settings.Minimal && Parts.Shown("streaming");
        // the bottom bar's own row: always there while streamer mode is on
        if (!Settings.StreamerMode)
            monitor.SetStreams(null, null);
        else
            monitor.SetStreams(
                StreamState.Read(lastStreamerMsg, lost),
                StreamerMode.NothingConnected
                    ? "No platform connected yet \u2014 click to connect one"
                    : "On \u2014 your stream category follows your games"
            );
        tips.SetToolTip(
            streamBadge,
            on
                ? "Streamer mode is on: your stream category follows your games. Click to turn it off."
                    + (streamNote != "" ? "\n" + streamNote : "")
                : "Streamer mode is off. Click to turn it on."
        );
        FitViews();
    }
}
