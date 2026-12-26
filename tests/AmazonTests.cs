// Installing, updating, repairing and removing an Amazon game, against a pretend Amazon (tests/servers/amazon.py)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;

static class AmazonTests
{
    const string Server = "http://127.0.0.1:8195";
    static string dir;

    static object State(string set = null)
    {
        using (var w = new WebClient())
            return Json.Parse(set == null ? w.DownloadString(Server + "/state") : w.UploadString(Server + "/state", set));
    }

    static string Now(string what)
    {
        return Convert.ToString(Json.At(State(), what));
    }

    static bool Continued()
    {
        return ((List<object>)Json.At(State(), "hits")).Any(x => ((string)x).Contains("bytes="));
    }

    static long Size(string file)
    {
        return File.Exists(dir + file) ? new FileInfo(dir + file).Length : -1;
    }

    static bool Whole(string version)
    {
        return Size("/data/big.pak") == 9000000
            && Size("/data/two.pak") == (version == "v1" ? 3000000 : 2500000)
            && File.Exists(dir + "/new.txt") == (version == "v2")
            && File.Exists(dir + "/old/gone.txt") == (version == "v1")
            && !Directory.GetFiles(dir, "*.nbpart", SearchOption.AllDirectories).Any();
    }

    static Install Begin(Game g)
    {
        var j = new Install { Game = g, Folder = dir };
        Installs.Add(j);
        return j;
    }

    public static void Run()
    {
        Check.AsWindows();
        Settings.HoldPlaying = Settings.HoldStreaming = false;
        Check.Set(typeof(AmazonAccount), "Api", Server);
        Check.Set(typeof(AmazonAccount), "Shop", Server + "/shop/");
        Check.Set(typeof(AmazonList), "Key", Now("n"));
        dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "/Amazon Games/Game One";
        AmazonAccount.Begin();
        AmazonAccount.Finish("AB+C");
        Check.That("signed in", AmazonAccount.SignedIn && AmazonAccount.Name == "Some");
        StoreOwned.Amazon();
        var g = StoreOwned.NotInstalled(new List<Game>()).First(x => x.Store == "Amazon" && x.Name == "Game One");

        State("{\"cut\":3,\"corrupt\":1}");
        var j = Begin(g);
        Check.That(
            "installs, through lost connections and a damaged file",
            Check.Until(() => j.Now == Install.State.Done || j.Now == Install.State.Failed, 90)
                && j.Now == Install.State.Done
                && Whole("v1")
        );
        Check.That("it went on where it stopped", Continued());
        var games = new List<Game>();
        AmazonGames.Read(games);
        Check.That(
            "it's in the library",
            games.Count == 1 && games[0].DirectExe.EndsWith("game.exe") && games[0].DirectArgs == "-a \"two words\""
        );

        File.WriteAllText(dir + "/mysave.txt", "mine");
        File.WriteAllText(dir + "/bin/game.exe", "broken");
        long served = long.Parse(Now("served"));
        Installs.Renew(games[0]);
        Check.That("repaired", Check.Until(() => Installs.For(g) == null, 40) && Size("/bin/game.exe") == 1003);
        Check.That("only the broken file was fetched", long.Parse(Now("served")) - served == 1003);
        State("{\"live\":\"v2\"}");
        Installs.Renew(games[0]);
        Check.That("updated", Check.Until(() => Installs.For(g) == null, 40) && Whole("v2"));
        Check.That("your own file is still there", File.Exists(dir + "/mysave.txt"));
        games.Clear();
        AmazonGames.Read(games);
        Check.That("uninstalled", Installs.Uninstall(games[0]) && Size("/data/big.pak") < 0);
        Check.That("and still leaves your own file", File.Exists(dir + "/mysave.txt"));

        State("{\"slow\":true,\"live\":\"v1\",\"hits\":[]}");
        j = Begin(g);
        Check.Until(() => j.Got > 1500000, 40);
        Installs.Pause(j);
        Check.That("paused", Check.Until(() => j.Now == Install.State.Paused, 40) && Size("/data/big.pak.nbpart") > 0);
        State("{\"key\":7,\"slow\":false,\"hits\":[]}");
        Installs.Resume(j);
        Check.That("goes on from there", Check.Until(() => j.Now == Install.State.Done, 60) && Whole("v1") && Continued());

        Func<string> refused = () =>
        {
            try
            {
                Installs.Prepare(g);
                return "";
            }
            catch (Exception x)
            {
                return x.Message;
            }
        };
        State("{\"sig\":false}");
        Check.That("a file list Amazon didn't sign is refused", refused().Contains("really from Amazon"));
        State("{\"sig\":true,\"evil\":true}");
        Check.That("a file that would land outside the game's folder is refused", refused().Contains("safe"));
        State("{\"evil\":false}");
        AmazonAccount.SignOut();
        Check.That("signed out, at Amazon too", Now("dereg") == "1" && !AmazonAccount.SignedIn);
    }
}
