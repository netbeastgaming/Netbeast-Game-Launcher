// Netbeast - the Store: every launcher's store in one window. Look a game up and see what each store asks for it, free games, sales and your wishlist.
// It's docked over your games (WebDock.cs), and so are the stores you open from it (StorePage.cs). Buying happens on the store's own page: Netbeast never sees a card or a password.
// Prices are from CheapShark (public, no key). Its rules ask that links to prices go through cheapshark.com, which passes you on to the store.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

class ShopPrice
{
    public string Store,
        Url;
    public decimal Now,
        Before;
    public int Off
    {
        get { return Before > 0 && Now < Before ? (int)Math.Round((1 - Now / Before) * 100) : 0; }
    }
}

class ShopGame
{
    public string Id,
        Name,
        SteamId,
        Picture;
    public decimal Lowest = -1;
    public List<ShopPrice> Prices = new List<ShopPrice>();
}

class ShopPlace
{
    public string Name,
        Home,
        Search;
}

static class Shop
{
    // CheapShark's numbers for the stores that have a launcher. (It also follows shops that only sell keys: those are left out)
    static readonly Dictionary<string, string> Numbers = new Dictionary<string, string>
    {
        { "1", "Steam" },
        { "25", "Epic" },
        { "7", "GOG" },
        { "13", "Ubisoft" },
        { "30", "IndieGala" },
    };
    static string Ids
    {
        get { return string.Join(",", Numbers.Keys.ToArray()); }
    }

    public static bool HasPrices(string store)
    {
        return Numbers.ContainsValue(store);
    }

    static ShopPlace P(string name, string home, string search)
    {
        return new ShopPlace
        {
            Name = name,
            Home = home,
            Search = search,
        };
    }

    // Search: where a name can be put at the end
    public static readonly ShopPlace[] Places =
    {
        P("Steam", "https://store.steampowered.com/", "https://store.steampowered.com/search/?term="),
        P("Epic", "https://store.epicgames.com/en-US/", "https://store.epicgames.com/en-US/browse?sortBy=relevancy&q="),
        P("GOG", "https://www.gog.com/en/games", "https://www.gog.com/en/games?query="),
        P("Xbox", "https://www.xbox.com/en-US/games/pc", "https://www.xbox.com/en-US/search/results?q="),
        P("Ubisoft", "https://store.ubisoft.com/", null),
        P("EA", "https://www.ea.com/games", null),
        P("Battle.net", "https://shop.battle.net/", null),
        P("Rockstar", "https://store.rockstargames.com/", null),
        P("Amazon", "https://luna.amazon.com/claims/home", null),
        P("Humble", "https://www.humblebundle.com/store", "https://www.humblebundle.com/store/search?search="),
        P("itch.io", "https://itch.io/games", "https://itch.io/search?q="),
        P("Minecraft", "https://www.minecraft.net/en-us/store", null),
        P("Roblox", "https://www.roblox.com/", null),
        P("Riot Games", "https://www.riotgames.com/en", null),
        P("HoYoPlay", "https://hoyoplay.hoyoverse.com/", null),
        P("Meta Quest", "https://www.meta.com/experiences/", null),
        P("Google Play", "https://play.google.com/store/games?device=windows", null),
        P("Game Jolt", "https://gamejolt.com/games", "https://gamejolt.com/search?q="),
        P("IndieGala", "https://www.indiegala.com/store", null),
        P("STOVE", "https://store.onstove.com/", null),
        P("Viveport", "https://www.viveport.com/", null),
        P("Big Fish", "https://www.bigfishgames.com/", null),
        P("Legacy Games", "https://legacygames.com/", null),
        P("LoadingBay", "https://store.loadingbay.com/", null),
    };

    public static Func<string, string> Ask = path =>
    {
        using (var w = Web.Client())
        {
            w.Headers[HttpRequestHeader.UserAgent] = "Netbeast/" + Program.Version + " (github.com/netbeastgaming/Netbeast-Game-Launcher)";
            return w.DownloadString("https://www.cheapshark.com/api/1.0/" + path);
        }
    };

