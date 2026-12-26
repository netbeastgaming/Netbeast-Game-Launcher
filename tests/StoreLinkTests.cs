// Prices and store links: only the real stores' addresses are opened in their launchers
using System.Collections.Generic;
using System.Linq;

static class StoreLinkTests
{
    static string Deal(string id, string game, string store, string title, string price, string usual)
    {
        return "{\"dealID\":\""
            + id
            + "%2Ba%3D\",\"gameID\":\""
            + game
            + "\",\"storeID\":\""
            + store
            + "\",\"title\":\""
            + title
            + "\",\"salePrice\":\""
            + price
            + "\",\"normalPrice\":\""
            + usual
            + "\",\"steamAppID\":\"\",\"thumb\":\"\"}";
    }

    static string Answer(string ask)
    {
        if (ask.StartsWith("games?limit"))
            return ask.Contains("nothing")
                ? "[]"
                : "[{\"gameID\":\"2\",\"steamAppID\":null,\"cheapest\":\"17.99\",\"external\":\"Example II\",\"thumb\":\"\"},"
                    + "{\"gameID\":\"1\",\"steamAppID\":\"10\",\"cheapest\":\"6.24\",\"external\":\"Example\",\"thumb\":\"\"}]";
        if (ask.StartsWith("games?ids"))
            return "{\"1\":{\"info\":{\"title\":\"Example\",\"steamAppID\":\"10\",\"thumb\":\"\"},\"cheapestPriceEver\":{\"price\":\"6.24\",\"date\":1758129350},"
                + "\"deals\":[{\"storeID\":\"1\",\"dealID\":\"%2FRR%3D\",\"price\":\"6.24\",\"retailPrice\":\"24.99\"}]},"
                + "\"2\":{\"info\":{\"title\":\"Example II\"},\"cheapestPriceEver\":{\"price\":\"17.99\",\"date\":1758129350},"
                + "\"deals\":[{\"storeID\":\"25\",\"dealID\":\"L%3D\",\"price\":\"20.99\",\"retailPrice\":\"29.99\"},{\"storeID\":\"1\",\"dealID\":\"b%3D\",\"price\":\"17.99\",\"retailPrice\":\"29.99\"}]}}";
        return "["
            + string.Join(
                ",",
                new[]
                {
                    Deal("a", "1", "1", "Alpha", "5.00", "20.00"),
                    Deal("b", "1", "7", "Alpha", "4.00", "20.00"),
                    Deal("c", "2", "25", "Free thing", "0.00", "20.00"),
                    Deal("d", "3", "15", "Only at a key shop", "1.00", "20.00"),
                    Deal("e", "4", "13", "Gamma", "11.99", "39.99"),
                }
            )
            + "]";
    }

    public static void Run()
    {
        Shop.Ask = Answer;
        var found = Shop.Find("example");
        Check.That("the closest name comes first", found.Count == 2 && found[0].Name == "Example" && found[0].Prices[0].Off == 75);
        Check.That("the cheapest store comes first", found[1].Prices[0].Store == "Steam" && found[1].Prices[1].Store == "Epic");
        Check.That("the price goes to the right page", found[0].Prices[0].Url == "https://www.cheapshark.com/redirect?dealID=%2FRR%3D");
        Check.That("nothing found is fine", Shop.Find("nothing").Count == 0);
        var sales = Shop.Sales();
        Check.That("key shops are left out", sales.All(g => g.Name != "Only at a key shop") && sales.Any(g => g.Name == "Alpha"));
        Check.That(
            "the store pages are secure, each once",
            Shop.Places.All(p => p.Home.StartsWith("https://")) && Shop.Places.Select(p => p.Name).Distinct().Count() == Shop.Places.Length
        );

        string store;
        Check.That(
            "a Steam page opens in Steam",
            StorePage.InApp("https://store.steampowered.com/app/10/X/", out store)
                == "steam://openurl/https://store.steampowered.com/app/10/X/"
                && store == "Steam"
        );
        Check.That(
            "an Epic page opens in Epic",
            StorePage.InApp("https://store.epicgames.com/en-US/p/some-game?x=1&y=2", out store)
                == "com.epicgames.launcher://store/p/some-game"
        );
        Check.That(
            "a GOG page opens in Galaxy",
            StorePage.InApp("https://www.gog.com/en/game/some_game?a=b", out store)
                == "goggalaxy://openStoreUrl/www.gog.com/en/game/some_game"
                && store == "GOG"
        );
        foreach (var fake in new[] { "https://evil.example/store.epicgames.com/p/x", "https://steampowered.com.evil.example/" })
            Check.That("a look-alike doesn't: " + fake, StorePage.InApp(fake, out store) == null);
        foreach (var other in new[] { "steam://run/1", "file:///c:/x", "javascript:1" })
            Check.That("not a web page: " + other, !StorePage.IsWeb(other));
        Check.That("a page that isn't secure says so", StorePage.Where("http://x.example/").Contains("Not secure"));
        Check.That(
            "a Steam link stays as it is",
            SteamStorePage.Resolve("https://store.steampowered.com/app/5/?a=1") == "https://store.steampowered.com/app/5/?a=1"
        );

        Check.That(
            "Amazon's answer is read",
            AmazonAccount.CodeIn("https://www.amazon.com/?openid.oa2.authorization_code=AB%2BC&x=1") == "AB+C"
        );
        Check.That("but not from another site", AmazonAccount.CodeIn("https://evil.example/?openid.oa2.authorization_code=A") == "");
    }
}
