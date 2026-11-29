<#
.SYNOPSIS
    Builds, tests and optionally publishes Sukun for Windows.

.DESCRIPTION
    Locates a .NET 8 SDK (the repository-local .tools\dotnet install, or one on PATH),
    builds the app, runs the zero-dependency test suite and optionally publishes.

    Publish modes:
      -Publish                 framework-dependent folder (needs the .NET 8 Desktop Runtime)
      -Publish -SingleFile     framework-dependent single Sukun.exe (needs the runtime)
      -Publish -SelfContained  self-contained, no runtime needed (~150 MB; the first run
                               downloads runtime packs from NuGet)

.EXAMPLE
    ./scripts/build.ps1
    ./scripts/build.ps1 -Configuration Release -Publish
    ./scripts/build.ps1 -Publish -SelfContained
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$Publish,
    [switch]$SingleFile,
    [switch]$SelfContained,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repoRoot = $root
$dotnet = Join-Path $repoRoot '.tools\dotnet\dotnet.exe'

if (-not (Test-Path $dotnet)) {
    $onPath = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $onPath) {
        throw "No .NET SDK found. Install the .NET 8 SDK, or run scripts/bootstrap-dotnet.ps1."
    }
    $dotnet = $onPath.Source
}

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_HOME = Join-Path $repoRoot '.tools\cli-home'
$env:NUGET_PACKAGES = Join-Path $repoRoot '.tools\nuget'
$env:DOTNET_ROOT = Split-Path -Parent $dotnet
$env:MSBUILDDISABLENODEREUSE = '1'
if (-not (Test-Path $env:DOTNET_CLI_HOME)) { New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME | Out-Null }

Write-Host "Using .NET SDK: $(& $dotnet --version) at $dotnet" -ForegroundColor Cyan
Push-Location $root
try {
    Write-Host "`n==> Building Sukun for Windows ($Configuration)" -ForegroundColor Cyan
    & $dotnet build "$root\src\Sukun.App\Sukun.App.csproj" -c $Configuration -v minimal -m:1 -nodeReuse:false
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

    & $dotnet build "$root\tests\Sukun.Tests\Sukun.Tests.csproj" -c $Configuration -v minimal -m:1 -nodeReuse:false
    if ($LASTEXITCODE -ne 0) { throw "Test project build failed with exit code $LASTEXITCODE" }

    if (-not $SkipTests) {
        Write-Host "`n==> Running test suite" -ForegroundColor Cyan
        & $dotnet run --project "$root\tests\Sukun.Tests\Sukun.Tests.csproj" -c $Configuration --no-build
        if ($LASTEXITCODE -ne 0) { throw "Tests failed with exit code $LASTEXITCODE" }
    }

    if ($Publish) {
        $out = Join-Path $root 'artifacts\Sukun'
        Write-Host "`n==> Publishing to $out" -ForegroundColor Cyan
        $publishArgs = @(
            'publish', "$root\src\Sukun.App\Sukun.App.csproj",
            '-c', $Configuration,
            '-r', 'win-x64',
            '-o', $out,
            '-m:1',
            '-nodeReuse:false'
        )
        if ($SelfContained) {
            $publishArgs += @('--self-contained', 'true', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true')
        } elseif ($SingleFile) {
            $publishArgs += @('--self-contained', 'false', '-p:PublishSingleFile=true', '-p:IncludeAllContentForSelfExtract=true')
        } else {
            $publishArgs += @('--self-contained', 'false')
        }

        & $dotnet @publishArgs
        if ($LASTEXITCODE -ne 0) { throw "Publish failed with exit code $LASTEXITCODE" }
        Write-Host "`nSukun.exe published to $out" -ForegroundColor Green
    }
}
finally {
    Pop-Location
}
