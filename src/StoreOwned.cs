// Netbeast - the Epic, Amazon, EA and Ubisoft games you own but haven't installed. (Steam's are in SteamOwned.cs, GOG's in Gog.cs.)
// Epic: with the Epic sign-in from Settings. EA and Ubisoft: you sign in on their own page in StoreSignInWindow, and that page hands over the list of your games:
// no password and no key ever reaches Netbeast. The lists are kept in owned-<store>.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class StoreOwned
{
    public class Own
    {
        public string Id = "",
            Name = "",
            Link = "",
            Ns = "",
            Item = "";
    } // Link: what to install it with (Ubisoft: its number, EA: its content id)

    static readonly object gate = new object(),
        asking = new object();
    static readonly Dictionary<string, List<Own>> lists = new Dictionary<string, List<Own>>();
    static readonly Dictionary<string, Game> cards = new Dictionary<string, Game>();
    static DateTime epicAt = DateTime.MinValue,
        amazonAt = DateTime.MinValue;
    public static readonly string[] Stores = { "Epic", "EA", "Ubisoft", "Amazon" };
    public static event Action Changed;

    static string FileFor(string store)
    {
        return Path.Combine(Program.DataDir, "owned-" + store.ToLowerInvariant() + ".txt");
    }

    static List<Own> Load(string store)
    {
        List<Own> l;
        if (lists.TryGetValue(store, out l))
            return l;
        l = new List<Own>();
        Program.Try(() =>
        {
            if (File.Exists(FileFor(store)))
                foreach (var line in File.ReadAllLines(FileFor(store)))
                {
                    var p = line.Split('\t');
                    if (p.Length == 5 && p[1] != "")
                        l.Add(
                            new Own
                            {
                                Id = p[0],
                                Name = p[1],
                                Link = p[2],
                                Ns = p[3],
                                Item = p[4],
                            }
                        );
                }
        });
        lists[store] = l;
        return l;
    }

    static string Clean(string s)
    {
        return Regex.Replace(s ?? "", @"[\t\r\n]+", " ").Trim();
    }

    public static bool Has(string store)
    {
        lock (gate)
            return File.Exists(FileFor(store));
    }

    public static int Count(string store)
    {
        lock (gate)
            return Load(store).Count;
    }

    public static void Keep(string store, List<Own> now)
    {
        bool same;
        lock (gate)
        {
            var was = Load(store);
            same = Has(store) && was.Count == now.Count && now.All(n => was.Any(w => w.Id == n.Id && w.Name == n.Name && w.Link == n.Link));
            lists[store] = now;
            if (!same)
                Program.Try(() =>
                {
                    Directory.CreateDirectory(Program.DataDir);
                    File.WriteAllLines(
                        FileFor(store),
                        now.Select(o => string.Join("\t", new[] { o.Id, o.Name, o.Link, o.Ns, o.Item }.Select(Clean).ToArray())).ToArray()
                    );
                });
        }
        if (!same)
            Tell();
    }

    public static void Forget(string store)
    {
        lock (gate)
        {
            lists[store] = new List<Own>();
            if (store == "Epic")
                epicAt = DateTime.MinValue;
            Program.Try(() => File.Delete(FileFor(store)));
        }
        Tell();
    }

    static void Tell()
    {
        var c = Changed;
        if (c != null)
            Program.Try(() => c());
    }

    public static void AskAgain()
    {
        lock (gate)
            epicAt = DateTime.MinValue;
    }

    // Background thread: Epic's list, every few hours at most
    public static void Refresh()
    {
        lock (asking)
        {
            Program.Try(() =>
            {
                lock (gate)
                    if (Program.Linux || !AmazonAccount.SignedIn || DateTime.UtcNow - amazonAt < TimeSpan.FromHours(3))
                        return;
                Amazon();
            });
            lock (gate)
                if (DateTime.UtcNow - epicAt < TimeSpan.FromHours(3))
                    return;
            if (!EpicAccount.SignedIn)
                return;
            List<Own> all;
            try
            {
                all = EpicAccount.Library();
            }
            catch
            {
                return;
            } // offline, or the sign-in ran out: the last list stays
            if (all.Count == 0)
                return;
            lock (gate)
                epicAt = DateTime.UtcNow;
            // titles Netbeast doesn't know yet are looked up a few at a time, so starting an Epic game never has to wait for this
            var missing = all.Where(o => EpicArt.Find(o.Id, o.Ns, o.Item) == null).ToList();
            for (int i = 0; i < missing.Count; i += 10)
            {
                EpicArt.Ask(missing.Skip(i).Take(10).Select(o => new[] { o.Ns, o.Item }).ToList());
                Thread.Sleep(200);
                if (i % 60 == 50)
                    Keep("Epic", Named(all));
            }
            if (EpicAccount.SignedIn)
                Keep("Epic", Named(all));
        }
    }

    public static void Amazon()
    {
        var l = AmazonAccount.Library();
        lock (gate)
            amazonAt = DateTime.UtcNow;
        if (AmazonAccount.SignedIn)
            Keep("Amazon", l);
    }

    static List<Own> Named(List<Own> all)
    {
        var o = new List<Own>();
        var seen = new HashSet<string>();
        foreach (var x in all)
        {
            var i = EpicArt.Find(x.Id, x.Ns, x.Item);
            if (i == null || i.Extra || !seen.Add(x.Item))
                continue;
            o.Add(
                new Own
                {
                    Id = x.Id,
                    Name = i.Title,
                    Ns = x.Ns,
                    Item = x.Item,
                }
            );
        } // (add-ons are left out)
        return o;
    }

    static string Key(string name)
    {
        return Igdb.Key(Igdb.Clean(name ?? ""));
    }

    // The ones that aren't in this list of installed games. The same Game each time, so its cover is only loaded once.
    public static List<Game> NotInstalled(List<Game> games)
    {
        var o = new List<Game>();
        lock (gate)
            foreach (var store in Stores)
            {
                if (Program.Linux && store != "Epic")
                    continue;
                var here = games.Where(g => g.Store == store && !g.NotInstalled).ToList();
                var ids = new HashSet<string>(
                    here.SelectMany(g => new[] { g.AppId, g.EpicItem }).Where(s => !string.IsNullOrEmpty(s)),
                    StringComparer.OrdinalIgnoreCase
                );
                var names = new HashSet<string>(here.Select(g => Key(g.Name)).Where(k => k != ""));
                var seen = new HashSet<string>();
                foreach (var w in Load(store))
                {
                    if (
                        ids.Contains(w.Id)
                        || (w.Item != "" && ids.Contains(w.Item))
                        || (w.Link != "" && ids.Contains(w.Link))
                        || names.Contains(Key(w.Name))
                        || !seen.Add(w.Name)
                    )
                        continue;
                    Game g;
                    if (!cards.TryGetValue(store + w.Id, out g))
                        cards[store + w.Id] = g = new Game
                        {
                            Store = store,
                            AppId = w.Id,
                            NotInstalled = true,
                        };
                    g.Name = w.Name;
                    g.Target = InstallLink(store, w);
                    if (store == "Epic" || store == "Amazon")
                    {
                        g.EpicNs = w.Ns;
                        g.EpicItem = w.Item;
                    }
                    o.Add(g);
                }
            }
        return o;
    }

    // Epic's documented "installer" request; EA's and Ubisoft's own links. Ubisoft: only when its number is known, else its launcher is opened
    internal static string InstallLink(string store, Own w)
    {
        if (store == "Epic")
            return "com.epicgames.launcher://apps/"
                + (w.Ns != "" && w.Item != "" ? Uri.EscapeDataString(w.Ns) + "%3A" + Uri.EscapeDataString(w.Item) + "%3A" : "")
                + Uri.EscapeDataString(w.Id)
                + "?action=installer";
        if (store == "Amazon")
            return "amazon-games://";
        if (store == "EA")
            return "origin2://game/launch?offerIds=" + Uri.EscapeDataString(w.Link != "" ? w.Link : w.Id) + "&autoDownload=1";
        return Regex.IsMatch(w.Link, "^[0-9]+$") ? "uplay://install/" + w.Link : "uplay://";
    }

    // What the EA or Ubisoft page sent: {"ok":true,"games":[{"id","name","link"}]} or {"ok":false,"why":"..."}
    internal static List<Own> Read(string json, out string why)
    {
        why = null;
        var root = Json.Parse(json);
        var l = Json.At(root, "games") as List<object>;
        if (l == null)
        {
            why = Json.At(root, "why") as string ?? "no answer";
            return null;
        }
        var o = new List<Own>();
        var seen = new HashSet<string>();
        foreach (var g in l)
        {
            var id = Clean(Json.At(g, "id") as string);
            var name = Clean(Regex.Replace(Json.At(g, "name") as string ?? "", "[\u00AE\u2122\u00A9]", ""));
            if (id == "" || name == "" || !seen.Add(id))
                continue;
            o.Add(
                new Own
                {
                    Id = id,
                    Name = name,
                    Link = Clean(Json.At(g, "link") as string),
                }
            );
        }
        return o;
    }
}

