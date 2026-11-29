<#
  publish.ps1 - builds Redrix Mirror self-contained (one .exe, no .NET on the target PC) into .\publish\.
  Then run install.ps1 (copies the files and creates the shortcuts).

  Run:  powershell -ExecutionPolicy Bypass -File publish.ps1

  ASCII only: Windows PowerShell 5.1 reads a .ps1 that has no BOM in the ANSI
  code page, where a UTF-8 dash arrives as a smart quote and ends a string
  early - the parse error then points at code that is perfectly fine.
#>
$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $dir
try {
    Write-Host "=== dotnet publish (self-contained, single-file) ===" -ForegroundColor Cyan
    dotnet publish -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -o publish
    $exe = Join-Path $dir "publish\RedrixMirror.exe"
    if (-not (Test-Path $exe)) { throw "Publish failed: $exe was not found." }
    Write-Host "Done: $exe" -ForegroundColor Green
    Write-Host "Next step: install.ps1 (on the target PC)" -ForegroundColor Green
}
finally { Pop-Location }
