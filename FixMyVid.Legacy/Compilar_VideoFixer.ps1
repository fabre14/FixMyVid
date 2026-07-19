param(
    [switch]$InstallPS2EXE,
    [switch]$TrustPSGallery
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
$primaryOutputFile = Join-Path -Path $baseDir -ChildPath "FixMyVid.exe"
$outputFile = $primaryOutputFile
$compatibilityOutputFile = Join-Path -Path $baseDir -ChildPath "CompatibilityFixer.exe"
$legacyOutputFile = Join-Path -Path $baseDir -ChildPath "VideoFixer.exe"
$iconFile = Join-Path -Path $baseDir -ChildPath "VideoFixer.ico"
$iconScript = Join-Path -Path $baseDir -ChildPath "Crear_Icono_VideoFixer.ps1"
$version = Get-AppVersionFromScript -Path $inputFile

$usingStagedOutput = $false
if (Test-Path -LiteralPath $primaryOutputFile -PathType Leaf) {
    try {
        $lockProbe = [IO.File]::Open($primaryOutputFile, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $lockProbe.Dispose()
    }
    catch {
        $usingStagedOutput = $true
        $outputFile = Join-Path -Path $baseDir -ChildPath ("FixMyVid_{0}.exe" -f $version)
        Write-Host "FixMyVid.exe is running or locked. Building staged output: $outputFile" -ForegroundColor Yellow
    }
}

if (-not (Test-Path -LiteralPath $iconFile -PathType Leaf) -and (Test-Path -LiteralPath $iconScript -PathType Leaf)) {
    & $iconScript
}

if (-not (Get-Command Invoke-PS2EXE -ErrorAction SilentlyContinue)) {
    if (-not $InstallPS2EXE) {
        throw "PS2EXE is not installed. Run this script again with -InstallPS2EXE, or install it first with: Install-Module ps2exe -Scope CurrentUser"
    }

    if ($TrustPSGallery) {
        Write-Host "Setting PSGallery as trusted for this user..." -ForegroundColor Yellow
        Set-PSRepository -Name PSGallery -InstallationPolicy Trusted
    }

    Write-Host "Installing PS2EXE for the current user..." -ForegroundColor Yellow
    Install-Module ps2exe -Scope CurrentUser -Repository PSGallery -Force -AllowClobber
}

Import-Module ps2exe -ErrorAction Stop

Write-Host "Compiling FixMyVid.exe version $version..." -ForegroundColor Cyan
Invoke-PS2EXE `
    -InputFile $inputFile `
    -OutputFile $outputFile `
    -IconFile $iconFile `
    -NoConsole `
    -STA `
    -Title "Fix My Vid $version" `
    -Description "Video compatibility analyzer and fixer" `
    -Product "Fix My Vid"

if (-not $usingStagedOutput) {
    Copy-Item -LiteralPath $outputFile -Destination $compatibilityOutputFile -Force
    Copy-Item -LiteralPath $outputFile -Destination $legacyOutputFile -Force
}

Write-Host "Done: $outputFile" -ForegroundColor Green
if ($usingStagedOutput) {
    Write-Host "Close FixMyVid.exe, then run the build again to update the primary and compatibility launchers." -ForegroundColor Yellow
}
else {
    Write-Host "Compatibility launchers updated too: $compatibilityOutputFile and $legacyOutputFile" -ForegroundColor Green
}
Write-Host "If you use local ffmpeg tools, place ffmpeg.exe and ffprobe.exe in: $baseDir\tools" -ForegroundColor Green
