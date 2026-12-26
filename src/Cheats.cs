// Netbeast - Tips & Cheats. Shows tips, well-known single-player cheat codes, and secrets/easter eggs for a game,
// from a small built-in database, with a "search the web" link for anything not covered.
// This is information only: online/multiplayer games show legit tips and never cheat codes (Netbeast does not help cheat online).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

class GameCheats
{
    public bool Online; // online/multiplayer: tips only, no cheat codes
    public string[] Tips = new string[0];
    public string[] Codes = new string[0];
    public string[] Secrets = new string[0];
}

static class Cheats
{
    static string Norm(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in (s ?? "").ToLowerInvariant())
            if (char.IsLetterOrDigit(c))
                sb.Append(c);
        return sb.ToString();
    }

    // Best built-in entry for a game: the longest database key contained in the game's (normalised) name
    public static GameCheats Lookup(Game g)
    {
        if (g == null)
            return null;
        var n = Norm(g.Name);
        GameCheats best = null;
        int bestLen = 0;
        foreach (var kv in Db)
            if (n.Contains(kv.Key) && kv.Key.Length > bestLen)
            {
                best = kv.Value;
                bestLen = kv.Key.Length;
            }
        return best;
    }

    public static string WebSearch(Game g)
    {
        return "https://www.google.com/search?q=" + Uri.EscapeDataString((g != null ? g.Name : "") + " cheats tips secrets");
    }

    static readonly Dictionary<string, GameCheats> Db = new Dictionary<string, GameCheats>
    {
        {
            "cyberpunk2077",
            new GameCheats
            {
                Tips = new[]
                {
                    "Put early points into Body and Reflexes for survivability and most weapon types.",
                    "Do the Breach Protocol minigame at access points for free quickhacks, money and components.",
                    "Pick a few iconic weapons and keep upgrading them \u2014 they scale as you level.",
                    "Dismantle junk for crafting parts instead of selling everything.",
                    "Save before major dialogue choices and point-of-no-return missions.",
                },
                Secrets = new[]
                {
                    "Follow Johnny Silverhand's questline fully to unlock a hidden ending.",
                    "'Skippy', a talking smart pistol, is hidden in an alley in Watson early on.",
                    "Finish all of Delamain's rogue-cab quests for a free car.",
                    "Plenty of Witcher and CDPR easter eggs are tucked around Night City.",
                },
                Codes = new[]
                {
                    "Cyberpunk 2077 has no official cheat codes. On PC, unofficial console-command mods exist (use at your own risk) \u2014 see the web link.",
                },
            }
        },
        {
            "doometernal",
            new GameCheats
            {
                Tips = new[]
                {
                    "Keep moving and dash constantly \u2014 standing still gets you killed.",
                    "Flame Belch makes enemies drop armor; the chainsaw (auto-refills on fodder) drops ammo.",
                    "Glory Kill staggered enemies to restore health.",
                    "Match weapons to weak points (precision bolt the Arachnotron turret, etc.).",
                    "Use the Ice Bomb and grenades for crowd control.",
                },
                Secrets = new[]
                {
                    "Each level hides Cheat Code collectibles \u2014 find them to unlock cheats in Mission Select.",
                    "Hidden toys, records (play classic DOOM tracks in your base), and Slayer Gates are in every level.",
                    "Clearing all Slayer Gates unlocks the Doomicorn skin.",
                },
                Codes = new[]
                {
                    "DOOM Eternal's cheats aren't typed \u2014 you unlock them by finding the Cheat Code collectibles in each level, then toggle them from Mission Select (they disable progress/achievements for that run).",
                },
            }
        },
        {
            "doom",
            new GameCheats
            {
                Tips = new[]
                {
                    "Strafe constantly and use corners to fight enemies one at a time.",
                    "Make monsters infight each other, and save big ammo for crowds.",
                    "Grab the berserk pack for powered-up fists.",
                },
                Secrets = new[]
                {
                    "Every level hides secret areas \u2014 'use' odd-looking walls to find them.",
                    "Look for the soulsphere, megasphere and hidden power-ups.",
                },
                Codes = new[]
                {
                    "Classic DOOM / DOOM II / Ultimate DOOM, type during play: IDDQD = god mode, IDKFA = all weapons+keys+ammo, IDFA = all weapons+ammo, IDCLIP = walk through walls (DOOM II; IDSPISPOPD in the original DOOM), IDDT = reveal map (press twice), IDBEHOLD = power-up menu. (The 2016 reboot and Eternal don't use typed codes.)",
                },
            }
        },
        {
            "dukenukem",
            new GameCheats
            {
                Tips = new[]
                {
                    "Shoot everything, kick doors, and explore for keys and secrets.",
                    "Use the jetpack, pipebombs and shrink ray situationally.",
                    "Watch for traps \u2014 Duke levels love hidden crushers and mines.",
                },
                Secrets = new[]
                {
                    "Duke Nukem 3D hides many secret rooms \u2014 'use' cracked or odd walls.",
                    "Loads of pop-culture gags and easter eggs are tucked in the levels.",
                },
                Codes = new[]
                {
                    "Duke Nukem 3D (classic), type during play: DNKROZ (older: DNCORNHOLIO) = god mode, DNSTUFF = all weapons/items/keys, DNCLIP = walk through walls, DNSKILL# = set skill, DNVIEW, DNCASHMAN. (Duke Nukem Forever has no typed cheats \u2014 use the web link.)",
                },
            }
        },
        {
            "control",
            new GameCheats
            {
                Tips = new[]
                {
                    "Launch (telekinesis) is your best weapon \u2014 upgrade its energy and throw everything.",
                    "Keep Service Weapon forms varied; Grip + Pierce handles most fights.",
                    "Upgrade Launch, Health and Energy first; craft mods for your playstyle.",
                    "Use Shield and Evade against the Hiss.",
                },
                Secrets = new[]
                {
                    "Finish the Ashtray Maze set-piece and the hidden fridge containment.",
                    "The Foundation and AWE DLCs tie into Alan Wake \u2014 look for crossover secrets.",
                    "Hidden Threshold Kids and janitor (Ahti) easter eggs are everywhere.",
                },
                Codes = new[] { "No typed cheat codes (single-player). PC trainers exist on the web \u2014 your call." },
            }
        },
        {
            "borderlands3",
            new GameCheats
            {
                Tips = new[]
                {
                    "Redeem SHiFT codes for free Golden Keys, then open the Sanctuary vault for level-appropriate loot.",
                    "Match weapon elements to health bars: shock vs shields, corrosive vs armor, incendiary vs flesh.",
                    "Respec is cheap \u2014 experiment with action skills.",
                    "Farm bosses on Mayhem mode for better gear.",
                },
                Secrets = new[]
                {
                    "Rare 'chest rooms' and rare-spawn enemies hide great loot; Typhon logs reveal dead drops.",
                    "Tons of references to past Borderlands games and pop culture.",
                },
                Codes = new[]
                {
                    "SHiFT codes are official and free (Golden Keys). Gearbox posts current ones on their socials and shift.gearboxsoftware.com; redeem in-game under SHiFT. They expire \u2014 grab current codes via the web link.",
                },
            }
        },
        {
            "batmanarkham",
            new GameCheats
            {
                Tips = new[]
                {
                    "Vary strikes, counters and gadgets to keep your FreeFlow combo alive.",
                    "Use the Batmobile's battle mode against drones; boost-dodge their shots.",
                    "Upgrade combat and gadgets early; plan Predator rooms with Detective Vision.",
                    "The Fear Multi-Takedown clears stealth rooms fast.",
                },
                Secrets = new[]
                {
                    "Solve all Riddler trophies/challenges to unlock the full (Knightfall) ending.",
                    "Hidden Man-Bat encounter and many nods to earlier Arkham games.",
                },
                Codes = new string[0],
            }
        },
        {
            "godofwar",
            new GameCheats
            {
                Tips = new[]
                {
                    "Upgrade the Leviathan Axe and learn to recall it mid-combo.",
                    "Use Atreus's arrows to stun enemies and set up runic attacks.",
                    "Ring the three seals to open Nornir chests for permanent health/rage.",
                    "Match armor and enchantments to a strength, runic or vitality build.",
                },
                Secrets = new[]
                {
                    "Beat the hidden Valkyries (and queen Sigr\u00FAn) for the best gear.",
                    "Reach the optional realms Muspelheim and Niflheim using collected ciphers.",
                    "Stick around after the credits for a secret scene.",
                },
                Codes = new string[0],
            }
        },
        {
            "halo",
            new GameCheats
            {
                Tips = new[]
                {
                    "Precision weapons (BR/DMR/pistol) + headshots drop unshielded enemies fast.",
                    "Play campaigns on Heroic for the intended challenge; use Skulls to tweak difficulty.",
                    "Melee-and-grenade combos win close fights.",
                    "In MCC, earn Season Points for cosmetics across all the games.",
                },
                Secrets = new[]
                {
                    "Hidden Skulls and Terminals in every campaign unlock modifiers and lore.",
                    "Classic easter eggs: the Grunt Birthday Party skull (confetti headshots), the Megg, and the elusive IWHBYD skull.",
                },
                Codes = new string[0],
            }
        },
        {
            "crashbandicoot",
            new GameCheats
            {
                Tips = new[]
                {
                    "Master the spin-jump and slide-jump for extra distance.",
                    "Break every crate for the gem \u2014 dying forfeits that run's crate progress.",
                    "Colored gems come from specific levels and open secret paths.",
                    "Memorize patterns on the chase and bridge levels.",
                },
                Secrets = new[]
                {
                    "Clear-gem routes unlock hidden levels and the true 100% ending.",
                    "Death routes (reach a checkpoint without dying) lead to bonus gems.",
                },
                Codes = new string[0],
            }
        },
        {
            "castlevania",
            new GameCheats
            {
                Tips = new[]
                {
                    "Balance Light (heal) and Shadow (damage) magic \u2014 build focus with unblocked hits.",
                    "Upgrade combos as you earn XP; use the whip's grab moves.",
                    "Block and dodge big foes; use daggers and holy water on crowds.",
                },
                Secrets = new[]
                {
                    "Hidden life/magic gems raise your max stats \u2014 replay chapters for missed ones.",
                    "Stay through the post-credits scenes \u2014 they set up the sequel.",
                },
                Codes = new string[0],
            }
        },
        {
            "detroitbecomehuman",
            new GameCheats
            {
                Tips = new[]
                {
                    "There's no 'game over' \u2014 deaths and choices branch the story, so play it your way.",
                    "Scan scenes fully and use preconstruction before you act.",
                    "Check the flowchart after each chapter to see branches you missed.",
                },
                Secrets = new[]
                {
                    "Keeping all three leads alive unlocks the best outcomes; there are dozens of endings.",
                    "Kamski's test and hidden clues foreshadow later choices.",
                },
                Codes = new string[0],
            }
        },
        {
            "counterstrike2",
            new GameCheats
            {
                Online = true,
                Tips = new[]
                {
                    "Keep your crosshair at head level and stop moving before you shoot (tap/burst).",
                    "Learn default smokes and flashes for your maps \u2014 utility wins rounds.",
                    "Buy as a team and save when a round is lost.",
                    "Drill spray patterns on an aim-training map.",
                },
                Secrets = new[] { "Community servers and Workshop maps offer surf, KZ and retake practice modes." },
                Codes = new string[0],
            }
        },
        {
            "apexlegends",
            new GameCheats
            {
                Online = true,
                Tips = new[]
                {
                    "Stick with your squad and ping everything.",
                    "Master one legend's kit and a couple of weapons.",
                    "Use cover to reposition \u2014 third-parties are common.",
                    "Slide down slopes to move fast and dodge.",
                },
                Secrets = new string[0],
                Codes = new string[0],
            }
        },
        {
            "fortnite",
            new GameCheats
            {
                Online = true,
                Tips = new[]
                {
                    "Practice ramps, edits and '90s' for quick cover (Battle Royale).",
                    "Land somewhere you can gear up safely, then rotate ahead of the storm.",
                    "Keep materials topped up \u2014 high ground wins fights.",
                    "Try Zero Build mode if building isn't your thing.",
                },
                Secrets = new string[0],
                Codes = new string[0],
            }
        },
        {
            "destiny2",
            new GameCheats
            {
                Online = true,
                Tips = new[]
                {
                    "Match subclass and loadout to the activity's champions and modifiers.",
                    "Chase pinnacle rewards weekly to raise Power.",
                    "Learn raid/dungeon mechanics with a group or via LFG.",
                    "Masterwork and mod your favorite gear.",
                },
                Secrets = new[] { "Many Exotic quests and hidden Lost Sectors reward build-defining gear and catalysts." },
                Codes = new string[0],
            }
        },
        {
            "amongus",
            new GameCheats
            {
                Online = true,
                Tips = new[]
                {
                    "As crew, do visual tasks publicly to clear yourself.",
                    "Track who was where and share it in meetings.",
                    "As impostor, keep a consistent alibi and don't over-vent.",
                    "Use cameras, admin and vitals to gather info.",
                },
                Secrets = new string[0],
                Codes = new string[0],
            }
        },
        {
            "deadbydaylight",
            new GameCheats
            {
                Online = true,
                Tips = new[]
                {
                    "Survivors: do gens efficiently, loop the killer with pallets/windows, don't cluster.",
                    "Killers: patrol gens, win loop mind-games, and spread hooks.",
                    "Learn each killer's power and how to counter it.",
                    "Invest the Bloodweb into perks that suit your style.",
                },
                Secrets = new string[0],
                Codes = new string[0],
            }
        },
        {
            "callofduty",
            new GameCheats
            {
                Online = true,
                Tips = new[]
                {
                    "Multiplayer/Warzone: pre-aim corners, use cover, and reposition after every kill.",
                    "Tune attachments for recoil control and mobility.",
                    "Campaign/Zombies: upgrade weapons (Pack-a-Punch in Zombies) and manage field upgrades.",
                    "Watch the minimap and listen for footsteps.",
                },
                Secrets = new[]
                {
                    "Zombies maps hide elaborate Easter-egg quests with unique rewards \u2014 look up the steps for your map.",
                },
                Codes = new string[0],
            }
        },
        {
            "golfwithyourfriends",
            new GameCheats
            {
                Online = true,
                Tips = new[]
                {
                    "Learn each course's shortcuts \u2014 a bank shot often beats the fairway.",
                    "Use spin to control roll on the greens.",
                    "In Hoops/Hockey modes, aim for the mechanic, not the hole.",
                },
                Secrets = new string[0],
                Codes = new string[0],
            }
        },
        {
            "starcontrol",
            new GameCheats
            {
                Tips = new[]
                {
                    "In melee, learn each ship's special \u2014 matchups matter more than raw power.",
                    "Explore and mine resources to upgrade your flagship.",
                    "Recruit alien allies and follow conversation clues.",
                },
                Secrets = new[] { "Talking to every alien race reveals hidden quests and the path to the best ending." },
                Codes = new string[0],
            }
        },
        {
            "blairwitch",
            new GameCheats
            {
                Tips = new[]
                {
                    "Keep Bullet the dog close \u2014 he warns of danger and finds items; reward him to keep him calm.",
                    "Use the camcorder to change certain objects and events.",
                    "Manage your flashlight and stay composed during stalker sequences.",
                },
                Secrets = new[] { "There are multiple endings based on how you treat Bullet and your choices." },
                Codes = new string[0],
            }
        },
        {
            "3dmark",
            new GameCheats
            {
                Tips = new[]
                {
                    "3DMark is a benchmark, not a game: run Steel Nomad or Time Spy for a modern GPU, Night Raid for laptops/iGPUs.",
                    "Close background apps and let temperatures settle for a consistent score.",
                    "Use the Stress Test to check stability and cooling.",
                    "Compare your score online to similar PCs to spot bottlenecks.",
                },
                Secrets = new string[0],
                Codes = new string[0],
            }
        },
    };
}

