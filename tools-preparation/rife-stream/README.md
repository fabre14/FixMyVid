# RIFE streaming process

The Windows x64 process uses the RIFE 4.6 classes and weights from the official [RIFE ncnn Vulkan 20221029 release](https://github.com/nihui/rife-ncnn-vulkan/releases/tag/20221029) with the static [NCNN 20261020 VS2022 SDK](https://github.com/Tencent/ncnn/releases/tag/20261020). The original RIFE code remains under MIT, and the NCNN SDK provides BSD and third-party notices. The x64 Microsoft Visual C++ Redistributable and a Vulkan-capable GPU are needed at run time.

## Rebuild and stage

1. Extract the RIFE source archive and NCNN Windows VS2022 zip. The source archive used locally had SHA-256 `80EF124CBF750BEBD8655C59371C610702E3ADC914B5F6ADDE17BA8D30D8AC6E`. The NCNN zip had SHA-256 `EF9FE4463E5DB0F41484AD25E91686E709B91E400858639AED631C280DFA91D4`.
2. With the VS2022 C++ build tools and CMake installed, configure with `cmake -S tools-preparation/rife-stream -B tools/rife-build/build -G "Visual Studio 17 2022" -A x64 -DRIFE_SOURCE=<source-dir> -Dncnn_DIR=<sdk-dir>/x64/lib/cmake/ncnn`. Build with `cmake --build tools/rife-build/build --config Release`.
3. Place `fixmyvid-rife.exe`, the RIFE and NCNN notices, and the release's `rife-v4.6/flownet.param` and `rife-v4.6/flownet.bin` under `tools/restoration/rife-stream-win-x64`. Keep the model files in their `rife-v4.6` subdirectory. Desktop builds and installers include this folder when the process is staged.
4. Run `fixmyvid-rife.exe --probe` to check Vulkan initialization. The desktop smoke tests exercise interpolation and cuts, the combined stream, and cancellation.

The worker receives fixed-size BGR24 frames at a constant frame rate, with one byte before each input frame indicating a hard cut. It writes raw BGR24 to stdout and sends diagnostics to stderr. The desktop app owns timestamps, scene analysis, cancellation and muxing. The worker holds two source frames plus the interpolated result. The SDK's current Vulkan packing omits the obsolete pack8 shader from the pinned upstream RIFE code.
