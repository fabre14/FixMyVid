# Changelog

## v1.5.1 · In development

- Update downloads now time out on stalled transfers and clean up canceled downloads. Signing builds also verify the Windows signature, timestamp, certificate, product and version before starting setup.
- Subtitle Station explains how to restore a missing Visual C++ runtime before decoding subtitle images.
- Windows packaging checks OCR files against a reviewed inventory and excludes local settings. Production signing also requires the full native restoration and OCR runtime inventory.

## v1.5.0 · 2027-01-01

- Compare source and result before creating a copy. Smart Batch shows retained streams, processing and skipped files. Estimates use source bytes and stream bitrates. Variable-quality encodes and missing metadata are identified separately.

- Check stable GitHub releases from the version button. Download and verify the Windows installer before confirming. The history is available offline.
- Subtitle Station adds local English and Spanish OCR, a scene player, cue timing and MKV export.
- Smart Batch saves language presets, filters forced and SDH tracks and sends reviewed jobs to the queue. Queued OCR text is stored in local job history.
- Split, Web Export and Restore share a clickable scene strip. Drag the nearest boundary, Ctrl for In or Shift for Out.
- Fixes are grouped by purpose. More tools reveals advanced compatible options.

## v1.4.0 · 2026-12-26

### Subtitle Studio

Choose one video and open **Subtitle Studio**. Load a text track or import a UTF-8 SRT. Select a cue, preview it over a still frame and edit the right column beside the extracted text. The overlay approximates plain text, without ASS styling. Enter a signed offset in milliseconds and optionally an additional drift at the last cue. Apply timing once, then export before closing or switching tracks. Language estimates use common words in English, Spanish, French, German, Portuguese and Italian. Short samples can be inconclusive.

For DVD and PGS tracks, install Tesseract 5 with the relevant trained data, put its directory on PATH and restart Fix My Vid. OCR runs locally using temporary images. Untagged tracks use English. Review all results, especially the warning marks for uncertain cues. Image transitions can produce extra or missing cues and a missing end or a duration above one minute gets a flagged two-second estimate. Keep the original video.

### Smart Batch

Mark files and open **Smart Batch**. Enter audio languages in order, for example `eng, spa`, and `eng` for subtitles. Use the codes stored in the files. Use `*` for all or leave subtitles blank for none. Review files before creating copies. Missing requested languages skip that file. Priority is based on track metadata, not speech detection. SDH and forced labels use flags and title hints.

Select SRT for embedded text conversion and interactive DVD / PGS OCR review. Closing a review without approval skips that file. OCR timings are checked against the approved SRT. Video is copied unless you opt into HDR10 to SDR. That conversion encodes audio to AC-3. With video copy the optional audio rule targets DTS and TrueHD only. Batch jobs run in sequence using their own rules, independently of staged edits and the queue.

## v1.3.0 · 2026-12-26

- The playback profile now applies from the top bar. Changing it keeps the focused file and staged edits for unchanged sources with cached metadata.
- **Main fix** lists relevant conversions. **More** reveals additional compatible tools. Combine HDR10 to SDR with **Normalize audio** and **Remove subtitles** in one output, immediately or through the queue. The combined audio filter uses dynamic loudness normalization at −23 LUFS and AC-3. Choose the standalone two-pass R128 tool for measured normalization.
- **Media tracks** has scrollable lists, Select all, Deselect all and a language selector. Choose **Keep only** to keep matching subtitle tracks. Batch choices use the reference file's track positions. Check the order before mixing files.
- Convert selected ASS, SSA, WebVTT, mov_text, text or SubRip tracks to embedded SRT in an MKV copy. Before publication the app checks packet counts, start times and durations (40 ms tolerance), plus unreadable text markers. Fonts, positioning and animation cannot be preserved. DVD and PGS tracks need OCR and cannot be converted here.
- **Web export** now accepts In and Out times and sliders with a reference frame. The bitrate budget follows the selected interval, including queued jobs. Use **Full video** to reset it.
- **Workflows** explains saved presets and opt-in watch folders. Per-file track edits and combined switches belong to the current job.

## v1.2.0 · 2026-12-20

### Desktop studio

