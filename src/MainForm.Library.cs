// Netbeast - the main window: finding your games and showing them
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
{
    static readonly string[][] SortOptions =
    {
        new[] { "name", "Name (A\u2013Z)" },
        new[] { "recent", "Recently played" },
        new[] { "played", "Most played in Netbeast" },
        new[] { "rating", "Your rating" },
        new[] { "store", "Store" },
        new[] { "size", "Install size" },
    };

    static IEnumerable<Game> Sorted(IEnumerable<Game> list)
    {
        switch (Settings.Sort)
        {
            case "recent":
                return list.OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
            case "played":
                return list.OrderByDescending(g => g.MinutesPlayed).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
            case "rating":
                return list.OrderByDescending(g =>
                    {
                        int r;
                        return Settings.Ratings.TryGetValue(g.Key, out r) ? r : 0;
                    })
                    .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
            case "store":
                return list.OrderBy(g => g.Store, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
            case "size":
                return list.OrderByDescending(g => g.Size).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
            default:
                return list.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase);
        }
    }

    // ---------- games ----------
    // Looks for games in the background. What's on screen stays until something has really changed; when Netbeast starts, that's last time's library.
    // again: the Rescan button, which looks up every cover again too
    bool looked;

    void Rescan(bool force = false, bool again = false)
    {
        if ((scanning && !force) || sampleMode)
            return;
        scanning = true;
        int round = ++scanRound;
        bool first = !looked;
        looked = true;
        summaryBar.Text = games.Count == 0 ? "Scanning your library..." : "Looking for new games...";
        if (games.Count == 0)
            ShowGames();
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                if (first)
                {
                    var last = Remembered.Load();
                    if (last.Count > 0)
                        ui.Post(
                            delegate
                            {
                                if (IsDisposed || games.Count > 0)
                                    return;
                                games = last;
                                OwnedChanged();
                                ShowGames();
                                if (scanning)
                                    summaryBar.Text = "Looking for new games...";
                            },
                            null
                        );
                }
                List<Game> list = null;
                Program.Try(() => list = Library.Scan());
                ui.Post(
                    delegate
                    {
                        if (round != scanRound || IsDisposed)
                            return;
                        scanning = false;
                        var before = Remembered.Look(games);
                        if (list != null)
                            games = Remembered.Merge(games, list); // (a scan that failed changes nothing)
                        OwnedChanged();
                        UpdatesChanged();
                        StoreIcons.Refresh();
                        foreach (var b in tabs.Values)
                            b.Invalidate();
                        if (games.Count == 0 || filter == "owned" || search.Text.Trim() != "" || Remembered.Look(games) != before)
                            ShowGames();
                        else
                            SummaryText();
                        NewsChanged();
                        if (Settings.VoiceCommands)
                            ApplyVoice(false);
                        var now = games.ToList();
                        if (list != null)
                            ThreadPool.QueueUserWorkItem(
                                delegate
                                {
                                    Remembered.Save(now);
                                }
                            );
                        ThreadPool.QueueUserWorkItem(
                            delegate
                            {
                                Program.Try(() => FpsWatch.Build(now)); // (reads every game's folder: the covers don't wait for it)
                                bool found = false;
                                Program.Try(() => found = LauncherCloser.FindUbisoft(now));
                                if (found)
                                    ui.Post(
                                        delegate
                                        {
                                            if (IsDisposed)
                                                return;
                                            if (filter == "Ubisoft")
                                                ShowGames();
                                            else
                                                ShowTabs();
                                        },
                                        null
                                    );
                            }
                        ); // which ones open Ubisoft Connect first
                        ThreadPool.QueueUserWorkItem(
                            delegate
                            {
                                Covers(now, round, again);
                            }
                        );
                    },
                    null
                );
            }
        );
    }

    // Covers for games without one first, the last played ones ahead; then last time's are looked up again
    void Covers(List<Game> list, int round, bool again)
    {
        foreach (
            var g in list.Where(g => again || g.OldArt || g.Cover == null)
                .OrderBy(g => g.Cover != null || g.Logo != null)
                .ThenByDescending(g => g.LastPlayed ?? DateTime.MinValue)
                .ToList()
        )
        {
            if (round != scanRound)
                return;
            var game = g;
            bool changed = false;
            Program.Try(() => changed = Remembered.LoadArt(game));
            if (changed)
                ui.Post(
                    delegate
                    {
                        if (IsDisposed)
                            return;
                        grid.Repaint(game);
                        RepaintRecent(game);
                    },
                    null
                );
        }
        ui.Post(
            delegate
            {
                LookAround(true);
            },
            null
        );
        MemoryUse.Tidy();
        if (!sampleMode)
        {
            MemoryUse.Start();
            UiWatch.Start(ui);
        }
    }

    // Ubisoft's button also has Ubisoft's games you own on Steam or Epic (they're under those as well)
    static bool InStore(Game g, string store)
    {
        return g.Store == store || (store == "Ubisoft" && LauncherCloser.ViaUbisoft(g));
    }

    void ShowTabs()
    {
        if (ownedMenu != null)
        {
            var c = filter == "owned" ? Theme.Accent : ownedBack;
            if (ownedMenu.BackColor != c)
                ownedMenu.BackColor = c;
        }
        counts.Clear();
        counts["All"] = games.Count(g => !Settings.Hidden.Contains(g.Store));
        foreach (var s in stores.Skip(1))
            counts[s] =
                s == "Favorites"
                    ? games.Count(g => !Settings.Hidden.Contains(g.Store) && Settings.Favorites.Contains(g.Key))
                    : games.Count(g => InStore(g, s) && !Settings.Hidden.Contains(g.Store));
        if (filter != "All" && counts.ContainsKey(filter) && (Settings.Hidden.Contains(filter) || counts[filter] == 0) && !scanning)
            filter = "All";
        if (filter.StartsWith("col:") && !Settings.Collections.ContainsKey(filter.Substring(4)))
            filter = "All"; // collection was deleted
        foreach (var kv in tabs)
        {
            kv.Value.Visible = kv.Key == "All" || (!Settings.Hidden.Contains(kv.Key) && counts[kv.Key] > 0);
            kv.Value.BackColor = kv.Key == filter ? Theme.Accent : Theme.Panel;
            kv.Value.Invalidate();
            int n;
            counts.TryGetValue(kv.Key, out n);
            int other =
                kv.Key == "Ubisoft"
                    ? games.Count(g => g.Store != "Ubisoft" && InStore(g, "Ubisoft") && !Settings.Hidden.Contains(g.Store))
                    : 0;
            tips.SetToolTip(
                kv.Value,
                StoreLabel(kv.Key)
                    + "  \u2014  "
                    + n
                    + (n == 1 ? " game" : " games")
                    + (other > 0 ? "\nIncludes " + other + " you have on Steam or Epic" : "")
            );
        }
    }

    void ShowGames()
    {
        if (InvokeRequired)
        {
            BeginInvoke((Action)ShowGames);
            return;
        }
        UiWatch.Doing("showing the games");
        ShowTabs();

        var shown = Sorted(
                (
                    filter == "owned" || search.Text.Trim() != "" || filter == "Favorites" || filter.StartsWith("col:") ? AllOwned() : games
                ).Where(g =>
                    !Settings.Hidden.Contains(g.Store)
                    && !Settings.HiddenGames.Contains(g.Key)
                    && (
                        filter == "All"
                        || InStore(g, filter)
                        || (filter == "owned" && g.NotInstalled)
                        || (filter == "Favorites" && Settings.Favorites.Contains(g.Key))
                        || (filter == "Subscription" && Settings.Subscriptions.Contains(g.Key))
                        || (filter.StartsWith("col:") && InCollection(filter.Substring(4), g))
                    )
                    && (driveFilter == null || g.Drive == driveFilter)
                    && (genreFilter == null || Genres.Has(g, genreFilter))
                    && g.Name.IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0
                )
            )
            .ToList();
        int matching = shown.Count,
            extra = 0;
        var steamOwned = new HashSet<Game>(owned);
        shown = shown.Where(g => !steamOwned.Contains(g) || extra++ < OwnedShown).ToList();
        if (!sampleMode)
        {
            Reviews.Want(shown); // review scores for the covers: asked in the background, kept for a month
            Genres.Want(games); // genres, to filter by: asked once in the background
            MovingCovers.Want(shown); // and covers that move, for the games that have none yet
        }
        grid.SuspendLayout();
        while (grid.Controls.Count > 0)
            grid.Controls[0].Dispose();
        foreach (var g in shown)
        {
            var tile = new GameTile(g);
            tile.Play += PlayOrStop;
            var menu = TileMenu(g);
            tile.ContextMenuStrip = menu;
            menu.Opening += delegate
            {
                hoverWait.Stop();
                HoverCard.HideNow();
            };
            tile.Disposed += delegate
            {
                menu.Dispose();
            };
            if (Settings.HoverCard && !Settings.Minimal)
            {
                tile.MouseEnter += delegate
                {
                    hoverTile = tile;
                    hoverWait.Stop();
                    hoverWait.Start();
                };
                tile.MouseLeave += delegate
                {
                    if (hoverTile == tile)
                    {
                        hoverWait.Stop();
                        hoverTile = null;
                    }
                };
                tile.MouseDown += delegate
                {
                    hoverWait.Stop();
                    HoverCard.HideNow();
                };
            }
            else
                tips.SetToolTip(tile, TipFor(g));
            grid.Controls.Add(tile);
        }
        grid.ResumeLayout();
        OwnedArt(shown);
        CouchWindow.Again();
        FillRecent();
        if (padUsed)
            Select(shown.Count == 0 ? -1 : Math.Max(0, Math.Min(selected, shown.Count - 1)));

        empty.Visible = shown.Count == 0;
        grid.Visible = !empty.Visible;
        empty.Text =
            scanning ? "Scanning your library..."
            : games.Count == 0 ? "No games found yet.\nUse \u201C+ Add a game\u201D to add one."
            : filter == "owned" && search.Text.Trim() == ""
                ? "Nothing here: every game Netbeast knows you own is installed.\nConnect Steam in the friends list, and your other launchers in Settings \u2192 Games, to see everything you own."
            : "No games match.";
        summaryBar.Cursor = driveFilter != null || genreFilter != null ? Cursors.Hand : Cursors.Default;
        shownCount = shown.Count;
        matchCount = matching;
        SummaryText();
    }

    void SummaryText()
    {
        int matching = matchCount;
        if (!scanning && padUsed)
            summaryBar.Text = PadHint;
        else if (!scanning && filter == "owned")
            summaryBar.Text =
                matching == 0
                    ? "Connect Steam in the friends list, and your other launchers in Settings \u2192 Games"
                    : (shownCount < matching ? "Showing " + shownCount + " of " + matching : matching.ToString())
                        + (matching == 1 ? " game" : " games")
                        + " you own but haven\u2019t installed   \u00B7   click one to install it"
                        + (shownCount < matching ? "   \u00B7   search to find the rest" : "");
        else if (!scanning)
            summaryBar.Text =
                (
                    driveFilter != null
                        ? "Showing games on " + Storage.Short(driveFilter) + " \u2014 click here to show all drives   \u00B7   "
                        : ""
                )
                + (genreFilter != null ? "Showing " + genreFilter + " games \u2014 click here to show all genres   \u00B7   " : "")
                + games.Count
                + " games   \u00B7   "
                + (Library.EpicNote != "" ? Library.EpicNote + "   \u00B7   " : "")
                + "right-click a game for more";
    }

    // "Surprise me": pick a random installed game from the current (non-hidden) library and play it.
    void SurpriseMe()
    {
        var pool = games.Where(g => g != null && !g.NotInstalled && !Settings.Hidden.Contains(g.Store)).ToList();
        if (pool.Count == 0)
        {
            status.Text = "No installed games to pick from yet \u2014 scan or add a game first";
            return;
        }
        var pick = pool[new Random().Next(pool.Count)];
        status.Text = "\uD83C\uDFB2  Surprise! Launching " + pick.Name;
        Play(pick);
    }

    bool InCollection(string name, Game g)
    {
        HashSet<string> set;
        return Settings.Collections.TryGetValue(name, out set) && set.Contains(g.Key);
    }

    // A game's cover has arrived: show it in the "Jump back in" strip too
    void RepaintRecent(Game g)
    {
        if (recentFlow == null || recentFlow.IsDisposed)
            return;
        foreach (Control c in recentFlow.Controls)
        {
            var t = c as GameTile;
            if (t != null && t.Game == g)
                t.Invalidate();
            var h = c as HeroCard;
            if (h != null && h.Game == g)
                h.Invalidate();
        }
    }

    // Populate the "Jump back in" strip with the most recently played games (only on the unfiltered grid view).
    void FillRecent()
    {
        if (recentWrap == null)
            return;
        while (recentFlow.Controls.Count > 0)
            recentFlow.Controls[0].Dispose();
        bool show = filter == "All" && search.Text.Trim() == "" && !GameTile.ListMode && !Settings.Minimal;
        var recents = show
            ? games
                .Where(g => g.LastPlayed != null && !Settings.Hidden.Contains(g.Store) && !Settings.HiddenGames.Contains(g.Key))
                .OrderByDescending(g => g.LastPlayed)
                .Take(12)
                .ToList()
            : new List<Game>();
        if (recents.Count < 2)
        {
            recentWrap.Visible = false;
            recentWrap.Height = 0;
            return;
        }
        // the last one played gets the wide card; the game that's running has its banner above already
        var top = recents.FirstOrDefault(g => PlayTracker.Current == null || g.Key != PlayTracker.Current.Key) ?? recents[0];
        heroSkips = PlayTracker.Current;
        var hero = new HeroCard(top);
        hero.Play += PlayOrStop;
        var hm = TileMenu(top);
        hero.ContextMenuStrip = hm;
        hero.Disposed += delegate
        {
            hm.Dispose();
        };
        recentFlow.Controls.Add(hero);
        foreach (var g in recents.Where(x => x != top))
        {
            var t = new GameTile(g) { Size = new Size(112, 164), Margin = new Padding(6, 6, 6, 2) };
            t.Play += PlayOrStop;
            recentFlow.Controls.Add(t);
        }
        recentWrap.Height = 180;
        recentWrap.Visible = true;
        FitRecent();
    }

    // Only whole tiles are shown: the older ones step aside when there's less room (the friends list is open, a small window)
    void FitRecent()
    {
        if (recentFlow.Controls.Count == 0)
            return;
        const int tile = 124; // a tile and its margins; the wide card takes what the whole tiles leave over
        int room = recentFlow.ClientSize.Width - 22 - 26 - SystemInformation.VerticalScrollBarWidth - 2,
            small = // from the covers' left edge to their right one
            Math.Max(0, Math.Min(recentFlow.Controls.Count - 1, (room - 380) / tile));
        recentFlow.SuspendLayout();
        recentFlow.Controls[0].Width = Math.Max(300, Math.Min(620, room - small * tile - (small > 0 ? 2 : 0)));
        for (int i = 1; i < recentFlow.Controls.Count; i++)
        {
            var c = recentFlow.Controls[i];
            bool on = i <= small;
            if (c.Visible != on || !recentWrap.Visible)
                c.Visible = on;
        }
        recentFlow.ResumeLayout();
    }

    // Saved views: remember the current filter + sort + search under a name.
    void SavePreset()
    {
        var name = PromptName("Save view", "Name this view:");
        if (string.IsNullOrEmpty(name))
            return;
        name = name.Replace("\t", " ").Trim();
        if (name == "")
            return;
        Settings.FilterPresets.RemoveAll(p =>
        {
            var a = p.Split('\t');
            return a.Length > 0 && a[0] == name;
        });
        Settings.FilterPresets.Add(name + "\t" + filter + "\t" + Settings.Sort + "\t" + (search == null ? "" : search.Text.Trim()));
        Settings.Save();
    }

    void ApplyPreset(string p)
    {
        var a = p.Split('\t');
        if (a.Length < 3)
            return;
        Docking.Hide();
        filter = a[1];
        Settings.Sort = a[2];
        if (search != null)
            search.Text = a.Length > 3 ? a[3] : "";
        Settings.Save();
        ShowGames();
    }

    Color ownedBack;

    int updatesCount;

    void UpdatesChanged()
    {
        if (IsDisposed || updatesMenu == null)
            return;
        int n = GameUpdates.Count(games.Where(g => !Settings.Hidden.Contains(g.Store)).ToList());
        if (n == updatesCount)
            return;
        updatesCount = n;
        updatesMenu.Invalidate();
        tips.SetToolTip(updatesMenu, n == 0 ? "" : n + (n == 1 ? " game has an update" : " games have an update"));
    }

    // ---------- Steam games you own but haven't installed: kept out of the main view, shown under "Not installed" and when you search ----------
    List<Game> owned = new List<Game>();

    List<Game> AllOwned()
    {
        return games.Concat(owned).ToList();
    }

    void OwnedChanged()
    {
        SteamOwned.Apply(games);
        owned = SteamOwned.NotInstalled(games).Concat(StoreOwned.NotInstalled(games)).ToList();
        if (ownedMenu != null)
        {
            int n = owned.Count + games.Count(g => g.NotInstalled);
            ownedMenu.Text = "\u2601  Not installed" + (n > 0 ? "  (" + n + ")" : "");
        }
    }

    readonly HashSet<Game> artAsked = new HashSet<Game>();

    void OwnedArt(List<Game> shown)
    {
        var need = shown.Where(g => g.NotInstalled && g.Store != "GOG" && g.Cover == null && g.Logo == null && artAsked.Add(g)).ToList();
        if (need.Count == 0)
            return;
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                foreach (var x in need)
                {
                    var g = x;
                    Program.Try(() => Library.LoadArt(g));
                    ui.Post(
                        delegate
                        {
                            if (!IsDisposed)
                                grid.Repaint(g);
                        },
                        null
                    );
                }
            }
        );
    }

    // Every 10 minutes: updates waiting and, now and then, Steam's hours
    void LookAround(bool now)
    {
        if (sampleMode || scanning)
            return;
        if (!now && Environment.TickCount - lookAt < 600000)
        { // once a minute in between: only Steam's own files, so the counter keeps up
            if (PlayTracker.Current != null || Environment.TickCount - quickLookAt < 60000)
                return;
            quickLookAt = Environment.TickCount;
            var few = games.ToList();
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Program.Try(() => GameUpdates.Look(few, false));
                }
            );
            return;
        }
        lookAt = Environment.TickCount;
        var list = games.ToList();
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                Program.Try(() => GameUpdates.Look(list, PlayTracker.Current == null));
                Program.Try(UpdateNow.Tidy);
                bool changed = false;
                Program.Try(() => changed = SteamOwned.Refresh(false));
                Program.Try(StoreOwned.Refresh);
                if (changed)
                    ui.Post(
                        delegate
                        {
                            if (IsDisposed)
                                return;
                            OwnedChanged();
                            if (PlayTracker.Current == null)
                                ShowGames();
                        },
                        null
                    );
            }
        );
    }

    // Notice drives being plugged in or removed
    void WatchDrives()
    {
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                var sig = Storage.Signature();
                ui.Post(
                    delegate
                    {
                        if (driveSignature != null && sig != driveSignature && Settings.DriveRescan && !sampleMode)
                        {
                            if (
                                driveFilter != null
                                && !sig.Split(',')
                                    .Any(d => d.Equals(driveFilter, StringComparison.OrdinalIgnoreCase) || driveFilter.StartsWith(d))
                            )
                                driveFilter = null;
                            status.Text = "A drive was connected or removed \u2014 rescanning your library...";
                            Rescan(true);
                        }
                        driveSignature = sig;
                    },
                    null
                );
            }
        );
    }

    void AddGame()
    {
        using (
            var d = new OpenFileDialog
            {
                Title = "Choose a game's program file",
                Filter = Program.Linux ? "All files|*" : "Programs (*.exe)|*.exe",
            }
        )
        {
            if (d.ShowDialog(this) != DialogResult.OK)
                return;
            if (Settings.Added.Any(a => a.Equals(d.FileName, StringComparison.OrdinalIgnoreCase)))
                return;
            Settings.Added.Add(d.FileName);
            Settings.Save();
            var g = new Game
            {
                Name = Path.GetFileNameWithoutExtension(d.FileName),
                Store = "Added",
                Target = d.FileName,
                Folder = Path.GetDirectoryName(d.FileName),
            };
            games.Add(g);
            games = games.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
            ShowGames();
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Library.LoadArt(g);
                    ui.Post(
                        delegate
                        {
                            grid.Repaint(g);
                        },
                        null
                    );
                }
            );
        }
    }
}
