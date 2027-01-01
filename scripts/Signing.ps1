# Run from repository root with PowerShell 7. A rehearsal cannot produce a release artifact.
param([Parameter(Mandatory)][ValidateSet('Build','Package','Verify')][string]$Step,
      [switch]$Rehearse, [switch]$Full)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$version = ([xml](Get-Content FixMyVid.csproj -Raw)).SelectSingleNode('//Version').InnerText
$native = $Full -or !$Rehearse
$root = Join-Path $PWD ('tests/artifacts/sign-' + $(if ($Rehearse -and $Full) {'full-trial'} elseif ($Rehearse) {'trial'} else {'live'}))
$app = "$root/app"
$setup = "FixMyVid-Setup-$version-desktop-framework-dependent.exe"
$pin = $env:SIGNPATH_CERT_SHA256
if ($Rehearse) { $pin = '' }
elseif ($pin -notmatch '^[a-f0-9]{64}$' -or $env:GITHUB_REF -cne "refs/tags/v$version") {
    throw 'Expected the release tag and the approved certificate SHA-256.'
}
function Assert-SignedFile([string]$Path) {
    $s = Get-AuthenticodeSignature -LiteralPath $Path
    if ($s.Status -ne 'Valid' -or !$s.TimeStamperCertificate -or
        $s.SignerCertificate.GetCertHashString('SHA256') -ne $pin) { throw "Untrusted signature on $Path" }
    Assert-Metadata $Path
}
function Assert-Metadata([string]$Path) {
    $v = (Get-Item -LiteralPath $Path).VersionInfo
    if ($v.ProductName.Trim() -ne 'Fix My Vid' -or $v.FileVersion.Trim() -ne "$version.0") { throw "Unexpected metadata on $Path" }
}
function Assert-Payload {
    $expected = @('FixMyVid.exe','FixMyVid.dll','FixMyVid.deps.json','FixMyVid.runtimeconfig.json',
        'FixMyVid.Legacy/analizar_pelis_mejorado.ps1','FixMyVid.Legacy/profiles.json')
    $inventory = @(Get-Content scripts/ocr.sha256)
    if ($native) { $inventory += Get-Content scripts/native-1.5.0.sha256 }
    foreach ($line in $inventory) {
        if ($line -notmatch '^([a-f0-9]{64})  (tools/(?:ocr|restoration)/.+)$') { throw 'Malformed dependency inventory' }
        $relative = $Matches[2]
        if ((Get-FileHash -LiteralPath "$app/$relative").Hash -ne $Matches[1]) { throw "Dependency mismatch: $relative" }
        $expected += $relative
    }
    $actual = Get-ChildItem $app -Force -File -Recurse | ForEach-Object {
        [IO.Path]::GetRelativePath($app,$_.FullName).Replace('\','/')
    }
    if (Compare-Object $expected $actual -CaseSensitive) { throw "Unexpected package contents: $actual" }
}
switch ($Step) {
    Build {
        if (Test-Path $root) { throw "Use a fresh workspace: $root" }
        dotnet build FixMyVid.csproj -c Release -o $app -warnaserror -p:DebugType=None -p:SigningProfile=true "-p:IncludeNativePacks=$native" "-p:UpdateSignerSha256=$pin"
        if ($LASTEXITCODE) { throw 'Build failed' }
        Assert-Payload
        Set-Content "$root/pin.txt" -Value "pin=$pin"
        New-Item "$root/unsigned" -ItemType Directory | Out-Null
        Copy-Item "$app/FixMyVid.exe","$app/FixMyVid.dll" "$root/unsigned"
    }
    Package {
        if ((Get-Content "$root/pin.txt") -ne "pin=$pin") { throw 'Certificate changed' }
        if (!$Rehearse) {
            foreach ($name in 'FixMyVid.exe','FixMyVid.dll') {
                Assert-SignedFile "$root/signed/$name"
                Copy-Item "$root/signed/$name" "$app/$name" -Force
            }
        }
        Assert-Payload
        New-Item "$root/setup" -ItemType Directory | Out-Null
        & 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' /Qp /DFrameworkDependent "/DDesktopSource=$app" "/O$root/setup" installer/FixMyVid.iss
        if ($LASTEXITCODE -or !(Test-Path "$root/setup/$setup")) { throw 'Setup build failed' }
    }
    Verify {
        $folder = if ($Rehearse) { 'setup' } else { 'final' }
        $file = "$root/$folder/$setup"
        foreach ($item in $file,"$app/FixMyVid.exe","$app/FixMyVid.dll") {
            if ($Rehearse) { Assert-Metadata $item } else { Assert-SignedFile $item }
        }
        if (@(Get-ChildItem "$root/$folder" -Filter *.exe).Count -ne 1) { throw 'Unexpected installer count' }
        $hash = (Get-FileHash $file).Hash
        "$hash  $setup" | Set-Content "$file.sha256" -Encoding ascii
        Write-Output "$folder $hash"
    }
}