// The Tips & Cheats window: a list of installed games, and the selected game's tips/codes/secrets
class CheatsWindow : Form
{
    readonly ListBox list = new ListBox();
    readonly RichTextBox body = new RichTextBox();
    readonly Button web;
    readonly List<Game> games;
    Game current;

    CheatsWindow(List<Game> all, Game selected)
    {
        // one entry per game name, sorted
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        games = new List<Game>();
        foreach (var g in all)
            if (g != null && g.Name != null && seen.Add(g.Name))
                games.Add(g);
        games.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        Text = "Tips & Cheats";
        ClientSize = new Size(860, 560);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(640, 420);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        ShowInTaskbar = false;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);

        var title = new Label
        {
            Text = "Tips & Cheats",
            Location = new Point(20, 16),
            AutoSize = true,
            Font = Theme.Font(16, FontStyle.Bold),
            UseMnemonic = false,
        };
        var sub = new Label
        {
            Text = "Tips, secrets and classic single-player cheat codes. Online games show legit tips only.",
            Location = new Point(22, 46),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(8.5f),
        };
        Controls.Add(title);
        Controls.Add(sub);

        list.Location = new Point(20, 74);
        list.Size = new Size(240, 436);
        list.BorderStyle = BorderStyle.FixedSingle;
        list.BackColor = Theme.PanelHi;
        list.ForeColor = Color.White;
        list.Font = Theme.Font(10);
        list.IntegralHeight = false;
        list.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom;
        foreach (var g in games)
            list.Items.Add(g.Name);
        list.SelectedIndexChanged += delegate
        {
            if (list.SelectedIndex >= 0)
                Show(games[list.SelectedIndex]);
        };
        Controls.Add(list);

