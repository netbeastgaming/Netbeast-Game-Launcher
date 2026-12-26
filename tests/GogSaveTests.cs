// Keeping GOG saves in step with the cloud, against a pretend GOG (tests/servers/gog.py)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

static class GogSaveTests
{
    const string Server = "http://127.0.0.1:8197";
    static int asked;
    static StoreSaves.Pick answer;

    static string Ask(string path)
    {
        using (var w = new WebClient { Encoding = Encoding.UTF8 })
            return w.DownloadString(Server + path);
    }

    static Dictionary<string, object> Cloud()
    {
        return (Dictionary<string, object>)Json.Parse(Ask("/dump"));
    }

    static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, text);
    }

    static bool Start(Game g)
    {
        asked = 0;
        return StoreSaves.Before(
            g,
            (a, b, c) =>
            {
                asked++;
                return answer;
            }
        );
    }

    public static void Run()
    {
        Check.AsWindows();
        foreach (var n in new[] { "Cloud", "Content", "Config" })
            Check.Set(typeof(GogSide), n, Server);
        GogSide.Token = (id, secret) => "{\"access_token\":\"GT\",\"user_id\":\"U1\"}";
        Check.Set(typeof(GogAccount), "refresh", "x");
        Check.Set(typeof(GogAccount), "loaded", true);
        var said = "";
        StoreSaves.Said += s => said = s != "" ? s : said;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); // tests/run.sh gives them a home of their own
        Settings.BackupDir = home + "/backups";
        Settings.StoreSaves = true;
        var g = new Game
        {
            Name = "Example",
            Store = "GOG",
            AppId = "123",
            Folder = home + "/game",
            Target = "x",
        };
        var save = home + "/Saved Games/Example/Save/a b.sav";
        var profile = home + "/game/profile/p.ini";

        Check.That("starts with no save anywhere", Start(g));
        Write(save, "one");
        Write(profile, "p1");
        Write(home + "/game/game.exe", "x");
        StoreSaves.Send(g);
        var c = Cloud();
        Check.That("only the saves are sent", c.Count == 2 && (string)c["saves/a b.sav"] == "one" && (string)c["settings/p.ini"] == "p1");
        Check.That("the same on both sides: no question", Start(g) && asked == 0);

        Ask("/put/saves|a b.sav/two");
        Check.That("newer in the cloud: fetched", Start(g) && asked == 0 && File.ReadAllText(save) == "two");
        Check.That("and this PC's save was backed up first", Directory.GetDirectories(StoreSaves.BackupsOf(g)).Length == 1);

        Write(save, "mine");
        Ask("/put/settings|p.ini/p9");
        StoreSaves.Send(g);
        Check.That("both changed: nothing is overwritten", (string)Cloud()["saves/a b.sav"] == "two" && File.ReadAllText(save) == "mine");
        answer = StoreSaves.Pick.Cancel;
        Check.That("it asks, and you can stop", !Start(g) && asked == 1 && File.ReadAllText(save) == "mine");
        answer = StoreSaves.Pick.Pc;
        Start(g);
        StoreSaves.Send(g);
        Check.That("you keep this PC's: it's sent", (string)Cloud()["saves/a b.sav"] == "mine");

        Write(save, "three");
        Write(Path.GetDirectoryName(save) + "/zz", "z");
        Ask("/fail/zz");
        StoreSaves.Send(g);
        Check.That("sending breaks off: it says so", said.Contains("wasn"));
        Ask("/fail/");
        answer = StoreSaves.Pick.Cloud;
        Check.That("and asks next time", Start(g) && asked == 1);
        StoreSaves.Send(g);
        Ask("/put/saves|..|..|x/bad");
        Write(save, "four");
        Start(g);
        Check.That(
            "a cloud file whose name leaves the save folder changes nothing here",
            said.Contains("wasn") && File.ReadAllText(save) == "four"
        );
    }
}
