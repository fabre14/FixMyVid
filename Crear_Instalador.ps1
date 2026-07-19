[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipBuild
)

$baseDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$installerScript = Join-Path $baseDir 'installer\FixMyVid.iss'
$outputDir = Join-Path $baseDir 'installer\output'

if (-not (Test-Path -LiteralPath $installerScript -PathType Leaf)) {
    throw "Installer definition is missing: $installerScript"
}

if (-not $SkipBuild) {
    & (Join-Path $baseDir 'Publicar_Paquetes_Instalador.ps1') -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) { throw "Fix My Vid self-contained publish failed with exit code $LASTEXITCODE." }
}

$isccCandidates = @(
    $env:ISCC_PATH,
    'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
    'C:\Program Files\Inno Setup 6\ISCC.exe',
    (Get-Command ISCC.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue)
) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }

$iscc = $isccCandidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 was not found. Install it from https://jrsoftware.org/isinfo.php or set ISCC_PATH to ISCC.exe."
}

New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
& $iscc "/O$outputDir" $installerScript
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }

$installer = Get-ChildItem -LiteralPath $outputDir -Filter 'FixMyVid-Setup-*.exe' -File |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
if (-not $installer) { throw 'Inno Setup completed but no installer executable was produced.' }

Write-Host "Installer created: $($installer.FullName)" -ForegroundColor Green
