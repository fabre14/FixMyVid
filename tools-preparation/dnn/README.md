# ESPCN for Fix My Vid

The Windows x64 bundle contains a separate LGPL FFmpeg executable for the `dnn_processing` filter. Fix My Vid uses the configured system FFmpeg for decoding, encoding and muxing. The bundle runs locally and can be copied with the app under `tools/restoration/dnn-win-x64`.

The native runtimes require the [Microsoft Visual C++ x64 Redistributable](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist). DirectML uses a compatible DirectX 12 adapter. Automatic mode checks DirectML, OpenVINO CPU and ONNX Runtime CPU in that order.

## Rebuild

1. Prepare a working directory with [FFmpeg at 664db42](https://github.com/FFmpeg/FFmpeg/archive/664db42f0f111608bd61180d57c0de3116e3e8aa.tar.gz) as `ffmpeg.tar.gz`, the [Windows OpenVINO 2026.5 SDK](https://storage.openvinotoolkit.org/repositories/openvino/packages/2026.5/windows/) and [Microsoft.ML.OnnxRuntime 1.24.4](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.24.4) extracted into `ort`.
2. Set `FIXMYVID_DNN_TOOLCHAIN` in Git Bash to the Windows folder containing the [WinLibs GCC 16.2.0 / MinGW-w64 14.0.0 UCRT toolchain](https://winlibs.com/). Use a path without spaces and run `bash tools-preparation/dnn/build-ffmpeg.sh <build-directory>` from the checkout. The bundled `SOURCE` folder contains the exact FFmpeg archive, patch and build script.
3. Extract [Microsoft.ML.OnnxRuntime.DirectML 1.24.4](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime.DirectML/1.24.4) and [Microsoft.AI.DirectML 1.15.4](https://www.nuget.org/packages/Microsoft.AI.DirectML/1.15.4) into `ort-directml` and `directml`. Save [the opset 10 Model Zoo ESPCN](https://huggingface.co/onnxmodelzoo/super-resolution-10/blob/395472c4b6b92f788357237983d83fd913cfe7e3/super-resolution-10.onnx) as `espcn.onnx`. With Python and the `onnx` package available for model preparation, run `./tools-preparation/dnn/Stage-Dnn.ps1 -Lab <build-directory> -Toolchain <toolchain-directory>`. The staging script checks the original model hash.
4. Build Fix My Vid. The project includes the staged bundle when available. Run `dotnet run --project tests/FixMyVid.Smoke -c Release` to verify the app workflow.

The ESPCN checkpoints retain the original ONNX Model Zoo convolution weights and replace the fixed-size pixel shuffle with a frame-size-independent ONNX operator. The OpenVINO variant specifies a reference size and the filter reshapes it to the input video. The reference model is offered under Apache 2.0.

The bundle includes the relevant licenses for FFmpeg, ONNX Runtime, DirectML, OpenVINO and oneTBB. [MinGW-w64 winpthreads source and license](https://github.com/mingw-w64/mingw-w64/tree/v14.0.0/mingw-w64-libraries/winpthreads).
