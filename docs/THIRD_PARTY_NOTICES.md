# Third-party notices

## Microsoft .NET

Fix My Vid's current lightweight installers require the Windows .NET 8 Desktop Runtime and do not redistribute that runtime. Microsoft .NET is not a product of Fix My Vid, and Microsoft does not endorse this application.

## FFmpeg

Fix My Vid uses the user's configured FFmpeg and FFprobe for general media processing. FFmpeg is available from the [official FFmpeg download page](https://ffmpeg.org/download.html), which links to source code and Windows build providers.

FFmpeg is a trademark of Fabrice Bellard. Its licensing can be LGPL or GPL depending on the particular build and enabled components. See the [FFmpeg legal page](https://ffmpeg.org/legal.html) for details.

## Optional restoration components

- Fix My Vid downloads the [Real-ESRGAN v0.2.5.0 Windows portable release](https://github.com/xinntao/Real-ESRGAN/releases/tag/v0.2.5.0) on first use of an AI video mode. The upstream project publishes its [BSD 3-Clause license](https://github.com/xinntao/Real-ESRGAN/blob/master/LICENSE).
- Fix My Vid downloads the [DeepFilterNet v0.5.6 Windows command-line release](https://github.com/Rikorose/DeepFilterNet/releases/tag/v0.5.6) on first use of dialogue cleanup. See the upstream project's [source and license files](https://github.com/Rikorose/DeepFilterNet).
- Other optional engines use the published Windows archives for [SPAN ncnn](https://github.com/TNTwise/SPAN-ncnn-vulkan/releases/tag/20240831-055257), [Real-CUGAN ncnn](https://github.com/nihui/realcugan-ncnn-vulkan/releases/tag/20220728) and [RIFE ncnn](https://github.com/nihui/rife-ncnn-vulkan/releases/tag/20221029). The original archives provide the executables and models.
- The native Vulkan modes use the upstream [FSRCNNX 1.1 shader](https://github.com/igv/FSRCNN-TensorFlow/releases/tag/1.1) and the [Anime4K v4.0.1 shaders](https://github.com/bloc97/Anime4K/releases/tag/v4.0.1). RNNoise uses the published [bd.rnnn model for FFmpeg](https://github.com/richardpl/arnndn-models/blob/0fda24c46d78f0207d820bb970fbe85c1971b39c/bd.rnnn).

The desktop application gets these optional components directly from their upstream releases at runtime. Windows x64 builds can also include the local ESPCN pack, with a separate LGPL FFmpeg executable, modified ONNX Model Zoo ESPCN weights, ONNX Runtime, Microsoft DirectML and Intel OpenVINO with oneTBB. The source archive, build configuration, model preparation and license notices accompany the pack. See the [ESPCN bundle notes](../tools-preparation/dnn/README.md).

The optional native RIFE streaming bundle uses the MIT-licensed RIFE 4.6 pipeline and model from the [RIFE 20221029 release](https://github.com/nihui/rife-ncnn-vulkan/releases/tag/20221029), and Tencent's [NCNN 20261020](https://github.com/Tencent/ncnn/releases/tag/20261020) BSD-licensed SDK. The bundle includes both notices. See the [RIFE build instructions](../tools-preparation/rife-stream/README.md).

The optional upscaling worker can include the MIT-licensed Real-CUGAN inference code from the [20220728 release](https://github.com/nihui/realcugan-ncnn-vulkan/tree/20220728) and the MIT-licensed Real-ESRGAN inference code from [Real-ESRGAN-ncnn-vulkan v0.2.0](https://github.com/xinntao/Real-ESRGAN-ncnn-vulkan/tree/v0.2.0). Both use the same NCNN SDK. Package the corresponding MIT notices and the NCNN notice beside the worker. See the [upscaler build instructions](../tools-preparation/span-stream/README.md).

## Subtitle Station OCR

Fix My Vid runs the x64 Tesseract command line locally. The unmodified Windows files come from [TesseractOCR 5.5.11](https://www.nuget.org/packages/TesseractOCR/5.5.11) under runtimes/win-x64/native. The English and Spanish recognition models are from [tessdata_fast](https://github.com/tesseract-ocr/tessdata_fast). Tesseract and these models use the Apache License 2.0. See tools/ocr/licenses for the license text, Leptonica notice and image codec notices. This software is based in part on the work of the Independent JPEG Group.

The native runtime also uses Microsoft Visual C++ x64. For local deployment the build can copy the app-local CRT from the developer's Visual Studio redistributable directory. Set OcrCrtDir to the x64 CRT directory when building on a different toolchain. Microsoft components are separately licensed and are not part of the Apache license. Standard local builds can include unmodified Microsoft Visual C++ x64 runtime files from the Visual Studio redistributable directory. These files remain subject to the Microsoft software license terms. The minimal CI rehearsal excludes these files and requires the Microsoft Visual C++ x64 runtime on the host for OCR. See [Microsoft deployment guidance](https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files).
