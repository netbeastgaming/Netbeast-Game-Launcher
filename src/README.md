# Finding your way around the code

Netbeast is a C# 5 Windows Forms program for .NET Framework 4.8, and runs on Mono on Linux. `Core.cs` is where it starts, `MainForm.cs` is the main window (each `MainForm.*.cs` is one part of it), and `Settings.cs` has every setting. The code is laid out with [CSharpier](https://csharpier.com), 140 characters wide.

| File | What's in it |
|---|---|
| `Achievements.cs` | Steam achievements, read from the data Steam already saves on this PC |
| `AddOns.cs` | add-ons made by other people |
| `Amazon.cs` | games from Amazon (Prime Gaming), installed and started without Amazon's launcher, with your own Amazon sign-in |
| `Animations.cs` | opening intro and the launch animation |
| `AntiMicro.cs` | AntiMicroX integration (github.com/AntiMicroX/antimicrox, GPL-3.0, installed separately): |
| `Backup.cs` | back up and restore your library data (collections, ratings, completion, notes, wishlist, hidden games, |
| `CanRun.cs` | "Can my PC run it?": a game's requirements from its Steam page next to this PC's own parts |
| `Cheats.cs` | Tips & Cheats |
| `Clips.cs` | the clip button: one key, anywhere, that keeps the moment that just happened |
| `CloudSave.cs` | cloud save: keeps settings, collections, ratings, notes and playtime the same on every PC, through a folder the person |
| `Controller.cs` | game controller input (XInput on Windows, the joystick device on Linux) |
| `Core.cs` | core: startup, settings, theme, web helper, native calls |
| `Couch.cs` | couch mode: your games full screen, big enough to read from the sofa, made for a controller (the keyboard and mouse work too) |
| `CrashReport.cs` | crash reporting |
| `DarkMenu.cs` | the look of right-click menus |
| `Deals.cs` | for the Store: the games Epic is giving away right now, and wishlist games on sale |
| `Defender.cs` | offer to add a Windows Defender exclusion for Netbeast, so its real-time scanning doesn't flag or slow |
| `Discord.cs` | Discord Rich Presence: shows the game you're playing on your Discord profile while it runs |
| `DiscordChat.cs` | Discord inside Netbeast, without the Discord app: Discord's own web app (discord.com), exactly as Discord serves it |
| `DiscordLeave.cs` | leaving Discord: one question for both sign-ins (your status, and Discord inside Netbeast), so neither has to be undone separately |
| `DiscordLink.cs` | shows the game you're playing on your Discord profile without the Discord app |
| `DiscordLinkPage.cs` | Discord's own approval page for "Link Discord", in a small window |
| `Display.cs` | per-game display profiles: when you launch a game that has a profile, switch the monitor to |
| `Displays.cs` | which screen to open on, and remembering where the window was |
| `Emulators.cs` | emulators and ROM folders the user sets up (Netbeast includes no emulators, BIOS files or games) |
| `Epic.cs` | starting Epic games without the Epic Games Launcher |
| `EpicArt.cs` | real titles and cover art for Epic games |
| `EpicDownload.cs` | downloading an Epic game without the Epic launcher, with your own Epic sign-in |
| `EpicManifest.cs` | Epic games whose files are on this PC, but that the Epic launcher has no record of (after Windows or the launcher was |
| `FileCheck.cs` | "Check its files" for a Steam game: Steam compares the game's files with its own and downloads the damaged ones again |
| `Fireworks.cs` | fireworks over the games, for New Year and the 4th of July: rockets climb up the library and burst across it |
| `FpsWatch.cs` | which library game is running right now, and its frames per second |
| `Friends.cs` | the friends panel, with a tab for each store, and your Steam friends: who's online and what they're playing, through Steam's own Web API |
| `FriendsPages.cs` | the panel's other tabs: your GOG friends and who's online (with the GOG sign-in from Settings), and what a store's own friends page needs (Xbox's is in `XboxMic.cs`) |
| `GameGrid.cs` | the grid the games are in, with snow and fireworks on holidays |
| `GameMove.cs` | moving an installed game to another drive |
| `GameNews.cs` | "What's new": the patch notes and announcements of the Steam games installed on this PC, from Steam's public news feed |
| `Games.cs` | Built-in games: a few small, original arcade games playable right inside the launcher |
| `GameUpdate.cs` | "why isn't my game open yet?": while a game that was just launched isn't running, finds out whether its launcher is updating it |
| `GoBack.cs` | going back to the version before, when an update turns out bad: from Settings, or offered at start when this version doesn't get going |
| `Gog.cs` | showing your whole GOG library without GOG Galaxy |
| `Hero.cs` | the wide card at the start of "Jump back in": the last game you played, with its cover, your time in it and a Play button |
| `Hidden.cs` | manage hidden games and hidden stores (bring them back into the library) |
| `History.cs` | when each game was last played, and time played from Netbeast |
| `HotKeys.cs` | keys that work anywhere, also in a game: written as "Ctrl+Alt+V", and a box to set one by pressing it |
| `HoverTips.cs` | the text that shows when the mouse rests on something |
| `Igdb.cs` | game details and cover art from IGDB (igdb.com), using the person's own free Twitch developer keys |
| `MovingCovers.cs` | covers that move (Windows): found on SteamGridDB with the person's own key, read into small frames by the built-in browser part, and played only while they're on the screen and no game runs |
| `Reviews.cs` | review scores on the covers: the share of a game's Steam reviews that are positive, from Steam's public answer |
| `Installs.cs` | installing games from Netbeast |
| `InstallWindow.cs` | "Install": where to put an Epic or Steam game, how big it is, and how far along it is |
| `Json.cs` | reading JSON |
| `KickStream.cs` | streamer mode on Kick |
| `Lang.cs` | other languages |
| `LauncherCheck.cs` | the launcher check: every 15 seconds, is a game launcher still open that nothing needs anymore? Closing them after a game (Launchers.cs) only works for games started from |
| `Launchers.cs` | closing a game's launcher shortly after the game exits |
| `LauncherStartup.cs` | which launchers start together with Windows |
| `LaunchOpts.cs` | per-game custom launch options: extra arguments, an alternate program to run, and a working folder |
| `Library.cs` | finding installed games and their artwork |
| `LinuxApp.cs` | its Linux file (an AppImage: one file with everything inside, nothing to install): starting itself again, and a place in the app menu |
| `LinuxGames.cs` | Netbeast on Linux - Epic and GOG games installed and started by Netbeast itself |
| `Logo.cs` | the name, version and clock at the top of the side menu, and a game's FPS |
| `Lzma.cs` | unpacks LZMA data (.xz, or the older .lzma), the way Amazon packs its file lists |
| `MainForm.Controller.cs` | the main window: using it with a controller |
| `MainForm.cs` | main window |
| `MainForm.Layout.cs` | the main window: the side menu, the top bar, the minimal window |
| `MainForm.Library.cs` | the main window: finding your games and showing them |
| `MainForm.Menu.cs` | the main window: a game's right-click menu |
| `MainForm.Panels.cs` | the main window: what opens beside or over the games (chats, friends, Spotify, news) and other windows |
| `MainForm.Play.cs` | the main window: starting, stopping and closing games |
| `MainForm.Streaming.cs` | the main window: the streamer mode button, and asking to connect a platform again |
| `MainForm.Updates.cs` | the main window: updating Netbeast itself |
| `MainForm.Voice.cs` | the main window: voice commands |
| `MainForm.Window.cs` | the main window: opening, closing, the tray icon, hotkeys and first start |
| `MemoryUse.cs` | what's using the memory: the biggest programs and Netbeast's own share (the app and the web pages it shows), in the same numbers |
| `Mic.cs` | microphone picker for voice commands |
| `MiniAsteroids.cs` | built-in game: asteroids |
| `MiniBreakout.cs` | built-in game: Breakout |
| `MiniMaze.cs` | built-in game: the maze |
| `MiniMinefield.cs` | built-in game: the minefield |
| `MiniPong.cs` | built-in game: Pong |
| `MiniShooter.cs` | built-in game: the space shooter |
| `MiniSmall.cs` | built-in games: tic-tac-toe, memory, echo and flutter |
| `MiniSnake.cs` | built-in game: Snake |
| `MiniTwos.cs` | built-in game: sliding numbers |
| `Monitor.cs` | live CPU / RAM / GPU readings and the system specs line |
| `Native.cs` | the parts of Windows and NVIDIA's driver that Netbeast calls directly |
| `News.cs` | scrolling game news headlines (titles and links from public RSS feeds) |
| `Notes.cs` | per-game notes: a little text note you can keep for each game (where you left off, build setups, reminders) |
| `NowPlaying.cs` | knowing which game is running, and the "Now playing" banner |
| `Obs.cs` | OBS Studio, through its own remote control (the WebSocket server that comes with OBS 28 and newer) |
| `OnAir.cs` | on air: while streaming software (OBS and others) is open and streamer mode is on, private things on screen are covered: |
| `OtherStores.cs` | games from the smaller stores and launchers: Riot Games, HoYoPlay, Minecraft launchers, Roblox, Meta Quest (PC), Humble, Game Jolt, IndieGala, Google Play Games, STOVE, |
| `Overclock.cs` | controller polling rate: measure how many updates a second a controller really sends, |
| `Outside.cs` | the Microsoft Store edition: starts games outside its package, and its start-up task |
| `Overlay.cs` | a small always-on-top overlay that shows CPU/GPU temp & load and FPS over a running game |
| `PerfReport.cs` | a performance report for each game you play: frame rate, temperatures and load, noted once a second while the game is in front |
| `Plugins.cs` | plugin manager: a module hub (turn Netbeast's own features on and off in one place) and |
| `QuickLaunch.cs` | global quick-launch: a system-wide hotkey (Ctrl+Alt+Space) pops a small search box from |
| `Remembered.cs` | the library as it was last time: the games and their covers, so they're on screen straight away when Netbeast starts |
| `Report.cs` | "Report a problem": tells the developer what went wrong, in your own words |
| `Rumble.cs` | Rumble for streamer mode |
| `RumbleWeb.cs` | signing in to Rumble on Rumble's own page (Windows) |
| `Saves.cs` | game save backups |
| `Screenshots.cs` | Screenshots gallery: browse screenshots from your Steam library and a Netbeast captures folder |
| `Secret.cs` | keeps saved sign-ins encrypted |
| `Sensor.cs` | optional helper for real CPU temperature and game FPS |
| `Settings.cs` | every setting, and reading and writing them |
| `SettingsWindow.cs` | settings page |
| `SettingsWindow.Games.cs` | settings: the stores you sign in to, and game details |
| `SettingsWindow.General.cs` | settings: Discord, cloud save and crash reports |
| `SettingsWindow.Plugins.cs` | settings: the temperature helper, modules and add-ons |
| `SettingsWindow.Streaming.cs` | settings: streamer mode, OBS and clips |
| `Setup.cs` | first-run setup checklist |
| `Sfx.cs` | short sound effects for menus: made here in code (Netbeast's own sounds, no recordings), off with one setting |
| `ShaderCache.cs` | shader caches: see how much space the graphics drivers' and Steam's shader caches use, and clear them |
| `Shop.cs` | the Store: every launcher's store in one window |
| `SlimScroll.cs` | slim, rounded scroll bars in the theme's colours, in every window |
| `Soft.cs` | the look shared by every window: softly rounded buttons and rows, and side-menu rows with their icons and names lined up |
| `Space.cs` | "Free up space", a page of the Storage window: the biggest games that haven't been played for a while, with what removing them would give back |
| `Startup.cs` | starting with Windows (or your Linux desktop) |
| `Stats.cs` | Playtime stats: a dashboard built from the playtime Netbeast already tracks (total hours, most-played, by store, recent) |
| `SteamChat.cs` | chatting with a Steam friend without the Steam app: Steam's own web chat (steamcommunity.com/chat), docked over the |
| `SteamDock.cs` | the Steam app's own chat window, shown inside Netbeast |
| `SteamInfo.cs` | reading how Steam itself starts a game, from Steam's own app cache (appcache/appinfo.vdf) |
| `SteamLog.cs` | what Steam is doing with a game it was asked to start, read from Steam's own log files (never written to): |
| `SteamOwned.cs` | your own Steam library, as Steam knows it: real hours for every game, and the games you own that aren't installed here |
| `SteamProfile.cs` | "View Steam profile": the friend's page on steamcommunity.com, docked over the games like the chat (WebDock.cs), or in a window of its own once undocked |
| `Stop.cs` | stopping a game that was just launched |
| `Storage.cs` | which drive games are on, duplicate installs, and the Storage window: drives, freeing up space, and duplicates |
| `StoreIcons.cs` | icons for the store tiles on the left: each launcher's own icon, taken from the copy installed on this PC |
| `StoreOwned.cs` | the Epic, Amazon, EA and Ubisoft games you own but haven't installed |
| `StoreSaves.cs` | Epic's and GOG's cloud saves, for games Netbeast starts without their launcher |
| `Streamer.cs` | streamer mode: when a game starts, the stream's title and category switch to that game; |
| `StreamHealth.cs` | streamer mode's connection check: asks each connected platform whether Netbeast's sign-in still works (nothing on |
| `StreamLink.cs` | the links to the developer's channels in Settings, About |
| `StreamSetup.cs` | how your stream looks for one game: its own title, tags and OBS scene |
| `StreamSignIn.cs` | connecting Twitch, Kick and YouTube |
| `Theme.cs` | colors, fonts and the shared look of buttons |
| `Themes.cs` | theme presets, accent colours and the theme manager window |
| `ThemeShare.cs` | your own themes: making, changing and sharing them as a code |
| `Parts.cs` | which parts of Netbeast you see, and the choices in the welcome window |
| `TikTok.cs` | TikTok for streamer mode, through StreamElements SE.Live |
| `Tile.cs` | one game in the grid |
| `Tools.cs` | "Saves & shader cache" window: save backups on one tab, shader caches on the other |
| `Traffic.cs` | keeping downloads out of the way: a speed limit for all of Netbeast's own downloads together, and waiting while you play or stream |
| `TwitchStream.cs` | streamer mode on Twitch |
| `UiWatch.cs` | notices when the window stops responding for a moment, and writes down how long and what was going on |
| `Upcoming.cs` | upcoming games: the most-wanted games coming soon on Steam, kept up to date in the background |
| `UpdateNow.cs` | the Update buttons in "Game updates" |
| `UpdatePopup.cs` | the "a new version is available" pop-up |
| `Updater.cs` | checking GitHub for a newer version, downloading it and swapping it in |
| `Updates.cs` | "Downloads": what's being installed, updated or moved, in the order it happens; and installed games that have an update waiting, before you press Play, and buttons to update them (UpdateNow.cs) |
| `Voice.cs` | voice commands: "Netbeast, open <game>" and "Netbeast, close the game" |
| `VoiceConfirm.cs` | a small countdown shown before a game heard by voice is opened: the game opens when it runs out, unless |
| `Weather.cs` | weather card and city picker (data from Open-Meteo, no account needed) |
| `WebDock.cs` | a chat page (Discord, Steam chat) that opens docked in the main window, over the games |
| `Wishlist.cs` | Wishlist: games you'd like to get |
| `Wrapped.cs` | "Gaming Wrapped": a celebratory recap built from the playtime Netbeast tracks - total hours, |
| `XboxMic.cs` | Xbox bridge: this PC's microphone on your Xbox, through Xbox's Remote Play page (Windows). Also Xbox's own friends list, chats and parties in the friends panel's Xbox tab |
| `YouTubeStream.cs` | streamer mode on YouTube |
| `lang/*.txt` | The translations, one text per line |
