# Netbeast Gaming Launcher

**The game launcher for streamers.** Start a game and your stream's category changes to match it, by itself. All your PC games are in one place too, whichever store they came from.

**Website: [netbeastgaminglauncher.netlify.app](https://netbeastgaminglauncher.netlify.app)**

Free and open source, for Windows 10 and 11 (also runs on Linux, with fewer features). No ads, no tracking and no account to make: see the [privacy policy](PRIVACY.md).

### [Get Netbeast from the Microsoft Store](https://apps.microsoft.com/detail/9PP4M1G0BFPQ)

The easiest way on Windows: one click, no security warning, and the Store keeps it up to date. For real CPU temperature and game FPS, which need administrator rights, the Store edition uses a small add-on: Settings → Performance → "Get the helper".

### [⬇ Or download Netbeast here](../../releases/latest)

[![Tests](https://github.com/netbeastgaming/Netbeast-Game-Launcher/actions/workflows/tests.yml/badge.svg)](../../actions/workflows/tests.yml)
[![Latest version](https://img.shields.io/github/v/release/netbeastgaming/Netbeast-Game-Launcher?label=latest%20version)](../../releases/latest)

Get `Netbeast-Setup.exe`. Windows may warn that it doesn't recognize the app: [here's why, and what to click](#windows).

![Netbeast home screen](media/home.png)

## Made for streaming

- **Your category follows your game.** Start a game from Netbeast and your live category switches to it as soon as the game opens. With two games open, it goes with the one in front. Close the game and it goes back to the one you pick, such as Just Chatting. Works with Twitch, Kick, YouTube, Rumble and TikTok (TikTok needs StreamElements SE.Live).
- **Your title can follow too**, if you turn that on.
- **One button** in the top bar turns streamer mode on and off.
- **Private things stay private.** While OBS or other streaming software is open, Netbeast hides your town and your friends' names.
- **Chat without extra apps.** Discord, Steam chat and a Spotify player open inside Netbeast.
- **Hands-free.** Say "Netbeast, open Fortnite" to start a game while you're live (Windows).
- **See how it ran.** After you play, get a report with your average and slowest FPS and your highest temperatures.

## Made for all your games

- **One library** for Steam, Epic, GOG, EA, Ubisoft, Battle.net, Rockstar and Xbox, plus emulators and games you add yourself.
- **Games you own but haven't installed**, from Steam, Epic, GOG, Amazon, EA and Ubisoft, ready to install with a click.
- **Updates before you press Play.** See which games are waiting for an update and start it from Netbeast.
- **Couch mode** for a TV and a controller: press F11.
- **Your real playtime**, collections, ratings, save backups and a weekly recap.

## Screenshots

| Couch mode | Spotify player |
|---|---|
| ![Couch mode](media/couch-mode.png) | ![Built-in Spotify player](media/spotify-player.png) |
| **Steam friends** | **Minimal mode** |
| ![Steam friends list](media/steam-friends.png) | ![Minimal mode](media/minimal-mode.png) |
| **Streaming settings** | **Game updates** |
| ![Streaming settings](media/settings.png) | ![Game updates list](media/game-updates.png) |
| **Game details** | **Xbox bridge** |
| ![A game's details on hover](media/game-details.png) | ![The Xbox dashboard inside Netbeast](media/xbox-bridge.png) |

### The Xbox bridge

Play and talk on your own Xbox from your PC, with your PC's controller and microphone (Windows, through Xbox's own Remote Play).

![Opening the Xbox bridge and picking a console](media/xbox-bridge.gif)

<details>
<summary>More: the Netbeast intro</summary>

### The Netbeast intro

![Netbeast intro animation](media/netbeast-intro.gif)

<sub>Windows from too many launchers pile up, get pulled into the middle, and the Netbeast logo lands there, struck by lightning from both sides. It has its own sound, which you can turn off in Settings → General. (The games shown are made up.)</sub>

</details>

## Help test Netbeast

What is checked after every change, what has been tried on real PCs and what hasn't yet: [TESTED.md](TESTED.md).

Netbeast is new, and the best help is telling me what breaks. Click **Report a problem** in Netbeast's left menu, [open an issue](../../issues/new) or join the [Discord](https://discord.gg/TypHTbM). If you like it, a star helps other people find it.

## Features

<details>
<summary><b>See the full list</b></summary>

- **One library**: finds installed games from Steam, Epic Games (including Fortnite), Rockstar Games Launcher, GOG, Ubisoft Connect, the EA app and Battle.net, and lets you add any other game yourself.
- **Smaller stores too** (Windows): installed games from Riot Games, HoYoPlay, Minecraft (Prism Launcher, PolyMC, MultiMC and ATLauncher packs), Roblox, Meta Quest (PC), Humble, Game Jolt, IndieGala, Google Play Games, STOVE, Viveport, Big Fish, Legacy Games, LoadingBay, Robot Cache and Hikari Field.
- **Add-ons**: add stores and menu items made by other people, or [make your own](ADDONS.md). Each one is off until you turn it on.
- **Choose your launchers**: switch any launcher off in Settings to hide its games.
- **Emulators and ROMs**: set up your emulators (RetroArch, standalone emulators and so on) and ROM folders in Settings, and your ROMs appear in the library with clean names and the system on each tile.
- **Cover art grid**: Steam covers, sharp program icons for everything else, store filters with counts, and instant search.
- **Launcher-free hint**: a gold star marks games that show no sign of needing a launcher or anti-cheat (a best guess).
- **Close launchers after playing** (Windows): about half a minute after you quit a game started from Netbeast, its launcher is closed. Launchers left open after a chat, a download or a restart are found and closed too, unless something still needs them.
- **Live system bar**: CPU, RAM and GPU load, GPU temperature, and a system specs line.
- **Weather card**: current conditions plus today's high and low, with a city picker.
- **Game news ticker**: scrolling headlines from PC Gamer, GameSpot, Polygon and Rock Paper Shotgun; click one to read it. Off at first; turn it on in Settings.
- **Multiple displays**: choose which screen Netbeast opens on, or have it reopen wherever you left it.
- **Steam achievements**: rest the mouse on a game for a card with its details, your achievement progress, latest unlocks and what to get next (click it for the full list, or right-click a Steam game → Achievements). Can be turned off in Settings → Games.
- **Updates**: Settings checks this repository's releases and can download and install a newer version for you. Version numbers started over at 1.1, so if you have 1.8.4 or older, download `Netbeast-Setup.exe` once to get back on track.
- **Crash reports**: if Netbeast ever runs into an unexpected error it saves the details to a crash log, shows you what happened and that a report is being sent, and (optionally) sends it to the developer so it can be fixed. Reports leave out your Windows user name, and sending can be turned off in Settings.
- **Now playing**: a banner shows the game you launched and how long you've been playing, and clears itself when the game closes.
- **Storage** (Tools): every game shows which drive it's on. The Storage window shows free space and games per drive, lets you filter by drive, and lists games installed more than once. Netbeast rescans when a drive is plugged in or removed.
- **Theme manager**: seven built-in themes plus any accent colour, with a live preview. Make your own and [share it as a short code](THEMES.md).
- **Only what you use**: the first time, Netbeast asks what you use (streaming, Discord, Spotify and so on) and keeps the rest out of sight. Change it any time in Settings → Plugins.
- **Real CPU temperature** (Windows, optional): click "Set up (one time)" under Settings → Performance. Windows asks permission once; after that the helper starts by itself when you sign in, with no more prompts. Netbeast installs the free, signed PawnIO driver it includes and a small helper that runs with administrator rights from Program Files; Netbeast itself stays a normal program. On Linux, CPU temperature comes from the system's own sensors.
- **Game FPS**: while a game from your library is open, its frames per second show in the left menu, and optionally in a small in-game overlay (Windows; part of the CPU temperature setup). FPS comes from the frame events Windows already reports, with nothing injected into games. On Linux, the in-game overlay setting shows [MangoHud](https://github.com/flightlessmango/MangoHud) over the games Netbeast starts, if you have it installed.
- **Epic games without the Epic launcher** (Windows): Epic games that can run offline start directly. Games that need Epic's online sign-in start directly once you sign in to Epic in Settings. Fortnite, and any game that can't start this way, still opens through the Epic Games Launcher. The approach follows the open-source [Legendary](https://github.com/legendary-gl/legendary) project; your Epic sign-in is stored encrypted for your Windows account only.
- **Amazon games without Amazon's launcher** (Windows): sign in to Amazon in Settings, and the games you claimed with Prime Gaming can be installed, updated, repaired and played from Netbeast.
- **Epic and GOG cloud saves** (Windows, off until you turn it on): for games Netbeast starts itself, the save is fetched before the game starts and sent when it closes. This PC's save is backed up before it is replaced, and you are asked when both changed.
- **Steam games without Steam** (Windows, optional): starred Steam games (no Steam copy protection) start from their own program, using the launch settings Steam itself keeps.
- **Xbox app and Microsoft Store games** (Windows): PC Game Pass and other Microsoft Store games are found and started through Windows.
- **Heroic Games Launcher**: Epic, GOG and Amazon Prime Gaming games installed with Heroic are found on Windows and Linux. Heroic's GOG games start directly; Heroic's Epic games use Netbeast's own Epic launch.
- **GOG without GOG Galaxy** (Windows): GOG games are DRM-free, so installed ones start straight from their own program. Sign in to GOG in Settings to see your whole owned library — games you haven't installed are marked, and Netbeast downloads and installs them itself, right in the app, with a progress bar, download speed and time remaining. No Galaxy needed. Your sign-in is stored encrypted for your Windows account only.
- **Upcoming games**: the most-wanted games coming to Steam, soonest first, with countdowns. Refreshed in the background every 6 hours.
- **IGDB game details** (optional): add free Twitch developer keys in Settings to get descriptions, release dates, ratings and cover art from IGDB.com.
- **Stop a launch by mistake** with the red button on the game's cover, or close a game you're playing from there.
- **Grid or list view, sorting and favorites**: switch with **View** in the top bar, sort by name, recently played, time played, store or size, and mark favorites.
- **Filter by genre**: **View** lists the genres your games have, most common first. Pick one to see only those games. The genres come from Steam's public store pages, with no key.
- **Surprise me**: in the left menu, picks a random installed game and starts it.
- **How long a game takes**: a game's info window shows the time to finish the main story and everything, when IGDB knows it.
- **Couch mode**: your games full screen in big rows, for a TV and a controller (keyboard and mouse work too). Open it with **View** in the top bar, F11, or the View button on a controller.
- **Save backups**: back up your games' saves to a folder you choose (automatically after you play, or any time), keep the last 5 per game, and restore them. Save locations come from the [Ludusavi manifest](https://github.com/mtkennerly/ludusavi-manifest), compiled from [PCGamingWiki](https://www.pcgamingwiki.com/).
- **Shader cache**: see how much space NVIDIA, AMD, Intel, DirectX and Steam shader caches use, and clear them to fix stutter after a driver update.
- **See-through windows**: on at first. Turn them off or pick how see-through in Settings → Appearance.
- **Controller polling rate**: Settings → Controller measures how many updates a second each controller really sends (USB or Bluetooth, PlayStation, Switch Pro, Xbox and others). On Windows it also links to [HIDUSBF](https://github.com/LordOfMice/hidusbf) for raising it. HIDUSBF isn't included; you download and run it yourself.
- **Keyboard & mouse mapping**: with [AntiMicroX](https://github.com/AntiMicroX/antimicrox) installed (free, GPL-3.0, not included), give any game a mapping profile from its right-click menu. Netbeast loads it when the game starts and unloads it when the game closes.
- **Voice commands** (Windows, optional): say "Netbeast, open Fortnite" or "Netbeast, close the game", and control the Spotify player. A 7-second countdown with Cancel shows before a game opens. Pick your microphone and how strict it is in Settings. Speech is recognised on your PC by Windows; nothing is recorded or sent.
- **Global quick launch** (Windows, and Linux on an X11 desktop): press Ctrl+Alt+Space anywhere (or Ctrl+Shift+Space if that's taken, or on Windows a key of your own) to search and start a game.
- **Hotkeys in one place** (Windows): Settings, Hotkeys has every key that works anywhere, also in a game: search, clip, voice commands and the Xbox bridge microphone. It tells you when two share a key or another app has one.
- **Display profiles** (Windows, and Linux on an X11 desktop with `xrandr`): give a game its own resolution and refresh rate; Netbeast switches when it starts and switches back when it closes.
- **Spotify player**: a big one on the right (the ♫ button), and a mini one in the left menu that you can turn on in Settings.
- **What's new**: patch notes and announcements for your installed Steam games with a dot on games updated in the last week. Right-click a game → About this game; one button there shows the news for all of them.
- **Game updates**: a counter in the menu and a list show which Steam, Epic, GOG and Battle.net games have an update waiting before you press Play (Epic and GOG need their sign-in in Settings). Update one, or all of them, without opening a launcher window: Steam and Epic do it from the tray, Netbeast updates GOG games itself, and Battle.net, EA, Ubisoft, Rockstar and Amazon are opened out of the way to update theirs.
- **Your whole Steam library**: connect Steam in the friends list and Netbeast shows Steam's real hours for every game, plus the games you own but haven't installed. They're under Not installed in the menu and in search, and one click installs them.
- **Epic, EA and Ubisoft games you haven't installed** (Windows): shown under Not installed too. Epic uses the Epic sign-in in Settings. For EA and Ubisoft you sign in on their own page, and Netbeast only gets the list of your games.
- **Performance reports**: after a game started from Netbeast closes, see its average and slowest FPS, how hot your graphics card and processor got, and how that compares with your usual. Every report is kept in Playtime stats. Needs game FPS turned on in Settings → Performance.
- **Can my PC run it?**: compares any Steam game's requirements with your graphics card, processor, memory and free space. Right-click any game, upcoming game or wishlist entry. A rough guide, not a promise.
- **Free up space** (in the Storage window): your biggest games you haven't played in a while, how much room they take, and a button that runs their own uninstaller.
- **Animated covers** (Windows): covers that move, from SteamGridDB with your own free key. They rest while you play. Off until you turn it on in Settings, Plugins.
- **Review scores on the covers**: the share of each game's Steam reviews that are positive. Turn it off in Settings, Plugins.
- **Xbox bridge** (Windows): talk on your Xbox with the microphone on your PC, through Xbox's own Remote Play. Your controller connects to the PC while it's on. It plays the Xbox only then, never Netbeast, and keeps working with the bridge hidden or another window in front. With more than one controller plugged in, you pick which one. Hold a key to talk, or press it to mute. Turn it on and off from the top bar without opening its page, or open Xbox bridge in the menu on the left.
- **Store**: every launcher's store in one window. Look a game up and compare what Steam, Epic, GOG, Ubisoft and IndieGala ask for it, with the lowest price it has ever had, and open any of 24 stores with one click. Also Epic's free games, good games on sale, and what's on sale from your wishlist. It all opens over your games in the main window, the stores' own sites too (on Linux those open in your browser), and you buy on the store's own page. Prices are from [CheapShark](https://www.cheapshark.com/), in US dollars.
- **Languages**: English, Spanish, Brazilian Portuguese and German (Settings → General). Menus, buttons and most settings are translated; the rest stays in English for now. Corrections and new languages are welcome: each one is a plain text file in [`src/lang`](src/lang).
- **Your library, your way**: collections, star ratings, completion status, notes, a wishlist, playtime stats, screenshots and per-game launch options.
- **Cloud save** (Settings → General): keeps settings, collections, ratings, notes and playtime the same on all your PCs through a folder you already sync (OneDrive, Dropbox, Google Drive…). No Netbeast server or account. Sign-ins, webhooks, game folders and launch options are never copied.
- **Weekly Gaming Wrapped**: opens by itself every Sunday with your week and your all-time stats, and any time from the Library menu.
- **Undo last play**: started a game by mistake, or someone else did? Right-click it, Manage, Undo last play: its date and Netbeast's minutes go back to what they were.
- **Discord inside Netbeast**: the Discord button in the bottom bar opens Discord's own web app over your games in the main window (servers, DMs, calls), without the Discord app. **Undock** moves it to its own window and **Dock in Netbeast** puts it back. Hiding or closing it keeps you connected; right-click the button to close it completely or sign out. You sign in on Discord's own page.
- **Your game on your Discord profile**: link Discord once (Settings → General → Discord) and your profile shows what you're playing and for how long, with or without the Discord app. On Linux it shows while the Discord app is open, with nothing to link. It can also show Netbeast when no game is running.
- **What's using your memory**: point at RAM in the bottom bar to see the biggest programs and Netbeast's own share.
- **Knows why a game isn't open yet**: if Steam or Epic is updating the game you just launched, a small notice says so, with Steam's progress. The same goes for the now-playing banner and the game's cover.
- **Steam chat**: double-click a friend and the chat opens right there in the friends panel, in place of the list, until you close it. It uses the Steam app's own chat window when Steam is on the PC, or Steam's web chat without it.
- **Streamer mode** (Twitch, Kick, Rumble, TikTok, YouTube): when you start a game from Netbeast, your stream's category switches to that game automatically; when it closes, it switches to the category you pick (Just Chatting by default). Changing the title too is optional. Twitch and YouTube connect with one click and a code (twitch.tv/activate, google.com/device). Kick uses your own free app keys. Rumble has no API for apps, so Netbeast shows Rumble's own sign-in page in a window (Google, Apple and two-step sign-in work; only Rumble's sign-in cookies are kept, encrypted) and edits your stream the way rumble.com does and sets your live stream's category to Gaming and the matching game, or to your after-game category such as Just Chatting; it only touches a stream that's live or coming up. TikTok works through StreamElements SE.Live (needs to be installed): Netbeast sets the TikTok category in SE.Live's settings for your next Go Live, learning each game's TikTok category the first time you pick it in SE.Live. Netbeast tests the connections regularly (or on demand in Settings) and asks you to reconnect a platform that signed out. The STREAMER MODE button next to the search bar turns it on (red) and off (grey).
- **Clip button** (Windows): one key, in any game. It makes a Twitch clip when you're live, saves OBS's replay buffer, marks the spot in a Hybrid MP4 recording, and writes down the time and game.
- **A stream setup for each game**: its own title, Twitch tags and OBS scene (scenes need OBS 28 or newer, on Windows). Right-click a game, then Manage. Your own come back when the game closes.
- **Game priority** (Windows): optionally run games you start from Netbeast at Above normal or High priority.
- **Controller support**: move around Netbeast with an Xbox-style controller (XInput on Windows, standard gamepads on Linux). Netbeast only listens when it's the window in front.
- **Extras**: a lightning intro with its own sound, over a loading bar. Built-in arcade games, holiday themes with falling snow until Christmas Day and fireworks for New Year and the 4th of July, launch animation, tray mode, start with Windows.

</details>

Netbeast does not bypass launchers or copy protection. Games that need a launcher still start through it.

## Windows

Download `Netbeast-Setup.exe` (installer) or `Netbeast.exe` (runs on its own) from [Releases](../../releases). Needs Windows 10 or 11 (.NET Framework 4.8 is built in).

> **Seeing "Windows protected your PC"?** Netbeast isn't code-signed yet, so Windows doesn't recognize it. If you downloaded it from this page, click **More info**, then **Run anyway**.
>
> Want to check it first? All of the [source code](src) is here. Each file on the [Releases](../../releases) page also shows a SHA-256 code: run `Get-FileHash Netbeast-Setup.exe` in PowerShell and see that it matches. Only download Netbeast from this page.

To build it yourself, run `build.bat`.

## Linux

One file, with everything it needs inside. Nothing to install.

1. Download **Netbeast-x86_64.AppImage** and put it where you want it to stay.
2. Make it runnable: right-click it → Properties → Permissions → allow running it as a program (or `chmod +x Netbeast-x86_64.AppImage`).
3. Open it. Netbeast offers to add itself to your app menu, and it updates itself like on Windows.

**Which systems?** 64-bit (x86_64) systems with glibc 2.29 or newer, which is nearly every desktop distribution since 2020: Ubuntu 20.04 and newer, Linux Mint 20+, Pop!_OS, Debian 11+, Fedora, Arch, Manjaro, openSUSE and SteamOS among them. It's tested on clean copies of Ubuntu 20.04 and 24.04; please [report](../../issues/new) how it goes on others. Alpine and other musl systems aren't supported. If your system can't open AppImages, run it with `--appimage-extract-and-run`.

Prefer your system's own Mono, or on another kind of processor? Install Mono (`mono-complete`), unpack `Netbeast-Linux.zip` and run `./install-linux.sh`.

Saved sign-ins are encrypted, with a key kept in your desktop's keyring.

On Linux, Netbeast finds Steam games (including Flatpak Steam). Sign in to Epic and GOG in Settings → Games and it installs and starts those games itself: Windows games run through Proton (from Steam, or GE-Proton), umu-launcher or Wine, whichever you have, and GOG's own Linux versions run as they are. Games installed with the [Heroic Games Launcher](https://heroicgameslauncher.com/) are found too. Games whose anti-cheat doesn't allow Linux can't be played. GPU readings use `nvidia-smi` on NVIDIA cards, or the kernel's sensors on AMD.

To build it yourself, run `./build.sh`, or `linux/build-appimage.sh` for the AppImage.

## Emulators and ROMs

Open **Settings > Emulators & ROMs > Manage emulators** and add a system:

- **Emulator program**: the emulator you've installed.
- **Launch options**: `{rom}` is replaced with the game file. For RetroArch, include the core, for example `-L cores\snes9x_libretro.dll "{rom}"`.
- **ROM folder** and **file types**: for example `.sfc, .smc, .zip`.

For cover art, put a `.png` or `.jpg` with the same name as the ROM next to it, or in a `covers`, `boxart` or `images` folder.

Netbeast doesn't include emulators, BIOS files or games. Use ROMs of games you own.



## Controller

| Button | Action |
|---|---|
| D-pad / left stick | Move between games |
| A | Play |
| X | Game options |
| LB / RB | Previous / next store |
| Y | Search |
| B | Back (clear search or filter, close windows) |
| Start | Settings |
| View / Back | Couch mode |

## Community

- Twitch: [twitch.tv/netbeast](https://www.twitch.tv/netbeast)
- Discord: [discord.gg/TypHTbM](https://discord.gg/TypHTbM)

## Third-party components

Netbeast includes PawnIO by namazso (GPL-2.0) and two PawnIO modules (LGPL-2.1), unmodified. Licenses and matching source code are in [`third_party/PawnIO`](third_party/PawnIO).

It also includes Microsoft's WebView2 SDK files, unmodified and signed by Microsoft, under Microsoft's own license: see [`third_party/WebView2`](third_party/WebView2).

The Linux AppImage carries [Mono](https://www.mono-project.com/) and the libraries it needs, from Ubuntu's packages, with their licenses inside (`usr/share/doc`), and [`libgdiplus`](third_party/libgdiplus) and Noto symbol fonts ([license](linux/fonts/OFL.txt)).

The official build also carries Discord's Social SDK, unmodified, under Discord's own terms: see [`third_party/Discord`](third_party/Discord).

## License

Copyright © 2026 Rosaire L Beaulieu Jr. Netbeast is written and maintained by Rosaire L Beaulieu Jr ([netbeastgaming](https://github.com/netbeastgaming)).

Netbeast's own code is open source under the [GNU General Public License, version 3 or later](LICENSE), with an additional permission for the Microsoft WebView2 and Discord SDK files it's built with: see [LICENSE-EXCEPTION.md](LICENSE-EXCEPTION.md). If you pass on a changed Netbeast, you publish your changes under the same licence. Versions up to 1.5 were published under the MIT License. The third-party components above keep their own licenses. Game names, covers and logos belong to their owners.

## Code signing policy

Releases aren't signed yet, so Windows may warn that it doesn't know the publisher.

- **Where builds come from**: every change is built from this repository by [GitHub Actions](.github/workflows/build.yml).
- **Authors, reviewers and approvers**: Rosaire L Beaulieu Jr ([netbeastgaming](https://github.com/netbeastgaming)). Changes from anyone else are reviewed first, and every release is approved by hand.
- **Privacy**: see the [privacy policy](PRIVACY.md). Netbeast contacts other services only for the features listed there. Crash reports can be turned off in Settings → General → Crash reports.
- **Uninstalling**: use Windows Settings → Apps, or `uninstall.exe` in Netbeast's folder.

## Notes

- Settings and added games are stored in `%AppData%\Netbeast Gaming Launcher` on Windows and `~/.config/Netbeast Gaming Launcher` on Linux.
- If something goes wrong, details are written to `Netbeast-error.txt` on your desktop.
- Weather data comes from [Open-Meteo](https://open-meteo.com/) (no account needed).

## Website

The `website/` folder holds Netbeast's home page and privacy policy, which are online at [netbeastgaminglauncher.netlify.app](https://netbeastgaminglauncher.netlify.app). `website/VERIFICATION.md` lists the steps for Google's review of the YouTube permission.
