# libgdiplus

What Mono draws with on Linux: [libgdiplus](https://github.com/mono/libgdiplus) 6.1, unmodified, under the MIT license (see `LICENSE`). Netbeast's Linux file (the AppImage) carries it. Ubuntu 20.04's own 6.0.4 stops with an error on some rounded shapes, and newer systems' copies don't run on older ones, so this one was compiled from the 6.1 source on Ubuntu 20.04:

```
sudo apt install build-essential autoconf automake libtool pkg-config libglib2.0-dev libcairo2-dev libpango1.0-dev libjpeg-dev libtiff-dev libgif-dev libpng-dev libexif-dev libfontconfig1-dev libx11-dev
NOCONFIGURE=1 ./autogen.sh; ./configure --prefix=/usr --with-pango --disable-tests; make -C src
strip -o libgdiplus.so.0 src/.libs/libgdiplus.so.0.0.0
```
