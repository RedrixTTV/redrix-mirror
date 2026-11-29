@echo off
rem ==========================================================================
rem  build.bat - one-click build for Redrix Mirror
rem
rem  Double-click it, or run it from a console with a target:
rem
rem    build.bat             menu when double-clicked, app build in a console
rem    build.bat app         self-contained publish\RedrixMirror.exe
rem    build.bat installer   app + Inno Setup installer in installer\out
rem    build.bat install     app + install it for the current user
rem    build.bat debug       quick Debug build into bin\, for compiling while coding
rem    build.bat clean       delete bin, obj, publish and installer\out
rem    build.bat help        this list
rem
rem  The build logic itself stays in publish.ps1, installer\build_installer.ps1
rem  and install.ps1 - this file only checks the prerequisites and calls them,
rem  so the publish flags are not duplicated in two places.
rem
rem  Requires the .NET 9 SDK; the installer target also needs Inno Setup 6.
rem  Exit codes: 0 = ok, 1 = build failed, 2 = bad usage, 3 = prerequisite missing.
rem  ASCII only on purpose - batch files are read in the OEM code page.
rem ==========================================================================
setlocal EnableExtensions EnableDelayedExpansion
cd /d "%~dp0"

rem Keep the window open only on a real double-click from Explorer, never when a
rem script or CI runs this with a target - a pause would hang the build there.
rem On a double-click cmd was started just to run this file, so its own command
rem line contains the file name, and no arguments were passed.
set "KEEPOPEN="
set "CMDLINE=%cmdcmdline%"
if not "%~1"=="" goto :no_keepopen
echo !CMDLINE! | find /i "%~nx0" >nul 2>&1 && set "KEEPOPEN=1"
:no_keepopen

rem Which PowerShell runs the existing scripts. Windows PowerShell ships with
rem Windows; pwsh is the fallback for a stripped-down install.
set "PS=powershell"
where powershell >nul 2>&1 || set "PS=pwsh"

call :banner

set "TARGET=%~1"
if not "%TARGET%"=="" goto :dispatch
if defined KEEPOPEN goto :menu
set "TARGET=app"

:dispatch
if /i "%TARGET%"=="app"       goto :build_app
if /i "%TARGET%"=="exe"       goto :build_app
if /i "%TARGET%"=="publish"   goto :build_app
if /i "%TARGET%"=="installer" goto :build_installer
if /i "%TARGET%"=="setup"     goto :build_installer
if /i "%TARGET%"=="release"   goto :build_installer
if /i "%TARGET%"=="all"       goto :build_installer
if /i "%TARGET%"=="install"   goto :install_local
if /i "%TARGET%"=="deploy"    goto :install_local
if /i "%TARGET%"=="debug"     goto :build_debug
if /i "%TARGET%"=="dev"       goto :build_debug
if /i "%TARGET%"=="clean"     goto :clean
if /i "%TARGET%"=="help"      goto :help
if /i "%TARGET%"=="-h"        goto :help
if /i "%TARGET%"=="--help"    goto :help
if /i "%TARGET%"=="/?"        goto :help
echo   Unknown target "%TARGET%".
echo.
goto :help_bad

rem ---------------------------------------------------------------- menu ----
:menu
echo   What would you like to build?
echo.
echo     [1]  App only            -^> publish\RedrixMirror.exe
echo     [2]  App + installer     -^> installer\out\Redrix-Mirror-Setup-x.y.z.exe
echo     [3]  App + install here  -^> %LOCALAPPDATA%\RedrixMirror
echo     [4]  Clean build output
echo     [5]  Quit
echo.
choice /c 12345 /n /m "   Choice [1-5]: "
echo.
if errorlevel 9009 goto :build_app
if errorlevel 5 goto :quit
if errorlevel 4 goto :clean
if errorlevel 3 goto :install_local
if errorlevel 2 goto :build_installer
goto :build_app

rem ------------------------------------------------------------- targets ----
:build_app
call :need_dotnet || goto :missing
echo   Building the self-contained app, via publish.ps1 ...
echo.
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "publish.ps1"
if errorlevel 1 goto :failed
echo.
echo   Done: publish\RedrixMirror.exe
echo   That .exe is self-contained - it runs on a PC without .NET installed.
echo   Next: start it, or run "build.bat install" to install it for this user.
goto :done

:build_installer
call :need_dotnet || goto :missing
echo   Building the app and the Inno Setup installer, via installer\build_installer.ps1 ...
echo.
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "installer\build_installer.ps1"
if errorlevel 1 goto :failed
echo.
echo   Done: installer\out\Redrix-Mirror-Setup-*.exe
goto :done