        body.Location = new Point(276, 74);
        body.Size = new Size(564, 436);
        body.BorderStyle = BorderStyle.None;
        body.BackColor = Theme.Panel;
        body.ForeColor = Color.Gainsboro;
        body.ReadOnly = true;
        body.TabStop = false;
        body.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
        body.DetectUrls = true;
        body.Font = Theme.Font(10);
        body.LinkClicked += (o, e) => Program.Try(() => Program.Open(e.LinkText));
        Controls.Add(body);

        web = Theme.FlatButton("Search the web for more\u2026", 220, 36);
        web.TextAlign = ContentAlignment.MiddleCenter;
        web.Padding = Padding.Empty;
        web.BackColor = Theme.Accent;
        web.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        web.Location = new Point(860 - 20 - 220 - 8 - 100, 518);
        web.Click += delegate
        {
            if (current != null)
                Program.Try(() => Program.Open(Cheats.WebSearch(current)));
        };
        var close = Theme.FlatButton("Close", 100, 36);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        close.Location = new Point(860 - 20 - 100, 518);
        close.Click += delegate
        {
            Close();
        };
        CancelButton = close;
        Controls.Add(web);
        Controls.Add(close);

        int start = 0;
        if (selected != null)
        {
            int i = games.FindIndex(g => g.Name == selected.Name);
            if (i >= 0)
                start = i;
        }
        if (games.Count > 0)
            list.SelectedIndex = start;
        else
            body.Text = "No games found. Add or scan your library first.";
    }

    void Head(string t)
    {
        body.SelectionColor = Theme.Accent;
        body.SelectionFont = new Font("Segoe UI", 11.5f, FontStyle.Bold);
        body.AppendText(t + "\n");
    }

    void Lines(string[] items)
    {
        body.SelectionColor = Color.Gainsboro;
        body.SelectionFont = new Font("Segoe UI", 9.75f);
        foreach (var i in items)
            body.AppendText("   \u2022  " + i + "\n");
        body.AppendText("\n");
    }

    void Note(string t)
    {
        body.SelectionColor = Color.FromArgb(255, 205, 90);
        body.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Italic);
        body.AppendText(t + "\n\n");
    }

    void Show(Game g)
    {
        current = g;
        body.Clear();
        body.SelectionColor = Color.White;
        body.SelectionFont = new Font("Segoe UI", 14, FontStyle.Bold);
        body.AppendText(g.Name + "\n\n");
        var c = Cheats.Lookup(g);
        if (c == null)
        {
            body.SelectionColor = Color.Gainsboro;
            body.SelectionFont = new Font("Segoe UI", 9.75f);
            body.AppendText(
                "No built-in tips for this game yet.\n\nUse \u201CSearch the web for more\u201D below to find tips, secrets and cheats for "
                    + g.Name
                    + ".\n"
            );
            body.SelectionStart = 0;
            body.ScrollToCaret();
            return;
        }
        if (c.Online)
            Note("Online / multiplayer \u2014 play fair. Netbeast won't help cheat online; here are legit tips to get better.");
        if (c.Tips.Length > 0)
        {
            Head("Tips & strategies");
            Lines(c.Tips);
        }
        if (!c.Online)
        {
            Head("Classic cheat codes");
            if (c.Codes.Length > 0)
                Lines(c.Codes);
            else
                Lines(new[] { "No built-in cheat codes for this game \u2014 try \u201CSearch the web for more\u201D below." });
        }
        if (c.Secrets.Length > 0)
        {
            Head("Secrets & easter eggs");
            Lines(c.Secrets);
        }
        body.SelectionStart = 0;
        body.ScrollToCaret();
    }

    public static void Open(IWin32Window owner, List<Game> games, Game selected)
    {
        using (var f = new CheatsWindow(games, selected))
            f.ShowDialog(owner);
    }
}