- Drag the timeline in Restore to choose a scene. Preview & compare renders up to 20 seconds and opens synchronized playback.
- Integrity checks isolate AC-3 decode failures and distinguish recoverable packets from an unreadable track.
- **Media tracks → Save for fix** stages track positions on the selected videos. Review or reset them before creating a copy. Command preview, direct conversion and queued fixes use the same maps. Reloading the library clears unsent selections. **Choose by language** is a separate operation.
- Automatic quick integrity checks follow the focused video. Manual checks reveal the result under **Source details**.
- Navigation and library menus retain the dark palette during selection and processing.
- Open a folder, select individual videos or drop them into **Library**. The video list shows optional local thumbnails, duration and compatibility. Use the table icon for the full technical view.
- Choose a playback profile in one step. Review the proposed changes to picture, sound and subtitles alongside the selection. The action button shows what will run. Its arrow switches between immediate processing and the queue.
- Switch between **Library**, **Restore**, **Split** and **Web export** with the selection intact. **Picture and encoding** holds the advanced restoration controls.
- **Queue** offers actions for the selected job's current state. **Activity** keeps logs and diagnostics available separately.

## v1.1.0 · 2026-12-19

### Library and performance

- Switching playback profiles reuses FFprobe metadata for unchanged videos and calculates compatibility again. **Rescan folder** always reads the media afresh. Metadata stays in memory for the open library.
- Searching keeps the current table when the results are unchanged. Integrity checks and batch selections update individual rows.
- A direct multi-clip export in Copy mode reads the keyframe index once for each source revision.
- Direct and queued conversions share progress and cancellation handling. The scheduler checks active output folders once per dispatch pass. Progress checkpoints are grouped across jobs, while changes to job state still save immediately.
- The desktop continues to use the existing PowerShell, FFmpeg, FFprobe, RIFE, SPAN, Real-CUGAN and Real-ESRGAN engines.

### Stability

- A batch with hidden marks pauses until the user shows the selection, keeps only visible marks or clears the batch. Season selection checks the series and folder. Dropping videos limits analysis and rescans to the dropped paths.
- Queued jobs check the source revision on every attempt. Watch rules track revisions independently, and removing an unfinished watched job offers rediscovery or an explicit skip. Queue and segment durations show total hours.
- Conversion previews reserve distinct names for same-stem inputs. The desktop can reveal the actual published outputs. Split and Web export respect the chosen destination and wait for active jobs when running directly.
- Subtitle tools can configure or remove the current user's encrypted OpenSubtitles key. Precise cuts explain the lossless format and omitted tracks.
- Cancellation is checked before conversion publication. Temporary cleanup tolerates locked files. Invalid queue and workflow records produce diagnostics.

## v1.0.0 · 2026-12-10

- Split shows an inline In/Out reference frame without writing image files.
- Settings adds a Web export size reserve, an optional output folder for Split and Web export, and cleanup of leased restoration work abandoned for at least 48 hours. Verified models and samples stay in their own folders.

- Added a persistent job queue with pause, retry, priority and a configurable concurrency limit, plus reusable JSON presets and opt-in watch folders.
- Moved conversion and restoration into the studio. The fixed-height restoration panel groups controls under Video and Audio. Settings now includes queue preferences and model-cache diagnostics.
- Added quick and deep library integrity scans, per-file findings, filters and JSON export.
- Added a dedicated Split view with synchronized In/Out controls, keyframe-based copies, precise FFV1/FLAC cuts, and export or queue dispatch for existing chapters and detected scenes. Conversion can generate a separate MKV with chapter marks.
- Added Web export with editable destination profiles, dimension and duration limits, and a checked MB budget. Size-targeted exports calculate the video bitrate after audio and container overhead, and use two passes when supported.
- Added available-memory diagnostics and concurrency guidance for heavy restoration. VRAM availability depends on the adapter and driver, and the guidance is advisory.

**Known limits.** Segment copying starts on a keyframe within the requested range. Packet boundaries can affect the final timing. AI modes may need downloaded models and Vulkan. The framework-dependent installer requires the .NET 8 Desktop Runtime and separately configured FFmpeg/FFprobe.

The Windows installer is unsigned. The release notes record the SHA-256 and the results and limits of the Windows Sandbox verification.

## v0.3.0-beta.5 — Studio workspace

