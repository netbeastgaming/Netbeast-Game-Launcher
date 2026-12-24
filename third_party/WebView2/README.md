# Microsoft Edge WebView2 SDK (1.0.3856.49)

`Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll` and `WebView2Loader.*.dll` are Microsoft's
WebView2 SDK files (Copyright © Microsoft Corporation), signed by Microsoft and redistributed with Netbeast under the
WebView2 SDK license that ships with the Microsoft.Web.WebView2 package: https://www.nuget.org/packages/Microsoft.Web.WebView2

Netbeast uses them to show other services' own web pages (Rumble, EA and Ubisoft sign-in, Discord, Steam chat and Spotify). They are embedded in
Netbeast.exe and unpacked to `%AppData%\Netbeast\webview2` when first needed. The WebView2 Runtime itself is part of
Windows 10 and 11.
