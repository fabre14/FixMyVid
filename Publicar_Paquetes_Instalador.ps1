[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$LocalOnly
)

$baseDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$stagingRoot = Join-Path $baseDir 'installer\staging'
$desktopOutput = Join-Path $stagingRoot 'Desktop'
$launcherOutput = Join-Path $stagingRoot 'Local'
$licensesOutput = Join-Path $stagingRoot 'LICENSES'

if (Test-Path -LiteralPath $stagingRoot) {
    Remove-Item -LiteralPath $stagingRoot -Recurse -Force
}
$stagingDirectories = @($launcherOutput, $licensesOutput)
if (-not $LocalOnly) { $stagingDirectories += $desktopOutput }
New-Item -ItemType Directory -Path $stagingDirectories -Force | Out-Null

function Publish-FixMyVidProject {
    param([string]$Project, [string]$Destination)

    & dotnet publish $Project --configuration $Configuration --runtime win-x64 --self-contained true --output $Destination `
        -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -p:SatelliteResourceLanguages=en
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $Project with exit code $LASTEXITCODE." }
}

if (-not $LocalOnly) {
    Publish-FixMyVidProject (Join-Path $baseDir 'FixMyVid.csproj') $desktopOutput
}
Publish-FixMyVidProject (Join-Path $baseDir 'FixMyVid.LocalLauncher\FixMyVid.LocalLauncher.csproj') $launcherOutput

$dotnetRoot = Join-Path ${env:ProgramFiles} 'dotnet'
foreach ($licenseFile in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
    $source = Join-Path $dotnetRoot $licenseFile
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Required .NET notice is missing: $source" }
    Copy-Item -LiteralPath $source -Destination (Join-Path $licensesOutput ("DOTNET-" + $licenseFile)) -Force
}
Copy-Item -LiteralPath (Join-Path $baseDir 'docs\THIRD_PARTY_NOTICES.md') -Destination (Join-Path $licensesOutput 'THIRD_PARTY_NOTICES.md') -Force

Write-Host "Self-contained installer staging created: $stagingRoot" -ForegroundColor Green
