# Netbeast: Privacy policy

Effective December 24, 2026

Netbeast is a free, open-source Windows app made by the Netbeast developer ("we"). This policy explains what information Netbeast uses and what happens to it. In short: Netbeast runs on your PC, has no servers of its own, and has no ads, analytics or tracking. The one thing it can send us is a crash report, which you can turn off (see below).

## Information that stays on your PC

To build your game library, Netbeast reads the install information that game stores (such as Steam, Epic, GOG and Xbox) keep on your PC. Your settings, play history, favourites and save backups are stored in Netbeast's folder on your PC. None of this is sent to us. If you turn on cloud save, Netbeast also keeps a copy of your settings, collections, ratings, notes and play time in a folder you choose, such as your own OneDrive or Dropbox; your cloud provider handles that copy. Account sign-ins are never included.

## Services Netbeast connects to

Some features talk directly from your PC to other services. Netbeast sends them only what each feature needs:

- **Game stores** (Steam, Epic) for cover art, upcoming games, game news, requirements, genres and the review scores on the covers (a game from another store is looked up on Steam by its name), and, if you sign in to Epic, starting your Epic games, listing the games you own and checking them for updates.
- **Amazon** if you sign in to it: listing the games you own, downloading them, and checking them for updates. Netbeast then shows up among your Amazon devices until you sign out in Netbeast.
- **Epic and GOG cloud saves** if you turn on syncing game saves (it is off until you do): a game's save files are sent to, and fetched from, that store's own cloud with your own account. Netbeast's developer never gets them.
- **SteamGridDB**, only if you turn on animated covers and give it your own key: the Steam number of each of your games, to find a cover that moves, and the cover's file. Your key is kept encrypted on this PC.
- **CheapShark** when you open the Store: the name of a game you look up, or that's on your wishlist, to get its prices. A price you click opens through cheapshark.com, which passes you on to the store and may earn a commission from it. Netbeast earns nothing.
- **Store sites you open from the Store** (Windows) are those companies' own web pages inside Netbeast, with their address on top. Their privacy policies apply. Netbeast doesn't see your password or card, and turns off saving either. If you signed Netbeast in to Epic, it uses that sign-in to sign you in to Epic's store too, in Xbox's store Windows can sign you in with the Microsoft account you use Windows with (on Microsoft's own page), Steam's store is the Steam app's own window (or, if you chose the web page for chat, shares that sign-in), and EA's, Ubisoft's and Amazon's stores share the sign-in you made for your game list. Netbeast never takes sign-ins from the launchers. The sign-ins stay in Netbeast's folder on your PC until you press **Sign out of stores**.
- **IGDB** for game details, using developer keys you enter yourself.
- **Weather and news** services for the weather card and news ticker (for weather, only your chosen city and its map location are sent, to Open-Meteo).
- **GitHub** to check for Netbeast updates and to download the public list of where games keep their save files.
- **Twitch, Kick and YouTube** if you turn on streamer mode and connect them (see below).
- **Rumble**, if you connect it, to change your stream's category. You sign in on Rumble's own page; its sign-in is stored encrypted on your PC.
- **GOG**, if you sign in, to show, install and update the games you own. The GOG tab of the friends panel asks GOG for your friends list and which of them are online.
- **EA and Ubisoft**, if you sign in, to list the games you own. You sign in on their own page. Netbeast keeps only the list of games; the page's sign-in stays in Netbeast's folder on your PC until you press Sign out.
- **Battle.net**'s public version list, to see whether your installed games have an update. No account information is sent.
- **Steam's Web API**, if you add your own key, for your friends list, achievements, hours played and the games you own.
- **Xbox bridge** (Windows) opens Xbox's own Remote Play page with your Xbox sign-in, and lets that page use the microphone you pick so your Xbox hears you. Netbeast doesn't record, store or send your voice anywhere else.
- **Spotify, Steam chat and Discord** open as those companies' own web pages inside Netbeast. You sign in on their pages, their privacy policies apply, and Netbeast doesn't see your password. Netbeast also loads Discord's icon from discord.com.
- **Discord "now playing"**, only if you turn it on: the name of the game you start is shown on your Discord profile, or posted to the channel you set up. If you choose to, your profile also shows Netbeast when no game is running. If you link Discord, you approve it on Discord's own page: Netbeast never sees your password, and keeps the link encrypted on your PC. Netbeast then uses Discord's Social SDK, which connects to Discord while you play. **Unlink** in Settings removes it.

We don't use analytics, ads or tracking of any kind.

## Crash reports

If Netbeast crashes, it saves the technical details on your PC and, unless you've turned this off, sends them to us through a private Discord channel so the problem can be fixed. A report has the time, the Netbeast and Windows versions, and the error's technical text, with your Windows user name removed. Netbeast tells you when a report is sent. To turn this off, go to Settings → General → Crash reports.

**Report a problem** (in the left menu) sends the same way, only when you press Send, and only what you see in that window: what you wrote, how to reach you if you filled that in, and, unless you untick it, your Netbeast and system version, processor, graphics card, memory, screen sizes, how many games you have from each store, your theme, and the last crash.

## YouTube and Google user data

Netbeast uses the **YouTube API Services**. By connecting your YouTube channel to Netbeast you agree to the [YouTube Terms of Service](https://www.youtube.com/t/terms). Google's handling of your data is covered by the [Google Privacy Policy](https://policies.google.com/privacy).

**What Netbeast accesses.** When you connect YouTube, Google asks you to allow Netbeast to manage your YouTube account (the `youtube` permission). Netbeast uses it only to:

- read your channel's name, to show which channel is connected in Settings;
- read your live broadcast, or your next scheduled one (its ID, title, scheduled start time and category);
- change that broadcast's category when a game starts or stops, and its title only if you turn on "Also change the stream title".

Netbeast does not read, upload, edit or delete your videos, playlists, comments, subscriptions or any other YouTube data, and doesn't access any other Google service.

**How it's stored.** Google gives Netbeast a sign-in token. It is stored only on your PC, in Netbeast's folder, encrypted with Windows so that only your Windows account can read it. (On Linux it's encrypted with a key kept in your desktop's keyring, or, without a keyring, in a file only your account can read.) Your channel name is stored next to it and refreshed at least once a day while you use Netbeast. Broadcast information is used at the moment of the change and not stored. Nothing is sent to us or to anyone other than Google.

**Sharing.** We don't share, sell or transfer Google user data to anyone. Netbeast's use and transfer of information received from Google APIs adheres to the [Google API Services User Data Policy](https://developers.google.com/terms/api-services-user-data-policy), including the Limited Use requirements.

**Removing access and deleting data.** Click *Disconnect* next to YouTube in Netbeast (Settings → Streaming). Netbeast deletes the stored token and channel name from your PC and asks Google to cancel its access. You can also remove Netbeast's access at any time from your Google Account's security settings: [security.google.com/settings/security/permissions](https://security.google.com/settings/security/permissions). Uninstalling Netbeast and deleting its folder removes everything it stored.

## Twitch and Kick

If you connect Twitch or Kick, Netbeast stores their sign-in tokens on your PC in the same encrypted way and uses them only to read your channel and change your stream's category (and title, if you turn that on, and tags for games you set them for), and on Twitch to make a clip or a stream marker when you press the clip button. Disconnecting deletes them.

## Children

Netbeast isn't directed at children under 13, and we don't knowingly collect information from anyone.

## Changes

If this policy changes, the new version will be posted on this page with a new effective date.

## Contact

Questions about this policy: open an issue at [github.com/netbeastgaming/Netbeast-Game-Launcher/issues](https://github.com/netbeastgaming/Netbeast-Game-Launcher/issues).
