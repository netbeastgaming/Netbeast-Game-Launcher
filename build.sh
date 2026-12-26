#!/usr/bin/env bash
# Part of Netbeast Gaming Launcher: https://github.com/netbeastgaming/Netbeast-Game-Launcher
# Builds Netbeast on Linux with Mono's C# compiler (sudo apt install mono-complete)
set -e
cd "$(dirname "$0")"
mkdir -p bin
# The official release keeps its Google secret in src/BuiltInKeys.cs (not in the repo). Without it, YouTube uses your own keys.
[ -f src/BuiltInKeys.cs ] || printf 'static class BuiltInKeys {\n  public const string GoogleSecret = "";\n  public const string CrashWebhook = "";\n  public const string DiscordAppId = "";\n}\n' > src/BuiltInKeys.cs
# Build against the .NET Framework 4.8 reference libraries, not Mono's own: Mono's have extra methods
# (like newer string.Split overloads) that Windows doesn't, and using them crashes with "method not found".
R=/usr/lib/mono/4.8-api
if [ ! -f "$R/mscorlib.dll" ]; then echo "Missing $R (install mono-complete or the 4.8 reference assemblies)"; exit 1; fi
# Discord's SDK and the helper that uses it, when they're here (third_party/Discord/README.md)
D=
if command -v x86_64-w64-mingw32-gcc >/dev/null; then bash helper/build.sh; fi
if [ -f bin/discord/NetbeastDiscord.exe.gz ]; then for f in NetbeastDiscord.exe.gz discord_partner_sdk.dll.gz; do D="$D -resource:bin/discord/$f,$f"; done; fi
# "bash build.sh linux" leaves out the parts only Windows can use (browser loaders, the CPU temperature driver, Discord's SDK): bin/linux/Netbeast.exe
W="-resource:third_party/WebView2/WebView2Loader.x64.dll,WebView2Loader.x64.dll -resource:third_party/WebView2/WebView2Loader.x86.dll,WebView2Loader.x86.dll -resource:third_party/WebView2/WebView2Loader.arm64.dll,WebView2Loader.arm64.dll -resource:third_party/PawnIO/bin/PawnIO_setup.exe,PawnIO_setup.exe -resource:third_party/PawnIO/bin/AMDFamily17.bin,AMDFamily17.bin -resource:third_party/PawnIO/bin/IntelMSR.bin,IntelMSR.bin"
OUT=bin/Netbeast.exe; if [ "$1" = linux ]; then W=; D=; OUT=bin/linux/Netbeast.exe; mkdir -p bin/linux; fi
# "bash build.sh store" makes the Microsoft Store edition: without the CPU temperature driver, the updater and anything that needs administrator rights (store/README.md)
X=; if [ "$1" = store ]; then W="${W%% -resource:third_party/PawnIO*}"; X=-define:STORE; OUT=bin/store/Netbeast.exe; mkdir -p bin/store; fi
mcs $X -nostdlib -noconfig -sdk:4.8 -target:winexe -optimize+ -win32icon:src/Netbeast.ico -out:$OUT \
  -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Drawing.dll -r:$R/System.Windows.Forms.dll -r:$R/System.Management.dll -r:$R/System.Xml.dll -r:$R/System.Xml.Linq.dll -r:$R/System.Security.dll -r:$R/System.IO.Compression.dll -r:$R/System.IO.Compression.FileSystem.dll \
  -r:third_party/WebView2/Microsoft.Web.WebView2.Core.dll -r:third_party/WebView2/Microsoft.Web.WebView2.WinForms.dll \
  -resource:third_party/WebView2/Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.Core.dll -resource:third_party/WebView2/Microsoft.Web.WebView2.WinForms.dll,Microsoft.Web.WebView2.WinForms.dll \
  $W -resource:src/netbeast.png,netbeast-logo.png -resource:src/intro-windows.png,intro-windows.png -resource:src/intro-covers.jpg,intro-covers.jpg -resource:src/intro-text.png,intro-text.png -resource:src/intro.wav,intro.wav -resource:src/lang/es.txt,lang-es.txt -resource:src/lang/pt.txt,lang-pt.txt -resource:src/lang/de.txt,lang-de.txt $D src/*.cs
echo "Built $OUT"
