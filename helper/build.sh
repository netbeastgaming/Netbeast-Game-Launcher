#!/usr/bin/env bash
# Builds NetbeastDiscord.exe and packs it and Discord's SDK for Netbeast to carry (bin/discord). Needs mingw-w64, and three files from the
# Discord Social SDK in third_party/Discord (see the README there). Without them Netbeast still builds, just without "Link Discord".
set -e
cd "$(dirname "$0")"
S=../third_party/Discord; O=../bin/discord
[ -f $S/cdiscord.h ] && [ -f $S/discord_partner_sdk.dll ] || { echo "No Discord Social SDK in third_party/Discord: building without Link Discord"; exit 0; }
mkdir -p $O
if [ NetbeastDiscord.c -nt $O/NetbeastDiscord.exe ] || [ NetbeastDiscord.rc -nt $O/NetbeastDiscord.exe ]; then
  x86_64-w64-mingw32-windres NetbeastDiscord.rc -O coff -o $O/rc.o
  x86_64-w64-mingw32-gcc -O2 -s -static -mconsole -I$S -o $O/NetbeastDiscord.exe NetbeastDiscord.c $O/rc.o $S/discord_partner_sdk.dll
fi
[ $O/NetbeastDiscord.exe.gz -nt $O/NetbeastDiscord.exe ] || gzip -9nc $O/NetbeastDiscord.exe > $O/NetbeastDiscord.exe.gz
[ $O/discord_partner_sdk.dll.gz -nt $S/discord_partner_sdk.dll ] || gzip -9nc $S/discord_partner_sdk.dll > $O/discord_partner_sdk.dll.gz
