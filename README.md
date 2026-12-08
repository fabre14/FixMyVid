# <img src="docs/images/fixmyvid-mark.png" width="36" height="36" alt=""> Fix My Vid

**Restore and upscale video on Windows.** Try AI models for film and animation, smooth motion with RIFE and compare a sample before processing the full file. Fix My Vid also checks playback compatibility and manages audio and subtitle tracks. Processing stays on your PC and saves a new copy beside the original.

[Project website](https://fixmyvid.pages.dev) · [Restoration guide](docs/RESTORATION.md) · [Build and test](docs/DEVELOPMENT.md) · [Changelog](docs/CHANGELOG.md) · [Report an issue](https://github.com/fabre14/FixMyVid/issues/new/choose)

![Fix My Vid showing the media library and a recommended Dolby Vision fix](docs/images/desktop.png)

## What you can do

| Task | Where to start |
| --- | --- |
| A video will not play in Plex or on your TV | Open its folder and select **Recommended fix** for the suggested remux or conversion. |
| Dolby Vision plays with purple colors | In **Conversion**, use the recommended action to convert supported Dolby Vision to HDR10. Select **Dolby Vision to SDR** when needed. |
| Keep selected audio or subtitles | Use **Choose tracks** to select what goes into the new file. **Subtitle tools** imports or extracts subtitles and converts supported text tracks to SRT. Image subtitles need a separate OCR step. |
| Restore a low-resolution video or animation | Open **Restore and upscale** and choose a goal. Try Lanczos, lightweight shaders or a dedicated AI model and compare a 20-second sample. |
| Clean up a DVD, TV recording or noisy dialogue | Detect or override field order, recover film cadence, clean the picture at its original size or add a cleaned audio track. |
| Remove black bars or even out loudness | Review a suggested crop before applying it, or normalize one or all audio tracks with two-pass EBU R128. |

## Get started on Windows

On Windows x64, look for the desktop installer on the [GitHub Releases page](https://github.com/fabre14/FixMyVid/releases). For a source build, install the **.NET 8 SDK** and run:

```powershell
./scripts/Compilar_FixMyVid.ps1
./Abrir_FixMyVid.cmd
```

The framework-dependent installer requires the **.NET 8 Desktop Runtime (x64)**. Install FFmpeg and FFprobe and set their paths in **Settings** if they are outside your system path. Native AI video modes require a Vulkan-capable GPU and driver. The app checks pinned downloads against SHA-256 when fetching optional tools and models. The [build guide](docs/DEVELOPMENT.md) covers optional AI components, packaging and tests.

Select a folder, choose a video and pick an action. Check the suggested output before starting, or generate a short sample in **Restore and upscale**.

## Restoration and HDR

Lanczos and native picture cleanup can preserve verified HDR10 in HEVC Main 10. The app probes hardware encoding and can retry in software. Vulkan AI workers process 8-bit SDR. The native RIFE, SPAN, Real-CUGAN and Real-ESRGAN workers stream frames in memory, with CLI fallback. Model and GPU choice affect processing time, so compare a short sample before committing to a full film. [Supported methods and hardware](docs/RESTORATION.md)

[MIT License](LICENSE) · [Third-party notices](docs/THIRD_PARTY_NOTICES.md) · [Security reporting](docs/SECURITY.md) · [Visual identity](docs/BRAND.md)

Compatibility depends on the device and player. For a useful bug report, include the player or TV model, the media format and the action you tried. A short test clip or FFprobe summary is enough to start. [Issue templates](https://github.com/fabre14/FixMyVid/issues/new/choose)
