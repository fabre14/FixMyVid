[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$baseDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectPath = Join-Path -Path $baseDir -ChildPath 'FixMyVid.csproj'
$localEngineProjectPath = Join-Path -Path $baseDir -ChildPath 'FixMyVid.LocalEngine\FixMyVid.LocalEngine.csproj'
$localLauncherProjectPath = Join-Path -Path $baseDir -ChildPath 'FixMyVid.LocalLauncher\FixMyVid.LocalLauncher.csproj'

& dotnet build $projectPath --configuration $Configuration
if ($LASTEXITCODE -ne 0) { throw "The WPF build failed with exit code $LASTEXITCODE." }

& dotnet build $localEngineProjectPath --configuration $Configuration
if ($LASTEXITCODE -ne 0) { throw "The local-engine build failed with exit code $LASTEXITCODE." }

& dotnet build $localLauncherProjectPath --configuration $Configuration
if ($LASTEXITCODE -ne 0) { throw "The local-launcher build failed with exit code $LASTEXITCODE." }

$buildDir = Join-Path -Path $baseDir -ChildPath "bin\$Configuration\net8.0-windows"
foreach ($fileName in @('FixMyVid.exe', 'FixMyVid.dll', 'FixMyVid.deps.json', 'FixMyVid.runtimeconfig.json')) {
    $sourcePath = Join-Path -Path $buildDir -ChildPath $fileName
    if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) { throw "Build output is missing: $sourcePath" }
    Copy-Item -LiteralPath $sourcePath -Destination (Join-Path -Path $baseDir -ChildPath $fileName) -Force
}

Write-Host "Modern FixMyVid.exe updated in: $baseDir" -ForegroundColor Green
Write-Host "FixMyVid.LocalEngine updated in: $(Join-Path -Path $baseDir -ChildPath "FixMyVid.LocalEngine\bin\$Configuration\net8.0")" -ForegroundColor Green
Write-Host "FixMyVid.LocalLauncher updated in: $(Join-Path -Path $baseDir -ChildPath "FixMyVid.LocalLauncher\bin\$Configuration\net8.0-windows")" -ForegroundColor Green
