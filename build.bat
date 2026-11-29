@echo off
setlocal
rem Builds RedrixMirror.exe and the installer.
rem Needs: .NET 9 SDK  (winget install Microsoft.DotNet.SDK.9)
rem        Inno Setup 6 (winget install JRSoftware.InnoSetup)  - only for the installer
cd /d "%~dp0"
set VERSION=1.22.0

echo === Building RedrixMirror.exe ===
if exist publish rmdir /s /q publish
rem Self-contained: the exe runs on any Windows 10/11 PC without installing .NET.
dotnet publish RedrixMirror.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:Version=%VERSION% -o publish
if errorlevel 1 goto :fail

echo.
echo === Building installer ===
set ISCC=
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if exist "%LocalAppData%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
if not defined ISCC (
  echo Inno Setup 6 was not found, so only the app was built: publish\RedrixMirror.exe
  echo To also build the installer, run:  winget install JRSoftware.InnoSetup
  echo and then run build.bat again.
  goto :done
)
"%ISCC%" /Q /DAppVersion=%VERSION% installer\RedrixMirror.iss
if errorlevel 1 goto :fail
echo.
echo Installer ready: dist\RedrixMirror-Setup-%VERSION%.exe
goto :done

:fail
echo.
echo Build failed. See the errors above.
rem GitHub Actions sets CI=true; there is nobody there to press a key.
if not defined CI pause
exit /b 1

:done
if not defined CI pause