    static decimal Money(object v)
    {
        decimal d;
        return decimal.TryParse(v as string, NumberStyles.Number, CultureInfo.InvariantCulture, out d) ? d : -1;
    }

    static string S(object o, string at)
    {
        return Json.At(o, at) as string ?? "";
    }

    static ShopPrice Price(object d, string now, string before)
    {
        string store;
        if (!Numbers.TryGetValue(S(d, "storeID"), out store) || S(d, "dealID") == "" || Money(Json.At(d, now)) < 0)
            return null;
        return new ShopPrice
        {
            Store = store,
            Now = Money(Json.At(d, now)),
            Before = Money(Json.At(d, before)),
            Url = "https://www.cheapshark.com/redirect?dealID=" + Uri.EscapeDataString(Uri.UnescapeDataString(S(d, "dealID"))),
        };
    }

    public static string Show(decimal p)
    {
        return p == 0 ? "Free" : "$" + p.ToString("0.00", CultureInfo.InvariantCulture);
    }

    // A name without the parts that differ between stores
    public static string Bare(string name)
    {
        return Regex.Replace(
            Regex.Replace((name ?? "").ToLowerInvariant().Replace("&", "and"), "[\u2122\u00AE\u00A9]", ""),
            "[^\\p{L}\\p{N}]",
            ""
        );
    }

    // Background thread
    public static List<ShopGame> Find(string name)
    {
        var found = new List<ShopGame>();
        foreach (var x in Json.Parse(Ask("games?limit=25&title=" + Uri.EscapeDataString(name))) as List<object> ?? new List<object>())
            if (S(x, "gameID") != "")
                found.Add(
                    new ShopGame
                    {
                        Id = S(x, "gameID"),
                        Name = S(x, "external"),
                        SteamId = S(x, "steamAppID"),
                        Picture = S(x, "thumb"),
                    }
                );
        if (found.Count == 0)
            return found;
        var all = Json.Parse(Ask("games?ids=" + string.Join(",", found.Select(g => g.Id).ToArray()))) as Dictionary<string, object>;
        if (all == null)
            return new List<ShopGame>();
        foreach (var g in found)
        {
            object o;
            if (!all.TryGetValue(g.Id, out o))
                continue;
            g.Lowest = Money(Json.At(o, "cheapestPriceEver.price"));
            g.Prices = (Json.At(o, "deals") as List<object> ?? new List<object>())
                .Select(d => Price(d, "price", "retailPrice"))
                .Where(p => p != null)
                .OrderBy(p => p.Now)
                .ToList();
        }
        var want = Bare(name);
        return found
            .Where(g => g.Prices.Count > 0)
            .OrderBy(g =>
                Bare(g.Name) == want ? 0
                : Bare(g.Name).StartsWith(want) ? 1
                : 2
            )
            .ToList(); // (in each group, the order they came in)
    }

    static List<ShopGame> Read(string answer)
    {
        var o = new List<ShopGame>();
        foreach (var d in Json.Parse(answer) as List<object> ?? new List<object>())
        {
            var p = Price(d, "salePrice", "normalPrice");
            if (p == null)
                continue;
            var id = S(d, "gameID");
            var g = o.FirstOrDefault(x => x.Id == id);
            if (g == null)
                o.Add(
                    g = new ShopGame
                    {
                        Id = id,
                        Name = S(d, "title"),
                        SteamId = S(d, "steamAppID"),
                        Picture = S(d, "thumb"),
                    }
                );
            if (!g.Prices.Any(x => x.Store == p.Store))
                g.Prices.Add(p);
        }
        foreach (var g in o)
            g.Prices = g.Prices.OrderBy(p => p.Now).ToList();
        return o;
    }

    // Well-liked games with the biggest price drops. (Free ones are shown on their own)
    public static List<ShopGame> Sales()
    {
        return Read(Ask("deals?storeID=" + Ids + "&onSale=1&steamRating=80&pageSize=60"))
            .Where(g => g.Prices[0].Now > 0 && g.Prices[0].Off >= 20)
            .Take(24)
            .ToList();
    }

