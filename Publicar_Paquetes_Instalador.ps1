[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$baseDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$stagingRoot = Join-Path $baseDir 'installer\staging'
$desktopOutput = Join-Path $stagingRoot 'Desktop'
$launcherOutput = Join-Path $stagingRoot 'Local'
$engineOutput = Join-Path $stagingRoot 'Engine'
$licensesOutput = Join-Path $stagingRoot 'LICENSES'

if (Test-Path -LiteralPath $stagingRoot) {
    Remove-Item -LiteralPath $stagingRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $desktopOutput,$launcherOutput,$engineOutput,$licensesOutput -Force | Out-Null

function Publish-FixMyVidProject {
    param([string]$Project, [string]$Destination)

    & dotnet publish $Project --configuration $Configuration --runtime win-x64 --self-contained true --output $Destination `
        -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $Project with exit code $LASTEXITCODE." }
}

Publish-FixMyVidProject (Join-Path $baseDir 'FixMyVid.csproj') $desktopOutput
Publish-FixMyVidProject (Join-Path $baseDir 'FixMyVid.LocalEngine\FixMyVid.LocalEngine.csproj') $engineOutput
Publish-FixMyVidProject (Join-Path $baseDir 'FixMyVid.LocalLauncher\FixMyVid.LocalLauncher.csproj') $launcherOutput

$launcherEngineOutput = Join-Path $launcherOutput 'LocalEngine'
if (Test-Path -LiteralPath $launcherEngineOutput) {
    Remove-Item -LiteralPath $launcherEngineOutput -Recurse -Force
}
New-Item -ItemType Directory -Path $launcherEngineOutput -Force | Out-Null
Copy-Item -Path (Join-Path $engineOutput '*') -Destination $launcherEngineOutput -Recurse -Force

$dashboardOutput = Join-Path $baseDir 'fixmyvid-web\out'
if (-not (Test-Path -LiteralPath $dashboardOutput -PathType Container)) {
    throw "The local dashboard export is missing: $dashboardOutput"
}
$publishedDashboard = Join-Path $launcherEngineOutput 'wwwroot\app'
New-Item -ItemType Directory -Path $publishedDashboard -Force | Out-Null
Copy-Item -Path (Join-Path $dashboardOutput '*') -Destination $publishedDashboard -Recurse -Force

$dotnetRoot = Join-Path ${env:ProgramFiles} 'dotnet'
foreach ($licenseFile in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
    $source = Join-Path $dotnetRoot $licenseFile
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Required .NET notice is missing: $source" }
    Copy-Item -LiteralPath $source -Destination (Join-Path $licensesOutput ("DOTNET-" + $licenseFile)) -Force
}
Copy-Item -LiteralPath (Join-Path $baseDir 'docs\THIRD_PARTY_NOTICES.md') -Destination (Join-Path $licensesOutput 'THIRD_PARTY_NOTICES.md') -Force

Write-Host "Self-contained installer staging created: $stagingRoot" -ForegroundColor Green