- Added a dark workspace with file inspection, conversion, restoration, and session queue and logs.
- Added an in-app synchronized comparison with a draggable divider and 1:1 zoom.
- Added a seven-size Windows icon and consistent desktop and installer branding.
- Stabilized simulated NVENC fallback and added Windows smoke CI.
- Updated the MIT copyright notice and installer publisher to Isaac Fàbregas.

## v0.3.0-beta.4 — Desktop beta candidate

- Added source-fragment GPU encoder probes and a software retry if encoding fails after the hardware probe.
- Added optional mild deblocking and denoising before SDR upscaling or frame interpolation.
- Added multi-section black-bar detection and optional crop, including verified HDR10 output.
- Added two-pass EBU R128 loudness normalization for one or all audio tracks.

- Added restoration benchmark profiles with native model initialization, inference, FFmpeg processing and finalization, and sampled per-stage RAM and dedicated GPU memory.

- Added native Real-ESRGAN streaming for film and animation, with or without RIFE, using the existing verified model package and CLI fallback.

- Added native Real-CUGAN streaming in standalone and RIFE jobs, with the three denoise modes and the original CLI fallback.

- Added a native SPAN worker for standalone upscaling and RIFE + SPAN, using the existing verified model package and streaming raw frames without PNG intermediates.

- Streamlined the desktop workflow around Recommended fix, Advanced conversion, Choose tracks and Subtitle tools.
- Added real Dolby Vision conversion to HDR10 or SDR and strengthened conversion progress reporting.
- Added guided video and audio restoration, AI scaling, combined RIFE interpolation and 20-second comparisons.
- Added field-order detection and overrides, inverse telecine and HDR10 preservation for Lanczos and native cleanup.
- Added HDR metadata, frame cadence and fallback regression checks, plus a repeatable SPAN and Real-CUGAN benchmark.
- Moved build and packaging commands into `scripts/` and documented the current desktop workflow.

### HDR correction from Fix compatibility

- Enabled the primary fix action for HDR10 even when analysis returns OK / NONE. The button now opens the same explicit color-correction choices as Choose conversion.
- Added SDR HEVC Main10 / CRF 18 at original resolution and frame rate. Kept H.264 4K and 1080p alternatives. Ordinary SDR-only encodes are hidden for HDR selections.
- HDR actions explicitly show how many HDR10 files they target in mixed selections; other files are unchanged. Container and track operations can preserve original HDR video.
- Checked local FFmpeg capabilities: zscale, tonemap, libx264 and libx265 are already available; no additional encoder installation is necessary on this machine.
- Regression tests cover the actual primary button dialog, compatible HDR detection, mixed selection routing and real 4K Main10 output, including SDR tags and removal of HDR side metadata.

## v0.3.0-beta.3 — Explicit HDR10 to SDR conversion

- Added HDR10 to SDR H.264 actions retaining source resolution (including 4K) or fitting within 1080p, with clear desktop guidance and previews.
- Uses PQ linearization, Mobius tone mapping, BT.709 conversion and 8-bit dithering; removes HDR frame metadata after tone mapping. Converts audio to AC3 without upmixing mono/stereo and copies subtitles, attachments and chapters.
- Validates input color metadata and FFmpeg capabilities before execution, and always validates the resulting SDR format before publishing the copy. Plain HDR encodes, Dolby Vision and unidentified color metadata remain guarded.
- Verified real synthetic HEVC HDR10 4K conversions, both output sizes, stream retention, metadata removal, neutral-patch luminance, mixed-batch preflight and original preservation. The regression suite now passes 64 checks.
- See [usage, processing details and limits](HDR10_SDR.md).

## v0.3.0-beta.2 — Desktop cleanup

- Split window orchestration by workflow and extracted engine response models.
- Unified request construction and task progress/cancellation; removed duplicate error handling and unreachable migration UI.
- Restricted desktop compilation to explicit source paths and stopped including the old Forms executable.
- Formatted XAML, simplified section labels and labelled search. Rewrote the README around the current desktop product.
- See [cleanup scope and boundaries](CLEANUP.md).

## v0.3.0-beta.1 — Desktop reliability and workbench redesign

