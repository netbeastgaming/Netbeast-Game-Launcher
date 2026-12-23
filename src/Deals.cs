// Netbeast - "Free games & deals": the games Epic is giving away right now, and wishlist games on sale.
// Uses public, key-free endpoints (Epic's free-games promotions feed and Steam's store price API).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

class Deal {
  public string Title, Store, Url, Note;
  public bool IsFree;
  public DateTime? Until;
  public string Label {
    get { return IsFree ? ("Free" + (Until.HasValue ? " \u2014 until " + Until.Value.ToLocalTime().ToString("MMM d") : "")) : Note; }
  }
}

static class Deals {
  // ---------- Epic: games free right now ----------
  public static List<Deal> EpicFree() {
    var deals = new List<Deal>();
    if (Program.Linux) { }    // the HTTP call works on Linux too; left for clarity
    try {
      var json = Web.Get("https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions?locale=en-US&country=US&allowCountries=US");
      var elements = Json.At(Json.Parse(json), "data.Catalog.searchStore.elements") as List<object>;
      if (elements == null) return deals;
      foreach (var el in elements) Program.Try(() => {
        var promos = Json.At(el, "promotions.promotionalOffers") as List<object>;
        if (promos == null || promos.Count == 0) return;                 // not on an active promotion
        var price = Json.At(el, "price.totalPrice.discountPrice");
        if (!(price is double) || (double)price != 0) return;            // only the ones that are actually free
        var title = Json.At(el, "title") as string;
        if (string.IsNullOrEmpty(title)) return;
        DateTime? end = null;
        var inner = Json.At(promos[0], "promotionalOffers") as List<object>;
        if (inner != null && inner.Count > 0) { DateTime d; if (DateTime.TryParse(Json.At(inner[0], "endDate") as string, null, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d)) end = d; }
        var slug = EpicSlug(el);
        deals.Add(new Deal { Title = title, Store = "Epic", IsFree = true, Until = end,
          Url = slug != null ? "https://store.epicgames.com/en-US/p/" + slug : "https://store.epicgames.com/en-US/free-games" });
      });
    } catch { }
    return deals;
  }

  static string EpicSlug(object el) {
    var mappings = Json.At(el, "catalogNs.mappings") as List<object>;
    if (mappings != null && mappings.Count > 0) { var s = Json.At(mappings[0], "pageSlug") as string; if (!string.IsNullOrEmpty(s)) return s; }
    var offer = Json.At(el, "offerMappings") as List<object>;
    if (offer != null && offer.Count > 0) { var s = Json.At(offer[0], "pageSlug") as string; if (!string.IsNullOrEmpty(s)) return s; }
    var ps = Json.At(el, "productSlug") as string; if (!string.IsNullOrEmpty(ps)) return ps.Split('/')[0];
    return Json.At(el, "urlSlug") as string;
  }

  // ---------- Steam: wishlist games currently discounted ----------
  public static List<Deal> SteamWishlist(IEnumerable<Game> wishlist) {
    var deals = new List<Deal>();
    foreach (var g in wishlist.Where(g => g.Store == "Steam" && !string.IsNullOrEmpty(g.AppId)).Take(40)) Program.Try(() => {
      var json = Web.Get("https://store.steampowered.com/api/appdetails?appids=" + g.AppId + "&cc=us&filters=price_overview");
      var data = Json.At(Json.Parse(json), g.AppId + ".data.price_overview");
      if (data == null) return;
      var disc = Json.At(data, "discount_percent");
      int pct = disc is double ? (int)(double)disc : 0;
      if (pct <= 0) return;
      var final = Json.At(data, "final_formatted") as string;
      var init = Json.At(data, "initial_formatted") as string;
      deals.Add(new Deal { Title = g.Name, Store = "Steam", IsFree = false,
        Note = "-" + pct + "%   " + final + (string.IsNullOrEmpty(init) ? "" : "   (was " + init + ")"),
        Url = "https://store.steampowered.com/app/" + g.AppId });
    });
    return deals;
  }
}

