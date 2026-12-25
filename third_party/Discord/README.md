# Discord Social SDK

Netbeast's official build uses the [Discord Social SDK](https://docs.discord.com/developers/discord-social-sdk/overview) (version 1.11), unmodified, to show the game you're playing on your Discord profile without the Discord app. It belongs to Discord Inc. and is used under the [Discord Social SDK Terms](https://support-dev.discord.com/hc/en-us/articles/30225844245271-Discord-Social-SDK-Terms). It isn't covered by Netbeast's MIT license, so its files aren't in this repository. The open source licenses for the parts Discord built it from are in `License-Notices.txt`.

To build Netbeast with **Link Discord**, download the SDK for C++ from the [Discord Developer Portal](https://discord.com/developers/applications) and put these two files here:

- `cdiscord.h`
- `discord_partner_sdk.dll` (the 64-bit release version)

Netbeast talks to the SDK through a small program of its own, [`helper/NetbeastDiscord.c`](../../helper/NetbeastDiscord.c). Without the two files Netbeast builds normally, just without Link Discord.
