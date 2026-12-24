#!/usr/bin/env bash
# Builds Netbeast, then builds Netbeast-Setup.exe (the installer) with Netbeast.exe baked inside it.
set -e
cd "$(dirname "$0")"
bash build.sh                                   # produces bin/Netbeast.exe

VER=$(sed -n 's/.*Version = "\([0-9.]*\)".*/\1/p' src/Core.cs | head -1)
printf "%s" "$VER" > installer/version.txt
# the installer carries the same name and version as Netbeast itself
printf 'using System.Reflection;\n[assembly: AssemblyTitle("Netbeast Gaming Launcher Setup")]\n[assembly: AssemblyProduct("Netbeast Gaming Launcher")]\n[assembly: AssemblyVersion("%s.0")]\n[assembly: AssemblyFileVersion("%s.0")]\n' "$VER" "$VER" > installer/Version.g.cs

R=/usr/lib/mono/4.8-api
if [ ! -f "$R/mscorlib.dll" ]; then echo "Missing $R (install mono-complete or the 4.8 reference assemblies)"; exit 1; fi
mcs -nostdlib -noconfig -sdk:4.8 -target:winexe -optimize+ -win32icon:src/Netbeast.ico -out:bin/Netbeast-Setup.exe \
  -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Drawing.dll -r:$R/System.Windows.Forms.dll \
  -resource:bin/Netbeast.exe,Netbeast.exe -resource:src/netbeast.png,netbeast-logo.png -resource:installer/version.txt,version.txt \
  installer/Installer.cs installer/Version.g.cs
echo "Built bin/Netbeast-Setup.exe (version $VER)"
