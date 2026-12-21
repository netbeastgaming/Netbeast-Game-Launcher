# PawnIO (third-party)

Netbeast includes these files, unmodified, for its optional "CPU temperature & game FPS" feature on Windows:

| File | What it is | License |
|---|---|---|
| `bin/PawnIO_setup.exe` | Official signed PawnIO 2.1.0 installer by namazso | GPL-2.0 (`COPYING-GPL-2.0.txt`) |
| `bin/AMDFamily17.bin` | Signed PawnIO module for AMD Ryzen (family 17h-1Ah) sensors | LGPL-2.1 (`COPYING-LGPL-2.1.txt`) |
| `bin/IntelMSR.bin` | Signed PawnIO module for Intel temperature registers | LGPL-2.1 (`COPYING-LGPL-2.1.txt`) |

Source code:

- PawnIO 2.1.0 (matching the installer): `source/PawnIO-2.1.0-source.zip`, also at https://github.com/namazso/PawnIO
- PawnIO modules: `source/PawnIO.Modules-source.zip`, also at https://github.com/namazso/PawnIO.Modules

Netbeast talks to PawnIO only through its device control interface, which PawnIO's license exception covers.
The binaries were taken from LibreHardwareMonitor's repository, which distributes the same files.