- Replaced fragile PowerShell command-line arrays and booleans with typed JSON stdin transport; preserved Unicode and kept credentials out of process arguments.
- Fixed batch-profile initialization crash and incorrect built-in subtitle defaults.
- Added concrete conversion review before execution, manual actions on compatible media, consistent HDR safeguards, task locking and invalidation of stale analysis.
- Selected-file operations no longer rescan the whole library. Subtitle outputs are temporary, validated and promoted only on success; cancellation remains responsive while waiting for FFmpeg progress.
- Added graphite/amber styling, filename search, visible/season selection, scrolling inspector and copyable task status.
- Added an executable smoke suite covering 13 WPF windows and real synthetic-media workflows. See [beta notes](BETA_0.3.md) for scope and remaining limitations.
- Desktop build no longer depends on rebuilding the optional historical browser companions.

## v0.2.3-alpha — Explicit desktop control templates

- Replaced the native WPF ComboBox template entirely, including its internal toggle surface and popup item template. The controls no longer inherit Windows' white selection surface regardless of system theme.
- Replaced the Files-grid cell presenter template so all row content, including status pills and text columns, is vertically centred by the actual layout engine rather than relying on a style hint.

## v0.2.2-alpha — Readable selection states

- Replaced the remaining native WPF system selection brushes in desktop ComboBox popups and the Files grid. Selected items now use a dark blue surface with white text instead of the unreadable white-on-white state.
- Vertically centred Files-grid content for a more even, compact row layout.
- Added double-click selection in Files as a convenient alternative to its checkbox. A second double click removes it; clicking a row once remains inspection-only.

## v0.2.1-alpha — Direct selection and responsive tasks

- Fixed the desktop checkbox timing bug: ticking a file now immediately changes the exact action selection and unlocks applicable actions without a second step.
- Removed the redundant **Select visible** and confusing main-bar **Select season** commands. Selection is now intentionally direct: tick files, clear the selection if needed, choose an outcome.
- Renamed ambiguous actions: **Customize** is now **Choose conversion** and **Keep languages** is now **Audio & subtitles**, with clear in-app guidance about its result.
- Added dark ComboBox item and highlight styling throughout the desktop UI, fixing unreadable white-on-white menus.
- Connected Tracks and Audio & subtitles to the same local progress, ETA and cancellation protocol as standard conversion. Long re-analysis/FFmpeg operations now report the active file rather than appearing frozen.

## v0.2.0-alpha — Desktop-first rework

- Replaced the browser-first product path with one conventional **Fix My Vid Desktop** application. The primary installer no longer installs or exposes a launcher, browser dashboard, pairing code, loopback service or permanent background helper.
- Rebuilt the main workflow around one surface: choose or drop a folder, let it analyse automatically, tick exact files, select the desired outcome, review the existing safe plan, then run it locally.
- Replaced the tool-oriented sidebar with a contextual action bar. **Fix compatibility**, **Customize**, **Keep languages**, **Tracks**, **Subtitles** and **Rename** all operate on the same explicit checkbox selection.
- Separated inspection from selection: clicking a row opens File Details, while only the left checkbox changes the files an action will affect. Added simple Select visible, Clear and Select season controls.
- Redesigned the desktop shell with a compact header, local-folder card, target-profile control, actionable status counters, focused file table, practical inspector and persistent task status/progress area.
- Simplified the installer to one desktop product with one standard .NET Desktop Runtime requirement. FFmpeg and FFprobe remain user-controlled dependencies configured in Settings.

## v0.1.7-alpha — Focused action workflow

- Made the Library checkboxes the sole way to change the action selection. File Details is now inspection-only, while Recovery and other action pages explain that the user should return to Library to change the list. This removes conflicting selection buttons and hidden per-tool queues.
- Render only the active workspace instead of keeping unrelated action panels mounted off-screen. This makes the dashboard lighter for larger libraries and keeps each screen focused on one objective.
- Made the selection count visible consistently on Convert, Media tools, Subtitles and Rename, so every batch-oriented workspace states the same source list.
- Split Subtitles into a clear two-level choice: **Manage selected files** for embed/extract batch work, and **Find SRT online** for one deliberately focused Library file. The online flow now names the exact file it will search and explicitly never uses the batch selection.
- Improved Library table semantics and selection feedback for keyboard and assistive-technology users.

