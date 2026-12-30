// Netbeast - the main window: using it with a controller
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class MainForm
{
    // ---------- controller ----------
    const string PadHint =
        "\uD83C\uDFAE  A Play   \u00B7   X Options   \u00B7   LB / RB Stores   \u00B7   Y Search   \u00B7   B Back   \u00B7   Start Settings   \u00B7   View Couch mode";

    void PollPad()
    {
        // only while a Netbeast window is in front: nothing to do (and no reason to keep the CPU busy) while you play
        // checks 60 times a second only while a controller is connected and Netbeast is in front; otherwise a few times a second
        // and not while Xbox bridge is on, connected or still (re)connecting, showing or hidden: the controller is for the console then.
        // (When the link drops for a moment, the buttons you're pressing for the Xbox mustn't start games here)
        bool console = XboxMic.Running;
        if (Form.ActiveForm == null || WindowState == FormWindowState.Minimized || !Settings.Controller || console)
        {
            padBefore = Pad.None;
            if (padTimer.Interval != 250)
                padTimer.Interval = 250;
            return;
        }
        var now = Gamepad.Read();
        int want = Gamepad.Connected ? 16 : 100;
        if (padTimer.Interval != want)
            padTimer.Interval = want;
        var pressed = now & ~padBefore;
        var dirs = now & Pad.Directions;
        if ((pressed & Pad.Directions) != 0)
            padRepeat = Environment.TickCount + 350;
        else if (dirs != 0 && Environment.TickCount - padRepeat >= 0)
        {
            pressed |= dirs;
            padRepeat = Environment.TickCount + 110;
        }
        padBefore = now;
        if (pressed == Pad.None)
            return;

        var active = Form.ActiveForm;
        if (active == null)
            return; // another app (or a game) is in front: leave it alone
        if ((pressed & Pad.Directions) != 0)
            Sfx.Hover();
        if ((pressed & (Pad.A | Pad.X | Pad.Start | Pad.LB | Pad.RB)) != 0)
            Sfx.Select();
        if ((pressed & Pad.B) != 0)
            Sfx.Back();

        if (padMenu != null && padMenu.Visible)
        { // a game's options menu is open
            if ((pressed & Pad.Up) != 0)
                SendKeys.SendWait("{UP}");
            if ((pressed & Pad.Down) != 0)
                SendKeys.SendWait("{DOWN}");
            if ((pressed & Pad.A) != 0)
                SendKeys.SendWait("{ENTER}");
            if ((pressed & Pad.Right) != 0)
                SendKeys.SendWait("{RIGHT}"); // into a group, and out again
            if ((pressed & Pad.Left) != 0)
                SendKeys.SendWait("{LEFT}");
            if ((pressed & Pad.B) != 0)
                SendKeys.SendWait("{ESC}");
            return;
        }
        if (active == CouchWindow.Now)
        {
            CouchWindow.Now.Press(pressed);
            return;
        }
        if (active != this)
        { // Settings and other Netbeast windows
            if ((pressed & Pad.Up) != 0)
                SendKeys.SendWait("+{TAB}");
            if ((pressed & Pad.Down) != 0)
                SendKeys.SendWait("{TAB}");
            if ((pressed & Pad.Left) != 0)
                SendKeys.SendWait("{LEFT}");
            if ((pressed & Pad.Right) != 0)
                SendKeys.SendWait("{RIGHT}");
            if ((pressed & Pad.A) != 0)
                SendKeys.SendWait(" ");
            if ((pressed & Pad.B) != 0)
                SendKeys.SendWait("{ESC}");
            return;
        }

        if (Docking.Any)
        {
            if ((pressed & Pad.B) != 0)
                Docking.Hide();
            return;
        } // Discord or Steam chat is over the games: only "back"
        if (!padUsed)
        {
            padUsed = true;
            if (search.Focused)
                ActiveControl = null; // the search box has the keyboard when Netbeast opens
            if (selected < 0 && grid.Controls.Count > 0)
                Select(0);
            if (!scanning)
                summaryBar.Text = PadHint;
        }
        if (searchByPad)
        { // typing a search after pressing Y
            if (!search.Focused)
                searchByPad = false;
            else if ((pressed & (Pad.Down | Pad.B | Pad.A)) != 0)
            {
                if ((pressed & Pad.B) != 0)
                    search.Text = "";
                ActiveControl = null;
                searchByPad = false;
                return;
            }
        }

        int count = grid.Controls.Count;
        if (count > 0 && (pressed & Pad.Directions) != 0)
        {
            int cols = Math.Max(1, grid.Controls.Cast<Control>().Count(c => c.Top == grid.Controls[0].Top));
            int i = Math.Max(0, selected);
            if ((pressed & Pad.Left) != 0)
                i = Math.Max(0, i - 1);
            if ((pressed & Pad.Right) != 0)
                i = Math.Min(count - 1, i + 1);
            if ((pressed & Pad.Up) != 0 && i - cols >= 0)
                i -= cols;
            if ((pressed & Pad.Down) != 0)
                i = i + cols < count ? i + cols : (i / cols < (count - 1) / cols ? count - 1 : i);
            Select(i);
        }
        var tile = selected >= 0 && selected < count ? grid.Controls[selected] as GameTile : null;
        if ((pressed & Pad.A) != 0 && tile != null)
            PlayOrStop(tile.Game);
        if ((pressed & Pad.X) != 0 && tile != null && tile.ContextMenuStrip != null)
        {
            padMenu = tile.ContextMenuStrip;
            padMenu.Show(tile, new Point(tile.Width / 2, tile.Height / 2));
            if (padMenu.Items.Count > 0)
                padMenu.Items[0].Select();
        }
        if ((pressed & Pad.Y) != 0)
        {
            search.Focus();
            searchByPad = true;
        }
        if ((pressed & (Pad.LB | Pad.RB)) != 0)
        {
            var visible = stores.Where(s => tabs[s].Visible).ToList();
            int at = Math.Max(0, visible.IndexOf(filter));
            at = (at + ((pressed & Pad.RB) != 0 ? 1 : visible.Count - 1)) % visible.Count;
            filter = visible[at];
            selected = 0;
            ShowGames();
        }
        if ((pressed & Pad.B) != 0)
        {
            if (search.Text != "")
                search.Text = "";
            else if (driveFilter != null || genreFilter != null)
            {
                driveFilter = null;
                genreFilter = null;
                ShowGames();
            }
            else if (filter != "All")
            {
                filter = "All";
                ShowGames();
            }
        }
        if ((pressed & Pad.Start) != 0)
            BeginInvoke((Action)OpenSettings);
        if ((pressed & Pad.Back) != 0)
            BeginInvoke((Action)OpenCouch);
    }

    void Select(int i)
    {
        for (int k = 0; k < grid.Controls.Count; k++)
        {
            var t = grid.Controls[k] as GameTile;
            if (t == null)
                continue;
            bool on = k == i;
            if (t.Selected != on)
            {
                t.Selected = on;
                t.Invalidate();
            }
            if (on)
                grid.ScrollControlIntoView(t);
        }
        selected = i;
    }

    static string TipFor(Game g)
    {
        var tip =
            g.Name
            + (g.Drive != null ? "\nOn drive " + Storage.Short(g.Drive) : "")
            + (g.Size > 0 ? "  \u00B7  " + Storage.Size(g.Size) : "");
        if (g.LastPlayed.HasValue)
            tip +=
                "\nLast played "
                + g.LastPlayed.Value.ToString("ddd, MMM d, yyyy")
                + " ("
                + PlayHistory.Relative(g.LastPlayed.Value).Replace("Played ", "")
                + ")";
        if (g.MinutesPlayed > 0)
            tip += "\nTime played" + (g.SteamMinutes > 0 ? "" : " from Netbeast") + ": " + PlayHistory.Duration(g.MinutesPlayed);
        if (g.Copies != null)
            tip +=
                "\nInstalled "
                + g.Copies.Count
                + " times: "
                + string.Join(
                    ", ",
                    g.Copies.Select(c =>
                            (c.Store == "Emulators" ? c.Platform : c.Store) + (c.Drive != null ? " (" + Storage.Short(c.Drive) + ")" : "")
                        )
                        .ToArray()
                );
        if (g.NoLauncher)
            tip += "\n\u2605 Likely runs without its launcher";
        return tip;
    }
}
