// Netbeast - the main window: what opens beside or over the games (chats, friends, Spotify, news) and other windows
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class MainForm
{
    FriendsPanel friends;

    // ---------- Discord or Steam chat docked over the games ----------
    void DockCover(object o, EventArgs e)
    {
        CoverGames();
        Program.Try(() => Native.ApplyOpacity(this));
    } // (a page in a see-through window doesn't take clicks: solid while it's there)

    void CoverGames()
    {
        if (contentPanel == null || contentPanel.IsDisposed)
            return;
        var p = Docking.Shown;
        if (p != null && p.Parent != contentPanel)
            p = null;
        grid.Covered = p != null;
        if (p == null)
            return;
        // beside the friends list and the Spotify player when there's room for both, otherwise over them too
        var all = contentPanel.ClientRectangle;
        int right = all.Right;
        if (friends != null && friends.Visible)
            right = Math.Min(right, friends.Left);
        if (player != null && player.Visible)
            right = Math.Min(right, player.Left);
        if (right - all.Left < p.Narrowest)
            right = all.Right;
        var want = Rectangle.FromLTRB(all.Left, all.Top, right, all.Bottom);
        if (p.Bounds != want)
            p.Bounds = want;
        if (contentPanel.Controls.GetChildIndex(p) != 0)
            p.BringToFront();
    }

    // the Steam friends list, docked on the right; hiding it keeps it ready for next time
    // The music player and the friends list share one place on the right: the player covers the list, and the list is back when it closes
    bool PlayerCovers
    {
        get { return player != null && player.Visible; }
    }

    // From its button: the list comes in front of the player
    void SwitchFriends()
    {
        if (!PlayerCovers)
        {
            ShowFriends(friends == null || !friends.Visible);
            return;
        }
        ShowFriends(true);
        ShowPlayer(false);
    }

    void ShowFriends(bool on)
    {
        if (on && friends == null)
        {
            friends = new FriendsPanel(() => ShowFriends(false)) { Visible = false };
            contentPanel.Controls.Add(friends);
            friends.SendToBack();
        }
        if (friends != null)
            friends.Visible = on && !Settings.Minimal && !PlayerCovers;
        monitor.FriendsOn = friends != null && friends.Visible;
        monitor.Invalidate();
        if (Settings.FriendsOpen != on)
        {
            Settings.FriendsOpen = on;
            Settings.Save();
        }
    }

    // the mini Spotify player in the left menu (Windows)
    void ShowMini()
    {
        if (Program.Linux || miniHolder == null)
            return;
        if (Settings.MiniPlayer && !Settings.Minimal && mini == null)
            Program.Try(() =>
            {
                mini = SpotifyMiniPlayer.Make();
                mini.Dock = DockStyle.Fill;
                miniHolder.Controls.Add(mini);
            });
        bool on = Settings.MiniPlayer && !Settings.Minimal && mini != null;
        // Spotify's small player needs about 290 pixels across for its play button, so the left menu widens while it shows
        sidePanel.Width = on ? 304 : 224;
        bool here = on && !Settings.PlayerOpen; // while the big player is open, the player is over there
        miniHolder.Height = here ? 8 + 66 : 0;
        if (mini != null)
            mini.Visible = here;
        if (here)
            Program.Try(() => SpotifyMiniPlayer.Take(mini));
    }

    Panel contentPanel;

    // ---------- the Spotify player: a panel on the right; hiding it keeps the music playing ----------
    void TogglePlayer()
    {
        ShowPlayer(player == null || !player.Visible);
    }

    void ShowPlayer(bool on)
    {
        if (Program.Linux)
            return;
        UiWatch.Doing(on ? "opening the Spotify player" : "hiding the Spotify player");
        if (on && player == null)
        {
            Program.Try(() =>
            {
                player = SpotifyPlayerPanel.Make(() => ShowPlayer(false));
                contentPanel.Controls.Add(player);
                player.SendToBack();
            }); // beside the games, under the top bar
            if (player == null)
                return;
        }
        contentPanel.SuspendLayout(); // one swaps for the other in one go
        if (player != null)
            player.Visible = on;
        if (friends != null || Settings.FriendsOpen)
            ShowFriends(Settings.FriendsOpen);
        contentPanel.ResumeLayout();
        if (playerButton != null)
            playerButton.BackColor = on ? Theme.Accent : Theme.PanelHi;
        if (Settings.PlayerOpen != on)
        {
            Settings.PlayerOpen = on;
            Settings.Save();
        }
        if (on)
            Program.Try(() => SpotifyPlayerPanel.Take(player));
        ShowMini();
    }

    // Once a week, always on the same day: Gaming Wrapped opens by itself. Never over a game or another window; the timer asks again later that day.
    void WeeklyWrapped()
    {
        if (
            !WrappedWindow.Due(DateTime.Today)
            || scanning
            || !CanAsk()
            || (reconnectPrompt != null && !reconnectPrompt.IsDisposed && reconnectPrompt.Visible)
        )
            return;
        if (!games.Any(g => g.MinutesPlayed > 0))
            return; // nothing to wrap up yet
        WrappedWindow.OpenWeekly(this, AllOwned());
    }

    // Couch mode is a window of its own, over this one: nothing here changes, so minimal mode is just as it was when it closes
    void OpenCouch()
    {
        if (!Visible || WindowState == FormWindowState.Minimized || scanning && games.Count == 0)
            return;
        hoverWait.Stop();
        HoverCard.HideNow();
        CouchWindow.Open(
            this,
            () => AllOwned().Where(g => !Settings.Hidden.Contains(g.Store) && !Settings.HiddenGames.Contains(g.Key)).ToList(),
            Play,
            () =>
            {
                exiting = true;
                Close();
            },
            ShowGames
        );
    }

    // After picking other parts: what was hidden closes too
    void PartsChanged()
    {
        if (friends != null && friends.Visible && !Parts.Shown("friends"))
            ShowFriends(false);
        if (player != null && player.Visible && !Parts.Shown("spotify"))
            ShowPlayer(false);
        ApplyParts();
        ShowMini();
        ApplyVoice(false);
    }

    void OpenSettings()
    {
        var hoverWas = Settings.HoverCard;
        var voiceWas = Settings.VoiceCommands;
        var miniWas = Settings.MiniPlayer;
        var minimalWas = Settings.Minimal;
        var partsWas = Parts.State();
        var voiceDevWas = Settings.VoiceDevice;
        var voiceStrictWas = Settings.VoiceStrictness;
        var voiceGamesWas = Settings.VoiceGames;
        HoverCard.HideNow();
        UiWatch.Doing("opening Settings");
        SettingsWindow.Open(
            this,
            () => weather.CityChanged(),
            () =>
            {
                ShowGames();
                Rescan(true);
            },
            ApplyNews,
            () => Program.Try(() => Displays.Place(this))
        );
        UiWatch.Doing("closing Settings");
        if (hoverWas != Settings.HoverCard && !IsDisposed)
            ShowGames();
        if (miniWas != Settings.MiniPlayer && !IsDisposed)
            ShowMini();
        if (minimalWas != Settings.Minimal && !IsDisposed)
            ApplyMinimal();
        if (partsWas != Parts.State() && !IsDisposed)
            PartsChanged();
        if (
            !IsDisposed
            && (
                voiceWas != Settings.VoiceCommands
                || (
                    Settings.VoiceCommands
                    && (
                        voiceWakeWas != Settings.VoiceWake
                        || voiceDevWas != Settings.VoiceDevice
                        || voiceStrictWas != Settings.VoiceStrictness
                        || voiceGamesWas != Settings.VoiceGames
                    )
                )
            )
        )
            ApplyVoice(true);
    }

    void ApplyNews()
    {
        bool news = Settings.ShowNews && !Settings.Minimal;
        ticker.Visible = news;
        if (news)
            ticker.Start();
        else
            ticker.Stop();
    }

    void OpenSpace()
    {
        OpenStorage(1);
    }

    void NewsChanged()
    {
        if (IsDisposed)
            return;
        foreach (Control c in grid.Controls)
            c.Invalidate();
        if (recentFlow != null)
            foreach (Control c in recentFlow.Controls)
                c.Invalidate();
    }

    void OpenStorage(int page)
    {
        bool removed;
        var chosen = StorageWindow.Open(this, games, Uninstall, page, out removed);
        if (removed)
            Rescan();
        if (chosen == null)
            return;
        driveFilter = chosen == "" ? null : chosen;
        ShowGames();
    }
}