// EA's or Ubisoft's own sign-in page. Once you're signed in, the page is asked for the list of your games and the window closes by itself.
class StoreSignInWindow : Form
{
    readonly string store;
    readonly Label note = new Label();
    readonly WebView2 view;
    bool done,
        went,
        asked;
    readonly System.Windows.Forms.Timer slow = new System.Windows.Forms.Timer { Interval = 30000 };

    public static string Folder(string store)
    {
        return Path.Combine(Program.DataDir, "store-signin", store.ToLowerInvariant());
    }

    static string Launcher(string store)
    {
        return store == "EA" ? "EA"
            : store == "Amazon" ? "Amazon"
            : "Ubisoft";
    }

    // true when the list was read. Window thread
    public static bool Open(IWin32Window owner, string store)
    {
        try
        {
            using (var w = new StoreSignInWindow(store))
            {
                w.ShowDialog(owner);
                return w.done;
            }
        }
        catch (Exception x)
        {
            MessageBox.Show(
                owner,
                "Couldn't open the sign-in page: " + x.Message,
                Launcher(store),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
            );
            return false;
        }
    }

    // Forgets the list and the page's own sign-in
    public static void SignOut(string store)
    {
        StoreOwned.Forget(store);
        ShopDock.LetGo();
        if (store == "Amazon")
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Program.Try(AmazonAccount.SignOut);
                }
            );
        ClearFolder(store);
    }

    // The page's own sign-in only
    public static void ClearFolder(string store)
    {
        var f = Folder(store);
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                for (int i = 0; i < 12 && Directory.Exists(f); i++)
                {
                    try
                    {
                        Directory.Delete(f, true);
                    }
                    catch
                    {
                        Thread.Sleep(700);
                    }
                }
            }
        );
    }

    StoreSignInWindow(string which)
    {
        store = which;
        Text = "Sign in to " + Launcher(store);
        ClientSize = new Size(560, 760);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        note.Dock = DockStyle.Top;
        note.Height = 46;
        note.Padding = new Padding(14, 0, 14, 0);
        note.TextAlign = ContentAlignment.MiddleLeft;
        note.ForeColor = Color.Gainsboro;
        note.Font = Theme.Font(9);
        note.UseMnemonic = false;
        note.Text = "Opening " + Launcher(store) + "\u2026";
        view = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Theme.Bg,
            Visible = false,
        };
        Controls.Add(view);
        Controls.Add(note);
        Shown += delegate
        {
            Start();
        };
        FormClosed += delegate
        {
            slow.Dispose();
            Program.Try(() => view.Dispose());
        };
        slow.Tick += delegate
        {
            slow.Stop();
            if (!done && asked)
                Say("This is taking a while. Close this window and try again in a minute.", true);
        };
    }

    void Say(string text, bool bad)
    {
        note.Text = text;
        note.ForeColor = bad ? Color.FromArgb(255, 170, 110) : Color.Gainsboro;
    }

    static string Host(string url)
    {
        Uri u;
        return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == "https" ? u.Host.ToLowerInvariant() : "";
    }

    // Ubisoft leaves its sign-in page for its shop front once you're in; staying on the sign-in page is what lets it hand over the list
    internal static bool ShopFront(string url)
    {
        var h = Host(url);
        return h == "ubisoft.com" || h == "www.ubisoft.com" || Regex.IsMatch(h, @"^[a-z]{2}(-[a-z]{2,3})?\.ubisoft\.com$");
    }

    async void Start()
    {
        try
        {
            if (store == "Amazon" && AmazonAccount.SignedIn)
            {
                AmazonIn(null);
                return;
            } // only the list again
            WebView2Files.PrepareLoader();
            Directory.CreateDirectory(Folder(store));
            var env = await CoreWebView2Environment.CreateAsync(null, Folder(store));
            if (IsDisposed)
                return;
            view.Visible = true;
            await view.EnsureCoreWebView2Async(env);
            if (IsDisposed)
                return;
            var web = view.CoreWebView2;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.IsPasswordAutosaveEnabled = false;
            web.WebMessageReceived += (o, e) =>
            {
                var h = Host(e.Source);
                if (h == (store == "EA" ? "www.ea.com" : "connect.ubisoft.com"))
                    Program.Try(() => Got(e.TryGetWebMessageAsString()));
            };
            web.NewWindowRequested += (o, e) =>
            {
                e.Handled = true;
                if (Host(e.Uri) != "")
                    web.Navigate(e.Uri);
            };
            if (store == "Amazon")
            {
                web.NavigationStarting += (o, e) =>
                {
                    var c = AmazonAccount.CodeIn(e.Uri);
                    if (c == "")
                        return;
                    e.Cancel = true;
                    AmazonIn(c);
                };
                web.NavigationCompleted += (o, e) =>
                {
                    if (!IsDisposed && !asked)
                        Say(
                            "Sign in on Amazon's own page below. Netbeast can't see your password. It shows up among your Amazon devices until you sign out here.",
                            false
                        );
                };
                web.Navigate(AmazonAccount.Begin());
                return;
            }
            web.NavigationStarting += (o, e) =>
            {
                if (store == "Ubisoft" && ShopFront(e.Uri))
                    e.Cancel = true;
            };
            web.LaunchingExternalUriScheme += (o, e) =>
            {
                e.Cancel = true;
            };
            web.NavigationCompleted += async (o, e) =>
            {
                if (IsDisposed)
                    return;
                if (!asked)
                    Say(
                        "Sign in on "
                            + Launcher(store)
                            + "'s own page below. Netbeast can't see your password and only gets the list of your games.",
                        false
                    );
                if (store == "EA" && e.IsSuccess && Host(web.Source) == "www.ea.com")
                {
                    asked = true;
                    if (!went)
                        Say("Checking if you're signed in\u2026", false);
                    else
                    {
                        Say("Reading your games\u2026", false);
                        slow.Start();
                    }
                    try
                    {
                        await web.ExecuteScriptAsync(Pages.Ea);
                    }
                    catch { }
                }
            };
            if (store == "Ubisoft")
                await web.AddScriptToExecuteOnDocumentCreatedAsync(Pages.Ubisoft);
            web.Navigate(store == "EA" ? "https://www.ea.com/" : Pages.UbisoftLogin);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Say("This needs Microsoft Edge WebView2, a free part of Windows. Install it from microsoft.com, then try again.", true);
        }
        catch (Exception x)
        {
            if (!IsDisposed)
                Say("Couldn't open the page: " + x.Message, true);
        }
    }

    void AmazonIn(string code)
    {
        if (asked)
            return;
        asked = true;
        view.Visible = false;
        Say("Reading your games\u2026", false);
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                string bad = null;
                try
                {
                    if (code != null)
                        AmazonAccount.Finish(code);
                    StoreOwned.Amazon();
                }
                catch (Exception x)
                {
                    bad = x.Message;
                }
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (IsDisposed)
                                        return;
                                    if (AmazonAccount.SignedIn)
                                    {
                                        done = true;
                                        DialogResult = DialogResult.OK;
                                        if (bad == null)
                                        {
                                            Close();
                                            return;
                                        }
                                    }
                                    Say(
                                        (
                                            AmazonAccount.SignedIn
                                                ? "You\u2019re signed in, but your games couldn\u2019t be read yet ("
                                                : "That didn\u2019t work ("
                                        )
                                            + bad.TrimEnd('.')
                                            + "). Close this window and try again.",
                                        true
                                    );
                                }
                            )
                        )
                );
            }
        );
    }

    void Got(string json)
    {
        if (done || IsDisposed || string.IsNullOrEmpty(json))
            return;
        string why;
        var list = StoreOwned.Read(json, out why);
        if (list != null)
        {
            done = true;
            StoreOwned.Keep(store, list);
            DialogResult = DialogResult.OK;
            Close();
            return;
        }
        if (why == "reading")
        {
            asked = true;
            Say("Reading your games\u2026", false);
            slow.Stop();
            slow.Start();
            return;
        }
        if (why == "login")
        {
            asked = false;
            if (went)
            {
                Say("EA says you're not signed in yet. Sign in below to carry on.", true);
            }
            went = true;
            view.CoreWebView2.Navigate(Pages.EaLogin);
            return;
        }
        UpdateNow.Log(store + " list: " + why);
        Say("Couldn't read your games (" + why + "). Close this window and try again.", true);
    }
}

