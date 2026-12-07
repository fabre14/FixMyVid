[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Lab,
    [string]$Toolchain
)

$ErrorActionPreference = 'Stop'
$labPath = (Resolve-Path -LiteralPath $Lab).Path
if (-not $Toolchain) { $Toolchain = $labPath }
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$source = Join-Path $labPath 'FFmpeg-664db42f0f111608bd61180d57c0de3116e3e8aa'
$openVino = Join-Path $labPath 'openvino_toolkit_windows_2026.5.0.23836.73088206582_x86_64'
$directMl = Join-Path $labPath 'directml'
$ort = Join-Path $labPath 'ort-directml'
$model = Join-Path $labPath 'espcn.onnx'
if ((Get-FileHash -LiteralPath $model -Algorithm SHA256).Hash -ne '85F36FF88CC504A24AF5E0602148BC56A8AA09A58ECA8C0DA2756F3E8186035E') {
    throw 'Unexpected ESPCN model. Use the pinned opset 10 ONNX Model Zoo file.'
}

$bundle = (New-Item -ItemType Directory -Force (Join-Path $project 'tools/restoration/dnn-win-x64')).FullName
$licenses = (New-Item -ItemType Directory -Force (Join-Path $bundle 'LICENSES')).FullName
$sources = (New-Item -ItemType Directory -Force (Join-Path $bundle 'SOURCE')).FullName
$modelTool = Join-Path $PSScriptRoot '../prepare_espcn.py'
& python $modelTool $model $bundle
if ($LASTEXITCODE -ne 0) { throw 'Could not prepare the ESPCN models.' }

Copy-Item -LiteralPath (Join-Path $source 'ffmpeg.exe') -Destination (Join-Path $bundle 'ffmpeg-dnn.exe') -Force
Copy-Item -LiteralPath (Join-Path $Toolchain 'mingw64/bin/libwinpthread-1.dll') -Destination $bundle -Force
Copy-Item -LiteralPath (Join-Path $directMl 'bin/x64-win/DirectML.dll') -Destination $bundle -Force
foreach ($file in 'onnxruntime.dll', 'onnxruntime_providers_shared.dll') {
    Copy-Item -LiteralPath (Join-Path $ort "runtimes/win-x64/native/$file") -Destination $bundle -Force
}
foreach ($file in 'openvino.dll', 'openvino_c.dll', 'openvino_intel_cpu_plugin.dll', 'openvino_onnx_frontend.dll') {
    Copy-Item -LiteralPath (Join-Path $openVino "runtime/bin/intel64/Release/$file") -Destination $bundle -Force
}
foreach ($file in 'tbb12.dll', 'tbbbind_2_5.dll', 'tbbmalloc.dll', 'tbbmalloc_proxy.dll') {
    Copy-Item -LiteralPath (Join-Path $openVino "runtime/3rdparty/tbb/bin/$file") -Destination $bundle -Force
}

foreach ($entry in @{
    'FFmpeg-LGPL-2.1.txt' = Join-Path $source 'COPYING.LGPLv2.1'
    'DirectML-License.txt' = Join-Path $directMl 'LICENSE.txt'
    'DirectML-License-Code.txt' = Join-Path $directMl 'LICENSE-CODE.txt'
    'DirectML-ThirdPartyNotices.txt' = Join-Path $directMl 'ThirdPartyNotices.txt'
    'ONNX-Runtime-License.txt' = Join-Path $ort 'LICENSE'
    'ONNX-Runtime-ThirdPartyNotices.txt' = Join-Path $ort 'ThirdPartyNotices.txt'
    'oneTBB-License.txt' = Join-Path $openVino 'runtime/3rdparty/tbb/TBB-LICENSE'
    'ESPCN-Apache-2.0.txt' = Join-Path $openVino 'docs/licensing/Apache_license.txt'
}.GetEnumerator()) {
    Copy-Item -LiteralPath $entry.Value -Destination (Join-Path $licenses $entry.Key) -Force
}
$openVinoLicenses = (New-Item -ItemType Directory -Force (Join-Path $licenses 'OpenVINO')).FullName
Get-ChildItem -LiteralPath (Join-Path $openVino 'docs/licensing') -File |
    Copy-Item -Destination $openVinoLicenses -Force
Copy-Item -LiteralPath (Join-Path $labPath 'ffmpeg.tar.gz'), (Join-Path $PSScriptRoot 'openvino-windows.patch'),
    (Join-Path $PSScriptRoot 'build-ffmpeg.sh'), $modelTool -Destination $sources -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination $bundle -Force