    // On sale, out of these names
    public static List<ShopGame> OnSale(IEnumerable<string> names)
    {
        var o = new List<ShopGame>();
        foreach (var n in names.Take(15))
            Program.Try(() =>
            {
                var g = Read(Ask("deals?storeID=" + Ids + "&onSale=1&exact=1&pageSize=10&title=" + Uri.EscapeDataString(n)))
                    .FirstOrDefault(x => Bare(x.Name) == Bare(n));
                if (g != null)
                    o.Add(g);
            });
        return o;
    }

    static string PictureFile(string url)
    {
        return Path.Combine(Program.DataDir, "shop", Regex.Replace(Regex.Replace(url, "\\?.*$", ""), "[^A-Za-z0-9]", "_") + ".img");
    }

    static readonly object pics = new object();

    // Kept two weeks. Background thread
    public static Image Picture(string url)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith("https://"))
            return null;
        var f = PictureFile(url.Length > 180 ? url.Substring(url.Length - 180) : url);
        try
        {
            byte[] b;
            if (File.Exists(f))
                b = File.ReadAllBytes(f);
            else
            {
                b = Web.Bytes(url);
                if (b.Length > 3000000)
                    return null;
                lock (pics)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(f));
                    File.WriteAllBytes(f, b);
                }
            }
            using (var m = new MemoryStream(b))
            using (var i = Image.FromStream(m))
                return new Bitmap(i, 138, 52);
        }
        catch
        {
            return null;
        }
    }

    public static void Tidy()
    {
        Program.Try(() =>
        {
            var d = Path.Combine(Program.DataDir, "shop");
            if (Directory.Exists(d))
                foreach (var f in Directory.GetFiles(d, "*.img"))
                    if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-14))
                        File.Delete(f);
        });
    }
}

// The Store and, over it, the store's own page you opened from it
class ShopDock : Panel
{
    static WebDock dock;
    static ShopDock here;
    readonly ShopView shop;
    IStorePage page; // the one you're on
    readonly Dictionary<string, IStorePage> pages = new Dictionary<string, IStorePage>(); // by browser profile

    ShopDock(Func<List<Game>> all)
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Bg;
        shop = new ShopView(all, Go, SignOut) { Dock = DockStyle.Fill };
        Controls.Add(shop);
    }

    // look: a game to look up right away, or null
    public static void Open(Func<List<Game>> all, string look)
    {
        bool fresh = dock == null || !dock.Alive,
            showing = !fresh && here.Visible;
        if (fresh)
        {
            var h = here = new ShopDock(all);
            var d = dock = new WebDock(
                "Store",
                h,
                Theme.Bg,
                700,
                new Size(1100, 760),
                false,
                () => Settings.StoreDocked,
                on => Settings.StoreDocked = on
            );
            d.Pane.Note = null;
            d.Pane.Title = "\uD83D\uDED2  Store";
            d.FocusPage = () =>
            {
                if (h.page != null)
                    h.page.Focus();
            };
            d.Gone += delegate
            {
                if (dock != d)
                    return;
                dock = null;
                here = null;
            };
        }
        dock.Show();
        if (look != null)
        {
            here.ToShop();
            here.shop.LookUp(look);
        }
        else if (fresh)
            here.shop.Home();
        else if (showing)
            here.ToShop(); // "Store" again while a store is open: back to all of them
        else
            here.shop.Again();
    }

    // A store's page, over the Store. Where there's no browser part to show it with, your own browser
    // Steam's store shares Steam chat's profile, so one sign-in is enough for both
    void Go(string url, string store)
    {
        if (!Program.Linux)
            try
            {
                bool steamApp = store == "Steam" && SteamDock.Use; // the same choice as for the chat
                var profile =
                    steamApp ? "Steam app"
                    : store == "Steam" || StorePage.OwnFolder(store) ? store
                    : "Stores";
                if (!pages.TryGetValue(profile, out page))
                {
                    pages[profile] = page = steamApp
                        ? new SteamStorePage(ToShop)
                        : StorePage.Make(profile, ToShop, full => dock.Later(() => dock.FullScreen(full)));
                    page.Failed += again =>
                    {
                        Drop();
                        if (again != null)
                            Program.Try(() => Program.Open(again));
                    };
                    Controls.Add(page.Control);
                }
                page.Control.Visible = true;
                page.Control.BringToFront();
                shop.Visible = false;
                page.Open(url, store);
                return;
            }
            catch (Exception x)
            {
                Program.Try(() => SpotifyHost.Log("a store couldn't open: " + x.Message));
                Drop();
            }
        Program.Try(() => Program.Open(url));
    }

    void ToShop()
    {
        shop.Visible = true;
        if (page == null)
            return;
        page.Control.Visible = false;
        page.Leave();
        page = null;
    }

    void Drop()
    {
        page = null;
        shop.Visible = true;
        var all = pages.Values.ToArray();
        pages.Clear();
        foreach (var p in all)
            p.Control.Dispose();
    }

    // Settings signs out of a store: its page here lets go of the files
    public static void LetGo()
    {
        if (here != null && !here.IsDisposed)
            here.Drop();
    }

    void SignOut()
    {
        var f = FindForm();
        if (
            f == null
            || MessageBox.Show(
                f,
                "Sign out of every store you signed in to here? It also signs you out of Steam\u2019s web chat in Netbeast. Your game lists stay. Your browser and the launchers aren\u2019t affected.",
                "Store",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            ) != DialogResult.Yes
        )
            return;
        Drop();
        SteamChat.Quit();
        foreach (var own in new[] { "EA", "Ubisoft", "Amazon" })
            StoreSignInWindow.ClearFolder(own); // your game lists stay
        Settings.EpicStoreSignIn = false; // and it stays that way
        Settings.Save();
        Action<bool> done = gone =>
        {
            if (!IsDisposed)
                shop.SignedIn(!gone);
            MessageBox.Show(
                f,
                gone
                    ? "You\u2019re signed out of the stores in Netbeast."
                    : "The stores\u2019 files are still in use. Close Netbeast, open it again, and try once more.",
                "Store"
            );
        };
        WebPages.Forget("Stores", f, one => WebPages.Forget("Steam", f, two => done(one && two)));
    }
}

