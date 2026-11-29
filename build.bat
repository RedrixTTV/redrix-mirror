@echo off
setlocal
rem Builds UCMIROR (Universal Capture Mirror): the app and the installer.
rem Output: dist\UCMIROR-x.y.z.exe (portable) and dist\UCMIROR-x.y.z-Setup.exe
rem Needs: .NET 9 SDK  (winget install Microsoft.DotNet.SDK.9)
rem        Inno Setup 6 (winget install JRSoftware.InnoSetup)  - only for the installer
cd /d "%~dp0"
set VERSION=1.24.0

echo === Building UCMIROR.exe ===
if exist publish rmdir /s /q publish
rem Self-contained: the exe runs on any Windows 10/11 PC without installing .NET.
dotnet publish UCMIROR.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:Version=%VERSION% -o publish
if errorlevel 1 goto :fail
if not exist dist mkdir dist
copy /y publish\UCMIROR.exe dist\UCMIROR-%VERSION%.exe >nul
if errorlevel 1 goto :fail
echo Portable app ready: dist\UCMIROR-%VERSION%.exe

echo.
echo === Building installer ===
set ISCC=
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if exist "%LocalAppData%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
if not defined ISCC (
  echo Inno Setup 6 was not found, so only the app was built: dist\UCMIROR-%VERSION%.exe
  echo To also build the installer, run:  winget install JRSoftware.InnoSetup
  echo and then run build.bat again.
  goto :done
)
"%ISCC%" /Q /DAppVersion=%VERSION% installer\UCMIROR.iss
if errorlevel 1 goto :fail
echo.
echo Installer ready: dist\UCMIROR-%VERSION%-Setup.exe
goto :done

:fail
echo.
echo Build failed. See the errors above.
rem GitHub Actions sets CI=true; there is nobody there to press a key.
if not defined CI pause
exit /b 1

:done
if not defined CI pause
