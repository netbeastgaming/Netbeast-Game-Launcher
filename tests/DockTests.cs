// The store, chat and music inside Netbeast's window: opening, hiding, moving out and closing them
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

static class DockTests
{
    static WebDock Make(string name, bool stays)
    {
        return new WebDock(name, new Panel(), Color.Black, 300, new Size(600, 500), stays, () => true, on => { });
    }

    static Button Hide(WebDock d)
    {
        return (Button)Check.Get(d.Pane, "hide");
    }

    public static void Run()
    {
        var window = new Form { Size = new Size(900, 700) };
        window.Show();
        Docking.Can = () => true;
        Docking.In = p =>
        {
            window.Controls.Add(p);
            p.Dock = DockStyle.Fill;
        };
        int closed = 0;
        var chat = Make("Steam chat", false);
        chat.Closing = () => closed++;
        chat.Show();
        Check.Wait(200);
        Check.That("Steam chat is inside the window", chat.Docked);
        Hide(chat).PerformClick();
        Check.Wait(200);
        Check.That("its X really closes it", !chat.Alive && closed == 1 && Docking.All.Count == 0);
        var discord = Make("Discord", true);
        discord.Show();
        Check.Wait(200);
        Hide(discord).PerformClick();
        Check.Wait(200);
        Check.That("Discord only hides, so calls go on", discord.Alive && !discord.Docked);
        discord.Quit();
        var apart = Make("Steam chat", false);
        apart.Show();
        apart.Move(true);
        Check.Wait(300);
        Check.That("moved to a window of its own", Application.OpenForms.Cast<Form>().Any(f => f is WebDockWindow));
        apart.Quit();
        Check.Wait(200);
        Check.That("and that window closes with it", !apart.Alive && !Application.OpenForms.Cast<Form>().Any(f => f is WebDockWindow));
        window.Close();
    }
}

// The Store page with every store's prices
static class StorePageTests
{
    static void Once(List<WeakReference> kept)
    {
        ShopDock.Open(() => new List<Game>(), "example");
        Check.Wait(40);
        var dock = (WebDock)Check.Get(typeof(ShopDock), "dock");
        kept.AddRange(Check.Inside(dock.Pane).Select(c => new WeakReference(c)));
        dock.Quit();
    }

    public static void Run()
    {
        Shop.Ask = ask => "[]";
        Settings.WishlistExtra.Add("Example II");
        Settings.StoreDocked = true;
        var window = new Form { Size = new Size(1000, 760) };
        window.Show();
        Docking.Can = () => true;
        Docking.In = p =>
        {
            window.Controls.Add(p);
            p.Dock = DockStyle.Fill;
        };
        var games = new List<Game>();
        ShopDock.Open(() => games, null);
        Check.Wait(800);
        Check.That("opens over the games", Docking.Any && Application.OpenForms.Count == 1);
        Docking.Hide();
        Check.Wait(100);
        ShopDock.Open(() => games, null);
        Check.Wait(300);
        Check.That("hidden and opened again", Docking.Any);
        ((WebDock)Check.Get(typeof(ShopDock), "dock")).Quit();
        Check.Wait(100);
        Check.That("closed", !Docking.Any);
        var kept = new List<WeakReference>();
        for (int i = 0; i < 20; i++)
            Once(kept);
        Check.Wait(300);
        for (int i = 0; i < 4; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        int alive = kept.Count(r => r.IsAlive);
        Check.That(
            "opened 20 times: " + alive + " of " + kept.Count + " parts still in memory",
            kept.Count > 100 && alive < kept.Count / 10
        );
    }
}
