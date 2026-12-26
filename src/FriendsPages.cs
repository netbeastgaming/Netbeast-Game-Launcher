// The stores' own friends pages, in the tabs of the friends panel (Friends.cs has the panel; XboxMic.cs has Xbox's page)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// A store's own friends page, in its tab of the friends panel
class FriendsPage
{
    readonly string name;
    readonly Action<Panel> fill;
    Panel box;

    public FriendsPage(string name, Action<Panel> fill)
    {
        this.name = name;
        this.fill = fill;
    }

    public void Open(FriendsPanel list)
    {
        if (Program.Linux || list == null || list.IsDisposed)
            return;
        if (box != null)
        {
            box.Visible = true;
            box.BringToFront();
            return;
        }
        try
        {
            box = new Panel { BackColor = Theme.Panel };
            list.Host(box);
            fill(box);
        }
        catch (Exception x)
        {
            SpotifyHost.Log(name + " friends couldn't open: " + x.Message);
            Close();
        }
    }

    // Out of sight while another tab is looked at: the page stays loaded, so the list is there at once on coming back
    public void Aside()
    {
        if (box != null && !box.IsDisposed)
            box.Visible = false;
    }

    public void Close()
    {
        var b = box;
        box = null;
        if (b != null && !b.IsDisposed)
            b.Dispose();
    }

    // The page's view, ready to use, with the same sign-in as the stores' pages in Netbeast. Null: the tab was closed meanwhile
    public static async System.Threading.Tasks.Task<CoreWebView2> Ready(Panel b, WebView2 v)
    {
        WebView2Files.PrepareLoader();
        await WebPages.Ready(v, "Stores");
        if (b.IsDisposed)
            return null;
        var web = v.CoreWebView2;
        web.Settings.IsPasswordAutosaveEnabled = false;
        web.Settings.IsGeneralAutofillEnabled = false;
        return web;
    }
}

// Your GOG friends, in the friends panel's GOG tab: Netbeast's own list, with the GOG sign-in from Settings. GOG's chat is on
// GOG's site, so that opens in your browser
static class GogFriends
{
    const string Chat = "https://www.gog.com/account/chat";
    public static readonly FriendsPage Tab = new FriendsPage("GOG", Fill);

    static void Fill(Panel b)
    {
        var head = new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            ForeColor = Theme.Dim,
            Font = Theme.Font(9),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        var chat = new LinkLabel
        {
            Text = "Chat on GOG",
            Dock = DockStyle.Bottom,
            Height = 26,
            TextAlign = ContentAlignment.MiddleLeft,
            LinkColor = Theme.Cyan,
            ActiveLinkColor = Color.White,
            Font = Theme.Font(9),
        };
        var signIn = Theme.FlatButton("Sign in to GOG", 150, 32);
        signIn.TextAlign = ContentAlignment.MiddleCenter;
        signIn.Padding = Padding.Empty;
        signIn.BackColor = Theme.Accent;
        signIn.Dock = DockStyle.Top;
        signIn.Visible = false;
        var list = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Theme.Panel,
        };
        b.Controls.Add(list);
        b.Controls.Add(signIn);
        b.Controls.Add(head);
        b.Controls.Add(chat);
        var again = new Timer { Interval = 60000 };
        int round = 0;
        string shown = null;
        Action<List<SteamFriend>> show = all =>
        {
            int on = all.Count(f => f.Online);
            head.Text =
                all.Count == 0 ? "No friends on your GOG friends list yet"
                : all.Any(f => f.NoStatus) ? all.Count + " friends"
                : on + " online \u00B7 " + all.Count + " friends";
            // the rows are only made again when something changed: making them every minute flashes
            var shape = string.Join("|", all.Select(f => f.Id + f.Online + f.NoStatus + f.Name + (f.Avatar != null)).ToArray());
            if (shape == shown)
                return;
            shown = shape;
            list.SuspendLayout();
            foreach (var c in list.Controls.Cast<Control>().ToList())
            {
                list.Controls.Remove(c);
                c.Dispose();
            }
            int y = 4;
            foreach (var f in all)
            {
                var row = new FriendsPanel.FriendRow(f)
                {
                    Location = new Point(0, y),
                    Width = list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 2,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                };
                row.DoubleClick += delegate
                {
                    Program.Try(() => Program.Open(Chat));
                };
                list.Controls.Add(row);
                y += row.Height + 4;
            }
            list.ResumeLayout();
        };
        Action load = () =>
        {
            signIn.Visible = !GogAccount.SignedIn;
            if (!GogAccount.SignedIn)
            {
                head.Text = "Sign in to see your GOG friends";
                return;
            }
            int mine = ++round;
            if (shown == null)
                head.Text = "Loading your GOG friends\u2026";
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    List<SteamFriend> got = null;
                    string problem = null;
                    try
                    {
                        got = GogAccount.Friends();
                        foreach (var f in got)
                            f.Avatar = SteamFriends.Avatar(f.AvatarUrl);
                    }
                    catch (Exception x)
                    {
                        problem = x.Message;
                    }
                    Program.Try(
                        () =>
                            b.BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (mine != round || b.IsDisposed)
                                            return;
                                        if (got != null)
                                            show(got);
                                        else if (shown == null)
                                            head.Text = "Couldn't load your GOG friends: " + problem;
                                    }
                                )
                            )
                    );
                }
            );
        };
        chat.LinkClicked += delegate
        {
            Program.Try(() => Program.Open(Chat));
        };
        signIn.Click += delegate
        {
            if (GogSignIn.Open(b.FindForm()))
                load();
        };
        again.Tick += delegate
        {
            if (b.Visible)
                load();
        };
        b.VisibleChanged += delegate
        {
            if (b.Visible && !b.IsDisposed)
                load();
        };
        b.Disposed += delegate
        {
            again.Dispose();
        };
        again.Start();
        load();
    }
}
