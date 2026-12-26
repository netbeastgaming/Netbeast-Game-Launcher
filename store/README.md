# The Microsoft Store edition

`bash store/make.sh` builds `bin/store/Netbeast.msix`. It needs what `build.sh` needs, plus Python with Pillow and `makemsix` from [microsoft/msix-packaging](https://github.com/microsoft/msix-packaging). The Store signs the package itself.

Put what Partner Center shows under **Product identity** in `store/identity.sh` first, then run `bash store/make.sh final`:

```
NAME="Package/Identity/Name"
PUBLISHER="Package/Identity/Publisher (starts with CN=)"
PUBLISHERNAME="Package/Properties/PublisherDisplayName"
```

## What's different

It's the same code, built with `bash build.sh store`. The ordinary Windows and Linux builds don't change.

| Left out | Why |
|---|---|
| CPU temperature and game FPS | They need a driver and administrator rights |
| The updater and "go back" | The Store brings the updates |
| Restart as administrator, the Defender question, HIDUSBF | They need administrator rights or change drivers |

- Games, launchers and links are started outside the package (`src/Outside.cs`), so a game's saves never land in Netbeast's own storage.
- "Start with Windows" is a start-up task in `AppxManifest.xml`.
- Both editions use the same settings folder.
