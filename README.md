# <img src="docs/images/fixmyvid-mark.png" width="36" height="36" alt=""> Fix My Vid

Fix My Vid is a local video workbench for Windows. Open a library, inspect its media, and set up work directly in the Dark Studio workspace. Review the proposed changes, then create a copy or select **Add to queue**. Your original stays intact.

[Project website](https://fixmyvid.pages.dev) · [Build and test](docs/DEVELOPMENT.md) · [Changelog](docs/CHANGELOG.md) · [Code signing policy](docs/CODE_SIGNING.md) · [Privacy](docs/CODE_SIGNING.md#privacy-policy) · [Dependencies](docs/DEPENDENCY_AUDIT.md) · [Report an issue](https://github.com/fabre14/FixMyVid/issues/new/choose)

![Example library with illustrated thumbnails and the proposed audio fix](docs/images/desktop.png)

**New in 1.5.0** · [Subtitle Station](docs/SUBTITLE_STATION.md) includes English and Spanish OCR. Compare source and result, review Smart Batch rules and use thumbnail timelines. [Release guide](docs/RELEASE_1_5.md) · [Changelog](docs/CHANGELOG.md)

## Work in the studio

| View | What it does |
| --- | --- |
| **Library** | Checks playback compatibility, recommends a remux or conversion, and previews the FFmpeg plan. Convert eligible Dolby Vision to HDR10 or SDR, choose tracks, handle subtitles, crop black bars or normalize loudness with EBU R128. |
| **Restore** | Resize with Lanczos, shaders or AI. Detect fields and recover film cadence, clean picture or dialogue, combine supported models with RIFE and compare a short sample. [Restoration guide](docs/RESTORATION.md) |
| **Split** | Set **In / Out** with sliders or millisecond fields. **Copy streams** starts at a keyframe within the selection. **Precise** encodes the requested range as FFV1/FLAC. Mark existing chapters or detected scenes to export individual clips, or generate a separate MKV with chapter marks in Library. [Split and chapters](docs/SCENES_HARDWARE.md) |
| **Web export** | Start with an editable preset for 4chan, Discord, Reddit, X or Telegram, or choose settings manually. Limit duration, resolution and size in MB without upscaling. The bitrate budget reserves room for audio and muxing, then checks the actual file size before saving. [Web export guide](docs/WEB_EXPORT.md) |
| **Queue and Activity** | Run jobs immediately or dispatch them to the persistent queue. Pause dispatch, reorder or retry jobs, adjust concurrency and review progress. The queue lives in `%LOCALAPPDATA%\FixMyVid\queue.json`. [Queue behavior](docs/QUEUE.md) |

Use **Library → … → Analyze integrity** for quick or full checks for decode failures, track timing issues, silence and inconsistent HDR signaling. Findings appear in the table and inspector and can be exported as JSON. Save or import presets and pair them with opt-in **Watch Folders** to enqueue stable new files. [Integrity checks](docs/LIBRARY_HEALTH.md) · [Presets and Watch Folders](docs/WORKFLOWS.md)

## Get started on Windows

[Fix My Vid 1.5.0](https://github.com/fabre14/FixMyVid/releases/tag/v1.5.0) is available for Windows x64. The installer is unsigned. The release notes list its SHA-256 and verification results. For a source build, install the **.NET 8 SDK** and run:

```powershell
./scripts/Compilar_FixMyVid.ps1
./Abrir_FixMyVid.cmd
```

The framework-dependent installer requires the **.NET 8 Desktop Runtime (x64)**. Install FFmpeg and FFprobe and set their paths in **Settings** if they are outside your system path. Native AI video modes require a Vulkan-capable GPU and driver. The app checks pinned downloads against SHA-256 when fetching optional tools and models. The [build guide](docs/DEVELOPMENT.md) covers optional AI components, packaging and tests.

## Restoration and HDR

Lanczos and native picture cleanup can preserve verified HDR10 in HEVC Main 10. The app probes hardware encoding and can retry in software. Vulkan AI workers process 8-bit SDR. The native RIFE, SPAN, Real-CUGAN and Real-ESRGAN workers stream frames in memory, with CLI fallback. Model and GPU choice affect processing time, so compare a short sample before committing to a full film. [Supported methods and hardware](docs/RESTORATION.md)

[MIT License](LICENSE) · [Third-party notices](docs/THIRD_PARTY_NOTICES.md) · [Security reporting](docs/SECURITY.md) · [Visual identity](docs/BRAND.md)

Compatibility depends on the device and player. For a useful bug report, include the player or TV model, the media format and the action you tried. A short test clip or FFprobe summary is enough to start. [Issue templates](https://github.com/fabre14/FixMyVid/issues/new/choose)
