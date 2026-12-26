#!/usr/bin/env bash
# Makes the Microsoft Store package: bin/store/Netbeast.msix (needs makemsix from github.com/microsoft/msix-packaging, and python3 with Pillow)
# store/identity.sh holds what Partner Center gave under Product identity: NAME=, PUBLISHER= (CN=...) and PUBLISHERNAME=
set -e
cd "$(dirname "$0")/.."
NAME=NetbeastGaming.Test; PUBLISHER="CN=NetbeastTest"; PUBLISHERNAME="Netbeast (test)"
if [ -f store/identity.sh ]; then . store/identity.sh; elif [ "$1" = final ]; then echo "store/identity.sh is missing"; exit 1; fi
bash build.sh store
V=$(sed -n 's/.*public const string Version = "\([0-9.]*\)".*/\1/p' src/Core.cs); while [ "$(tr -dc . <<<"$V" | wc -c)" -lt 3 ]; do V=$V.0; done
V=${STOREV:-$V} # an update sent to the Store needs a higher number than the package it replaces
P=bin/store/package; mkdir -p $P/Assets; cp bin/store/Netbeast.exe $P/
NAME="$NAME" PUBLISHER="$PUBLISHER" PUBLISHERNAME="$PUBLISHERNAME" VERSION="$V" python3 - $P <<'PY'
import os, sys
from xml.sax.saxutils import escape
from PIL import Image
out = sys.argv[1]
s = open('store/AppxManifest.xml', encoding='utf-8').read()
for k in ('NAME', 'PUBLISHERNAME', 'PUBLISHER', 'VERSION'):
    s = s.replace('@' + k + '@', escape(os.environ[k], {'"': '&quot;'}))
open(out + '/AppxManifest.xml', 'w', encoding='utf-8').write(s)
logo = Image.open('src/netbeast.png').convert('RGBA')
logo = logo.crop(logo.getbbox())
for name, w, h, part in (('StoreLogo', 50, 50, 1), ('Square44x44Logo', 44, 44, 1), ('Square71x71Logo', 71, 71, .8), ('Square150x150Logo', 150, 150, .7), ('Square310x310Logo', 310, 310, .7), ('Wide310x150Logo', 310, 150, .7)):
    k = min(w, h) * part / max(logo.size)
    small = logo.resize((max(1, round(logo.width * k)), max(1, round(logo.height * k))), Image.LANCZOS)
    pic = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    pic.paste(small, ((w - small.width) // 2, (h - small.height) // 2))
    pic.save(out + '/Assets/' + name + '.png')
PY
makemsix pack -d $P -p bin/store/Netbeast.msix >/dev/null
echo "Built bin/store/Netbeast.msix ($NAME $V)"
