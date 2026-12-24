@echo off
rem Signs Netbeast.exe with your code-signing certificate, so Windows (SmartScreen and Defender) knows who made it.
rem Set it up once: copy signing\settings.example.bat to signing\settings.bat and fill it in (see SIGNING.md).
rem   sign.bat                -> signs bin\Netbeast.exe
rem   sign.bat path\to\file   -> signs that file, for example bin\Netbeast-Setup.exe
setlocal
set "FILE=%~1"
if "%FILE%"=="" set "FILE=bin\Netbeast.exe"
if not exist "%FILE%" goto nofile
if not exist signing\settings.bat goto nosetup
call signing\settings.bat

rem signtool.exe comes with the Windows SDK: use the newest 64-bit one installed, unless SIGNTOOL is set
set "KITS=%ProgramFiles(x86)%\Windows Kits\10\bin"
if not "%SIGNTOOL%"=="" goto havetool
for /f "delims=" %%S in ('dir /b /s "%KITS%\signtool.exe" 2^>nul ^| findstr /i "\\x64\\"') do set "SIGNTOOL=%%S"
:havetool
if "%SIGNTOOL%"=="" goto notool
if not exist "%SIGNTOOL%" goto notool

if /i "%SIGN_WITH%"=="artifact" goto artifact
if /i "%SIGN_WITH%"=="certificate" goto certificate
echo SIGN_WITH in signing\settings.bat must be "artifact" or "certificate".
exit /b 1

:artifact
rem Microsoft Artifact Signing (formerly Trusted Signing): signs in the cloud with the account in signing\metadata.json
if not exist "%DLIB%" goto nodlib
if not exist signing\metadata.json goto nometadata
"%SIGNTOOL%" sign /v /fd SHA256 /tr http://timestamp.acs.microsoft.com /td SHA256 /dlib "%DLIB%" /dmdf signing\metadata.json "%FILE%"
goto done

:certificate
rem A code-signing certificate on a USB key or in your Windows certificate store, picked by its thumbprint
if "%CERT_THUMBPRINT%"=="" goto nothumb
if "%TIMESTAMP_URL%"=="" set "TIMESTAMP_URL=http://timestamp.digicert.com"
"%SIGNTOOL%" sign /v /fd SHA256 /sha1 %CERT_THUMBPRINT% /tr %TIMESTAMP_URL% /td SHA256 "%FILE%"
goto done

:done
if errorlevel 1 goto failed
"%SIGNTOOL%" verify /pa /q "%FILE%"
if errorlevel 1 goto failed
echo Signed and verified: %FILE%
exit /b 0

:nofile
echo Nothing to sign: "%FILE%" wasn't found.
exit /b 1
:nosetup
echo Signing isn't set up yet: copy signing\settings.example.bat to signing\settings.bat and fill it in. See SIGNING.md.
exit /b 1
:notool
echo signtool.exe wasn't found. Install the Windows SDK, choosing only "Windows SDK Signing Tools for Desktop Apps",
echo or set SIGNTOOL in signing\settings.bat.
exit /b 1
:nodlib
echo The Artifact Signing client wasn't found at "%DLIB%". See SIGNING.md.
exit /b 1
:nometadata
echo signing\metadata.json is missing: copy signing\metadata.example.json to it and fill it in.
exit /b 1
:nothumb
echo Set CERT_THUMBPRINT in signing\settings.bat.
exit /b 1
:failed
echo Signing failed.
exit /b 1
