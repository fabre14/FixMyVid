# Windows dependency audit

Scope: [v1.5.0](https://github.com/fabre14/FixMyVid/releases/tag/v1.5.0) and the proposed 1.5.1 signing boundary. This inventory documents provenance and packaging. It does not certify license compliance, absence of vulnerabilities or SignPath approval.

The local 1.5.0 installer matched the SHA-256 published by GitHub, 8F018865980B78FF20BF09B0F8E9286AE91B135A15B2E474CC9D060D40611E49. The Inno build log lists 77 inputs including six application files, two notices and 69 tools files. Hashes below are based on the build inputs, not an independent extraction of that installer.

## Included and external components

| Component | Origin and treatment |
| --- | --- |
| Desktop, legacy PowerShell bridge, profiles | MIT project sources. No direct NuGet PackageReference in the four project files. Windows PowerShell, .NET 8 Desktop Runtime x64 and the user's FFmpeg and FFprobe are external. Inno Setup builds the Windows installer. |
| OCR | [16 files](../scripts/ocr.sha256) including Tesseract, Leptonica, English and Spanish data and notices. Native files and language models matched [upstream baselines](SIGNPATH.md). Keep codec notices. |
| C++ runtime | Three Microsoft VC143 x64 DLLs had valid Windows signatures. Check redistribution authorization under the applicable Visual Studio terms and obtain a SignPath system-library determination. |
| ESPCN | [Build and model sources](../tools-preparation/dnn/README.md). Includes modified FFmpeg with LGPL notice, source archive, patch and build script, winpthreads, ONNX Runtime, OpenVINO, oneTBB, adapted ESPCN models and DirectML. DirectML.dll has Microsoft-specific terms separate from the MIT sample code. Do not assume it qualifies as a system library. |
| RIFE and upscaling | [RIFE](../tools-preparation/rife-stream/README.md) and [upscaling](../tools-preparation/span-stream/README.md) workers use NCNN and upstream inference code. Preserve source, notices and RIFE weights. Mixed-origin binaries are outside the proposed direct signing targets. |
| Legacy web dashboard | Separate from the installer and static landing. Its npm lock lists 434 non-root entries including optional platform and development packages. Next and React are dashboard dependencies only. |

The [53 additional file hashes](../scripts/native-1.5.0.sha256) cover the CRT and all three restoration folders including sources and notices. A hash change requires reviewing the source and regenerating the baseline deliberately.

## First-use downloads

All eight resources matched the SHA-256 values in [RestorationTools.cs](../src/FixMyVid.Desktop/RestorationTools.cs) when fetched for this audit. They are separate from the installer. See [notices and source links](THIRD_PARTY_NOTICES.md). These are repository license indicators, not blanket grants for every trained model or prebuilt archive.

- Real-ESRGAN (BSD-3-Clause), Real-CUGAN and RIFE (MIT), SPAN ncnn (AGPL-3.0).
- DeepFilterNet (MIT and Apache license files), FSRCNNX (GPL-3.0) and Anime4K (MIT).
- The pinned [bd.rnnn repository](https://github.com/richardpl/arnndn-models/tree/0fda24c46d78f0207d820bb970fbe85c1971b39c) has no clear repository-wide license declaration. Keep the model external. Seek clarification of model terms before any redistribution.

## Release decision

The standard build and public installer retain the engines. Minimal CI is a packaging test only. Production signing requires both inventories, omits personal settings and stops before submission if dependencies are missing. The hosted signing job does not yet provision native packs. Keep it disabled until the Foundation confirms the scope including the runtime downloads, DirectML, VC runtime and model terms, and the native build steps have been reviewed. If a component cannot be included, test a separately provisioned alternative for feature parity before changing distribution. Never sign third-party binaries as Fix My Vid.

[Signing and privacy policy](CODE_SIGNING.md) · [Maintainer checklist](SIGNPATH.md)
