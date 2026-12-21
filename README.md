# Netbeast

A dark-themed game hub that puts all your games in one place. Runs on Windows and Linux.

## Features

- **One library**: finds installed games from Steam, Epic Games (including Fortnite), Rockstar Games Launcher, GOG, Ubisoft Connect, the EA app and Battle.net, and lets you add any other game yourself.
- **Choose your launchers**: switch any launcher off in Settings to hide its games.
- **Emulators and ROMs**: set up your emulators (RetroArch, standalone emulators and so on) and ROM folders in Settings, and your ROMs appear in the library with clean names and the system on each tile.
- **Cover art grid**: Steam covers, sharp program icons for everything else, store filters with counts, and instant search.
- **Launcher-free hint**: a gold star marks games that show no sign of needing a launcher or anti-cheat (a best guess).
- **Close launchers after playing** (Windows): about a minute after you quit a game started from Netbeast, its launcher is closed.
- **Live system bar**: CPU, RAM and GPU load, GPU temperature, and a system specs line.
- **Weather card**: current conditions plus today's high and low, with a city picker.
- **Game news ticker**: scrolling headlines from PC Gamer, GameSpot, Polygon and Rock Paper Shotgun; click one to read it. Can be turned off in Settings.
- **Multiple displays**: choose which screen Netbeast opens on, or have it reopen wherever you left it.
- **Steam achievements**: right-click a Steam game to see unlocked and locked achievements.
- **Updates**: Settings checks this repository's releases and can download and install a newer version for you.
- **Now playing**: a banner shows the game you launched and how long you've been playing, and clears itself when the game closes.
- **Drives and duplicates**: every game shows which drive it's on. The Drives & duplicates window shows free space and games per drive, lets you filter by drive, and lists games installed more than once. Netbeast rescans when a drive is plugged in or removed.
- **Theme manager**: seven built-in themes plus any accent colour, with a live preview.
- **Real CPU temperature** (Windows, optional): turn on "CPU temperature" in Settings. Netbeast installs the free, signed PawnIO driver it includes and a small helper that runs with administrator rights from Program Files; Netbeast itself stays a normal program. On Linux, CPU temperature comes from the system's own sensors.
- **Game FPS**: while a game from your library is open, its frames per second show at the right of the bottom bar (Windows, needs CPU temperature turned on). FPS comes from the frame events Windows already reports, updated about five times a second, with nothing injected into games.
- **Epic games without the Epic launcher** (Windows): Epic games that can run offline start directly. Games that need Epic's online sign-in start directly once you sign in to Epic in Settings. Fortnite, and any game that can't start this way, still opens through the Epic Games Launcher. The approach follows the open-source [Legendary](https://github.com/legendary-gl/legendary) project; your Epic sign-in is stored encrypted for your Windows account only.
- **Game priority** (Windows): optionally run games you start from Netbeast at Above normal or High priority.
- **Controller support**: move around Netbeast with an Xbox-style controller (XInput on Windows, standard gamepads on Linux). Netbeast only listens when it's the window in front.
- **Extras**: animated intro with an original soundtrack made in code (music and intro can each be turned off), launch animation, tray mode, start at login.

Netbeast does not bypass launchers or copy protection. Games that need a launcher still start through it.

## Windows

Download `Netbeast.exe` from [Releases](../../releases) and run it. Needs Windows 10 or 11 (.NET Framework 4.8 is built in).

To build it yourself, run `build.bat`.

## Linux

Netbeast runs on Linux with [Mono](https://www.mono-project.com/).

1. Install Mono: `sudo apt install mono-complete` (Ubuntu, Debian, Mint), `sudo dnf install mono-complete` (Fedora) or `sudo pacman -S mono` (Arch).
2. Put `Netbeast.exe`, `install-linux.sh` and `src/netbeast.png` in one folder and run `./install-linux.sh`.
3. Open Netbeast from your app menu, or run `netbeast`.

On Linux, Netbeast finds Steam games (including Flatpak Steam), plus Epic and GOG games installed with the [Heroic Games Launcher](https://heroicgameslauncher.com/). GPU readings use `nvidia-smi` on NVIDIA cards, or the kernel's sensors on AMD.

To build it yourself, run `./build.sh`.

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
| View / Back | Drives & duplicates |

## Community

- Twitch: [twitch.tv/netbeast](https://www.twitch.tv/netbeast)
- Discord: [discord.gg/TypHTbM](https://discord.gg/TypHTbM)

## Third-party components

Netbeast includes PawnIO by namazso (GPL-2.0) and two PawnIO modules (LGPL-2.1), unmodified. Licenses and matching source code are in [`third_party/PawnIO`](third_party/PawnIO).

## Notes

- Settings and added games are stored in `%AppData%\Netbeast` on Windows and `~/.config/Netbeast` on Linux.
- If something goes wrong, details are written to `Netbeast-error.txt` on your desktop.
- Weather data comes from [Open-Meteo](https://open-meteo.com/) (no account needed).
