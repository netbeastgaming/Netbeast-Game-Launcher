// Netbeast - the main window: voice commands
using System;
using System.Linq;
using System.Windows.Forms;

partial class MainForm
{
    bool voiceWakeWas;

    // ---------- voice commands: "Netbeast, open <game>" / "Netbeast, close the game" ----------
    void ApplyVoice(bool tellProblems)
    {
        if (Program.Linux || voiceButton == null)
            return;
        Action<Game> openNow = g =>
        {
            status.Text = "\uD83C\uDFA4 Opening " + g.Name + "\u2026";
            if (!Visible)
                Program.Try(() => tray.ShowBalloonTip(2500, "Opening " + g.Name, "You asked for it by voice.", ToolTipIcon.Info));
            Play(g);
        };
        Voice.OnOpen = g =>
        {
            if (!Settings.VoiceConfirmOpen)
            {
                openNow(g);
                return;
            }
            status.Text = "\uD83C\uDFA4 Opening " + g.Name + " in a few seconds\u2026";
            var playing = PlayTracker.Current;
            VoiceConfirm.Ask(
                g,
                () =>
                {
                    if (PlayTracker.Current != null && PlayTracker.Current != playing)
                    {
                        Voice.Log("countdown: a game was already running, didn't open " + g.Name);
                        return;
                    } // one was started meanwhile
                    Voice.Log("countdown: opened " + g.Name);
                    openNow(g);
                },
                () =>
                {
                    Voice.Log("countdown: cancelled " + g.Name);
                    status.Text = "\uD83C\uDFA4 " + g.Name + " wasn\u2019t opened.";
                }
            );
        };
        Voice.OnClose = g => CloseGame(g);
        Voice.OnMedia = a =>
        {
            if (!Program.Linux)
                Program.Try(() => SpotifyView.Media(a));
        };
        Voice.OnHeard = t => status.Text = t;
        if (Settings.VoiceCommands && !Settings.Minimal)
        {
            voiceWakeWas = Settings.VoiceWake;
            Voice.Start(
                games.Where(g => !Settings.Hidden.Contains(g.Store)),
                Settings.VoiceWake,
                ok =>
                {
                    if (IsDisposed)
                        return;
                    if (!ok)
                    {
                        Settings.VoiceCommands = false;
                        Settings.Save();
                        if (tellProblems)
                            MessageBox.Show(this, Voice.Problem, "Voice commands", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        else
                            status.Text = Voice.Problem;
                    }
                    else if (tellProblems)
                    {
                        voicePrompt =
                            "\uD83C\uDFA4 Listening: say "
                            + (Settings.VoiceWake ? "\u201CNetbeast, open\u201D" : "\u201COpen\u201D")
                            + " and a game, or \u201C"
                            + (Settings.VoiceWake ? "Netbeast, " : "")
                            + "close the game\u201D";
                        status.Text = voicePrompt;
                    }
                    ShowVoice();
                }
            );
        }
        else
            Voice.Stop();
        ShowVoice();
    }

    void ShowVoice()
    {
        voiceButton.BackColor = Voice.Listening ? Theme.Accent : Theme.PanelHi;
        tips.SetToolTip(
            voiceButton,
            Voice.Listening
                ? "Voice commands are on. Say \u201C"
                    + (Settings.VoiceWake ? "Netbeast, " : "")
                    + "open\u201D and a game\u2019s name, or \u201C"
                    + (Settings.VoiceWake ? "Netbeast, " : "")
                    + "close the game\u201D.\nClick to turn them off."
                : "Voice commands: open and close games by saying \u201CNetbeast, open\u201D and a game\u2019s name. Click to turn them on."
        );
    }
}