## v0.1.6-alpha — Library-first workflow

- Reworked the local web workspace around a single visible **Selected files** state shared by Convert, Media tools, Subtitles and Rename. Files can be ticked directly in the Library table, selected in bulk from the visible results, removed individually, or cleared before an action.
- Replaced the secondary selection tray with a conventional contextual Library toolbar: a select-all checkbox in the table header and clear next-action buttons appear only when files are selected.
- Added an explicit conversion-action selector before previewing FFmpeg commands. Users can choose recommendations per file, AC-3 audio, subtitle removal, H.264 re-encode or remux; the selected action and affected files are stated before any conversion begins.
- Split Media tools into distinct **Keep exact tracks** and **Batch language rules** workflows, so the season-wide profile is only shown when intentionally chosen.
- Added a compact **Current selection** context to every action workspace. It states the exact shared selection and gives a single route back to Library to alter it, without introducing hidden queues or duplicate selection controls.
- Separated conflicting workflows into focused modes: Tracks & languages versus Incomplete download recovery, one subtitle workflow at a time, and Manual versus TVmaze episode rename.
- Clarified conversion eligibility, TVmaze search/preview feedback, local library access terminology and long FFmpeg/FFprobe path wrapping in Settings.

## v0.1.5-alpha — Incomplete download recovery

- Added **Incomplete Download Recovery** to the local web workspace. It creates a new validated `_recovered.mkv` through a stream-copy salvage remux, never overwriting the source.
- Added source stability checks, output-disk preflight, temporary-output cleanup, progress/ETA, cancellation, and completion/error notifications for recovery jobs.
- Added clear in-app likelihood guidance: high for readable MKV, medium for TS/M2TS, and limited for MP4/MOV when a final `moov` atom was never written.

## v0.1.4-alpha — Reliability & control

- **v0.1.4-alpha — Reliability & control:** conversion preflight now checks FFmpeg availability, file accessibility and conservative free-space requirements before a job starts. Outputs are encoded to a unique same-folder temporary file and are moved to their final `_fixed` name only after a usable result exists; failed or cancelled temporary files are removed.
- Added a local resource selector with persisted Low, Balanced and Fast thread limits. Long encodes remain below normal Windows priority, while users can deliberately choose lower impact or faster conversion for their PC.
- Added HDR10/Dolby Vision conversion protection: automatic H.264 conversion stops before execution when tone mapping would be required, avoiding incorrect HDR-to-SDR colour output. Detailed FFmpeg diagnostics can be copied from the new Job centre.
- Added the browser Job centre with recent status, active-task cancellation and error copying. The selected library, profile, subfolder setting and resource mode now persist locally between browser sessions; completed conversions offer an output-folder shortcut.
- Fixed the framework-dependent Local-only installer path so both the Local and Complete lightweight builds can be generated and tested independently.
- Added a compact local-task activity strip to the browser dashboard. Analysis, conversion, advanced media actions and episode rename jobs now show their current state, elapsed time, determinate per-file progress when the engine provides it, and a rolling ETA for conversions. Polling is limited to once per second and state updates are scheduled as non-urgent UI work to keep the browser responsive during long encodes.
- Added in-window completion, cancellation and error notices. Browser notifications and a short completion sound are opt-in controls in the redesigned Local Settings panel; neither is enabled without the user explicitly selecting it.
- Hardened FFmpeg failures: stderr diagnostics now reach the local job error, a zero-byte or missing `_fixed` output is removed and reported as a failure, and FFmpeg encoding is started below normal Windows priority so the browser and desktop retain CPU time during long H.264 conversions.
- Removed accidental literal `\\n` text from the dashboard, reduced the workspace header to a practical action-focused message, and added the dashboard build number.
- Fixed the Local web analysis response contract: legacy bridge results are now normalized to camelCase at the Engine boundary, so completed analyses populate the browser library instead of appearing as an empty result set.
- Reworked the Local dashboard into clear Library, Convert, Media tools, Subtitles, Rename and Settings workspaces. The navigation keeps unrelated tools out of view until they are selected, while queue counts remain visible.
- Fixed Alpha Local startup: the Launcher now starts the private loopback Engine as a short-lived child process instead of invoking it on the WPF UI thread. This keeps the pairing window responsive while preserving the same on-demand, no-service lifecycle.
- Switched the public Alpha back to lightweight framework-dependent packaging. Both installer choices now check for the Windows .NET 8 Desktop Runtime instead of embedding it, while retaining the same English-first product UI.

