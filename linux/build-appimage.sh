#!/usr/bin/env bash
# Builds Netbeast's Linux file, bin/Netbeast-x86_64.AppImage: one file with Netbeast and everything it needs inside, so nobody has to install Mono.
# Needs: mono-complete (to build Netbeast), python3, dpkg-deb, patchelf, curl.
set -e -o pipefail
cd "$(dirname "$0")/.."
bash build.sh linux
B=bin/linux; A=$B/AppDir; mkdir -p $B
[ -d $B/mono/usr ] || python3 linux/get-mono.py $B/mono
for f in appimagetool-x86_64.AppImage:AppImage/appimagetool runtime-x86_64:AppImage/type2-runtime; do n=${f%%:*}; [ -s $B/$n ] || curl -fsSL -o $B/$n https://github.com/${f#*:}/releases/download/continuous/$n; done
chmod +x $B/appimagetool-x86_64.AppImage
[ ! -d $A ] || mv $A "$(mktemp -d)/"
mkdir -p $A/usr/bin $A/usr/lib/mono/4.5 $A/usr/etc $A/usr/share/netbeast $A/usr/share/doc $A/usr/share/icons/hicolor/256x256/apps
M=$B/mono
cp $M/usr/bin/mono-sgen $M/usr/bin/secret-tool $A/usr/bin/
cp -rL $M/etc/mono $A/usr/etc/
cp -r $M/usr/lib/mono/gac $A/usr/lib/mono/; cp -d $M/usr/lib/mono/4.5/*.dll $A/usr/lib/mono/4.5/; cp -L $M/usr/lib/mono/4.5/mscorlib.dll $M/usr/lib/mono/4.5/cert-sync.exe $A/usr/lib/mono/4.5/
for l in $M/usr/lib/libMonoPosixHelper.so $M/usr/lib/libmono-btls-shared.so $M/usr/lib/libmono-native.so third_party/libgdiplus/libgdiplus.so.0; do cp -L $l $A/usr/lib/; done
# what they need, except what every desktop has itself (X11, fontconfig, freetype, zlib, expat)
for l in libcairo.so.2 libpixman-1.so.0 libpng16.so.16 libxcb-render.so.0 libxcb-shm.so.0 libXrender.so.1 libXext.so.6 libexif.so.12 libgif.so.7 libtiff.so.5 libjpeg.so.8 libwebp.so.6 libjbig.so.0 libzstd.so.1 liblzma.so.5 libglib-2.0.so.0 libgobject-2.0.so.0 libgio-2.0.so.0 libgmodule-2.0.so.0 libpcre.so.3 libffi.so.7 libsecret-1.so.0 libgcrypt.so.20 libgpg-error.so.0 libgssapi_krb5.so.2 libkrb5.so.3 libk5crypto.so.3 libkrb5support.so.0 libcom_err.so.2 libkeyutils.so.1 libpango-1.0.so.0 libpangocairo-1.0.so.0 libpangoft2-1.0.so.0 libharfbuzz.so.0 libfribidi.so.0 libthai.so.0 libdatrie.so.1 libgraphite2.so.3; do
  cp -L "$(find $M -name $l | head -1)" $A/usr/lib/$l
done
# spares, used only on a system that doesn't have its own (see AppRun)
python3 -c 'import fontTools' 2>/dev/null && [ -n "$NOTO" ] && python3 linux/fonts/make.py "$NOTO"      # NOTO=<folder with the Noto fonts>: makes the icon font again after new icons
mkdir -p $A/usr/lib/spares $A/usr/share/netbeast/fonts; cp linux/fonts/*.ttf linux/fonts/OFL.txt $A/usr/share/netbeast/fonts/
for l in libX11.so.6 libxcb.so.1 libXau.so.6 libXdmcp.so.6 libbsd.so.0 libXcursor.so.1 libXfixes.so.3 libXi.so.6 libXinerama.so.1 libfontconfig.so.1 libfreetype.so.6 libexpat.so.1 libuuid.so.1 libz.so.1 libstdc++.so.6 libgcc_s.so.1; do
  cp -L "$(find $M -name $l | head -1)" $A/usr/lib/spares/$l
done
chmod u+w -R $A
# each looks for the others beside itself, so nothing on the system has to change (and games started from Netbeast don't get these libraries)
for l in $A/usr/lib/*.so*; do patchelf --force-rpath --set-rpath '$ORIGIN' $l; done
for b in $A/usr/bin/*; do patchelf --force-rpath --set-rpath '$ORIGIN/../lib' $b; done
sed -i 's#target="libgdiplus.so.0"#target="$mono_libdir/libgdiplus.so.0"#' $A/usr/etc/mono/config
for p in $M/usr/share/doc/*/; do n=$(basename $p); [ ! -f $p/copyright ] || cp -L $p/copyright $A/usr/share/doc/$n.txt; done
cp LICENSE $A/usr/share/doc/netbeast.txt; cp third_party/libgdiplus/LICENSE $A/usr/share/doc/libgdiplus.txt
cp $B/Netbeast.exe $A/usr/share/netbeast/
cp src/netbeast.png $A/netbeast.png; cp src/netbeast.png $A/.DirIcon; cp src/netbeast.png $A/usr/share/icons/hicolor/256x256/apps/
printf '[Desktop Entry]\nType=Application\nName=Netbeast\nComment=All your games, one hub\nExec=AppRun\nIcon=netbeast\nCategories=Game;\nTerminal=false\n' > $A/netbeast.desktop
cp linux/AppRun $A/AppRun; chmod +x $A/AppRun
ARCH=x86_64 $B/appimagetool-x86_64.AppImage --appimage-extract-and-run --no-appstream --runtime-file $B/runtime-x86_64 $A bin/Netbeast-x86_64.AppImage 2>&1 | tail -3
ls -la bin/Netbeast-x86_64.AppImage
