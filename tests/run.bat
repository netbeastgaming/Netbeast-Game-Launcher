@echo off
rem Builds Netbeast's tests with the C# compiler that ships with Windows, and runs them: tests\run.bat [part of a group's name]
setlocal
cd /d "%~dp0.."
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist bin\tests mkdir bin\tests
if not exist src\BuiltInKeys.cs (
  > src\BuiltInKeys.cs echo static class BuiltInKeys { public const string GoogleSecret = ""; public const string CrashWebhook = ""; public const string DiscordAppId = ""; }
)
copy /y third_party\WebView2\Microsoft.Web.WebView2.*.dll bin\tests >nul
"%CSC%" /nologo /nowarn:0649,0219 /main:Check /out:bin\tests\Tests.exe ^
  /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
  /r:third_party\WebView2\Microsoft.Web.WebView2.Core.dll /r:third_party\WebView2\Microsoft.Web.WebView2.WinForms.dll ^
  /resource:src\netbeast.png,netbeast-logo.png /resource:src\intro-windows.png,intro-windows.png /resource:src\intro-covers.jpg,intro-covers.jpg /resource:src\intro-text.png,intro-text.png /resource:src\intro.wav,intro.wav /resource:src\lang\es.txt,lang-es.txt /resource:src\lang\pt.txt,lang-pt.txt /resource:src\lang\de.txt,lang-de.txt src\*.cs tests\*.cs
if errorlevel 1 exit /b 1
bin\tests\Tests.exe %*