// The Store itself
class ShopView : Panel
{
    readonly Action<string, string> go;
    readonly Button signOut;

    class Front
    {
        public List<ShopGame> Free,
            Wanted,
            Sales;
        public DateTime At;
        public string For = "";
    }

    static Front front; // the first page, kept for half an hour
    readonly Func<List<Game>> owned;
    List<Game> library = new List<Game>();
    readonly HashSet<string> have = new HashSet<string>(),
        haveSteam = new HashSet<string>();
    readonly Dictionary<string, string> where = new Dictionary<string, string>();
    readonly FlowLayoutPanel list = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(16, 4, 0, 12),
        },
        places = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            Width = 176,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(14, 4, 0, 10),
        };
    readonly TextBox box = new TextBox
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        Font = Theme.Font(11),
    };
    readonly Button back;
    int turn;

    public ShopView(Func<List<Game>> all, Action<string, string> open, Action signOutNow)
    {
        owned = all;
        go = open;
        Font = Theme.Font(10);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        var head = new Panel { Dock = DockStyle.Top, Height = 38 };
        head.Controls.Add(
            new Label
            {
                Text = "Every launcher\u2019s store in one place. You buy on the store\u2019s own page.",
                AutoSize = true,
                ForeColor = Theme.Dim,
                Font = Theme.Font(9),
                Location = new Point(18, 12),
                UseMnemonic = false,
            }
        );
        var bar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 50,
            Padding = new Padding(16, 4, 16, 10),
        };
        var card = new Card
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.PanelHi,
            Padding = new Padding(10, 7, 10, 4),
        };
        box.BackColor = Theme.PanelHi;
        box.ForeColor = Color.White;
        Theme.Placeholder(box, "Look up a game and compare prices");
        card.Controls.Add(box);
        var find = Theme.FlatButton("Search", 96, 36);
        find.Dock = DockStyle.Right;
        find.BackColor = Theme.Accent;
        find.TextAlign = ContentAlignment.MiddleCenter;
        find.Padding = Padding.Empty;
        find.Click += delegate
        {
            Search(box.Text);
        };
        back = Theme.FlatButton("\u2190  Back", 90, 36);
        back.Dock = DockStyle.Left;
        back.BackColor = Theme.PanelHi;
        back.TextAlign = ContentAlignment.MiddleCenter;
        back.Padding = Padding.Empty;
        back.Visible = false;
        back.Click += delegate
        {
            box.Text = "";
            Home();
        };
        bar.Controls.Add(card);
        bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
        bar.Controls.Add(find);
        bar.Controls.Add(back);
        box.KeyDown += (o, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Search(box.Text);
            }
        };

        places.Controls.Add(
            new Label
            {
                Text = "Open a store",
                AutoSize = true,
                ForeColor = Theme.Dim,
                Font = Theme.Font(9, FontStyle.Bold),
                Margin = new Padding(2, 4, 0, 6),
            }
        );
        foreach (var p in Shop.Places)
        {
            var x = p;
            var b = Theme.MenuButton(Label(p.Name), 138, 28);
            b.Margin = new Padding(0, 0, 0, 2);
            b.Font = Theme.Font(9.5f);
            b.Padding = new Padding(22, 0, 0, 0);
            b.UseMnemonic = false;
            b.Click += delegate
            {
                go(x.Home, x.Name);
            };
            b.Paint += (o, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var s = new SolidBrush(Theme.StoreColor(x.Name)))
                    e.Graphics.FillEllipse(s, 8, b.Height / 2 - 4, 8, 8);
            };
            places.Controls.Add(b);
        }
        signOut = Theme.FlatButton("Sign out of stores", 138, 28);
        signOut.TextAlign = ContentAlignment.MiddleCenter;
        signOut.Padding = Padding.Empty;
        signOut.Font = Theme.Font(9);
        signOut.BackColor = Theme.PanelHi;
        signOut.Margin = new Padding(0, 10, 0, 0);
        signOut.Click += delegate
        {
            signOutNow();
        };
        places.Controls.Add(signOut);
        SignedIn(WebPages.Used("Stores") || WebPages.Used("Steam"));
        VisibleChanged += delegate
        {
            if (Visible)
                SignedIn(WebPages.Used("Stores") || WebPages.Used("Steam"));
        };
        Controls.Add(list);
        Controls.Add(places);
        Controls.Add(bar);
        Controls.Add(head);
        list.Resize += delegate
        {
            Fit();
        };
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                Shop.Tidy();
            }
        );
    }

    static string Label(string store)
    {
        return store == "Epic" ? "Epic Games"
            : store == "Amazon" ? "Amazon Luna"
            : store == "EA" ? "EA"
            : store;
    }

    int Wide
    {
        get { return Math.Max(480, list.Width - 30 - SystemInformation.VerticalScrollBarWidth); }
    }

    void Fit()
    {
        int w = Wide;
        foreach (Control c in list.Controls)
            if (c is Card)
                c.Width = w;
            else if (c.Tag as string == "note")
                c.MaximumSize = new Size(w, 0);
    }

    void Clear()
    {
        list.SuspendLayout();
        var old = list.Controls.Cast<Control>().ToArray();
        list.Controls.Clear();
        foreach (var c in old)
            c.Dispose();
        list.ResumeLayout();
    }

    void Title(string t)
    {
        list.Controls.Add(
            new Label
            {
                Text = t,
                AutoSize = true,
                Font = Theme.Font(12, FontStyle.Bold),
                Margin = new Padding(2, 12, 0, 6),
                UseMnemonic = false,
            }
        );
    }

    void Say(string t)
    {
        list.Controls.Add(
            new Label
            {
                Text = t,
                AutoSize = true,
                MaximumSize = new Size(Wide, 0),
                ForeColor = Theme.Dim,
                Font = Theme.Font(9.5f),
                Margin = new Padding(3, 2, 0, 8),
                Tag = "note",
                UseMnemonic = false,
            }
        );
    }

    void Later(int mine, Action act)
    {
        Program.Try(
            () =>
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (!IsDisposed && mine == turn)
                                act();
                        }
                    )
                )
        );
    }

    // ---------- the first page ----------
    List<string> Wants()
    {
        return library
            .Where(g => Settings.Wishlist.Contains(g.Key) && g.Store != "Steam")
            .Select(g => g.Name)
            .Concat(Settings.WishlistExtra)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // What you have can change while the Store is open
    void Look()
    {
        library = owned();
        have.Clear();
        haveSteam.Clear();
        where.Clear();
        foreach (var g in library)
        {
            var b = Shop.Bare(g.Name);
            if (b == "")
                continue;
            if (have.Add(b))
                where[b] = g.Store;
            if (g.Store == "Steam" && !string.IsNullOrEmpty(g.AppId))
                haveSteam.Add(g.AppId);
        }
    }

    // Shown again after a while: the first page gets new prices when they're old. A search stays as it was
    public void Again()
    {
        if (!back.Visible && (front == null || DateTime.UtcNow - front.At > TimeSpan.FromMinutes(30)))
            Home();
    }

    // There may be sign-ins to forget
    public void SignedIn(bool maybe)
    {
        signOut.Visible = maybe;
    }

    public void LookUp(string name)
    {
        box.Text = name;
        Search(name);
    }

    public void Home()
    {
        int mine = ++turn;
        Look();
        back.Visible = false;
        var steam = library.Where(g => g.Store == "Steam" && Settings.Wishlist.Contains(g.Key)).ToList();
        var names = Wants();
        var key = string.Join("|", names.Concat(steam.Select(g => g.Key)).ToArray());
        if (front != null && front.For == key && DateTime.UtcNow - front.At < TimeSpan.FromMinutes(30))
        {
            ShowFront(front);
            return;
        }
        Clear();
        Say("Looking at the stores\u2026");
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                var f = new Front { For = key, At = DateTime.UtcNow };
                Program.Try(() => f.Sales = Shop.Sales());
                Program.Try(
                    () =>
                        f.Free = Deals
                            .EpicFree()
                            .Select(d => new ShopGame
                            {
                                Name = d.Title,
                                Lowest = -1,
                                Id = d.Label,
                                Picture = d.Picture,
                                Prices =
                                {
                                    new ShopPrice { Store = d.Store, Url = d.Url },
                                },
                            })
                            .ToList()
                );
                f.Wanted = Shop.OnSale(names);
                Program.Try(() =>
                {
                    foreach (var d in Deals.SteamWishlist(steam))
                        f.Wanted.Add(
                            new ShopGame
                            {
                                Name = d.Title,
                                Id = d.Note,
                                Prices =
                                {
                                    new ShopPrice
                                    {
                                        Store = "Steam",
                                        Url = d.Url,
                                        Now = -1,
                                    },
                                },
                            }
                        );
                });
                Later(
                    mine,
                    () =>
                    {
                        if (f.Sales != null)
                            front = f;
                        ShowFront(f);
                    }
                );
            }
        );
    }

    void ShowFront(Front f)
    {
        Clear();
        list.SuspendLayout();
        bool wants = Settings.WishlistExtra.Count > 0 || library.Any(g => Settings.Wishlist.Contains(g.Key));
        Title("\uD83C\uDF81  Free to keep on Epic");
        if (f.Free == null || f.Free.Count == 0)
            Say("Nothing free on Epic right now. New ones usually come on Thursdays.");
        else
            foreach (var g in f.Free)
                list.Controls.Add(Row(g));
        Title("\u2665  On sale from your wishlist");
        if (f.Wanted.Count > 0)
            foreach (var g in f.Wanted)
                list.Controls.Add(Row(g));
        else
            Say(
                wants
                    ? "Nothing on your wishlist is on sale right now."
                    : "Look up a game and click its heart: when it\u2019s on sale, it shows up here."
            );
        Title("\uD83C\uDFF7  Good games on sale");
        if (f.Sales == null)
            Say("Couldn\u2019t get the prices. Check your internet connection and open the store again.");
        else
            foreach (var g in f.Sales.Where(g => !Have(g)).Take(16))
                list.Controls.Add(Row(g));
        End();
        list.ResumeLayout();
        Fit();
    }

    void End()
    {
        Say("Prices are in US dollars, from CheapShark, and can be a little behind. The store\u2019s own page has the final price.");
    }

    // ---------- looking a game up ----------
    void Search(string name)
    {
        name = name.Trim();
        if (name == "")
        {
            Home();
            return;
        }
        int mine = ++turn;
        Look();
        back.Visible = true;
        Clear();
        Say("Asking every store for \u201C" + name + "\u201D\u2026");
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                List<ShopGame> found = null;
                string bad = null;
                try
                {
                    found = Shop.Find(name);
                }
                catch (WebException x)
                {
                    var r = x.Response as HttpWebResponse;
                    bad =
                        r != null && (int)r.StatusCode == 429
                            ? "That\u2019s a lot of searches at once. Wait a minute and try again."
                            : "Couldn\u2019t get the prices. Check your internet connection and try again.";
                }
                catch
                {
                    bad = "The price service gave an answer Netbeast can\u2019t read. Try again later.";
                }
                Later(
                    mine,
                    () =>
                    {
                        Clear();
                        list.SuspendLayout();
                        if (bad != null)
                            Say(bad);
                        else if (found.Count == 0)
                            Say("None of the stores that share their prices sell \u201C" + name + "\u201D.");
                        else
                            foreach (var g in found)
                                list.Controls.Add(Row(g));
                        Elsewhere(name);
                        if (bad == null && found.Count > 0)
                            End();
                        list.ResumeLayout();
                        Fit();
                    }
                );
            }
        );
    }

    // The stores that don't share prices: their own search
    void Elsewhere(string name)
    {
        Title("Look for it in the other stores");
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            MaximumSize = new Size(Wide, 0),
            Margin = new Padding(0, 0, 0, 8),
            Tag = "note",
        };
        foreach (var p in Shop.Places.Where(p => p.Search != null && !Shop.HasPrices(p.Name)))
        {
            var url = p.Search + Uri.EscapeDataString(name);
            var store = p.Name;
            var b = Theme.FlatButton(Label(p.Name), 104, 30);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.BackColor = Theme.StoreColor(p.Name);
            b.Font = Theme.Font(9, FontStyle.Bold);
            b.Margin = new Padding(0, 0, 8, 8);
            b.Click += delegate
            {
                go(url, store);
            };
            row.Controls.Add(b);
        }
        list.Controls.Add(row);
        Say("EA, Battle.net, Rockstar and the rest only sell their own games: open them on the left.");
    }

    bool Have(ShopGame g)
    {
        return have.Contains(Shop.Bare(g.Name)) || (!string.IsNullOrEmpty(g.SteamId) && haveSteam.Contains(g.SteamId));
    }

    Card Row(ShopGame g)
    {
        var c = new Card
        {
            Size = new Size(Wide, 72),
            BackColor = Theme.Panel,
            Margin = new Padding(0, 0, 0, 8),
        };
        bool pic = !string.IsNullOrEmpty(g.Picture),
            free = g.Prices.Count == 1 && g.Prices[0].Now == 0;
        int x = pic ? 162 : 16;
        if (pic)
        {
            var p = new PictureBox
            {
                Location = new Point(12, 10),
                Size = new Size(138, 52),
                BackColor = Theme.PanelHi,
            };
            c.Controls.Add(p);
            p.Disposed += delegate
            {
                if (p.Image != null)
                    p.Image.Dispose();
            };
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    if (p.IsDisposed)
                        return;
                    var i = Shop.Picture(g.Picture);
                    if (i == null)
                        return;
                    try
                    {
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (p.IsDisposed)
                                        i.Dispose();
                                    else
                                        p.Image = i;
                                }
                            )
                        );
                    }
                    catch
                    {
                        i.Dispose();
                    }
                }
            );
        }
        bool mine = Have(g);
        string at;
        where.TryGetValue(Shop.Bare(g.Name), out at);
        var under =
            mine ? "\u2713  You have it" + (at != null ? " on " + at : " on Steam")
            : g.Prices[0].Now < 0 || (free && g.Id.StartsWith("Free")) ? g.Id
            : g.Lowest > 0 ? (g.Prices[0].Now <= g.Lowest ? "Its lowest price ever" : "Lowest ever: " + Shop.Show(g.Lowest))
            : "";
        var name = new Label
        {
            Text = g.Name,
            AutoSize = false,
            AutoEllipsis = true,
            Font = Theme.Font(10.5f, FontStyle.Bold),
            UseMnemonic = false,
        };
        var line = new Label
        {
            Text = under,
            AutoSize = false,
            AutoEllipsis = true,
            Font = Theme.Font(9),
            UseMnemonic = false,
            ForeColor =
                mine ? Color.FromArgb(120, 200, 255)
                : under.StartsWith("Its lowest") || free ? Color.FromArgb(80, 230, 150)
                : Theme.Dim,
        };
        var buttons = new List<Button>();
        foreach (var p in g.Prices.Take(5))
        {
            var q = p;
            var b = Theme.FlatButton("", 84, 46);
            b.BackColor = Theme.StoreColor(q.Store);
            b.AccessibleName = Label(q.Store) + " " + (q.Now < 0 ? "" : Shop.Show(q.Now));
            b.Click += delegate
            {
                go(
                    q.Url
                        + (
                            q.Store == "Steam" && !string.IsNullOrEmpty(g.SteamId) && !SteamChat.IsSteam(q.Url) ? "#steam=" + g.SteamId : ""
                        ),
                    q.Store
                );
            };
            bool best = buttons.Count == 0 && g.Prices.Count > 1 && g.Prices[1].Now > q.Now;
            b.Paint += (o, e) =>
            {
                TextRenderer.DrawText(
                    e.Graphics,
                    Label(q.Store) + (q.Off > 0 ? "  -" + q.Off + "%" : ""),
                    Theme.Font(7.5f),
                    new Rectangle(0, 5, b.Width, 15),
                    Color.FromArgb(225, 230, 240),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding
                );
                TextRenderer.DrawText(
                    e.Graphics,
                    q.Now < 0 ? "See it"
                        : free ? "Get it"
                        : Shop.Show(q.Now),
                    Theme.Font(11, FontStyle.Bold),
                    new Rectangle(0, 20, b.Width, 22),
                    Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding
                );
                if (best)
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using (var pen = new Pen(Color.FromArgb(80, 230, 150), 2))
                    using (var path = Theme.Round(new RectangleF(1.5f, 1.5f, b.Width - 4, b.Height - 4), 6))
                        e.Graphics.DrawPath(pen, path);
                }
            };
            b.Width = 96;
            buttons.Add(b);
            c.Controls.Add(b);
        }
        var heart = Theme.FlatButton("", 32, 46);
        heart.BackColor = Theme.PanelHi;
        heart.TextAlign = ContentAlignment.MiddleCenter;
        heart.Padding = Padding.Empty;
        heart.Font = Theme.Font(13);
        heart.UseMnemonic = false;
        Func<bool> on = () => Settings.WishlistExtra.Any(w => w.Equals(g.Name, StringComparison.OrdinalIgnoreCase));
        Action paint = () =>
        {
            heart.Text = on() ? "\u2665" : "\u2661";
            heart.ForeColor = on() ? Color.FromArgb(255, 90, 120) : Color.White;
            heart.AccessibleName = on() ? "Remove from wishlist" : "Add to wishlist";
        };
        paint();
        heart.Click += delegate
        {
            if (on())
                Settings.WishlistExtra.RemoveAll(w => w.Equals(g.Name, StringComparison.OrdinalIgnoreCase));
            else
                Settings.WishlistExtra.Add(g.Name);
            Settings.Save();
            paint();
        };
        heart.Visible = !mine;
        if (!mine)
            c.Controls.Add(heart);
        c.Controls.Add(name);
        c.Controls.Add(line);
        Action place = () =>
        {
            int r = c.Width - 12;
            if (!mine)
            {
                heart.Location = new Point(r - 32, 13);
                r -= 40;
            }
            for (int i = buttons.Count - 1; i >= 0; i--)
            {
                buttons[i].Location = new Point(r - buttons[i].Width, 13);
                r -= buttons[i].Width + 6;
            }
            int w = Math.Max(60, r - x - 6);
            name.SetBounds(x, 15, w, 22);
            line.SetBounds(x, 38, w, 20);
        };
        c.Resize += delegate
        {
            place();
        };
        place();
        return c;
    }

    protected override void Dispose(bool all)
    {
        turn++;
        base.Dispose(all);
    }
}
