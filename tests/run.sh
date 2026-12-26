#!/usr/bin/env bash
# Builds Netbeast's tests and runs them on Linux: bash tests/run.sh [part of a group's name]
# Needs mono-complete, python3-cryptography and xvfb (without a screen).
set -e
cd "$(dirname "$0")/.."
[ -f src/BuiltInKeys.cs ] || printf 'static class BuiltInKeys {\n  public const string GoogleSecret = "";\n  public const string CrashWebhook = "";\n  public const string DiscordAppId = "";\n}\n' > src/BuiltInKeys.cs
R=/usr/lib/mono/4.8-api; mkdir -p bin/tests
A=; for r in mscorlib System System.Core System.Drawing System.Windows.Forms System.Management System.Xml System.Xml.Linq System.Security System.IO.Compression System.IO.Compression.FileSystem; do A="$A -r:$R/$r.dll"; done
for r in Core WinForms; do A="$A -r:third_party/WebView2/Microsoft.Web.WebView2.$r.dll"; cp third_party/WebView2/Microsoft.Web.WebView2.$r.dll bin/tests/; done
for f in src/netbeast.png,netbeast-logo.png src/intro-windows.png,intro-windows.png src/intro-covers.jpg,intro-covers.jpg src/intro-text.png,intro-text.png src/intro.wav,intro.wav src/lang/es.txt,lang-es.txt src/lang/pt.txt,lang-pt.txt src/lang/de.txt,lang-de.txt; do A="$A -resource:$f"; done
mcs -nostdlib -noconfig -sdk:4.8 -langversion:5 -nowarn:0649,0219,1702 -main:Check -out:bin/tests/Tests.exe $A src/*.cs tests/*.cs
export HOME=$(mktemp -d) LC_ALL=C.UTF-8 # a home of their own: nothing of yours is read or changed
python3 tests/servers/gog.py & P1=$!; python3 tests/servers/amazon.py & P2=$!
trap 'kill $P1 $P2 2>/dev/null || true' EXIT
for i in $(seq 50); do (exec 3<>/dev/tcp/127.0.0.1/8197 4<>/dev/tcp/127.0.0.1/8195) 2>/dev/null && break; sleep .2; done
if [ -z "$DISPLAY" ]; then xvfb-run -a -s "-screen 0 1680x1050x24" mono bin/tests/Tests.exe "$@"; else mono bin/tests/Tests.exe "$@"; fi
