# Netbeast on winget

Once this is accepted, people can install Netbeast with one command: `winget install NetbeastGaming.Netbeast`

For every release:

1. Publish the release on GitHub first, with `Netbeast-Setup.exe` attached and the tag `V` plus the version, like `V1.4`.
2. Run `bash winget/make.sh` with the exact `Netbeast-Setup.exe` that's on the release.
3. Send the folder it writes to [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) as a pull request.

To check the files on Windows first: `winget validate <folder>`, then `winget install --manifest <folder>` (needs `winget settings --enable LocalManifestFiles`, once, as administrator).

The installer runs without a window with `/quiet`, and `/dir "folder"` picks another place. Uninstalling the same way: `uninstall.exe /uninstall /quiet`.
