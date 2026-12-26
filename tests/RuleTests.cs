// Hot keys, version numbers, and which launchers may be closed while a game runs
using System;
using System.Linq;
using System.Windows.Forms;

static class RuleTests
{
    static Game From(string store)
    {
        return new Game
        {
            Store = store,
            Name = "x",
            Target = "x",
        };
    }

    public static void Run()
    {
        Check.AsWindows();
        Keys();
        Versions();
        Launchers();
        XboxMicrophone();
        GogFriendsList();
    }

    static void GogFriendsList()
    {
        const string list =
            "{\"items\":[{\"user_id\":\"48628349957132247\",\"username\":\"zed\",\"is_employee\":false,\"images\":{\"medium\":\"https://images.gog.com/a_avm.jpg\"}},"
            + "{\"user_id\":48628349957132249,\"username\":\"Amy\",\"images\":{\"medium\":\"http://plain.example/a.jpg\"}},"
            + "{\"user_id\":\"48628349957132251\",\"username\":\"bob\"},{\"user_id\":\"x\",\"username\":\"bad\"},{\"username\":\"nobody\"}]}";
        var all = GogAccount.ReadFriends(list, "{\"total_count\":1,\"items\":[{\"user_id\":48628349957132251,\"client_id\":\"c\"}]}");
        Check.That("GOG friends: the three real ones, the one online first, then by name", string.Join(",", all.Select(f => f.Name)) == "bob,Amy,zed");
        Check.That("a long id is kept exactly, also when GOG sends it as a number", all[1].Id == "48628349957132249");
        Check.That("who is online", all[0].Online && all[0].Status == "Online" && !all[1].Online && all[1].Status == "Offline");
        Check.That("pictures only from https", all[2].AvatarUrl == "https://images.gog.com/a_avm.jpg" && all[1].AvatarUrl == null);
        var unknown = GogAccount.ReadFriends(list, null);
        Check.That("no answer about who's online: nobody is called offline", unknown.Count == 3 && unknown.All(f => f.NoStatus && f.Status == ""));
        Check.That("an empty list is a list", GogAccount.ReadFriends("{\"items\":[]}", null).Count == 0);
    }

    static void XboxMicrophone()
    {
        Check.That(
            "Xbox's pages may use the microphone",
            XboxMic.IsXbox("https://www.xbox.com/remoteplay") && XboxMic.IsXbox("https://xbox.com/play")
        );
        foreach (var other in new[] { "http://www.xbox.com/", "https://evilxbox.example/", "https://xbox.com.evil.example/" })
            Check.That("but not " + other, !XboxMic.IsXbox(other));
        Check.That("nothing open: nothing to mute", XboxMic.Switch() == null);
        Check.That(
            "Remote Play turned off on the console is explained",
            XboxMic.Help(XboxMic.Reason("{\"state\":\"Failed\",\"code\":\"ConsoleStreamingDisabled\"}")).Contains("Enable remote features")
        );
        Check.That("going well isn't a problem", XboxMic.Reason("{\"state\":\"Provisioning\"}") == "");
    }

    static void Keys()
    {
        uint mods,
            key;
        Check.That("Ctrl+Alt+V", HotKeys.Parse("Ctrl+Alt+V", out mods, out key) && mods == 3 && key == 0x56);
        Check.That("Ctrl+Shift+F9", HotKeys.Parse("Ctrl+Shift+F9", out mods, out key) && mods == 6 && key == 0x78);
        Check.That("F10 alone", HotKeys.Parse("F10", out mods, out key) && mods == 0 && key == 0x79);
        foreach (var wrong in new[] { "", "V", "Shift+V", "Ctrl+", "Ctrl+Alt+V+B", "junk", "12" })
            Check.That("not a hot key: \"" + wrong + "\"", !HotKeys.Parse(wrong, out mods, out key));
        foreach (
            var k in new[]
            {
                System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Alt | System.Windows.Forms.Keys.V,
                System.Windows.Forms.Keys.F8,
                System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.D3,
                System.Windows.Forms.Keys.Pause,
            }
        )
        {
            var name = HotKeys.Name(k);
            Check.That(
                name + " reads back as itself",
                HotKeys.Parse(name, out mods, out key) && key == (uint)(k & System.Windows.Forms.Keys.KeyCode)
            );
        }
    }

    static void Versions()
    {
        var read = typeof(Updater).GetMethods(
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public
        );
        var parse = read.First(m =>
            m.ReturnType == typeof(Version) && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string)
        );
        var all = new[] { "V1.3", "V1.4", "V1.4.1", "V1.4.2", "V1.4.10", "V1.5", "V1.5.1", "V1.10" };
        var v = all.Select(x => (Version)parse.Invoke(null, new object[] { x })).ToArray();
        for (int i = 1; i < v.Length; i++)
            Check.That(all[i] + " is newer than " + all[i - 1], v[i] > v[i - 1]);
    }

    static void Launchers()
    {
        Check.That("an Epic game: Steam may close", !LauncherCheck.For("Steam", From("Epic")));
        Check.That("an Epic game keeps Epic", LauncherCheck.For("Epic", From("Epic")));
        Check.That("a Steam game keeps Steam", LauncherCheck.For("Steam", From("Steam")));
        Check.That("a Steam game: Epic may close", !LauncherCheck.For("Epic", From("Steam")));
        foreach (var s in new[] { "EA", "Rockstar", "Ubisoft", "Battle.net", "GOG" })
            Check.That("a Steam game keeps " + s + ", which it may need", LauncherCheck.For(s, From("Steam")));
        Check.That("no game: nothing is kept", !LauncherCheck.For("Steam", null));
    }
}
