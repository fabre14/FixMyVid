# SPAN, Real-CUGAN and Real-ESRGAN streaming worker for Windows x64

The worker reads packed BGR24 frames from standard input and writes scaled BGR24 to standard output. It loads the NCNN model once per job. SPAN uses 256-pixel tiles and a mirrored 10-pixel border. Real-CUGAN uses the upstream tile padding and default sync-gap mode, with 256-pixel tiles. Real-ESRGAN uses the original NCNN Vulkan pipeline with 256-pixel tiles and 10 pixels of padding. Pipe writes block when the encoder needs time to catch up.

Build with Visual Studio 2022 and an x64 Vulkan-enabled NCNN package. Use the same NCNN 20261020 Windows SDK as the [RIFE worker](../rife-stream/README.md).

```powershell
git clone --branch 20220728 --depth 1 https://github.com/nihui/realcugan-ncnn-vulkan.git tools/cugan-upstream
git clone --branch v0.2.0 --depth 1 https://github.com/xinntao/Real-ESRGAN-ncnn-vulkan.git tools/esrgan-upstream
cmake -S tools-preparation/span-stream -B tools/span-build -G "Visual Studio 17 2022" -A x64 "-Dncnn_DIR=<NCNN x64>/lib/cmake/ncnn" "-DCUGAN_SOURCE=$(Resolve-Path tools/cugan-upstream)" "-DESRGAN_SOURCE=$(Resolve-Path tools/esrgan-upstream)"
cmake --build tools/span-build --config Release
```

Stage `fixmyvid-span.exe`, the NCNN license and the MIT licenses for the included Real-CUGAN and Real-ESRGAN code under `tools/restoration/span-stream-win-x64`. The desktop build and installer include that folder when staged. Run `fixmyvid-span.exe --probe` for SPAN, `fixmyvid-span.exe --probe-cugan` for Real-CUGAN, or `fixmyvid-span.exe --probe-esrgan` for Real-ESRGAN. Omit either source option to leave that model family out of the worker.

Fix My Vid resolves the original packages through their existing downloads and SHA-256 verification. SPAN uses `models/spanx2_ch48` or `custom_models/4xNomos8k_span_otf_medium`. Real-CUGAN uses the `models-se/up{2,3,4}x-*` weights, with `no-denoise`, `conservative` or `denoise3x` according to the selected level. Real-ESRGAN uses `models/realesrgan-x4plus` for film and TV or `models/realesr-animevideov3-x{2,3,4}` for animation. The worker obtains weights from the same package as the CLI.

If the worker or Vulkan probe is unavailable, Fix My Vid uses the corresponding legacy CLI. Combined jobs also require the native RIFE worker for end-to-end streaming.
