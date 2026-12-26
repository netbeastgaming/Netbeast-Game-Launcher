// Turning parts of Netbeast on and off (Settings, Plugins)
using System.Linq;
using System.Windows.Forms;

static class PartTests
{
    public static void Run()
    {
        Check.AsWindows();
        Settings.Load();
        Themes.Apply();
        Check.That("everything is there at first", Parts.State() == "store,friends,discord,streaming,spotify,voice,xboxmic");
        foreach (var p in Parts.All)
            Parts.Set(p.Id, p.Usual);
        Settings.Save();
        Settings.HiddenParts.Clear();
        Settings.Load();
        Check.That("what you turned off is kept", Parts.State() == "store,friends,discord");
        Settings.VoiceCommands = Settings.MiniPlayer = true;
        Check.That("a part that's in use shows", Parts.Shown("voice") && Parts.Shown("spotify"));
        Parts.Set("voice", false);
        Parts.Set("spotify", false);
        Check.That("turned off: it stops too", !Settings.VoiceCommands && !Settings.MiniPlayer && !Parts.Shown("voice"));
        Settings.HiddenParts.Clear();

        var window = Check.Window(typeof(SettingsWindow));
        var box = (Control)Check.Call(window, "PluginsSection");
        var rows = Check.Inside(box).OfType<Label>().Where(l => l.Parent != box).GroupBy(l => l.Text).ToArray();
        Check.That("no switch is there twice", rows.All(g => g.Count() == 1));
        foreach (
            var name in Parts
                .All.Select(p => p.Name)
                .Concat(
                    new[]
                    {
                        "News ticker",
                        "Hover info cards",
                        "Close launchers after playing",
                        "Display profiles",
                        "Controller navigation",
                    }
                )
        )
        {
            var button = Check.Inside(box).First(l => l is Label && l.Text == name).Parent.Controls.OfType<Button>().First();
            var was = button.Text;
            button.PerformClick();
            var then = button.Text;
            button.PerformClick();
            Check.That("switch: " + name, was != then && button.Text == was);
        }
    }
}