## 2.0.0 migration build

- Made the root project the modern WPF application (`FixMyVid.csproj`) and moved the complete prior application into `FixMyVid.Legacy` as a functional fallback.
- Migrated real compatibility analysis to WPF: folder selection, profile selection, recursive scan choice, compatibility counters, result filters, and media details now use the internal JSON bridge without opening the legacy interface.
- Migrated safe automatic conversion of selected WPF analysis results. The bridge re-analyzes selected files, uses the established FFmpeg plan, requires confirmation in WPF, and preserves originals with `_fixed` outputs.
- Added `Abrir_FixMyVid.cmd` as the root launcher and included the bridge assets in the WPF build output.
- Added the root `FixMyVid.exe` distribution and `Compilar_FixMyVid.ps1` so the modern executable and its runtime files stay synchronized outside `bin`.
- Fixed a startup crash caused by the filter control firing before the WPF results table was initialized.
- Restored the separate Brand and Family selectors, made selected result rows high-contrast, and corrected the results-toolbar layout and disabled-button styling.
- Made the media-track selection explicit with labelled checkboxes instead of relying on colour highlights.
- Kept the legacy application as an explicit `Abrir respaldo legacy` option only. Conversion remains in WPF, subtitles explain their SRT action before file selection, and unported Rename/Settings state clearly that their WPF screens are still pending rather than launching legacy unexpectedly.
- Migrated the WPF `Pistas de medios` workflow: inspect tracks from a selected reference file, choose retained video/audio/subtitle positions, validate the same positions across the batch, optionally convert retained audio to AC-3 or video to H.264, and create non-destructive `_fixed` files.
- Migrated local SRT embedding to WPF for selected videos: choose an SRT, explicitly retain or replace existing subtitle tracks, and create `_fixed` MKV outputs.
- Clarified automatic conversion: selected rows carry their analysed action, the primary button states how many recommended actions will run, and the selected-file detail panel displays streams, detected issues and the exact non-destructive action.
- Added a WPF subtitle toolbox with three batch-capable workflows: embed one chosen SRT, preview and embed matched SRTs per episode from a folder, and extract selected subtitle tracks with an optional text-to-SRT conversion.
- Migrated Settings diagnostics and encrypted OpenSubtitles-key storage to WPF, then migrated OpenSubtitles search, candidate review, external SRT download, and optional embedding.
- Migrated safe offline batch episode renaming to WPF with filename-title cleanup, SxxExx detection, preview, collision checks and explicit confirmation.
- Added public no-key TVmaze series search and episode-title batch renaming to WPF, including series selection, preview, collision safeguards and CC BY-SA notice before applying changes.
- Expanded WPF Settings with encrypted per-user TMDb, TheTVDB/PIN and OMDb credentials, and added a preflight-validated manual conversion action selector alongside automatic recommendations.
- Unified WPF online episode renaming across TVmaze, TMDb, TheTVDB and OMDb, preserving personal-key requirements, series choice, metadata preview and collision-safe confirmation.
- Added WPF FFmpeg command/destination previews with no execution, plus JSON compatibility-report export from the modern analysis screen.
- Added safe WPF conversion cancellation, determinate batch progress, current-file status and a live ETA based on completed conversion work.
- Added drag-and-drop folder/file entry to the modern WPF window.
- Added reusable WPF batch audio profiles. They select audio by language in every individual file, can keep the best bitrate/channel stream for each language, remove subtitles, and optionally transcode the retained audio to AC-3 640k 5.1.
- Expanded reusable batch profiles into **Batch media profiles**: subtitles can now be removed, kept in full, or filtered to selected languages such as Spanish or English on a per-file basis.
- Added the current application version to the primary navigation, persistent Brand/Family profile selection per Windows user, and an About screen with author, copyright and third-party service notice.
- Refined the subtitle toolbox: clear single-file and episode-batch SRT labels, English-first OpenSubtitles search, translated dialogs/results, and visible guidance when one selected video or a personal OpenSubtitles API key is required.
- Added season-aware selection from an `SxxExx` or `x` filename pattern, so one episode can select the visible season for a subsequent batch workflow.
- Renames now include matching subtitle, metadata and artwork sidecars (`.srt`, `.ass`, `.nfo`, artwork and related formats), with the same collision-safe preflight as the media rename.
- Added an opt-in **Validate each output with FFprobe after conversion** setting. It is disabled by default and verifies that each completed output is readable and has streams before the batch reports success.
- Packaged the Next.js dashboard inside the loopback local engine at `/app/`, and added an **Open local dashboard** launcher action. The dashboard now runs from the same local origin as the engine instead of depending on a hosted page reaching `127.0.0.1`.
- Added the web workspace equivalents for safe episode rename preview/apply, local settings with encrypted user-owned OpenSubtitles credentials, and OpenSubtitles search/download.
- Simplified the browser-first product concept to one visible **Fix My Vid Local** helper: it opens the dashboard automatically and starts its loopback engine only for the active session. It does not install a service, start with Windows or remain running after the window closes.
- Added an alpha installer with a mandatory Fix My Vid Local component and optional Desktop application, clear component explanations, .NET 8 runtime checks, and verified web-only/complete silent install-and-uninstall flows.
- Converted Alpha 1 packaging to self-contained .NET runtime deployments. The installer no longer requires or installs a system-wide .NET runtime, includes the corresponding notices, and has been verified with direct self-contained Engine startup plus web-only and complete install/uninstall flows.

