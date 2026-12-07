[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$IncludeCompanions
)

$baseDir = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path -Path $baseDir -ChildPath 'FixMyVid.csproj'
$localEngineProjectPath = Join-Path -Path $baseDir -ChildPath 'FixMyVid.LocalEngine\FixMyVid.LocalEngine.csproj'
$localLauncherProjectPath = Join-Path -Path $baseDir -ChildPath 'FixMyVid.LocalLauncher\FixMyVid.LocalLauncher.csproj'

& dotnet build $projectPath --configuration $Configuration
if ($LASTEXITCODE -ne 0) { throw "The WPF build failed with exit code $LASTEXITCODE." }

if ($IncludeCompanions) {
& dotnet build $localEngineProjectPath --configuration $Configuration
if ($LASTEXITCODE -ne 0) { throw "The local-engine build failed with exit code $LASTEXITCODE." }

& dotnet build $localLauncherProjectPath --configuration $Configuration
if ($LASTEXITCODE -ne 0) { throw "The local-launcher build failed with exit code $LASTEXITCODE." }
}

$buildDir = Join-Path -Path $baseDir -ChildPath "bin\$Configuration\net8.0-windows"
Write-Host "Desktop executable: $(Join-Path $buildDir 'FixMyVid.exe')" -ForegroundColor Green
if ($IncludeCompanions) { Write-Host 'Optional browser companions also rebuilt.' -ForegroundColor Green }
