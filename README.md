# Netbeast

A dark-themed Windows game hub that puts your Steam, Epic, Rockstar, GOG and hand-picked games in one place.

## Features

- **One library**: finds installed games from Steam, Epic Games (including Fortnite), Rockstar Games Launcher and GOG, and lets you add any other game's `.exe`.
- **Cover art grid**: Steam covers, sharp program icons for everything else, store filters with counts, and instant search.
- **Launcher-free hint**: a gold star marks games that show no sign of needing a launcher or anti-cheat (a best guess).
- **Close launchers after playing**: about a minute after you quit a game started from Netbeast, its Steam, Epic or Rockstar launcher is closed.
- **Live system bar**: CPU, RAM and GPU load gauges, GPU temperature (NVIDIA), and a system specs line.
- **Weather card**: current conditions plus today's high and low, with a city picker (popular cities or search any city).
- **Steam achievements**: right-click a Steam game to see unlocked and locked achievements, read from data Steam already saves on your PC.
- **Extras**: animated intro, launch animation, minimises to the system tray, optional start with Windows.

Netbeast does not bypass launchers or copy protection. Games that need Steam, Epic or Rockstar still start through those launchers.

## Requirements

- Windows 10 or 11
- .NET Framework 4.8 (included with Windows 10 and 11)

## Build

Run `build.bat`. It uses the C# compiler that comes with Windows and writes `bin\Netbeast.exe`.

## Notes

- Settings and added games are stored in `%AppData%\Netbeast`.
- If something goes wrong, details are written to `Netbeast-error.txt` on your desktop.
- Weather data comes from [Open-Meteo](https://open-meteo.com/) (no account needed).
- CPU temperature isn't shown, because Windows doesn't provide it without installing a hardware driver.