## 1.9.0

- Refreshed the production Windows Forms layout with a dashboard header, live result counters, clearer Spanish-first controls, modern action colors, selected-file details, and a collapsible activity log.
- Added the `FixMyVid.Next` WPF migration project: a modern library workspace which safely opens the complete current engine until each workflow is migrated and verified.

## 1.8.0

- Added TheTVDB and OMDb as optional episode-renaming providers alongside TVmaze, TMDb, and offline manual naming.
- Added encrypted per-user storage and Settings entries for TheTVDB v4 project credentials (optional subscriber PIN) and OMDb API keys.
- Generalized the series-search dialog and rename workflow so each provider supplies the same safe preview, collision checks, and explicit rename confirmation.
- Added the required TMDb text attribution to the application's About dialog.

## 1.7.0

- Added TMDb as a second episode-renaming provider, with Spanish metadata requested when available.
- Added encrypted per-user storage and a Settings entry for a personal TMDb v3 API key.
- Kept TVmaze and offline filename/manual naming as no-key fallbacks; application secrets are not embedded in the executable.

## 1.6.0

- Strengthened TVmaze requests with explicit TLS 1.2 and a single-search fallback.
- Added filename-title cleanup to manual rename mode, which removes common release/codec/resolution tags and retains episode titles when present.
- Added a clear manual fallback hint when TVmaze has no results or cannot be reached.

## 1.5.3

- Fixed the Rename source selector error that prevented both TVmaze and manual rename modes from starting.

## 1.5.2

- Added a rename source menu with TVmaze and manual offline naming.
- Added manual naming fallback for unavailable, failed, or empty TVmaze searches.
- Added two uniform manual formats: `Series - SxxExx` and `Series - SxxExx - Episode N`.

## 1.5.1

- Include `_fixed` and `_fixed_N` videos in analysis so completed outputs can be renamed or processed again.

## 1.5.0

- Added **Rename...** for selected series episodes using the public TVmaze API without a user API key.
- Added series search, TVmaze episode lookup, and rename preview in the `Series - SxxExx - Episode title` format.
- Added safety checks for missing episode codes, missing metadata, duplicate destinations, existing targets, cancellation, and explicit confirmation.
- Added project roadmap and public-release documentation.

## 1.4.0

- Added **Insert SRT batch...** for seasons and multi-episode selections.
- Match SRT files safely by normalized name, then by `SxxEyy` or `x` episode identifiers.
- Added a match preview and skip unmatched or ambiguous episodes rather than risking a wrong subtitle.

## 1.3.0

