<#
.SYNOPSIS
    Installs Sukun for Windows into the current user's profile.

.DESCRIPTION
    Publishes the app if needed, copies it to %LOCALAPPDATA%\Programs\Sukun, creates a Start Menu
    shortcut (and optionally a desktop shortcut), and registers an entry in Apps & features so it can
    be removed cleanly. No administrator rights are required and nothing is written outside HKCU and
    the current user's profile.

.EXAMPLE
    ./scripts/install.ps1
    ./scripts/install.ps1 -DesktopShortcut -Launch
    ./scripts/install.ps1 -Uninstall
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\Sukun'),
    [switch]$DesktopShortcut,
    [switch]$Launch,
    [switch]$Uninstall,
    [switch]$Rebuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repoRoot = $root
$artifacts = Join-Path $root 'artifacts\Sukun'
$startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$shortcutPath = Join-Path $startMenu 'Sukun.lnk'
$desktopShortcutPath = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Sukun.lnk'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Sukun'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Remove-Shortcut([string]$path) {
    if (Test-Path $path) { Remove-Item $path -Force; Write-Host "Removed $path" }
}

if ($Uninstall) {
    Get-Process Sukun -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 400
    Remove-Shortcut $shortcutPath
    Remove-Shortcut $desktopShortcutPath
    if (Test-Path $runKey) {
        $key = Get-Item $runKey
        if ($null -ne $key.GetValue('Sukun')) { Remove-ItemProperty -Path $runKey -Name 'Sukun' -ErrorAction SilentlyContinue }
    }
    if (Test-Path $uninstallKey) { Remove-Item $uninstallKey -Recurse -Force }
    if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force }
    Write-Host 'Sukun has been removed. Your history in %LOCALAPPDATA%\Sukun was left untouched.' -ForegroundColor Green
    return
}

$setupExe = Join-Path $artifacts 'SukunSetup.exe'
if (Test-Path $setupExe) {
    Write-Host 'Using the self-contained SukunSetup.exe installer ...' -ForegroundColor Cyan
    $setupArgs = @('--silent', '--dir', $InstallDir)
    if (-not $DesktopShortcut) { $setupArgs += '--no-desktop' }
    if (-not $Launch) { $setupArgs += '--no-launch' }
    $setupProcess = Start-Process -FilePath $setupExe -ArgumentList $setupArgs -Wait -PassThru
    if ($setupProcess.ExitCode -ne 0) { throw 'SukunSetup failed.' }
    Write-Host "Sukun installed to $InstallDir" -ForegroundColor Green
    return
}
if ($Rebuild -or -not (Test-Path (Join-Path $artifacts 'Sukun.exe'))) {
    Write-Host 'Publishing Sukun …' -ForegroundColor Cyan
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build.ps1') -Configuration Release -Publish -SkipTests
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
}

Get-Process Sukun -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

Write-Host "Installing to $InstallDir …" -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item (Join-Path $artifacts '*') $InstallDir -Recurse -Force

$exe = Join-Path $InstallDir 'Sukun.exe'
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = ''
$shortcut.IconLocation = "$exe,0"
$shortcut.Description = 'Sukun — calm, evidence-based breaks'
$shortcut.Save()
Write-Host "Created $shortcutPath" -ForegroundColor Green

if ($DesktopShortcut) {
    $desktop = $shell.CreateShortcut($desktopShortcutPath)
    $desktop.TargetPath = $exe
    $desktop.WorkingDirectory = ''
    $desktop.IconLocation = "$exe,0"
    $desktop.Description = 'Sukun — calm, evidence-based breaks'
    $desktop.Save()
    Write-Host "Created $desktopShortcutPath" -ForegroundColor Green
}

New-Item -Path $uninstallKey -Force | Out-Null
$uninstallScript = Join-Path $InstallDir 'uninstall.ps1'
Copy-Item (Join-Path $PSScriptRoot 'install.ps1') (Join-Path $InstallDir 'install.ps1') -Force
@'
param([switch]$Uninstall)
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
& (Join-Path $here 'install.ps1') -Uninstall
'@ | Set-Content -Path $uninstallScript -Encoding UTF8

Set-ItemProperty -Path $uninstallKey -Name DisplayName -Value 'Sukun'
Set-ItemProperty -Path $uninstallKey -Name DisplayVersion -Value '1.0.0'
Set-ItemProperty -Path $uninstallKey -Name Publisher -Value 'Sukun'
Set-ItemProperty -Path $uninstallKey -Name InstallLocation -Value $InstallDir
Set-ItemProperty -Path $uninstallKey -Name DisplayIcon -Value "$exe,0"
Set-ItemProperty -Path $uninstallKey -Name UninstallString -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$uninstallScript`""
Set-ItemProperty -Path $uninstallKey -Name NoModify -Value 1 -Type DWord
Set-ItemProperty -Path $uninstallKey -Name NoRepair -Value 1 -Type DWord

Write-Host "`nSukun installed to $InstallDir" -ForegroundColor Green
Write-Host 'Launch it from the Start Menu, or run:' -ForegroundColor Green
Write-Host "  $exe" -ForegroundColor Cyan

if ($Launch) {
    Start-Process -FilePath $exe
    Write-Host 'Sukun started in the notification area.' -ForegroundColor Green
}
