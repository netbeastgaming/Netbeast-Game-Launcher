@echo off
rem Builds Netbeast with the C# compiler that ships with Windows (.NET Framework 4.x)
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find the .NET Framework C# compiler.
  exit /b 1
)
if not exist bin mkdir bin
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:src\Netbeast.ico /out:bin\Netbeast.exe ^
  /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.Security.dll ^
  /resource:third_party\PawnIO\bin\PawnIO_setup.exe,PawnIO_setup.exe /resource:third_party\PawnIO\bin\AMDFamily17.bin,AMDFamily17.bin /resource:third_party\PawnIO\bin\IntelMSR.bin,IntelMSR.bin src\*.cs
if errorlevel 1 (
  echo Build failed.
  exit /b 1
)
echo Built bin\Netbeast.exe
