<#
  build_installer.ps1 - builds the self-contained app (publish.ps1) and then compiles
  the Inno Setup installer (Redrix-Mirror-Setup-x.y.z.exe) into installer\out\.

  Requirements: .NET 9 SDK + Inno Setup 6 (https://jrsoftware.org/isinfo.php).

  Run:  powershell -ExecutionPolicy Bypass -File installer\build_installer.ps1

  ASCII only: Windows PowerShell 5.1 reads a .ps1 that has no BOM in the ANSI
  code page, where a UTF-8 dash arrives as a smart quote and ends a string
  early - the parse error then points at code that is perfectly fine.
#>
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)  # ..\ (Projekt-Root)

Write-Host "=== 1/2  Build app (publish.ps1) ===" -ForegroundColor Cyan
& powershell -ExecutionPolicy Bypass -File (Join-Path $root "publish.ps1")
if (-not (Test-Path (Join-Path $root "publish\RedrixMirror.exe"))) {
    throw "publish\RedrixMirror.exe is missing - build failed."
}

Write-Host "=== 2/2  Compile installer (ISCC) ===" -ForegroundColor Cyan
$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "ISCC.exe not found - install Inno Setup 6." }

& $iscc (Join-Path $root "installer\RedrixMirror.iss")
Write-Host ""
Write-Host "Done -> installer\out\Redrix-Mirror-Setup-*.exe" -ForegroundColor Green