class DealsWindow : Form {
  readonly List<Game> wishlist;
  FlowLayoutPanel list;

  DealsWindow(List<Game> wishlistGames) {
    wishlist = wishlistGames ?? new List<Game>();
    Text = "Free games & deals"; ClientSize = new Size(580, 560); StartPosition = FormStartPosition.CenterParent;
    FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10); ShowInTaskbar = false;
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
    Native.BlackTitleBar(this);

    Controls.Add(new Label { Text = "\uD83C\uDF81  Free games right now, and your wishlist games on sale.", Location = new Point(18, 16), AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Font(9) });
    list = new FlowLayoutPanel { Location = new Point(16, 48), Size = new Size(548, 496), BackColor = Theme.Bg, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
    Controls.Add(list);
    Loading("Checking for free games and deals\u2026");
    Load();
  }

  void Loading(string text) {
    list.Controls.Clear();
    list.Controls.Add(new Label { Text = text, AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Font(9.5f), Margin = new Padding(4, 10, 0, 0) });
  }

  void Load() {
    System.Threading.ThreadPool.QueueUserWorkItem(delegate {
      List<Deal> free = null, sale = null;
      Program.Try(() => free = Deals.EpicFree());
      Program.Try(() => sale = Deals.SteamWishlist(wishlist));
      Program.Try(() => BeginInvoke((Action)(() => Fill(free ?? new List<Deal>(), sale ?? new List<Deal>()))));
    });
  }

  void Header(string text) {
    list.Controls.Add(new Label { Text = text, AutoSize = true, ForeColor = Color.White, Font = Theme.Font(11, FontStyle.Bold), Margin = new Padding(2, 10, 0, 6) });
  }

  void Fill(List<Deal> free, List<Deal> sale) {
    list.Controls.Clear();
    Header("\uD83C\uDF81  Free now on Epic");
    if (free.Count == 0) list.Controls.Add(Note("Nothing free on Epic right now \u2014 check back next week."));
    else foreach (var d in free) list.Controls.Add(Row(d));

    Header("\uD83C\uDFF7\uFE0F  On sale from your wishlist");
    if (wishlist.Count(g => g.Store == "Steam") == 0) list.Controls.Add(Note("Add Steam games to your wishlist to track their prices here."));
    else if (sale.Count == 0) list.Controls.Add(Note("None of your wishlist games are discounted right now."));
    else foreach (var d in sale) list.Controls.Add(Row(d));
  }

  Label Note(string text) {
    return new Label { Text = text, AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Font(9), Margin = new Padding(4, 2, 0, 6) };
  }

  Panel Row(Deal d) {
    var row = new Panel { Size = new Size(524, 56), BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 8) };
    var chip = new Label { Text = d.Store, AutoSize = false, Size = new Size(56, 20), Location = new Point(12, 18), TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, BackColor = Theme.StoreColor(d.Store), Font = Theme.Font(8, FontStyle.Bold) };
    var name = new Label { Text = d.Title, Location = new Point(80, 9), AutoSize = true, ForeColor = Color.White, Font = Theme.Font(10, FontStyle.Bold) };
    var sub = new Label { Text = d.Label, Location = new Point(80, 31), AutoSize = true, ForeColor = d.IsFree ? Color.FromArgb(80, 230, 150) : Theme.Gold, Font = Theme.Font(8.75f, FontStyle.Bold) };
    var open = Theme.FlatButton(d.IsFree ? "Get it" : "View", 88, 30); open.Location = new Point(424, 13); open.BackColor = Theme.Accent; open.TextAlign = ContentAlignment.MiddleCenter; open.Padding = Padding.Empty;
    open.Click += delegate { Program.Try(() => Program.Open(d.Url)); };
    row.Controls.AddRange(new Control[] { chip, name, sub, open });
    return row;
  }

  public static void Open(IWin32Window owner, List<Game> wishlist) {
    using (var w = new DealsWindow(wishlist)) w.ShowDialog(owner);
  }
}
