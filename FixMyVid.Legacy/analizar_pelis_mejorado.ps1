<#
.SYNOPSIS
Analyzes videos with ffprobe to detect TV/Plex/USB compatibility issues.

.DESCRIPTION
Default mode: analysis only, exporting TXT, CSV, and JSON reports.
Use -CrearScriptConversion to generate a .ps1 file with safe ffmpeg commands.
Use -Convertir to directly process files that have a safe automatic action.
Use -Gui to open the Windows Forms interface.

The script never overwrites originals. Converted outputs are written next to the original with the _fixed suffix.
#>

[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$Carpeta = (Get-Location).Path,
    [string]$FfprobePath = "ffprobe",
    [string]$FfmpegPath = "ffmpeg",
    [switch]$CrearScriptConversion,
    [switch]$Convertir,
    [switch]$Gui,
    [switch]$BridgeAnalyze,
    [switch]$BridgeConvert,
    [switch]$BridgeRecoverIncomplete,
    [switch]$BridgePreviewConvert,
    [switch]$BridgeInspectTracks,
    [switch]$BridgeApplyTracks,
    [switch]$BridgeApplyLanguageProfile,
    [switch]$BridgeEmbedSrt,
    [switch]$BridgeMatchSrtBatch,
    [switch]$BridgeEmbedSrtBatch,
    [switch]$BridgeExtractSubtitles,
    [switch]$BridgeGetSettings,
    [switch]$BridgeSaveSettings,
    [switch]$BridgeSearchOpenSubtitles,
    [switch]$BridgeDownloadOpenSubtitle,
    [switch]$BridgePreviewManualRename,
    [switch]$BridgeApplyManualRename,
    [switch]$BridgeSearchTvmaze,
    [switch]$BridgePreviewTvmazeRename,
    [switch]$BridgeApplyTvmazeRename,
    [switch]$BridgeSearchOnlineSeries,
    [switch]$BridgePreviewOnlineRename,
    [switch]$BridgeApplyOnlineRename,
    [string[]]$BridgeFilePath,
    [string]$BridgeSrtPath,
    [string]$BridgeSrtFolder,
    [string]$BridgeFfmpegPath,
    [string]$BridgeFfprobePath,
    [string]$BridgeOpenSubtitlesApiKey,
    [string]$BridgeTmdbApiKey,
    [string]$BridgeTheTvdbApiKey,
    [string]$BridgeTheTvdbSubscriberPin,
    [string]$BridgeOmdbApiKey,
    [string]$BridgeSearchLanguage = 'es',
    [string]$BridgeSeriesName,
    [string]$BridgeRenameFormat = 'NumberAndFileTitle',
    [string]$BridgeConversionType,
    [string]$BridgeTrackPlans,
    [ValidateSet(16, 18, 22)]
    [int]$BridgeDolbyQuality = 18,
    [ValidateSet('low', 'balanced', 'fast')][string]$BridgeResourceMode = 'balanced',
    [string]$BridgeCancelSignalPath,
    [string]$BridgeOutputRoot,
    [string]$BridgeProgressPath,
    [int]$BridgeTvmazeShowId,
    [string]$BridgeRenameProvider = 'TVmaze',
    [string]$BridgeProviderShowId,
    [int]$BridgeSubtitleFileId,
    [string]$BridgeSubtitleLanguage = 'spa',
    [switch]$BridgeReplaceAllSubtitles,
    [int[]]$BridgeVideoPosition,
    [int[]]$BridgeAudioPosition,
    [int[]]$BridgeSubtitlePosition,
    [switch]$BridgeConvertAudio,
    [string[]]$BridgeAudioLanguage,
    [switch]$BridgeKeepBestAudio,
    [switch]$BridgeKeepOtherAudio,
    [switch]$BridgeRemoveAllSubtitles,
    [switch]$BridgeKeepAllSubtitles,
    [string[]]$BridgeProfileSubtitleLanguage,
    [switch]$BridgeKeepOtherSubtitles,
    [switch]$BridgeConvertVideo,
    [switch]$BridgeConvertSubtitlesToSrt,
    [switch]$BridgeSetOpenSubtitlesApiKey,
    [switch]$BridgeSetTmdbApiKey,
    [switch]$BridgeSetTheTvdbApiKey,
    [switch]$BridgeSetTheTvdbSubscriberPin,
    [switch]$BridgeSetOmdbApiKey,
    [switch]$BridgeSetPostConversionValidation,
    [bool]$BridgePostConversionValidation,
    [switch]$BridgeClearOpenSubtitlesApiKey,
    [switch]$BridgeSubtitleForced,
    [switch]$BridgeSubtitleHearingImpaired,
    [switch]$NoSubfolders,
    [string]$TVProfileId = "samsung_tizen_qled",
    [string]$SalidaDir,
    [string]$ReporteBase,
    [string[]]$Extensiones = @(
        ".mkv", ".mp4", ".m4v", ".avi", ".mov", ".wmv", ".ts", ".m2ts",
        ".mpg", ".mpeg", ".webm", ".divx", ".flv"
    ),
    [object[]]$BridgeProbeCache
)

Set-StrictMode -Version 2.0
$script:AppName = "Fix My Vid"
$script:AppVersion = "2.0.0"

function Test-RunningAsPackagedExe {
    try {
        $processPath = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
        $processName = [IO.Path]::GetFileNameWithoutExtension($processPath)
        return ($processName -notin @("powershell", "pwsh"))
    }
    catch {
        return $false
    }
}

function Get-ApplicationDirectory {
    if (Test-RunningAsPackagedExe) {
        try {
            return Split-Path -Path ([Diagnostics.Process]::GetCurrentProcess().MainModule.FileName) -Parent
        }
        catch {
            return (Get-Location).Path
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($PSScriptRoot)) {
        return $PSScriptRoot
    }

    return (Get-Location).Path
}

function Get-AppIconPath {
    $candidate = Join-Path -Path (Get-ApplicationDirectory) -ChildPath "VideoFixer.ico"
    if (Test-Path -LiteralPath $candidate -PathType Leaf) {
        return $candidate
    }
    return $null
}

function Get-LegacyAppSettingsPath {
    return (Join-Path -Path (Get-ApplicationDirectory) -ChildPath "settings.json")
}

function Get-AppSettingsRegistryPath {
    return "HKCU:\Software\CompatibilityFixer"
}

function Get-OpenSubtitlesApiKey {
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) { return "" }

    try {
        Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
        $protectedValue = (Get-ItemProperty -LiteralPath $registryPath -Name "OpenSubtitlesApiKeyProtected" -ErrorAction Stop).OpenSubtitlesApiKeyProtected
        if ([string]::IsNullOrWhiteSpace($protectedValue)) { return "" }
        $bytes = [Convert]::FromBase64String($protectedValue)
        $plainBytes = [Security.Cryptography.ProtectedData]::Unprotect($bytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
        return [Text.Encoding]::UTF8.GetString($plainBytes)
    }
    catch {
        return ""
    }
}

function Set-OpenSubtitlesApiKey {
    param([AllowEmptyString()][string]$ApiKey)

    Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) {
        New-Item -Path $registryPath -Force | Out-Null
    }

    if ([string]::IsNullOrWhiteSpace($ApiKey)) {
        Remove-ItemProperty -LiteralPath $registryPath -Name "OpenSubtitlesApiKeyProtected" -ErrorAction SilentlyContinue
        return
    }

    $plainBytes = [Text.Encoding]::UTF8.GetBytes($ApiKey.Trim())
    $protectedBytes = [Security.Cryptography.ProtectedData]::Protect($plainBytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
    Set-ItemProperty -LiteralPath $registryPath -Name "OpenSubtitlesApiKeyProtected" -Value ([Convert]::ToBase64String($protectedBytes)) -Force
}

function Get-TmdbApiKey {
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) { return "" }
    try {
        Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
        $protectedValue = (Get-ItemProperty -LiteralPath $registryPath -Name "TmdbApiKeyProtected" -ErrorAction Stop).TmdbApiKeyProtected
        if ([string]::IsNullOrWhiteSpace($protectedValue)) { return "" }
        $bytes = [Convert]::FromBase64String($protectedValue)
        $plainBytes = [Security.Cryptography.ProtectedData]::Unprotect($bytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
        return [Text.Encoding]::UTF8.GetString($plainBytes)
    }
    catch { return "" }
}

function Set-TmdbApiKey {
    param([AllowEmptyString()][string]$ApiKey)

    Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) { New-Item -Path $registryPath -Force | Out-Null }
    if ([string]::IsNullOrWhiteSpace($ApiKey)) {
        Remove-ItemProperty -LiteralPath $registryPath -Name "TmdbApiKeyProtected" -ErrorAction SilentlyContinue
        return
    }
    $plainBytes = [Text.Encoding]::UTF8.GetBytes($ApiKey.Trim())
    $protectedBytes = [Security.Cryptography.ProtectedData]::Protect($plainBytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
    Set-ItemProperty -LiteralPath $registryPath -Name "TmdbApiKeyProtected" -Value ([Convert]::ToBase64String($protectedBytes)) -Force
}

function Get-TheTvdbApiKey {
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) { return "" }
    try {
        Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
        $protectedValue = (Get-ItemProperty -LiteralPath $registryPath -Name "TheTvdbApiKeyProtected" -ErrorAction Stop).TheTvdbApiKeyProtected
        if ([string]::IsNullOrWhiteSpace($protectedValue)) { return "" }
        $bytes = [Convert]::FromBase64String($protectedValue)
        $plainBytes = [Security.Cryptography.ProtectedData]::Unprotect($bytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
        return [Text.Encoding]::UTF8.GetString($plainBytes)
    }
    catch { return "" }
}

function Set-TheTvdbApiKey {
    param([AllowEmptyString()][string]$ApiKey)

    Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) { New-Item -Path $registryPath -Force | Out-Null }
    if ([string]::IsNullOrWhiteSpace($ApiKey)) {
        Remove-ItemProperty -LiteralPath $registryPath -Name "TheTvdbApiKeyProtected" -ErrorAction SilentlyContinue
        return
    }
    $plainBytes = [Text.Encoding]::UTF8.GetBytes($ApiKey.Trim())
    $protectedBytes = [Security.Cryptography.ProtectedData]::Protect($plainBytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
    Set-ItemProperty -LiteralPath $registryPath -Name "TheTvdbApiKeyProtected" -Value ([Convert]::ToBase64String($protectedBytes)) -Force
}

function Get-TheTvdbSubscriberPin {
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) { return "" }
    try {
        Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
        $protectedValue = (Get-ItemProperty -LiteralPath $registryPath -Name "TheTvdbSubscriberPinProtected" -ErrorAction Stop).TheTvdbSubscriberPinProtected
        if ([string]::IsNullOrWhiteSpace($protectedValue)) { return "" }
        $bytes = [Convert]::FromBase64String($protectedValue)
        $plainBytes = [Security.Cryptography.ProtectedData]::Unprotect($bytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
        return [Text.Encoding]::UTF8.GetString($plainBytes)
    }
    catch { return "" }
}

function Set-TheTvdbSubscriberPin {
    param([AllowEmptyString()][string]$SubscriberPin)

    Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) { New-Item -Path $registryPath -Force | Out-Null }
    if ([string]::IsNullOrWhiteSpace($SubscriberPin)) {
        Remove-ItemProperty -LiteralPath $registryPath -Name "TheTvdbSubscriberPinProtected" -ErrorAction SilentlyContinue
        return
    }
    $plainBytes = [Text.Encoding]::UTF8.GetBytes($SubscriberPin.Trim())
    $protectedBytes = [Security.Cryptography.ProtectedData]::Protect($plainBytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
    Set-ItemProperty -LiteralPath $registryPath -Name "TheTvdbSubscriberPinProtected" -Value ([Convert]::ToBase64String($protectedBytes)) -Force
}

function Get-OmdbApiKey {
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) { return "" }
    try {
        Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
        $protectedValue = (Get-ItemProperty -LiteralPath $registryPath -Name "OmdbApiKeyProtected" -ErrorAction Stop).OmdbApiKeyProtected
        if ([string]::IsNullOrWhiteSpace($protectedValue)) { return "" }
        $bytes = [Convert]::FromBase64String($protectedValue)
        $plainBytes = [Security.Cryptography.ProtectedData]::Unprotect($bytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
        return [Text.Encoding]::UTF8.GetString($plainBytes)
    }
    catch { return "" }
}

function Set-OmdbApiKey {
    param([AllowEmptyString()][string]$ApiKey)

    Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) { New-Item -Path $registryPath -Force | Out-Null }
    if ([string]::IsNullOrWhiteSpace($ApiKey)) {
        Remove-ItemProperty -LiteralPath $registryPath -Name "OmdbApiKeyProtected" -ErrorAction SilentlyContinue
        return
    }
    $plainBytes = [Text.Encoding]::UTF8.GetBytes($ApiKey.Trim())
    $protectedBytes = [Security.Cryptography.ProtectedData]::Protect($plainBytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
    Set-ItemProperty -LiteralPath $registryPath -Name "OmdbApiKeyProtected" -Value ([Convert]::ToBase64String($protectedBytes)) -Force
}

function Get-TVProfilesPath {
    return (Join-Path -Path (Get-ApplicationDirectory) -ChildPath "profiles.json")
}

function Read-AppSettings {
    $defaults = [pscustomobject]@{
        Folder = "E:\Pelis"
        IncludeSubfolders = $true
        FfmpegPath = "ffmpeg"
        FfprobePath = "ffprobe"
        Language = "en"
        TVProfileId = "samsung_tizen_qled"
        PostConversionValidation = $false
    }

    try {
        $registryPath = Get-AppSettingsRegistryPath
        if (Test-Path -LiteralPath $registryPath) {
            $loaded = Get-ItemProperty -LiteralPath $registryPath -ErrorAction Stop
        }
        else {
            # Read a pre-0.8 settings file once for a smooth migration, but never create or update it.
            $legacyPath = Get-LegacyAppSettingsPath
            if (-not (Test-Path -LiteralPath $legacyPath -PathType Leaf)) {
                return $defaults
            }
            $loaded = Get-Content -LiteralPath $legacyPath -Raw | ConvertFrom-Json
        }
        foreach ($property in $defaults.PSObject.Properties.Name) {
            $value = Get-PropertyValue -InputObject $loaded -Name $property -Default (Get-PropertyValue -InputObject $defaults -Name $property)
            $defaults.$property = $value
        }
    }
    catch {
        return $defaults
    }

    return $defaults
}

function Save-AppSettings {
    param([Parameter(Mandatory = $true)]$Settings)

    $registryPath = Get-AppSettingsRegistryPath
    if (-not (Test-Path -LiteralPath $registryPath)) {
        New-Item -Path $registryPath -Force | Out-Null
    }

    foreach ($property in $Settings.PSObject.Properties) {
        Set-ItemProperty -LiteralPath $registryPath -Name $property.Name -Value $property.Value -Force
    }
}

function Copy-TVProfile {
    param([Parameter(Mandatory = $true)]$Profile)

    $copy = [ordered]@{}
    foreach ($property in $Profile.PSObject.Properties) {
        $copy[$property.Name] = $property.Value
    }
    return [pscustomobject]$copy
}

function Read-TVProfiles {
    $profilesPath = Get-TVProfilesPath
    if (Test-Path -LiteralPath $profilesPath -PathType Leaf) {
        try {
            return @((Get-Content -LiteralPath $profilesPath -Raw | ConvertFrom-Json).profiles)
        }
        catch {
            # Fall back to built-in defaults if profiles.json is damaged.
        }
    }

    $profiles = @(
        [pscustomobject]@{
            id = "samsung_tizen_qled"
            name = "Samsung Tizen / QLED"
            preferredContainers = @(".mkv", ".mp4", ".m4v")
            preferredVideo = @("h264", "hevc")
            videoIssue = @("av1", "vc1", "mpeg4", "msmpeg4v3")
            videoReview = @("vp9", "mpeg2video")
            preferredAudio = @("ac3", "eac3", "aac")
            audioIssue = @("dts", "truehd", "mlp")
            audioReview = @("alac", "opus", "vorbis", "mp3", "mp2", "flac")
            preferredSubtitles = @("subrip", "srt")
            subtitleIssue = @("hdmv_pgs_subtitle", "pgssub", "dvd_subtitle", "dvb_subtitle", "xsub", "vobsub")
            hevcMp4RequiresHvc1 = $true
            hdr10 = "review"
            dolbyVision = "review"
        },
        [pscustomobject]@{
            id = "lg_webos"
            name = "LG webOS"
            preferredContainers = @(".mkv", ".mp4", ".m4v")
            preferredVideo = @("h264", "hevc")
            videoIssue = @("av1", "vc1", "mpeg4", "msmpeg4v3")
            videoReview = @("vp9", "mpeg2video")
            preferredAudio = @("ac3", "eac3", "aac")
            audioIssue = @("dts", "truehd", "mlp")
            audioReview = @("alac", "opus", "vorbis", "mp3", "mp2", "flac")
            preferredSubtitles = @("subrip", "srt")
            subtitleIssue = @("hdmv_pgs_subtitle", "pgssub", "dvd_subtitle", "dvb_subtitle", "xsub", "vobsub")
            hevcMp4RequiresHvc1 = $false
            hdr10 = "review"
            dolbyVision = "review"
        },
        [pscustomobject]@{
            id = "sony_google_tv"
            name = "Sony / Google TV"
            preferredContainers = @(".mkv", ".mp4", ".m4v")
            preferredVideo = @("h264", "hevc", "vp9")
            videoIssue = @("vc1", "mpeg4", "msmpeg4v3")
            videoReview = @("av1", "mpeg2video")
            preferredAudio = @("ac3", "eac3", "aac")
            audioIssue = @("truehd", "mlp")
            audioReview = @("dts", "alac", "opus", "vorbis", "mp3", "mp2", "flac")
            preferredSubtitles = @("subrip", "srt")
            subtitleIssue = @("hdmv_pgs_subtitle", "pgssub", "dvd_subtitle", "dvb_subtitle", "xsub", "vobsub")
            hevcMp4RequiresHvc1 = $false
            hdr10 = "review"
            dolbyVision = "review"
        },
        [pscustomobject]@{
            id = "android_tv_generic"
            name = "Android TV Generic"
            preferredContainers = @(".mkv", ".mp4", ".m4v")
            preferredVideo = @("h264", "hevc", "vp9")
            videoIssue = @("vc1", "mpeg4", "msmpeg4v3")
            videoReview = @("av1", "mpeg2video")
            preferredAudio = @("ac3", "eac3", "aac")
            audioIssue = @("truehd", "mlp")
            audioReview = @("dts", "alac", "opus", "vorbis", "mp3", "mp2", "flac")
            preferredSubtitles = @("subrip", "srt")
            subtitleIssue = @("hdmv_pgs_subtitle", "pgssub", "dvd_subtitle", "dvb_subtitle", "xsub", "vobsub")
            hevcMp4RequiresHvc1 = $false
            hdr10 = "review"
            dolbyVision = "review"
        },
        [pscustomobject]@{
            id = "plex_direct_play_safe"
            name = "Plex Direct Play Safe"
            preferredContainers = @(".mkv", ".mp4", ".m4v")
            preferredVideo = @("h264", "hevc")
            videoIssue = @("av1", "vp9", "vc1", "mpeg4", "msmpeg4v3")
            videoReview = @("mpeg2video")
            preferredAudio = @("ac3", "eac3", "aac")
            audioIssue = @("dts", "truehd", "mlp")
            audioReview = @("alac", "opus", "vorbis", "mp3", "mp2", "flac")
            preferredSubtitles = @("subrip", "srt")
            subtitleIssue = @("hdmv_pgs_subtitle", "pgssub", "dvd_subtitle", "dvb_subtitle", "xsub", "vobsub")
            hevcMp4RequiresHvc1 = $true
            hdr10 = "review"
            dolbyVision = "review"
        }
    )

    $profiles[0].brand = "Samsung"
    $profiles[0].family = "QLED 2018-2020 (Q60/Q70/Q80)"
    $profiles[0].name = "Samsung - QLED 2018-2020"
    $profiles[0].hdr10 = "supported"
    $profiles[0].dolbyVision = "unsupported"
    $profiles[1].brand = "LG"
    $profiles[1].family = "webOS OLED / UHD 2019+"
    $profiles[1].name = "LG - webOS OLED / UHD 2019+"
    $profiles[1].hdr10 = "supported"
    $profiles[1].dolbyVision = "supported"
    $profiles[2].brand = "Sony"
    $profiles[2].family = "BRAVIA Google TV 2021+"
    $profiles[2].name = "Sony - BRAVIA Google TV 2021+"
    $profiles[2].hdr10 = "supported"
    $profiles[2].dolbyVision = "supported"
    $profiles[3].brand = "Android TV"
    $profiles[3].family = "Generic Android TV / Google TV"
    $profiles[3].name = "Android TV - Generic"
    $profiles[4].brand = "Plex"
    $profiles[4].family = "Conservative Direct Play"
    $profiles[4].name = "Plex - Conservative Direct Play"

    $samsungEarly = Copy-TVProfile -Profile $profiles[0]
    $samsungEarly.id = "samsung_tizen_2016_2017"
    $samsungEarly.name = "Samsung - Tizen UHD 2016-2017"
    $samsungEarly.family = "Tizen UHD 2016-2017"
    $samsungEarly.hdr10 = "review"
    $samsungEarly.videoIssue = @("av1", "vc1", "mpeg4", "msmpeg4v3")
    $samsungLate = Copy-TVProfile -Profile $profiles[0]
    $samsungLate.id = "samsung_tizen_2021_plus"
    $samsungLate.name = "Samsung - QLED / Neo QLED 2021+"
    $samsungLate.family = "QLED / Neo QLED 2021+"
    $samsungLate.videoIssue = @("vc1", "mpeg4", "msmpeg4v3")
    $samsungLate.videoReview = @("av1", "vp9", "mpeg2video")
    $lgEarly = Copy-TVProfile -Profile $profiles[1]
    $lgEarly.id = "lg_webos_2016_2018"
    $lgEarly.name = "LG - webOS 3/4 UHD 2016-2018"
    $lgEarly.family = "webOS 3/4 UHD 2016-2018"
    $lgEarly.dolbyVision = "review"
    $sonyEarly = Copy-TVProfile -Profile $profiles[2]
    $sonyEarly.id = "sony_android_tv_2015_2020"
    $sonyEarly.name = "Sony - BRAVIA Android TV 2015-2020"
    $sonyEarly.family = "BRAVIA Android TV 2015-2020"
    $sonyEarly.dolbyVision = "review"
    $sonyEarly.videoIssue = @("av1", "vc1", "mpeg4", "msmpeg4v3")

    return @($samsungEarly, $profiles[0], $samsungLate, $lgEarly, $profiles[1], $sonyEarly, $profiles[2], $profiles[3], $profiles[4])
}

function Resolve-ToolPath {
    param(
        [Parameter(Mandatory = $true)][string]$ToolPath,
        [Parameter(Mandatory = $true)][string]$ToolName
    )

    $exeName = if ($ToolName -match "probe") { "ffprobe.exe" } else { "ffmpeg.exe" }
    $scriptDir = Get-ApplicationDirectory
    $candidatePaths = New-Object System.Collections.Generic.List[string]
    foreach ($basePath in @($scriptDir, ${env:ProgramFiles}, ${env:ProgramFiles(x86)}, ${env:ProgramData})) {
        if ([string]::IsNullOrWhiteSpace($basePath)) { continue }
        if ($basePath -eq $scriptDir) {
            $candidatePaths.Add((Join-Path -Path $basePath -ChildPath "tools\$exeName"))
            $candidatePaths.Add((Join-Path -Path $basePath -ChildPath "ffmpeg\bin\$exeName"))
            $candidatePaths.Add((Join-Path -Path $basePath -ChildPath "bin\$exeName"))
        }
        elseif ($basePath -eq ${env:ProgramData}) {
            $candidatePaths.Add((Join-Path -Path $basePath -ChildPath "chocolatey\bin\$exeName"))
        }
        else {
            $candidatePaths.Add((Join-Path -Path $basePath -ChildPath "ffmpeg\bin\$exeName"))
        }
    }
    foreach ($fixedPath in @(
        "C:\ffmpeg\bin\$exeName",
        "C:\Program Files\ffmpeg\bin\$exeName",
        "C:\Program Files (x86)\ffmpeg\bin\$exeName",
        "C:\tools\ffmpeg\bin\$exeName",
        "C:\tools\ffmpeg\$exeName"
    )) {
        $candidatePaths.Add($fixedPath)
    }

    if ([string]::IsNullOrWhiteSpace($ToolPath)) {
        $ToolPath = $exeName
    }

    if (Test-Path -LiteralPath $ToolPath -PathType Leaf) {
        return (Resolve-Path -LiteralPath $ToolPath).Path
    }

    if ($ToolPath -in @("ffmpeg", "ffmpeg.exe", "ffprobe", "ffprobe.exe")) {
        foreach ($candidate in $candidatePaths) {
            if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
                return (Resolve-Path -LiteralPath $candidate).Path
            }
        }
    }

    try {
        $whereResults = @(& where.exe $exeName 2>$null)
        foreach ($whereResult in $whereResults) {
            $candidate = ($whereResult -as [string]).Trim()
            if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
                return (Resolve-Path -LiteralPath $candidate).Path
            }
        }
    }
    catch {
        # where.exe is only a convenience lookup; fall through to Get-Command.
    }

    $wingetRoot = Join-Path -Path ${env:LOCALAPPDATA} -ChildPath "Microsoft\WinGet\Packages"
    if (Test-Path -LiteralPath $wingetRoot -PathType Container) {
        try {
            $wingetTool = @(Get-ChildItem -LiteralPath $wingetRoot -Filter $exeName -File -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1)
            if ($wingetTool.Count -gt 0) { return $wingetTool[0].FullName }
        }
        catch {
            # Winget package discovery is optional; continue with normal command lookup.
        }
    }

    $cmd = Get-Command $ToolPath -ErrorAction SilentlyContinue
    if ($null -ne $cmd) {
        return $cmd.Source
    }

    throw "$ToolName was not found. The app checked its own folder, common Windows install folders, and 'where $exeName'. Put $exeName in .\tools, install it in PATH, or set -$ToolName`Path."
}

function ConvertTo-SafeFileName {
    param([Parameter(Mandatory = $true)][string]$Name)

    $invalid = [IO.Path]::GetInvalidFileNameChars()
    $chars = $Name.ToCharArray() | ForEach-Object {
        if ($invalid -contains $_) { "_" } else { $_ }
    }
    return (-join $chars)
}

function ConvertTo-CommandArgument {
    param([Parameter(Mandatory = $true)][string]$Value)

    return "'" + ($Value -replace "'", "''") + "'"
}

function ConvertTo-ProcessArgument {
    param([Parameter(Mandatory = $true)][string]$Value)

    if ($Value -match "^[A-Za-z0-9_:\.\+\-\/=]+$") {
        return $Value
    }

    return '"' + (($Value -replace '\\', '\\') -replace '"', '\"') + '"'
}

function New-CommandLine {
    param(
        [Parameter(Mandatory = $true)][string]$ExePath,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )

    $quoted = @("&", (ConvertTo-CommandArgument $ExePath))
    foreach ($arg in $Arguments) {
        if ($arg -match "^[A-Za-z0-9_:\.\+\-\/=]+$") {
            $quoted += $arg
        }
        else {
            $quoted += (ConvertTo-CommandArgument $arg)
        }
    }

    return ($quoted -join " ")
}

function Get-PropertyValue {
    param(
        [Parameter(Mandatory = $true)]$InputObject,
        [Parameter(Mandatory = $true)][string]$Name,
        $Default = $null
    )

    if ($null -eq $InputObject) { return $Default }
    $property = $InputObject.PSObject.Properties[$Name]
    if ($null -eq $property -or $null -eq $property.Value) { return $Default }
    return $property.Value
}

function Get-DefaultGuiFolder {
    param([string]$RequestedFolder)

    if (-not [string]::IsNullOrWhiteSpace($RequestedFolder) -and
        $RequestedFolder -ne (Get-Location).Path) {
        return $RequestedFolder
    }

    if (Test-Path -LiteralPath "E:\Pelis" -PathType Container) {
        return "E:\Pelis"
    }

    if (Test-Path -LiteralPath "E:\Series" -PathType Container) {
        return "E:\Series"
    }

    return $RequestedFolder
}

function Get-VideoFiles {
    param(
        [Parameter(Mandatory = $true)][string]$RootPath,
        [Parameter(Mandatory = $true)][string[]]$Extensions,
        [bool]$IncludeSubfolders = $true
    )

    $extensionSet = @{}
    foreach ($ext in $Extensions) {
        $extensionSet[$ext.ToLowerInvariant()] = $true
    }

    $getChildParams = @{
        LiteralPath = $RootPath
        File = $true
        ErrorAction = "Stop"
    }
    if ($IncludeSubfolders) {
        $getChildParams["Recurse"] = $true
    }

    Get-ChildItem @getChildParams |
        Where-Object {
            $extensionSet.ContainsKey($_.Extension.ToLowerInvariant()) -and
            ($_.FullName -notmatch "\\_COMPATIBLE_TV(\\|$)")
        } |
        Sort-Object FullName
}

function Invoke-FfprobeJson {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [Parameter(Mandatory = $true)][string]$FfprobeExe,
        [switch]$SampleVideoFrames,
        [ref]$RawJson
    )

    $errFile = [IO.Path]::GetTempFileName()
    try {
        $args = @('-v', 'error', '-print_format', 'json')
        if ($SampleVideoFrames) {
            $args += @('-select_streams', 'v:0', '-read_intervals', '%+#32', '-show_entries', 'frame_side_data=side_data_type')
        } else {
            $args += @('-show_format', '-show_streams')
        }
        $args += $FilePath

        $jsonText = & $FfprobeExe @args 2> $errFile
        $exitCode = $LASTEXITCODE
        $stderr = Get-Content -LiteralPath $errFile -Raw -ErrorAction SilentlyContinue

        if ($exitCode -ne 0) {
            if ([string]::IsNullOrWhiteSpace($stderr)) {
                $stderr = "ffprobe exited with code $exitCode."
            }
            throw $stderr.Trim()
        }

        $text = $jsonText -join "`n"
        if ([string]::IsNullOrWhiteSpace($text)) {
            throw "ffprobe did not return JSON."
        }

        $result = $text | ConvertFrom-Json -ErrorAction Stop
        if ($null -ne $RawJson) { $RawJson.Value = $text }
        return $result
    }
    finally {
        Remove-Item -LiteralPath $errFile -Force -ErrorAction SilentlyContinue
    }
}

function Get-RelativePathSafe {
    param(
        [Parameter(Mandatory = $true)][string]$RootPath,
        [Parameter(Mandatory = $true)][string]$FilePath
    )

    $rootFull = [IO.Path]::GetFullPath($RootPath).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $fileFull = [IO.Path]::GetFullPath($FilePath)
    $rootUri = [Uri]($rootFull + [IO.Path]::DirectorySeparatorChar)
    $fileUri = [Uri]$fileFull
    return [Uri]::UnescapeDataString($rootUri.MakeRelativeUri($fileUri).ToString()).Replace("/", [IO.Path]::DirectorySeparatorChar)
}

function Test-StreamHasDolbyVision {
    param([Parameter(Mandatory = $true)]$VideoStream)

    if (((Get-PropertyValue -InputObject $VideoStream -Name "profile" -Default "") -as [string]) -match "Dolby Vision") { return $true }
    if (((Get-PropertyValue -InputObject $VideoStream -Name "codec_tag_string" -Default "") -as [string]) -match "^(dvhe|dvh1)$") { return $true }

    $sideDataList = Get-PropertyValue -InputObject $VideoStream -Name "side_data_list"
    if ($null -ne $sideDataList) {
        foreach ($sideData in @($sideDataList)) {
            if (((Get-PropertyValue -InputObject $sideData -Name "side_data_type" -Default "") -as [string]) -match "DOVI|Dolby Vision") {
                return $true
            }
        }
    }

    return $false
}

function Test-StreamHasHdr10 {
    param([Parameter(Mandatory = $true)]$VideoStream)

    if (((Get-PropertyValue -InputObject $VideoStream -Name "color_transfer" -Default "") -as [string]) -eq "smpte2084") { return $true }
    $sideDataList = Get-PropertyValue -InputObject $VideoStream -Name "side_data_list"
    if ($null -ne $sideDataList) {
        foreach ($sideData in @($sideDataList)) {
            if (((Get-PropertyValue -InputObject $sideData -Name "side_data_type" -Default "") -as [string]) -match "Mastering display metadata|Content light level") {
                return $true
            }
        }
    }

    return $false
}

function Test-Hdr10HevcVideo {
    param($Video)

    return ($null -ne $Video -and $Video.codec_name -eq 'hevc' -and $Video.pix_fmt -eq 'yuv420p10le' -and
        $Video.color_primaries -eq 'bt2020' -and $Video.color_transfer -eq 'smpte2084' -and
        $Video.color_space -eq 'bt2020nc' -and $Video.color_range -eq 'tv')
}

function Join-CodecList {
    param($Streams)

    $items = @()
    foreach ($stream in @($Streams)) {
        $codec = ((Get-PropertyValue -InputObject $stream -Name "codec_name" -Default "") -as [string])
        if ([string]::IsNullOrWhiteSpace($codec)) { $codec = "unknown" }

        if (((Get-PropertyValue -InputObject $stream -Name "codec_type" -Default "") -as [string]) -eq "audio") {
            $channels = 0
            $channelsValue = Get-PropertyValue -InputObject $stream -Name "channels"
            if ($null -ne $channelsValue) { $channels = [int]$channelsValue }
            if ($channels -gt 0) { $codec = "$codec/$channels" }
        }

        $items += $codec
    }

    if ($items.Count -eq 0) { return "" }
    return (($items | Select-Object -Unique) -join ", ")
}

function Get-PreferredOutputExtension {
    param(
        [Parameter(Mandatory = $true)]$Item,
        [Parameter(Mandatory = $true)][string]$ConversionType
    )

    if ($ConversionType -in @("VIDEO", "STREAMS", "HDR10_SDR", "HDR10_SDR_1080", "HDR10_SDR_HEVC", "DOVI_SDR", "DOVI_HDR10")) { return ".mkv" }
    if ($ConversionType -eq "REMUX_HEVC_TAG") { return ".mp4" }
    if ($ConversionType -eq "REMUX_CONTAINER") { return ".mkv" }

    $ext = [IO.Path]::GetExtension($Item.FilePath).ToLowerInvariant()
    if ($ext -in @(".mkv", ".mp4", ".m4v")) {
        if ($ext -eq ".m4v") { return ".mp4" }
        return $ext
    }

    return ".mkv"
}

function Get-SafeOutputPath {
    param(
        [Parameter(Mandatory = $true)]$Item,
        [Parameter(Mandatory = $true)][string]$RootPath,
        [AllowEmptyString()][string]$OutputRoot,
        [Parameter(Mandatory = $true)][string]$Extension,
        [switch]$UseOutputRoot,
        [hashtable]$ReservedPaths
    )

    $baseName = ConvertTo-SafeFileName ([IO.Path]::GetFileNameWithoutExtension($Item.FilePath))
    $targetDir = if ($UseOutputRoot) { $OutputRoot } else { Split-Path -Path $Item.FilePath -Parent }

    $candidate = Join-Path -Path $targetDir -ChildPath ($baseName + "_fixed" + $Extension)
    $counter = 1
    while ((Test-Path -LiteralPath $candidate) -or ($null -ne $ReservedPaths -and $ReservedPaths.ContainsKey($candidate))) {
        $candidate = Join-Path -Path $targetDir -ChildPath ("{0}_fixed_{1}{2}" -f $baseName, $counter, $Extension)
        $counter++
    }

    return $candidate
}

function Get-OpenSubtitlesHeaders {
    param([Parameter(Mandatory = $true)][string]$ApiKey)

    return @{
        "Api-Key" = $ApiKey
        "User-Agent" = "FixMyVid v$script:AppVersion"
    }
}

function Get-OpenSubtitlesHash {
    param([Parameter(Mandatory = $true)][string]$FilePath)

    $file = Get-Item -LiteralPath $FilePath -ErrorAction Stop
    if ($file.Length -lt 131072) { return $null }

    Add-Type -AssemblyName System.Numerics
    $modulus = [System.Numerics.BigInteger]::Pow(2, 64)
    [System.Numerics.BigInteger]$sum = $file.Length
    $stream = [IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        foreach ($offset in @(0, ($file.Length - 65536))) {
            $stream.Position = $offset
            $buffer = New-Object byte[] 65536
            $read = 0
            while ($read -lt $buffer.Length) {
                $count = $stream.Read($buffer, $read, $buffer.Length - $read)
                if ($count -le 0) { break }
                $read += $count
            }
            for ($index = 0; $index -le ($read - 8); $index += 8) {
                $sum = ($sum + [System.Numerics.BigInteger][BitConverter]::ToUInt64($buffer, $index)) % $modulus
            }
        }
    }
    finally {
        $stream.Dispose()
    }

    return $sum.ToString("x16")
}

function Get-SubtitleSearchQuery {
    param([Parameter(Mandatory = $true)][string]$FilePath)

    $name = [IO.Path]::GetFileNameWithoutExtension($FilePath) -replace '[._]+', ' '
    $name = $name -replace '(?i)\b(2160p|1080p|720p|480p|web[- ]?dl|webrip|bluray|brrip|dvdrip|x264|x265|h\.?(264|265)|hevc|hdr|dts|aac)\b.*$', ''
    return $name.Trim()
}

function Get-OpenSubtitlesResults {
    param(
        [Parameter(Mandatory = $true)][string]$ApiKey,
        [Parameter(Mandatory = $true)][string]$FilePath,
        [Parameter(Mandatory = $true)][string]$Language
    )

    $file = Get-Item -LiteralPath $FilePath -ErrorAction Stop
    $baseQuery = "https://api.opensubtitles.com/api/v1/subtitles?languages=$([Uri]::EscapeDataString($Language))"
    $titleQuery = Get-SubtitleSearchQuery -FilePath $file.FullName
    $queries = New-Object System.Collections.Generic.List[object]
    try { $hash = Get-OpenSubtitlesHash -FilePath $file.FullName } catch { $hash = $null }
    if (-not [string]::IsNullOrWhiteSpace($hash)) {
        $queries.Add([pscustomobject]@{
            Uri = "$baseQuery&moviehash=$hash&moviebytesize=$($file.Length)&query=$([Uri]::EscapeDataString($titleQuery))"
            Mode = "hash + title"
        })
    }
    $queries.Add([pscustomobject]@{
        Uri = "$baseQuery&query=$([Uri]::EscapeDataString($titleQuery))"
        Mode = "title"
    })

    $results = New-Object System.Collections.Generic.List[object]
    $seenFileIds = @{}
    $lastRequestError = $null
    $successfulRequests = 0
    foreach ($request in $queries) {
        try {
            $response = Invoke-RestMethod -Method Get -Uri $request.Uri -Headers (Get-OpenSubtitlesHeaders -ApiKey $ApiKey) -ErrorAction Stop
        }
        catch {
            $lastRequestError = $_
            continue
        }
        $successfulRequests++
        foreach ($entry in @(Get-PropertyValue -InputObject $response -Name "data" -Default @())) {
            $attributes = Get-PropertyValue -InputObject $entry -Name "attributes" -Default ([pscustomobject]@{})
            $files = @(Get-PropertyValue -InputObject $attributes -Name "files" -Default @())
            if ($files.Count -eq 0) { continue }
            $subtitleFile = $files[0]
            $fileId = Get-PropertyValue -InputObject $subtitleFile -Name "file_id"
            if ($null -eq $fileId -or $seenFileIds.ContainsKey($fileId)) { continue }
            $fileName = (Get-PropertyValue -InputObject $subtitleFile -Name "file_name" -Default "") -as [string]
            $format = [IO.Path]::GetExtension($fileName).TrimStart('.').ToUpperInvariant()
            if (-not [string]::IsNullOrWhiteSpace($format) -and $format -ne "SRT") { continue }
            $seenFileIds[$fileId] = $true

            $results.Add([pscustomobject]@{
                FileId       = $fileId
                Language     = (Get-PropertyValue -InputObject $attributes -Name "language" -Default "") -as [string]
                Release      = (Get-PropertyValue -InputObject $attributes -Name "release" -Default $fileName) -as [string]
                FileName     = $fileName
                HashMatch    = [bool](Get-PropertyValue -InputObject $attributes -Name "moviehash_match" -Default $false)
                Rating       = Get-PropertyValue -InputObject $attributes -Name "ratings" -Default 0
                Downloads    = Get-PropertyValue -InputObject $attributes -Name "download_count" -Default 0
                Forced       = [bool](Get-PropertyValue -InputObject $attributes -Name "foreign_parts_only" -Default $false)
                HearingImpaired = [bool](Get-PropertyValue -InputObject $attributes -Name "hearing_impaired" -Default $false)
                MatchMode    = $request.Mode
            })
        }
    }

    if ($results.Count -eq 0 -and $successfulRequests -eq 0 -and $null -ne $lastRequestError) {
        throw $lastRequestError
    }

    return @($results | Sort-Object @{ Expression = "HashMatch"; Descending = $true }, @{ Expression = "Rating"; Descending = $true }, @{ Expression = "Downloads"; Descending = $true })
}

function Get-OpenSubtitleDownloadLink {
    param(
        [Parameter(Mandatory = $true)][string]$ApiKey,
        [Parameter(Mandatory = $true)]$Result
    )

    $body = @{ file_id = [int]$Result.FileId } | ConvertTo-Json -Compress
    $response = Invoke-RestMethod -Method Post -Uri "https://api.opensubtitles.com/api/v1/download" -Headers (Get-OpenSubtitlesHeaders -ApiKey $ApiKey) -ContentType "application/json" -Body $body -ErrorAction Stop
    $link = (Get-PropertyValue -InputObject $response -Name "link" -Default "") -as [string]
    if ([string]::IsNullOrWhiteSpace($link)) { throw "OpenSubtitles did not return a download link." }
    return $link
}

function Save-OpenSubtitleAsSrt {
    param(
        [Parameter(Mandatory = $true)][string]$ApiKey,
        [Parameter(Mandatory = $true)]$Result,
        [Parameter(Mandatory = $true)][string]$VideoPath,
        [Parameter(Mandatory = $true)][string]$Language
    )

    $downloadPath = Join-Path -Path ([IO.Path]::GetTempPath()) -ChildPath ("CompatibilityFixer_{0}.srt" -f [Guid]::NewGuid().ToString("N"))
    try {
        Invoke-WebRequest -Uri (Get-OpenSubtitleDownloadLink -ApiKey $ApiKey -Result $Result) -OutFile $downloadPath -UseBasicParsing -ErrorAction Stop
        $firstBytes = [IO.File]::ReadAllBytes($downloadPath)
        if ($firstBytes.Length -lt 4 -or ($firstBytes[0] -eq 0x50 -and $firstBytes[1] -eq 0x4B)) {
            throw "The downloaded subtitle is not a usable SRT file."
        }

        $baseName = [IO.Path]::GetFileNameWithoutExtension($VideoPath)
        $suffix = ".$Language"
        if ($Result.Forced) { $suffix += ".forced" }
        if ($Result.HearingImpaired) { $suffix += ".sdh" }
        $targetDir = Split-Path -Path $VideoPath -Parent
        $target = Join-Path -Path $targetDir -ChildPath ($baseName + $suffix + ".srt")
        $counter = 1
        while (Test-Path -LiteralPath $target) {
            $target = Join-Path -Path $targetDir -ChildPath ("{0}{1}_{2}.srt" -f $baseName, $suffix, $counter)
            $counter++
        }
        Copy-Item -LiteralPath $downloadPath -Destination $target -ErrorAction Stop
        return $target
    }
    finally {
        Remove-Item -LiteralPath $downloadPath -Force -ErrorAction SilentlyContinue
    }
}

function New-SubtitleEmbedPlan {
    param(
        [Parameter(Mandatory = $true)]$Item,
        [Parameter(Mandatory = $true)][string]$SrtPath,
        [Parameter(Mandatory = $true)][string]$Language,
        [bool]$RemoveBitmapSubtitles,
        [bool]$RemoveAllSubtitles,
        [string]$SubtitleTitle = "SRT subtitle",
        [Parameter(Mandatory = $true)][string]$FfmpegExe
    )

    $subtitleStreams = @((Get-PropertyValue -InputObject $Item.Probe -Name "streams" -Default @()) | Where-Object { (Get-PropertyValue -InputObject $_ -Name "codec_type" -Default "") -eq "subtitle" })
    $bitmapCodecs = @("hdmv_pgs_subtitle", "pgssub", "dvd_subtitle", "dvb_subtitle", "xsub", "vobsub")
    $keptSubtitles = @($subtitleStreams)
    if ($RemoveAllSubtitles) {
        $keptSubtitles = @()
    }
    elseif ($RemoveBitmapSubtitles) {
        $keptSubtitles = @($subtitleStreams | Where-Object { ((Get-PropertyValue -InputObject $_ -Name "codec_name" -Default "") -as [string]).ToLowerInvariant() -notin $bitmapCodecs })
    }

    $arguments = @("-i", $Item.FilePath, "-i", $SrtPath)
    if (-not $RemoveAllSubtitles -and -not $RemoveBitmapSubtitles) {
        $arguments += @("-map", "0", "-map", "1:0")
    }
    else {
        $arguments += @("-map", "0:v?", "-map", "0:a?", "-map", "0:d?", "-map", "0:t?")
        foreach ($sub in $keptSubtitles) {
            $arguments += @("-map", "0:$((Get-PropertyValue -InputObject $sub -Name 'index'))")
        }
        $arguments += @("-map", "1:0")
    }
    $newSubtitleIndex = $keptSubtitles.Count
    $arguments += @(
        "-map_metadata", "0",
        "-map_chapters", "0",
        "-c", "copy",
        "-metadata:s:s:$newSubtitleIndex", "language=$Language",
        "-metadata:s:s:$newSubtitleIndex", "title=$SubtitleTitle",
        "-n"
    )
    $outputPath = Get-SafeOutputPath -Item $Item -RootPath (Split-Path -Path $Item.FilePath -Parent) -OutputRoot "" -Extension ".mkv"
    $arguments += $outputPath
    return [pscustomobject]@{
        Label = "Embed SRT"
        OutputPath = $outputPath
        Arguments = $arguments
        Command = New-CommandLine -ExePath $FfmpegExe -Arguments $arguments
    }
}

function Get-SafeExternalSubtitlePath {
    param(
        [Parameter(Mandatory = $true)][string]$VideoPath,
        [Parameter(Mandatory = $true)][int]$Position,
        [Parameter(Mandatory = $true)][string]$Language,
        [Parameter(Mandatory = $true)][string]$Extension
    )

    $directory = Split-Path -Path $VideoPath -Parent
    $baseName = ConvertTo-SafeFileName ([IO.Path]::GetFileNameWithoutExtension($VideoPath))
    $safeLanguage = if ($Language -match '^[a-z]{2,3}$') { $Language } else { 'und' }
    $candidate = Join-Path -Path $directory -ChildPath ("{0}.sub{1:D2}.{2}{3}" -f $baseName, ($Position + 1), $safeLanguage, $Extension)
    $counter = 1
    while (Test-Path -LiteralPath $candidate) {
        $candidate = Join-Path -Path $directory -ChildPath ("{0}.sub{1:D2}.{2}_{3}{4}" -f $baseName, ($Position + 1), $safeLanguage, $counter, $Extension)
        $counter++
    }
    return $candidate
}

function New-SubtitleExtractPlan {
    param(
        [Parameter(Mandatory = $true)]$Item,
        [Parameter(Mandatory = $true)]$Stream,
        [Parameter(Mandatory = $true)][int]$Position,
        [bool]$ConvertToSrt,
        [Parameter(Mandatory = $true)][string]$FfmpegExe
    )

    $codec = ((Get-PropertyValue -InputObject $Stream -Name "codec_name" -Default "") -as [string]).ToLowerInvariant()
    $textCodecs = @("subrip", "srt", "ass", "ssa", "webvtt", "mov_text", "text")
    if ($ConvertToSrt -and $codec -notin $textCodecs) {
        throw "Subtitle track #$($Position + 1) in $($Item.FileName) uses $codec, which is image-based or unsupported for direct SRT conversion. OCR is required."
    }
    $tags = Get-PropertyValue -InputObject $Stream -Name "tags" -Default ([pscustomobject]@{})
    $language = ((Get-PropertyValue -InputObject $tags -Name "language" -Default "und") -as [string]).ToLowerInvariant()
    $extension = if ($ConvertToSrt -or $codec -in @("subrip", "srt")) { ".srt" } elseif ($codec -in @("ass", "ssa")) { ".ass" } elseif ($codec -eq "webvtt") { ".vtt" } else { ".mks" }
    $outputPath = Get-SafeExternalSubtitlePath -VideoPath $Item.FilePath -Position $Position -Language $language -Extension $extension
    $streamIndex = Get-PropertyValue -InputObject $Stream -Name "index"
    $arguments = @("-hide_banner", "-n", "-i", $Item.FilePath, "-map", "0:$streamIndex", "-c:s", $(if ($ConvertToSrt) { "srt" } else { "copy" }), $outputPath)
    return [pscustomobject]@{
        Label = if ($ConvertToSrt) { "Extract subtitle as SRT" } else { "Extract subtitle" }
        OutputPath = $outputPath
        Arguments = $arguments
        Command = New-CommandLine -ExePath $FfmpegExe -Arguments $arguments
    }
}

function ConvertTo-NormalizedMediaName {
    param([Parameter(Mandatory = $true)][string]$Path)

    $name = [IO.Path]::GetFileNameWithoutExtension($Path).ToLowerInvariant()
    return ($name -replace '[^a-z0-9]+', '')
}

function Get-EpisodeMatchKey {
    param([Parameter(Mandatory = $true)][string]$Path)

    $name = [IO.Path]::GetFileNameWithoutExtension($Path)
    $match = [regex]::Match($name, '(?i)(?:^|[^a-z0-9])s(?<season>\d{1,2})[ ._-]*e(?<episode>\d{1,3})(?:$|[^a-z0-9])')
    if (-not $match.Success) {
        $match = [regex]::Match($name, '(?i)(?:^|[^a-z0-9])(?<season>\d{1,2})x(?<episode>\d{1,3})(?:$|[^a-z0-9])')
    }
    if (-not $match.Success) { return $null }
    return ("S{0:D2}E{1:D3}" -f [int]$match.Groups['season'].Value, [int]$match.Groups['episode'].Value)
}

function Find-BatchSrtMatches {
    param(
        [Parameter(Mandatory = $true)][object[]]$Items,
        [Parameter(Mandatory = $true)][string]$SubtitleFolder
    )

    $srtFiles = @(Get-ChildItem -LiteralPath $SubtitleFolder -Filter '*.srt' -File -ErrorAction Stop)
    if ($srtFiles.Count -eq 0) { throw "No .srt files were found in $SubtitleFolder." }
    $results = New-Object System.Collections.Generic.List[object]
    foreach ($item in $Items) {
        $exactName = ConvertTo-NormalizedMediaName -Path $item.FilePath
        $exact = @($srtFiles | Where-Object { (ConvertTo-NormalizedMediaName -Path $_.FullName) -eq $exactName })
        $episodeKey = Get-EpisodeMatchKey -Path $item.FilePath
        $episodeMatches = @()
        if ($exact.Count -ne 1 -and -not [string]::IsNullOrWhiteSpace($episodeKey)) {
            $episodeMatches = @($srtFiles | Where-Object { (Get-EpisodeMatchKey -Path $_.FullName) -eq $episodeKey })
        }

        if ($exact.Count -eq 1) {
            $results.Add([pscustomobject]@{ Item = $item; SrtPath = $exact[0].FullName; Status = 'Matched by name'; EpisodeKey = $episodeKey })
        }
        elseif ($episodeMatches.Count -eq 1) {
            $results.Add([pscustomobject]@{ Item = $item; SrtPath = $episodeMatches[0].FullName; Status = "Matched by $episodeKey"; EpisodeKey = $episodeKey })
        }
        elseif ($exact.Count -gt 1 -or $episodeMatches.Count -gt 1) {
            $results.Add([pscustomobject]@{ Item = $item; SrtPath = ''; Status = 'Ambiguous - skipped'; EpisodeKey = $episodeKey })
        }
        else {
            $status = if ([string]::IsNullOrWhiteSpace($episodeKey)) { 'No match - skipped (no episode key)' } else { "No match - skipped ($episodeKey)" }
            $results.Add([pscustomobject]@{ Item = $item; SrtPath = ''; Status = $status; EpisodeKey = $episodeKey })
        }
    }
    return $results.ToArray()
}

function Get-SeriesNameHint {
    param([Parameter(Mandatory = $true)][string]$Path)

    $name = [IO.Path]::GetFileNameWithoutExtension($Path)
    $hint = $name -replace '(?i)[ ._-]*(s\d{1,2}[ ._-]*e\d{1,3}|\d{1,2}x\d{1,3}).*$', ''
    $hint = ($hint -replace '[._-]+', ' ').Trim()
    return $hint
}

function Invoke-TVmazeShowSearch {
    param([Parameter(Mandatory = $true)][string]$Query)

    # PS2EXE hosts Windows PowerShell on some systems where TLS 1.2 is not selected by default.
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $uri = 'https://api.tvmaze.com/search/shows?q=' + [Uri]::EscapeDataString($Query)
    $headers = @{ 'User-Agent' = "$script:AppName/$script:AppVersion" }
    $results = @(Invoke-RestMethod -Method Get -Uri $uri -Headers $headers -TimeoutSec 20 -ErrorAction Stop)
    if ($results.Count -gt 0) { $results | Write-Output; return }
    # The single-search endpoint is a useful fallback when broad search is empty.
    $fallbackUri = 'https://api.tvmaze.com/singlesearch/shows?q=' + [Uri]::EscapeDataString($Query)
    try {
        $show = Invoke-RestMethod -Method Get -Uri $fallbackUri -Headers $headers -TimeoutSec 20 -ErrorAction Stop
        if ($null -ne $show) { Write-Output ([pscustomobject]@{ score = 1; show = $show }); return }
    }
    catch { }
    return @()
}

function Get-TVmazeShowEpisodes {
    param([Parameter(Mandatory = $true)][int]$ShowId)

    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $uri = "https://api.tvmaze.com/shows/$ShowId/episodes"
    $headers = @{ 'User-Agent' = "$script:AppName/$script:AppVersion" }
    return (Invoke-RestMethod -Method Get -Uri $uri -Headers $headers -TimeoutSec 20 -ErrorAction Stop)
}

function Invoke-TmdbShowSearch {
    param(
        [Parameter(Mandatory = $true)][string]$Query,
        [Parameter(Mandatory = $true)][string]$ApiKey
    )

    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $uri = 'https://api.themoviedb.org/3/search/tv?api_key=' + [Uri]::EscapeDataString($ApiKey) + '&language=es-ES&query=' + [Uri]::EscapeDataString($Query)
    $response = Invoke-RestMethod -Method Get -Uri $uri -Headers @{ 'User-Agent' = "$script:AppName/$script:AppVersion" } -TimeoutSec 20 -ErrorAction Stop
    foreach ($result in @(Get-PropertyValue -InputObject $response -Name 'results' -Default @())) {
        $name = (Get-PropertyValue -InputObject $result -Name 'name' -Default '') -as [string]
        if ([string]::IsNullOrWhiteSpace($name)) { $name = (Get-PropertyValue -InputObject $result -Name 'original_name' -Default '') -as [string] }
        $date = (Get-PropertyValue -InputObject $result -Name 'first_air_date' -Default '') -as [string]
        $year = if ($date -match '^\d{4}') { $date.Substring(0, 4) } else { '' }
        Write-Output ([pscustomobject]@{ id = (Get-PropertyValue -InputObject $result -Name 'id'); name = $name; year = $year; country = ''; provider = 'TMDb' })
    }
}

function Get-TmdbShowEpisodes {
    param(
        [Parameter(Mandatory = $true)][int]$ShowId,
        [Parameter(Mandatory = $true)][object[]]$Items,
        [Parameter(Mandatory = $true)][string]$ApiKey
    )

    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $seasons = New-Object System.Collections.Generic.HashSet[int]
    foreach ($item in $Items) {
        $key = Get-EpisodeMatchKey -Path $item.FilePath
        if ($key -match '^S(?<season>\d{2})E\d{3}$') { [void]$seasons.Add([int]$Matches['season']) }
    }
    foreach ($season in $seasons) {
        $uri = "https://api.themoviedb.org/3/tv/$ShowId/season/$season?api_key=$([Uri]::EscapeDataString($ApiKey))&language=es-ES"
        $response = Invoke-RestMethod -Method Get -Uri $uri -Headers @{ 'User-Agent' = "$script:AppName/$script:AppVersion" } -TimeoutSec 20 -ErrorAction Stop
        foreach ($episode in @(Get-PropertyValue -InputObject $response -Name 'episodes' -Default @())) {
            Write-Output ([pscustomobject]@{
                season = Get-PropertyValue -InputObject $episode -Name 'season_number'
                number = Get-PropertyValue -InputObject $episode -Name 'episode_number'
                name = Get-PropertyValue -InputObject $episode -Name 'name' -Default ''
            })
        }
    }
}

function Get-TheTvdbAccessToken {
    param(
        [Parameter(Mandatory = $true)][string]$ApiKey,
        [AllowEmptyString()][string]$SubscriberPin = ''
    )

    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $login = @{ apikey = $ApiKey }
    if (-not [string]::IsNullOrWhiteSpace($SubscriberPin)) { $login.pin = $SubscriberPin }
    $body = $login | ConvertTo-Json -Compress
    $response = Invoke-RestMethod -Method Post -Uri 'https://api4.thetvdb.com/v4/login' -ContentType 'application/json' -Body $body -Headers @{ 'User-Agent' = "$script:AppName/$script:AppVersion" } -TimeoutSec 20 -ErrorAction Stop
    $token = (Get-PropertyValue -InputObject (Get-PropertyValue -InputObject $response -Name 'data') -Name 'token' -Default '') -as [string]
    if ([string]::IsNullOrWhiteSpace($token)) { throw 'TheTVDB did not return an access token. Check the API key.' }
    return $token
}

function Invoke-TheTvdbShowSearch {
    param(
        [Parameter(Mandatory = $true)][string]$Query,
        [Parameter(Mandatory = $true)][string]$ApiKey,
        [AllowEmptyString()][string]$SubscriberPin = ''
    )

    $token = Get-TheTvdbAccessToken -ApiKey $ApiKey -SubscriberPin $SubscriberPin
    $headers = @{ 'User-Agent' = "$script:AppName/$script:AppVersion"; 'Authorization' = "Bearer $token" }
    $uri = 'https://api4.thetvdb.com/v4/search?type=series&query=' + [Uri]::EscapeDataString($Query)
    $response = Invoke-RestMethod -Method Get -Uri $uri -Headers $headers -TimeoutSec 20 -ErrorAction Stop
    foreach ($result in @(Get-PropertyValue -InputObject $response -Name 'data' -Default @())) {
        $id = Get-PropertyValue -InputObject $result -Name 'tvdb_id' -Default (Get-PropertyValue -InputObject $result -Name 'id')
        if ($null -eq $id -or "$id" -notmatch '^\d+$') { continue }
        $name = (Get-PropertyValue -InputObject $result -Name 'name' -Default '') -as [string]
        if ([string]::IsNullOrWhiteSpace($name)) { $name = (Get-PropertyValue -InputObject $result -Name 'series' -Default '') -as [string] }
        $yearSource = (Get-PropertyValue -InputObject $result -Name 'year' -Default (Get-PropertyValue -InputObject $result -Name 'firstAired' -Default '')) -as [string]
        $year = if ($yearSource -match '^\d{4}') { $yearSource.Substring(0, 4) } else { '' }
        Write-Output ([pscustomobject]@{ id = $id; name = $name; year = $year; country = ''; provider = 'TheTVDB' })
    }
}

function Get-TheTvdbShowEpisodes {
    param(
        [Parameter(Mandatory = $true)][int]$ShowId,
        [Parameter(Mandatory = $true)][object[]]$Items,
        [Parameter(Mandatory = $true)][string]$ApiKey,
        [AllowEmptyString()][string]$SubscriberPin = ''
    )

    $token = Get-TheTvdbAccessToken -ApiKey $ApiKey -SubscriberPin $SubscriberPin
    $headers = @{ 'User-Agent' = "$script:AppName/$script:AppVersion"; 'Authorization' = "Bearer $token" }
    $seasons = New-Object System.Collections.Generic.HashSet[int]
    foreach ($item in $Items) {
        $key = Get-EpisodeMatchKey -Path $item.FilePath
        if ($key -match '^S(?<season>\d{2})E\d{3}$') { [void]$seasons.Add([int]$Matches['season']) }
    }
    foreach ($season in $seasons) {
        $page = 0
        do {
            $uri = "https://api4.thetvdb.com/v4/series/$ShowId/episodes/default?season=$season&page=$page"
            $response = Invoke-RestMethod -Method Get -Uri $uri -Headers $headers -TimeoutSec 20 -ErrorAction Stop
            $data = Get-PropertyValue -InputObject $response -Name 'data' -Default @()
            $episodes = @(Get-PropertyValue -InputObject $data -Name 'episodes' -Default $data)
            foreach ($episode in $episodes) {
                $episodeSeason = Get-PropertyValue -InputObject $episode -Name 'seasonNumber' -Default (Get-PropertyValue -InputObject $episode -Name 'season_number')
                $number = Get-PropertyValue -InputObject $episode -Name 'number' -Default (Get-PropertyValue -InputObject $episode -Name 'episodeNumber')
                if ($null -eq $episodeSeason -or $null -eq $number) { continue }
                Write-Output ([pscustomobject]@{
                    season = $episodeSeason
                    number = $number
                    name = Get-PropertyValue -InputObject $episode -Name 'name' -Default ''
                })
            }
            $links = Get-PropertyValue -InputObject $response -Name 'links'
            $next = Get-PropertyValue -InputObject $links -Name 'next'
            $page++
        } while ($null -ne $next -and $page -lt 20)
    }
}

function Invoke-OmdbShowSearch {
    param(
        [Parameter(Mandatory = $true)][string]$Query,
        [Parameter(Mandatory = $true)][string]$ApiKey
    )

    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $uri = 'https://www.omdbapi.com/?apikey=' + [Uri]::EscapeDataString($ApiKey) + '&type=series&s=' + [Uri]::EscapeDataString($Query)
    $response = Invoke-RestMethod -Method Get -Uri $uri -Headers @{ 'User-Agent' = "$script:AppName/$script:AppVersion" } -TimeoutSec 20 -ErrorAction Stop
    foreach ($result in @(Get-PropertyValue -InputObject $response -Name 'Search' -Default @())) {
        $id = (Get-PropertyValue -InputObject $result -Name 'imdbID' -Default '') -as [string]
        if ([string]::IsNullOrWhiteSpace($id)) { continue }
        $yearSource = (Get-PropertyValue -InputObject $result -Name 'Year' -Default '') -as [string]
        $year = if ($yearSource -match '^\d{4}') { $yearSource.Substring(0, 4) } else { '' }
        Write-Output ([pscustomobject]@{ id = $id; name = (Get-PropertyValue -InputObject $result -Name 'Title' -Default '') -as [string]; year = $year; country = ''; provider = 'OMDb' })
    }
}

function Get-OmdbShowEpisodes {
    param(
        [Parameter(Mandatory = $true)][string]$ShowId,
        [Parameter(Mandatory = $true)][object[]]$Items,
        [Parameter(Mandatory = $true)][string]$ApiKey
    )

    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $seasons = New-Object System.Collections.Generic.HashSet[int]
    foreach ($item in $Items) {
        $key = Get-EpisodeMatchKey -Path $item.FilePath
        if ($key -match '^S(?<season>\d{2})E\d{3}$') { [void]$seasons.Add([int]$Matches['season']) }
    }
    foreach ($season in $seasons) {
        $uri = 'https://www.omdbapi.com/?apikey=' + [Uri]::EscapeDataString($ApiKey) + '&i=' + [Uri]::EscapeDataString($ShowId) + "&Season=$season"
        $response = Invoke-RestMethod -Method Get -Uri $uri -Headers @{ 'User-Agent' = "$script:AppName/$script:AppVersion" } -TimeoutSec 20 -ErrorAction Stop
        foreach ($episode in @(Get-PropertyValue -InputObject $response -Name 'Episodes' -Default @())) {
            Write-Output ([pscustomobject]@{
                season = $season
                number = Get-PropertyValue -InputObject $episode -Name 'Episode'
                name = Get-PropertyValue -InputObject $episode -Name 'Title' -Default ''
            })
        }
    }
}

function New-TVmazeRenamePreview {
    param(
        [Parameter(Mandatory = $true)][object[]]$Items,
        [Parameter(Mandatory = $true)]$Show,
        [Parameter(Mandatory = $true)][object[]]$Episodes
    )

    $results = New-Object System.Collections.Generic.List[object]
    foreach ($item in $Items) {
        $episodeKey = Get-EpisodeMatchKey -Path $item.FilePath
        if ([string]::IsNullOrWhiteSpace($episodeKey)) {
            $results.Add([pscustomobject]@{ Item = $item; TargetPath = ''; Status = 'Skipped: no SxxEyy or x episode code' })
            continue
        }
        $match = [regex]::Match($episodeKey, '^S(?<season>\d{2})E(?<episode>\d{3})$')
        $season = [int]$match.Groups['season'].Value
        $episodeNumber = [int]$match.Groups['episode'].Value
        $episodesForNumber = @($Episodes | Where-Object { $_.season -eq $season -and $_.number -eq $episodeNumber })
        if ($episodesForNumber.Count -ne 1 -or [string]::IsNullOrWhiteSpace(($episodesForNumber[0].name -as [string]))) {
            $results.Add([pscustomobject]@{ Item = $item; TargetPath = ''; Status = "Skipped: no unique TVmaze episode for $episodeKey" })
            continue
        }
        $episode = $episodesForNumber[0]
        $baseName = ConvertTo-SafeFileName ("{0} - S{1:D2}E{2:D2} - {3}" -f $Show.name, $season, $episodeNumber, $episode.name)
        $targetPath = Join-Path -Path (Split-Path -Path $item.FilePath -Parent) -ChildPath ($baseName + [IO.Path]::GetExtension($item.FilePath))
        $status = 'Ready'
        if ([string]::Equals($item.FilePath, $targetPath, [StringComparison]::OrdinalIgnoreCase)) { $status = 'Skipped: already named' }
        elseif (Test-Path -LiteralPath $targetPath) { $status = 'Skipped: destination already exists' }
        $results.Add([pscustomobject]@{ Item = $item; TargetPath = $targetPath; Status = $status })
    }
    foreach ($group in @($results | Where-Object { $_.Status -eq 'Ready' } | Group-Object TargetPath | Where-Object { $_.Count -gt 1 })) {
        foreach ($entry in $group.Group) { $entry.Status = 'Skipped: duplicate destination' }
    }
    return $results.ToArray()
}

function Get-EpisodeTitleFromFileName {
    param([Parameter(Mandatory = $true)][string]$Path)

    $name = [IO.Path]::GetFileNameWithoutExtension($Path)
    $episodeMatch = [regex]::Match($name, '(?i)(?:s\d{1,2}[ ._-]*e\d{1,3}|\d{1,2}x\d{1,3})(?<title>.*)$')
    if (-not $episodeMatch.Success) { return '' }
    $title = $episodeMatch.Groups['title'].Value
    # Release information is normally appended after the human-readable episode title.
    $title = $title -replace '[\[\(\{][^\]\)\}]*[\]\)\}]', ' '
    $technicalMarker = '(?i)(?:^|[ ._\-])(?:2160p|1080p|720p|480p|4k|uhd|web[ ._-]?dl|web[ ._-]?rip|webrip|bluray|bdrip|bdremux|remux|dvdrip|hdtv|x264|x265|h[ ._-]?264|h[ ._-]?265|hevc|av1|10bit|8bit|hdr10\+?|hdr|dolby[ ._-]?vision|dv|atmos|truehd|e[ ._-]?ac3|ddp?(?:[ ._-]?5[ ._-]?1)?|ac3|aac|dts(?:[ ._-]?hd)?|flac|mp3|esp(?:a[nol])?|spanish|castellano|latino|eng(?:lish)?|dual|multi|proper|repack|internal|extended|unrated|complete|amzn|nf|dsnp|hmax)(?:$|[ ._\-])'
    $markerMatch = [regex]::Match($title, $technicalMarker)
    if ($markerMatch.Success) { $title = $title.Substring(0, $markerMatch.Index) }
    $title = ($title -replace '[._]+', ' ' -replace '\s+', ' ').Trim(' ', '-', '_', '.')
    return $title
}

function New-ManualRenamePreview {
    param(
        [Parameter(Mandatory = $true)][object[]]$Items,
        [Parameter(Mandatory = $true)][string]$SeriesName,
        [Parameter(Mandatory = $true)][string]$Format
    )

    $results = New-Object System.Collections.Generic.List[object]
    foreach ($item in $Items) {
        $episodeKey = Get-EpisodeMatchKey -Path $item.FilePath
        if ([string]::IsNullOrWhiteSpace($episodeKey)) {
            $results.Add([pscustomobject]@{ Item = $item; TargetPath = ''; Status = 'Skipped: no SxxEyy or x episode code' })
            continue
        }
        $match = [regex]::Match($episodeKey, '^S(?<season>\d{2})E(?<episode>\d{3})$')
        $season = [int]$match.Groups['season'].Value
        $episodeNumber = [int]$match.Groups['episode'].Value
        $episodeCode = "S{0:D2}E{1:D2}" -f $season, $episodeNumber
        $fileTitle = Get-EpisodeTitleFromFileName -Path $item.FilePath
        $baseName = if ($Format -eq 'NumberAndFileTitle' -and -not [string]::IsNullOrWhiteSpace($fileTitle)) {
            "$SeriesName - $episodeCode - $fileTitle"
        }
        elseif ($Format -eq 'NumberAndGenericTitle') {
            "$SeriesName - $episodeCode - Episode $episodeNumber"
        }
        else {
            "$SeriesName - $episodeCode"
        }
        $safeBaseName = ConvertTo-SafeFileName $baseName
        $targetPath = Join-Path -Path (Split-Path -Path $item.FilePath -Parent) -ChildPath ($safeBaseName + [IO.Path]::GetExtension($item.FilePath))
        $status = 'Ready'
        if ([string]::Equals($item.FilePath, $targetPath, [StringComparison]::OrdinalIgnoreCase)) { $status = 'Skipped: already named' }
        elseif (Test-Path -LiteralPath $targetPath) { $status = 'Skipped: destination already exists' }
        $results.Add([pscustomobject]@{ Item = $item; TargetPath = $targetPath; Status = $status })
    }
    foreach ($group in @($results | Where-Object { $_.Status -eq 'Ready' } | Group-Object TargetPath | Where-Object { $_.Count -gt 1 })) {
        foreach ($entry in $group.Group) { $entry.Status = 'Skipped: duplicate destination' }
    }
    return $results.ToArray()
}

function Get-RenameSidecarOperations {
    param([Parameter(Mandatory = $true)][object[]]$Entries)

    # Sidecars share the media basename and can include a language suffix (for example, Episode 01.es.srt).
    # Restricting the list to known auxiliary formats keeps unrelated files untouched.
    $sidecarExtensions = @('.srt', '.ass', '.ssa', '.vtt', '.sub', '.idx', '.sup', '.nfo', '.jpg', '.jpeg', '.png', '.webp', '.txt', '.xml')
    $operations = New-Object System.Collections.Generic.List[object]
    foreach ($entry in $Entries) {
        $sourcePath = $entry.Item.FilePath
        $sourceDirectory = Split-Path -Path $sourcePath -Parent
        $sourceBase = [IO.Path]::GetFileNameWithoutExtension($sourcePath)
        $targetBase = [IO.Path]::GetFileNameWithoutExtension($entry.TargetPath)
        foreach ($candidate in @(Get-ChildItem -LiteralPath $sourceDirectory -File -ErrorAction Stop)) {
            if ($candidate.FullName -eq $sourcePath) { continue }
            if (-not $candidate.Name.StartsWith($sourceBase + '.', [StringComparison]::OrdinalIgnoreCase)) { continue }
            if ($candidate.Extension.ToLowerInvariant() -notin $sidecarExtensions) { continue }
            $suffix = $candidate.Name.Substring($sourceBase.Length)
            $operations.Add([pscustomobject]@{ SourcePath = $candidate.FullName; TargetPath = (Join-Path -Path $sourceDirectory -ChildPath ($targetBase + $suffix)) })
        }
    }
    return $operations.ToArray()
}

function Invoke-RenameEntries {
    param([Parameter(Mandatory = $true)][object[]]$Entries)

    $sidecars = @(Get-RenameSidecarOperations -Entries $Entries)
    $allOperations = New-Object System.Collections.Generic.List[object]
    foreach ($entry in $Entries) { $allOperations.Add([pscustomobject]@{ SourcePath = $entry.Item.FilePath; TargetPath = $entry.TargetPath }) }
    foreach ($sidecar in $sidecars) { $allOperations.Add($sidecar) }
    $destinations = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
    foreach ($operation in $allOperations) {
        if (-not $destinations.Add($operation.TargetPath)) { throw "Two selected files would create the same destination: $($operation.TargetPath). No files were renamed." }
        if (Test-Path -LiteralPath $operation.TargetPath) { throw "Destination already exists: $($operation.TargetPath). No files were renamed." }
    }
    foreach ($entry in $Entries) { Move-Item -LiteralPath $entry.Item.FilePath -Destination $entry.TargetPath -ErrorAction Stop }
    foreach ($sidecar in $sidecars) { Move-Item -LiteralPath $sidecar.SourcePath -Destination $sidecar.TargetPath -ErrorAction Stop }
    return $sidecars.Count
}

function Get-AutomaticConversionType {
    param([Parameter(Mandatory = $true)]$Item)

    switch ($Item.Status) {
        "REMUX" {
            if ($Item.Flags.HevcMp4Hev1) { return "REMUX_HEVC_TAG" }
            return "REMUX_CONTAINER"
        }
        "AUDIO" { return "AUDIO" }
        "SUBS" { return "SUBS" }
        "AUDIO_SUBS" { return "AUDIO_SUBS" }
        "VIDEO" {
            if ($Item.Flags.SubtitleIssue) { return "VIDEO_NO_SUBS" }
            return "VIDEO"
        }
        default { return $null }
    }
}

function New-ConversionChoice {
    param(
        [Parameter(Mandatory = $true)][string]$Type,
        [Parameter(Mandatory = $true)][string]$Label
    )

    [pscustomobject]@{
        Type  = $Type
        Label = $Label
    }
}

function Get-DefaultConversionType {
    param([Parameter(Mandatory = $true)]$Item)

    $automatic = Get-AutomaticConversionType -Item $Item
    if ([string]::IsNullOrWhiteSpace($automatic)) { return "NONE" }
    return $automatic
}

function Get-ConversionChoiceLabel {
    param(
        [Parameter(Mandatory = $true)]$Item,
        [Parameter(Mandatory = $true)][string]$Type
    )

    if ($Type -eq "STREAMS") { return "Custom streams (batch)" }
    if ($Type -eq 'DOVI_SDR') { return 'Dolby Vision to SDR BT.709 / HEVC Main10: original resolution, audio and subtitles copied. Full NVIDIA video re-encode.' }
    if ($Type -eq 'DOVI_HDR10') { return 'Dolby Vision to HDR10 / HEVC Main10: original resolution, audio and subtitles copied.' }
    if ($Type -eq 'HDR10_SDR') { return 'HDR10 to SDR BT.709 / H.264: original resolution (4K stays 4K), audio to AC3, subtitles copied. Full CPU re-encode.' }
    if ($Type -eq 'HDR10_SDR_1080') { return 'HDR10 to SDR BT.709 / H.264: fit within 1920x1080, audio to AC3, subtitles copied. Full CPU re-encode.' }
    if ($Type -eq 'HDR10_SDR_HEVC') { return 'HDR10 to SDR BT.709 / HEVC Main10: original resolution and frame rate, 10-bit, CRF 18, audio to AC3, subtitles copied. Full CPU re-encode; HDR brightness range is reduced.' }

    foreach ($choice in @(Get-AvailableConversionChoices -Item $Item)) {
        if ($choice.Type -eq $Type) { return $choice.Label }
    }

    return "Do not convert"
}

function Get-AvailableConversionChoices {
    param([Parameter(Mandatory = $true)]$Item)

    $choices = New-Object System.Collections.Generic.List[object]
    $choices.Add((New-ConversionChoice -Type "NONE" -Label "Do not convert"))

    if ($Item.Status -eq "ERROR" -or $Item.Status -eq "OK") {
        return $choices.ToArray()
    }

    if ($Item.Flags.RemuxIssue) {
        if ($Item.Flags.HevcMp4Hev1) {
            $choices.Add((New-ConversionChoice -Type "REMUX_HEVC_TAG" -Label "Remux hvc1 (fast)"))
        }
        else {
            $choices.Add((New-ConversionChoice -Type "REMUX_CONTAINER" -Label "Remux container (fast)"))
        }
    }

    if ($Item.Flags.AudioIssue) {
        $choices.Add((New-ConversionChoice -Type "AUDIO" -Label "Audio to AC3 only"))
    }

    if ($Item.Flags.SubtitleIssue) {
        $choices.Add((New-ConversionChoice -Type "SUBS" -Label "Remove subs only"))
    }

    if ($Item.Flags.AudioIssue -and $Item.Flags.SubtitleIssue) {
        $choices.Add((New-ConversionChoice -Type "AUDIO_SUBS" -Label "Audio AC3 + remove subs"))
    }

    if ($Item.Flags.VideoIssue) {
        $choices.Add((New-ConversionChoice -Type "VIDEO" -Label "Re-encode video"))
        if ($Item.Flags.SubtitleIssue) {
            $choices.Add((New-ConversionChoice -Type "VIDEO_NO_SUBS" -Label "Re-encode video + remove subs"))
        }
    }

    if ($Item.Status -eq "REVISAR") {
        if ($Item.Flags.HevcMp4Hev1) {
            $choices.Add((New-ConversionChoice -Type "REMUX_HEVC_TAG" -Label "Force remux hvc1"))
        }
        elseif ($Item.Flags.ContainerIssue) {
            $choices.Add((New-ConversionChoice -Type "REMUX_CONTAINER" -Label "Force remux container"))
        }

        if (-not [string]::IsNullOrWhiteSpace($Item.AudioCodecs)) {
            $choices.Add((New-ConversionChoice -Type "AUDIO" -Label "Force audio to AC3"))
        }

        if (-not [string]::IsNullOrWhiteSpace($Item.SubtitleCodecs)) {
            $choices.Add((New-ConversionChoice -Type "SUBS" -Label "Force remove subs"))
        }

        if (-not [string]::IsNullOrWhiteSpace($Item.VideoCodec)) {
            $choices.Add((New-ConversionChoice -Type "VIDEO" -Label "Force re-encode video"))
            if (-not [string]::IsNullOrWhiteSpace($Item.SubtitleCodecs)) {
                $choices.Add((New-ConversionChoice -Type "VIDEO_NO_SUBS" -Label "Force re-encode video + remove subs"))
            }
        }
    }

    return $choices.ToArray()
}

function Format-TimeSpanShort {
    param([Parameter(Mandatory = $true)][TimeSpan]$TimeSpan)

    if ($TimeSpan.TotalHours -ge 1) {
        return "{0}h {1}m" -f [int]$TimeSpan.TotalHours, $TimeSpan.Minutes
    }
    if ($TimeSpan.TotalMinutes -ge 1) {
        return "{0}m {1}s" -f [int]$TimeSpan.TotalMinutes, $TimeSpan.Seconds
    }
    return "{0}s" -f [Math]::Max(0, [int]$TimeSpan.TotalSeconds)
}

function Get-ConversionEffort {
    param(
        [Parameter(Mandatory = $true)]$Item,
        [string]$ConversionType
    )

    $conversionType = if ([string]::IsNullOrWhiteSpace($ConversionType)) { Get-DefaultConversionType -Item $Item } else { $ConversionType }
    switch ($conversionType) {
        "REMUX_HEVC_TAG" { return "Instant: remux/tag hvc1, no re-encode." }
        "REMUX_CONTAINER" { return "Fast: container remux, no re-encode." }
        "SUBS" { return "Fast: copy streams and remove subtitles." }
        "AUDIO" { return "Medium: copy video and re-encode audio." }
        "AUDIO_SUBS" { return "Medium: copy video, re-encode audio and remove subtitles." }
        "VIDEO" { return "Slow: full video re-encode, can take a long time." }
        "VIDEO_NO_SUBS" { return "Slow: full video re-encode and remove subtitles." }
        "STREAMS" {
            $videoText = if ($Item.CustomConvertVideo) { "re-encode selected video" } else { "copy selected video" }
            $audioText = if ($Item.CustomConvertAudio) { "convert selected audio to AC3" } else { "copy selected audio" }
            return "Custom: $videoText; $audioText; keep only selected tracks."
        }
        "NONE" {
            switch ($Item.Status) {
                "OK" { return "No conversion." }
                "REVISAR" { return "Choose action: it will not convert until you select an option." }
                "ERROR" { return "Error: not automatically convertible." }
                default { return "Choose action: it will not convert until you select an option." }
            }
        }
        default {
            switch ($Item.Status) {
                "OK" { return "No conversion." }
                "REVISAR" { return "Choose action: it will not convert until you select an option." }
                "ERROR" { return "Error: not automatically convertible." }
                default { return "Manual." }
            }
        }
    }
}

function Get-TVProfileSummary {
    param([Parameter(Mandatory = $true)]$Profile)

    $video = (@($Profile.preferredVideo) -join "/").ToUpperInvariant()
    $audio = (@($Profile.preferredAudio) -join "/").ToUpperInvariant()
    $hdr = (Get-PropertyValue -InputObject $Profile -Name "hdr10" -Default "review") -as [string]
    $dolbyVision = (Get-PropertyValue -InputObject $Profile -Name "dolbyVision" -Default "review") -as [string]
    return "$($Profile.name): $video video, $audio audio, HDR10 $hdr, Dolby Vision $dolbyVision, SRT safest."
}

function Get-TVProfileBrand {
    param([Parameter(Mandatory = $true)]$Profile)

    $brand = (Get-PropertyValue -InputObject $Profile -Name "brand" -Default "") -as [string]
    if (-not [string]::IsNullOrWhiteSpace($brand)) { return $brand }
    $name = (Get-PropertyValue -InputObject $Profile -Name "name" -Default "") -as [string]
    if ($name -match "^Samsung") { return "Samsung" }
    if ($name -match "^LG") { return "LG" }
    if ($name -match "^Sony") { return "Sony" }
    if ($name -match "^Android") { return "Android TV" }
    return "Plex"
}

function Get-TVProfileFamily {
    param([Parameter(Mandatory = $true)]$Profile)

    $family = (Get-PropertyValue -InputObject $Profile -Name "family" -Default "") -as [string]
    if (-not [string]::IsNullOrWhiteSpace($family)) { return $family }
    return ((Get-PropertyValue -InputObject $Profile -Name "name" -Default "Generic") -as [string])
}

function Get-StreamsOfType {
    param(
        [Parameter(Mandatory = $true)]$Item,
        [Parameter(Mandatory = $true)][string]$Type
    )

    return @((Get-PropertyValue -InputObject $Item.Probe -Name "streams" -Default @()) | Where-Object {
        ((Get-PropertyValue -InputObject $_ -Name "codec_type" -Default "") -as [string]) -eq $Type
    })
}

function Get-StreamDisplayLabel {
    param(
        [Parameter(Mandatory = $true)]$Stream,
        [Parameter(Mandatory = $true)][int]$Position
    )

    $codec = (Get-PropertyValue -InputObject $Stream -Name "codec_name" -Default "unknown") -as [string]
    $tags = Get-PropertyValue -InputObject $Stream -Name "tags" -Default ([pscustomobject]@{})
    $language = (Get-PropertyValue -InputObject $tags -Name "language" -Default "und") -as [string]
    $title = (Get-PropertyValue -InputObject $tags -Name "title" -Default "") -as [string]
    $details = @("#$($Position + 1)", $codec.ToUpperInvariant(), $language.ToUpperInvariant())
    $channels = Get-PropertyValue -InputObject $Stream -Name "channels"
    if ($null -ne $channels) { $details += "$channels ch" }
    $bitRate = Get-PropertyValue -InputObject $Stream -Name "bit_rate"
    if ($null -ne $bitRate -and "$bitRate" -match '^\d+$') { $details += ("{0} kb/s" -f [math]::Round(([double]$bitRate / 1000))) }
    if (-not [string]::IsNullOrWhiteSpace($title)) { $details += $title }
    return ($details -join " | ")
}

function Get-NormalizedStreamLanguage {
    param([Parameter(Mandatory = $true)]$Stream)
    $tags = Get-PropertyValue -InputObject $Stream -Name 'tags' -Default ([pscustomobject]@{})
    $value = ((Get-PropertyValue -InputObject $tags -Name 'language' -Default 'und') -as [string]).Trim().ToLowerInvariant()
    switch ($value) {
        { $_ -in @('spa', 'es', 'esl') } { return 'spa' }
        { $_ -in @('eng', 'en') } { return 'eng' }
        default { return $value }
    }
}

function Get-PreferredAudioStreams {
    param([Parameter(Mandatory = $true)][object[]]$Streams, [string[]]$Languages, [bool]$KeepOtherAudio = $false, [bool]$KeepBestOnly = $true)
    $eligible = @($Streams | Where-Object { $KeepOtherAudio -or (Get-NormalizedStreamLanguage -Stream $_) -in $Languages })
    if ($eligible.Count -eq 0) { return @() }
    if (-not $KeepBestOnly) { return $eligible }
    return @($eligible | Group-Object { Get-NormalizedStreamLanguage -Stream $_ } | ForEach-Object {
        @($_.Group | Sort-Object @{ Expression = { [double](Get-PropertyValue -InputObject $_ -Name 'bit_rate' -Default 0) }; Descending = $true }, @{ Expression = { [int](Get-PropertyValue -InputObject $_ -Name 'channels' -Default 0) }; Descending = $true }, @{ Expression = { [int](Get-PropertyValue -InputObject $_ -Name 'index' -Default 0) }; Descending = $false } | Select-Object -First 1)
    })
}

function Show-StreamBatchDialog {
    param(
        [Parameter(Mandatory = $true)][System.Windows.Forms.IWin32Window]$Owner,
        [Parameter(Mandatory = $true)][object[]]$Items
    )

    $reference = $Items[0]
    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = "Tracks and batch action"
    $dialog.StartPosition = "CenterParent"
    $dialog.Size = New-Object System.Drawing.Size(720, 625)
    $dialog.MinimumSize = New-Object System.Drawing.Size(720, 625)
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(17, 24, 39)
    $dialog.ForeColor = [System.Drawing.Color]::White

    $intro = New-Object System.Windows.Forms.Label
    $intro.Left = 14; $intro.Top = 12; $intro.Width = 675; $intro.Height = 42
    $intro.Text = "Choose the tracks to KEEP. The same track positions will be applied to $($Items.Count) selected file(s). A file missing a selected position will not be changed."
    $intro.ForeColor = [System.Drawing.Color]::Gainsboro

    $newTrackList = {
        param([string]$Type, [int]$Top, [string]$Caption)
        $box = New-Object System.Windows.Forms.GroupBox
        $box.Text = $Caption; $box.Left = 14; $box.Top = $Top; $box.Width = 675; $box.Height = 125
        $box.ForeColor = [System.Drawing.Color]::White
        $list = New-Object System.Windows.Forms.CheckedListBox
        $list.Left = 10; $list.Top = 20; $list.Width = 650; $list.Height = 94
        $list.CheckOnClick = $true
        $list.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55)
        $list.ForeColor = [System.Drawing.Color]::White
        $streams = @(Get-StreamsOfType -Item $reference -Type $Type)
        for ($i = 0; $i -lt $streams.Count; $i++) {
            [void]$list.Items.Add((Get-StreamDisplayLabel -Stream $streams[$i] -Position $i), $true)
        }
        $box.Controls.Add($list)
        $dialog.Controls.Add($box)
        return $list
    }

    $videoList = & $newTrackList "video" 60 "Video tracks"
    $audioList = & $newTrackList "audio" 190 "Audio tracks"
    $subtitleList = & $newTrackList "subtitle" 320 "Subtitle tracks (uncheck all to remove subtitles)"

    $chkConvertAudio = New-Object System.Windows.Forms.CheckBox
    $chkConvertAudio.Left = 18; $chkConvertAudio.Top = 455; $chkConvertAudio.Width = 325
    $chkConvertAudio.Text = "Convert kept audio to AC3 640k 5.1"
    $chkConvertAudio.ForeColor = [System.Drawing.Color]::White

    $chkConvertVideo = New-Object System.Windows.Forms.CheckBox
    $chkConvertVideo.Left = 360; $chkConvertVideo.Top = 455; $chkConvertVideo.Width = 325
    $chkConvertVideo.Text = "Convert kept video to H.264"
    $chkConvertVideo.ForeColor = [System.Drawing.Color]::White

    $btnApply = New-Object System.Windows.Forms.Button
    $btnApply.Text = "Apply to selected files"; $btnApply.Left = 404; $btnApply.Top = 510; $btnApply.Width = 180
    $btnApply.DialogResult = [System.Windows.Forms.DialogResult]::OK
    $btnCancel = New-Object System.Windows.Forms.Button
    $btnCancel.Text = "Cancel"; $btnCancel.Left = 594; $btnCancel.Top = 510; $btnCancel.Width = 95
    $btnCancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($button in @($btnApply, $btnCancel)) {
        $button.FlatStyle = "Flat"; $button.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55)
        $button.ForeColor = [System.Drawing.Color]::White
    }
    $dialog.AcceptButton = $btnApply; $dialog.CancelButton = $btnCancel
    $dialog.Controls.AddRange(@($intro, $chkConvertAudio, $chkConvertVideo, $btnApply, $btnCancel))

    if ($dialog.ShowDialog($Owner) -ne [System.Windows.Forms.DialogResult]::OK) { return $null }
    if ($videoList.CheckedIndices.Count -eq 0) {
        [System.Windows.Forms.MessageBox]::Show($dialog, "Keep at least one video track.", "Tracks and batch action", "OK", "Warning") | Out-Null
        return $null
    }

    return [pscustomobject]@{
        VideoPositions = @($videoList.CheckedIndices | ForEach-Object { [int]$_ })
        AudioPositions = @($audioList.CheckedIndices | ForEach-Object { [int]$_ })
        SubtitlePositions = @($subtitleList.CheckedIndices | ForEach-Object { [int]$_ })
        ConvertAudio = [bool]$chkConvertAudio.Checked
        ConvertVideo = [bool]$chkConvertVideo.Checked
    }
}

function Show-SubtitleBatchExtractDialog {
    param(
        [Parameter(Mandatory = $true)][System.Windows.Forms.IWin32Window]$Owner,
        [Parameter(Mandatory = $true)][object[]]$Items
    )

    $streams = @(Get-StreamsOfType -Item $Items[0] -Type "subtitle")
    if ($streams.Count -eq 0) {
        [System.Windows.Forms.MessageBox]::Show($Owner, "The first selected file has no subtitle tracks.", "Extract subtitles", "OK", "Information") | Out-Null
        return $null
    }
    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = "Extract subtitles (batch)"
    $dialog.StartPosition = "CenterParent"
    $dialog.Size = New-Object System.Drawing.Size(720, 410)
    $dialog.MinimumSize = $dialog.Size
    $dialog.MaximumSize = $dialog.Size
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(17, 24, 39)
    $dialog.ForeColor = [System.Drawing.Color]::White

    $intro = New-Object System.Windows.Forms.Label
    $intro.Left = 14; $intro.Top = 12; $intro.Width = 675; $intro.Height = 40
    $intro.Text = "Choose subtitle tracks to extract. The same track positions will be used for all selected files. SRT conversion works only for text subtitles; image subtitles need OCR."
    $intro.ForeColor = [System.Drawing.Color]::Gainsboro
    $dialog.Controls.Add($intro)
    $list = New-Object System.Windows.Forms.CheckedListBox
    $list.Left = 14; $list.Top = 60; $list.Width = 675; $list.Height = 210
    $list.CheckOnClick = $true
    $list.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55)
    $list.ForeColor = [System.Drawing.Color]::White
    for ($i = 0; $i -lt $streams.Count; $i++) {
        [void]$list.Items.Add((Get-StreamDisplayLabel -Stream $streams[$i] -Position $i), $true)
    }
    $dialog.Controls.Add($list)
    $convert = New-Object System.Windows.Forms.CheckBox
    $convert.Left = 18; $convert.Top = 282; $convert.Width = 560
    $convert.Text = "Convert text subtitle formats to SRT (ASS, SSA, WebVTT, mov_text, SubRip)"
    $convert.ForeColor = [System.Drawing.Color]::White
    $dialog.Controls.Add($convert)
    $extract = New-Object System.Windows.Forms.Button
    $extract.Text = "Extract"; $extract.Left = 500; $extract.Top = 325; $extract.Width = 90; $extract.DialogResult = [System.Windows.Forms.DialogResult]::OK
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = "Cancel"; $cancel.Left = 600; $cancel.Top = 325; $cancel.Width = 89; $cancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($button in @($extract, $cancel)) {
        $button.FlatStyle = "Flat"; $button.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $button.ForeColor = [System.Drawing.Color]::White
    }
    $dialog.AcceptButton = $extract; $dialog.CancelButton = $cancel
    $dialog.Controls.AddRange(@($extract, $cancel))
    if ($dialog.ShowDialog($Owner) -ne [System.Windows.Forms.DialogResult]::OK) { return $null }
    if ($list.CheckedIndices.Count -eq 0) {
        [System.Windows.Forms.MessageBox]::Show($dialog, "Select at least one subtitle track.", "Extract subtitles", "OK", "Warning") | Out-Null
        return $null
    }
    return [pscustomobject]@{ Positions = @($list.CheckedIndices | ForEach-Object { [int]$_ }); ConvertToSrt = [bool]$convert.Checked }
}

function Get-Hdr10SdrFilter {
    param([Parameter(Mandatory = $true)]$Item, [bool]$FullHd, [bool]$TenBit = $false)

    $video = @(Get-StreamsOfType -Item $Item -Type 'video')[0]
    if (Test-StreamHasDolbyVision -VideoStream $video) { throw 'This workflow supports HDR10, not Dolby Vision. A Dolby Vision base-layer workflow is required for this file.' }
    $transfer = Get-PropertyValue -InputObject $video -Name 'color_transfer' -Default ''
    $primaries = Get-PropertyValue -InputObject $video -Name 'color_primaries' -Default ''
    $matrix = Get-PropertyValue -InputObject $video -Name 'color_space' -Default ''
    $range = Get-PropertyValue -InputObject $video -Name 'color_range' -Default ''
    if ($transfer -ne 'smpte2084' -or $primaries -ne 'bt2020' -or $matrix -notin @('bt2020nc', 'bt2020c') -or $range -notin @('tv', 'pc')) {
        throw 'HDR10 to SDR requires identified PQ / BT.2020 video and a known color range. SDR, HLG or missing color metadata cannot be guessed safely.'
    }
    # zscale linearizes PQ at 100 nits; tonemap uses source peak metadata when
    # available (FFmpeg falls back to 1000 nits), then encodes limited-range SDR.
    # Delete HDR side data only AFTER tone mapping has consumed the peak metadata.
    $pixelFormat = if ($TenBit) { 'yuv420p10le' } else { 'yuv420p' }
    $filter = 'zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=mobius:param=0.3:desat=2,zscale=t=bt709:m=bt709:r=limited:dither=error_diffusion,format=' + $pixelFormat
    if ($FullHd) { $filter += ",scale=w='min(1920,iw)':h='min(1080,ih)':force_original_aspect_ratio=decrease:force_divisible_by=2:flags=lanczos" }
    $filter += ',sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,sidedata=mode=delete:type=DYNAMIC_HDR_PLUS'
    return $filter
}

function Assert-HdrToneMappingTools {
    param([string]$FfmpegExe, [string]$Encoder = 'libx264', [switch]$DolbyVision, [switch]$CopyHdr10)
    $capabilityKey = $FfmpegExe + '|' + $Encoder + '|' + $DolbyVision + '|' + $CopyHdr10
    if ((Get-Variable -Name HdrToolsChecked -Scope Script -ErrorAction SilentlyContinue) -and $script:HdrToolsChecked -eq $capabilityKey) { return }
    $queries = if ($CopyHdr10) { @('-bsfs') } else { @('-filters', '-encoders') }
    foreach ($query in $queries) {
        $info = New-Object Diagnostics.ProcessStartInfo
        $info.FileName = $FfmpegExe
        $info.Arguments = '-hide_banner ' + $query
        $info.UseShellExecute = $false; $info.CreateNoWindow = $true
        $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
        $process = [Diagnostics.Process]::Start($info)
        try {
            $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit(10000)) { $process.Kill(); throw 'FFmpeg did not respond to the HDR capability check.' }
            $listing = $stdout.GetAwaiter().GetResult()
            if ($process.ExitCode -ne 0) { throw 'FFmpeg capability check failed. Check the configured executable in Settings.' }
            $required = if ($CopyHdr10) { @('dovi_rpu') } elseif ($DolbyVision) {
                if ($query -eq '-filters') { @('hwupload', 'libplacebo', 'hwdownload', 'format', 'sidedata') } else { @($Encoder) }
            } elseif ($query -eq '-filters') { @('zscale', 'tonemap', 'sidedata', 'scale', 'format') } else { @($Encoder, 'ac3') }
            foreach ($name in $required) {
                if ($listing -notmatch ('(?m)\s' + [regex]::Escape($name) + '\s')) { throw "HDR to SDR requires FFmpeg with $name support. Select a full FFmpeg build in Settings." }
            }
        } finally { $process.Dispose() }
    }
    $script:HdrToolsChecked = $capabilityKey
}

function New-ConversionPlan {
    param(
        [Parameter(Mandatory = $true)]$Item,
        [Parameter(Mandatory = $true)][string]$RootPath,
        [Parameter(Mandatory = $true)][string]$OutputRoot,
        [Parameter(Mandatory = $true)][string]$FfmpegExe,
        [string]$ConversionType,
        [string]$FfprobeExe,
        [int]$DolbyQuality = 18,
        [hashtable]$ReservedPaths
    )

    if ([string]::IsNullOrWhiteSpace($ConversionType)) {
        $selected = Get-PropertyValue -InputObject $Item -Name "SelectedConversionType"
        $ConversionType = if ([string]::IsNullOrWhiteSpace($selected)) { Get-DefaultConversionType -Item $Item } else { $selected }
    }
    if ([string]::IsNullOrWhiteSpace($ConversionType) -or $ConversionType -eq "NONE") { return $null }

    if (($ConversionType -in @('VIDEO', 'VIDEO_NO_SUBS') -or ($ConversionType -eq 'STREAMS' -and $Item.CustomConvertVideo)) -and ($Item.Flags.Hdr10 -or $Item.Flags.DolbyVision)) {
        throw 'HDR video needs tone mapping. In Choose conversion, select the SDR conversion for the detected HDR format.'
    }

    $edit = Get-PropertyValue -InputObject $Item -Name 'PendingTracks'
    $toSrt = $null -ne $edit -and (Get-PropertyValue -InputObject $edit -Name 'ToSrt' -Default $false)
    $outExt = Get-PreferredOutputExtension -Item $Item -ConversionType $ConversionType
    if ($toSrt) { $outExt = '.mkv' }
    $outputPath = Get-SafeOutputPath -Item $Item -RootPath $RootPath -OutputRoot $OutputRoot -Extension $outExt -UseOutputRoot:([bool]$BridgeOutputRoot) -ReservedPaths $ReservedPaths
    $args = @("-hide_banner", "-n", "-i", $Item.FilePath)
    $label = Get-ConversionChoiceLabel -Item $Item -Type $ConversionType

    switch ($ConversionType) {
        { $_ -in @('DOVI_HDR10', 'DOVI_SDR') } {
            if (-not $Item.Flags.DolbyVision) { throw 'This conversion requires a detected Dolby Vision video stream.' }
            $videoStreams = @(Get-StreamsOfType -Item $Item -Type 'video')
            $video = $videoStreams[0]
            if (@($videoStreams | Select-Object -Skip 1 | Where-Object { Test-StreamHasDolbyVision -VideoStream $_ }).Count -gt 0) {
                throw 'Multiple Dolby Vision video tracks were detected. Keep the desired video track before converting.'
            }
            $hdr10 = $ConversionType -eq 'DOVI_HDR10'
            $dovi = (Get-PropertyValue -InputObject $video -Name 'side_data_list') | Where-Object { $_.side_data_type -match 'DOVI configuration record' } | Select-Object -First 1
            if ([string]::IsNullOrWhiteSpace($FfprobeExe)) { throw 'Dolby Vision conversion needs FFprobe to verify decoded video metadata.' }
            $sourceSample = Invoke-FfprobeJson -FilePath $Item.FilePath -FfprobeExe $FfprobeExe -SampleVideoFrames
            $sourceSideData = @((Get-PropertyValue -InputObject $sourceSample -Name 'frames') | ForEach-Object { Get-PropertyValue -InputObject $_ -Name 'side_data_list' } | Where-Object { $_ })
            $decodedDolby = @($sourceSideData | Where-Object { $_.side_data_type -eq 'Dolby Vision Metadata' })
            $hasHdr10Plus = @($sourceSideData | Where-Object { $_.side_data_type -match 'HDR10\+|SMPTE2094-40' }).Count -gt 0
            if ($hdr10 -and -not $hasHdr10Plus -and $decodedDolby.Count -gt 0 -and $null -ne $dovi -and $dovi.dv_profile -eq 8 -and $dovi.dv_bl_signal_compatibility_id -eq 1 -and $dovi.bl_present_flag -eq 1 -and $dovi.el_present_flag -eq 0 -and (Test-Hdr10HevcVideo $video)) {
                Assert-HdrToneMappingTools -FfmpegExe $FfmpegExe -CopyHdr10
                $copyArgs = @('-map', '0', '-c', 'copy', '-bsf:v:0', 'dovi_rpu=strip=1')
                $mp4 = -not $toSrt -and [IO.Path]::GetExtension($Item.FilePath) -in @('.mp4', '.m4v')
                $muxer = if ($mp4) { 'mp4' } else { 'matroska' }
                if ($mp4) { $copyArgs += @('-tag:v:0', 'hvc1', '-movflags', '+faststart') }
                # Check that this build can write the stripped codec parameters into the target container.
                $testPath = [IO.Path]::GetTempFileName()
                try {
                    $testArgs = @('-hide_banner', '-y', '-i', $Item.FilePath) + $copyArgs + @('-t', '0.25', '-f', $muxer, $testPath)
                    $test = Invoke-FfmpegPlan -FfmpegExe $FfmpegExe -Plan ([pscustomobject]@{ Arguments = $testArgs }) -Item $Item
                } finally {
                    Remove-Item -LiteralPath $testPath -Force -ErrorAction SilentlyContinue
                }
                if ($test.ExitCode -eq 0) {
                    if ($mp4) { $outputPath = Get-SafeOutputPath -Item $Item -RootPath $RootPath -OutputRoot $OutputRoot -Extension '.mp4' -UseOutputRoot:([bool]$BridgeOutputRoot) -ReservedPaths $ReservedPaths }
                    $args += $copyArgs + @($outputPath)
                    $label = 'Keep the verified HDR10 base layer. Remove Dolby Vision metadata and copy all tracks without re-encoding.'
                    break
                }
            }
            if ($decodedDolby.Count -eq 0) {
                throw 'FFprobe could not decode Dolby Vision color metadata from the first video packets. Conversion stopped to avoid incorrect colors.'
            }
            Assert-HdrToneMappingTools -FfmpegExe $FfmpegExe -Encoder 'hevc_nvenc' -DolbyVision
            $colorOptions = if ($hdr10) { 'colorspace=bt2020nc:color_primaries=bt2020:color_trc=smpte2084' } else { 'colorspace=bt709:color_primaries=bt709:color_trc=bt709' }
            $filter = "hwupload,libplacebo=apply_dolbyvision=true:${colorOptions}:range=tv:format=yuv420p10le,hwdownload,format=yuv420p10le,format=p010le"
            $filter += ',sidedata=mode=delete:type=DYNAMIC_HDR_PLUS'
            if (-not $hdr10) {
                $filter += ',sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL'
            }
            $label += " Apply Dolby Vision colors and re-encode with NVIDIA (CQ $DolbyQuality)."
            $args = @('-hide_banner', '-n', '-init_hw_device', 'vulkan=vk', '-filter_hw_device', 'vk', '-i', $Item.FilePath,
                '-map', '0', '-c', 'copy', '-filter:v:0', $filter, '-c:v:0', 'hevc_nvenc', '-preset:v:0', 'p2',
                '-tune:v:0', 'hq', '-profile:v:0', 'main10', '-rc:v:0', 'vbr', '-cq:v:0', "$DolbyQuality", '-b:v:0', '0', $outputPath)
        }
        { $_ -in @('HDR10_SDR', 'HDR10_SDR_1080', 'HDR10_SDR_HEVC') } {
            $hevc = $ConversionType -eq 'HDR10_SDR_HEVC'
            $encoder = if ($hevc) { 'libx265' } else { 'libx264' }
            $pixelFormat = if ($hevc) { 'yuv420p10le' } else { 'yuv420p' }
            $profile = if ($hevc) { 'main10' } else { 'high' }
            $filter = Get-Hdr10SdrFilter -Item $Item -FullHd ($ConversionType -eq 'HDR10_SDR_1080') -TenBit $hevc
            Assert-HdrToneMappingTools -FfmpegExe $FfmpegExe -Encoder $encoder
            $args += @('-filter_threads', '2', '-map', '0:v:0', '-map', '0:a?', '-map', '0:s?', '-map', '0:t?', '-map_chapters', '0',
                '-vf', $filter, '-c:v', $encoder, '-preset', 'medium', '-crf', '18', '-profile:v', $profile, '-pix_fmt', $pixelFormat,
                '-color_primaries', 'bt709', '-color_trc', 'bt709', '-colorspace', 'bt709', '-color_range', 'tv',
                '-map_metadata:s:v:0', '-1', '-c:a', 'ac3', '-b:a', '640k', '-c:s', 'copy', '-c:t', 'copy')
            # Bound x265's separate worker pool as well as FFmpeg's thread limit.
            # Explicit SDR signaling prevents inherited HDR SEI in the encoded bitstream.
            if ($hevc) { $args += @('-x265-params', 'pools=4:frame-threads=2:colorprim=bt709:transfer=bt709:colormatrix=bt709:range=limited:hdr10=0:hdr10-opt=0') }
            # Preserve mono/stereo/5.1 channel counts; downmix wider layouts to 5.1.
            $audio = @(Get-StreamsOfType -Item $Item -Type 'audio')
            if ($edit) { $audio = @(foreach ($position in $edit.AudioPositions) { $audio[$position] }) }
            for ($a = 0; $a -lt $audio.Count; $a++) {
                $channels = [int](Get-PropertyValue -InputObject $audio[$a] -Name 'channels' -Default 2)
                $args += @("-ac:a:$a", [string][Math]::Min(6, [Math]::Max(1, $channels)))
            }
            $args += $outputPath
        }
        "REMUX_HEVC_TAG" {
            $args += @("-map", "0", "-c", "copy", "-tag:v:0", "hvc1", "-movflags", "+faststart", $outputPath)
        }
        "REMUX_CONTAINER" {
            $args += @("-map", "0", "-c", "copy", $outputPath)
        }
        "AUDIO" {
            $args += @("-map", "0", "-c:v", "copy", "-c:a", "ac3", "-b:a", "640k", "-ac:a", "6", "-c:s", "copy")
            if ($Item.Flags.HevcMp4Hev1 -and $outExt -eq ".mp4") {
                $args += @("-tag:v:0", "hvc1", "-movflags", "+faststart")
            }
            $args += $outputPath
        }
        "SUBS" {
            $args += @("-map", "0", "-c", "copy", "-sn")
            if ($Item.Flags.HevcMp4Hev1 -and $outExt -eq ".mp4") {
                $args += @("-tag:v:0", "hvc1", "-movflags", "+faststart")
            }
            $args += $outputPath
        }
        "AUDIO_SUBS" {
            $args += @("-map", "0", "-c:v", "copy", "-c:a", "ac3", "-b:a", "640k", "-ac:a", "6", "-sn")
            if ($Item.Flags.HevcMp4Hev1 -and $outExt -eq ".mp4") {
                $args += @("-tag:v:0", "hvc1", "-movflags", "+faststart")
            }
            $args += $outputPath
        }
        "STREAMS" {
            # An empty PowerShell property can otherwise become a one-item array containing $null,
            # which would produce `-map 0:` and accidentally add every stream back to the output.
            $videoIndexes = @($Item.SelectedVideoStreamIndexes | Where-Object { $null -ne $_ -and -not [string]::IsNullOrWhiteSpace("$_") })
            $audioIndexes = @($Item.SelectedAudioStreamIndexes | Where-Object { $null -ne $_ -and -not [string]::IsNullOrWhiteSpace("$_") })
            $subtitleIndexes = @($Item.SelectedSubtitleStreamIndexes | Where-Object { $null -ne $_ -and -not [string]::IsNullOrWhiteSpace("$_") })
            if ($videoIndexes.Count -eq 0) { throw "Custom track selection has no video track for $($Item.FileName)." }
            foreach ($index in $videoIndexes) { $args += @("-map", "0:$index") }
            foreach ($index in $audioIndexes) { $args += @("-map", "0:$index") }
            foreach ($index in $subtitleIndexes) { $args += @("-map", "0:$index") }
            # Explicit stream maps already retain the intended file metadata. Avoid an additional broad map so
            # FFmpeg cannot reintroduce streams which were intentionally removed by a batch profile.
            if ($Item.CustomConvertVideo) {
                $args += @("-c:v", "libx264", "-preset", "slow", "-crf", "18", "-profile:v", "high", "-level", "5.1", "-pix_fmt", "yuv420p")
            }
            else { $args += @("-c:v", "copy") }
            if ($audioIndexes.Count -gt 0) {
                if ($Item.CustomConvertAudio) { $args += @("-c:a", "ac3", "-b:a", "640k", "-ac:a", "6") }
                else { $args += @("-c:a", "copy") }
            }
            if ($subtitleIndexes.Count -gt 0) { $args += @("-c:s", "copy") }
            $args += $outputPath
        }
        "VIDEO" {
            $args += @(
                "-map", "0:v:0", "-map", "0:a?", "-map", "0:s?",
                "-c:v", "libx264", "-preset", "slow", "-crf", "18",
                "-profile:v", "high", "-level", "5.1", "-pix_fmt", "yuv420p",
                "-c:a", "ac3", "-b:a", "640k", "-ac:a", "6", "-c:s", "copy",
                $outputPath
            )
        }
        "VIDEO_NO_SUBS" {
            $args += @(
                "-map", "0:v:0", "-map", "0:a?",
                "-c:v", "libx264", "-preset", "slow", "-crf", "18",
                "-profile:v", "high", "-level", "5.1", "-pix_fmt", "yuv420p",
                "-c:a", "ac3", "-b:a", "640k", "-ac:a", "6", "-sn",
                $outputPath
            )
        }
    }

    # Replace only the stream maps, keeping the selected fix and its output reservation.
    $extras = Get-PropertyValue -InputObject $Item -Name 'Extras'
    if ($null -ne $edit) {
        if (@($edit.VideoPositions).Count -lt 1) { throw 'Keep at least one video track.' }
        $maps = @()
        $inputs = @()
        $options = @()
        $smart = Get-PropertyValue -InputObject $edit -Name 'Smart' -Default $false
        $reviewed = Get-PropertyValue -InputObject $edit -Name 'Reviewed'
        $inputIndex = 0
        foreach ($kind in @('video','audio','subtitle')) {
            $streams = @(Get-StreamsOfType -Item $Item -Type $kind)
            $positions = $edit.("${kind}Positions")
            $slot = -1
            foreach ($position in $positions) {
                $slot++
                if ($position -lt 0 -or $position -ge $streams.Count) { throw "Missing $kind track in $($Item.RelativePath)." }
                if ($smart -and $kind -eq 'audio') {
                    $disposition = if ($slot -eq 0) { '+default' } else { '-default' }
                    $options += @("-disposition:a:$slot",$disposition)
                    if ($edit.ConvertAudio -and $ConversionType -eq 'REMUX_CONTAINER' -and $streams[$position].codec_name -in @('dts','truehd')) {
                        $options += @("-c:a:$slot",'ac3',"-b:a:$slot",'640k')
                        if ($streams[$position].channels -gt 6) { $options += @("-ac:a:$slot",'6') }
                    }
                }
                if ($toSrt -and $kind -eq 'subtitle' -and $reviewed -and $reviewed."$position") {
                    $path = [string]$reviewed."$position"
                    if (![IO.File]::Exists($path) -or [IO.Path]::GetExtension($path) -ne '.srt') { throw 'Missing reviewed SRT.' }
                    $inputIndex++
                    $inputs += @('-f','srt','-i',$path)
                    $maps += @('-map',"$($inputIndex):s:0")
                    $lang = [string]$streams[$position].tags.language
                    if ($lang -match '^[a-zA-Z]{2,3}$') { $options += @("-metadata:s:s:$slot","language=$lang") }
                    continue
                }
                if ($kind -eq 'subtitle') {
                    if ($args -contains '-sn' -or ($extras -and $extras.RemoveSubtitles)) { continue }
                    if ($toSrt -and $streams[$position].codec_name -notin @('ass','ssa','subrip','mov_text','webvtt','text')) {
                        throw 'SRT requires text. Deselect DVD/PGS image tracks or keep their original format.'
                    }
                }
                $maps += @('-map', "0:$([int]$streams[$position].index)")
            }
        }
        if ($ConversionType -match '^(DOVI_|HDR10_|REMUX_HEVC_TAG)' -and
            ($edit.VideoPositions.Count -ne 1 -or $edit.VideoPositions[0] -ne 0)) { throw 'Keep only the first video for this fix.' }
        $filtered = @()
        for ($i = 0; $i -lt $args.Count - 1; $i++) {
            if ($args[$i] -eq '-map') { $i++; continue }
            $filtered += $args[$i]
        }
        if ($edit.ConvertVideo -and $ConversionType -notmatch '^(VIDEO|HDR10_|DOVI_)') {
            if ($Item.Flags.Hdr10 -or $Item.Flags.DolbyVision -or $ConversionType -eq 'REMUX_HEVC_TAG') { throw 'Choose a compatible video conversion before changing the video codec.' }
            $filtered += @('-c:v','libx264','-preset','medium','-crf','18')
        }
        if (!$smart -and $edit.ConvertAudio -and $ConversionType -notmatch '^(AUDIO|VIDEO|HDR10_)') {
            $filtered += @('-c:a','ac3','-b:a','640k','-ac:a','6')
        }
        if ($inputs.Count) {
            $filtered = $filtered[0..3] + $inputs + $filtered[4..($filtered.Count-1)]
        }
        $args = $filtered + $maps + $options + @($outputPath)
    }
    if ($extras -or $toSrt) {
        $args = @($args[0..($args.Count - 2)])
        if ($extras -and $extras.Normalize) {
            if (($edit -and $edit.AudioPositions.Count -eq 0) -or @(Get-StreamsOfType -Item $Item -Type 'audio').Count -eq 0) { throw 'Normalization requires retained audio.' }
            $args += @('-c:a','ac3','-af','loudnorm=I=-23:LRA=11:TP=-1','-ar:a','48000','-b:a','640k')
        }
        if ($extras -and $extras.RemoveSubtitles) { $args += '-sn' }
        if ($toSrt) {
            if ($args -contains '-sn' -or !$edit.SubtitlePositions.Count) { throw 'SRT requires retained subtitles.' }
            $args += @('-c:s','srt')
        }
        $args += $outputPath
    }
    if ($null -ne $ReservedPaths) { $ReservedPaths[$outputPath] = $true }
    [pscustomobject]@{
        Srt        = $toSrt
        Type       = $ConversionType
        Label      = $label
        OutputPath = $outputPath
        Arguments  = $args
        Command    = New-CommandLine -ExePath $FfmpegExe -Arguments $args
    }
}

function New-CompatibilityItem {
    param(
        [Parameter(Mandatory = $true)][IO.FileInfo]$File,
        [Parameter(Mandatory = $true)]$Probe,
        [Parameter(Mandatory = $true)][string]$RootPath,
        $Profile
    )

    $streams = @(Get-PropertyValue -InputObject $Probe -Name "streams" -Default @())
    $format = Get-PropertyValue -InputObject $Probe -Name "format" -Default ([pscustomobject]@{})
    $videoStreams = @($streams | Where-Object { ((Get-PropertyValue -InputObject $_ -Name "codec_type" -Default "") -as [string]) -eq "video" })
    $audioStreams = @($streams | Where-Object { ((Get-PropertyValue -InputObject $_ -Name "codec_type" -Default "") -as [string]) -eq "audio" })
    $subtitleStreams = @($streams | Where-Object { ((Get-PropertyValue -InputObject $_ -Name "codec_type" -Default "") -as [string]) -eq "subtitle" })
    $video = if ($videoStreams.Count -gt 0) { $videoStreams[0] } else { $null }
    $motivos = New-Object System.Collections.Generic.List[string]

    $flags = [pscustomobject]@{
        VideoIssue       = $false
        AudioIssue       = $false
        SubtitleIssue    = $false
        RemuxIssue       = $false
        ReviewIssue      = $false
        HevcMp4Hev1      = $false
        DolbyVision      = $false
        Hdr10            = $false
        ContainerIssue   = $false
    }

    $ext = $File.Extension.ToLowerInvariant()
    $formatName = ((Get-PropertyValue -InputObject $format -Name "format_name" -Default "") -as [string])
    if ($null -eq $Profile) {
        $Profile = (Read-TVProfiles | Select-Object -First 1)
    }

    $preferredContainers = @($Profile.preferredContainers)
    $preferredVideo = @($Profile.preferredVideo)
    $videoIssue = @($Profile.videoIssue)
    $videoReview = @($Profile.videoReview)
    $preferredAudio = @($Profile.preferredAudio)
    $audioIssue = @($Profile.audioIssue)
    $audioReview = @($Profile.audioReview)
    $preferredSubtitles = @($Profile.preferredSubtitles)
    $subtitleIssue = @($Profile.subtitleIssue)

    if ($ext -notin $preferredContainers) {
        $flags.RemuxIssue = $true
        $flags.ContainerIssue = $true
        $motivos.Add("Container $ext is not preferred for this profile; remux to MKV/MP4 if codecs allow it.")
    }

    if ($null -eq $video) {
        $flags.VideoIssue = $true
        $motivos.Add("No video stream detected.")
    }
    else {
        $videoCodec = ((Get-PropertyValue -InputObject $video -Name "codec_name" -Default "") -as [string]).ToLowerInvariant()
        $videoProfile = ((Get-PropertyValue -InputObject $video -Name "profile" -Default "") -as [string])
        $pixFmt = ((Get-PropertyValue -InputObject $video -Name "pix_fmt" -Default "") -as [string])
        $tag = ((Get-PropertyValue -InputObject $video -Name "codec_tag_string" -Default "") -as [string]).ToLowerInvariant()

        switch ($videoCodec) {
            "h264" {
                if ($pixFmt -match "10|12" -or $videoProfile -match "High 10|High 4:2:2|High 4:4:4") {
                    $flags.VideoIssue = $true
                    $motivos.Add("Non-standard H.264 for TV playback (profile/pixel format: $videoProfile / $pixFmt).")
                }
            }
            "hevc" {
                if ([bool]$Profile.hevcMp4RequiresHvc1 -and $ext -in @(".mp4", ".m4v") -and $tag -eq "hev1") {
                    $flags.RemuxIssue = $true
                    $flags.HevcMp4Hev1 = $true
                    $motivos.Add("HEVC in MP4 uses the hev1 tag; this profile prefers hvc1.")
                }
            }
            default {
                if ($videoCodec -in $videoIssue) {
                    $flags.VideoIssue = $true
                    $motivos.Add("Video codec $videoCodec is not recommended for this profile; re-encode video if playback fails.")
                }
                elseif ($videoCodec -in $videoReview) {
                    $flags.ReviewIssue = $true
                    $motivos.Add("Video codec $videoCodec depends on device/app/container support; test before converting.")
                }
                elseif ($videoCodec -notin $preferredVideo) {
                    $flags.VideoIssue = $true
                    $motivos.Add("Video codec is not recommended for this profile: $videoCodec.")
                }
            }
        }

        if (Test-StreamHasDolbyVision -VideoStream $video) {
            $flags.DolbyVision = $true
            $dolbyVisionMode = (Get-PropertyValue -InputObject $Profile -Name "dolbyVision" -Default "review") -as [string]
            switch ($dolbyVisionMode) {
                "supported" { $motivos.Add("Dolby Vision detected; this profile supports it, subject to the exact stream profile and app.") }
                "unsupported" {
                    $flags.ReviewIssue = $true
                    $motivos.Add("Dolby Vision detected. If playback fails or colors look purple, choose Dolby Vision to HDR10 or try SDR for wider compatibility.")
                }
                default {
                    $flags.ReviewIssue = $true
                    $motivos.Add("Dolby Vision detected; review the exact profile and target device support.")
                }
            }
        }

        if (Test-StreamHasHdr10 -VideoStream $video) {
            $flags.Hdr10 = $true
            $hdr10Mode = (Get-PropertyValue -InputObject $Profile -Name "hdr10" -Default "review") -as [string]
            switch ($hdr10Mode) {
                "supported" { $motivos.Add("HDR10 detected; this profile is intended for HDR10 playback.") }
                default {
                    $flags.ReviewIssue = $true
                    $motivos.Add("HDR10 detected; not necessarily incompatible, but worth reviewing.")
                }
            }
        }
    }

    if ($audioStreams.Count -eq 0) {
        $flags.ReviewIssue = $true
        $motivos.Add("No audio streams detected.")
    }
    else {
        foreach ($audio in $audioStreams) {
            $codec = ((Get-PropertyValue -InputObject $audio -Name "codec_name" -Default "") -as [string]).ToLowerInvariant()
            $profile = ((Get-PropertyValue -InputObject $audio -Name "profile" -Default "") -as [string])
            $channels = 0
            $channelsValue = Get-PropertyValue -InputObject $audio -Name "channels"
            if ($null -ne $channelsValue) { $channels = [int]$channelsValue }

            if ($codec -in $preferredAudio) {
                if ($channels -gt 8) {
                    $flags.ReviewIssue = $true
                    $motivos.Add("Audio $codec has $channels channels; review real device support.")
                }
                continue
            }

            if ($codec -in $audioIssue -or $profile -match "DTS") {
                $flags.AudioIssue = $true
                $motivos.Add("Audio $codec detected; this profile may fail direct play or require transcoding.")
                continue
            }

            if ($codec -in @("truehd", "mlp")) {
                $flags.AudioIssue = $true
                $motivos.Add("TrueHD/MLP audio detected; converting to AC3 is recommended.")
                continue
            }

            if ($codec -eq "flac" -and $channels -gt 2) {
                $flags.AudioIssue = $true
                $motivos.Add("Multichannel FLAC detected; converting to AC3 is recommended.")
                continue
            }

            if ($codec -match "^pcm" -and $channels -gt 2) {
                $flags.AudioIssue = $true
                $motivos.Add("Multichannel PCM detected; converting to AC3 is recommended.")
                continue
            }

            if ($codec -in $audioReview -or $codec -match "^pcm") {
                $flags.ReviewIssue = $true
                $motivos.Add("Audio $codec is not preferred for this profile; review before converting.")
                continue
            }

            $flags.AudioIssue = $true
            $motivos.Add("Audio codec is not recommended for this profile: $codec.")
        }
    }

    # Report subtitle compatibility once per codec, not once per stream. Multi-language releases can
    # legitimately contain many ASS/PGS streams and repeating the same warning adds no useful detail.
    $subtitleGroups = @($subtitleStreams | Group-Object {
        ((Get-PropertyValue -InputObject $_ -Name "codec_name" -Default "") -as [string]).ToLowerInvariant()
    })
    foreach ($subtitleGroup in $subtitleGroups) {
        $codec = $subtitleGroup.Name
        $countText = if ($subtitleGroup.Count -gt 1) { " ($($subtitleGroup.Count) tracks)" } else { "" }
        if ($codec -in $preferredSubtitles) {
            continue
        }

        if ($codec -in $subtitleIssue) {
            $flags.ReviewIssue = $true
            $motivos.Add("Image-based subtitles detected ($codec$countText); they may work in Plex on compatible UHD Tizen TVs, but SRT is safer for USB and broader direct play.")
            continue
        }

        $flags.ReviewIssue = $true
        $motivos.Add("Subtitle codec $codec is not preferred$countText; review Plex/USB support.")
    }

    $status = "OK"
    if ($flags.VideoIssue) {
        $status = "VIDEO"
    }
    elseif ($flags.AudioIssue -and $flags.SubtitleIssue) {
        $status = "AUDIO_SUBS"
    }
    elseif ($flags.AudioIssue) {
        $status = "AUDIO"
    }
    elseif ($flags.SubtitleIssue) {
        $status = "SUBS"
    }
    elseif ($flags.RemuxIssue) {
        $status = "REMUX"
    }
    elseif ($flags.ReviewIssue) {
        $status = "REVISAR"
    }

    $action = switch ($status) {
        "OK" { "No action." }
        "REVISAR" { "Review first; choose an action only if you want to force a conversion." }
        "REMUX" {
            if ($flags.HevcMp4Hev1) { "Remux/tag HEVC as hvc1 without re-encoding." }
            else { "Remux to MKV/MP4 without re-encoding." }
        }
        "AUDIO" { "Copy video and convert audio to AC3 640k." }
        "SUBS" { "Copy audio/video and remove problematic subtitles." }
        "AUDIO_SUBS" { "Copy video, convert audio to AC3 and remove problematic subtitles." }
        "VIDEO" { "Re-encode video to H.264 as a last resort." }
        default { "Review manually." }
    }

    if ($motivos.Count -eq 0) {
        $motivos.Add("Compatible with the selected profile rules.")
    }

    $durationSeconds = $null
    $durationValue = Get-PropertyValue -InputObject $format -Name "duration"
    if ($null -ne $durationValue) {
        [double]$parsedDuration = 0
        if ([double]::TryParse(($durationValue -as [string]), [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$parsedDuration)) {
            $durationSeconds = [math]::Round($parsedDuration, 2)
        }
    }

    $videoWidth = if ($null -ne $video) { Get-PropertyValue -InputObject $video -Name "width" } else { $null }
    $videoHeight = if ($null -ne $video) { Get-PropertyValue -InputObject $video -Name "height" } else { $null }

    $item = [pscustomobject]@{
        FilePath         = $File.FullName
        RelativePath     = Get-RelativePathSafe -RootPath $RootPath -FilePath $File.FullName
        FileName         = $File.Name
        SizeGB           = [math]::Round(($File.Length / 1GB), 3)
        Extension        = $ext
        Container        = $formatName
        DurationSeconds  = $durationSeconds
        VideoCodec       = if ($null -ne $video) { Get-PropertyValue -InputObject $video -Name "codec_name" -Default "" } else { "" }
        FrameRate        = if ($null -ne $video) { Get-PropertyValue -InputObject $video -Name "avg_frame_rate" -Default "" } else { "" }
        VideoTag         = if ($null -ne $video) { Get-PropertyValue -InputObject $video -Name "codec_tag_string" -Default "" } else { "" }
        VideoProfile     = if ($null -ne $video) { Get-PropertyValue -InputObject $video -Name "profile" -Default "" } else { "" }
        PixelFormat      = if ($null -ne $video) { Get-PropertyValue -InputObject $video -Name "pix_fmt" -Default "" } else { "" }
        Resolution       = if ($null -ne $videoWidth -and $null -ne $videoHeight) { "$videoWidth`x$videoHeight" } else { "" }
        AudioCodecs      = Join-CodecList -Streams $audioStreams
        SubtitleCodecs   = Join-CodecList -Streams $subtitleStreams
        Status           = $status
        Motivos          = @($motivos | Select-Object -Unique)
        MotivosTexto     = (@($motivos | Select-Object -Unique) -join " | ")
        Accion           = $action
        Proceso          = ""
        SelectedConversionType = ""
        SelectedVideoStreamIndexes = @()
        SelectedAudioStreamIndexes = @()
        SelectedSubtitleStreamIndexes = @()
        CustomConvertAudio = $false
        CustomConvertVideo = $false
        Flags            = $flags
        Probe            = $Probe
    }
    $item.SelectedConversionType = Get-DefaultConversionType -Item $item
    $item.Proceso = Get-ConversionEffort -Item $item
    return $item
}

function New-ErrorItem {
    param(
        [Parameter(Mandatory = $true)][IO.FileInfo]$File,
        [Parameter(Mandatory = $true)][string]$RootPath,
        [Parameter(Mandatory = $true)][string]$ErrorMessage
    )

    [pscustomobject]@{
        FilePath         = $File.FullName
        RelativePath     = Get-RelativePathSafe -RootPath $RootPath -FilePath $File.FullName
        FileName         = $File.Name
        SizeGB           = [math]::Round(($File.Length / 1GB), 3)
        Extension        = $File.Extension.ToLowerInvariant()
        Container        = ""
        DurationSeconds  = $null
        VideoCodec       = ""
        FrameRate        = ""
        VideoTag         = ""
        VideoProfile     = ""
        PixelFormat      = ""
        Resolution       = ""
        AudioCodecs      = ""
        SubtitleCodecs   = ""
        Status           = "ERROR"
        Motivos          = @($ErrorMessage)
        MotivosTexto     = $ErrorMessage
        Accion           = "Review file or ffprobe output."
        Proceso          = "Error: not automatically convertible."
        SelectedConversionType = "NONE"
        SelectedVideoStreamIndexes = @()
        SelectedAudioStreamIndexes = @()
        SelectedSubtitleStreamIndexes = @()
        CustomConvertAudio = $false
        CustomConvertVideo = $false
        Flags            = [pscustomobject]@{
            VideoIssue       = $false
            AudioIssue       = $false
            SubtitleIssue    = $false
            RemuxIssue       = $false
            ReviewIssue      = $false
            HevcMp4Hev1      = $false
            DolbyVision      = $false
            Hdr10            = $false
            ContainerIssue   = $false
        }
        Probe            = $null
    }
}

# Only desktop library scans opt in. Never cache compatibility decisions, previews or writes.
function Get-LibraryProbe {
    param([IO.FileInfo]$File, [string]$FfprobeExe, [hashtable]$Cache)

    if ($null -eq $Cache) {
        return Invoke-FfprobeJson -FilePath $File.FullName -FfprobeExe $FfprobeExe
    }
    $key = "$($Cache.Tool)|$($File.FullName)|$($File.Length)|$($File.LastWriteTimeUtc.Ticks)"
    $text = $Cache.Input[$key]
    $probe = $null
    if ($text) {
        try {
            $candidate = $text | ConvertFrom-Json -ErrorAction Stop
            if ($null -ne $candidate.streams -and $null -ne $candidate.format) {
                $probe = $candidate
                $Cache.Hits++
            }
        } catch { } # A damaged entry is a miss.
    }
    if ($null -eq $probe) {
        $probe = Invoke-FfprobeJson -FilePath $File.FullName -FfprobeExe $FfprobeExe -RawJson ([ref]$text)
        $File.Refresh()
        if (-not $File.Exists -or $key -cne "$($Cache.Tool)|$($File.FullName)|$($File.Length)|$($File.LastWriteTimeUtc.Ticks)") {
            throw "Source changed during analysis. Rescan the library."
        }
    }
    $cost = $key.Length + $text.Length
    if ($cost -le $Cache.Remaining) {
        $Cache.Output.Add([pscustomobject]@{ Key = $key; Json = $text })
        $Cache.Remaining -= $cost
    }
    return $probe
}

function Invoke-VideoAnalysis {
    param(
        [Parameter(Mandatory = $true)][string]$RootPath,
        [Parameter(Mandatory = $true)][string]$FfprobeExe,
        [Parameter(Mandatory = $true)][string[]]$Extensions,
        [bool]$IncludeSubfolders = $true,
        $Profile,
        [scriptblock]$OnProgress,
        [scriptblock]$OnLog,
        [scriptblock]$OnShouldCancel,
        [string[]]$SelectedPaths = $BridgeFilePath,
        [hashtable]$ProbeCache
    )

    $root = (Resolve-Path -LiteralPath $RootPath -ErrorAction Stop).Path
    if ($null -ne $SelectedPaths -and $SelectedPaths.Count -gt 0) {
        $files = @(foreach ($selectedPath in ($SelectedPaths | Select-Object -Unique)) {
            $file = Get-Item -LiteralPath $selectedPath -ErrorAction Stop
            $prefix = $root.TrimEnd('\') + '\'
            if ($BridgeAnalyze -and $Extensions -notcontains $file.Extension) { throw "Unsupported video extension: $($file.Extension)" }
            if ($file.PSIsContainer -or -not $file.FullName.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'A selected file is outside the current library.' }
            $file
        })
    } else {
        $files = @(Get-VideoFiles -RootPath $root -Extensions $Extensions -IncludeSubfolders $IncludeSubfolders)
    }
    $results = New-Object System.Collections.Generic.List[object]
    $total = $files.Count
    $index = 0

    if ($null -ne $OnLog) { & $OnLog "Videos found: $total" }

    foreach ($file in $files) {
        if ($null -ne $OnShouldCancel -and (& $OnShouldCancel)) {
            throw "Analysis cancelled by user."
        }
        $index++
        if ($null -ne $OnProgress) {
            & $OnProgress $index $total $file.FullName
        }
        if ($null -ne $OnLog) {
            & $OnLog ("Analyzing [{0}/{1}] {2}" -f $index, $total, $file.Name)
        }

        try {
            $probe = Get-LibraryProbe -File $file -FfprobeExe $FfprobeExe -Cache $ProbeCache
            $results.Add((New-CompatibilityItem -File $file -Probe $probe -RootPath $root -Profile $Profile))
        }
        catch {
            $results.Add((New-ErrorItem -File $file -RootPath $root -ErrorMessage $_.Exception.Message))
        }
    }

    return $results.ToArray()
}

function Export-CompatibilityReports {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][object[]]$Items,
        [Parameter(Mandatory = $true)][string]$RootPath,
        [string]$OutputDirectory,
        [string]$BaseName
    )

    if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
        $OutputDirectory = $RootPath
    }
    if ([string]::IsNullOrWhiteSpace($BaseName)) {
        $BaseName = "compatibility_report_{0}" -f (Get-Date -Format "yyyyMMdd_HHmmss")
    }

    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

    $txtPath = Join-Path -Path $OutputDirectory -ChildPath ($BaseName + ".txt")
    $csvPath = Join-Path -Path $OutputDirectory -ChildPath ($BaseName + ".csv")
    $jsonPath = Join-Path -Path $OutputDirectory -ChildPath ($BaseName + ".json")

    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("$script:AppName report")
    $lines.Add("Version: $script:AppVersion")
    $lines.Add(("Generated: {0}" -f (Get-Date -Format "yyyy-MM-dd HH:mm:ss")))
    $lines.Add("Folder: $RootPath")
    $lines.Add("")

    $summary = $Items | Group-Object Status | Sort-Object Name
    $lines.Add("Summary by status:")
    foreach ($group in $summary) {
        $lines.Add(("  {0}: {1}" -f $group.Name, $group.Count))
    }
    $lines.Add("")

    foreach ($item in $Items) {
        $lines.Add("========================================")
        $lines.Add(("File: {0}" -f $item.RelativePath))
        $lines.Add(("Status: {0}" -f (Get-DisplayStatus -Status $item.Status)))
        $lines.Add(("Recommended action: {0}" -f $item.Accion))
        $lines.Add(("Chosen action: {0}" -f (Get-ConversionChoiceLabel -Item $item -Type $item.SelectedConversionType)))
        $lines.Add(("Process: {0}" -f $item.Proceso))
        $lines.Add(("Container: {0}" -f $item.Container))
        $lines.Add(("Video: {0} tag={1} profile={2} pix_fmt={3} resolution={4}" -f $item.VideoCodec, $item.VideoTag, $item.VideoProfile, $item.PixelFormat, $item.Resolution))
        $lines.Add(("Audio: {0}" -f $item.AudioCodecs))
        $lines.Add(("Subtitles: {0}" -f $item.SubtitleCodecs))
        $lines.Add("Reasons:")
        foreach ($reason in @($item.Motivos)) {
            $lines.Add("  - $reason")
        }
        $lines.Add("")
    }

    Set-Content -LiteralPath $txtPath -Value $lines -Encoding UTF8

    $csvColumns = @(
        "RelativePath", "Status", "MotivosTexto", "Accion", "SelectedConversionType", "Proceso", "Container", "VideoCodec", "VideoTag",
        "VideoProfile", "PixelFormat", "Resolution", "AudioCodecs", "SubtitleCodecs", "SizeGB", "DurationSeconds"
    )

    if ($Items.Count -eq 0) {
        Set-Content -LiteralPath $csvPath -Value (($csvColumns | ForEach-Object { '"' + $_ + '"' }) -join ",") -Encoding UTF8
        Set-Content -LiteralPath $jsonPath -Value "[]" -Encoding UTF8
    }
    else {
        $Items |
            Select-Object $csvColumns |
            Export-Csv -LiteralPath $csvPath -NoTypeInformation -Encoding UTF8

        $Items | ConvertTo-Json -Depth 80 | Set-Content -LiteralPath $jsonPath -Encoding UTF8
    }

    [pscustomobject]@{
        Txt  = $txtPath
        Csv  = $csvPath
        Json = $jsonPath
    }
}

function Export-ConversionScript {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][object[]]$Items,
        [Parameter(Mandatory = $true)][string]$RootPath,
        [Parameter(Mandatory = $true)][string]$OutputRoot,
        [Parameter(Mandatory = $true)][string]$FfmpegExe,
        [string]$ScriptPath
    )

    if ([string]::IsNullOrWhiteSpace($ScriptPath)) {
        $ScriptPath = Join-Path -Path $RootPath -ChildPath ("convertir_incompatibles_{0}.ps1" -f (Get-Date -Format "yyyyMMdd_HHmmss"))
    }

    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("# Script generated by $script:AppName $script:AppVersion")
    $lines.Add("# Non-destructive: ffmpeg uses -n and outputs are created next to the original with the _fixed suffix.")
    $lines.Add('$ErrorActionPreference = "Stop"')
    $lines.Add("")

    $count = 0
    foreach ($item in $Items) {
        $plan = New-ConversionPlan -Item $item -RootPath $RootPath -OutputRoot $OutputRoot -FfmpegExe $FfmpegExe
        if ($null -eq $plan) {
            continue
        }

        $count++
        $outDir = Split-Path -Path $plan.OutputPath -Parent
        $lines.Add(("# [{0}] {1} - {2}" -f $item.Status, $item.RelativePath, $plan.Label))
        $lines.Add(("New-Item -ItemType Directory -Path {0} -Force | Out-Null" -f (ConvertTo-CommandArgument $outDir)))
        $lines.Add($plan.Command)
        $lines.Add("")
    }

    if ($count -eq 0) {
        $lines.Add("# There are no files with a chosen conversion action.")
    }

    Set-Content -LiteralPath $ScriptPath -Value $lines -Encoding UTF8
    return $ScriptPath
}

function Write-BridgeProgress {
    param([int]$Index, [int]$Total, [string]$Path, $FilePercent)

    if ([string]::IsNullOrWhiteSpace($BridgeProgressPath)) { return }
    $snapshot = [pscustomobject]@{ Index = $Index; Total = $Total; Path = $Path; FilePercent = [int]$FilePercent } | ConvertTo-Json -Compress
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($snapshot)
        $stream = [IO.File]::Open($BridgeProgressPath, [IO.FileMode]::Create, [IO.FileAccess]::Write, [IO.FileShare]::Read)
        try {
            $stream.Write($bytes, 0, $bytes.Length)
        } finally {
            $stream.Dispose()
        }
    }
    catch [IO.IOException], [UnauthorizedAccessException] {
        # Progress reporting is best effort. A locked snapshot must never abort the task.
    }
}

function Invoke-FfmpegPlan {
    param(
        [Parameter(Mandatory = $true)][string]$FfmpegExe,
        [Parameter(Mandatory = $true)]$Plan,
        [Parameter(Mandatory = $true)]$Item,
        [scriptblock]$OnFileProgress,
        [int]$ThreadLimit = 0,
        [scriptblock]$OnShouldCancel
    )

    $progressArgs = @("-progress", "pipe:1", "-nostats") + @($Plan.Arguments)
    # Put encoder threads immediately before the output path so FFmpeg applies
    # the cap to the output codec rather than merely the input decoder.
    if ($ThreadLimit -gt 0 -and $progressArgs.Count -gt 0) {
        $last = $progressArgs.Count - 1
        $progressArgs = @($progressArgs[0..($last - 1)]) + @('-threads', "$ThreadLimit", $progressArgs[$last])
        $x265Index = [Array]::IndexOf($progressArgs, '-x265-params')
        if ($x265Index -ge 0) {
            $progressArgs[$x265Index + 1] = $progressArgs[$x265Index + 1] -replace 'pools=\d+', "pools=$ThreadLimit" -replace 'frame-threads=\d+', ('frame-threads=' + [Math]::Min(2, $ThreadLimit))
        }
    }
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $FfmpegExe
    $startInfo.Arguments = (($progressArgs | ForEach-Object { ConvertTo-ProcessArgument ($_ -as [string]) }) -join " ")
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    # FFmpeg writes diagnostics to stderr. Capturing it prevents invisible
    # failures in the web engine and lets the user see the actionable reason.
    $startInfo.RedirectStandardError = $true
    $startInfo.CreateNoWindow = $true

    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $startInfo
    [void]$process.Start()
    # Encoding is intentionally kept below normal priority so the launcher and
    # browser remain responsive while FFmpeg uses CPU for a long H.264 job.
    try { $process.PriorityClass = [System.Diagnostics.ProcessPriorityClass]::BelowNormal } catch { }
    $stderrTask = $process.StandardError.ReadToEndAsync()

    $duration = 0.0
    if ($null -ne $Item.DurationSeconds) {
        [double]$duration = $Item.DurationSeconds
    }

    $lastPercent = 0
    while ($true) {
        if ($null -ne $OnShouldCancel -and (& $OnShouldCancel)) {
            try {
                if (-not $process.HasExited) { $process.Kill() }
            }
            catch { }
            $process.WaitForExit()
            # The planned _fixed path is newly allocated, so remove only the partial file created by this cancelled run.
            try {
                if (Test-Path -LiteralPath $Plan.OutputPath -PathType Leaf) {
                    Remove-Item -LiteralPath $Plan.OutputPath -Force -ErrorAction Stop
                }
            }
            catch { }
            return [pscustomobject]@{
                ExitCode = $process.ExitCode
                ErrorText = ""
                Cancelled = $true
            }
        }

        # Keep cancellation responsive even when FFmpeg has not emitted progress.
        $lineTask = $process.StandardOutput.ReadLineAsync()
        while (-not $lineTask.Wait(200)) {
            if ($null -ne $OnShouldCancel -and (& $OnShouldCancel)) {
                try { if (-not $process.HasExited) { $process.Kill() } } catch { }
                $process.WaitForExit()
                return [pscustomobject]@{ ExitCode = $process.ExitCode; ErrorText = ''; Cancelled = $true }
            }
        }
        $line = $lineTask.GetAwaiter().GetResult()
        if ($null -eq $line) {
            break
        }

        if ($line -match "^out_time_(?:us|ms)=(\d+)") {
            if ($duration -gt 0 -and $null -ne $OnFileProgress) {
                $seconds = ([double]$Matches[1]) / 1000000.0
                $percent = [int][Math]::Min(99, [Math]::Floor(($seconds / $duration) * 100))
                if ($percent -gt $lastPercent) {
                    $lastPercent = $percent
                    & $OnFileProgress $percent
                }
            }
        }
    }

    $process.WaitForExit()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    if ($process.ExitCode -eq 0 -and $null -ne $OnFileProgress) { & $OnFileProgress 100 }

    return [pscustomobject]@{
        ExitCode = $process.ExitCode
        ErrorText = $stderr.Trim()
        Cancelled = $false
    }
}

function Invoke-BridgeSubtitlePlan {
    param([string]$FfmpegExe, [string]$FfprobeExe, $Plan, $Item, [int]$Index, [int]$Total)
    $temporary = Join-Path (Split-Path -LiteralPath $Plan.OutputPath) ('.fixmyvid-part-' + [Guid]::NewGuid().ToString('N') + [IO.Path]::GetExtension($Plan.OutputPath))
    $arguments = @($Plan.Arguments)
    $arguments[$arguments.Count - 1] = $temporary
    $temporaryPlan = [pscustomobject]@{ OutputPath = $temporary; Arguments = $arguments }
    try {
        $cancel = { -not [string]::IsNullOrWhiteSpace($BridgeCancelSignalPath) -and (Test-Path -LiteralPath $BridgeCancelSignalPath) }
        if (& $cancel) { throw 'Conversion cancelled by user.' }
        $result = Invoke-FfmpegPlan -FfmpegExe $FfmpegExe -Plan $temporaryPlan -Item $Item -OnShouldCancel $cancel -OnFileProgress {
            param($percent)
            Write-BridgeProgress $Index $Total $Item.FilePath $percent
        }
        if ($result.Cancelled) { throw 'Conversion cancelled by user.' }
        if ($result.ExitCode -ne 0) { throw "Subtitle processing failed: $($result.ErrorText)" }
        if (-not (Test-Path -LiteralPath $temporary) -or (Get-Item -LiteralPath $temporary).Length -eq 0) { throw 'FFmpeg produced no usable subtitle output.' }
        $probe = Invoke-FfprobeJson -FilePath $temporary -FfprobeExe $FfprobeExe
        if (@(Get-PropertyValue -InputObject $probe -Name 'streams' -Default @()).Count -eq 0) { throw 'The subtitle output could not be validated.' }
        [IO.File]::Move($temporary, $Plan.OutputPath)
        return $result
    }
    finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue }
    }
}

function Get-SubtitleTimes($Tool, $File, $Position) {
    $data = & $Tool -v error -select_streams "s:$Position" -show_packets -show_entries packet=pts_time,duration_time -of json -i $File
    if ($LASTEXITCODE -ne 0) { throw 'Could not verify subtitle timestamps.' }
    $packets = @((($data -join "`n") | ConvertFrom-Json).packets)
    if (!$packets.Count) { throw 'Empty subtitle track. No copy published.' }
    return $packets
}

function Assert-SubtitleCopy($Ffprobe, $Ffmpeg, $Item, $OutputFile) {
    $index = 0
    foreach ($position in $Item.PendingTracks.SubtitlePositions) {
        $reviewed = Get-PropertyValue -InputObject $Item.PendingTracks -Name 'Reviewed'
        if ($reviewed -and $reviewed."$position") {
            $before = @(Get-SubtitleTimes $Ffprobe $reviewed."$position" 0)
        } else { $before = @(Get-SubtitleTimes $Ffprobe $Item.FilePath $position) }
        $after = @(Get-SubtitleTimes $Ffprobe $OutputFile $index)
        if ($before.Count -ne $after.Count) { throw 'Subtitle count changed. No copy published.' }
        for ($i = 0; $i -lt $before.Count; $i++) {
            foreach ($key in @('pts_time','duration_time')) {
                if ([math]::Abs([double]$before[$i].$key - [double]$after[$i].$key) -gt 0.04) {
                    throw "Subtitle timing changed at cue $($i+1). No copy published."
                }
            }
        }
        $oldEncoding = [Console]::OutputEncoding
        try {
            [Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
            $lines = & $Ffmpeg -nostdin -v error -i $OutputFile -map "0:s:$index" -c:s copy -f srt -
            if ($LASTEXITCODE -ne 0 -or !$lines -or ($lines -match [char]0xfffd)) {
                throw 'SRT validation found unreadable text. No copy published.'
            }
        } finally { [Console]::OutputEncoding = $oldEncoding }
        $index++
    }
}

function Invoke-ConversionPlans {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][object[]]$Items,
        [Parameter(Mandatory = $true)][string]$RootPath,
        [Parameter(Mandatory = $true)][string]$OutputRoot,
        [Parameter(Mandatory = $true)][string]$FfmpegExe,
        [string]$FfprobeExe,
        [int]$DolbyQuality = 18,
        [System.Collections.Generic.List[string]]$PublishedPaths,
        [bool]$ValidateOutput = $false,
        [int]$ThreadLimit = 0,
        [scriptblock]$OnProgress,
        [scriptblock]$OnLog,
        [scriptblock]$OnShouldCancel
    )

    $plans = New-Object System.Collections.Generic.List[object]
    $reserved = @{}
    foreach ($item in $Items) {
        $plan = New-ConversionPlan -ReservedPaths $reserved -Item $item -RootPath $RootPath -OutputRoot $OutputRoot -FfmpegExe $FfmpegExe -FfprobeExe $FfprobeExe -DolbyQuality $DolbyQuality
        if ($null -ne $plan) {
            $plans.Add([pscustomobject]@{ Item = $item; Plan = $plan })
        }
    }

    $total = $plans.Count
    $index = 0
    $batchStart = Get-Date
    foreach ($entry in $plans) {
        if ($null -ne $OnShouldCancel -and (& $OnShouldCancel)) {
            throw "Conversion cancelled by user."
        }
        $index++
        $item = $entry.Item
        $plan = $entry.Plan
        if ($null -ne $OnProgress) { & $OnProgress $index $total $item.FilePath }
        if ($null -ne $OnLog) { & $OnLog ("Converting [{0}/{1}] {2}" -f $index, $total, $item.RelativePath) }
        if ($null -ne $OnLog) { & $OnLog ("Estimated process: {0}" -f $item.Proceso) }
        if ($index -gt 1 -and $null -ne $OnLog) {
            $elapsed = (Get-Date) - $batchStart
            $averageSeconds = $elapsed.TotalSeconds / ($index - 1)
            $remainingSeconds = $averageSeconds * ($total - $index + 1)
            $eta = [TimeSpan]::FromSeconds([Math]::Max(0, $remainingSeconds))
            & $OnLog ("Approx. global ETA: {0}" -f (Format-TimeSpanShort -TimeSpan $eta))
        }
        elseif ($total -gt 1 -and $null -ne $OnLog) {
            & $OnLog "Approx. global ETA: calculating after the first file."
        }
        if ($null -ne $OnLog) { & $OnLog $plan.Command }

        New-Item -ItemType Directory -Path (Split-Path -Path $plan.OutputPath -Parent) -Force | Out-Null
        $finalOutputPath = $plan.OutputPath
        $extension = [IO.Path]::GetExtension($finalOutputPath)
        $temporaryOutputPath = Join-Path (Split-Path -Path $finalOutputPath -Parent) ("{0}.fixmyvid-part-{1}{2}" -f [IO.Path]::GetFileNameWithoutExtension($finalOutputPath), [Guid]::NewGuid().ToString('N'), $extension)
        $temporaryArguments = @($plan.Arguments)
        $temporaryArguments[$temporaryArguments.Count - 1] = $temporaryOutputPath
        $temporaryPlan = [pscustomobject]@{ Label = $plan.Label; OutputPath = $temporaryOutputPath; Arguments = $temporaryArguments; Command = (New-CommandLine -ExePath $FfmpegExe -Arguments $temporaryArguments) }
        try {
        $ffmpegResult = Invoke-FfmpegPlan -FfmpegExe $FfmpegExe -Plan $temporaryPlan -Item $item -OnFileProgress {
            param($FilePercent)
            if ($null -ne $OnProgress) {
                & $OnProgress $index $total $item.FilePath ([Math]::Min(99, $FilePercent))
            }
        } -ThreadLimit $ThreadLimit -OnShouldCancel $OnShouldCancel
        if ($ffmpegResult.Cancelled) {
            throw "Conversion cancelled by user."
        }
        if ($ffmpegResult.ExitCode -ne 0) {
            $details = if ([string]::IsNullOrWhiteSpace($ffmpegResult.ErrorText)) { "" } else { [Environment]::NewLine + $ffmpegResult.ErrorText }
            throw "ffmpeg failed with code $($ffmpegResult.ExitCode) in $($item.RelativePath)$details"
        }
        # A successful exit code is not enough: interrupted encodes can leave a
        # zero-byte target. Never report that as a successful Fix My Vid output.
        if (-not (Test-Path -LiteralPath $temporaryOutputPath -PathType Leaf) -or (Get-Item -LiteralPath $temporaryOutputPath).Length -le 0) {
            try { if (Test-Path -LiteralPath $temporaryOutputPath -PathType Leaf) { Remove-Item -LiteralPath $temporaryOutputPath -Force -ErrorAction Stop } } catch { }
            throw "Conversion failed: ffmpeg did not create a usable output for $($item.RelativePath)."
        }
        $isSdrOutput = $plan.Type -in @('HDR10_SDR', 'HDR10_SDR_1080', 'HDR10_SDR_HEVC', 'DOVI_SDR')
        $isDolbyConversion = $plan.Type -in @('DOVI_HDR10', 'DOVI_SDR')
        if ($ValidateOutput -or $isSdrOutput -or $isDolbyConversion) {
            if ([string]::IsNullOrWhiteSpace($FfprobeExe)) { throw 'Post-conversion validation needs FFprobe.' }
            $probe = Invoke-FfprobeJson -FilePath $temporaryOutputPath -FfprobeExe $FfprobeExe
            $outputStreams = @(Get-PropertyValue -InputObject $probe -Name 'streams' -Default @())
            if ($outputStreams.Count -eq 0) { throw "Validation failed: the output has no readable streams for $($item.RelativePath)." }
            if ($isSdrOutput) {
                $sdr = @($outputStreams | Where-Object { $_.codec_type -eq 'video' })[0]
                $expectedCodec = if ($plan.Type -in @('HDR10_SDR_HEVC', 'DOVI_SDR')) { 'hevc' } else { 'h264' }
                $expectedPixels = if ($expectedCodec -eq 'hevc') { 'yuv420p10le' } else { 'yuv420p' }
                if ($sdr.codec_name -ne $expectedCodec -or $sdr.pix_fmt -ne $expectedPixels -or $sdr.color_transfer -ne 'bt709' -or $sdr.color_primaries -ne 'bt709' -or $sdr.color_space -ne 'bt709' -or $sdr.color_range -ne 'tv' -or (Test-StreamHasHdr10 -VideoStream $sdr) -or (Test-StreamHasDolbyVision -VideoStream $sdr)) {
                    throw "SDR validation failed: expected $expectedCodec / $expectedPixels BT.709 limited-range video. The partial copy was not published."
                }
            }
            if ($isDolbyConversion) {
                $video = @($outputStreams | Where-Object { $_.codec_type -eq 'video' })[0]
                if ($plan.Type -eq 'DOVI_HDR10' -and (-not (Test-Hdr10HevcVideo $video) -or (Test-StreamHasDolbyVision -VideoStream $video))) {
                    throw 'HDR10 validation failed: expected HEVC 10-bit BT.2020/PQ video without Dolby Vision.'
                }
                $sourceVideo = @(Get-StreamsOfType -Item $item -Type 'video')[0]
                if ($video.width -ne $sourceVideo.width -or $video.height -ne $sourceVideo.height) {
                    throw 'Dolby Vision conversion changed the video dimensions unexpectedly.'
                }
                $sample = Invoke-FfprobeJson -FilePath $temporaryOutputPath -FfprobeExe $FfprobeExe -SampleVideoFrames
                $frames = @(Get-PropertyValue -InputObject $sample -Name 'frames' | Where-Object { $null -ne $_ })
                $dynamicSideData = @($frames | ForEach-Object { Get-PropertyValue -InputObject $_ -Name 'side_data_list' } | Where-Object { $_ -and $_.side_data_type -match 'Dolby Vision|DOVI|HDR10\+|SMPTE2094-40' })
                if ($frames.Count -eq 0 -or $dynamicSideData.Count -gt 0) {
                    throw 'Output validation failed: expected decodable frames without Dolby Vision or HDR10+ metadata.'
                }
            }
            if ($null -ne $OnLog) { & $OnLog ("Validated output: {0}" -f ([IO.Path]::GetFileName($finalOutputPath))) }
        }
        if ($null -ne $OnShouldCancel -and (& $OnShouldCancel)) { throw "Conversion cancelled by user." }
        if ($plan.Srt) { Assert-SubtitleCopy $FfprobeExe $FfmpegExe $item $temporaryOutputPath }
        if ($null -ne $OnShouldCancel -and (& $OnShouldCancel)) { throw "Conversion cancelled by user." }
        [IO.File]::Move($temporaryOutputPath, $finalOutputPath)
        if ($null -ne $PublishedPaths) { $PublishedPaths.Add($finalOutputPath) }
        if ($null -ne $OnProgress) { & $OnProgress $index $total $item.FilePath 100 }
        }
        catch {
            try { if (Test-Path -LiteralPath $temporaryOutputPath -PathType Leaf) { Remove-Item -LiteralPath $temporaryOutputPath -Force -ErrorAction Stop } } catch { }
            throw
        }
    }

    return $total
}

function Get-RecoveryOutputPath {
    param([Parameter(Mandatory = $true)][string]$FilePath)

    $directory = Split-Path -Path $FilePath -Parent
    $baseName = ConvertTo-SafeFileName ([IO.Path]::GetFileNameWithoutExtension($FilePath))
    $candidate = Join-Path -Path $directory -ChildPath ($baseName + '_recovered.mkv')
    $counter = 1
    while (Test-Path -LiteralPath $candidate) {
        $candidate = Join-Path -Path $directory -ChildPath ("{0}_recovered_{1}.mkv" -f $baseName, $counter)
        $counter++
    }
    return $candidate
}

function Get-RecoveryConfidence {
    param([Parameter(Mandatory = $true)][string]$FilePath)

    switch ([IO.Path]::GetExtension($FilePath).ToLowerInvariant()) {
        '.mkv' { return [pscustomobject]@{ Level = 'High'; Explanation = 'MKV is often recoverable when VLC can already read its streams: the new file rebuilds container cues and indexes.' } }
        { $_ -in @('.ts', '.m2ts') } { return [pscustomobject]@{ Level = 'Medium'; Explanation = 'Transport streams can often be remuxed, but damaged packets or a missing ending may remove the final segment.' } }
        { $_ -in @('.mp4', '.m4v', '.mov') } { return [pscustomobject]@{ Level = 'Limited'; Explanation = 'MP4/MOV recovery is limited when the final moov atom was never written. A readable input may still remux successfully.' } }
        default { return [pscustomobject]@{ Level = 'Best effort'; Explanation = 'Recovery depends on whether FFmpeg can still read usable streams from this container.' } }
    }
}

function Test-RecoverySourceStable {
    param([Parameter(Mandatory = $true)][string]$FilePath)

    try {
        $handle = [IO.File]::Open($FilePath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        $handle.Dispose()
    }
    catch {
        throw "The source is currently in use by another program. Pause or finish the download before recovery: $([IO.Path]::GetFileName($FilePath))."
    }

    $firstSize = (Get-Item -LiteralPath $FilePath -ErrorAction Stop).Length
    Start-Sleep -Seconds 1
    $secondSize = (Get-Item -LiteralPath $FilePath -ErrorAction Stop).Length
    if ($firstSize -ne $secondSize) {
        throw "The source is still changing. Pause or finish the download before recovery: $([IO.Path]::GetFileName($FilePath))."
    }
    return $secondSize
}

function Invoke-RecoveryPlans {
    param(
        [Parameter(Mandatory = $true)][string[]]$FilePaths,
        [Parameter(Mandatory = $true)][string]$FfmpegExe,
        [Parameter(Mandatory = $true)][string]$FfprobeExe,
        [scriptblock]$OnProgress,
        [scriptblock]$OnShouldCancel
    )

    $recovered = New-Object System.Collections.Generic.List[object]
    $total = $FilePaths.Count
    for ($index = 0; $index -lt $total; $index++) {
        if ($null -ne $OnShouldCancel -and (& $OnShouldCancel)) { throw 'Recovery cancelled by user.' }
        $sourcePath = $FilePaths[$index]
        $sourceSize = Test-RecoverySourceStable -FilePath $sourcePath
        $confidence = Get-RecoveryConfidence -FilePath $sourcePath
        $outputPath = Get-RecoveryOutputPath -FilePath $sourcePath
        $temporaryPath = Join-Path (Split-Path -Path $outputPath -Parent) ("{0}.fixmyvid-part-{1}.mkv" -f [IO.Path]::GetFileNameWithoutExtension($outputPath), [Guid]::NewGuid().ToString('N'))
        $durationSeconds = 0.0
        try {
            $sourceProbe = Invoke-FfprobeJson -FilePath $sourcePath -FfprobeExe $FfprobeExe
            $sourceDuration = Get-PropertyValue -InputObject (Get-PropertyValue -InputObject $sourceProbe -Name 'format' -Default ([pscustomobject]@{})) -Name 'duration'
            if ($null -ne $sourceDuration -and "$sourceDuration" -match '^\d+(\.\d+)?$') { $durationSeconds = [double]$sourceDuration }
        }
        catch { }

        $item = [pscustomobject]@{ FilePath = $sourcePath; RelativePath = [IO.Path]::GetFileName($sourcePath); DurationSeconds = $durationSeconds }
        $arguments = @('-hide_banner', '-fflags', '+genpts', '-err_detect', 'ignore_err', '-i', $sourcePath, '-map', '0', '-c', 'copy', '-map_metadata', '0', $temporaryPath)
        $plan = [pscustomobject]@{ OutputPath = $temporaryPath; Arguments = $arguments; Command = (New-CommandLine -ExePath $FfmpegExe -Arguments $arguments) }
        if ($null -ne $OnProgress) { & $OnProgress ($index + 1) $total $sourcePath 0 }
        try {
            $result = Invoke-FfmpegPlan -FfmpegExe $FfmpegExe -Plan $plan -Item $item -OnFileProgress {
                param($percent)
                if ($null -ne $OnProgress) { & $OnProgress ($index + 1) $total $sourcePath $percent }
            } -OnShouldCancel $OnShouldCancel
            if ($result.Cancelled) { throw 'Recovery cancelled by user.' }
            if (-not (Test-Path -LiteralPath $temporaryPath -PathType Leaf) -or (Get-Item -LiteralPath $temporaryPath).Length -le 0) {
                throw "FFmpeg could not create a usable recovered file for $([IO.Path]::GetFileName($sourcePath))."
            }
            if ((Get-Item -LiteralPath $sourcePath -ErrorAction Stop).Length -ne $sourceSize) {
                throw "The source changed while recovery was running. The temporary recovery output was discarded: $([IO.Path]::GetFileName($sourcePath))."
            }
            $outputProbe = Invoke-FfprobeJson -FilePath $temporaryPath -FfprobeExe $FfprobeExe
            $streams = @(Get-PropertyValue -InputObject $outputProbe -Name 'streams' -Default @())
            if ($streams.Count -eq 0) { throw "Validation failed: the recovered file has no readable media streams for $([IO.Path]::GetFileName($sourcePath))." }
            Move-Item -LiteralPath $temporaryPath -Destination $outputPath -ErrorAction Stop
            $warning = if ($result.ExitCode -ne 0) { 'FFmpeg reported damaged input, but the recovered output passed stream validation. The final damaged segment may be missing.' } else { '' }
            $recovered.Add([pscustomobject]@{ SourcePath = $sourcePath; OutputPath = $outputPath; Confidence = $confidence.Level; Explanation = $confidence.Explanation; Warning = $warning })
        }
        catch {
            try { if (Test-Path -LiteralPath $temporaryPath -PathType Leaf) { Remove-Item -LiteralPath $temporaryPath -Force -ErrorAction Stop } } catch { }
            throw
        }
    }
    return $recovered.ToArray()
}

function Add-GuiLog {
    param(
        [Parameter(Mandatory = $true)]$TextBox,
        [Parameter(Mandatory = $true)][string]$Message
    )

    $TextBox.AppendText(("[{0}] {1}{2}" -f (Get-Date -Format "HH:mm:ss"), $Message, [Environment]::NewLine))
}

function Set-GridRowStyle {
    param(
        [Parameter(Mandatory = $true)]$Row,
        [Parameter(Mandatory = $true)][string]$Status
    )

    switch ($Status) {
        "OK" { $Row.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(20, 83, 45) }
        "REVISAR" { $Row.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(92, 72, 28) }
        "REMUX" { $Row.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(30, 64, 105) }
        "AUDIO" { $Row.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(111, 78, 38) }
        "SUBS" { $Row.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(111, 78, 38) }
        "AUDIO_SUBS" { $Row.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(111, 78, 38) }
        "VIDEO" { $Row.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(127, 29, 29) }
        "ERROR" { $Row.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(88, 28, 28) }
    }
    $Row.DefaultCellStyle.ForeColor = [System.Drawing.Color]::FromArgb(241, 245, 249)
    $Row.DefaultCellStyle.SelectionBackColor = [System.Drawing.Color]::FromArgb(59, 130, 246)
    $Row.DefaultCellStyle.SelectionForeColor = [System.Drawing.Color]::White
}

function Get-DisplayStatus {
    param([Parameter(Mandatory = $true)][string]$Status)

    switch ($Status) {
        "REVISAR" { return "REVIEW" }
        default { return $Status }
    }
}

function Show-OpenSubtitlesApiKeyDialog {
    param(
        [Parameter(Mandatory = $true)]$Owner,
        [string]$CurrentApiKey
    )

    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = "OpenSubtitles API key"
    $dialog.StartPosition = "CenterParent"
    $dialog.Width = 520
    $dialog.Height = 180
    $dialog.MinimizeBox = $false
    $dialog.MaximizeBox = $false
    $dialog.FormBorderStyle = "FixedDialog"
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(15, 23, 42)
    $dialog.ForeColor = [System.Drawing.Color]::FromArgb(226, 232, 240)

    $label = New-Object System.Windows.Forms.Label
    $label.Left = 14
    $label.Top = 14
    $label.Width = 475
    $label.Height = 36
    $label.Text = "Enter your OpenSubtitles API key. It is encrypted for the current Windows user and is never written next to the executable."
    $label.ForeColor = [System.Drawing.Color]::FromArgb(226, 232, 240)

    $input = New-Object System.Windows.Forms.TextBox
    $input.Left = 14
    $input.Top = 60
    $input.Width = 475
    $input.UseSystemPasswordChar = $true
    $input.Text = $CurrentApiKey
    $input.BackColor = [System.Drawing.Color]::FromArgb(30, 41, 59)
    $input.ForeColor = [System.Drawing.Color]::FromArgb(226, 232, 240)

    $save = New-Object System.Windows.Forms.Button
    $save.Text = "Save"
    $save.Left = 324
    $save.Top = 98
    $save.Width = 80
    $save.DialogResult = [System.Windows.Forms.DialogResult]::OK

    $clear = New-Object System.Windows.Forms.Button
    $clear.Text = "Clear"
    $clear.Left = 409
    $clear.Top = 98
    $clear.Width = 80
    $clear.DialogResult = [System.Windows.Forms.DialogResult]::Retry

    foreach ($button in @($save, $clear)) {
        $button.FlatStyle = "Flat"
        $button.BackColor = [System.Drawing.Color]::FromArgb(30, 41, 59)
        $button.ForeColor = [System.Drawing.Color]::FromArgb(226, 232, 240)
        $button.FlatAppearance.BorderColor = [System.Drawing.Color]::FromArgb(71, 85, 105)
    }

    $dialog.AcceptButton = $save
    $dialog.Controls.AddRange(@($label, $input, $save, $clear))
    $result = $dialog.ShowDialog($Owner)
    if ($result -eq [System.Windows.Forms.DialogResult]::OK) { return $input.Text.Trim() }
    if ($result -eq [System.Windows.Forms.DialogResult]::Retry) { return "" }
    return $null
}

function Show-OpenSubtitlesSearchDialog {
    param(
        [Parameter(Mandatory = $true)]$Owner,
        [Parameter(Mandatory = $true)]$Item,
        [Parameter(Mandatory = $true)][string]$ApiKey
    )

    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = "Find subtitles - $($Item.FileName)"
    $dialog.StartPosition = "CenterParent"
    $dialog.Width = 960
    $dialog.Height = 600
    $dialog.MinimumSize = New-Object System.Drawing.Size(780, 480)
    $dialog.Font = New-Object System.Drawing.Font("Segoe UI", 9)
    $darkBg = [System.Drawing.Color]::FromArgb(15, 23, 42)
    $panelBg = [System.Drawing.Color]::FromArgb(30, 41, 59)
    $textMain = [System.Drawing.Color]::FromArgb(226, 232, 240)
    $border = [System.Drawing.Color]::FromArgb(71, 85, 105)
    $dialog.BackColor = $darkBg
    $dialog.ForeColor = $textMain

    $label = New-Object System.Windows.Forms.Label
    $label.Left = 12
    $label.Top = 14
    $label.Width = 600
    $label.Text = "Search OpenSubtitles. Hash matches are ranked first; review the release before downloading."
    $label.ForeColor = $textMain

    $comboLanguage = New-Object System.Windows.Forms.ComboBox
    $comboLanguage.Left = 620
    $comboLanguage.Top = 10
    $comboLanguage.Width = 145
    $comboLanguage.DropDownStyle = "DropDownList"
    $comboLanguage.BackColor = $panelBg
    $comboLanguage.ForeColor = $textMain
    foreach ($languageName in @("Spanish (es)", "English (en)", "French (fr)", "German (de)", "Italian (it)", "Portuguese (pt)")) {
        [void]$comboLanguage.Items.Add($languageName)
    }
    $comboLanguage.SelectedIndex = 1

    $btnSearch = New-Object System.Windows.Forms.Button
    $btnSearch.Left = 774
    $btnSearch.Top = 9
    $btnSearch.Width = 160
    $btnSearch.Text = "Search"

    $grid = New-Object System.Windows.Forms.DataGridView
    $grid.Left = 12
    $grid.Top = 44
    $grid.Width = 922
    $grid.Height = 385
    $grid.Anchor = "Top,Bottom,Left,Right"
    $grid.AllowUserToAddRows = $false
    $grid.AllowUserToDeleteRows = $false
    $grid.AllowUserToResizeRows = $false
    $grid.ReadOnly = $true
    $grid.SelectionMode = "FullRowSelect"
    $grid.MultiSelect = $false
    $grid.RowHeadersVisible = $false
    $grid.AutoSizeColumnsMode = "Fill"
    $grid.BackgroundColor = $darkBg
    $grid.BorderStyle = "None"
    $grid.EnableHeadersVisualStyles = $false
    $grid.ColumnHeadersDefaultCellStyle.BackColor = $panelBg
    $grid.ColumnHeadersDefaultCellStyle.ForeColor = $textMain
    $grid.DefaultCellStyle.BackColor = $panelBg
    $grid.DefaultCellStyle.ForeColor = $textMain
    $grid.DefaultCellStyle.SelectionBackColor = [System.Drawing.Color]::FromArgb(37, 99, 235)
    $grid.DefaultCellStyle.SelectionForeColor = [System.Drawing.Color]::White
    $grid.GridColor = $border
    [void]$grid.Columns.Add("Match", "Match")
    [void]$grid.Columns.Add("Language", "Language")
    [void]$grid.Columns.Add("Release", "Release")
    [void]$grid.Columns.Add("Rating", "Rating")
    [void]$grid.Columns.Add("Downloads", "Downloads")
    [void]$grid.Columns.Add("Flags", "Flags")
    $grid.Columns["Match"].FillWeight = 12
    $grid.Columns["Language"].FillWeight = 10
    $grid.Columns["Release"].FillWeight = 44
    $grid.Columns["Rating"].FillWeight = 10
    $grid.Columns["Downloads"].FillWeight = 12
    $grid.Columns["Flags"].FillWeight = 12

    $chkRemoveBitmap = New-Object System.Windows.Forms.CheckBox
    $chkRemoveBitmap.Left = 12
    $chkRemoveBitmap.Top = 442
    $chkRemoveBitmap.Width = 280
    $chkRemoveBitmap.Text = "When embedding, remove PGS/VobSub"

    $chkRemoveAll = New-Object System.Windows.Forms.CheckBox
    $chkRemoveAll.Left = 305
    $chkRemoveAll.Top = 442
    $chkRemoveAll.Width = 265
    $chkRemoveAll.Text = "When embedding, replace all subtitles"

    $status = New-Object System.Windows.Forms.Label
    $status.Left = 12
    $status.Top = 470
    $status.Width = 560
    $status.Height = 36
    $status.Text = "Choose a result. Downloading does not alter the original video."
    $status.ForeColor = $textMain

    $btnExternal = New-Object System.Windows.Forms.Button
    $btnExternal.Left = 574
    $btnExternal.Top = 455
    $btnExternal.Width = 130
    $btnExternal.Height = 30
    $btnExternal.Text = "Save external SRT"

    $btnEmbed = New-Object System.Windows.Forms.Button
    $btnEmbed.Left = 712
    $btnEmbed.Top = 455
    $btnEmbed.Width = 145
    $btnEmbed.Height = 30
    $btnEmbed.Text = "Embed in _fixed"

    $btnCancelDialog = New-Object System.Windows.Forms.Button
    $btnCancelDialog.Left = 864
    $btnCancelDialog.Top = 455
    $btnCancelDialog.Width = 70
    $btnCancelDialog.Height = 30
    $btnCancelDialog.Text = "Cancel"

    foreach ($button in @($btnSearch, $btnExternal, $btnEmbed, $btnCancelDialog)) {
        $button.FlatStyle = "Flat"
        $button.BackColor = $panelBg
        $button.ForeColor = $textMain
        $button.FlatAppearance.BorderColor = $border
    }
    $btnEmbed.BackColor = [System.Drawing.Color]::FromArgb(14, 116, 144)
    foreach ($checkBox in @($chkRemoveBitmap, $chkRemoveAll)) {
        $checkBox.BackColor = $darkBg
        $checkBox.ForeColor = $textMain
    }

    $dialog.Controls.AddRange(@($label, $comboLanguage, $btnSearch, $grid, $chkRemoveBitmap, $chkRemoveAll, $status, $btnExternal, $btnEmbed, $btnCancelDialog))

    $getLanguageCode = {
        return (($comboLanguage.SelectedItem -as [string]) -replace '^.*\(', '' -replace '\)$', '')
    }
    $search = {
        try {
            $grid.Rows.Clear()
            $btnSearch.Enabled = $false
            $status.Text = "Searching OpenSubtitles..."
            [System.Windows.Forms.Application]::DoEvents()
            $language = & $getLanguageCode
            $results = @(Get-OpenSubtitlesResults -ApiKey $ApiKey -FilePath $Item.FilePath -Language $language)
            foreach ($result in $results) {
                $match = if ($result.HashMatch) { "Hash match" } else { "Title match" }
                $flags = @()
                if ($result.Forced) { $flags += "Forced" }
                if ($result.HearingImpaired) { $flags += "SDH" }
                $row = $grid.Rows.Add($match, $result.Language, $result.Release, $result.Rating, $result.Downloads, ($flags -join ", "))
                $grid.Rows[$row].Tag = $result
            }
            $status.Text = if ($results.Count -gt 0) { "$($results.Count) SRT result(s) found." } else { "No SRT results found for this language." }
        }
        catch {
            $status.Text = "Search failed: $($_.Exception.Message)"
        }
        finally {
            $btnSearch.Enabled = $true
        }
    }
    $chooseAction = {
        param([string]$Mode)
        if ($grid.SelectedRows.Count -eq 0 -or $null -eq $grid.SelectedRows[0].Tag) {
            $status.Text = "Select one subtitle result first."
            return
        }
        $dialog.Tag = [pscustomobject]@{
            Result = $grid.SelectedRows[0].Tag
            Language = (& $getLanguageCode)
            Mode = $Mode
            RemoveBitmapSubtitles = [bool]$chkRemoveBitmap.Checked
            RemoveAllSubtitles = [bool]$chkRemoveAll.Checked
        }
        $dialog.Close()
    }
    $chkRemoveAll.Add_CheckedChanged({ if ($chkRemoveAll.Checked) { $chkRemoveBitmap.Checked = $false; $chkRemoveBitmap.Enabled = $false } else { $chkRemoveBitmap.Enabled = $true } })
    $btnSearch.Add_Click({ & $search })
    $btnExternal.Add_Click({ & $chooseAction "External" })
    $btnEmbed.Add_Click({ & $chooseAction "Embed" })
    $btnCancelDialog.Add_Click({ $dialog.Close() })

    & $search
    [void]$dialog.ShowDialog($Owner)
    return $dialog.Tag
}

function Show-ProviderApiKeyDialog {
    param(
        [Parameter(Mandatory = $true)]$Owner,
        [Parameter(Mandatory = $true)][string]$ProviderName,
        [string]$CurrentApiKey,
        [Parameter(Mandatory = $true)][string]$Instructions
    )

    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = "$ProviderName API key"; $dialog.StartPosition = 'CenterParent'
    $dialog.Size = New-Object System.Drawing.Size(560, 205); $dialog.MinimumSize = $dialog.Size; $dialog.MaximumSize = $dialog.Size
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(15, 23, 42); $dialog.ForeColor = [System.Drawing.Color]::FromArgb(226, 232, 240)
    $label = New-Object System.Windows.Forms.Label
    $label.Left = 14; $label.Top = 14; $label.Width = 520; $label.Height = 46; $label.Text = $Instructions; $label.ForeColor = [System.Drawing.Color]::FromArgb(226, 232, 240)
    $input = New-Object System.Windows.Forms.TextBox
    $input.Left = 14; $input.Top = 72; $input.Width = 520; $input.UseSystemPasswordChar = $true; $input.Text = $CurrentApiKey
    $save = New-Object System.Windows.Forms.Button
    $save.Text = 'Save'; $save.Left = 360; $save.Top = 125; $save.Width = 82; $save.DialogResult = [System.Windows.Forms.DialogResult]::OK
    $clear = New-Object System.Windows.Forms.Button
    $clear.Text = 'Clear'; $clear.Left = 270; $clear.Top = 125; $clear.Width = 82
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = 'Cancel'; $cancel.Left = 452; $cancel.Top = 125; $cancel.Width = 82; $cancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($button in @($save, $clear, $cancel)) { $button.FlatStyle = 'Flat'; $button.BackColor = [System.Drawing.Color]::FromArgb(30, 41, 59); $button.ForeColor = [System.Drawing.Color]::White }
    $clear.Add_Click({ $input.Clear() })
    $dialog.AcceptButton = $save; $dialog.CancelButton = $cancel; $dialog.Controls.AddRange(@($label, $input, $save, $clear, $cancel))
    if ($dialog.ShowDialog($Owner) -ne [System.Windows.Forms.DialogResult]::OK) { return $null }
    return $input.Text.Trim()
}

function Show-TheTvdbCredentialsDialog {
    param(
        [Parameter(Mandatory = $true)]$Owner,
        [string]$CurrentApiKey,
        [string]$CurrentSubscriberPin
    )

    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = 'TheTVDB credentials'; $dialog.StartPosition = 'CenterParent'
    $dialog.Size = New-Object System.Drawing.Size(560, 280); $dialog.MinimumSize = $dialog.Size; $dialog.MaximumSize = $dialog.Size
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(15, 23, 42); $dialog.ForeColor = [System.Drawing.Color]::FromArgb(226, 232, 240)
    $instructions = New-Object System.Windows.Forms.Label
    $instructions.Left = 14; $instructions.Top = 14; $instructions.Width = 520; $instructions.Height = 48
    $instructions.Text = 'TheTVDB v4 uses a developer/project API key. If your access includes a subscriber PIN, enter it too. Both values are encrypted for this Windows user.'
    $keyLabel = New-Object System.Windows.Forms.Label
    $keyLabel.Left = 14; $keyLabel.Top = 72; $keyLabel.Width = 520; $keyLabel.Text = 'Project API key'
    $keyInput = New-Object System.Windows.Forms.TextBox
    $keyInput.Left = 14; $keyInput.Top = 93; $keyInput.Width = 520; $keyInput.UseSystemPasswordChar = $true; $keyInput.Text = $CurrentApiKey
    $pinLabel = New-Object System.Windows.Forms.Label
    $pinLabel.Left = 14; $pinLabel.Top = 125; $pinLabel.Width = 520; $pinLabel.Text = 'Subscriber PIN (optional)'
    $pinInput = New-Object System.Windows.Forms.TextBox
    $pinInput.Left = 14; $pinInput.Top = 146; $pinInput.Width = 520; $pinInput.UseSystemPasswordChar = $true; $pinInput.Text = $CurrentSubscriberPin
    $save = New-Object System.Windows.Forms.Button
    $save.Text = 'Save'; $save.Left = 360; $save.Top = 195; $save.Width = 82; $save.DialogResult = [System.Windows.Forms.DialogResult]::OK
    $clear = New-Object System.Windows.Forms.Button
    $clear.Text = 'Clear'; $clear.Left = 270; $clear.Top = 195; $clear.Width = 82
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = 'Cancel'; $cancel.Left = 452; $cancel.Top = 195; $cancel.Width = 82; $cancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($control in @($instructions, $keyLabel, $pinLabel)) { $control.ForeColor = [System.Drawing.Color]::FromArgb(226, 232, 240) }
    foreach ($button in @($save, $clear, $cancel)) { $button.FlatStyle = 'Flat'; $button.BackColor = [System.Drawing.Color]::FromArgb(30, 41, 59); $button.ForeColor = [System.Drawing.Color]::White }
    $clear.Add_Click({ $keyInput.Clear(); $pinInput.Clear() })
    $dialog.AcceptButton = $save; $dialog.CancelButton = $cancel
    $dialog.Controls.AddRange(@($instructions, $keyLabel, $keyInput, $pinLabel, $pinInput, $save, $clear, $cancel))
    if ($dialog.ShowDialog($Owner) -ne [System.Windows.Forms.DialogResult]::OK) { return $null }
    return [pscustomobject]@{ ApiKey = $keyInput.Text.Trim(); SubscriberPin = $pinInput.Text.Trim() }
}

function Show-RenameProviderDialog {
    param([Parameter(Mandatory = $true)][System.Windows.Forms.IWin32Window]$Owner)

    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = 'Choose rename source'; $dialog.StartPosition = 'CenterParent'
    $dialog.Size = New-Object System.Drawing.Size(480, 290); $dialog.MinimumSize = $dialog.Size; $dialog.MaximumSize = $dialog.Size
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(17, 24, 39); $dialog.ForeColor = [System.Drawing.Color]::White
    $label = New-Object System.Windows.Forms.Label
    $label.Left = 16; $label.Top = 16; $label.Width = 430; $label.Height = 52
    $label.Text = 'Choose where episode names come from. TVmaze is key-free. TMDb and OMDb use your own key; TheTVDB uses a project key and optional subscriber PIN.'
    $label.ForeColor = [System.Drawing.Color]::Gainsboro
    $combo = New-Object System.Windows.Forms.ComboBox
    $combo.Left = 16; $combo.Top = 84; $combo.Width = 430; $combo.DropDownStyle = 'DropDownList'
    [void]$combo.Items.Add('TVmaze (online episode titles)')
    [void]$combo.Items.Add('TMDb (your personal API key; Spanish titles)')
    [void]$combo.Items.Add('TheTVDB (project key + optional PIN; episode metadata)')
    [void]$combo.Items.Add('OMDb (your personal API key; IMDb-based episode metadata)')
    [void]$combo.Items.Add('Manual (offline standard names)')
    $combo.SelectedIndex = 0
    $use = New-Object System.Windows.Forms.Button
    $use.Text = 'Continue'; $use.Left = 266; $use.Top = 195; $use.Width = 90; $use.DialogResult = [System.Windows.Forms.DialogResult]::OK
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = 'Cancel'; $cancel.Left = 366; $cancel.Top = 195; $cancel.Width = 80; $cancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($button in @($use, $cancel)) { $button.FlatStyle = 'Flat'; $button.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $button.ForeColor = [System.Drawing.Color]::White }
    $dialog.AcceptButton = $use; $dialog.CancelButton = $cancel; $dialog.Controls.AddRange(@($label, $combo, $use, $cancel))
    if ($dialog.ShowDialog($Owner) -ne [System.Windows.Forms.DialogResult]::OK) { return $null }
    if ($combo.SelectedIndex -eq 0) { return 'TVmaze' }
    if ($combo.SelectedIndex -eq 1) { return 'TMDb' }
    if ($combo.SelectedIndex -eq 2) { return 'TheTVDB' }
    if ($combo.SelectedIndex -eq 3) { return 'OMDb' }
    return 'Manual'
}

function Show-ManualRenameOptionsDialog {
    param(
        [Parameter(Mandatory = $true)][System.Windows.Forms.IWin32Window]$Owner,
        [string]$InitialSeriesName
    )

    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = 'Manual series naming'; $dialog.StartPosition = 'CenterParent'
    $dialog.Size = New-Object System.Drawing.Size(540, 270); $dialog.MinimumSize = $dialog.Size; $dialog.MaximumSize = $dialog.Size
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(17, 24, 39); $dialog.ForeColor = [System.Drawing.Color]::White
    $label = New-Object System.Windows.Forms.Label
    $label.Left = 16; $label.Top = 16; $label.Width = 495; $label.Height = 34
    $label.Text = 'Enter the series name. Episode numbers and, if selected, titles are read and cleaned from each filename.'
    $label.ForeColor = [System.Drawing.Color]::Gainsboro
    $nameLabel = New-Object System.Windows.Forms.Label
    $nameLabel.Text = 'Series name:'; $nameLabel.Left = 16; $nameLabel.Top = 62; $nameLabel.Width = 100; $nameLabel.ForeColor = [System.Drawing.Color]::White
    $name = New-Object System.Windows.Forms.TextBox
    $name.Left = 120; $name.Top = 58; $name.Width = 390; $name.Text = $InitialSeriesName
    $formatLabel = New-Object System.Windows.Forms.Label
    $formatLabel.Text = 'Format:'; $formatLabel.Left = 16; $formatLabel.Top = 102; $formatLabel.Width = 100; $formatLabel.ForeColor = [System.Drawing.Color]::White
    $format = New-Object System.Windows.Forms.ComboBox
    $format.Left = 120; $format.Top = 98; $format.Width = 390; $format.DropDownStyle = 'DropDownList'
    [void]$format.Items.Add('Series - S01E01 - Title detected from filename')
    [void]$format.Items.Add('Series - S01E01')
    [void]$format.Items.Add('Series - S01E01 - Episode 1')
    $format.SelectedIndex = 0
    $preview = New-Object System.Windows.Forms.Label
    $preview.Left = 16; $preview.Top = 142; $preview.Width = 495; $preview.Height = 28; $preview.Text = 'Example: Series - S01E01 - Episode title.mkv'; $preview.ForeColor = [System.Drawing.Color]::Gainsboro
    $updatePreview = {
        if ($format.SelectedIndex -eq 2) { $preview.Text = 'Example: Series - S01E01 - Episode 1.mkv' }
        elseif ($format.SelectedIndex -eq 1) { $preview.Text = 'Example: Series - S01E01.mkv' }
        else { $preview.Text = 'Example: Series - S01E01 - Episode title.mkv' }
    }
    $format.Add_SelectedIndexChanged({ & $updatePreview })
    $use = New-Object System.Windows.Forms.Button
    $use.Text = 'Preview names'; $use.Left = 310; $use.Top = 195; $use.Width = 110; $use.DialogResult = [System.Windows.Forms.DialogResult]::OK
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = 'Cancel'; $cancel.Left = 430; $cancel.Top = 195; $cancel.Width = 80; $cancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($button in @($use, $cancel)) { $button.FlatStyle = 'Flat'; $button.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $button.ForeColor = [System.Drawing.Color]::White }
    $dialog.AcceptButton = $use; $dialog.CancelButton = $cancel; $dialog.Controls.AddRange(@($label, $nameLabel, $name, $formatLabel, $format, $preview, $use, $cancel))
    if ($dialog.ShowDialog($Owner) -ne [System.Windows.Forms.DialogResult]::OK) { return $null }
    $seriesName = $name.Text.Trim()
    if ([string]::IsNullOrWhiteSpace($seriesName)) {
        [System.Windows.Forms.MessageBox]::Show($dialog, 'Enter a series name.', 'Manual series naming', 'OK', 'Warning') | Out-Null
        return $null
    }
    $selectedFormat = if ($format.SelectedIndex -eq 2) { 'NumberAndGenericTitle' } elseif ($format.SelectedIndex -eq 1) { 'NumberOnly' } else { 'NumberAndFileTitle' }
    return [pscustomobject]@{ SeriesName = $seriesName; Format = $selectedFormat }
}

function Show-TVmazeSeriesSearchDialog {
    param(
        [Parameter(Mandatory = $true)][System.Windows.Forms.IWin32Window]$Owner,
        [Parameter(Mandatory = $true)][string]$InitialQuery,
        [string]$Provider = 'TVmaze',
        [string]$ApiKey = '',
        [string]$TheTvdbSubscriberPin = ''
    )

    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = "Find series on $Provider"
    $dialog.StartPosition = 'CenterParent'
    $dialog.Size = New-Object System.Drawing.Size(760, 510)
    $dialog.MinimumSize = $dialog.Size; $dialog.MaximumSize = $dialog.Size
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(17, 24, 39); $dialog.ForeColor = [System.Drawing.Color]::White
    $label = New-Object System.Windows.Forms.Label
    $label.Left = 12; $label.Top = 12; $label.Width = 720; $label.Height = 38
    $label.Text = switch ($Provider) {
        'TMDb' { 'Search TMDb for the series. Episode names are requested in Spanish when available.' }
        'TheTVDB' { 'Search TheTVDB for the series. It uses your configured project key and optional subscriber PIN; names depend on availability.' }
        'OMDb' { 'Search OMDb (IMDb-based) for the series. Episode names are normally original/English.' }
        default { 'Search TVmaze for the series. Episode names are usually original/English. TVmaze metadata is licensed CC BY-SA.' }
    }
    $label.ForeColor = [System.Drawing.Color]::Gainsboro
    $query = New-Object System.Windows.Forms.TextBox
    $query.Left = 12; $query.Top = 57; $query.Width = 560; $query.Text = $InitialQuery
    $search = New-Object System.Windows.Forms.Button
    $search.Text = 'Search'; $search.Left = 582; $search.Top = 55; $search.Width = 75
    $grid = New-Object System.Windows.Forms.DataGridView
    $grid.Left = 12; $grid.Top = 95; $grid.Width = 720; $grid.Height = 315
    $grid.AllowUserToAddRows = $false; $grid.AllowUserToDeleteRows = $false; $grid.ReadOnly = $true; $grid.MultiSelect = $false
    $grid.SelectionMode = 'FullRowSelect'; $grid.RowHeadersVisible = $false; $grid.AutoSizeColumnsMode = 'Fill'
    $grid.BackgroundColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $grid.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $grid.DefaultCellStyle.ForeColor = [System.Drawing.Color]::White
    $grid.ColumnHeadersDefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(55, 65, 81); $grid.ColumnHeadersDefaultCellStyle.ForeColor = [System.Drawing.Color]::White
    [void]$grid.Columns.Add('Series', 'Series'); [void]$grid.Columns.Add('Year', 'Year'); [void]$grid.Columns.Add('Country', 'Country')
    $status = New-Object System.Windows.Forms.Label
    $status.Left = 12; $status.Top = 420; $status.Width = 450; $status.Height = 24; $status.ForeColor = [System.Drawing.Color]::Gainsboro
    $select = New-Object System.Windows.Forms.Button
    $select.Text = 'Use selected'; $select.Left = 540; $select.Top = 440; $select.Width = 105; $select.Enabled = $false
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = 'Cancel'; $cancel.Left = 655; $cancel.Top = 440; $cancel.Width = 77; $cancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($button in @($search, $select, $cancel)) { $button.FlatStyle = 'Flat'; $button.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $button.ForeColor = [System.Drawing.Color]::White }
    $dialog.Controls.AddRange(@($label, $query, $search, $grid, $status, $select, $cancel))

    $runSearch = {
        try {
            if ([string]::IsNullOrWhiteSpace($query.Text)) { return }
            $search.Enabled = $false; $select.Enabled = $false; $status.Text = "Searching $Provider..."; $grid.Rows.Clear(); [System.Windows.Forms.Application]::DoEvents()
            $results = switch ($Provider) {
                'TMDb' { @(Invoke-TmdbShowSearch -Query $query.Text.Trim() -ApiKey $ApiKey); break }
                'TheTVDB' { @(Invoke-TheTvdbShowSearch -Query $query.Text.Trim() -ApiKey $ApiKey -SubscriberPin $TheTvdbSubscriberPin); break }
                'OMDb' { @(Invoke-OmdbShowSearch -Query $query.Text.Trim() -ApiKey $ApiKey); break }
                default { @(Invoke-TVmazeShowSearch -Query $query.Text.Trim()) }
            }
            foreach ($result in $results) {
                $show = if ($Provider -in @('TMDb', 'TheTVDB', 'OMDb')) { $result } else { Get-PropertyValue -InputObject $result -Name 'show' }
                if ($null -eq $show) { continue }
                $premiered = if ($Provider -in @('TMDb', 'TheTVDB', 'OMDb')) { (Get-PropertyValue -InputObject $show -Name 'year' -Default '') -as [string] } else { (Get-PropertyValue -InputObject $show -Name 'premiered' -Default '') -as [string] }
                $year = if ($premiered -match '^\d{4}') { $premiered.Substring(0, 4) } else { '' }
                $network = Get-PropertyValue -InputObject $show -Name 'network'
                $country = Get-PropertyValue -InputObject $network -Name 'country'
                $countryName = if ($Provider -in @('TMDb', 'TheTVDB', 'OMDb')) { (Get-PropertyValue -InputObject $show -Name 'country' -Default '') -as [string] } else { (Get-PropertyValue -InputObject $country -Name 'name' -Default '') -as [string] }
                $rowIndex = $grid.Rows.Add((Get-PropertyValue -InputObject $show -Name 'name' -Default ''), $year, $countryName)
                $grid.Rows[$rowIndex].Tag = $show
            }
            $status.Text = if ($grid.Rows.Count -gt 0) { "$($grid.Rows.Count) result(s). Select the correct series." } else { "No $Provider results. Close this window to use manual naming." }
        }
        catch { $status.Text = "$Provider search failed: $($_.Exception.Message) Close this window to use manual naming." }
        finally { $search.Enabled = $true }
    }
    $grid.Add_SelectionChanged({ $select.Enabled = ($grid.SelectedRows.Count -eq 1 -and $null -ne $grid.SelectedRows[0].Tag) })
    $search.Add_Click({ & $runSearch })
    $query.Add_KeyDown({ param($sender, $eventArgs); if ($eventArgs.KeyCode -eq [System.Windows.Forms.Keys]::Enter) { & $runSearch; $eventArgs.SuppressKeyPress = $true } })
    $select.Add_Click({ if ($grid.SelectedRows.Count -eq 1) { $dialog.Tag = $grid.SelectedRows[0].Tag; $dialog.DialogResult = [System.Windows.Forms.DialogResult]::OK; $dialog.Close() } })
    & $runSearch
    [void]$dialog.ShowDialog($Owner)
    return $dialog.Tag
}

function Show-TVmazeRenamePreviewDialog {
    param(
        [Parameter(Mandatory = $true)][System.Windows.Forms.IWin32Window]$Owner,
        [Parameter(Mandatory = $true)][object[]]$Entries,
        [Parameter(Mandatory = $true)][string]$SeriesName,
        [string]$SourceLabel = 'TVmaze metadata: CC BY-SA.'
    )

    $ready = @($Entries | Where-Object { $_.Status -eq 'Ready' })
    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = 'Rename series batch preview'; $dialog.StartPosition = 'CenterParent'
    $dialog.Size = New-Object System.Drawing.Size(1000, 590); $dialog.MinimumSize = New-Object System.Drawing.Size(760, 440)
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(17, 24, 39); $dialog.ForeColor = [System.Drawing.Color]::White
    $label = New-Object System.Windows.Forms.Label
    $label.Left = 12; $label.Top = 12; $label.Width = 950; $label.Height = 38
    $label.Text = "$($ready.Count) of $($Entries.Count) file(s) are ready. $SourceLabel"
    $label.ForeColor = [System.Drawing.Color]::Gainsboro
    $grid = New-Object System.Windows.Forms.DataGridView
    $grid.Left = 12; $grid.Top = 58; $grid.Width = 960; $grid.Height = 430; $grid.Anchor = 'Top,Bottom,Left,Right'
    $grid.AllowUserToAddRows = $false; $grid.AllowUserToDeleteRows = $false; $grid.ReadOnly = $true; $grid.RowHeadersVisible = $false; $grid.AutoSizeColumnsMode = 'Fill'
    $grid.BackgroundColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $grid.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $grid.DefaultCellStyle.ForeColor = [System.Drawing.Color]::White
    $grid.ColumnHeadersDefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(55, 65, 81); $grid.ColumnHeadersDefaultCellStyle.ForeColor = [System.Drawing.Color]::White
    [void]$grid.Columns.Add('Current', 'Current name'); [void]$grid.Columns.Add('New', 'New name'); [void]$grid.Columns.Add('Status', 'Status')
    $grid.Columns['Current'].FillWeight = 30; $grid.Columns['New'].FillWeight = 50; $grid.Columns['Status'].FillWeight = 20
    foreach ($entry in $Entries) {
        $target = if ([string]::IsNullOrWhiteSpace($entry.TargetPath)) { '' } else { [IO.Path]::GetFileName($entry.TargetPath) }
        [void]$grid.Rows.Add($entry.Item.RelativePath, $target, $entry.Status)
    }
    $rename = New-Object System.Windows.Forms.Button
    $rename.Text = "Rename $($ready.Count) file(s)"; $rename.Left = 760; $rename.Top = 505; $rename.Width = 130; $rename.Anchor = 'Bottom,Right'; $rename.Enabled = ($ready.Count -gt 0); $rename.DialogResult = [System.Windows.Forms.DialogResult]::OK
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = 'Cancel'; $cancel.Left = 900; $cancel.Top = 505; $cancel.Width = 72; $cancel.Anchor = 'Bottom,Right'; $cancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($button in @($rename, $cancel)) { $button.FlatStyle = 'Flat'; $button.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $button.ForeColor = [System.Drawing.Color]::White }
    $dialog.AcceptButton = $rename; $dialog.CancelButton = $cancel; $dialog.Controls.AddRange(@($label, $grid, $rename, $cancel))
    return ($dialog.ShowDialog($Owner) -eq [System.Windows.Forms.DialogResult]::OK)
}

function Show-BatchSrtPreviewDialog {
    param(
        [Parameter(Mandatory = $true)][System.Windows.Forms.IWin32Window]$Owner,
        [Parameter(Mandatory = $true)][object[]]$Matches
    )

    $matched = @($Matches | Where-Object { -not [string]::IsNullOrWhiteSpace($_.SrtPath) })
    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = "Batch SRT matching preview"
    $dialog.StartPosition = "CenterParent"
    $dialog.Size = New-Object System.Drawing.Size(900, 560)
    $dialog.MinimumSize = New-Object System.Drawing.Size(720, 430)
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(17, 24, 39)
    $dialog.ForeColor = [System.Drawing.Color]::White

    $label = New-Object System.Windows.Forms.Label
    $label.Left = 12; $label.Top = 12; $label.Width = 850; $label.Height = 36
    $label.Text = "$($matched.Count) of $($Matches.Count) videos have one safe SRT match. Unmatched or ambiguous files will be skipped."
    $label.ForeColor = [System.Drawing.Color]::Gainsboro
    $dialog.Controls.Add($label)

    $grid = New-Object System.Windows.Forms.DataGridView
    $grid.Left = 12; $grid.Top = 54; $grid.Width = 860; $grid.Height = 400
    $grid.Anchor = 'Top,Bottom,Left,Right'
    $grid.AllowUserToAddRows = $false; $grid.AllowUserToDeleteRows = $false; $grid.ReadOnly = $true
    $grid.RowHeadersVisible = $false; $grid.AutoSizeColumnsMode = 'Fill'
    $grid.BackgroundColor = [System.Drawing.Color]::FromArgb(31, 41, 55)
    $grid.DefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55)
    $grid.DefaultCellStyle.ForeColor = [System.Drawing.Color]::White
    $grid.ColumnHeadersDefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(55, 65, 81)
    $grid.ColumnHeadersDefaultCellStyle.ForeColor = [System.Drawing.Color]::White
    [void]$grid.Columns.Add('Video', 'Video')
    [void]$grid.Columns.Add('SRT', 'SRT')
    [void]$grid.Columns.Add('Status', 'Status')
    $grid.Columns['Video'].FillWeight = 35; $grid.Columns['SRT'].FillWeight = 45; $grid.Columns['Status'].FillWeight = 20
    foreach ($match in $Matches) {
        $srt = if ([string]::IsNullOrWhiteSpace($match.SrtPath)) { '' } else { [IO.Path]::GetFileName($match.SrtPath) }
        [void]$grid.Rows.Add($match.Item.RelativePath, $srt, $match.Status)
    }
    $dialog.Controls.Add($grid)

    $insert = New-Object System.Windows.Forms.Button
    $insert.Text = "Insert $($matched.Count) SRT(s)"; $insert.Left = 640; $insert.Top = 472; $insert.Width = 150; $insert.Anchor = 'Bottom,Right'
    $insert.DialogResult = [System.Windows.Forms.DialogResult]::OK; $insert.Enabled = ($matched.Count -gt 0)
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = 'Cancel'; $cancel.Left = 800; $cancel.Top = 472; $cancel.Width = 72; $cancel.Anchor = 'Bottom,Right'
    $cancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($button in @($insert, $cancel)) {
        $button.FlatStyle = 'Flat'; $button.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55); $button.ForeColor = [System.Drawing.Color]::White
    }
    $dialog.AcceptButton = $insert; $dialog.CancelButton = $cancel; $dialog.Controls.AddRange(@($insert, $cancel))
    return ($dialog.ShowDialog($Owner) -eq [System.Windows.Forms.DialogResult]::OK)
}

function Show-LocalSrtEmbedOptionsDialog {
    param([Parameter(Mandatory = $true)][System.Windows.Forms.IWin32Window]$Owner)

    $dialog = New-Object System.Windows.Forms.Form
    $dialog.Text = "Insert local SRT"
    $dialog.StartPosition = "CenterParent"
    $dialog.Size = New-Object System.Drawing.Size(460, 235)
    $dialog.MinimumSize = $dialog.Size
    $dialog.MaximumSize = $dialog.Size
    $dialog.BackColor = [System.Drawing.Color]::FromArgb(17, 24, 39)
    $dialog.ForeColor = [System.Drawing.Color]::White

    $label = New-Object System.Windows.Forms.Label
    $label.Left = 16; $label.Top = 18; $label.Width = 410; $label.Height = 36
    $label.Text = "Choose the language of the SRT using its three-letter ISO code (for example: spa, eng, fra)."
    $label.ForeColor = [System.Drawing.Color]::Gainsboro
    $dialog.Controls.Add($label)

    $languageLabel = New-Object System.Windows.Forms.Label
    $languageLabel.Text = "Language:"; $languageLabel.Left = 16; $languageLabel.Top = 68; $languageLabel.Width = 100
    $languageLabel.ForeColor = [System.Drawing.Color]::White
    $dialog.Controls.Add($languageLabel)
    $language = New-Object System.Windows.Forms.TextBox
    $language.Left = 120; $language.Top = 64; $language.Width = 80; $language.MaxLength = 3; $language.Text = "spa"
    $dialog.Controls.Add($language)

    $chkReplace = New-Object System.Windows.Forms.CheckBox
    $chkReplace.Left = 16; $chkReplace.Top = 102; $chkReplace.Width = 400
    $chkReplace.Text = "Replace all existing subtitle tracks"
    $chkReplace.ForeColor = [System.Drawing.Color]::White
    $dialog.Controls.Add($chkReplace)

    $btnInsert = New-Object System.Windows.Forms.Button
    $btnInsert.Text = "Insert"; $btnInsert.Left = 250; $btnInsert.Top = 150; $btnInsert.Width = 90
    $btnInsert.DialogResult = [System.Windows.Forms.DialogResult]::OK
    $btnCancel = New-Object System.Windows.Forms.Button
    $btnCancel.Text = "Cancel"; $btnCancel.Left = 350; $btnCancel.Top = 150; $btnCancel.Width = 80
    $btnCancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    foreach ($button in @($btnInsert, $btnCancel)) {
        $button.FlatStyle = "Flat"; $button.BackColor = [System.Drawing.Color]::FromArgb(31, 41, 55)
        $button.ForeColor = [System.Drawing.Color]::White
    }
    $dialog.AcceptButton = $btnInsert; $dialog.CancelButton = $btnCancel
    $dialog.Controls.AddRange(@($btnInsert, $btnCancel))

    if ($dialog.ShowDialog($Owner) -ne [System.Windows.Forms.DialogResult]::OK) { return $null }
    $code = $language.Text.Trim().ToLowerInvariant()
    if ($code -notmatch '^[a-z]{3}$') {
        [System.Windows.Forms.MessageBox]::Show($dialog, "Enter a three-letter language code, such as spa or eng.", "Insert local SRT", "OK", "Warning") | Out-Null
        return $null
    }
    return [pscustomobject]@{ Language = $code; ReplaceAll = [bool]$chkReplace.Checked }
}

function Show-VideoAnalyzerGui {
    param(
        [string]$InitialFolder,
        [string]$InitialFfprobe,
        [string]$InitialFfmpeg,
        [string[]]$Extensions
    )

    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    [System.Windows.Forms.Application]::EnableVisualStyles()
    $toolTip = New-Object System.Windows.Forms.ToolTip
    $toolTip.AutoPopDelay = 8000
    $toolTip.InitialDelay = 400

    $form = New-Object System.Windows.Forms.Form
    $form.Text = "$script:AppName $script:AppVersion"
    $form.StartPosition = "CenterScreen"
    $form.Width = 1160
    $form.Height = 880
    $form.MinimumSize = New-Object System.Drawing.Size(1140, 740)
    $form.Font = New-Object System.Drawing.Font("Segoe UI", 9)
    $form.AutoScaleMode = [System.Windows.Forms.AutoScaleMode]::Dpi
    $darkBg = [System.Drawing.Color]::FromArgb(10, 15, 27)
    $panelBg = [System.Drawing.Color]::FromArgb(20, 29, 48)
    $panelAlt = [System.Drawing.Color]::FromArgb(37, 49, 73)
    $textMain = [System.Drawing.Color]::FromArgb(241, 245, 249)
    $textMuted = [System.Drawing.Color]::FromArgb(148, 163, 184)
    $accent = [System.Drawing.Color]::FromArgb(96, 165, 250)
    $border = [System.Drawing.Color]::FromArgb(51, 65, 85)
    $form.BackColor = $darkBg
    $appSettings = Read-AppSettings
    $tvProfiles = @(Read-TVProfiles)

    $iconPath = Get-AppIconPath
    if (-not [string]::IsNullOrWhiteSpace($iconPath)) {
        try { $form.Icon = New-Object System.Drawing.Icon($iconPath) } catch { }
    }

    $headerPanel = New-Object System.Windows.Forms.Panel
    $headerPanel.Left = 0; $headerPanel.Top = 0; $headerPanel.Width = $form.ClientSize.Width; $headerPanel.Height = 132
    $headerPanel.Anchor = 'Top,Left,Right'; $headerPanel.BackColor = $panelBg
    $brandTitle = New-Object System.Windows.Forms.Label
    $brandTitle.Left = 12; $brandTitle.Top = 13; $brandTitle.Width = 280; $brandTitle.Height = 25
    $brandTitle.Text = 'FIX MY VID'; $brandTitle.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 14)
    $brandTitle.ForeColor = $textMain; $brandTitle.BackColor = $panelBg
    $brandSubtitle = New-Object System.Windows.Forms.Label
    $brandSubtitle.Left = 14; $brandSubtitle.Top = 42; $brandSubtitle.Width = 430; $brandSubtitle.Height = 20
    $brandSubtitle.Text = 'Analiza, corrige y organiza tu biblioteca de vídeo.'; $brandSubtitle.ForeColor = $textMuted; $brandSubtitle.BackColor = $panelBg
    $statTotal = New-Object System.Windows.Forms.Label
    $statReady = New-Object System.Windows.Forms.Label
    $statAttention = New-Object System.Windows.Forms.Label
    foreach ($stat in @($statTotal, $statReady, $statAttention)) {
        $stat.Height = 25; $stat.Width = 125; $stat.TextAlign = 'MiddleCenter'; $stat.BackColor = $panelAlt
        $stat.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 9); $stat.ForeColor = $textMain
    }
    $statTotal.Text = 'Sin analizar'; $statReady.Text = 'Compatibles: —'; $statAttention.Text = 'Atención: —'

    $labelFolder = New-Object System.Windows.Forms.Label
    $labelFolder.Text = "Biblioteca"
    $labelFolder.Left = 12
    $labelFolder.Top = 76
    $labelFolder.Width = 48

    $txtFolder = New-Object System.Windows.Forms.TextBox
    $txtFolder.Left = 65
    $txtFolder.Top = 72
    $txtFolder.Width = 760
    $txtFolder.Text = $InitialFolder

    $btnFolder = New-Object System.Windows.Forms.Button
    $btnFolder.Left = 850
    $btnFolder.Top = 70
    $btnFolder.Width = 80
    $btnFolder.Anchor = "Top,Right"
    $btnFolder.Text = "Examinar"

    $chkSubfolders = New-Object System.Windows.Forms.CheckBox
    $chkSubfolders.Left = 525
    $chkSubfolders.Top = 106
    $chkSubfolders.Width = 160
    $chkSubfolders.Text = "Incluir subcarpetas"
    $chkSubfolders.Checked = [bool]$appSettings.IncludeSubfolders

    $labelProfile = New-Object System.Windows.Forms.Label
    $labelBrand = New-Object System.Windows.Forms.Label
    $labelBrand.Text = "Marca"
    $labelBrand.Left = 12
    $labelBrand.Top = 108
    $labelBrand.Width = 44

    $comboBrand = New-Object System.Windows.Forms.ComboBox
    $comboBrand.Left = 60
    $comboBrand.Top = 104
    $comboBrand.Width = 135
    $comboBrand.DropDownStyle = "DropDownList"

    $labelProfile.Text = "Perfil"
    $labelProfile.Left = 205
    $labelProfile.Top = 108
    $labelProfile.Width = 50

    $comboProfile = New-Object System.Windows.Forms.ComboBox
    $comboProfile.Left = 260
    $comboProfile.Top = 104
    $comboProfile.Width = 250
    $comboProfile.DropDownStyle = "DropDownList"
    $profileNameToId = @{}
    foreach ($profile in $tvProfiles) {
        $brand = Get-TVProfileBrand -Profile $profile
        $family = Get-TVProfileFamily -Profile $profile
        $profileNameToId["$brand|$family"] = $profile.id
    }

    $btnSettings = New-Object System.Windows.Forms.Button
    $btnSettings.Left = 1020
    $btnSettings.Top = 70
    $btnSettings.Width = 90
    $btnSettings.Anchor = "Top,Right"
    $btnSettings.Text = "Ajustes"

    $labelProbe = New-Object System.Windows.Forms.Label
    $labelProbe.Text = "ffprobe"
    $labelProbe.Left = 12
    $labelProbe.Top = 48
    $labelProbe.Width = 80
    $labelProbe.Visible = $false

    $txtProbe = New-Object System.Windows.Forms.TextBox
    $txtProbe.Left = 100
    $txtProbe.Top = 44
    $txtProbe.Width = 880
    $txtProbe.Anchor = "Top,Left,Right"
    $txtProbe.Text = $InitialFfprobe
    $txtProbe.Visible = $false

    $btnProbe = New-Object System.Windows.Forms.Button
    $btnProbe.Left = 990
    $btnProbe.Top = 42
    $btnProbe.Width = 130
    $btnProbe.Anchor = "Top,Right"
    $btnProbe.Text = "Buscar"
    $btnProbe.Visible = $false

    $labelFfmpeg = New-Object System.Windows.Forms.Label
    $labelFfmpeg.Text = "ffmpeg"
    $labelFfmpeg.Left = 12
    $labelFfmpeg.Top = 80
    $labelFfmpeg.Width = 80
    $labelFfmpeg.Visible = $false

    $txtFfmpeg = New-Object System.Windows.Forms.TextBox
    $txtFfmpeg.Left = 100
    $txtFfmpeg.Top = 76
    $txtFfmpeg.Width = 880
    $txtFfmpeg.Anchor = "Top,Left,Right"
    $txtFfmpeg.Text = $InitialFfmpeg
    $txtFfmpeg.Visible = $false

    $btnFfmpeg = New-Object System.Windows.Forms.Button
    $btnFfmpeg.Left = 990
    $btnFfmpeg.Top = 74
    $btnFfmpeg.Width = 130
    $btnFfmpeg.Anchor = "Top,Right"
    $btnFfmpeg.Text = "Buscar"
    $btnFfmpeg.Visible = $false

    $labelTools = New-Object System.Windows.Forms.Label
    $labelTools.Left = 495
    $labelTools.Top = 108
    $labelTools.Width = 280
    $labelTools.Text = "Herramientas: detección automática"

    $labelFilter = New-Object System.Windows.Forms.Label
    $labelFilter.Text = "Mostrar"
    $labelFilter.Left = 785
    $labelFilter.Top = 108
    $labelFilter.Width = 40

    $comboFilter = New-Object System.Windows.Forms.ComboBox
    $comboFilter.Left = 830
    $comboFilter.Top = 104
    $comboFilter.Width = 180
    $comboFilter.DropDownStyle = "DropDownList"
    foreach ($filterName in @("Todos", "Requieren atención", "Correctos", "REVIEW", "REMUX", "AUDIO", "SUBS", "AUDIO_SUBS", "VIDEO", "ERROR")) {
        [void]$comboFilter.Items.Add($filterName)
    }
    $comboFilter.SelectedIndex = 0

    $btnAnalyze = New-Object System.Windows.Forms.Button
    $btnAnalyze.Left = 12
    $btnAnalyze.Top = 144
    $btnAnalyze.Width = 132
    $btnAnalyze.Height = 30
    $btnAnalyze.Text = "Analizar"

    $btnScript = New-Object System.Windows.Forms.Button
    $btnScript.Left = 160
    $btnScript.Top = 144
    $btnScript.Width = 190
    $btnScript.Height = 30
    $btnScript.Text = "Guardar comandos"

    $btnConvert = New-Object System.Windows.Forms.Button
    $btnConvert.Left = 358
    $btnConvert.Top = 144
    $btnConvert.Width = 190
    $btnConvert.Height = 30
    $btnConvert.Text = "Convertir selección"

    $btnExport = New-Object System.Windows.Forms.Button
    $btnCancel = New-Object System.Windows.Forms.Button
    $btnCancel.Left = 556
    $btnCancel.Top = 144
    $btnCancel.Width = 100
    $btnCancel.Height = 30
    $btnCancel.Text = "Cancel"
    $btnCancel.Enabled = $false

    $btnExport.Left = 664
    $btnExport.Top = 144
    $btnExport.Width = 130
    $btnExport.Height = 30
    $btnExport.Text = "Exportar informes"

    $btnPreview = New-Object System.Windows.Forms.Button
    $btnPreview.Left = 802
    $btnPreview.Top = 144
    $btnPreview.Width = 150
    $btnPreview.Height = 30
    $btnPreview.Text = "Previsualizar"

    $btnOpenFolder = New-Object System.Windows.Forms.Button
    $btnOpenFolder.Left = 960
    $btnOpenFolder.Top = 144
    $btnOpenFolder.Width = 160
    $btnOpenFolder.Height = 30
    $btnOpenFolder.Text = "Abrir carpeta"

    foreach ($button in @($btnFolder, $btnSettings, $btnProbe, $btnFfmpeg, $btnAnalyze, $btnScript, $btnConvert, $btnCancel, $btnExport, $btnPreview, $btnOpenFolder)) {
        $button.FlatStyle = "Flat"
        $button.BackColor = $panelBg
        $button.ForeColor = $textMain
        $button.FlatAppearance.BorderColor = $border
        $button.FlatAppearance.MouseOverBackColor = $panelAlt
    }

    $progress = New-Object System.Windows.Forms.ProgressBar
    $progress.Left = 930
    $progress.Top = 187
    $progress.Width = 180
    $progress.Height = 22
    $progress.Anchor = "Top,Left,Right"

    $grid = New-Object System.Windows.Forms.DataGridView
    $grid.Left = 12
    $grid.Top = 216
    $grid.Width = 1108
    $grid.Height = 320
    $grid.Anchor = "Top,Left,Right"
    $grid.AllowUserToAddRows = $false
    $grid.AllowUserToDeleteRows = $false
    $grid.AllowUserToResizeRows = $false
    $grid.AllowUserToResizeColumns = $false
    $grid.ReadOnly = $false
    $grid.SelectionMode = "FullRowSelect"
    $grid.MultiSelect = $true
    $grid.AutoSizeColumnsMode = "Fill"
    $grid.RowHeadersVisible = $false
    $grid.BackgroundColor = $darkBg
    $grid.BorderStyle = "None"
    $grid.EnableHeadersVisualStyles = $false
    $grid.ColumnHeadersDefaultCellStyle.BackColor = $panelBg
    $grid.ColumnHeadersDefaultCellStyle.ForeColor = $textMain
    $grid.ColumnHeadersDefaultCellStyle.Font = New-Object System.Drawing.Font("Segoe UI", 9, [System.Drawing.FontStyle]::Bold)
    $grid.DefaultCellStyle.BackColor = $panelBg
    $grid.DefaultCellStyle.ForeColor = $textMain
    $grid.DefaultCellStyle.SelectionBackColor = [System.Drawing.Color]::FromArgb(37, 99, 235)
    $grid.DefaultCellStyle.SelectionForeColor = [System.Drawing.Color]::White
    $grid.AlternatingRowsDefaultCellStyle.BackColor = [System.Drawing.Color]::FromArgb(26, 36, 54)
    $grid.GridColor = $border

    [void]$grid.Columns.Add("Archivo", "Archivo")
    [void]$grid.Columns.Add("Estado", "Estado")
    [void]$grid.Columns.Add("Proceso", "Proceso")
    [void]$grid.Columns.Add("Elegir", "Acción seleccionada")
    $grid.Columns["Archivo"].FillWeight = 35
    $grid.Columns["Estado"].FillWeight = 11
    $grid.Columns["Proceso"].FillWeight = 25
    $grid.Columns["Elegir"].FillWeight = 29
    foreach ($columnName in @("Archivo", "Estado", "Proceso")) {
        $grid.Columns[$columnName].ReadOnly = $true
    }
    $grid.Columns["Elegir"].ReadOnly = $false

    $labelProgress = New-Object System.Windows.Forms.Label
    $labelProgress.Left = 12
    $labelProgress.Top = 189
    $labelProgress.Width = 900
    $labelProgress.Height = 18
    $labelProgress.Anchor = "Top,Left,Right"
    $labelProgress.Text = "Listo. Analiza una carpeta para comprobar la compatibilidad."

    $btnSubtitles = New-Object System.Windows.Forms.Button
    $btnSubtitles.Left = 12
    $btnSubtitles.Top = 470
    $btnSubtitles.Width = 180
    $btnSubtitles.Height = 28
    $btnSubtitles.Text = "Buscar subtítulos"

    $btnTracksBatch = New-Object System.Windows.Forms.Button
    $btnTracksBatch.Left = 388
    $btnTracksBatch.Top = 470
    $btnTracksBatch.Width = 210
    $btnTracksBatch.Height = 28
    $btnTracksBatch.Text = "Pistas / acción en lote..."

    $btnInsertSrt = New-Object System.Windows.Forms.Button
    $btnInsertSrt.Left = 200
    $btnInsertSrt.Top = 470
    $btnInsertSrt.Width = 180
    $btnInsertSrt.Height = 28
    $btnInsertSrt.Text = "Insertar SRT local..."

    $btnExtractSubs = New-Object System.Windows.Forms.Button
    $btnExtractSubs.Left = 606
    $btnExtractSubs.Top = 470
    $btnExtractSubs.Width = 190
    $btnExtractSubs.Height = 28
    $btnExtractSubs.Text = "Extraer subtítulos (lote)..."

    $btnInsertSrtBatch = New-Object System.Windows.Forms.Button
    $btnInsertSrtBatch.Left = 804
    $btnInsertSrtBatch.Top = 470
    $btnInsertSrtBatch.Width = 205
    $btnInsertSrtBatch.Height = 28
    $btnInsertSrtBatch.Text = "Insertar SRT por lote..."

    $btnRenameSeries = New-Object System.Windows.Forms.Button
    $btnRenameSeries.Left = 1017
    $btnRenameSeries.Top = 470
    $btnRenameSeries.Width = 103
    $btnRenameSeries.Height = 28
    $btnRenameSeries.Text = "Renombrar..."

    $txtDetails = New-Object System.Windows.Forms.TextBox
    $txtDetails.Left = 12
    $txtDetails.Top = 505
    $txtDetails.Width = 1108
    $txtDetails.Height = 105
    $txtDetails.Anchor = "Top,Left,Right"
    $txtDetails.Multiline = $true
    $txtDetails.ReadOnly = $true
    $txtDetails.ScrollBars = "Vertical"
    $txtDetails.BackColor = [System.Drawing.Color]::FromArgb(17, 24, 39)
    $txtDetails.ForeColor = $textMain
    $txtDetails.Font = New-Object System.Drawing.Font("Segoe UI", 9)
    $txtDetails.Text = "Selecciona un archivo para ver sus pistas, incidencias detectadas y la acción elegida."

    $labelDetails = New-Object System.Windows.Forms.Label
    $labelDetails.Left = 12; $labelDetails.Width = 500; $labelDetails.Height = 20
    $labelDetails.Text = 'Detalles del archivo seleccionado'; $labelDetails.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 9)
    $labelDetails.ForeColor = $textMuted; $labelDetails.BackColor = $darkBg

    $txtLog = New-Object System.Windows.Forms.TextBox
    $txtLog.Left = 12
    $txtLog.Top = 590
    $txtLog.Width = 1108
    $txtLog.Height = 195
    $txtLog.Anchor = "Top,Bottom,Left,Right"
    $txtLog.Multiline = $true
    $txtLog.ScrollBars = "Vertical"
    $txtLog.ReadOnly = $true
    $txtLog.BackColor = [System.Drawing.Color]::FromArgb(2, 6, 23)
    $txtLog.ForeColor = [System.Drawing.Color]::FromArgb(226, 232, 240)
    $txtLog.Font = New-Object System.Drawing.Font("Consolas", 9)

    $labelActivityLog = New-Object System.Windows.Forms.Label
    $labelActivityLog.Left = 12; $labelActivityLog.Width = 300; $labelActivityLog.Height = 20
    $labelActivityLog.Text = 'Registro de actividad'; $labelActivityLog.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 9)
    $labelActivityLog.ForeColor = $textMuted; $labelActivityLog.BackColor = $darkBg
    $btnToggleLog = New-Object System.Windows.Forms.Button
    $btnToggleLog.Width = 120; $btnToggleLog.Height = 24; $btnToggleLog.Text = 'Ocultar registro'
    $btnToggleLog.FlatStyle = 'Flat'; $btnToggleLog.BackColor = $panelBg; $btnToggleLog.ForeColor = $textMain
    $btnToggleLog.FlatAppearance.BorderColor = $border; $btnToggleLog.FlatAppearance.MouseOverBackColor = $panelAlt

    $form.Controls.AddRange(@(
        $headerPanel, $brandTitle, $brandSubtitle, $statTotal, $statReady, $statAttention,
        $labelFolder, $txtFolder, $btnFolder, $labelBrand, $comboBrand, $labelProfile, $comboProfile, $chkSubfolders, $btnSettings,
        $labelProbe, $txtProbe, $btnProbe,
        $labelFfmpeg, $txtFfmpeg, $btnFfmpeg,
        $labelTools, $labelFilter, $comboFilter,
        $btnAnalyze, $btnScript, $btnConvert, $btnCancel, $btnExport, $btnPreview, $btnOpenFolder, $btnSubtitles, $btnInsertSrt, $btnTracksBatch, $btnExtractSubs, $btnInsertSrtBatch, $btnRenameSeries,
        $progress, $labelProgress, $grid, $labelDetails, $txtDetails, $labelActivityLog, $btnToggleLog, $txtLog
    ))
    $headerPanel.SendToBack()

    foreach ($label in @($labelFolder, $labelBrand, $labelProfile, $labelProbe, $labelFfmpeg, $labelTools, $labelFilter, $labelProgress)) {
        $label.ForeColor = $textMuted
        $label.BackColor = $darkBg
    }
    $chkSubfolders.ForeColor = $textMain
    $chkSubfolders.BackColor = $darkBg
    foreach ($inputControl in @($txtFolder, $txtProbe, $txtFfmpeg, $comboBrand, $comboProfile, $comboFilter)) {
        $inputControl.BackColor = $panelBg
        $inputControl.ForeColor = $textMain
    }
    $btnAnalyze.BackColor = [System.Drawing.Color]::FromArgb(37, 99, 235)
    $btnAnalyze.FlatAppearance.MouseOverBackColor = [System.Drawing.Color]::FromArgb(59, 130, 246)
    $btnConvert.BackColor = [System.Drawing.Color]::FromArgb(22, 101, 52)
    $btnConvert.FlatAppearance.MouseOverBackColor = [System.Drawing.Color]::FromArgb(22, 163, 74)
    $btnCancel.BackColor = [System.Drawing.Color]::FromArgb(153, 27, 27)
    $btnCancel.FlatAppearance.MouseOverBackColor = [System.Drawing.Color]::FromArgb(185, 28, 28)
    $btnSubtitles.FlatStyle = "Flat"
    $btnSubtitles.BackColor = $panelBg
    $btnSubtitles.ForeColor = $textMain
    $btnSubtitles.FlatAppearance.BorderColor = $border
    $btnSubtitles.FlatAppearance.MouseOverBackColor = $panelAlt
    $btnTracksBatch.FlatStyle = "Flat"
    $btnTracksBatch.BackColor = $panelBg
    $btnTracksBatch.ForeColor = $textMain
    $btnTracksBatch.FlatAppearance.BorderColor = $border
    $btnTracksBatch.FlatAppearance.MouseOverBackColor = $panelAlt
    $btnInsertSrt.FlatStyle = "Flat"
    $btnInsertSrt.BackColor = $panelBg
    $btnInsertSrt.ForeColor = $textMain
    $btnInsertSrt.FlatAppearance.BorderColor = $border
    $btnInsertSrt.FlatAppearance.MouseOverBackColor = $panelAlt
    $btnExtractSubs.FlatStyle = "Flat"
    $btnExtractSubs.BackColor = $panelBg
    $btnExtractSubs.ForeColor = $textMain
    $btnExtractSubs.FlatAppearance.BorderColor = $border
    $btnExtractSubs.FlatAppearance.MouseOverBackColor = $panelAlt
    $btnInsertSrtBatch.FlatStyle = "Flat"
    $btnInsertSrtBatch.BackColor = $panelBg
    $btnInsertSrtBatch.ForeColor = $textMain
    $btnInsertSrtBatch.FlatAppearance.BorderColor = $border
    $btnInsertSrtBatch.FlatAppearance.MouseOverBackColor = $panelAlt
    $btnRenameSeries.FlatStyle = "Flat"
    $btnRenameSeries.BackColor = $panelBg
    $btnRenameSeries.ForeColor = $textMain
    $btnRenameSeries.FlatAppearance.BorderColor = $border
    $btnRenameSeries.FlatAppearance.MouseOverBackColor = $panelAlt

    $updateDashboardSummary = {
        $items = @($script:GuiResults)
        if ($items.Count -eq 0) {
            $statTotal.Text = 'Sin analizar'; $statReady.Text = 'Compatibles: —'; $statAttention.Text = 'Atención: —'
            return
        }
        $ok = @($items | Where-Object { $_.Status -eq 'OK' }).Count
        $attention = $items.Count - $ok
        $statTotal.Text = "$($items.Count) archivo(s)"
        $statReady.Text = "Compatibles: $ok"
        $statAttention.Text = "Atención: $attention"
        $statReady.ForeColor = if ($ok -gt 0) { [System.Drawing.Color]::FromArgb(134, 239, 172) } else { $textMuted }
        $statAttention.ForeColor = if ($attention -gt 0) { [System.Drawing.Color]::FromArgb(253, 186, 116) } else { [System.Drawing.Color]::FromArgb(134, 239, 172) }
    }

    $layoutGui = {
        $clientWidth = $form.ClientSize.Width
        $clientHeight = $form.ClientSize.Height

        $headerPanel.Width = $clientWidth
        $statAttention.Left = $clientWidth - 12 - $statAttention.Width
        $statReady.Left = $statAttention.Left - 8 - $statReady.Width
        $statTotal.Left = $statReady.Left - 8 - $statTotal.Width
        $statTotal.Top = 20; $statReady.Top = 20; $statAttention.Top = 20
        $btnSettings.Left = $clientWidth - 12 - $btnSettings.Width
        $btnFolder.Left = $btnSettings.Left - 8 - $btnFolder.Width
        $txtFolder.Width = [Math]::Max(220, $btnFolder.Left - $txtFolder.Left - 8)

        $comboFilter.Left = $clientWidth - 12 - $comboFilter.Width
        $labelFilter.Left = $comboFilter.Left - $labelFilter.Width - 6
        $labelTools.Left = $chkSubfolders.Right + 20
        $labelTools.Width = [Math]::Max(90, $labelFilter.Left - $labelTools.Left - 10)

        $btnOpenFolder.Left = $clientWidth - 12 - $btnOpenFolder.Width
        $btnScript.Left = $btnOpenFolder.Left - 8 - $btnScript.Width
        $btnPreview.Left = $btnScript.Left - 8 - $btnPreview.Width
        $btnExport.Left = $btnPreview.Left - 8 - $btnExport.Width
        $btnCancel.Left = $btnExport.Left - 8 - $btnCancel.Width
        $btnConvert.Left = $btnCancel.Left - 8 - $btnConvert.Width
        $btnAnalyze.Left = 12

        $progress.Left = $clientWidth - 12 - $progress.Width
        $labelProgress.Width = [Math]::Max(200, $progress.Left - $labelProgress.Left - 10)

        $grid.Width = $clientWidth - 24
        $txtDetails.Width = $clientWidth - 24
        $txtLog.Width = $clientWidth - 24

        $logHeight = if ($script:GuiLogExpanded) { [Math]::Max(130, [Math]::Min(200, [int]($clientHeight * 0.22))) } else { 0 }
        $txtLog.Height = $logHeight
        $txtLog.Top = $clientHeight - 12 - $logHeight
        $txtLog.Visible = $script:GuiLogExpanded
        $labelActivityLog.Top = $txtLog.Top - 24
        $btnToggleLog.Left = $clientWidth - 12 - $btnToggleLog.Width
        $btnToggleLog.Top = $labelActivityLog.Top - 3
        $txtDetails.Top = $labelActivityLog.Top - 10 - $txtDetails.Height
        $labelDetails.Top = $txtDetails.Top - 22
        $btnSubtitles.Top = $labelDetails.Top - 34
        $btnInsertSrt.Top = $btnSubtitles.Top
        $btnTracksBatch.Top = $btnSubtitles.Top
        $btnExtractSubs.Top = $btnSubtitles.Top
        $btnInsertSrtBatch.Top = $btnSubtitles.Top
        $btnRenameSeries.Top = $btnSubtitles.Top
        $grid.Height = [Math]::Max(180, $btnSubtitles.Top - $grid.Top - 8)
    }
    $script:GuiLogExpanded = $true
    $btnToggleLog.Add_Click({
        $script:GuiLogExpanded = -not $script:GuiLogExpanded
        $btnToggleLog.Text = if ($script:GuiLogExpanded) { 'Ocultar registro' } else { 'Mostrar registro' }
        & $layoutGui
    })
    $form.Add_Resize({ & $layoutGui })
    & $layoutGui

    $script:GuiResults = @()
    $script:GuiCancelRequested = $false
    & $updateDashboardSummary

    if (-not [string]::IsNullOrWhiteSpace($appSettings.FfprobePath)) { $txtProbe.Text = $appSettings.FfprobePath }
    if (-not [string]::IsNullOrWhiteSpace($appSettings.FfmpegPath)) { $txtFfmpeg.Text = $appSettings.FfmpegPath }
    if (-not [string]::IsNullOrWhiteSpace($appSettings.Folder)) { $txtFolder.Text = $appSettings.Folder }

    foreach ($brand in @($tvProfiles | ForEach-Object { Get-TVProfileBrand -Profile $_ } | Sort-Object -Unique)) {
        [void]$comboBrand.Items.Add($brand)
    }

    $populateFamilies = {
        param([string]$SelectedProfileId)
        $selectedBrand = $comboBrand.SelectedItem -as [string]
        $comboProfile.Items.Clear()
        if ([string]::IsNullOrWhiteSpace($selectedBrand)) { return }
        $families = @($tvProfiles | Where-Object { (Get-TVProfileBrand -Profile $_) -eq $selectedBrand } | Sort-Object { Get-TVProfileFamily -Profile $_ })
        foreach ($profile in $families) {
            [void]$comboProfile.Items.Add((Get-TVProfileFamily -Profile $profile))
        }
        $target = @($families | Where-Object { $_.id -eq $SelectedProfileId } | Select-Object -First 1)
        if ($target.Count -gt 0) {
            $comboProfile.SelectedItem = Get-TVProfileFamily -Profile $target[0]
        }
        elseif ($comboProfile.Items.Count -gt 0) {
            $comboProfile.SelectedIndex = 0
        }
    }

    $profileToSelect = @($tvProfiles | Where-Object { $_.id -eq $appSettings.TVProfileId } | Select-Object -First 1)
    if ($profileToSelect.Count -eq 0) { $profileToSelect = @($tvProfiles | Where-Object { $_.id -eq "samsung_tizen_qled" } | Select-Object -First 1) }
    if ($profileToSelect.Count -gt 0) {
        $comboBrand.SelectedItem = Get-TVProfileBrand -Profile $profileToSelect[0]
        & $populateFamilies $profileToSelect[0].id
    }

    $saveCurrentSettings = {
        $profileKey = "$(($comboBrand.SelectedItem -as [string]))|$(($comboProfile.SelectedItem -as [string]))"
        $selectedProfileId = if ($profileNameToId.ContainsKey($profileKey)) { $profileNameToId[$profileKey] } else { "samsung_tizen_qled" }
        Save-AppSettings -Settings ([pscustomobject]@{
            Folder = $txtFolder.Text
            IncludeSubfolders = [bool]$chkSubfolders.Checked
            FfmpegPath = $txtFfmpeg.Text
            FfprobePath = $txtProbe.Text
            Language = "en"
            TVProfileId = $selectedProfileId
        })
    }

    $updateProfileSummary = {
        $profileKey = "$(($comboBrand.SelectedItem -as [string]))|$(($comboProfile.SelectedItem -as [string]))"
        if (-not $profileNameToId.ContainsKey($profileKey)) { return }
        $profile = @($tvProfiles | Where-Object { $_.id -eq $profileNameToId[$profileKey] } | Select-Object -First 1)
        if ($profile.Count -gt 0) {
            $labelProgress.Text = Get-TVProfileSummary -Profile $profile[0]
        }
    }

    $comboBrand.Add_SelectedIndexChanged({
        & $populateFamilies $null
        & $saveCurrentSettings
        & $updateProfileSummary
    })

    $comboProfile.Add_SelectedIndexChanged({
        & $saveCurrentSettings
        & $updateProfileSummary
    })

    $chkSubfolders.Add_CheckedChanged({
        & $saveCurrentSettings
    })

    & $updateProfileSummary

    $btnFolder.Add_Click({
        $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
        $dialog.SelectedPath = $txtFolder.Text
        if ($dialog.ShowDialog($form) -eq [System.Windows.Forms.DialogResult]::OK) {
            $txtFolder.Text = $dialog.SelectedPath
            & $saveCurrentSettings
        }
    })

    $settingsMenu = New-Object System.Windows.Forms.ContextMenuStrip
    $setFfmpegItem = $settingsMenu.Items.Add("Set ffmpeg.exe path...")
    $setFfprobeItem = $settingsMenu.Items.Add("Set ffprobe.exe path...")
    [void]$settingsMenu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator))
    $autoToolsItem = $settingsMenu.Items.Add("Use automatic tool detection")
    $checkToolsItem = $settingsMenu.Items.Add("Check ffmpeg/ffprobe")
    $setOpenSubtitlesApiKeyItem = $settingsMenu.Items.Add("Set OpenSubtitles developer API key...")
    $setTmdbApiKeyItem = $settingsMenu.Items.Add("Set TMDb API key for episode rename...")
    $setTheTvdbApiKeyItem = $settingsMenu.Items.Add("Set TheTVDB project key / subscriber PIN...")
    $setOmdbApiKeyItem = $settingsMenu.Items.Add("Set OMDb API key for episode rename...")
    $resetSettingsItem = $settingsMenu.Items.Add("Reset saved app settings")
    [void]$settingsMenu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator))
    $openAppFolderItem = $settingsMenu.Items.Add("Open app folder")
    $aboutItem = $settingsMenu.Items.Add("About")
    [void]$settingsMenu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator))
    $languageEnglishItem = $settingsMenu.Items.Add("Language: English")
    $languageEnglishItem.Checked = $true
    $languageSpanishItem = $settingsMenu.Items.Add("Language: Spanish (coming later)")
    $languageSpanishItem.Enabled = $false

    $btnSettings.Add_Click({
        $settingsMenu.Show($btnSettings, 0, $btnSettings.Height)
    })

    $pickExe = {
        param($targetTextBox, $title)
        $dialog = New-Object System.Windows.Forms.OpenFileDialog
        $dialog.Title = $title
        $dialog.Filter = "Ejecutables (*.exe)|*.exe|Todos (*.*)|*.*"
        if ($dialog.ShowDialog($form) -eq [System.Windows.Forms.DialogResult]::OK) {
            $targetTextBox.Text = $dialog.FileName
        }
    }
    $btnProbe.Add_Click({ & $pickExe $txtProbe "Select ffprobe.exe" })
    $btnFfmpeg.Add_Click({ & $pickExe $txtFfmpeg "Select ffmpeg.exe" })
    $checkTools = {
        try {
            $probeExe = Resolve-ToolPath -ToolPath $txtProbe.Text -ToolName "Ffprobe"
            $ffmpegExe = Resolve-ToolPath -ToolPath $txtFfmpeg.Text -ToolName "Ffmpeg"
            $txtProbe.Text = $probeExe
            $txtFfmpeg.Text = $ffmpegExe
            $probeVersion = try { (& $probeExe -version 2>&1 | Select-Object -First 1) -as [string] } catch { "version check failed" }
            $ffmpegVersion = try { (& $ffmpegExe -version 2>&1 | Select-Object -First 1) -as [string] } catch { "version check failed" }
            $labelTools.Text = "Tools: ready"
            Add-GuiLog -TextBox $txtLog -Message "ffprobe: $probeExe"
            Add-GuiLog -TextBox $txtLog -Message "ffprobe version: $probeVersion"
            Add-GuiLog -TextBox $txtLog -Message "ffmpeg: $ffmpegExe"
            Add-GuiLog -TextBox $txtLog -Message "ffmpeg version: $ffmpegVersion"
            & $saveCurrentSettings
        }
        catch {
            $labelTools.Text = "Tools: unavailable"
            Add-GuiLog -TextBox $txtLog -Message ("Tool check failed: {0}" -f $_.Exception.Message)
            [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Tool check failed", "OK", "Warning") | Out-Null
        }
    }
    $setFfmpegItem.Add_Click({
        & $pickExe $txtFfmpeg "Select ffmpeg.exe"
        $labelTools.Text = "Tools: custom ffmpeg"
        & $saveCurrentSettings
    })
    $setFfprobeItem.Add_Click({
        & $pickExe $txtProbe "Select ffprobe.exe"
        $labelTools.Text = "Tools: custom ffprobe"
        & $saveCurrentSettings
    })
    $autoToolsItem.Add_Click({
        $txtFfmpeg.Text = "ffmpeg"
        $txtProbe.Text = "ffprobe"
        $labelTools.Text = "Tools: automatic detection"
        & $saveCurrentSettings
    })
    $checkToolsItem.Add_Click({
        & $checkTools
    })
    $setOpenSubtitlesApiKeyItem.Add_Click({
        $newApiKey = Show-OpenSubtitlesApiKeyDialog -Owner $form -CurrentApiKey (Get-OpenSubtitlesApiKey)
        if ($null -ne $newApiKey) {
            Set-OpenSubtitlesApiKey -ApiKey $newApiKey
            $state = if ([string]::IsNullOrWhiteSpace($newApiKey)) { "cleared" } else { "saved" }
            Add-GuiLog -TextBox $txtLog -Message "OpenSubtitles API key $state for this Windows user."
        }
    })
    $setTmdbApiKeyItem.Add_Click({
        $newApiKey = Show-ProviderApiKeyDialog -Owner $form -ProviderName 'TMDb' -CurrentApiKey (Get-TmdbApiKey) -Instructions 'Enter your personal TMDb v3 API key. It is encrypted for this Windows user and is never written next to the executable.'
        if ($null -ne $newApiKey) {
            Set-TmdbApiKey -ApiKey $newApiKey
            $state = if ([string]::IsNullOrWhiteSpace($newApiKey)) { 'cleared' } else { 'saved' }
            Add-GuiLog -TextBox $txtLog -Message "TMDb API key $state for this Windows user."
        }
    })
    $setTheTvdbApiKeyItem.Add_Click({
        $credentials = Show-TheTvdbCredentialsDialog -Owner $form -CurrentApiKey (Get-TheTvdbApiKey) -CurrentSubscriberPin (Get-TheTvdbSubscriberPin)
        if ($null -ne $credentials) {
            Set-TheTvdbApiKey -ApiKey $credentials.ApiKey
            Set-TheTvdbSubscriberPin -SubscriberPin $credentials.SubscriberPin
            $state = if ([string]::IsNullOrWhiteSpace($credentials.ApiKey)) { 'cleared' } else { 'saved' }
            Add-GuiLog -TextBox $txtLog -Message "TheTVDB credentials $state for this Windows user."
        }
    })
    $setOmdbApiKeyItem.Add_Click({
        $newApiKey = Show-ProviderApiKeyDialog -Owner $form -ProviderName 'OMDb' -CurrentApiKey (Get-OmdbApiKey) -Instructions 'Enter your personal OMDb API key. It is encrypted for this Windows user and is never written next to the executable.'
        if ($null -ne $newApiKey) {
            Set-OmdbApiKey -ApiKey $newApiKey
            $state = if ([string]::IsNullOrWhiteSpace($newApiKey)) { 'cleared' } else { 'saved' }
            Add-GuiLog -TextBox $txtLog -Message "OMDb API key $state for this Windows user."
        }
    })
    $openAppFolderItem.Add_Click({
        try { Start-Process explorer.exe -ArgumentList @((Get-ApplicationDirectory)) } catch { }
    })
    $aboutItem.Add_Click({
        $message = @(
            "$script:AppName $script:AppVersion",
            "",
            'This product uses the TMDB API but is not endorsed or certified by TMDB.',
            '',
            "App folder: $(Get-ApplicationDirectory)",
            "Settings: $(Get-AppSettingsRegistryPath)",
            "Profiles: $(Get-TVProfilesPath)"
        ) -join [Environment]::NewLine
        [System.Windows.Forms.MessageBox]::Show($form, $message, "About", "OK", "Information") | Out-Null
    })
    $resetSettingsItem.Add_Click({
        $answer = [System.Windows.Forms.MessageBox]::Show(
            $form,
            "Reset the saved folder, TV profile, tool paths, and all stored API keys for this Windows user?",
            "Reset settings",
            "YesNo",
            "Question"
        )
        if ($answer -eq [System.Windows.Forms.DialogResult]::Yes) {
            $registryPath = Get-AppSettingsRegistryPath
            if (Test-Path -LiteralPath $registryPath) {
                Remove-Item -LiteralPath $registryPath -Recurse -Force
            }
            Add-GuiLog -TextBox $txtLog -Message "Saved settings were reset. Restart the app to load defaults."
        }
    })

    $toolTip.SetToolTip($btnFolder, "Choose the folder to analyze. The last folder is remembered for this Windows user.")
    $toolTip.SetToolTip($btnSettings, "Tool paths, diagnostics, and saved app settings.")
    $toolTip.SetToolTip($btnAnalyze, "Scan the selected folder with ffprobe. No files are changed.")
    $toolTip.SetToolTip($btnScript, "Save the selected ffmpeg commands without running them.")
    $toolTip.SetToolTip($btnConvert, "Run only the chosen actions. Originals are never overwritten.")
    $toolTip.SetToolTip($btnPreview, "Show the exact ffmpeg commands before converting.")
    $toolTip.SetToolTip($comboFilter, "Filter the result list without running another analysis.")
    $toolTip.SetToolTip($btnSubtitles, "Find SRT subtitles, save them beside the video, or embed them in a new _fixed file.")

    $form.Add_FormClosing({
        & $saveCurrentSettings
    })

    $applyFilter = {
        $filter = $comboFilter.SelectedItem -as [string]
        foreach ($row in $grid.Rows) {
            if ($null -eq $row.Tag) { continue }
            $displayStatus = Get-DisplayStatus -Status $row.Tag.Status
            $visible = switch ($filter) {
                "Todos" { $true }
                "Requieren atención" { $row.Tag.Status -ne "OK" }
                "Correctos" { $row.Tag.Status -eq "OK" }
                default { $displayStatus -eq $filter }
            }
            $row.Visible = $visible
        }
    }

    $showSelectedDetails = {
        if ($grid.SelectedRows.Count -eq 0 -or $null -eq $grid.SelectedRows[0].Tag) {
            $txtDetails.Text = "Select a result to view streams, detected issues, and the selected action."
            return
        }
        $item = $grid.SelectedRows[0].Tag
        $duration = if ($null -ne $item.DurationSeconds) { (Format-TimeSpanShort -TimeSpan ([TimeSpan]::FromSeconds([double]$item.DurationSeconds))) } else { "Unknown" }
        $issues = if (@($item.Motivos).Count -gt 0) { @($item.Motivos) -join [Environment]::NewLine } else { "No compatibility issues detected." }
        $txtDetails.Text = @(
            "File: $($item.FilePath)",
            "Container: $($item.Container) | Video: $($item.VideoCodec) $($item.VideoProfile) $($item.Resolution) $($item.PixelFormat) | Duration: $duration | Size: $($item.SizeGB) GB",
            "Audio: $($item.AudioCodecs) | Subtitles: $($item.SubtitleCodecs)",
            "Recommendation: $($item.Accion)",
            "Selected action: $($item.Proceso)",
            "Issues: $issues"
        ) -join [Environment]::NewLine
    }

    $comboFilter.Add_SelectedIndexChanged({
        & $applyFilter
    })

    $grid.Add_SelectionChanged({
        & $showSelectedDetails
    })

    $grid.Add_CurrentCellDirtyStateChanged({
        if ($grid.IsCurrentCellDirty) {
            $grid.CommitEdit([System.Windows.Forms.DataGridViewDataErrorContexts]::Commit) | Out-Null
        }
    })

    $grid.Add_CellValueChanged({
        param($sender, $eventArgs)
        if ($eventArgs.RowIndex -lt 0 -or $eventArgs.ColumnIndex -lt 0) { return }
        if ($grid.Columns[$eventArgs.ColumnIndex].Name -ne "Elegir") { return }

        $row = $grid.Rows[$eventArgs.RowIndex]
        if ($null -eq $row.Tag) { return }

        $cell = $row.Cells["Elegir"]
        $label = $cell.Value -as [string]
        $map = $cell.Tag
        if ($null -eq $map -or [string]::IsNullOrWhiteSpace($label) -or -not $map.ContainsKey($label)) { return }

        $row.Tag.SelectedConversionType = $map[$label]
        $row.Tag.Proceso = Get-ConversionEffort -Item $row.Tag -ConversionType $row.Tag.SelectedConversionType
        $row.Cells["Proceso"].Value = $row.Tag.Proceso
        & $showSelectedDetails
    })

    $grid.Add_DataError({
        param($sender, $eventArgs)
        $eventArgs.ThrowException = $false
    })

    $setBusy = {
        param([bool]$Busy)
        $btnAnalyze.Enabled = -not $Busy
        $btnScript.Enabled = -not $Busy
        $btnConvert.Enabled = -not $Busy
        $btnCancel.Enabled = $Busy
        $btnExport.Enabled = -not $Busy
        $btnPreview.Enabled = -not $Busy
        $btnOpenFolder.Enabled = -not $Busy
        $btnSubtitles.Enabled = -not $Busy
        $btnInsertSrt.Enabled = -not $Busy
        $btnTracksBatch.Enabled = -not $Busy
        $btnExtractSubs.Enabled = -not $Busy
        $btnInsertSrtBatch.Enabled = -not $Busy
        $btnRenameSeries.Enabled = -not $Busy
        $btnFolder.Enabled = -not $Busy
        $btnSettings.Enabled = -not $Busy
        $comboBrand.Enabled = -not $Busy
        $comboProfile.Enabled = -not $Busy
        $comboFilter.Enabled = -not $Busy
        $chkSubfolders.Enabled = -not $Busy
        $btnProbe.Enabled = -not $Busy
        $btnFfmpeg.Enabled = -not $Busy
    }

    $btnCancel.Add_Click({
        $script:GuiCancelRequested = $true
        $btnCancel.Enabled = $false
        $labelProgress.Text = "Cancellation requested. The current operation will stop safely."
        Add-GuiLog -TextBox $txtLog -Message "Cancellation requested by user."
    })

    $btnTracksBatch.Add_Click({
        try {
            $selectedRows = @($grid.SelectedRows | Where-Object { $null -ne $_.Tag -and $_.Tag.Status -ne "ERROR" })
            if ($selectedRows.Count -eq 0) {
                [System.Windows.Forms.MessageBox]::Show($form, "Select one or more analyzed videos first.", "Tracks / batch action", "OK", "Information") | Out-Null
                return
            }

            $items = @($selectedRows | ForEach-Object { $_.Tag })
            $selection = Show-StreamBatchDialog -Owner $form -Items $items
            if ($null -eq $selection) { return }

            $missing = New-Object System.Collections.Generic.List[string]
            foreach ($item in $items) {
                foreach ($check in @(
                    [pscustomobject]@{ Type = "video"; Positions = $selection.VideoPositions },
                    [pscustomobject]@{ Type = "audio"; Positions = $selection.AudioPositions },
                    [pscustomobject]@{ Type = "subtitle"; Positions = $selection.SubtitlePositions }
                )) {
                    $streams = @(Get-StreamsOfType -Item $item -Type $check.Type)
                    foreach ($position in @($check.Positions)) {
                        if ($position -ge $streams.Count) {
                            $missing.Add("$($item.RelativePath): missing $($check.Type) track #$($position + 1)")
                        }
                    }
                }
            }
            if ($missing.Count -gt 0) {
                $message = "No changes were applied. All selected files must have the selected track positions.`r`n`r`n" + (($missing | Select-Object -First 12) -join "`r`n")
                if ($missing.Count -gt 12) { $message += "`r`n... and $($missing.Count - 12) more." }
                [System.Windows.Forms.MessageBox]::Show($form, $message, "Tracks differ between files", "OK", "Warning") | Out-Null
                return
            }

            foreach ($row in $selectedRows) {
                $item = $row.Tag
                $item.SelectedVideoStreamIndexes = @(Get-StreamsOfType -Item $item -Type "video" | ForEach-Object -Begin { $position = 0 } -Process {
                    $current = $position; $position++
                    if ($selection.VideoPositions -contains $current) { Get-PropertyValue -InputObject $_ -Name "index" }
                } | Where-Object { $null -ne $_ })
                $item.SelectedAudioStreamIndexes = @(Get-StreamsOfType -Item $item -Type "audio" | ForEach-Object -Begin { $position = 0 } -Process {
                    $current = $position; $position++
                    if ($selection.AudioPositions -contains $current) { Get-PropertyValue -InputObject $_ -Name "index" }
                } | Where-Object { $null -ne $_ })
                $item.SelectedSubtitleStreamIndexes = @(Get-StreamsOfType -Item $item -Type "subtitle" | ForEach-Object -Begin { $position = 0 } -Process {
                    $current = $position; $position++
                    if ($selection.SubtitlePositions -contains $current) { Get-PropertyValue -InputObject $_ -Name "index" }
                } | Where-Object { $null -ne $_ })
                $item.CustomConvertAudio = $selection.ConvertAudio
                $item.CustomConvertVideo = $selection.ConvertVideo
                $item.SelectedConversionType = "STREAMS"
                $item.Proceso = Get-ConversionEffort -Item $item -ConversionType "STREAMS"
                $row.Cells["Proceso"].Value = $item.Proceso

                $choiceCell = $row.Cells["Elegir"]
                $choiceMap = $choiceCell.Tag
                $customLabel = "Custom streams (batch)"
                if (-not $choiceMap.ContainsKey($customLabel)) {
                    [void]$choiceCell.Items.Add($customLabel)
                    $choiceMap[$customLabel] = "STREAMS"
                }
                $choiceCell.Value = $customLabel
            }

            $audioAction = if ($selection.ConvertAudio) { "selected audio will be converted to AC3" } else { "selected audio will be copied" }
            $subtitleAction = if ($selection.SubtitlePositions.Count -eq 0) { "all subtitles will be removed" } else { "only selected subtitles will be kept" }
            $labelProgress.Text = "Batch action ready: $audioAction; $subtitleAction. Preview or convert when ready."
            Add-GuiLog -TextBox $txtLog -Message "Custom stream selection applied to $($items.Count) file(s)."
            & $showSelectedDetails
        }
        catch {
            [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Tracks / batch action", "OK", "Error") | Out-Null
            Add-GuiLog -TextBox $txtLog -Message ("Track selection error: {0}" -f $_.Exception.Message)
        }
    })

    $btnExtractSubs.Add_Click({
        try {
            $selectedRows = @($grid.SelectedRows | Where-Object { $null -ne $_.Tag -and $_.Tag.Status -ne "ERROR" })
            if ($selectedRows.Count -eq 0) {
                [System.Windows.Forms.MessageBox]::Show($form, "Select one or more analyzed videos first.", "Extract subtitles", "OK", "Information") | Out-Null
                return
            }
            $items = @($selectedRows | ForEach-Object { $_.Tag })
            $choice = Show-SubtitleBatchExtractDialog -Owner $form -Items $items
            if ($null -eq $choice) { return }

            $textCodecs = @("subrip", "srt", "ass", "ssa", "webvtt", "mov_text", "text")
            $problems = New-Object System.Collections.Generic.List[string]
            $entries = New-Object System.Collections.Generic.List[object]
            foreach ($item in $items) {
                $streams = @(Get-StreamsOfType -Item $item -Type "subtitle")
                foreach ($position in @($choice.Positions)) {
                    if ($position -ge $streams.Count) {
                        $problems.Add("$($item.RelativePath): missing subtitle track #$($position + 1)")
                        continue
                    }
                    $stream = $streams[$position]
                    $codec = ((Get-PropertyValue -InputObject $stream -Name "codec_name" -Default "unknown") -as [string]).ToLowerInvariant()
                    if ($choice.ConvertToSrt -and $codec -notin $textCodecs) {
                        $problems.Add("$($item.RelativePath): subtitle track #$($position + 1) is $codec and needs OCR before it can become SRT")
                        continue
                    }
                    $entries.Add([pscustomobject]@{ Item = $item; Stream = $stream; Position = $position })
                }
            }
            if ($problems.Count -gt 0) {
                $message = "No files were extracted. Resolve these track-layout or OCR issues first:`r`n`r`n" + (($problems | Select-Object -First 12) -join "`r`n")
                if ($problems.Count -gt 12) { $message += "`r`n... and $($problems.Count - 12) more." }
                [System.Windows.Forms.MessageBox]::Show($form, $message, "Extract subtitles", "OK", "Warning") | Out-Null
                return
            }
            $mode = if ($choice.ConvertToSrt) { "as SRT" } else { "in their original format" }
            $answer = [System.Windows.Forms.MessageBox]::Show($form, "$($entries.Count) subtitle file(s) will be extracted $mode next to the videos. Continue?", "Confirm subtitle extraction", "YesNo", "Question")
            if ($answer -ne [System.Windows.Forms.DialogResult]::Yes) { return }

            & $setBusy $true
            $script:GuiCancelRequested = $false
            $ffmpegExe = Resolve-ToolPath -ToolPath $txtFfmpeg.Text -ToolName "Ffmpeg"
            $txtFfmpeg.Text = $ffmpegExe
            $progress.Value = 0
            $completed = 0
            foreach ($entry in $entries) {
                if ($script:GuiCancelRequested) { throw "Subtitle extraction cancelled by user." }
                $plan = New-SubtitleExtractPlan -Item $entry.Item -Stream $entry.Stream -Position $entry.Position -ConvertToSrt $choice.ConvertToSrt -FfmpegExe $ffmpegExe
                Add-GuiLog -TextBox $txtLog -Message $plan.Command
                $labelProgress.Text = "Extracting subtitle $($completed + 1) of $($entries.Count)..."
                $result = Invoke-FfmpegPlan -FfmpegExe $ffmpegExe -Plan $plan -Item $entry.Item -OnFileProgress {
                    param($FilePercent)
                    $overall = (($completed + ($FilePercent / 100.0)) / $entries.Count) * 100
                    $progress.Value = [Math]::Min(100, [int]$overall)
                    [System.Windows.Forms.Application]::DoEvents()
                } -OnShouldCancel { $script:GuiCancelRequested }
                if ($result.Cancelled) { throw "Subtitle extraction cancelled by user." }
                if ($result.ExitCode -ne 0) { throw "ffmpeg failed with code $($result.ExitCode) while extracting subtitles from $($entry.Item.RelativePath)." }
                $completed++
                Add-GuiLog -TextBox $txtLog -Message "Extracted: $($plan.OutputPath)"
            }
            $progress.Value = 100
            $labelProgress.Text = "Extracted $completed subtitle file(s). Originals remain unchanged."
        }
        catch {
            if ($_.Exception.Message -match "cancelled by user") {
                $labelProgress.Text = "Subtitle extraction cancelled. Completed subtitle files were kept."
                Add-GuiLog -TextBox $txtLog -Message "Subtitle extraction cancelled."
            }
            else {
                [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Extract subtitles", "OK", "Error") | Out-Null
                Add-GuiLog -TextBox $txtLog -Message ("Subtitle extraction error: {0}" -f $_.Exception.Message)
            }
        }
        finally {
            & $setBusy $false
        }
    })

    $btnInsertSrtBatch.Add_Click({
        try {
            $selectedRows = @($grid.SelectedRows | Where-Object { $null -ne $_.Tag -and $_.Tag.Status -ne "ERROR" })
            if ($selectedRows.Count -eq 0) {
                [System.Windows.Forms.MessageBox]::Show($form, "Select one or more analyzed videos first.", "Insert SRT batch", "OK", "Information") | Out-Null
                return
            }
            $items = @($selectedRows | ForEach-Object { $_.Tag })
            $folderPicker = New-Object System.Windows.Forms.FolderBrowserDialog
            $folderPicker.Description = "Choose the folder containing the SRT files for this season"
            $folderPicker.SelectedPath = Split-Path -Path $items[0].FilePath -Parent
            if ($folderPicker.ShowDialog($form) -ne [System.Windows.Forms.DialogResult]::OK) { return }
            $matches = @(Find-BatchSrtMatches -Items $items -SubtitleFolder $folderPicker.SelectedPath)
            if (-not (Show-BatchSrtPreviewDialog -Owner $form -Matches $matches)) { return }
            $options = Show-LocalSrtEmbedOptionsDialog -Owner $form
            if ($null -eq $options) { return }
            $matched = @($matches | Where-Object { -not [string]::IsNullOrWhiteSpace($_.SrtPath) })
            if ($matched.Count -eq 0) { return }

            & $setBusy $true
            $script:GuiCancelRequested = $false
            $ffmpegExe = Resolve-ToolPath -ToolPath $txtFfmpeg.Text -ToolName "Ffmpeg"
            $txtFfmpeg.Text = $ffmpegExe
            $progress.Value = 0
            $completed = 0
            foreach ($match in $matched) {
                if ($script:GuiCancelRequested) { throw "Batch SRT insertion cancelled by user." }
                $plan = New-SubtitleEmbedPlan -Item $match.Item -SrtPath $match.SrtPath -Language $options.Language -RemoveBitmapSubtitles $false -RemoveAllSubtitles $options.ReplaceAll -SubtitleTitle "Imported batch SRT" -FfmpegExe $ffmpegExe
                Add-GuiLog -TextBox $txtLog -Message $plan.Command
                $labelProgress.Text = "Inserting SRT $($completed + 1) of $($matched.Count)..."
                $result = Invoke-FfmpegPlan -FfmpegExe $ffmpegExe -Plan $plan -Item $match.Item -OnFileProgress {
                    param($FilePercent)
                    $overall = (($completed + ($FilePercent / 100.0)) / $matched.Count) * 100
                    $progress.Value = [Math]::Min(100, [int]$overall)
                    [System.Windows.Forms.Application]::DoEvents()
                } -OnShouldCancel { $script:GuiCancelRequested }
                if ($result.Cancelled) { throw "Batch SRT insertion cancelled by user." }
                if ($result.ExitCode -ne 0) { throw "ffmpeg failed with code $($result.ExitCode) while inserting a subtitle in $($match.Item.RelativePath)." }
                $completed++
                Add-GuiLog -TextBox $txtLog -Message "Created: $($plan.OutputPath)"
            }
            $progress.Value = 100
            $labelProgress.Text = "Inserted SRT files in $completed video(s). Originals remain unchanged."
        }
        catch {
            if ($_.Exception.Message -match "cancelled by user") {
                $labelProgress.Text = "Batch SRT insertion cancelled. Completed _fixed files were kept."
                Add-GuiLog -TextBox $txtLog -Message "Batch SRT insertion cancelled."
            }
            else {
                [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Insert SRT batch", "OK", "Error") | Out-Null
                Add-GuiLog -TextBox $txtLog -Message ("Batch SRT insertion error: {0}" -f $_.Exception.Message)
            }
        }
        finally {
            & $setBusy $false
        }
    })

    $btnRenameSeries.Add_Click({
        try {
            $selectedRows = @($grid.SelectedRows | Where-Object { $null -ne $_.Tag -and $_.Tag.Status -ne "ERROR" })
            if ($selectedRows.Count -eq 0) {
                [System.Windows.Forms.MessageBox]::Show($form, "Select one or more analyzed episodes first.", "Rename series batch", "OK", "Information") | Out-Null
                return
            }
            $items = @($selectedRows | ForEach-Object { $_.Tag })
            $hint = Get-SeriesNameHint -Path $items[0].FilePath
            $provider = Show-RenameProviderDialog -Owner $form
            if ($null -eq $provider) { return }
            $entries = @()
            $seriesName = $hint
            $sourceLabel = 'Manual naming template. No online metadata was used.'
            if ($provider -in @('TVmaze', 'TMDb', 'TheTVDB', 'OMDb')) {
                $providerApiKey = ''
                $theTvdbSubscriberPin = ''
                if ($provider -ne 'TVmaze') {
                    $providerApiKey = switch ($provider) {
                        'TMDb' { Get-TmdbApiKey; break }
                        'TheTVDB' { Get-TheTvdbApiKey; break }
                        'OMDb' { Get-OmdbApiKey; break }
                    }
                    if ($provider -eq 'TheTVDB') { $theTvdbSubscriberPin = Get-TheTvdbSubscriberPin }
                    if ([string]::IsNullOrWhiteSpace($providerApiKey)) {
                        $credentialMessage = if ($provider -eq 'TheTVDB') { 'TheTVDB needs a configured project API key. Add it in Settings, then try again.' } else { "$provider needs your personal API key. Add it in Settings, then try again." }
                        [System.Windows.Forms.MessageBox]::Show($form, $credentialMessage, "$provider API key required", "OK", "Information") | Out-Null
                        return
                    }
                }
                try {
                    $show = Show-TVmazeSeriesSearchDialog -Owner $form -InitialQuery $hint -Provider $provider -ApiKey $providerApiKey -TheTvdbSubscriberPin $theTvdbSubscriberPin
                    if ($null -ne $show) {
                        $labelProgress.Text = "Loading episode names from $provider..."; [System.Windows.Forms.Application]::DoEvents()
                        $episodes = switch ($provider) {
                            'TMDb' { @(Get-TmdbShowEpisodes -ShowId ([int](Get-PropertyValue -InputObject $show -Name 'id')) -Items $items -ApiKey $providerApiKey); break }
                            'TheTVDB' { @(Get-TheTvdbShowEpisodes -ShowId ([int](Get-PropertyValue -InputObject $show -Name 'id')) -Items $items -ApiKey $providerApiKey -SubscriberPin $theTvdbSubscriberPin); break }
                            'OMDb' { @(Get-OmdbShowEpisodes -ShowId ((Get-PropertyValue -InputObject $show -Name 'id') -as [string]) -Items $items -ApiKey $providerApiKey); break }
                            default { @(Get-TVmazeShowEpisodes -ShowId ([int](Get-PropertyValue -InputObject $show -Name 'id'))) }
                        }
                        $seriesName = (Get-PropertyValue -InputObject $show -Name 'name' -Default 'Series') -as [string]
                        $entries = @(New-TVmazeRenamePreview -Items $items -Show $show -Episodes $episodes)
                        $sourceLabel = switch ($provider) {
                            'TMDb' { 'TMDb metadata requested in Spanish when available.' }
                            'TheTVDB' { 'TheTVDB episode metadata.' }
                            'OMDb' { 'OMDb/IMDb-based episode metadata.' }
                            default { 'TVmaze metadata: CC BY-SA.' }
                        }
                    }
                }
                catch {
                    Add-GuiLog -TextBox $txtLog -Message ("$provider rename lookup failed: {0}" -f $_.Exception.Message)
                }
                if ($entries.Count -eq 0) {
                    $manualAnswer = [System.Windows.Forms.MessageBox]::Show($form, "$provider returned no usable series or could not be reached. Use manual naming instead?", "$provider unavailable", "YesNo", "Question")
                    if ($manualAnswer -ne [System.Windows.Forms.DialogResult]::Yes) { return }
                    $provider = 'Manual'
                }
            }
            if ($provider -eq 'Manual') {
                $manual = Show-ManualRenameOptionsDialog -Owner $form -InitialSeriesName $hint
                if ($null -eq $manual) { return }
                $seriesName = $manual.SeriesName
                $entries = @(New-ManualRenamePreview -Items $items -SeriesName $manual.SeriesName -Format $manual.Format)
                $sourceLabel = 'Manual naming template. No online metadata was used.'
            }
            if (-not (Show-TVmazeRenamePreviewDialog -Owner $form -Entries $entries -SeriesName $seriesName -SourceLabel $sourceLabel)) { return }
            $ready = @($entries | Where-Object { $_.Status -eq 'Ready' })
            if ($ready.Count -eq 0) { return }
            $answer = [System.Windows.Forms.MessageBox]::Show($form, "$($ready.Count) original file name(s) will be changed. This does not alter the video content and does not overwrite files. Continue?", "Confirm rename", "YesNo", "Warning")
            if ($answer -ne [System.Windows.Forms.DialogResult]::Yes) { return }

            $root = (Resolve-Path -LiteralPath $txtFolder.Text -ErrorAction Stop).Path
            & $setBusy $true
            $script:GuiCancelRequested = $false
            $completed = 0
            foreach ($entry in $ready) {
                if ($script:GuiCancelRequested) { throw "Batch rename cancelled by user." }
                Move-Item -LiteralPath $entry.Item.FilePath -Destination $entry.TargetPath -ErrorAction Stop
                $entry.Item.FilePath = $entry.TargetPath
                $entry.Item.FileName = [IO.Path]::GetFileName($entry.TargetPath)
                $entry.Item.RelativePath = Get-RelativePathSafe -RootPath $root -FilePath $entry.TargetPath
                foreach ($row in $grid.Rows) {
                    if ($row.Tag -eq $entry.Item) { $row.Cells['Archivo'].Value = $entry.Item.RelativePath; break }
                }
                $completed++
                $progress.Value = [Math]::Min(100, [int](($completed / $ready.Count) * 100))
                $labelProgress.Text = "Renaming $completed of $($ready.Count)..."
                Add-GuiLog -TextBox $txtLog -Message "Renamed: $($entry.Item.FileName)"
                [System.Windows.Forms.Application]::DoEvents()
            }
            $progress.Value = 100
            $labelProgress.Text = "Renamed $completed file(s)."
            & $showSelectedDetails
        }
        catch {
            if ($_.Exception.Message -match "cancelled by user") {
                $labelProgress.Text = "Batch rename cancelled. Already renamed files were kept with their new names."
                Add-GuiLog -TextBox $txtLog -Message "Batch rename cancelled."
            }
            else {
                [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Rename series batch", "OK", "Error") | Out-Null
                Add-GuiLog -TextBox $txtLog -Message ("Batch rename error: {0}" -f $_.Exception.Message)
            }
        }
        finally {
            & $setBusy $false
        }
    })

    $btnInsertSrt.Add_Click({
        try {
            if ($grid.SelectedRows.Count -ne 1 -or $null -eq $grid.SelectedRows[0].Tag) {
                [System.Windows.Forms.MessageBox]::Show($form, "Select exactly one analyzed video first.", "Insert local SRT", "OK", "Information") | Out-Null
                return
            }
            $item = $grid.SelectedRows[0].Tag
            $picker = New-Object System.Windows.Forms.OpenFileDialog
            $picker.Title = "Choose an SRT subtitle file"
            $picker.Filter = "SubRip subtitles (*.srt)|*.srt|All files (*.*)|*.*"
            $picker.Multiselect = $false
            $picker.InitialDirectory = Split-Path -Path $item.FilePath -Parent
            if ($picker.ShowDialog($form) -ne [System.Windows.Forms.DialogResult]::OK) { return }
            $srtPath = $picker.FileName
            if ([IO.Path]::GetExtension($srtPath).ToLowerInvariant() -ne ".srt") {
                [System.Windows.Forms.MessageBox]::Show($form, "Choose an .srt subtitle file.", "Insert local SRT", "OK", "Warning") | Out-Null
                return
            }
            $options = Show-LocalSrtEmbedOptionsDialog -Owner $form
            if ($null -eq $options) { return }

            & $setBusy $true
            $script:GuiCancelRequested = $false
            $ffmpegExe = Resolve-ToolPath -ToolPath $txtFfmpeg.Text -ToolName "Ffmpeg"
            $txtFfmpeg.Text = $ffmpegExe
            $plan = New-SubtitleEmbedPlan -Item $item -SrtPath $srtPath -Language $options.Language -RemoveBitmapSubtitles $false -RemoveAllSubtitles $options.ReplaceAll -SubtitleTitle "Imported SRT" -FfmpegExe $ffmpegExe
            Add-GuiLog -TextBox $txtLog -Message $plan.Command
            $progress.Value = 0
            $labelProgress.Text = "Inserting local SRT in a new _fixed file..."
            $result = Invoke-FfmpegPlan -FfmpegExe $ffmpegExe -Plan $plan -Item $item -OnFileProgress {
                param($FilePercent)
                $progress.Value = [Math]::Min(100, [int]$FilePercent)
                $labelProgress.Text = "Inserting SRT - $([int]$FilePercent)%"
                [System.Windows.Forms.Application]::DoEvents()
            } -OnShouldCancel { $script:GuiCancelRequested }
            if ($result.Cancelled) {
                Add-GuiLog -TextBox $txtLog -Message "Local SRT insertion cancelled. The partial _fixed output was removed."
                $labelProgress.Text = "Local SRT insertion cancelled."
                return
            }
            if ($result.ExitCode -ne 0) { throw "ffmpeg failed with code $($result.ExitCode) while inserting the local SRT." }
            $progress.Value = 100
            $labelProgress.Text = "Created $([IO.Path]::GetFileName($plan.OutputPath)). Originals remain unchanged."
            Add-GuiLog -TextBox $txtLog -Message "Created: $($plan.OutputPath)"
        }
        catch {
            [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Insert local SRT", "OK", "Error") | Out-Null
            Add-GuiLog -TextBox $txtLog -Message ("Local SRT error: {0}" -f $_.Exception.Message)
        }
        finally {
            & $setBusy $false
        }
    })

    $btnSubtitles.Add_Click({
        try {
            if ($grid.SelectedRows.Count -ne 1 -or $null -eq $grid.SelectedRows[0].Tag) {
                [System.Windows.Forms.MessageBox]::Show($form, "Select exactly one analyzed video first.", "Subtitle search", "OK", "Information") | Out-Null
                return
            }
            $apiKey = Get-OpenSubtitlesApiKey
            if ([string]::IsNullOrWhiteSpace($apiKey)) {
                [System.Windows.Forms.MessageBox]::Show($form, "Set your OpenSubtitles API key in Settings before searching.", "OpenSubtitles API key required", "OK", "Information") | Out-Null
                return
            }

            $item = $grid.SelectedRows[0].Tag
            $choice = Show-OpenSubtitlesSearchDialog -Owner $form -Item $item -ApiKey $apiKey
            if ($null -eq $choice) { return }

            $srtPath = Save-OpenSubtitleAsSrt -ApiKey $apiKey -Result $choice.Result -VideoPath $item.FilePath -Language $choice.Language
            Add-GuiLog -TextBox $txtLog -Message "Subtitle saved: $srtPath"
            if ($choice.Mode -eq "External") {
                $labelProgress.Text = "External SRT saved. Plex can detect it after refreshing the library."
                return
            }

            & $setBusy $true
            $script:GuiCancelRequested = $false
            $ffmpegExe = Resolve-ToolPath -ToolPath $txtFfmpeg.Text -ToolName "Ffmpeg"
            $txtFfmpeg.Text = $ffmpegExe
            $plan = New-SubtitleEmbedPlan -Item $item -SrtPath $srtPath -Language $choice.Language -RemoveBitmapSubtitles $choice.RemoveBitmapSubtitles -RemoveAllSubtitles $choice.RemoveAllSubtitles -FfmpegExe $ffmpegExe
            Add-GuiLog -TextBox $txtLog -Message $plan.Command
            $progress.Value = 0
            $labelProgress.Text = "Embedding SRT in a new _fixed file..."
            $result = Invoke-FfmpegPlan -FfmpegExe $ffmpegExe -Plan $plan -Item $item -OnFileProgress {
                param($FilePercent)
                $progress.Value = [Math]::Min(100, [int]$FilePercent)
                $labelProgress.Text = "Embedding SRT - $([int]$FilePercent)%"
                [System.Windows.Forms.Application]::DoEvents()
            } -OnShouldCancel { $script:GuiCancelRequested }
            if ($result.Cancelled) {
                Add-GuiLog -TextBox $txtLog -Message "Subtitle embedding cancelled. The partial _fixed output was removed."
                $labelProgress.Text = "Subtitle embedding cancelled."
                return
            }
            if ($result.ExitCode -ne 0) { throw "ffmpeg failed with code $($result.ExitCode) while embedding the subtitle." }
            $progress.Value = 100
            $labelProgress.Text = "Created $([IO.Path]::GetFileName($plan.OutputPath)). Originals remain unchanged."
            Add-GuiLog -TextBox $txtLog -Message "Created: $($plan.OutputPath)"
        }
        catch {
            [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Subtitle search", "OK", "Error") | Out-Null
            Add-GuiLog -TextBox $txtLog -Message ("Subtitle error: {0}" -f $_.Exception.Message)
        }
        finally {
            & $setBusy $false
        }
    })

    $getSelectedConvertibleItems = {
        $selectedItems = @()
        foreach ($row in $grid.SelectedRows) {
            if ($null -eq $row.Tag) { continue }

            $choiceCell = $row.Cells["Elegir"]
            $label = $choiceCell.Value -as [string]
            $map = $choiceCell.Tag
            if ($null -ne $map -and -not [string]::IsNullOrWhiteSpace($label) -and $map.ContainsKey($label)) {
                $row.Tag.SelectedConversionType = $map[$label]
                $row.Tag.Proceso = Get-ConversionEffort -Item $row.Tag -ConversionType $row.Tag.SelectedConversionType
            }

            if ($row.Tag.SelectedConversionType -ne "NONE") {
                $selectedItems += $row.Tag
            }
        }
        return @($selectedItems)
    }

    $btnAnalyze.Add_Click({
        try {
            & $setBusy $true
            $script:GuiCancelRequested = $false
            $grid.Rows.Clear()
            $txtLog.Clear()
            $txtDetails.Text = "Analysis in progress..."
            $progress.Value = 0
            $labelProgress.Text = "Preparing analysis..."
            & $saveCurrentSettings

            $root = (Resolve-Path -LiteralPath $txtFolder.Text -ErrorAction Stop).Path
            $probeExe = Resolve-ToolPath -ToolPath $txtProbe.Text -ToolName "Ffprobe"
            $txtProbe.Text = $probeExe
            $labelTools.Text = "Tools: ffprobe ready"
            Add-GuiLog -TextBox $txtLog -Message "Starting analysis in $root"
            $profileKey = "$(($comboBrand.SelectedItem -as [string]))|$(($comboProfile.SelectedItem -as [string]))"
            $selectedProfileId = if ($profileNameToId.ContainsKey($profileKey)) { $profileNameToId[$profileKey] } else { "samsung_tizen_qled" }
            $selectedProfile = @($tvProfiles | Where-Object { $_.id -eq $selectedProfileId } | Select-Object -First 1)
            if ($selectedProfile.Count -eq 0) { $selectedProfile = @($tvProfiles | Select-Object -First 1) }
            Add-GuiLog -TextBox $txtLog -Message "TV profile: $($selectedProfile[0].name)"

            $analysisStart = Get-Date
            $script:GuiResults = @(Invoke-VideoAnalysis -RootPath $root -FfprobeExe $probeExe -Extensions $Extensions -IncludeSubfolders ([bool]$chkSubfolders.Checked) -Profile $selectedProfile[0] -OnProgress {
                param($Index, $Total, $Path)
                if ($Total -gt 0) {
                    $progress.Value = [Math]::Min(100, [int](($Index / $Total) * 100))
                    $elapsed = (Get-Date) - $analysisStart
                    $remaining = if ($Index -gt 0) { [TimeSpan]::FromSeconds(($elapsed.TotalSeconds / $Index) * ($Total - $Index)) } else { [TimeSpan]::Zero }
                    $labelProgress.Text = "Analyzing $Index of $Total - ETA $(Format-TimeSpanShort -TimeSpan $remaining)"
                }
                [System.Windows.Forms.Application]::DoEvents()
            } -OnLog {
                param($Message)
                Add-GuiLog -TextBox $txtLog -Message $Message
                [System.Windows.Forms.Application]::DoEvents()
            } -OnShouldCancel { $script:GuiCancelRequested })

            foreach ($item in $script:GuiResults) {
                $selectedLabel = Get-ConversionChoiceLabel -Item $item -Type $item.SelectedConversionType
                $rowIndex = $grid.Rows.Add($item.RelativePath, (Get-DisplayStatus -Status $item.Status), $item.Proceso, $selectedLabel)
                $grid.Rows[$rowIndex].Tag = $item
                $choiceCell = New-Object System.Windows.Forms.DataGridViewComboBoxCell
                $choiceMap = @{}
                foreach ($choice in @(Get-AvailableConversionChoices -Item $item)) {
                    [void]$choiceCell.Items.Add($choice.Label)
                    $choiceMap[$choice.Label] = $choice.Type
                }
                $choiceCell.Value = $selectedLabel
                $choiceCell.Tag = $choiceMap
                $choiceCell.FlatStyle = "Flat"
                $choiceCell.Style.BackColor = $panelBg
                $choiceCell.Style.ForeColor = $textMain
                $choiceCell.Style.SelectionBackColor = [System.Drawing.Color]::FromArgb(37, 99, 235)
                $choiceCell.Style.SelectionForeColor = [System.Drawing.Color]::White
                $grid.Rows[$rowIndex].Cells["Elegir"] = $choiceCell
                Set-GridRowStyle -Row $grid.Rows[$rowIndex] -Status $item.Status
            }

            & $updateDashboardSummary
            & $applyFilter
            & $showSelectedDetails
            Add-GuiLog -TextBox $txtLog -Message ("Analysis completed: {0} file(s)." -f $script:GuiResults.Count)
            $progress.Value = 100
            $labelProgress.Text = "Analysis complete: $($script:GuiResults.Count) file(s)."
        }
        catch {
            if ($_.Exception.Message -match "cancelled by user") {
                Add-GuiLog -TextBox $txtLog -Message "Analysis cancelled."
                $labelProgress.Text = "Analysis cancelled."
            }
            else {
                [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Error", "OK", "Error") | Out-Null
                Add-GuiLog -TextBox $txtLog -Message ("ERROR: {0}" -f $_.Exception.Message)
                $labelProgress.Text = "Analysis failed."
            }
        }
        finally {
            & $setBusy $false
        }
    })

    $btnExport.Add_Click({
        try {
            if (@($script:GuiResults).Count -eq 0) {
                [System.Windows.Forms.MessageBox]::Show($form, "Run Analyze first.", "No results", "OK", "Information") | Out-Null
                return
            }
            $root = (Resolve-Path -LiteralPath $txtFolder.Text -ErrorAction Stop).Path
            $reports = Export-CompatibilityReports -Items $script:GuiResults -RootPath $root -OutputDirectory $root
            Add-GuiLog -TextBox $txtLog -Message "TXT: $($reports.Txt)"
            Add-GuiLog -TextBox $txtLog -Message "CSV: $($reports.Csv)"
            Add-GuiLog -TextBox $txtLog -Message "JSON: $($reports.Json)"
        }
        catch {
            [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Error", "OK", "Error") | Out-Null
        }
    })

    $btnScript.Add_Click({
        try {
            if (@($script:GuiResults).Count -eq 0) {
                [System.Windows.Forms.MessageBox]::Show($form, "Run Analyze first.", "No results", "OK", "Information") | Out-Null
                return
            }
            $root = (Resolve-Path -LiteralPath $txtFolder.Text -ErrorAction Stop).Path
            $ffmpegExe = Resolve-ToolPath -ToolPath $txtFfmpeg.Text -ToolName "Ffmpeg"
            $txtFfmpeg.Text = $ffmpegExe
            $labelTools.Text = "Tools: ffmpeg ready"
            $outputRoot = $root
            $scriptPath = Export-ConversionScript -Items $script:GuiResults -RootPath $root -OutputRoot $outputRoot -FfmpegExe $ffmpegExe
            Add-GuiLog -TextBox $txtLog -Message "Command script saved: $scriptPath"
        }
        catch {
            [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Error", "OK", "Error") | Out-Null
        }
    })

    $btnPreview.Add_Click({
        try {
            $selectedItems = @(& $getSelectedConvertibleItems)
            if ($selectedItems.Count -eq 0) {
                [System.Windows.Forms.MessageBox]::Show($form, "Select rows with a chosen conversion action first.", "No commands", "OK", "Information") | Out-Null
                return
            }

            $root = (Resolve-Path -LiteralPath $txtFolder.Text -ErrorAction Stop).Path
            $ffmpegExe = Resolve-ToolPath -ToolPath $txtFfmpeg.Text -ToolName "Ffmpeg"
            $txtFfmpeg.Text = $ffmpegExe
            $labelTools.Text = "Tools: ffmpeg ready"
            Add-GuiLog -TextBox $txtLog -Message "Previewing commands:"
            foreach ($item in $selectedItems) {
                $plan = New-ConversionPlan -Item $item -RootPath $root -OutputRoot $root -FfmpegExe $ffmpegExe
                if ($null -ne $plan) {
                    Add-GuiLog -TextBox $txtLog -Message ("[{0}] {1}" -f $plan.Label, $item.RelativePath)
                    Add-GuiLog -TextBox $txtLog -Message $plan.Command
                }
            }
        }
        catch {
            [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Error", "OK", "Error") | Out-Null
        }
    })

    $btnOpenFolder.Add_Click({
        try {
            $root = (Resolve-Path -LiteralPath $txtFolder.Text -ErrorAction Stop).Path
            Start-Process explorer.exe -ArgumentList @($root)
        }
        catch {
            [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Error", "OK", "Error") | Out-Null
        }
    })

    $btnConvert.Add_Click({
        try {
            if ($grid.SelectedRows.Count -eq 0) {
                [System.Windows.Forms.MessageBox]::Show($form, "Select one or more convertible rows.", "Selection required", "OK", "Information") | Out-Null
                return
            }

            $selectedItems = @(& $getSelectedConvertibleItems)

            if ($selectedItems.Count -eq 0) {
                [System.Windows.Forms.MessageBox]::Show($form, "Selected rows are set to 'Do not convert' or have no chosen action.", "No conversion", "OK", "Information") | Out-Null
                return
            }

            $answer = [System.Windows.Forms.MessageBox]::Show(
                $form,
                "$($selectedItems.Count) file(s) will be converted next to the original with the _fixed suffix. Originals will not be overwritten. Continue?",
                "Confirm conversion",
                "YesNo",
                "Warning"
            )
            if ($answer -ne [System.Windows.Forms.DialogResult]::Yes) { return }

            & $setBusy $true
            $script:GuiCancelRequested = $false
            $root = (Resolve-Path -LiteralPath $txtFolder.Text -ErrorAction Stop).Path
            $ffmpegExe = Resolve-ToolPath -ToolPath $txtFfmpeg.Text -ToolName "Ffmpeg"
            $txtFfmpeg.Text = $ffmpegExe
            $labelTools.Text = "Tools: ffmpeg ready"
            $outputRoot = $root
            $progress.Value = 0
            $labelProgress.Text = "Preparing conversion queue..."
            $conversionStart = Get-Date

            $converted = Invoke-ConversionPlans -Items $selectedItems -RootPath $root -OutputRoot $outputRoot -FfmpegExe $ffmpegExe -OnProgress {
                param($Index, $Total, $Path, $FilePercent)
                if ($Total -gt 0) {
                    if ($null -eq $FilePercent) { $FilePercent = 0 }
                    $overall = ((($Index - 1) + ([double]$FilePercent / 100.0)) / $Total) * 100
                    $progress.Value = [Math]::Min(100, [int]$overall)
                    $elapsed = (Get-Date) - $conversionStart
                    $completedUnits = ($Index - 1) + ([double]$FilePercent / 100.0)
                    $remaining = if ($completedUnits -gt 0) { [TimeSpan]::FromSeconds(($elapsed.TotalSeconds / $completedUnits) * ($Total - $completedUnits)) } else { [TimeSpan]::Zero }
                    $labelProgress.Text = "Converting $Index of $Total - $([int]$FilePercent)% current file - ETA $(Format-TimeSpanShort -TimeSpan $remaining)"
                }
                [System.Windows.Forms.Application]::DoEvents()
            } -OnLog {
                param($Message)
                Add-GuiLog -TextBox $txtLog -Message $Message
                [System.Windows.Forms.Application]::DoEvents()
            } -OnShouldCancel { $script:GuiCancelRequested }

            Add-GuiLog -TextBox $txtLog -Message "Conversion completed: $converted file(s)."
            $progress.Value = 100
            $labelProgress.Text = "Conversion complete: $converted file(s). Originals were not modified."
        }
        catch {
            if ($_.Exception.Message -match "cancelled by user") {
                Add-GuiLog -TextBox $txtLog -Message "Conversion cancelled. Completed _fixed files were kept and the active partial output was removed; originals remain unchanged."
                $labelProgress.Text = "Conversion cancelled. Originals remain unchanged."
            }
            else {
                [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Error", "OK", "Error") | Out-Null
                Add-GuiLog -TextBox $txtLog -Message ("ERROR: {0}" -f $_.Exception.Message)
                $labelProgress.Text = "Conversion failed."
            }
        }
        finally {
            & $setBusy $false
        }
    })

    [void]$form.ShowDialog()
}

$runningAsPackagedExe = Test-RunningAsPackagedExe
if ($runningAsPackagedExe) {
    $Gui = $true
}

if ($BridgeGetSettings -or $BridgeSaveSettings) {
    try {
        $settings = Read-AppSettings
        if ($BridgeSaveSettings) {
            if (-not [string]::IsNullOrWhiteSpace($BridgeFfmpegPath)) { $settings.FfmpegPath = $BridgeFfmpegPath.Trim() }
            if (-not [string]::IsNullOrWhiteSpace($BridgeFfprobePath)) { $settings.FfprobePath = $BridgeFfprobePath.Trim() }
            if ($BridgeSetPostConversionValidation) { $settings.PostConversionValidation = [bool]$BridgePostConversionValidation }
            if ($BridgeSetPostConversionValidation -or $BridgeFfmpegPath -or $BridgeFfprobePath) {
                Save-AppSettings -Settings $settings
            }
            if ($BridgeClearOpenSubtitlesApiKey) { Set-OpenSubtitlesApiKey -ApiKey '' }
            elseif ($BridgeSetOpenSubtitlesApiKey) { Set-OpenSubtitlesApiKey -ApiKey $BridgeOpenSubtitlesApiKey }
            if ($BridgeSetTmdbApiKey) { Set-TmdbApiKey -ApiKey $BridgeTmdbApiKey }
            if ($BridgeSetTheTvdbApiKey) { Set-TheTvdbApiKey -ApiKey $BridgeTheTvdbApiKey }
            if ($BridgeSetTheTvdbSubscriberPin) { Set-TheTvdbSubscriberPin -SubscriberPin $BridgeTheTvdbSubscriberPin }
            if ($BridgeSetOmdbApiKey) { Set-OmdbApiKey -ApiKey $BridgeOmdbApiKey }
        }
        $ffmpegDetected = try { Resolve-ToolPath -ToolPath $settings.FfmpegPath -ToolName 'Ffmpeg' } catch { "No encontrado: $($_.Exception.Message)" }
        $ffprobeDetected = try { Resolve-ToolPath -ToolPath $settings.FfprobePath -ToolName 'Ffprobe' } catch { "No encontrado: $($_.Exception.Message)" }
        [pscustomobject]@{
            FfmpegPath = $settings.FfmpegPath
            FfprobePath = $settings.FfprobePath
            FfmpegDetected = $ffmpegDetected
            FfprobeDetected = $ffprobeDetected
            HasOpenSubtitlesApiKey = (-not [string]::IsNullOrWhiteSpace((Get-OpenSubtitlesApiKey)))
            HasTmdbApiKey = (-not [string]::IsNullOrWhiteSpace((Get-TmdbApiKey)))
            HasTheTvdbApiKey = (-not [string]::IsNullOrWhiteSpace((Get-TheTvdbApiKey)))
            HasTheTvdbSubscriberPin = (-not [string]::IsNullOrWhiteSpace((Get-TheTvdbSubscriberPin)))
            HasOmdbApiKey = (-not [string]::IsNullOrWhiteSpace((Get-OmdbApiKey)))
            PostConversionValidation = [bool]$settings.PostConversionValidation
        } | ConvertTo-Json -Compress
    }
    catch { [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Compress; exit 1 }
    return
}

if ($BridgeSearchOpenSubtitles -or $BridgeDownloadOpenSubtitle) {
    try {
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -ne 1) { throw 'Select exactly one video for OpenSubtitles search.' }
        $videoPath = (Resolve-Path -LiteralPath $BridgeFilePath[0] -ErrorAction Stop).Path
        $apiKey = Get-OpenSubtitlesApiKey
        if ([string]::IsNullOrWhiteSpace($apiKey)) { throw 'Set your personal OpenSubtitles API key in Subtitle tools before searching.' }
        if ($BridgeSearchOpenSubtitles) {
            $results = @(Get-OpenSubtitlesResults -ApiKey $apiKey -FilePath $videoPath -Language $BridgeSearchLanguage)
            [pscustomobject]@{ Results = @($results) } | ConvertTo-Json -Depth 6 -Compress
            return
        }
        if ($BridgeSubtitleFileId -le 0) { throw 'No OpenSubtitles result was selected.' }
        $result = [pscustomobject]@{ FileId = $BridgeSubtitleFileId; Forced = [bool]$BridgeSubtitleForced; HearingImpaired = [bool]$BridgeSubtitleHearingImpaired }
        $outputPath = Save-OpenSubtitleAsSrt -ApiKey $apiKey -Result $result -VideoPath $videoPath -Language $BridgeSearchLanguage
        [pscustomobject]@{ OutputPath = $outputPath } | ConvertTo-Json -Compress
    }
    catch { [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Compress; exit 1 }
    return
}

if ($BridgePreviewManualRename -or $BridgeApplyManualRename) {
    try {
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -eq 0) { throw 'No episodes were selected for rename.' }
        if ([string]::IsNullOrWhiteSpace($BridgeSeriesName)) { throw 'Enter a series name before building the rename preview.' }
        $items = @($BridgeFilePath | ForEach-Object {
            $path = (Resolve-Path -LiteralPath $_ -ErrorAction Stop).Path
            [pscustomobject]@{ FilePath = $path; FileName = [IO.Path]::GetFileName($path); RelativePath = [IO.Path]::GetFileName($path) }
        })
        $entries = @(New-ManualRenamePreview -Items $items -SeriesName $BridgeSeriesName.Trim() -Format $BridgeRenameFormat)
        if ($BridgePreviewManualRename) {
            [pscustomobject]@{ Entries = @($entries | ForEach-Object { [pscustomobject]@{ SourcePath = $_.Item.FilePath; SourceName = $_.Item.FileName; TargetPath = $_.TargetPath; TargetName = if ([string]::IsNullOrWhiteSpace($_.TargetPath)) { '' } else { [IO.Path]::GetFileName($_.TargetPath) }; Status = $_.Status } }) } | ConvertTo-Json -Depth 5 -Compress
            return
        }
        $ready = @($entries | Where-Object { $_.Status -eq 'Ready' })
        if ($ready.Count -eq 0) { throw 'No safe rename entries are ready.' }
        $sidecarsRenamed = Invoke-RenameEntries -Entries $ready
        [pscustomobject]@{ Renamed = $ready.Count; SidecarsRenamed = $sidecarsRenamed } | ConvertTo-Json -Compress
    }
    catch { [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Compress; exit 1 }
    return
}

if ($BridgeSearchTvmaze -or $BridgePreviewTvmazeRename -or $BridgeApplyTvmazeRename) {
    try {
        if ($BridgeSearchTvmaze) {
            if ([string]::IsNullOrWhiteSpace($BridgeSeriesName)) { throw 'Enter a series name to search TVmaze.' }
            $shows = @(Invoke-TVmazeShowSearch -Query $BridgeSeriesName.Trim() | ForEach-Object {
                $show = Get-PropertyValue -InputObject $_ -Name 'show' -Default $_
                $premiered = (Get-PropertyValue -InputObject $show -Name 'premiered' -Default '') -as [string]
                $network = Get-PropertyValue -InputObject $show -Name 'network' -Default ([pscustomobject]@{})
                $country = Get-PropertyValue -InputObject $network -Name 'country' -Default ([pscustomobject]@{})
                [pscustomobject]@{ Id = Get-PropertyValue -InputObject $show -Name 'id'; Name = (Get-PropertyValue -InputObject $show -Name 'name' -Default '') -as [string]; Year = if ($premiered -match '^\d{4}') { $premiered.Substring(0, 4) } else { '' }; Country = (Get-PropertyValue -InputObject $country -Name 'name' -Default '') -as [string] }
            })
            [pscustomobject]@{ Shows = @($shows) } | ConvertTo-Json -Depth 5 -Compress
            return
        }
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -eq 0) { throw 'No episodes were selected for rename.' }
        if ($BridgeTvmazeShowId -le 0) { throw 'Select a TVmaze series first.' }
        $items = @($BridgeFilePath | ForEach-Object { $path = (Resolve-Path -LiteralPath $_ -ErrorAction Stop).Path; [pscustomobject]@{ FilePath = $path; FileName = [IO.Path]::GetFileName($path); RelativePath = [IO.Path]::GetFileName($path) } })
        $episodes = @(Get-TVmazeShowEpisodes -ShowId $BridgeTvmazeShowId)
        $showName = if ([string]::IsNullOrWhiteSpace($BridgeSeriesName)) { 'Series' } else { $BridgeSeriesName.Trim() }
        $show = [pscustomobject]@{ id = $BridgeTvmazeShowId; name = $showName }
        $entries = @(New-TVmazeRenamePreview -Items $items -Show $show -Episodes $episodes)
        if ($BridgePreviewTvmazeRename) {
            [pscustomobject]@{ Entries = @($entries | ForEach-Object { [pscustomobject]@{ SourcePath = $_.Item.FilePath; SourceName = $_.Item.FileName; TargetPath = $_.TargetPath; TargetName = if ([string]::IsNullOrWhiteSpace($_.TargetPath)) { '' } else { [IO.Path]::GetFileName($_.TargetPath) }; Status = $_.Status } }) } | ConvertTo-Json -Depth 5 -Compress
            return
        }
        $ready = @($entries | Where-Object { $_.Status -eq 'Ready' })
        if ($ready.Count -eq 0) { throw 'No safe rename entries are ready.' }
        $sidecarsRenamed = Invoke-RenameEntries -Entries $ready
        [pscustomobject]@{ Renamed = $ready.Count; SidecarsRenamed = $sidecarsRenamed } | ConvertTo-Json -Compress
    }
    catch { [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Compress; exit 1 }
    return
}

if ($BridgeSearchOnlineSeries -or $BridgePreviewOnlineRename -or $BridgeApplyOnlineRename) {
    try {
        $provider = $BridgeRenameProvider
        if ($provider -notin @('TVmaze', 'TMDb', 'TheTVDB', 'OMDb')) { throw 'The selected metadata provider is not supported.' }
        $apiKey = ''
        $subscriberPin = ''
        if ($provider -ne 'TVmaze') {
            $apiKey = switch ($provider) { 'TMDb' { Get-TmdbApiKey; break } 'TheTVDB' { Get-TheTvdbApiKey; break } 'OMDb' { Get-OmdbApiKey; break } }
            if ($provider -eq 'TheTVDB') { $subscriberPin = Get-TheTvdbSubscriberPin }
            if ([string]::IsNullOrWhiteSpace($apiKey)) { throw "$provider needs your personal API key. Add it in Settings first." }
        }
        if ($BridgeSearchOnlineSeries) {
            if ([string]::IsNullOrWhiteSpace($BridgeSeriesName)) { throw 'Enter a series name to search.' }
            $rawShows = switch ($provider) {
                'TVmaze' { @(Invoke-TVmazeShowSearch -Query $BridgeSeriesName.Trim() | ForEach-Object { Get-PropertyValue -InputObject $_ -Name 'show' -Default $_ }); break }
                'TMDb' { @(Invoke-TmdbShowSearch -Query $BridgeSeriesName.Trim() -ApiKey $apiKey); break }
                'TheTVDB' { @(Invoke-TheTvdbShowSearch -Query $BridgeSeriesName.Trim() -ApiKey $apiKey -SubscriberPin $subscriberPin); break }
                'OMDb' { @(Invoke-OmdbShowSearch -Query $BridgeSeriesName.Trim() -ApiKey $apiKey); break }
            }
            $shows = @($rawShows | ForEach-Object {
                $network = Get-PropertyValue -InputObject $_ -Name 'network' -Default ([pscustomobject]@{})
                $countryObject = Get-PropertyValue -InputObject $network -Name 'country' -Default ([pscustomobject]@{})
                $premiered = (Get-PropertyValue -InputObject $_ -Name 'premiered' -Default '') -as [string]
                $year = (Get-PropertyValue -InputObject $_ -Name 'year' -Default '') -as [string]
                if ([string]::IsNullOrWhiteSpace($year) -and $premiered -match '^\d{4}') { $year = $premiered.Substring(0,4) }
                [pscustomobject]@{ Id = "$(Get-PropertyValue -InputObject $_ -Name 'id')"; Name = (Get-PropertyValue -InputObject $_ -Name 'name' -Default '') -as [string]; Year = $year; Country = ((Get-PropertyValue -InputObject $_ -Name 'country' -Default (Get-PropertyValue -InputObject $countryObject -Name 'name' -Default '')) -as [string]); Provider = $provider }
            })
            [pscustomobject]@{ Provider = $provider; Shows = $shows } | ConvertTo-Json -Depth 5 -Compress
            return
        }
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -eq 0) { throw 'No episodes were selected for rename.' }
        if ([string]::IsNullOrWhiteSpace($BridgeProviderShowId)) { throw 'Select a series first.' }
        $items = @($BridgeFilePath | ForEach-Object { $path = (Resolve-Path -LiteralPath $_ -ErrorAction Stop).Path; [pscustomobject]@{ FilePath = $path; FileName = [IO.Path]::GetFileName($path); RelativePath = [IO.Path]::GetFileName($path) } })
        $episodes = switch ($provider) {
            'TVmaze' { @(Get-TVmazeShowEpisodes -ShowId ([int]$BridgeProviderShowId)); break }
            'TMDb' { @(Get-TmdbShowEpisodes -ShowId ([int]$BridgeProviderShowId) -Items $items -ApiKey $apiKey); break }
            'TheTVDB' { @(Get-TheTvdbShowEpisodes -ShowId ([int]$BridgeProviderShowId) -Items $items -ApiKey $apiKey -SubscriberPin $subscriberPin); break }
            'OMDb' { @(Get-OmdbShowEpisodes -ShowId $BridgeProviderShowId -Items $items -ApiKey $apiKey); break }
        }
        $showName = if ([string]::IsNullOrWhiteSpace($BridgeSeriesName)) { 'Series' } else { $BridgeSeriesName.Trim() }
        $entries = @(New-TVmazeRenamePreview -Items $items -Show ([pscustomobject]@{ id = $BridgeProviderShowId; name = $showName }) -Episodes $episodes)
        if ($BridgePreviewOnlineRename) {
            [pscustomobject]@{ Provider = $provider; Entries = @($entries | ForEach-Object { [pscustomobject]@{ SourcePath = $_.Item.FilePath; SourceName = $_.Item.FileName; TargetPath = $_.TargetPath; TargetName = if ([string]::IsNullOrWhiteSpace($_.TargetPath)) { '' } else { [IO.Path]::GetFileName($_.TargetPath) }; Status = $_.Status } }) } | ConvertTo-Json -Depth 5 -Compress
            return
        }
        $ready = @($entries | Where-Object { $_.Status -eq 'Ready' })
        if ($ready.Count -eq 0) { throw 'No safe rename entries are ready.' }
        $sidecarsRenamed = Invoke-RenameEntries -Entries $ready
        [pscustomobject]@{ Renamed = $ready.Count; SidecarsRenamed = $sidecarsRenamed } | ConvertTo-Json -Compress
    }
    catch { [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Compress; exit 1 }
    return
}

if ($BridgeAnalyze) {
    try {
        $rootPath = (Resolve-Path -LiteralPath $Carpeta -ErrorAction Stop).Path
        $bridgeFfprobePath = $FfprobePath
        if ($bridgeFfprobePath -eq 'ffprobe') {
            $savedSettings = Read-AppSettings
            if (-not [string]::IsNullOrWhiteSpace($savedSettings.FfprobePath)) { $bridgeFfprobePath = $savedSettings.FfprobePath }
        }
        $resolvedFfprobe = Resolve-ToolPath -ToolPath $bridgeFfprobePath -ToolName "Ffprobe"
        $bridgeProfiles = @(Read-TVProfiles)
        $bridgeProfile = @($bridgeProfiles | Where-Object { $_.id -eq $TVProfileId } | Select-Object -First 1)
        if ($bridgeProfile.Count -eq 0) { $bridgeProfile = @($bridgeProfiles | Select-Object -First 1) }
        $cache = $null
        if ($null -ne $BridgeProbeCache) {
            $tool = [IO.FileInfo]::new($resolvedFfprobe)
            $cache = @{
                Tool = "$($tool.FullName)|$($tool.Length)|$($tool.LastWriteTimeUtc.Ticks)"
                Input = [hashtable]::new([StringComparer]::Ordinal)
                Output = [Collections.Generic.List[object]]::new()
                Remaining = 4MB
                Hits = 0
            }
            foreach ($entry in $BridgeProbeCache) { $cache.Input[$entry.Key] = $entry.Json }
        }
        $bridgeItems = @(Invoke-VideoAnalysis -ProbeCache $cache -RootPath $rootPath -FfprobeExe $resolvedFfprobe -Extensions $Extensiones -IncludeSubfolders (-not $NoSubfolders) -Profile $bridgeProfile[0] -OnProgress {
            param($Index, $Total, $Path)
            Write-BridgeProgress $Index $Total $Path 0
        } -OnShouldCancel { -not [string]::IsNullOrWhiteSpace($BridgeCancelSignalPath) -and (Test-Path -LiteralPath $BridgeCancelSignalPath -PathType Leaf) })
        $safeItems = foreach ($item in $bridgeItems) {
            [pscustomobject]@{
                FilePath = $item.FilePath
                RelativePath = $item.RelativePath
                FileName = $item.FileName
                SizeGB = $item.SizeGB
                SourceBytes = if ($item.Probe -and [string]$item.Probe.format.size -match '^[0-9]+$') { [long]$item.Probe.format.size } else { 0 }
                StreamFacts = @(if ($item.Probe) {
                    foreach ($stream in $item.Probe.streams) {
                        $rate = Get-PropertyValue -InputObject $stream -Name 'bit_rate'
                        $tags = Get-PropertyValue -InputObject $stream -Name 'tags'
                        [pscustomobject]@{
                            Kind = $stream.codec_type
                            Codec = Get-PropertyValue -InputObject $stream -Name 'codec_name' -Default ''
                            Language = if ($tags) { Get-PropertyValue -InputObject $tags -Name 'language' -Default 'und' } else { 'und' }
                            BitRate = if ("$rate" -match '^[0-9]+$') { [long]$rate } else { 0 }
                        }
                    }
                })
                Extension = $item.Extension
                Container = $item.Container
                DurationSeconds = $item.DurationSeconds
                VideoCodec = $item.VideoCodec
                FrameRate = $item.FrameRate
                VideoProfile = $item.VideoProfile
                PixelFormat = $item.PixelFormat
                Hdr10 = [bool]$item.Flags.Hdr10
                DolbyVision = [bool]$item.Flags.DolbyVision
                Resolution = $item.Resolution
                AudioCodecs = $item.AudioCodecs
                SubtitleCodecs = $item.SubtitleCodecs
                Status = $item.Status
                Reasons = @($item.Motivos)
                Action = $item.Accion
                Process = $item.Proceso
                SelectedConversionType = $item.SelectedConversionType
            }
        }
        $response = @{
            ProfileId = $bridgeProfile[0].id
            ProfileName = $bridgeProfile[0].name
            Items = @($safeItems)
        }
        if ($null -ne $cache) {
            $response.Probes = $cache.Output.ToArray()
            $response.ProbeHits = $cache.Hits
        }
        $response | ConvertTo-Json -Depth 6 -Compress
    }
    catch {
        [pscustomobject]@{ Error = $_.Exception.Message; Items = @() } | ConvertTo-Json -Depth 4 -Compress
        exit 1
    }
    return
}

if ($BridgeRecoverIncomplete) {
    try {
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -eq 0) { throw 'No files were selected for recovery.' }
        $bridgeFfprobePath = $FfprobePath
        $bridgeFfmpegPath = $FfmpegPath
        if ($bridgeFfprobePath -eq 'ffprobe' -or $bridgeFfmpegPath -eq 'ffmpeg') {
            $savedSettings = Read-AppSettings
            if ($bridgeFfprobePath -eq 'ffprobe' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfprobePath)) { $bridgeFfprobePath = $savedSettings.FfprobePath }
            if ($bridgeFfmpegPath -eq 'ffmpeg' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfmpegPath)) { $bridgeFfmpegPath = $savedSettings.FfmpegPath }
        }
        $resolvedFfprobe = Resolve-ToolPath -ToolPath $bridgeFfprobePath -ToolName 'Ffprobe'
        $resolvedFfmpeg = Resolve-ToolPath -ToolPath $bridgeFfmpegPath -ToolName 'Ffmpeg'
        $paths = @($BridgeFilePath | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | ForEach-Object { (Resolve-Path -LiteralPath $_ -ErrorAction Stop).Path })
        $result = @(Invoke-RecoveryPlans -FilePaths $paths -FfmpegExe $resolvedFfmpeg -FfprobeExe $resolvedFfprobe -OnProgress { param($Index, $Total, $Path, $FilePercent) Write-BridgeProgress $Index $Total $Path $FilePercent } -OnShouldCancel { -not [string]::IsNullOrWhiteSpace($BridgeCancelSignalPath) -and (Test-Path -LiteralPath $BridgeCancelSignalPath -PathType Leaf) })
        [pscustomobject]@{ Recovered = $result.Count; Items = $result } | ConvertTo-Json -Depth 6 -Compress
    }
    catch {
        [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Depth 5 -Compress
        exit 1
    }
    return
}

if ($BridgeConvert -or $BridgePreviewConvert) {
    try {
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -eq 0) { throw 'No files were selected for conversion.' }
        $rootPath = (Resolve-Path -LiteralPath $Carpeta -ErrorAction Stop).Path
        $bridgeFfprobePath = $FfprobePath
        $bridgeFfmpegPath = $FfmpegPath
        if ($bridgeFfprobePath -eq 'ffprobe' -or $bridgeFfmpegPath -eq 'ffmpeg') {
            $savedSettings = Read-AppSettings
            if ($bridgeFfprobePath -eq 'ffprobe' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfprobePath)) { $bridgeFfprobePath = $savedSettings.FfprobePath }
            if ($bridgeFfmpegPath -eq 'ffmpeg' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfmpegPath)) { $bridgeFfmpegPath = $savedSettings.FfmpegPath }
        }
        $resolvedFfprobe = Resolve-ToolPath -ToolPath $bridgeFfprobePath -ToolName 'Ffprobe'
        $resolvedFfmpeg = Resolve-ToolPath -ToolPath $bridgeFfmpegPath -ToolName 'Ffmpeg'
        $bridgeProfiles = @(Read-TVProfiles)
        $bridgeProfile = @($bridgeProfiles | Where-Object { $_.id -eq $TVProfileId } | Select-Object -First 1)
        if ($bridgeProfile.Count -eq 0) { $bridgeProfile = @($bridgeProfiles | Select-Object -First 1) }
        $wantedPaths = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
        foreach ($filePath in $BridgeFilePath) { if (-not [string]::IsNullOrWhiteSpace($filePath)) { [void]$wantedPaths.Add((Resolve-Path -LiteralPath $filePath -ErrorAction Stop).Path) } }
        $bridgeItems = @(Invoke-VideoAnalysis -RootPath $rootPath -FfprobeExe $resolvedFfprobe -Extensions $Extensiones -IncludeSubfolders (-not $NoSubfolders) -Profile $bridgeProfile[0] -OnProgress {
            param($Index, $Total, $Path)
            Write-BridgeProgress $Index $Total $Path 0
        } -OnShouldCancel { -not [string]::IsNullOrWhiteSpace($BridgeCancelSignalPath) -and (Test-Path -LiteralPath $BridgeCancelSignalPath -PathType Leaf) })
        $selectedItems = @($bridgeItems | Where-Object { $wantedPaths.Contains($_.FilePath) })
        $trackPlans = @{}
        if ($BridgeTrackPlans) {
            foreach ($plan in (ConvertFrom-Json -InputObject $BridgeTrackPlans)) {
                $trackPlans[$plan.FilePath] = $plan
            }
        }
        foreach ($item in $selectedItems) {
            if ($trackPlans.ContainsKey($item.FilePath)) {
                $entry = $trackPlans[$item.FilePath]
                $item | Add-Member -NotePropertyName PendingTracks -NotePropertyValue $entry.Tracks
                $item | Add-Member -NotePropertyName Extras -NotePropertyValue (Get-PropertyValue -InputObject $entry -Name 'Extras')
            }
        }
        if ($BridgeConversionType -eq 'RECOMMENDED') {
            foreach ($item in $selectedItems) {
                if ($item.Status -eq 'ERROR') { throw "Cannot convert unreadable media: $($item.RelativePath)" }
                if ($item.Flags.DolbyVision) { $item.SelectedConversionType = 'DOVI_HDR10' }
                elseif ($item.Flags.Hdr10 -and $item.SelectedConversionType -in @('VIDEO', 'VIDEO_NO_SUBS')) { $item.SelectedConversionType = 'NONE' }
            }
            foreach ($item in $selectedItems) {
                if ($trackPlans.ContainsKey($item.FilePath) -and $item.PendingTracks -and $item.PendingTracks.SubtitlePositions.Count -gt 0) {
                    # Explicitly retained tracks take precedence over automatic subtitle removal.
                    switch ($item.SelectedConversionType) {
                        'SUBS' { $item.SelectedConversionType = 'REMUX_CONTAINER' }
                        'AUDIO_SUBS' { $item.SelectedConversionType = 'AUDIO' }
                        'VIDEO_NO_SUBS' { $item.SelectedConversionType = 'VIDEO' }
                        'REMUX_HEVC_TAG' { if ($item.PendingTracks.ToSrt) { $item.SelectedConversionType = 'REMUX_CONTAINER' } }
                    }
                }
                if ($trackPlans.ContainsKey($item.FilePath) -and $item.SelectedConversionType -in @('', 'NONE', $null)) {
                    $item.SelectedConversionType = 'REMUX_CONTAINER'
                }
            }
            $selectedItems = @($selectedItems | Where-Object { $_.SelectedConversionType -notin @('', 'NONE') })
        }
        elseif (-not [string]::IsNullOrWhiteSpace($BridgeConversionType)) {
            foreach ($item in $selectedItems) {
                # Manual operations depend on available streams, not on whether
                # the selected television profile already accepts this file.
                $allowed = @('REMUX_CONTAINER')
                if ($item.Status -eq 'ERROR') { throw "Cannot convert unreadable media: $($item.RelativePath)" }
                if (@(Get-StreamsOfType -Item $item -Type 'audio').Count -gt 0) { $allowed += 'AUDIO' }
                if (@(Get-StreamsOfType -Item $item -Type 'subtitle').Count -gt 0) { $allowed += 'SUBS'; if ('AUDIO' -in $allowed) { $allowed += 'AUDIO_SUBS' } }
                if (@(Get-StreamsOfType -Item $item -Type 'video').Count -gt 0) { $allowed += @('VIDEO', 'HDR10_SDR', 'HDR10_SDR_1080', 'HDR10_SDR_HEVC'); if ('SUBS' -in $allowed) { $allowed += 'VIDEO_NO_SUBS' } }
                if ($item.Flags.HevcMp4Hev1) { $allowed += 'REMUX_HEVC_TAG' }
                if ($item.Flags.DolbyVision) { $allowed += @('DOVI_HDR10', 'DOVI_SDR') }
                if ($BridgeConversionType -notin $allowed -or $BridgeConversionType -eq 'NONE') { throw "The manual action $BridgeConversionType is not safe for $($item.RelativePath). No files were converted." }
                $item.SelectedConversionType = $BridgeConversionType
            }
        }
        else { $selectedItems = @($selectedItems | Where-Object { $_.SelectedConversionType -notin @('', 'NONE') }) }
        if ($selectedItems.Count -eq 0) { throw 'The selected files do not have a safe automatic conversion.' }
        # Track-only stream edits are safe for HDR sources because the video is copied.
        # Block only operations that would actually re-encode HDR/Dolby Vision video to H.264.
        $hdrUnsafeItems = @($selectedItems | Where-Object { (($_.SelectedConversionType -in @('VIDEO', 'VIDEO_NO_SUBS')) -or ($_.SelectedConversionType -eq 'STREAMS' -and $_.CustomConvertVideo)) -and ($_.Flags.Hdr10 -or $_.Flags.DolbyVision) })
        if ($hdrUnsafeItems.Count -gt 0) {
            throw "HDR was detected in $($hdrUnsafeItems[0].RelativePath). In Choose conversion, select the SDR conversion for the detected HDR format."
        }
        $conversionOutput = $rootPath
        if (-not [string]::IsNullOrWhiteSpace($BridgeOutputRoot)) {
            if (-not (Test-Path -LiteralPath $BridgeOutputRoot -PathType Container)) { throw 'The output folder does not exist.' }
            $conversionOutput = (Resolve-Path -LiteralPath $BridgeOutputRoot).Path
        }
        if ($BridgePreviewConvert) {
            $reserved = @{}
            $plans = @($selectedItems | ForEach-Object { $item = $_; $plan = New-ConversionPlan -ReservedPaths $reserved -Item $item -RootPath $rootPath -OutputRoot $conversionOutput -FfmpegExe $resolvedFfmpeg -FfprobeExe $resolvedFfprobe -DolbyQuality $BridgeDolbyQuality; [pscustomobject]@{ RelativePath = $item.RelativePath; Description = $plan.Label; OutputPath = $plan.OutputPath; Command = $plan.Command } })
            [pscustomobject]@{ Plans = $plans } | ConvertTo-Json -Depth 5 -Compress
            return
        }
        $validateOutput = [bool]((Read-AppSettings).PostConversionValidation)
        $threadLimit = switch ($BridgeResourceMode) { 'low' { 1 } 'fast' { [Math]::Min(8, [Math]::Max(2, [Environment]::ProcessorCount - 1)) } default { [Math]::Min(4, [Math]::Max(2, [Environment]::ProcessorCount - 2)) } }
        $published = New-Object 'System.Collections.Generic.List[string]'
        $convertedCount = Invoke-ConversionPlans -PublishedPaths $published -Items $selectedItems -RootPath $rootPath -OutputRoot $conversionOutput -FfmpegExe $resolvedFfmpeg -FfprobeExe $resolvedFfprobe -DolbyQuality $BridgeDolbyQuality -ValidateOutput $validateOutput -ThreadLimit $threadLimit -OnProgress { param($Index, $Total, $Path, $FilePercent) Write-BridgeProgress $Index $Total $Path $FilePercent } -OnShouldCancel { -not [string]::IsNullOrWhiteSpace($BridgeCancelSignalPath) -and (Test-Path -LiteralPath $BridgeCancelSignalPath -PathType Leaf) }
        [pscustomobject]@{ Converted = $convertedCount; OutputPaths = $published.ToArray(); Items = @($selectedItems | ForEach-Object { $_.RelativePath }) } | ConvertTo-Json -Depth 4 -Compress
    }
    catch {
        [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Depth 4 -Compress
        exit 1
    }
    return
}

if ($BridgeInspectTracks -or $BridgeApplyTracks) {
    try {
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -eq 0) { throw 'No files were selected.' }
        $rootPath = (Resolve-Path -LiteralPath $Carpeta -ErrorAction Stop).Path
        $bridgeFfprobePath = $FfprobePath
        $bridgeFfmpegPath = $FfmpegPath
        if ($bridgeFfprobePath -eq 'ffprobe' -or $bridgeFfmpegPath -eq 'ffmpeg') {
            $savedSettings = Read-AppSettings
            if ($bridgeFfprobePath -eq 'ffprobe' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfprobePath)) { $bridgeFfprobePath = $savedSettings.FfprobePath }
            if ($bridgeFfmpegPath -eq 'ffmpeg' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfmpegPath)) { $bridgeFfmpegPath = $savedSettings.FfmpegPath }
        }
        $resolvedFfprobe = Resolve-ToolPath -ToolPath $bridgeFfprobePath -ToolName 'Ffprobe'
        $bridgeProfiles = @(Read-TVProfiles)
        $bridgeProfile = @($bridgeProfiles | Where-Object { $_.id -eq $TVProfileId } | Select-Object -First 1)
        if ($bridgeProfile.Count -eq 0) { $bridgeProfile = @($bridgeProfiles | Select-Object -First 1) }
        $wantedPaths = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
        foreach ($filePath in $BridgeFilePath) { if (-not [string]::IsNullOrWhiteSpace($filePath)) { [void]$wantedPaths.Add((Resolve-Path -LiteralPath $filePath -ErrorAction Stop).Path) } }
        $bridgeItems = @(Invoke-VideoAnalysis -RootPath $rootPath -FfprobeExe $resolvedFfprobe -Extensions $Extensiones -IncludeSubfolders (-not $NoSubfolders) -Profile $bridgeProfile[0])
        $selectedItems = @($bridgeItems | Where-Object { $wantedPaths.Contains($_.FilePath) })
        if ($selectedItems.Count -ne $wantedPaths.Count) { throw 'One or more selected files could not be analyzed.' }
        if ($BridgeInspectTracks) {
            $reference = $selectedItems[0]
            $tracks = foreach ($type in @('video', 'audio', 'subtitle')) {
                $streams = @(Get-StreamsOfType -Item $reference -Type $type)
                for ($position = 0; $position -lt $streams.Count; $position++) {
                    $tags = Get-PropertyValue -InputObject $streams[$position] -Name 'tags' -Default ([pscustomobject]@{})
                    [pscustomobject]@{ Type = $type; Position = $position; Language = Get-PropertyValue -InputObject $tags -Name 'language' -Default 'und'; Codec = Get-PropertyValue -InputObject $streams[$position] -Name 'codec_name'; Label = Get-StreamDisplayLabel -Stream $streams[$position] -Position $position }
                }
            }
            [pscustomobject]@{ Items = @($tracks) } | ConvertTo-Json -Depth 4 -Compress
            return
        }
        if ($null -eq $BridgeVideoPosition -or $BridgeVideoPosition.Count -eq 0) { throw 'Keep at least one video track.' }
        foreach ($item in $selectedItems) {
            foreach ($check in @(
                [pscustomobject]@{ Type = 'video'; Positions = @($BridgeVideoPosition) },
                [pscustomobject]@{ Type = 'audio'; Positions = @($BridgeAudioPosition) },
                [pscustomobject]@{ Type = 'subtitle'; Positions = @($BridgeSubtitlePosition) }
            )) {
                $streams = @(Get-StreamsOfType -Item $item -Type $check.Type)
                foreach ($position in $check.Positions) { if ($position -ge $streams.Count) { throw "$($item.RelativePath) is missing $($check.Type) track #$($position + 1)." } }
            }
            $item.SelectedVideoStreamIndexes = @(Get-StreamsOfType -Item $item -Type 'video' | ForEach-Object -Begin { $p = 0 } -Process { $current = $p; $p++; if ($BridgeVideoPosition -contains $current) { Get-PropertyValue -InputObject $_ -Name 'index' } } | Where-Object { $null -ne $_ })
            $item.SelectedAudioStreamIndexes = @(Get-StreamsOfType -Item $item -Type 'audio' | ForEach-Object -Begin { $p = 0 } -Process { $current = $p; $p++; if ($BridgeAudioPosition -contains $current) { Get-PropertyValue -InputObject $_ -Name 'index' } } | Where-Object { $null -ne $_ })
            $item.SelectedSubtitleStreamIndexes = @(Get-StreamsOfType -Item $item -Type 'subtitle' | ForEach-Object -Begin { $p = 0 } -Process { $current = $p; $p++; if ($BridgeSubtitlePosition -contains $current) { Get-PropertyValue -InputObject $_ -Name 'index' } } | Where-Object { $null -ne $_ })
            $item.CustomConvertAudio = [bool]$BridgeConvertAudio
            $item.CustomConvertVideo = [bool]$BridgeConvertVideo
            $item.SelectedConversionType = 'STREAMS'
            $item.Proceso = Get-ConversionEffort -Item $item -ConversionType 'STREAMS'
        }
        $resolvedFfmpeg = Resolve-ToolPath -ToolPath $bridgeFfmpegPath -ToolName 'Ffmpeg'
        $validateOutput = [bool]((Read-AppSettings).PostConversionValidation)
        $published = New-Object 'System.Collections.Generic.List[string]'
        $convertedCount = Invoke-ConversionPlans -PublishedPaths $published -Items $selectedItems -RootPath $rootPath -OutputRoot $rootPath -FfmpegExe $resolvedFfmpeg -FfprobeExe $resolvedFfprobe -ValidateOutput $validateOutput -OnProgress {
            param($Index, $Total, $Path, $FilePercent)
            Write-BridgeProgress $Index $Total $Path $FilePercent
        } -OnShouldCancel { -not [string]::IsNullOrWhiteSpace($BridgeCancelSignalPath) -and (Test-Path -LiteralPath $BridgeCancelSignalPath -PathType Leaf) }
        [pscustomobject]@{ Converted = $convertedCount; OutputPaths = $published.ToArray() } | ConvertTo-Json -Depth 3 -Compress
    }
    catch {
        [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Depth 4 -Compress
        exit 1
    }
    return
}

if ($BridgeApplyLanguageProfile) {
    try {
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -eq 0) { throw 'No files were selected.' }
        $requestedLanguages = @($BridgeAudioLanguage | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | ForEach-Object { $_.Trim().ToLowerInvariant() } | Select-Object -Unique)
        if ($requestedLanguages.Count -eq 0 -and -not $BridgeKeepOtherAudio) { throw 'Choose at least one audio language.' }
        $rootPath = (Resolve-Path -LiteralPath $Carpeta -ErrorAction Stop).Path
        $savedSettings = Read-AppSettings
        $probePath = if ($FfprobePath -eq 'ffprobe' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfprobePath)) { $savedSettings.FfprobePath } else { $FfprobePath }
        $ffmpegPath = if ($FfmpegPath -eq 'ffmpeg' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfmpegPath)) { $savedSettings.FfmpegPath } else { $FfmpegPath }
        $resolvedFfprobe = Resolve-ToolPath -ToolPath $probePath -ToolName 'Ffprobe'
        $resolvedFfmpeg = Resolve-ToolPath -ToolPath $ffmpegPath -ToolName 'Ffmpeg'
        $profiles = @(Read-TVProfiles); $profile = @($profiles | Where-Object { $_.id -eq $TVProfileId } | Select-Object -First 1); if ($profile.Count -eq 0) { $profile = @($profiles | Select-Object -First 1) }
        $wantedPaths = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
        foreach ($filePath in $BridgeFilePath) { [void]$wantedPaths.Add((Resolve-Path -LiteralPath $filePath -ErrorAction Stop).Path) }
        $selectedItems = @((Invoke-VideoAnalysis -RootPath $rootPath -FfprobeExe $resolvedFfprobe -Extensions $Extensiones -IncludeSubfolders (-not $NoSubfolders) -Profile $profile[0] -OnProgress {
            param($Index, $Total, $Path)
            Write-BridgeProgress $Index $Total $Path 0
        } -OnShouldCancel { -not [string]::IsNullOrWhiteSpace($BridgeCancelSignalPath) -and (Test-Path -LiteralPath $BridgeCancelSignalPath -PathType Leaf) }) | Where-Object { $wantedPaths.Contains($_.FilePath) })
        if ($selectedItems.Count -ne $wantedPaths.Count) { throw 'One or more selected files could not be analyzed.' }
        foreach ($item in $selectedItems) {
            $audioStreams = @(Get-StreamsOfType -Item $item -Type 'audio')
            $keptAudio = @(Get-PreferredAudioStreams -Streams $audioStreams -Languages $requestedLanguages -KeepOtherAudio ([bool]$BridgeKeepOtherAudio) -KeepBestOnly ([bool]$BridgeKeepBestAudio))
            if ($keptAudio.Count -eq 0) { throw "$($item.RelativePath) has no audio matching this profile." }
            if (-not $BridgeKeepOtherAudio) {
                foreach ($language in $requestedLanguages) {
                    if (@($audioStreams | Where-Object { (Get-NormalizedStreamLanguage -Stream $_) -eq $language }).Count -eq 0) { throw "$($item.RelativePath) is missing the requested $language audio track." }
                }
            }
            $item.SelectedVideoStreamIndexes = @(Get-StreamsOfType -Item $item -Type 'video' | ForEach-Object { Get-PropertyValue -InputObject $_ -Name 'index' } | Where-Object { $null -ne $_ })
            $item.SelectedAudioStreamIndexes = @($keptAudio | ForEach-Object { Get-PropertyValue -InputObject $_ -Name 'index' } | Where-Object { $null -ne $_ })
            $subtitleStreams = @(Get-StreamsOfType -Item $item -Type 'subtitle')
            $requestedSubtitleLanguages = @($BridgeProfileSubtitleLanguage | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | ForEach-Object { $_.Trim().ToLowerInvariant() } | Select-Object -Unique)
            if ($BridgeRemoveAllSubtitles) {
                $item.SelectedSubtitleStreamIndexes = @()
            }
            elseif ($BridgeKeepAllSubtitles) {
                $item.SelectedSubtitleStreamIndexes = @($subtitleStreams | ForEach-Object { Get-PropertyValue -InputObject $_ -Name 'index' } | Where-Object { $null -ne $_ })
            }
            else {
                if ($requestedSubtitleLanguages.Count -eq 0 -and -not $BridgeKeepOtherSubtitles) { throw 'Choose subtitle languages, keep all subtitles, or remove all subtitles.' }
                $keptSubtitles = @($subtitleStreams | Where-Object { $BridgeKeepOtherSubtitles -or (Get-NormalizedStreamLanguage -Stream $_) -in $requestedSubtitleLanguages })
                if ($keptSubtitles.Count -eq 0) { throw "$($item.RelativePath) has no subtitles matching this profile." }
                if (-not $BridgeKeepOtherSubtitles) {
                    foreach ($language in $requestedSubtitleLanguages) {
                        if (@($subtitleStreams | Where-Object { (Get-NormalizedStreamLanguage -Stream $_) -eq $language }).Count -eq 0) { throw "$($item.RelativePath) is missing the requested $language subtitle track." }
                    }
                }
                $item.SelectedSubtitleStreamIndexes = @($keptSubtitles | ForEach-Object { Get-PropertyValue -InputObject $_ -Name 'index' } | Where-Object { $null -ne $_ })
            }
            $item.CustomConvertAudio = [bool]$BridgeConvertAudio
            $item.CustomConvertVideo = $false
            $item.SelectedConversionType = 'STREAMS'
            $item.Proceso = Get-ConversionEffort -Item $item -ConversionType 'STREAMS'
        }
        $published = New-Object 'System.Collections.Generic.List[string]'
        $convertedCount = Invoke-ConversionPlans -PublishedPaths $published -Items $selectedItems -RootPath $rootPath -OutputRoot $rootPath -FfmpegExe $resolvedFfmpeg -FfprobeExe $resolvedFfprobe -ValidateOutput ([bool]$savedSettings.PostConversionValidation) -OnProgress {
            param($Index, $Total, $Path, $FilePercent)
            Write-BridgeProgress $Index $Total $Path $FilePercent
        } -OnShouldCancel { -not [string]::IsNullOrWhiteSpace($BridgeCancelSignalPath) -and (Test-Path -LiteralPath $BridgeCancelSignalPath -PathType Leaf) }
        [pscustomobject]@{ Converted = $convertedCount; OutputPaths = $published.ToArray() } | ConvertTo-Json -Compress
    }
    catch { [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Compress; exit 1 }
    return
}

if ($BridgeEmbedSrt) {
    try {
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -eq 0) { throw 'No videos were selected.' }
        if ([string]::IsNullOrWhiteSpace($BridgeSrtPath) -or -not (Test-Path -LiteralPath $BridgeSrtPath -PathType Leaf)) { throw 'The selected SRT file was not found.' }
        $rootPath = (Resolve-Path -LiteralPath $Carpeta -ErrorAction Stop).Path
        $savedSettings = Read-AppSettings
        $probePath = if ($FfprobePath -eq 'ffprobe' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfprobePath)) { $savedSettings.FfprobePath } else { $FfprobePath }
        $ffmpegPath = if ($FfmpegPath -eq 'ffmpeg' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfmpegPath)) { $savedSettings.FfmpegPath } else { $FfmpegPath }
        $resolvedFfprobe = Resolve-ToolPath -ToolPath $probePath -ToolName 'Ffprobe'
        $resolvedFfmpeg = Resolve-ToolPath -ToolPath $ffmpegPath -ToolName 'Ffmpeg'
        $profiles = @(Read-TVProfiles); $profile = @($profiles | Where-Object { $_.id -eq $TVProfileId } | Select-Object -First 1); if ($profile.Count -eq 0) { $profile = @($profiles | Select-Object -First 1) }
        $wantedPaths = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
        foreach ($filePath in $BridgeFilePath) { [void]$wantedPaths.Add((Resolve-Path -LiteralPath $filePath -ErrorAction Stop).Path) }
        $items = @(@(Invoke-VideoAnalysis -RootPath $rootPath -FfprobeExe $resolvedFfprobe -Extensions $Extensiones -IncludeSubfolders (-not $NoSubfolders) -Profile $profile[0]) | Where-Object { $wantedPaths.Contains($_.FilePath) })
        if ($items.Count -ne $wantedPaths.Count) { throw 'One or more selected videos could not be analyzed.' }
        $completed = 0
        foreach ($item in $items) {
            $plan = New-SubtitleEmbedPlan -Item $item -SrtPath (Resolve-Path -LiteralPath $BridgeSrtPath).Path -Language $BridgeSubtitleLanguage -RemoveBitmapSubtitles $false -RemoveAllSubtitles ([bool]$BridgeReplaceAllSubtitles) -SubtitleTitle 'Imported SRT' -FfmpegExe $resolvedFfmpeg
            $result = Invoke-BridgeSubtitlePlan -FfmpegExe $resolvedFfmpeg -FfprobeExe $resolvedFfprobe -Plan $plan -Item $item -Index ($completed + 1) -Total $items.Count
            if ($result.ExitCode -ne 0) { throw "ffmpeg failed while embedding subtitles in $($item.RelativePath)." }
            $completed++
        }
        [pscustomobject]@{ Completed = $completed } | ConvertTo-Json -Compress
    }
    catch { [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Compress; exit 1 }
    return
}

if ($BridgeMatchSrtBatch -or $BridgeEmbedSrtBatch -or $BridgeExtractSubtitles) {
    try {
        if ($null -eq $BridgeFilePath -or $BridgeFilePath.Count -eq 0) { throw 'No videos were selected.' }
        $rootPath = (Resolve-Path -LiteralPath $Carpeta -ErrorAction Stop).Path
        $savedSettings = Read-AppSettings
        $probePath = if ($FfprobePath -eq 'ffprobe' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfprobePath)) { $savedSettings.FfprobePath } else { $FfprobePath }
        $ffmpegPath = if ($FfmpegPath -eq 'ffmpeg' -and -not [string]::IsNullOrWhiteSpace($savedSettings.FfmpegPath)) { $savedSettings.FfmpegPath } else { $FfmpegPath }
        $resolvedFfprobe = Resolve-ToolPath -ToolPath $probePath -ToolName 'Ffprobe'
        $profiles = @(Read-TVProfiles); $profile = @($profiles | Where-Object { $_.id -eq $TVProfileId } | Select-Object -First 1); if ($profile.Count -eq 0) { $profile = @($profiles | Select-Object -First 1) }
        $wantedPaths = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
        foreach ($filePath in $BridgeFilePath) { [void]$wantedPaths.Add((Resolve-Path -LiteralPath $filePath -ErrorAction Stop).Path) }
        $items = @((Invoke-VideoAnalysis -RootPath $rootPath -FfprobeExe $resolvedFfprobe -Extensions $Extensiones -IncludeSubfolders (-not $NoSubfolders) -Profile $profile[0]) | Where-Object { $wantedPaths.Contains($_.FilePath) })
        if ($items.Count -ne $wantedPaths.Count) { throw 'One or more selected videos could not be analyzed.' }

        if ($BridgeMatchSrtBatch -or $BridgeEmbedSrtBatch) {
            if ([string]::IsNullOrWhiteSpace($BridgeSrtFolder) -or -not (Test-Path -LiteralPath $BridgeSrtFolder -PathType Container)) { throw 'The selected subtitle folder was not found.' }
            $matches = @(Find-BatchSrtMatches -Items $items -SubtitleFolder (Resolve-Path -LiteralPath $BridgeSrtFolder).Path)
            if ($BridgeMatchSrtBatch) {
                [pscustomobject]@{ Matches = @($matches | ForEach-Object { [pscustomobject]@{ FilePath = $_.Item.FilePath; RelativePath = $_.Item.RelativePath; SrtPath = $_.SrtPath; Status = $_.Status; EpisodeKey = $_.EpisodeKey } }) } | ConvertTo-Json -Depth 5 -Compress
                return
            }
            $resolvedFfmpeg = Resolve-ToolPath -ToolPath $ffmpegPath -ToolName 'Ffmpeg'
            $matched = @($matches | Where-Object { -not [string]::IsNullOrWhiteSpace($_.SrtPath) })
            if ($matched.Count -eq 0) { throw 'No safe SRT matches were found. Nothing was changed.' }
            $completed = 0
            foreach ($match in $matched) {
                $plan = New-SubtitleEmbedPlan -Item $match.Item -SrtPath $match.SrtPath -Language $BridgeSubtitleLanguage -RemoveBitmapSubtitles $false -RemoveAllSubtitles ([bool]$BridgeReplaceAllSubtitles) -SubtitleTitle 'Imported batch SRT' -FfmpegExe $resolvedFfmpeg
                $result = Invoke-BridgeSubtitlePlan -FfmpegExe $resolvedFfmpeg -FfprobeExe $resolvedFfprobe -Plan $plan -Item $match.Item -Index ($completed + 1) -Total $matched.Count
                if ($result.ExitCode -ne 0) { throw "ffmpeg failed while embedding subtitles in $($match.Item.RelativePath)." }
                $completed++
            }
            [pscustomobject]@{ Completed = $completed; Skipped = ($items.Count - $matched.Count) } | ConvertTo-Json -Compress
            return
        }

        if ($null -eq $BridgeSubtitlePosition -or $BridgeSubtitlePosition.Count -eq 0) { throw 'No subtitle track positions were selected.' }
        $resolvedFfmpeg = Resolve-ToolPath -ToolPath $ffmpegPath -ToolName 'Ffmpeg'
        $jobs = New-Object System.Collections.Generic.List[object]
        foreach ($item in $items) {
            $subtitles = @(Get-StreamsOfType -Item $item -Type 'subtitle')
            foreach ($position in $BridgeSubtitlePosition) {
                if ($position -lt 0 -or $position -ge $subtitles.Count) { throw "Subtitle position #$($position + 1) does not exist in $($item.RelativePath). No files were extracted." }
                $plan = New-SubtitleExtractPlan -Item $item -Stream $subtitles[$position] -Position $position -ConvertToSrt ([bool]$BridgeConvertSubtitlesToSrt) -FfmpegExe $resolvedFfmpeg
                $jobs.Add([pscustomobject]@{ Item = $item; Plan = $plan })
            }
        }
        $completed = 0
        foreach ($job in $jobs) {
            $result = Invoke-BridgeSubtitlePlan -FfmpegExe $resolvedFfmpeg -FfprobeExe $resolvedFfprobe -Plan $job.Plan -Item $job.Item -Index ($completed + 1) -Total $jobs.Count
            if ($result.ExitCode -ne 0) { throw "ffmpeg failed while extracting subtitles from $($job.Item.RelativePath)." }
            $completed++
        }
        [pscustomobject]@{ Completed = $completed } | ConvertTo-Json -Compress
    }
    catch { [pscustomobject]@{ Error = $_.Exception.Message } | ConvertTo-Json -Depth 4 -Compress; exit 1 }
    return
}

if ($Gui) {
    Show-VideoAnalyzerGui -InitialFolder (Get-DefaultGuiFolder -RequestedFolder $Carpeta) -InitialFfprobe $FfprobePath -InitialFfmpeg $FfmpegPath -Extensions $Extensiones
    return
}

$rootPath = (Resolve-Path -LiteralPath $Carpeta -ErrorAction Stop).Path
$resolvedFfprobe = Resolve-ToolPath -ToolPath $FfprobePath -ToolName "Ffprobe"
$cliProfiles = @(Read-TVProfiles)
$cliProfile = @($cliProfiles | Where-Object { $_.id -eq $TVProfileId } | Select-Object -First 1)
if ($cliProfile.Count -eq 0) { $cliProfile = @($cliProfiles | Select-Object -First 1) }
$resolvedFfmpeg = $null
if ($CrearScriptConversion -or $Convertir) {
    $resolvedFfmpeg = Resolve-ToolPath -ToolPath $FfmpegPath -ToolName "Ffmpeg"
}

if ([string]::IsNullOrWhiteSpace($SalidaDir)) {
    $SalidaDir = $rootPath
}
$outputRootPath = $rootPath

Write-Host "Analyzing: $rootPath" -ForegroundColor Cyan
$analysisItems = @(Invoke-VideoAnalysis -RootPath $rootPath -FfprobeExe $resolvedFfprobe -Extensions $Extensiones -IncludeSubfolders (-not $NoSubfolders) -Profile $cliProfile[0] -OnProgress {
    param($Index, $Total, $Path)
    if ($Total -gt 0) {
        Write-Progress -Activity "Analyzing videos" -Status $Path -PercentComplete ([int](($Index / $Total) * 100))
    }
} -OnLog {
    param($Message)
    Write-Host $Message
})
Write-Progress -Activity "Analyzing videos" -Completed

$reportPaths = Export-CompatibilityReports -Items $analysisItems -RootPath $rootPath -OutputDirectory $SalidaDir -BaseName $ReporteBase

Write-Host ""
Write-Host "Reports generated:" -ForegroundColor Green
Write-Host "TXT : $($reportPaths.Txt)"
Write-Host "CSV : $($reportPaths.Csv)"
Write-Host "JSON: $($reportPaths.Json)"

$analysisItems |
    Group-Object Status |
    Sort-Object Name |
    ForEach-Object { Write-Host ("{0}: {1}" -f $_.Name, $_.Count) }

if ($CrearScriptConversion) {
    $scriptPath = Export-ConversionScript -Items $analysisItems -RootPath $rootPath -OutputRoot $outputRootPath -FfmpegExe $resolvedFfmpeg
    Write-Host "Conversion script: $scriptPath" -ForegroundColor Yellow
}

if ($Convertir) {
    $convertible = @($analysisItems | Where-Object { $null -ne (Get-AutomaticConversionType -Item $_) })
    if ($convertible.Count -eq 0) {
        Write-Host "There are no files with a safe automatic conversion." -ForegroundColor Yellow
    }
    else {
        Write-Host ""
        Write-Host "Convert mode is active. *_fixed files will be created next to the original and ffmpeg will use -n to avoid overwrites." -ForegroundColor Yellow
        $confirmation = Read-Host "Type CONVERT to continue"
        if ($confirmation -eq "CONVERT") {
            $convertedCount = Invoke-ConversionPlans -Items $convertible -RootPath $rootPath -OutputRoot $outputRootPath -FfmpegExe $resolvedFfmpeg -OnProgress {
                param($Index, $Total, $Path)
                if ($Total -gt 0) {
                    Write-Progress -Activity "Converting videos" -Status $Path -PercentComplete ([int](($Index / $Total) * 100))
                }
            } -OnLog {
                param($Message)
                Write-Host $Message
            }
            Write-Progress -Activity "Converting videos" -Completed
            Write-Host "Conversion completed: $convertedCount file(s)." -ForegroundColor Green
        }
        else {
            Write-Host "Conversion canceled." -ForegroundColor Yellow
        }
    }
}
