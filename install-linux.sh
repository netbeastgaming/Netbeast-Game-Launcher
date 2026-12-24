#!/usr/bin/env bash
# Installs Netbeast for the current user on Linux (needs Mono: see the Linux part of README.md).
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
EXE="$HERE/Netbeast.exe"; [ -f "$EXE" ] || EXE="$HERE/bin/Netbeast.exe"
if [ ! -f "$EXE" ]; then echo "Netbeast.exe wasn't found next to this script."; exit 1; fi
if ! command -v mono >/dev/null 2>&1; then
  echo "Netbeast needs Mono. Install it first, then run this script again:"
  echo "  Ubuntu, Debian, Mint:  sudo apt install mono-complete"
  echo "  Fedora:                sudo dnf install mono-complete"
  echo "  Arch, Manjaro:         sudo pacman -S mono"
  exit 1
fi
DEST="$HOME/.local/share/netbeast"
ICONS="$HOME/.local/share/icons/hicolor/256x256/apps"
mkdir -p "$DEST" "$HOME/.local/bin" "$HOME/.local/share/applications" "$ICONS"
cp "$EXE" "$DEST/Netbeast.exe"
for ICON in "$HERE/netbeast.png" "$HERE/src/netbeast.png"; do
  if [ -f "$ICON" ]; then cp "$ICON" "$ICONS/netbeast.png"; break; fi
done
cat > "$HOME/.local/bin/netbeast" <<SCRIPT
#!/usr/bin/env bash
exec mono "$DEST/Netbeast.exe" "\$@"
SCRIPT
chmod +x "$HOME/.local/bin/netbeast"
cat > "$HOME/.local/share/applications/netbeast.desktop" <<ENTRY
[Desktop Entry]
Type=Application
Name=Netbeast
Comment=All your games, one hub
Exec=mono "$DEST/Netbeast.exe"
Icon=netbeast
Categories=Game;
Terminal=false
ENTRY
echo "Netbeast is installed. Open it from your app menu, or run: netbeast"