// What's run inside EA's and Ubisoft's own pages: asks their own services for your games, and passes on ids and names only
static class Pages
{
    public const string EaLogin =
        "https://accounts.ea.com/connect/auth?response_type=code&client_id=EADOTCOM-WEB-SERVER&display=junoWeb/login&release_type=prod&redirect_uri=https%3A%2F%2Fwww.ea.com%2F";
    public const string UbisoftLogin = "https://connect.ubisoft.com/login?appId=1068ef52-dfd2-4e62-8ac9-37a47e6c0b78";
    const string Common =
        @"
    const send = o => window.chrome.webview.postMessage(JSON.stringify(o));
    const chunks = (a, n) => { const o = []; for (let i = 0; i < a.length; i += n) o.push(a.slice(i, i + n)); return o; };";

    public const string Ea =
        @"(async () => { if (window.nbBusy) return; window.nbBusy = true;"
        + Common
        + @"
    try {
      const key = await new Promise((yes, no) => {
        const before = window.handleToken, frame = document.createElement('iframe'); const wait = setTimeout(() => { frame.remove(); no(new Error('EA did not answer')); }, 15000);
        window.handleToken = h => { try { if (before) before(h); } catch (e) {} clearTimeout(wait); frame.remove(); window.handleToken = before; const p = new URLSearchParams(String(h || '').replace(/^#/, '')); if (p.get('access_token')) yes(p.get('access_token')); else no(new Error(p.get('error') === 'login_required' ? 'login' : (p.get('error') || 'no key'))); };
        frame.style.display = 'none'; frame.src = 'https://accounts.ea.com/connect/auth?client_id=DX_DROP_JS_WEB_APP&response_type=token&prompt=none&redirect_uri=' + encodeURIComponent('https://www.ea.com/static-pages/auth.html'); document.body.appendChild(frame);
      });
      send({ ok: false, why: 'reading' });
      const ask = async q => { const r = await fetch('https://service-aggregation-layer.juno.ea.com/graphql?query=' + encodeURIComponent(q), { headers: { Authorization: 'Bearer ' + key, 'x-client-id': 'EAX-JUNO-CLIENT', Accept: 'application/json' } }); if (!r.ok) throw new Error('EA answered ' + r.status); return (await r.json()).data || {}; };
      const d = await ask('query{me{ownedGameProducts(storefronts:[EA] locale:\""DEFAULT\"" paging:{limit:9999,next:null} orderBy:{field:NAME,direction:ASC} platforms:[PC]){items{id:originOfferId product{id name downloadable gameSlug trialDetails{trialType} baseItem(availabilities:[VISIBLE]){title gameType}}}}}}');
      const items = d.me && d.me.ownedGameProducts && d.me.ownedGameProducts.items; if (!Array.isArray(items)) throw new Error('EA sent no list');
      const by = new Map();
      for (const i of items) { const p = i && i.product; if (!p || !i.id) continue; const t = String((p.baseItem && p.baseItem.gameType) || '').toLowerCase(); if (t === 'extra_content' || t === 'expansion' || (p.trialDetails && p.trialDetails.trialType)) continue; const k = p.gameSlug || p.name; if (!by.has(k) || (p.downloadable && !by.get(k).dl)) by.set(k, { id: i.id, name: (p.baseItem && p.baseItem.title) || p.name, dl: !!p.downloadable, link: '' }); }
      const games = [...by.values()];
      for (const c of chunks(games, 25)) try { const o = await ask('query{legacyOffers(offerIds:' + JSON.stringify(c.map(g => g.id)) + ',locale:\""DEFAULT\""){offerId:id contentId}}'); for (const x of o.legacyOffers || []) { const g = c.find(y => y.id === x.offerId); if (g && x.contentId) g.link = String(x.contentId); } } catch (e) {}
      send({ ok: true, games: games.map(g => ({ id: g.id, name: g.name, link: g.link })) });
    } catch (e) { send({ ok: false, why: String((e && e.message) || e) }); } finally { window.nbBusy = false; }
  })();";

    public const string Ubisoft =
        @"(() => { if (window.top !== window || location.host !== 'connect.ubisoft.com') return;"
        + Common
        + @"
    const app = 'f68a4bb5-608a-4ff2-8123-be8ef797e0a6'; let tried = '', busy = false;
    const stored = () => { for (const k of ['PRODloginData', 'loginData']) try { const v = JSON.parse(localStorage.getItem(k) || 'null'), s = v && (v.payload || v); if (s && s.ticket && s.sessionId) return { ticket: s.ticket, id: s.sessionId }; } catch (e) {} return null; };
    const head = s => ({ Authorization: 'Ubi_v1 t=' + s.ticket, 'Ubi-SessionId': s.id, 'Ubi-AppId': app, 'Ubi-LocaleCode': 'en-US', 'Content-Type': 'application/json' });
    const renew = async s => { const r = await fetch('https://public-ubiservices.ubi.com/v2/profiles/sessions', { method: 'POST', headers: head(s), body: '{}' }); if (!r.ok) throw new Error('expired'); const j = await r.json(); if (!j.ticket) throw new Error('expired'); s.ticket = j.ticket; if (j.sessionId) s.id = j.sessionId; };
    const ask = async (s, url, body) => { const go = () => fetch(url, { method: body ? 'POST' : 'GET', headers: head(s), body: body }); let r = await go(); if (r.status === 401 || r.status === 403) { await renew(s); r = await go(); } if (!r.ok) throw new Error('Ubisoft answered ' + r.status); return r.json(); };
    const look = async () => {
      const s = stored(); if (busy || !s || s.ticket === tried) return; busy = true; tried = s.ticket;
      try {
        send({ ok: false, why: 'reading' });
        const e = await ask(s, 'https://api-ubiservices.ubi.com/v1/profiles/me/global/ubiconnect/entitlement/api/entitlements');
        const l = Array.isArray(e) ? e : Array.isArray(e.entitlements) ? e.entitlements : (e.entitlements && e.entitlements.nodes) || e.nodes || []; const low = v => String(v || '').toLowerCase(), by = new Map();
        for (const i of l) { if (!i || !i.spaceId || (i.accessLevel && low(i.accessLevel) !== 'owned') || (i.type && low(i.type) !== 'game') || low(i.availability) === 'expired') continue; const g = by.get(i.spaceId) || { id: i.spaceId, link: '' }; if (!g.link && /^[0-9]+$/.test(String(i.productId || ''))) g.link = String(i.productId); by.set(i.spaceId, g); }
        for (const c of chunks([...by.keys()], 100)) {
          const d = await ask(s, 'https://public-ubiservices.ubi.com/v1/profiles/me/uplay/graphql', JSON.stringify({ operationName: 'Games', variables: { spaceIds: c }, query: 'query Games($spaceIds:[String!]){games(spaceIds:$spaceIds){spaceId name platform{name type} availablePlatforms{nodes{name type}}}}' }));
          for (const n of (d.data && d.data.games) || []) { const g = by.get(n.spaceId); if (!g) continue; const p = [n.platform, ...((n.availablePlatforms && n.availablePlatforms.nodes) || [])].filter(x => x).map(x => low(x.name) + ' ' + low(x.type)); if (p.length && !p.some(x => /pc|windows/.test(x))) by.delete(n.spaceId); else g.name = n.name; }
        }
        send({ ok: true, games: [...by.values()].filter(g => g.name) });
      } catch (e) { const w = String((e && e.message) || e); if (w !== 'expired') send({ ok: false, why: w }); } finally { busy = false; }          // expired: the page asks you to sign in again
    };
    setInterval(look, 1000);
  })();";
}
