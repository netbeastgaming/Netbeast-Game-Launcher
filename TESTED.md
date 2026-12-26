# What's been tested

Netbeast is new and made by one person. This page says plainly what has been checked and what hasn't.

## Checked after every change

GitHub builds Netbeast and runs its tests on Windows and Linux each time the code changes. Anyone can see the [results](../../actions/workflows/tests.yml) and the [tests](tests).

| Checked | What it covers |
|---|---|
| Rules | Hot keys, version order for updates, which launchers a game still needs, that only Xbox's own pages get the microphone |
| Languages | Spanish, Portuguese and German are complete and keep names and numbers in place |
| Themes | Sharing, pasting, renaming and removing your own themes |
| Parts | Every on/off switch in Settings, and that the main window follows |
| Store | Price lists, and that only the real stores' pages open in their launchers |
| Docked windows | Store, chat and music open, hide, move out and close |
| Memory | Windows opened many times are gone after closing |
| Microsoft Store edition | Starting programs outside the package |
| Add-ons (Linux run) | Off until allowed, off again when changed, can't reach outside their folder |
| GOG cloud saves (Linux run) | Against a pretend GOG: newer saves fetched, backups first, asks when both changed |
| Amazon installs (Linux run) | Against a pretend Amazon: install, repair, update, pause, uninstall, bad file lists refused |

## Tried on a real Windows PC

- Finding and starting games from Steam, Epic and Xbox
- Closing launchers after playing, Steam included
- The Epic and Xbox store pages with sign-in
- Steam friends and chat, Discord, the music player
- Xbox friends, chats, parties and adding a friend in the friends panel; GOG friends and who's online
- Review scores on the covers, from Steam's reviews service
- Animated covers from SteamGridDB: finding them, reading them into frames, and playing them
- Xbox bridge: this PC's microphone in Xbox party chat and in a game's own voice chat, with the controller on the PC (Xbox Series X). Also turning it on from the top bar with its page out of sight, and picking the console by itself
- CPU temperature and game FPS on an AMD processor
- The installer, updating from one version to the next, and going back
- Microsoft Store edition: games start outside the package and saves land in their normal place (Windows 11)

## Not tried on a real PC yet

These pass the tests above where there are any, but nobody has confirmed them with a real account or device:

- Installing GOG and Amazon games from inside Netbeast
- Signing in on the Ubisoft, EA and Amazon store pages
- Saving clips through OBS
- Xbox bridge on other consoles than an Xbox Series X
- Windows games on Linux through Proton or Wine
- Intel processors for CPU temperature

If you try one, [tell me how it went](../../issues/new).

## Known limits

- Xbox bridge sends your controller through the PC, which adds a small input delay, and the controller only works while the Remote Play picture is selected.
- The Microsoft Store edition has no CPU temperature or game FPS, because those need a driver.
