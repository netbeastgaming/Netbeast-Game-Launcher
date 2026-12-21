# Netbeast

A dark-themed game hub that puts all your games in one place. Runs on Windows and Linux.

## Features

- **One library**: finds installed games from Steam, Epic Games (including Fortnite), Rockstar Games Launcher, GOG, Ubisoft Connect, the EA app and Battle.net, and lets you add any other game yourself.
- **Choose your launchers**: switch any launcher off in Settings to hide its games.
- **Cover art grid**: Steam covers, sharp program icons for everything else, store filters with counts, and instant search.
- **Launcher-free hint**: a gold star marks games that show no sign of needing a launcher or anti-cheat (a best guess).
- **Close launchers after playing** (Windows): about a minute after you quit a game started from Netbeast, its launcher is closed.
- **Live system bar**: CPU, RAM and GPU load, GPU temperature, and a system specs line.
- **Weather card**: current conditions plus today's high and low, with a city picker.
- **Steam achievements**: right-click a Steam game to see unlocked and locked achievements.
- **Updates**: Settings checks this repository's releases and can download and install a newer version for you.
- **Extras**: animated intro (can be skipped), launch animation, tray mode, start at login.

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

## Publishing an update

The updater looks at the newest release here. To publish one:

1. Change `Version` in `src/Core.cs` (for example `1.1`) and build.
2. Create a release with the tag `v1.1` and attach `Netbeast.exe`.

Everyone on an older version will be offered the update in Settings.

## Notes

- Settings and added games are stored in `%AppData%\Netbeast` on Windows and `~/.config/Netbeast` on Linux.
- If something goes wrong, details are written to `Netbeast-error.txt` on your desktop.
- Weather data comes from [Open-Meteo](https://open-meteo.com/) (no account needed).
