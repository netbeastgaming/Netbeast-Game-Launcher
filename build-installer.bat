@echo off
rem Builds Netbeast, then builds Netbeast-Setup.exe (the installer) with Netbeast.exe baked inside it.
setlocal
cd /d "%~dp0"
call build.bat
if errorlevel 1 exit /b 1

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe

rem read the version out of src\Core.cs into installer\version.txt
for /f "tokens=2 delims=^"" %%v in ('findstr /c:"Version = " src\Core.cs') do (
  > installer\version.txt echo|set /p="%%v"
  goto gotver
)
:gotver

"%CSC%" /nologo /target:winexe /optimize+ /win32icon:src\Netbeast.ico /out:bin\Netbeast-Setup.exe ^
  /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /resource:bin\Netbeast.exe,Netbeast.exe /resource:src\netbeast.png,netbeast-logo.png /resource:installer\version.txt,version.txt ^
  installer\Installer.cs
if errorlevel 1 ( echo Build failed. & exit /b 1 )
rem sign the installer too, if signing is set up
if exist signing\settings.bat call sign.bat bin\Netbeast-Setup.exe
echo Built bin\Netbeast-Setup.exe