- Added **Extract subs (batch)...** to export selected subtitle tracks from multiple videos.
- Added optional conversion of supported text subtitles (ASS/SSA, WebVTT, mov_text, SubRip) to SRT.
- Preserve image-based subtitles in `.mks` instead of attempting unreliable conversion; the UI explains that OCR is required for SRT.

## 1.2.1

- Added **Insert local SRT...** to embed a user-selected `.srt` file in one analyzed video.
- Choose the inserted subtitle language and keep or replace existing subtitle tracks.

## 1.2.0

- Added **Tracks / batch action...** for selected files in the GUI.
- Keep any combination of video, audio, and subtitle tracks by track position, including removing all subtitles.
- Optionally convert only the kept audio to AC-3 640k 5.1 and/or kept video to H.264.
- Added preflight validation: batch settings are not applied if a selected file has a different track layout.

## 1.1.1

- Fixed subtitle search candidates being discarded when OpenSubtitles omits `file_name`.
- Added resilient hash-plus-title search with a title-only fallback.
- Set English as the initial subtitle-search language.
- Tightened the Family label spacing so it no longer overlaps the dropdown.
- Made builds resilient when the primary executable is still open.

## 1.1.0

- Moved Save commands next to Preview commands and Open folder.
- Added two-level TV selection: brand followed by compatible family/generation choices.
- Expanded the profile matrix to nine practical families across Samsung, LG, Sony, Android TV, and Plex.
- Added HDR10 and Dolby Vision capability modes to the profile analysis.
- Enlarged the selected-file detail panel.

## 1.0.0

- Rebranded the application as Fix My Vid and added `FixMyVid.exe` as the primary build output.
- Kept `CompatibilityFixer.exe` and `VideoFixer.exe` as updated compatibility launchers.
- Reworked the main form layout so the toolbar, tool status, progress bar, grid, detail panel, and log resize without overlap.
- Added a concise selected-profile summary that confirms the active compatibility rules.

## 0.9.0

- Reclassified image-based subtitles such as PGS/VobSub as review items instead of automatic removals.
- Added OpenSubtitles SRT search with hash-first matching and a candidate selection dialog.
- Added encrypted per-user storage for an OpenSubtitles API key.
- Added safe actions to save an external SRT or embed it in a new `_fixed.mkv`.
- Added explicit options to remove only bitmap subtitles or replace all subtitle tracks when embedding.

## 0.8.0

- Moved saved app settings from `settings.json` to the current user's Windows Registry.
- Added a safe one-time read of legacy `settings.json` without creating or modifying it.
- Added Reset saved app settings in the Settings menu.
- Added tooltip help for key controls.
- Added `Package_CompatibilityFixer.ps1 -Standalone` for an executable-only package using built-in TV profiles.

## 0.7.0

- Simplified the source selector to a single folder field and Browse button.
- Removed redundant Reasons and Recommended action grid columns.
- Kept stream details, issues, and recommended actions in the selected-file detail panel.
- Expanded the compact result table around file, status, processing effort, and chosen action.

## 0.6.0

- Added cancellation controls for analysis and conversion queues.
- Added conversion ETA and current-file progress in the GUI.
- Added result filters, including a `Needs attention` view.
- Added a detail panel with stream data, detected issues, and selected action.

## 0.5.0

- Added Settings diagnostics for detected `ffmpeg.exe` and `ffprobe.exe`.
- Added About and Open app folder options.
- Build and package scripts now read the app version from the main script.
- Added safer PS2EXE installation flags for first-time compilation.

## 0.4.0

- Added release packaging script.
- Improved ffmpeg progress execution and error reporting.
- Added GitHub-ready documentation.
- Renamed compiled executable target to `CompatibilityFixer.exe`.

## 0.3.0

- Added real ffmpeg progress parsing with `-progress pipe:1`.
- Added `Preview commands`.
- Added `Open folder`.

## 0.2.0

- Added editable TV profiles via `profiles.json`.
- Added TV profile selector in the GUI.
- Added persistent settings via `settings.json`.
- Added drive/library selectors and subfolder toggle.
- Converted main GUI/report language to English.

## 0.1.0

- Added Windows Forms GUI.
- Added ffprobe JSON analysis.
- Added TXT/CSV/JSON reports.
- Added safe conversion actions with `_fixed` output suffix.
- Added non-destructive ffmpeg command generation.
