#!/usr/bin/env bash
# Writes the three files winget needs for a release. Usage: bash winget/make.sh [path to Netbeast-Setup.exe] [folder to write to]
# The hash has to be of the exact file that's on the Releases page: run this again after signing or rebuilding.
set -e
cd "$(dirname "$0")/.."
SETUP=${1:-bin/Netbeast-Setup.exe}
VER=$(sed -n 's/.*Version = "\([0-9.]*\)".*/\1/p' src/Core.cs | head -1)
ID=NetbeastGaming.Netbeast
OUT=${2:-winget/out}/manifests/n/NetbeastGaming/Netbeast/$VER
HASH=$(sha256sum "$SETUP" | cut -d' ' -f1 | tr a-f A-F)
REPO=https://github.com/netbeastgaming/Netbeast-Game-Launcher
mkdir -p "$OUT"

cat > "$OUT/$ID.yaml" <<Y
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.version.1.12.0.schema.json
PackageIdentifier: $ID
PackageVersion: "$VER"
DefaultLocale: en-US
ManifestType: version
ManifestVersion: 1.12.0
Y

cat > "$OUT/$ID.installer.yaml" <<Y
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.installer.1.12.0.schema.json
PackageIdentifier: $ID
PackageVersion: "$VER"
Platform:
- Windows.Desktop
MinimumOSVersion: 10.0.0.0
InstallerType: exe
Scope: user
InstallModes:
- interactive
- silent
- silentWithProgress
InstallerSwitches:
  Silent: /quiet
  SilentWithProgress: /quiet
  InstallLocation: /dir "<INSTALLPATH>"
UpgradeBehavior: install
ProductCode: Netbeast Gaming Launcher
ReleaseDate: $(date +%F)
Installers:
- Architecture: x64
  InstallerUrl: $REPO/releases/download/V$VER/Netbeast-Setup.exe
  InstallerSha256: $HASH
ManifestType: installer
ManifestVersion: 1.12.0
Y

cat > "$OUT/$ID.locale.en-US.yaml" <<Y
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.defaultLocale.1.12.0.schema.json
PackageIdentifier: $ID
PackageVersion: "$VER"
PackageLocale: en-US
Publisher: Netbeast Gaming Launcher
PublisherUrl: https://github.com/netbeastgaming
PublisherSupportUrl: $REPO/issues
PrivacyUrl: $REPO/blob/main/PRIVACY.md
PackageName: Netbeast Gaming Launcher
PackageUrl: $REPO
License: GPL-3.0-or-later
LicenseUrl: $REPO/blob/main/LICENSE
ShortDescription: All your PC games in one place, from every launcher.
Description: Finds the games you have from Steam, Epic Games, GOG, Xbox, Ubisoft, EA, Battle.net and more, and starts them from one library. With cover art, controller support, playtime stats, save backups and optional streaming tools.
Moniker: netbeast
Tags:
- games
- gaming
- game-launcher
- game-library
- launcher
ReleaseNotesUrl: $REPO/releases/tag/V$VER
ManifestType: defaultLocale
ManifestVersion: 1.12.0
Y
echo "Wrote $OUT (Netbeast $VER, $HASH)"
