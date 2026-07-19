param(
    [switch]$InstallPS2EXE,
    [switch]$TrustPSGallery,
    [switch]$Standalone
)

$ErrorActionPreference = "Stop"

function Get-AppVersionFromScript {
    param([Parameter(Mandatory = $true)][string]$Path)

    $content = Get-Content -LiteralPath $Path -Raw
    $match = [regex]::Match($content, '\$script:AppVersion\s*=\s*"([^"]+)"')
    if (-not $match.Success) {
        throw "Could not read AppVersion from $Path"
    }
    return $match.Groups[1].Value
}

$baseDir = Split-Path -Path $MyInvocation.MyCommand.Path -Parent
$inputFile = Join-Path -Path $baseDir -ChildPath "analizar_pelis_mejorado.ps1"
$version = Get-AppVersionFromScript -Path $inputFile
$distDir = Join-Path -Path $baseDir -ChildPath "dist"
$packageName = if ($Standalone) { "FixMyVid-$version-standalone" } else { "FixMyVid-$version" }
$packageDir = Join-Path -Path $distDir -ChildPath $packageName
$zipPath = Join-Path -Path $distDir -ChildPath "$packageName.zip"
$compileScript = Join-Path -Path $baseDir -ChildPath "Compilar_VideoFixer.ps1"
$exePath = Join-Path -Path $baseDir -ChildPath "FixMyVid.exe"

New-Item -ItemType Directory -Path $distDir -Force | Out-Null

if (Test-Path -LiteralPath $packageDir -PathType Container) {
    $stamp = Get-Date -Format "yyyyMMdd_HHmmss"
    $packageDir = Join-Path -Path $distDir -ChildPath "$packageName-$stamp"
    $zipPath = Join-Path -Path $distDir -ChildPath "$packageName-$stamp.zip"
}

if (Test-Path -LiteralPath $compileScript -PathType Leaf) {
    $compileArgs = @()
    if ($InstallPS2EXE) { $compileArgs += "-InstallPS2EXE" }
    if ($TrustPSGallery) { $compileArgs += "-TrustPSGallery" }
    & $compileScript @compileArgs
}

$stagedExePath = Join-Path -Path $baseDir -ChildPath ("FixMyVid_{0}.exe" -f $version)
if ((Test-Path -LiteralPath $stagedExePath -PathType Leaf) -and
    (-not (Test-Path -LiteralPath $exePath -PathType Leaf) -or (Get-Item -LiteralPath $stagedExePath).LastWriteTime -gt (Get-Item -LiteralPath $exePath).LastWriteTime)) {
    $exePath = $stagedExePath
}

if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
    throw "Compiled executable not found: $exePath"
}

New-Item -ItemType Directory -Path $packageDir -Force | Out-Null
Copy-Item -LiteralPath $exePath -Destination (Join-Path -Path $packageDir -ChildPath "FixMyVid.exe") -Force

$filesToCopy = if ($Standalone) {
    @()
}
else {
    @(
        "profiles.json",
        "README.md",
        "CHANGELOG.md",
        "VideoFixer.ico"
    )
}

foreach ($file in $filesToCopy) {
    $source = Join-Path -Path $baseDir -ChildPath $file
    if (Test-Path -LiteralPath $source -PathType Leaf) {
        Copy-Item -LiteralPath $source -Destination $packageDir -Force
    }
}

if (-not $Standalone) {
    New-Item -ItemType Directory -Path (Join-Path -Path $packageDir -ChildPath "tools") -Force | Out-Null
    @"
Place optional local ffmpeg tools here:

tools\ffmpeg.exe
tools\ffprobe.exe

Fix My Vid can also use ffmpeg/ffprobe from common Windows install paths or PATH.
"@ | Set-Content -LiteralPath (Join-Path -Path $packageDir -ChildPath "tools\README.txt") -Encoding UTF8
}

Compress-Archive -Path (Join-Path -Path $packageDir -ChildPath "*") -DestinationPath $zipPath -Force

Write-Host "Package folder: $packageDir" -ForegroundColor Green
Write-Host "Package zip   : $zipPath" -ForegroundColor Green
