# What to paste into Partner Center

## Description

All your PC games in one place. Netbeast finds the games you already have from Steam, Epic Games, GOG, Xbox, EA, Ubisoft, Rockstar, Battle.net, Amazon Games, itch.io and your emulators, and puts them in one library.

Start a game with one click. Many games open without their launcher, and Netbeast can close launchers again when nothing needs them.

LIBRARY
• Covers, playtime, notes, ratings, collections and tags
• See what you own but haven't installed, and install it from Netbeast
• Updates and downloads in one list
• Upcoming games, a wishlist and game news

PLAY
• Couch mode for a TV and a controller
• Save backups you can put back at any time
• Display settings and sound for each game
• Start and close games by voice

WITH FRIENDS
• Steam friends and chat, and Discord, inside the window
• Streamer mode sets your stream's category to the game you play
• Talk on your Xbox with your PC's microphone

YOURS
• Themes you can make and share
• Turn off any part you don't use
• English, Spanish, Portuguese and German
• Free, open source and without ads

Netbeast isn't made or endorsed by the stores it works with. Their names belong to their owners. Games and some features need an account with that store.

## Short description

All your PC games in one place: one library for the games you have from many stores, free and open source.

## What's new in this version

Netbeast's first version in the Microsoft Store.

## Search terms

game launcher, game library, pc games, game hub, couch mode, playtime tracker, save backup

## Properties

- Category: Utilities & tools
- Privacy policy: https://github.com/netbeastgaming/Netbeast-Game-Launcher/blob/main/PRIVACY.md
- Website: https://github.com/netbeastgaming/Netbeast-Game-Launcher
- Support: https://github.com/netbeastgaming/Netbeast-Game-Launcher/issues

## Submission options: restricted capabilities

**runFullTrust**

Netbeast is a classic Windows desktop app (WinForms, .NET Framework 4.8). It finds the games installed on the PC by reading the launchers' own files and registry entries, starts them, and measures playtime. A desktop app needs runFullTrust for this. It never runs as administrator and installs no drivers or services.

**unvirtualizedResources**

Netbeast backs up the save files of the person's games and puts them back when they ask. Most games keep saves in AppData, in the game's own folder there. With write virtualization, a restored save would land in Netbeast's private storage, where the game can't see it, and it would be deleted when Netbeast is uninstalled. The person would lose their progress. Netbeast writes only to its own folder, to save folders of games when the person restores or syncs a save, and to files of games it installs or changes at the person's request. Registry writes are unvirtualized as a second safeguard for the games themselves: Netbeast starts them outside its package, but many keep their progress in HKEY_CURRENT_USER, and that must never end up in Netbeast's private storage. Netbeast itself writes nothing to the registry in this edition.

## Notes for certification

No account is needed to test. Netbeast opens with a welcome window that can be skipped. "Scan now" lists games that are installed; on a PC without games, use "Add a game" and pick any .exe file. Start with Windows is off until it's ticked in Settings > General. The Store edition has no updater of its own.
