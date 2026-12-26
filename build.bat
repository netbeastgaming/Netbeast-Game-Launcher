@echo off
rem Part of Netbeast Gaming Launcher: https://github.com/netbeastgaming/Netbeast-Game-Launcher
rem Builds Netbeast with the C# compiler that ships with Windows (.NET Framework 4.x)
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find the .NET Framework C# compiler.
  exit /b 1
)
if not exist bin mkdir bin
rem The official release keeps its Google secret in src\BuiltInKeys.cs (not in the repo). Without it, YouTube uses your own keys.
if not exist src\BuiltInKeys.cs (
  > src\BuiltInKeys.cs echo static class BuiltInKeys { public const string GoogleSecret = ""; public const string CrashWebhook = ""; public const string DiscordAppId = ""; }
)
rem Discord's SDK and the helper that uses it, when they're here (third_party\Discord\README.md)
set DISCORD=
if exist bin\discord\NetbeastDiscord.exe.gz set DISCORD=/resource:bin\discord\NetbeastDiscord.exe.gz,NetbeastDiscord.exe.gz /resource:bin\discord\discord_partner_sdk.dll.gz,discord_partner_sdk.dll.gz
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:src\Netbeast.ico /out:bin\Netbeast.exe ^
  /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
  /r:third_party\WebView2\Microsoft.Web.WebView2.Core.dll /r:third_party\WebView2\Microsoft.Web.WebView2.WinForms.dll ^
  /resource:third_party\WebView2\Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.Core.dll /resource:third_party\WebView2\Microsoft.Web.WebView2.WinForms.dll,Microsoft.Web.WebView2.WinForms.dll ^
  /resource:third_party\WebView2\WebView2Loader.x64.dll,WebView2Loader.x64.dll /resource:third_party\WebView2\WebView2Loader.x86.dll,WebView2Loader.x86.dll /resource:third_party\WebView2\WebView2Loader.arm64.dll,WebView2Loader.arm64.dll ^
  /resource:third_party\PawnIO\bin\PawnIO_setup.exe,PawnIO_setup.exe /resource:third_party\PawnIO\bin\AMDFamily17.bin,AMDFamily17.bin /resource:third_party\PawnIO\bin\IntelMSR.bin,IntelMSR.bin /resource:src\netbeast.png,netbeast-logo.png /resource:src\intro-windows.png,intro-windows.png /resource:src\intro-covers.jpg,intro-covers.jpg /resource:src\intro-text.png,intro-text.png /resource:src\intro.wav,intro.wav /resource:src\lang\es.txt,lang-es.txt /resource:src\lang\pt.txt,lang-pt.txt /resource:src\lang\de.txt,lang-de.txt %DISCORD% src\*.cs
if errorlevel 1 (
  echo Build failed.
  exit /b 1
)
echo Built bin\Netbeast.exe
rem Signs it too, once signing is set up (SIGNING.md)
if exist signing\settings.bat call sign.bat bin\Netbeast.exe
