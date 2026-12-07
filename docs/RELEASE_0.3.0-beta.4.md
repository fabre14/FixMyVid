# Fix My Vid 0.3.0-beta.4

This Windows desktop beta checks video compatibility, fixes playback issues and restores older media locally. It writes a new file beside the original.

- Use **Recommended fix** for common playback issues, including supported Dolby Vision conversions. Choose audio and subtitle tracks, import or extract subtitles, and convert supported text tracks to SRT. Image subtitles need a separate OCR step.
- Restore old footage with multi-section interlace detection, manual field order, film cadence recovery, optional pre-cleanup and black-bar detection. Review a short before-and-after sample.
- Stream RIFE, SPAN, Real-CUGAN and Real-ESRGAN frames in memory with the native workers. The original CLI tools remain available as a fallback. Benchmark profiles report processing stages and sampled memory.
- Keep supported HDR10 with Lanczos or native picture cleanup. The encoder probes a source fragment and can retry in software if the GPU encode fails.
- Normalize a selected audio track or all tracks with two-pass EBU R128.

## Installation

Download `FixMyVid-Setup-0.3.0-beta.4-desktop-framework-dependent.exe` from the release. Install the .NET 8 Desktop Runtime for Windows x64, then configure FFmpeg and FFprobe in **Settings**. **The installer is unsigned. Installation on a clean Windows system is still pending.** Optional AI tools and models may be downloaded when first used.

## Known limitations

- Vulkan picture models process 8-bit SDR. Use the supported native modes to keep HDR10 or explicitly convert eligible HDR10 to SDR before AI processing.
- Film models such as Real-ESRGAN x4plus can take hours on a full-length video. Use a short sample to judge speed and output quality on your hardware.
- Playback support varies by TV, player and audio codec. The local smoke suite passed 294 checks with synthetic media. The beta has no blanket device compatibility guarantee.

[MIT License](../LICENSE) · [Build and test](DEVELOPMENT.md) · [Restoration guide](RESTORATION.md) · [Third-party notices](THIRD_PARTY_NOTICES.md) · [Changelog](CHANGELOG.md)
