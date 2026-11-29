<#
  install.ps1 - install Redrix Mirror locally (on ANY Windows PC).
  Copies the publish output to %LOCALAPPDATA%\RedrixMirror and creates a Start
  menu shortcut and (optionally) an autostart shortcut. The app listens on no
  port, so nothing here needs the network or administrator rights; run it as
  admin only if you want the leftovers of an older install cleaned up.

  Run:
    powershell -ExecutionPolicy Bypass -File install.ps1                 # standard
    powershell -ExecutionPolicy Bypass -File install.ps1 -NoAutostart    # no autostart at sign-in

  ASCII only: Windows PowerShell 5.1 reads a .ps1 that has no BOM in the ANSI
  code page, where a UTF-8 dash arrives as a smart quote and ends a string
  early - the parse error then points at code that is perfectly fine.
#>
[CmdletBinding()]
param(
    [switch]$NoAutostart
)
$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $dir "publish"
$exeSrc = Join-Path $src "RedrixMirror.exe"
if (-not (Test-Path $exeSrc)) { throw "publish/RedrixMirror.exe not found - run publish.ps1 first." }

$dest = Join-Path $env:LOCALAPPDATA "RedrixMirror"
New-Item -ItemType Directory -Force -Path $dest | Out-Null

# Copy the files - an existing config is NOT overwritten on an update.
$keep = @("mirror_config.json", "app_settings.json")
Get-ChildItem $src -File | ForEach-Object {
    $target = Join-Path $dest $_.Name
    if (($keep -contains $_.Name) -and (Test-Path $target)) { return }
    Copy-Item $_.FullName $target -Force
}
$exe = Join-Path $dest "RedrixMirror.exe"
Write-Host "Installed to: $dest" -ForegroundColor Green

# Start menu shortcut
$wsh = New-Object -ComObject WScript.Shell
function New-Lnk($path) { $l = $wsh.CreateShortcut($path); $l.TargetPath = $exe; $l.WorkingDirectory = $dest; $l.Save() }
New-Lnk (Join-Path ([Environment]::GetFolderPath("Programs")) "Redrix Mirror.lnk")

# Autostart at sign-in
if (-not $NoAutostart) {
    New-Lnk (Join-Path ([Environment]::GetFolderPath("Startup")) "Redrix Mirror.lnk")
    Write-Host "Automatic startup at sign-in configured." -ForegroundColor Green
}

# Clean up after older versions, which ran an HTTP control agent on port 8788.
# This build has no agent and listens on nothing, so the URL ACL and the inbound
# firewall rule it used to need are just leftovers. Removing them needs admin;
# without it, skip quietly - a rule for a port nothing listens on opens nothing.
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltinRole]::Administrator)
if ($isAdmin) {
    try {
        cmd /c "netsh advfirewall firewall delete rule name=`"Redrix Mirror Agent`"" | Out-Null
        cmd /c "netsh advfirewall firewall delete rule name=`"Ritschy Mirror Agent`"" | Out-Null
        cmd /c "netsh http delete urlacl url=http://+:8788/" | Out-Null
        Write-Host "Checked for leftovers of the old control agent (URL ACL / firewall rule)." -ForegroundColor Green
    } catch { }
}

Write-Host ""
Write-Host "Launch: `"$exe`"  -> tray icon -> Settings." -ForegroundColor Cyan
