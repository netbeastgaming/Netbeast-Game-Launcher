// The main window, and windows that are gone after closing
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
{
    // Shows these games without looking for real ones
    internal void ShowForTest(List<Game> list)
    {
        sampleMode = true;
        scanRound++;
        statsTimer.Stop();
        games = list;
        scanning = false;
        ShowGames();
    }
}

static class MainWindowTests
{
    static MainForm main;
    static MonitorBar bar;

    static Button Named(string text)
    {
        return Check.Inside(main).OfType<Button>().First(b => b.Text.Contains(text));
    }

    static bool Everything(bool there)
    {
        return new[] { "Store", "Upcoming", "STREAMER", "\u266B", "\uD83C\uDFA4" }.All(t => Named(t).Visible == there)
            && bar.FriendsShown == there
            && bar.DiscordShown == there;
    }

    public static void Run()
    {
        Check.AsWindows();
        Program.Ui = new WindowsFormsSynchronizationContext();
        Themes.Apply();
        main = new MainForm(false, new EventWaitHandle(false, EventResetMode.AutoReset));
        main.ShowForTest(
            new List<Game>
            {
                new Game { Name = "Alpha", Store = "Steam" },
                new Game { Name = "Beta", Store = "Epic" },
            }
        );
        main.Bounds = new Rectangle(0, 0, 1400, 850);
        main.Show();
        Check.Wait(700);
        bar = (MonitorBar)Check.Get(main, "monitor");
        var views = (Control)Check.Get(main, "viewsPanel");
        int wide = views.Width;
        Check.That("both games have a tile", Check.Inside(main).OfType<GameTile>().Count(t => t.Visible) >= 2);
        Check.That("every part is there", Everything(true));
        Check.That("Xbox bridge is in the menu", Named("Xbox bridge").Visible);
        // Xbox bridge's button in the top bar: off, connecting, connected, muted, a problem
        var badge = (Button)Check.Get(main, "xboxBadge");
        Check.That("Xbox bridge off: its button says so", badge.Visible && badge.Text.Contains("XBOX BRIDGE OFF"));
        XboxMic.dock = new WebDock("Xbox bridge", new Panel(), Color.Black, 840, new Size(1100, 760), true, () => true, on => { });
        XboxMic.Told();
        Check.That("started: connecting", badge.Text.Contains("XBOX CONNECTING") && XboxMic.Status.StartsWith("Connecting"));
        XboxMic.Trouble = "stuck";
        XboxMic.Told();
        Check.That("it got nowhere out of sight: the button says to look", badge.Text.Contains("\u26A0") && XboxMic.Status.Contains("Open Xbox bridge"));
        XboxMic.Trouble = null;
        XboxMic.Linked = true;
        XboxMic.Told();
        Check.That("connected: it says so", badge.Text.Contains("XBOX CONNECTED") && views.Width == wide);
        XboxMic.Live = XboxMic.Muted = true;
        XboxMic.Told();
        Check.That("muted: it says that", badge.Text.Contains("XBOX MUTED"));
        XboxMic.Linked = XboxMic.Live = XboxMic.Muted = false;
        XboxMic.dock.Quit();
        XboxMic.dock = null;
        XboxMic.Told();
        Check.That("turned off: off again", badge.Text.Contains("XBOX BRIDGE OFF") && XboxMic.Status == null);
        Named("Tools").PerformClick();
        Check.Wait(200);
        Check.That("Tools opens", Named("Storage").Visible);

        foreach (var p in Parts.All)
            Parts.Set(p.Id, false);
        Check.Call(main, "PartsChanged");
        Check.Wait(300);
        Check.That("turned off: they're gone", Everything(false) && !Named("Xbox bridge").Visible && !badge.Visible && Named("Storage").Visible);
        Settings.Minimal = true;
        Check.Call(main, "ApplyMinimal");
        Check.Wait(300);
        Settings.Minimal = false;
        Check.Call(main, "ApplyMinimal");
        Check.Wait(500);
        Check.That("still gone after minimal mode", Everything(false));
        Settings.HiddenParts.Clear();
        Check.Call(main, "PartsChanged");
        Check.Wait(300);
        Check.That("turned on: all back in place", Everything(true) && views.Width == wide);
    }
}

static class MemoryTests
{
    static void Gone(string name, Func<Form> make)
    {
        var kept = new List<WeakReference>();
        for (int i = 0; i < 20; i++)
            Once(kept, make);
        Check.Wait(300);
        for (int i = 0; i < 4; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        int alive = kept.Count(r => r.IsAlive);
        Check.That(name + " opened 20 times: " + alive + " still in memory", alive <= 2);
    }

    static void Once(List<WeakReference> kept, Func<Form> make)
    {
        using (var w = make())
        {
            w.Show();
            Check.Wait(50);
            w.Close();
            kept.Add(new WeakReference(w));
        }
    }

    public static void Run()
    {
        Check.AsWindows();
        Settings.Load();
        Gone("Settings", () => Check.Window(typeof(SettingsWindow)));
        Gone("Themes", () => Check.Window(typeof(ThemeWindow)));
        Gone("Theme editor", () => Check.Window(typeof(ThemeEditor), Themes.All[0], false));
        Func<List<SetupStep>> steps = () => new List<SetupStep>();
        Gone("Welcome", () => Check.Window(typeof(SetupWindow), steps));
    }
}
