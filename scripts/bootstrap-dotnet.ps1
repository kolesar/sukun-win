<#
.SYNOPSIS
    Installs a repository-local .NET 8 SDK into .tools\dotnet (no admin required).

.DESCRIPTION
    Downloads the official dotnet-sdk-8.0 Windows x64 archive for the latest 8.0 patch,
    verifies it extracts, and leaves the repository untouched otherwise. build.ps1 prefers
    this SDK over one on PATH, so the Windows port stays reproducible.
#>
[CmdletBinding()]
param(
    [string]$Version = '8.0.428',
    [string]$InstallDir
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repoRoot = $root
if (-not $InstallDir) { $InstallDir = Join-Path $repoRoot '.tools\dotnet' }

$dotnetExe = Join-Path $InstallDir 'dotnet.exe'
if (Test-Path $dotnetExe) {
    Write-Host ".NET SDK already present: $(& $dotnetExe --version) at $InstallDir" -ForegroundColor Green
    return
}

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$archive = Join-Path $repoRoot ".tools\dotnet-sdk-$Version-win-x64.zip"
$url = "https://builds.dotnet.microsoft.com/dotnet/Sdk/$Version/dotnet-sdk-$Version-win-x64.zip"

New-Item -ItemType Directory -Force -Path (Split-Path -Parent $archive), $InstallDir | Out-Null
if (-not (Test-Path $archive)) {
    Write-Host "Downloading .NET SDK $Version …" -ForegroundColor Cyan
    Invoke-WebRequest -Uri $url -OutFile $archive -UseBasicParsing
}

Write-Host "Extracting to $InstallDir …" -ForegroundColor Cyan
Expand-Archive -Path $archive -DestinationPath $InstallDir -Force

if (-not (Test-Path $dotnetExe)) { throw "Extraction did not produce dotnet.exe" }
Write-Host "Installed .NET SDK $(& $dotnetExe --version)" -ForegroundColor Green
Write-Host "Run windows\scripts\build.ps1 to build Sukun." -ForegroundColor Green
