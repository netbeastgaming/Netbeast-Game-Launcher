# Signing Netbeast

Windows Defender and SmartScreen warn about programs they don't know. A **code-signing certificate** tells Windows
who made Netbeast.exe; signed releases build up a good reputation, and the warnings stop.

You need a certificate (it proves who you are, so a company checks your ID), then you sign each release with it.
Netbeast's build does the signing for you once it's set up.

Releases aren't signed yet. What Windows shows until then, and how to get past it, is in the [README](README.md#windows).

## 1. Get a certificate (pick one)

**Microsoft Artifact Signing** (formerly *Trusted Signing*): Microsoft's own service, a monthly Azure subscription.
Microsoft checks your identity once, then signs in the cloud: no USB token to keep safe.
Check whether you can sign up first: Microsoft has limited it to some countries and, at times, to organizations only.
<https://azure.microsoft.com/products/artifact-signing>

**A code-signing certificate from a certificate seller** (an "OV" certificate; Certum, Sectigo, DigiCert, SSL.com and others).
Since 2023 these come on a USB security key or in the seller's cloud, not as a file. Some sellers have cheaper
certificates for open-source developers.

## 2. Set up signing on your Windows PC

1. Install **signtool**: the Windows SDK installer, choosing only *Windows SDK Signing Tools for Desktop Apps*.
2. Copy `signing\settings.example.bat` to `signing\settings.bat` and fill it in:
   - **Artifact Signing:** `SIGN_WITH=artifact`. Download the *Artifact Signing Client* (Microsoft's NuGet package
     `Microsoft.Trusted.Signing.Client` / `Microsoft.ArtifactSigning.Client`), unpack it, and set `DLIB` to its
     `bin\x64\Azure.CodeSigning.Dlib.dll`. Copy `signing\metadata.example.json` to `signing\metadata.json` and fill in
     your region's endpoint, signing account and certificate profile. Sign in with `az login` (Azure CLI) before signing.
   - **Certificate on a USB key:** `SIGN_WITH=certificate` and set `CERT_THUMBPRINT` (see the file for where to find it),
     plus your seller's timestamp server if they give one.
3. Build with `build.bat`: it signs `bin\Netbeast.exe` straight after building. Or sign any file with `sign.bat file.exe`.

`signing\settings.bat`, `signing\metadata.json` and certificate files are never uploaded to GitHub (see `.gitignore`).

## 3. Each release

Build, check that `sign.bat` printed **Signed and verified**, then upload the signed Netbeast.exe and
Netbeast-Setup.exe (sign the installer too, with `sign.bat bin\Netbeast-Setup.exe`).
Every release has to be signed: an unsigned build starts from no reputation again.
