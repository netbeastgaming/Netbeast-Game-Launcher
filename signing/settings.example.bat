@echo off
rem Settings for sign.bat. The full steps are in SIGNING.md.
rem Copy this file to signing\settings.bat and fill it in. signing\settings.bat stays on your PC (it's not uploaded to GitHub).

rem How to sign: artifact = Microsoft Artifact Signing (formerly Trusted Signing); certificate = a certificate on a USB token / in Windows
set "SIGN_WITH=artifact"

rem --- Artifact Signing ---
rem Where you unpacked the Artifact Signing client (Microsoft.ArtifactSigning.Client / Microsoft.Trusted.Signing.Client NuGet package)
set "DLIB=C:\Tools\ArtifactSigning\bin\x64\Azure.CodeSigning.Dlib.dll"
rem Also fill in signing\metadata.json (copy it from signing\metadata.example.json)

rem --- Certificate on a token or in the Windows certificate store ---
rem The certificate's thumbprint (certmgr.msc -> Personal -> Certificates -> your code-signing certificate -> Details -> Thumbprint)
set "CERT_THUMBPRINT="
rem Your certificate seller's timestamp server (optional)
set "TIMESTAMP_URL=http://timestamp.digicert.com"

rem signtool.exe, if it isn't found by itself
set "SIGNTOOL="