:install_local
call :need_dotnet || goto :missing
echo   Building the app, then installing it for the current user ...
echo.
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "publish.ps1"
if errorlevel 1 goto :failed
echo.
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "install.ps1"
if errorlevel 1 goto :failed
echo.
echo   Installed. Launch it from the Start menu; it lives in the tray.
goto :done

:build_debug
call :need_dotnet || goto :missing
echo   Quick Debug build, via dotnet build ...
echo.
dotnet build -c Debug
if errorlevel 1 goto :failed
echo.
echo   Done: bin\x64\Debug\net9.0-windows10.0.26100.0\RedrixMirror.exe
echo   That build needs the .NET runtime on this PC. Use "build.bat app" for
echo   the self-contained single file you can copy to another PC.
goto :done

:clean
echo   Removing build output ...
for %%d in ("bin" "obj" "publish" "installer\out") do call :rmdir %%d
echo.
echo   Clean. An installed copy and its mirror_config.json are untouched.
goto :done

rem ----------------------------------------------------------- utilities ----
:rmdir
if not exist "%~1" exit /b 0
rmdir /s /q "%~1" 2>nul
if exist "%~1" echo     could not remove %~1 - is RedrixMirror.exe still running?
if not exist "%~1" echo     removed %~1
exit /b 0

rem Version straight out of the csproj, for the banner only. findstr picks the
rem one line that has a digit right after the tag - which is the <Version> line
rem and not <TargetPlatformMinVersion> or a PackageReference. Filtering first
rem matters: splitting every line on < and > would hand tokens containing
rem quotation marks to IF, and those break the comparison outright.
:banner
set "VER="
for /f "tokens=3 delims=<>" %%a in ('findstr /i /r /c:"^ *.Version.[0-9]" RedrixMirror.csproj 2^>nul') do set "VER=%%a"
echo.
if defined VER echo   Redrix Mirror v!VER!  -  build
if not defined VER echo   Redrix Mirror  -  build
echo   ------------------------------------------------------------------
echo.
exit /b 0

rem Checks for a usable SDK; sets WHY for the message in :missing.
:need_dotnet
set "WHY="
where dotnet >nul 2>&1
if errorlevel 1 goto :need_nodotnet
set "SDKMAJOR="
for /f "tokens=1 delims=." %%a in ('dotnet --version 2^>nul') do set "SDKMAJOR=%%a"
if not defined SDKMAJOR goto :need_nosdk
if !SDKMAJOR! LSS 9 goto :need_oldsdk
echo   .NET SDK found:
dotnet --version
echo.
exit /b 0
:need_nodotnet
set "WHY=nodotnet"
exit /b 1
:need_nosdk
set "WHY=nosdk"
exit /b 1
:need_oldsdk
set "WHY=oldsdk"
exit /b 1

rem ------------------------------------------------------------- outcomes ----
:missing
echo.
if "!WHY!"=="oldsdk" echo   The installed .NET SDK is version !SDKMAJOR!, but this project targets
if "!WHY!"=="oldsdk" echo   net9.0-windows, so SDK 9 or newer is required.
if not "!WHY!"=="oldsdk" echo   The .NET 9 SDK was not found on this PC.
echo.
echo   Install it with:
echo     winget install Microsoft.DotNet.SDK.9
echo.
echo   or download it from:
echo     https://dotnet.microsoft.com/download/dotnet/9.0
echo.
echo   The SDK is only needed to build. A finished RedrixMirror.exe from
echo   "build.bat app" is self-contained and runs without any .NET install.
set "RC=3"
goto :end

:failed
echo.
echo   BUILD FAILED - see the messages above.
echo.
echo   Common causes:
echo     - first build without internet: NuGet has to fetch the Vortice.Direct3D11,
echo       Vortice.DXGI and Vortice.D3DCompiler packages
echo     - installer target without Inno Setup 6 - https://jrsoftware.org/isinfo.php
echo     - publish\ or bin\ locked because RedrixMirror.exe is still running:
echo       quit it from the tray icon and try again
set "RC=1"
goto :end

:help
set "RC=0"
goto :help_print

:help_bad
set "RC=2"

:help_print
echo   Usage: build.bat [target]
echo.
echo     app         self-contained publish\RedrixMirror.exe   [default]
echo     installer   app + Inno Setup installer in installer\out
echo     install     app + install it for the current user
echo     debug       quick Debug build into bin\
echo     clean       delete bin, obj, publish and installer\out
echo     help        this list
echo.
echo   Double-clicking build.bat opens a small menu instead.
echo   Requires the .NET 9 SDK; the installer target also needs Inno Setup 6.
goto :end

:quit
echo   Nothing built.
set "RC=0"
goto :end

:done
set "RC=0"

:end
echo.
if defined KEEPOPEN pause
exit /b %RC%
