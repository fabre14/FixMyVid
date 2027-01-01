# Fix My Vid Roadmap

## Desktop 1.5

See the [1.5.0 guide](RELEASE_1_5.md) for updates, Smart Batch, scene thumbnails and source-to-output comparisons.

## Desktop 1.4

Subtitle Studio and Smart Batch are available. Next priorities include OCR quality on real discs and more language profiles.

## Desktop 1.3

See the [1.3.0 changelog](CHANGELOG.md) for combined fixes, subtitle conversion and clip-based web exports.

## Desktop 1.2

The [1.2.0 changelog](CHANGELOG.md) covers the redesigned library and editors, track selection within a single fix, automatic integrity checks and synchronized restoration previews. The next usability checks should cover keyboard navigation, high-DPI screens and feedback from users with large libraries.

## Earlier milestones

The original public beta started with [v0.3.0-beta.4](https://github.com/fabre14/FixMyVid/releases/tag/v0.3.0-beta.4). The version ranges below describe the earlier plan.

## Phase 1 · Stabilization and Windows CI (v0.3.1 / v0.4.0)

- Test the public installer on a clean Windows x64 environment. Cover .NET 8 Desktop Runtime detection, shortcuts, FFmpeg and FFprobe configuration, and the first optional model download.
- **Deterministic NVENC fallback and Windows smoke CI.** The isolated HDR10 fallback passed 20 consecutive runs and the full local suite passed 294 checks. [Windows smoke tests](https://github.com/fabre14/FixMyVid/actions/workflows/ci.yml) runs on pushes and pull requests to `master`, with failure logs attached. CI uses FFmpeg 8.1.2, the locally validated baseline. Hardware-dependent coverage runs when the required optional tools and GPU are available.
- Investigate the R128 timeline and stream-copy assertion that failed on FFmpeg 9.1 before updating the CI baseline.
- Move remaining planning and validation logic from `MainWindow`, `RestorationEditor` and `ConversionEditor` into testable services or view models. Verify existing entry points with regression tests.

## Phase 2 · Dark Studio interface (v0.5.0) · Complete

- Shared dark tokens, controls and monochrome icons unify contrast, spacing and tabular metrics. Restoration and conversion options use testable models outside the windows.
- The desktop workspace provides Conversion, Restoration, Queue and Logs, a contextual inspector, tool status and a compact execution bar. Queue shows persisted jobs and Logs shows activity from the current session.
- The built-in comparison plays two synchronized panes with a movable before-and-after divider, timeline seeking and 1:1 comparison-pixel zoom. The side-by-side file can also open in the system player.

## Phase 3 · Persistent workflow and automation (v0.7.0)

- **Step 3A complete.** The desktop queue persists conversion and restoration jobs, recovers interrupted work, and supports pause, priority changes, retries, cancellation and a configurable shared concurrency limit. [Queue behavior and storage](QUEUE.md)
- **Step 3B delivered.** Save and exchange JSON presets for advanced conversion, restoration, crop and audio normalization. Apply them to selected sources or use them with opt-in watch rules. Watch rules filter by extension, wait for files to settle, remember dispatched file revisions and write to a separate destination. [Presets and watch folders](WORKFLOWS.md)
- Codec and resolution filters for watch rules remain backlog items.

## Before Phase 4 · Studio workflow cleanup

- Configure conversion, restoration, crop and loudness below the video library. Use the same execution bar to run now or send work to the queue. Review commands, tracks, subtitles, presets and watch rules within the studio.
- Settings now includes default job dispatch, the persistent queue limit and the model cache path alongside media tool diagnostics. Provider credential fields were removed from the desktop Settings.
- The narrower source inspector shows FPS and pixel format from the scan when available. Settings fits its contents and both Settings and the sample comparator respect the available work area.

## Phase 4 · Library analysis and batch tools (v0.9.0 → v1.0) · Complete

- **Step 4A delivered.** The library health scan reports decode failures, track timing and silence warnings, unidentified codecs and inconsistent HDR signaling. Filter affected files and export JSON. [Library integrity](LIBRARY_HEALTH.md)
- **Step 4B delivered.** Conversion detects hard scene changes and creates a separate MKV with chapter marks. Restoration shows a queue concurrency recommendation based on workload size and available memory. [Scene chapters and hardware guidance](SCENES_HARDWARE.md)
- Follow-up ideas include range editing, silence-based chapters, and adaptive worker tiles with workload-specific validation.

## Delivered

- Windows Forms video-library analyzer with TV/Plex/USB compatibility profiles.
- Safe FFmpeg plans, preview, progress, cancellation, reports, and non-destructive `_fixed` outputs.
- Per-file and batch stream selection: retain selected video, audio, and subtitle tracks; convert selected audio to AC-3 640k 5.1 and selected video to H.264 where chosen.
- Subtitle tools: OpenSubtitles search, local SRT embedding, season SRT matching/embedding, and batch extraction. Text subtitles can be converted to SRT; image subtitles are preserved in `.mks` because OCR is required.
- Multi-provider batch episode renaming with a preview, collision checks, and explicit confirmation: TVmaze without a user key; optional user-owned keys for TMDb and OMDb; and a TheTVDB v4 project key with optional subscriber PIN. Credentials are encrypted for the current Windows user.
- Windows Forms interface refresh: dashboard header, compatibility counters, clearer primary actions, selected-file details, and collapsible activity log. It is preserved in `FixMyVid.Legacy` as a functional fallback.
- WPF is now the root application: it runs real profile-based analysis, filters and displays results, and runs safe automatic conversion of selected files through the established engine bridge.
- WPF media-track workflow: choose retained video/audio/subtitle positions from a reference file, validate the batch, optionally transcode the retained audio/video, and create `_fixed` outputs.
- WPF subtitle toolbox: embed one local SRT, safely match one SRT per episode across a selected batch with a preview, and extract selected subtitle tracks with optional text-to-SRT conversion.
- WPF selected-file detail toolbox: shows container, video/audio/subtitle streams, detected issues, status, and the exact recommended conversion before execution.
- Desktop Settings configures FFmpeg and FFprobe, output validation, job dispatch and the queue limit.
- WPF OpenSubtitles search: candidate review, external SRT download, and optional post-download embedding.
- WPF offline episode renaming: manual formats, SxxExx detection, collision-safe preview, and explicit batch confirmation.
- WPF TVmaze episode renaming: public no-key series search, series selection, episode-title preview and collision-safe batch rename with the required attribution notice.
- WPF conversion choice: per-file recommendations or a common manual audio/subtitle/video/remux action, preflight-validated across the selected batch.
- WPF unified online renaming: TVmaze, TMDb, TheTVDB and OMDb use one provider selector, series picker, episode-title preview and collision-safe confirmation workflow.
- WPF conversion preview and reporting: inspect the exact FFmpeg commands and destinations without execution, then export the current analysis as a portable JSON report.
- Drag and drop: drop a folder or a file into the modern window to set the analysis folder quickly.
- Reusable batch media profiles: choose Spanish, English, or all audio; retain the best-quality stream per language; choose whether to remove all subtitles, retain all of them, or retain only selected subtitle languages; and optionally transcode retained audio to AC-3. Profiles can be saved per Windows user and are applied per file rather than by fragile track position.
- Detected-season selection: select one `SxxExx` or `x`-style episode and select the visible episodes from that season for any batch operation.
- Rename sidecars together with their episode: common subtitle, metadata and artwork sidecars with the same basename are collision-checked and moved only as part of a safe rename operation.
- Optional post-conversion FFprobe validation, stored per Windows user and disabled by default for users who prefer maximum throughput.
- Local web workspace: pairing, granted-folder analysis, conversion preview/execution with progress and cancellation, plus advanced stream selection and batch audio/subtitle language profiles. The browser only calls the paired loopback engine and every output remains a local `_fixed` file.
- Local dashboard packaging: the release build statically exports the Next.js workspace and bundles it with the loopback engine at `/app/`; the launcher opens this local UI directly. This avoids relying on a hosted site reaching local HTTP.
- Local web workspace now also includes safe manual/TVmaze rename workflows, settings with user-owned OpenSubtitles credentials, and OpenSubtitles search/download.
- Local incomplete-download recovery: readable sources can be copied into validated `_recovered.mkv` outputs with source-stability checks, disk-space preflight, progress/ETA, cancellation, and clear container-specific success guidance.

- Native streaming for RIFE, SPAN, Real-CUGAN and Real-ESRGAN (film and animation). The existing model packages and CLI fallbacks are available.
- Picture cleanup at original resolution and a side-by-side comparison for 20-second samples.
- Automatic restoration encoder probes for NVENC, QSV and AMF with software fallback. HDR10 also verifies color metadata using a fragment of the source.

- Opt-in restoration benchmark profiles for native worker initialization and inference, FFmpeg video decode/encode and finalization, CLI process duration, and sampled peak process RAM and dedicated GPU memory.

- Restoration encoder tests on controlled source fragments cover automatic H.264 and HEVC SDR, HEVC HDR10, both audio tracks and their timestamps, and a single software retry from the source after a hardware encoding failure. NVENC was exercised on hardware. QSV and AMF candidate rejection was simulated.

- Optional mild deblocking or denoising before SDR upscaling and RIFE. Pre-cleanup defaults to Off and is available in the sample workflow.

- Optional multi-section black-bar detection and even crop review for single-file conversion and restoration, with aspect, cadence, audio and HDR10 regression coverage.

- Optional two-pass EBU R128 normalization for one or all audio tracks in picture restoration and standalone single-file conversion.

## Other backlog items


- Allow a configurable naming template, including title-only and episode-number-only variants.
- Add a no-key Wikimedia/Wikidata lookup only as a search-assistance fallback; do not use it for automatic episode titles until its season/episode data is reliable enough.
- Reassess episode renaming before bringing it back to the desktop interface. Test real libraries and review whether manual edits to previewed names are useful.
- Evaluate RealBasicVSR for temporal restoration with real footage. Check seams across processing blocks, GPU memory, throughput, and Windows packaging before adding it. RIFE handles interpolation in the current app.
- Compare APISR with Real-CUGAN on compressed animation and confirm the intended distribution terms for the APISR checkpoints. Assess SwinIR/HAT only if sample comparisons show a benefit for the added runtime.
- Evaluate Anime4K for live player previews. Keep DeepFilterNet for dialogue cleanup and treat vocal separation or speech bandwidth restoration as separate audio tasks.
- Evaluate a separate FFmpeg build for DNN only after selecting a compatible model. Confirm the dnn_processing filter and the desired backend, then validate tensor layout, pixel format, execution provider and throughput. Start with ONNX Runtime or OpenVINO and a lightweight 2× model. Compare with the existing shader path before adding a preset.
- Add a reusable preview/export for rename plans before execution.
- Closed-alpha packaging: the recommended lightweight Local installer runs the Launcher and Engine only for the active session; the Complete installer retains the optional native desktop app as a separate package choice. Both use the Windows .NET 8 Desktop Runtime.
- Build a separate hosted landing/download experience that never processes media and does not call the local engine directly.
- Obtain a trusted Authenticode certificate and sign installers before the first stable public release; preserve the same publisher identity so SmartScreen reputation can accumulate.
- Complete browser acceptance tests for pairing, granted folders and each advanced action from the packaged dashboard.

## Future / Research

- OCR workflow for PGS, VobSub, and other bitmap subtitles, with clear confidence/review controls.
- Additional subtitle formats and language detection from sidecar names.
- Episode-order selection for specials and alternate orders.
- Test suite covering ffprobe fixtures, FFmpeg plan generation, SRT matching, TVmaze matching, and rename collision handling.
- Signed release artifacts and automated release notes.
- Accessibility and localization of the Windows UI, including Spanish-first labels.

## Public-release Checklist

- Validate FFmpeg redistribution and license notices for the selected build.
- Keep OpenSubtitles credentials user-owned and encrypted per Windows user.
- Preserve TVmaze attribution and CC BY-SA obligations when showing or storing its metadata.
- Never embed a secret TMDb application token in a distributable executable; use user credentials or a server-side proxy.
- Review current TheTVDB and OMDb API terms, project-key/PIN requirements, attribution, and rate limits before any public release.
- Test rename previews with duplicated episode files, existing target names, specials, and interrupted operations.
