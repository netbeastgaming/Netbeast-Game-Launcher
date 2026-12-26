// Add-ons made by other people: off until you allow them, and off again when their files change (Linux: these use shell scripts)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

static class AddOnTests
{
    static string Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, text);
        return file;
    }

    static AddOn One(string id)
    {
        AddOns.Again();
        return AddOns.All().First(a => a.Id == id);
    }

    static string Problem(string json)
    {
        var dir = Path.Combine(Program.DataDir, "try-" + Guid.NewGuid().ToString("N"));
        Write(dir + "/addon.json", json);
        return AddOns.Read(dir).Problem;
    }

    public static void Run()
    {
        var games = Program.DataDir + "/games";
        Write(games + "/a/a.exe", "MZ");
        Write(games + "/b/b.exe", "MZ");
        var dir = AddOns.Root + "/test";
        Write(
            dir + "/addon.json",
            "{\"name\":\"Test store\",\"version\":\"1.2\",\"store\":{\"name\":\"My Store\",\"color\":\"#3A7BD5\",\"run\":\"list.sh\"},"
                + "\"events\":{\"started\":\"event.sh\",\"ended\":\"event.sh\"},\"menu\":[{\"text\":\"Wiki\",\"open\":\"https://example.org/?q={name}\"},"
                + "{\"text\":\"Tool\",\"run\":\"tool.sh\",\"args\":\"\\\"{folder}\\\" {id}\",\"stores\":[\"Steam\"]}]}"
        );
        Write(
            dir + "/list.sh",
            "echo x > data/ran; echo '{\"games\":[{\"id\":\"1\",\"name\":\"Alpha\",\"folder\":\""
                + games
                + "/a\",\"exe\":\"a.exe\"},"
                + "{\"id\":\"2\",\"name\":\"Beta\",\"exe\":\""
                + games
                + "/b/b.exe\"},{\"name\":\"gone\",\"exe\":\"/nope.exe\"},"
                + "{\"id\":\"4\",\"name\":\"evil\",\"link\":\"file:///etc/passwd\"}]}'"
        );
        Write(dir + "/event.sh", "echo \"$1 $GAME_NAME\" >> data/events");
        Write(dir + "/tool.sh", "echo \"$1|$2\" > data/tool");
        Directory.CreateDirectory(dir + "/data");

        var addon = One("test");
        var list = new List<Game>();
        AddOns.Games(list);
        Check.That("reads", addon.Problem == "" && addon.Store == "My Store" && addon.Menu.Count == 2);
        Check.That("nothing runs until you allow it", !addon.On && list.Count == 0 && !File.Exists(dir + "/data/ran"));
        AddOns.Allow(addon, true);
        AddOns.Games(list);
        Check.That(
            "its games are there, a missing one and an unsafe link aren't",
            string.Join(",", list.Select(g => g.Name).ToArray()) == "Alpha,Beta"
        );

        var game = new Game
        {
            Store = "Steam",
            Name = "A&B \"x\"; rm",
            AppId = "9",
            Folder = games + "/a",
        };
        Check.That(
            "a name can't break a link",
            AddOns.Fill("https://example.org/?q={name}", game, true) == "https://example.org/?q=A%26B%20%22x%22%3B%20rm"
        );
        Check.That("or add to a command", AddOns.Fill("\"{name}\"", game, false) == "\"A&B x; rm\"");
        var tool = AddOns.MenuFor(game).Last();
        AddOns.Click(tool.Key, tool.Value, game);
        Check.That(
            "its menu runs its tool",
            Check.Until(() => File.Exists(dir + "/data/tool") && File.ReadAllText(dir + "/data/tool").Trim() == games + "/a|9", 5)
        );
        Plugins.GameStarted(game);
        Thread.Sleep(600);
        Plugins.GameEnded(game);
        Check.That(
            "it's told when a game starts and ends",
            Check.Until(() => File.Exists(dir + "/data/events") && File.ReadAllLines(dir + "/data/events").Length == 2, 5)
        );

        File.AppendAllText(dir + "/tool.sh", "\necho hacked > data/hacked");
        AddOns.Click(addon, addon.Menu[1], game);
        Thread.Sleep(700);
        Check.That("a changed file doesn't run", !File.Exists(dir + "/data/hacked"));
        Check.That("and the add-on is off again", !One("test").On && AddOns.Changed(One("test")));

        Write(dir + "/list.sh", "yes xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx 2>/dev/null");
        AddOns.Allow(One("test"), true);
        list.Clear();
        int from = Environment.TickCount;
        AddOns.Games(list);
        Check.That("one that never stops talking is stopped", list.Count == 0 && Environment.TickCount - from < 15000);

        Check.That("explains what's wrong", Problem("{").Contains("JSON") && Problem("{}").Contains("name"));
        Check.That(
            "can't pretend to be Steam",
            Problem("{\"name\":\"x\",\"store\":{\"name\":\"Steam\",\"games\":[]}}").Contains("already")
        );
        Check.That(
            "can't run something outside its folder",
            Problem("{\"name\":\"x\",\"store\":{\"name\":\"S\",\"run\":\"../../bin/sh\"}}").Contains("isn't in")
        );
        Check.That(
            "can't open a script as a link",
            Problem("{\"name\":\"x\",\"menu\":[{\"text\":\"t\",\"open\":\"javascript:1\"}]}") != ""
        );

        foreach (var example in Directory.GetDirectories("examples"))
            Check.That("the example " + Path.GetFileName(example) + " works", AddOns.Read(Path.GetFullPath(example)).Problem == "");
        var zip = Program.DataDir + "/good.zip";
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            z.CreateEntryFromFile("examples/wiki-links/addon.json", "wiki/addon.json");
        var added = AddOns.Install(zip);
        Check.That("added from a file: off at first", added.Id == "wiki-links" && !added.On);
        var bad = Program.DataDir + "/bad.zip";
        using (var z = ZipFile.Open(bad, ZipArchiveMode.Create))
        {
            z.CreateEntryFromFile("examples/wiki-links/addon.json", "addon.json");
            z.CreateEntryFromFile("LICENSE", "../../../slipped.txt");
        }
        var said = "";
        try
        {
            AddOns.Install(bad);
        }
        catch (Exception x)
        {
            said = x.Message;
        }
        Check.That("a file that writes elsewhere is refused", said.Contains("outside"));
        AddOns.Remove(One("wiki-links"));
        Check.That("removed", !Directory.Exists(AddOns.Root + "/wiki-links"));
    }
}
