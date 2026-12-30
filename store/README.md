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
| CPU temperature and game FPS | They need a driver and administrator rights, so they come from the Sensor Helper, a separate download (Settings → Performance → "Get the helper") |
| The updater and "go back" | The Store brings the updates |
| Restart as administrator, the Defender question, HIDUSBF | They need administrator rights or change drivers |

- Games, launchers and links are started outside the package (`src/Outside.cs`), so a game's saves never land in Netbeast's own storage.
- "Start with Windows" is a start-up task in `AppxManifest.xml`.
- Both editions use the same settings folder.
- The package asks for no file or registry exception (`unvirtualizedResources`). Windows keeps a new folder that a Store app makes straight under AppData in the app's private storage, so a folder that has to be real (Netbeast's own, or a game's save folder that isn't there yet) is made by the go-between in `src/Outside.cs`, which runs outside the package. After a save is put back, the go-between is asked whether the game can see the files; what didn't arrive is said, never left as a hidden copy.
