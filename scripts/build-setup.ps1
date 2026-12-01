<#
.SYNOPSIS
    Builds the Sukun installer as a single self-contained .NET Framework WPF setup executable.

.DESCRIPTION
    The setup wizard itself runs on the .NET Framework 4.8 that ships with Windows 10/11, so it
    starts on a clean PC. The published Sukun app is assembled into a self-contained folder from the
    local .NET 8 runtime, zipped, and embedded in the setup EXE. No network access, NuGet packages, or
    administrator rights are required to build or run it.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-setup.ps1
#>
[CmdletBinding()]
param(
    [switch]$SkipPayloadTest,
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$scriptDirectory = Split-Path -Parent $MyInvocation.MyCommand.Definition
$windowsRoot = Split-Path -Parent $scriptDirectory
$repoRoot = $windowsRoot
$dotnet = Join-Path $repoRoot '.tools\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) {
    $command = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $command) { throw 'No .NET SDK found.' }
    $dotnet = $command.Source
}

$env:DOTNET_CLI_HOME = Join-Path $repoRoot '.tools\cli-home'
$env:NUGET_PACKAGES = Join-Path $repoRoot '.tools\nuget'
$env:DOTNET_ROOT = Split-Path -Parent $dotnet
$env:MSBUILDDISABLENODEREUSE = '1'

$artifacts = Join-Path $windowsRoot 'artifacts'
$appPublish = Join-Path $artifacts 'app-fd'
$appSelfContained = Join-Path $artifacts 'app-sc'
$payload = Join-Path $artifacts 'payload.zip'
$setupSource = Join-Path $windowsRoot 'src\Sukun.Setup\Program.cs'
$appThemes = Join-Path $windowsRoot 'src\Sukun.App\Themes'
$localization = Join-Path $windowsRoot 'src\Sukun.Core\Localization'
$assets = Join-Path $windowsRoot 'src\Sukun.App\Assets'
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $artifacts 'SukunSetup.exe'
}
$legacyCompiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $legacyCompiler)) {
    throw '.NET Framework 4.8 csc.exe is required to build the setup wizard.'
}

function Reset-Directory([string]$path) {
    if (Test-Path $path) { Remove-Item -Recurse -Force $path }
    New-Item -ItemType Directory -Force -Path $path | Out-Null
}

Write-Host '==> Restoring Windows app packages' -ForegroundColor Cyan
& $dotnet restore (Join-Path $windowsRoot 'src\Sukun.App\Sukun.App.csproj') -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }

Write-Host '==> Publishing Sukun (framework-dependent staging)' -ForegroundColor Cyan
Reset-Directory $appPublish
& $dotnet publish (Join-Path $windowsRoot 'src\Sukun.App\Sukun.App.csproj') -c Release -o $appPublish --no-restore -nologo -v q -m:1 -nodeReuse:false
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

Write-Host '==> Assembling a self-contained app from the local .NET runtime' -ForegroundColor Cyan
Reset-Directory $appSelfContained
Copy-Item (Join-Path $appPublish '*') $appSelfContained -Recurse -Force

$dotnetRoot = Split-Path -Parent $dotnet
$sharedRoot = Join-Path $dotnetRoot 'shared'
$netCore = Get-ChildItem (Join-Path $sharedRoot 'Microsoft.NETCore.App') -Directory |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1
$desktop = Get-ChildItem (Join-Path $sharedRoot 'Microsoft.WindowsDesktop.App') -Directory |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1
$hostFxr = Get-ChildItem (Join-Path $dotnetRoot 'host\fxr') -Directory |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1
if (-not $netCore -or -not $desktop -or -not $hostFxr) { throw 'Could not find the .NET 8 runtime.' }

Copy-Item (Join-Path $netCore.FullName '*') $appSelfContained -Recurse -Force
Copy-Item (Join-Path $desktop.FullName '*') $appSelfContained -Recurse -Force
Copy-Item (Join-Path $hostFxr.FullName '*') $appSelfContained -Recurse -Force

$runtimeConfig = @"
{
  "runtimeOptions": {
    "tfm": "net8.0",
    "includedFrameworks": [
      { "name": "Microsoft.NETCore.App", "version": "$($netCore.Name)" },
      { "name": "Microsoft.WindowsDesktop.App", "version": "$($desktop.Name)" }
    ],
    "configProperties": {
      "System.Globalization.Invariant": false,
      "System.Reflection.Metadata.MetadataUpdater.IsSupported": false,
      "System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization": true
    }
  }
}
"@
[System.IO.File]::WriteAllText((Join-Path $appSelfContained 'Sukun.runtimeconfig.json'), $runtimeConfig, (New-Object System.Text.UTF8Encoding($false)))
Remove-Item (Join-Path $appSelfContained 'Sukun.deps.json') -Force -ErrorAction SilentlyContinue
Get-ChildItem $appSelfContained -Filter '*.pdb' | Remove-Item -Force

