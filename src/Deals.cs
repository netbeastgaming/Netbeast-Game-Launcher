// Netbeast - for the Store: the games Epic is giving away right now, and wishlist games on sale.
// Uses public, key-free endpoints (Epic's free-games promotions feed and Steam's store price API).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

class Deal
{
    public string Title,
        Store,
        Url,
        Note,
        Picture;
    public bool IsFree;
    public DateTime? Until;
    public string Label
    {
        get { return IsFree ? ("Free" + (Until.HasValue ? " \u2014 until " + Until.Value.ToLocalTime().ToString("MMM d") : "")) : Note; }
    }
}

static class Deals
{
    // ---------- Epic: games free right now ----------
    public static List<Deal> EpicFree()
    {
        var deals = new List<Deal>();
        try
        {
            var json = Web.Get(
                "https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions?locale=en-US&country=US&allowCountries=US"
            );
            var elements = Json.At(Json.Parse(json), "data.Catalog.searchStore.elements") as List<object>;
            if (elements == null)
                return deals;
            foreach (var el in elements)
                Program.Try(() =>
                {
                    var promos = Json.At(el, "promotions.promotionalOffers") as List<object>;
                    if (promos == null || promos.Count == 0)
                        return; // not on an active promotion
                    var price = Json.At(el, "price.totalPrice.discountPrice");
                    if (!(price is double) || (double)price != 0)
                        return; // only the ones that are actually free
                    var title = Json.At(el, "title") as string;
                    if (string.IsNullOrEmpty(title))
                        return;
                    DateTime? end = null;
                    var inner = Json.At(promos[0], "promotionalOffers") as List<object>;
                    if (inner != null && inner.Count > 0)
                    {
                        DateTime d;
                        if (
                            DateTime.TryParse(
                                Json.At(inner[0], "endDate") as string,
                                null,
                                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                                out d
                            )
                        )
                            end = d;
                    }
                    var slug = EpicSlug(el);
                    deals.Add(
                        new Deal
                        {
                            Title = title,
                            Store = "Epic",
                            IsFree = true,
                            Until = end,
                            Picture = (Json.At(el, "keyImages") as List<object> ?? new List<object>())
                                .Where(i =>
                                    new[] { "OfferImageWide", "DieselStoreFrontWide", "Thumbnail" }.Contains(Json.At(i, "type") as string)
                                )
                                .Select(i => Json.At(i, "url") as string)
                                .FirstOrDefault(),
                            Url =
                                slug != null
                                    ? "https://store.epicgames.com/en-US/p/" + slug
                                    : "https://store.epicgames.com/en-US/free-games",
                        }
                    );
                });
        }
        catch { }
        return deals;
    }

    static string EpicSlug(object el)
    {
        var mappings = Json.At(el, "catalogNs.mappings") as List<object>;
        if (mappings != null && mappings.Count > 0)
        {
            var s = Json.At(mappings[0], "pageSlug") as string;
            if (!string.IsNullOrEmpty(s))
                return s;
        }
        var offer = Json.At(el, "offerMappings") as List<object>;
        if (offer != null && offer.Count > 0)
        {
            var s = Json.At(offer[0], "pageSlug") as string;
            if (!string.IsNullOrEmpty(s))
                return s;
        }
        var ps = Json.At(el, "productSlug") as string;
        if (!string.IsNullOrEmpty(ps))
            return ps.Split('/')[0];
        return Json.At(el, "urlSlug") as string;
    }

    // ---------- Steam: wishlist games currently discounted ----------
    public static List<Deal> SteamWishlist(IEnumerable<Game> wishlist)
    {
        var deals = new List<Deal>();
        foreach (var g in wishlist.Where(g => g.Store == "Steam" && !string.IsNullOrEmpty(g.AppId)).Take(40))
            Program.Try(() =>
            {
                var json = Web.Get("https://store.steampowered.com/api/appdetails?appids=" + g.AppId + "&cc=us&filters=price_overview");
                var data = Json.At(Json.Parse(json), g.AppId + ".data.price_overview");
                if (data == null)
                    return;
                var disc = Json.At(data, "discount_percent");
                int pct = disc is double ? (int)(double)disc : 0;
                if (pct <= 0)
                    return;
                var final = Json.At(data, "final_formatted") as string;
                var init = Json.At(data, "initial_formatted") as string;
                deals.Add(
                    new Deal
                    {
                        Title = g.Name,
                        Store = "Steam",
                        IsFree = false,
                        Note = "-" + pct + "%   " + final + (string.IsNullOrEmpty(init) ? "" : "   (was " + init + ")"),
                        Url = "https://store.steampowered.com/app/" + g.AppId,
                    }
                );
            });
        return deals;
    }
}
