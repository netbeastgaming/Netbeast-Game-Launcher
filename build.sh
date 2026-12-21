#!/usr/bin/env bash
# Builds Netbeast on Linux with Mono's C# compiler (sudo apt install mono-complete)
set -e
cd "$(dirname "$0")"
mkdir -p bin
mcs -target:winexe -optimize+ -win32icon:src/Netbeast.ico -out:bin/Netbeast.exe \
  -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll -r:System.Management.dll -r:System.Xml.dll -r:System.Xml.Linq.dll src/*.cs
echo "Built bin/Netbeast.exe"