# The self-contained publish has no deps.json, so native assets must live beside the apphost.
# Flatten the win-x64 runtime and drop the other platform copies from the installer.
$nativeRoot = Join-Path $appSelfContained 'runtimes\win-x64\native'
if (Test-Path $nativeRoot) {
    Copy-Item (Join-Path $nativeRoot '*') $appSelfContained -Force
}
$runtimes = Join-Path $appSelfContained 'runtimes'
if (Test-Path $runtimes) { Remove-Item $runtimes -Recurse -Force }

if (-not $SkipPayloadTest) {
    Write-Host '==> Verifying the self-contained payload' -ForegroundColor Cyan
    $testData = Join-Path $artifacts 'payload-test-data'
    if (Test-Path $testData) { Remove-Item -Recurse -Force $testData }
    $oldPath = $env:PATH
    $oldRoot = $env:DOTNET_ROOT
    $env:PATH = "$env:WINDIR\System32;$env:WINDIR"
    $env:DOTNET_ROOT = ''
    $env:SUKUN_DATA_DIR = $testData
    & (Join-Path $appSelfContained 'Sukun.exe') --selftest | Out-Null
    $exit = $LASTEXITCODE
    $env:PATH = $oldPath
    $env:DOTNET_ROOT = $oldRoot
    Remove-Item Env:\SUKUN_DATA_DIR -ErrorAction SilentlyContinue
    if ($exit -ne 0) { throw 'Self-contained payload failed its self-test.' }
}

Write-Host '==> Packing payload' -ForegroundColor Cyan
if (Test-Path $payload) { Remove-Item $payload -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $appSelfContained, $payload, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host '==> Compiling setup wizard' -ForegroundColor Cyan
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$references = @(
    (Join-Path $framework 'mscorlib.dll'),
    (Join-Path $framework 'System.dll'),
    (Join-Path $framework 'System.Core.dll'),
    (Join-Path $framework 'System.Xml.dll'),
    (Join-Path $framework 'System.Drawing.dll'),
    (Join-Path $framework 'System.Windows.Forms.dll'),
    (Join-Path $framework 'System.Web.Extensions.dll'),
    (Join-Path $framework 'System.IO.Compression.dll'),
    (Join-Path $framework 'System.IO.Compression.FileSystem.dll'),
    (Join-Path $framework 'System.Xaml.dll'),
    (Join-Path $wpf 'PresentationFramework.dll'),
    (Join-Path $wpf 'PresentationCore.dll'),
    (Join-Path $wpf 'WindowsBase.dll')
)

$resources = @(
    @{ Path = (Join-Path $windowsRoot 'src\Sukun.Setup\SetupWindow.xaml'); Name = 'Sukun.Setup.SetupWindow.xaml' },
    @{ Path = (Join-Path $appThemes 'Palette.Light.xaml'); Name = 'Sukun.Setup.Palette.Light.xaml' },
    @{ Path = (Join-Path $appThemes 'Palette.Dark.xaml'); Name = 'Sukun.Setup.Palette.Dark.xaml' },
    @{ Path = (Join-Path $appThemes 'Palette.HighContrast.xaml'); Name = 'Sukun.Setup.Palette.HighContrast.xaml' },
    @{ Path = (Join-Path $appThemes 'Styles.xaml'); Name = 'Sukun.Setup.Styles.xaml' },
    @{ Path = (Join-Path $assets 'sukun.ico'); Name = 'Sukun.Setup.sukun.ico' },
    @{ Path = (Join-Path $assets 'sukun-mark.png'); Name = 'Sukun.Setup.sukun-mark.png' },
    @{ Path = $payload; Name = 'Sukun.Setup.payload.zip' }
)
foreach ($catalog in Get-ChildItem $localization -Filter 'strings.*.json') {
    $resources += @{ Path = $catalog.FullName; Name = ('Sukun.Setup.' + $catalog.Name) }
}

if (Test-Path $OutputPath) { Remove-Item $OutputPath -Force -ErrorAction SilentlyContinue }

$compilerArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/debug-',
    "/out:$OutputPath",
    "/win32icon:$(Join-Path $assets 'sukun.ico')",
    "/win32manifest:$(Join-Path $windowsRoot 'src\Sukun.Setup\app.manifest')"
)
foreach ($reference in $references) { $compilerArgs += "/reference:$reference" }
foreach ($resource in $resources) { $compilerArgs += "/resource:$($resource.Path),$($resource.Name)" }
$compilerArgs += $setupSource
& $legacyCompiler $compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'Setup compilation failed.' }

$sizeMb = [math]::Round((Get-Item $OutputPath).Length / 1MB, 1)
Write-Host "Setup written to $OutputPath ($sizeMb MB)" -ForegroundColor Green
Write-Host 'The wizard runs on the in-box .NET Framework 4.8 and installs a self-contained Sukun.' -ForegroundColor Green
