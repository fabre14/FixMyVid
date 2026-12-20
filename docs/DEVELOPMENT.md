# Development

Run these commands from the repository root.

## Build and verify

With the .NET 8 SDK installed:

```powershell
./scripts/Compilar_FixMyVid.ps1
dotnet run --project tests/FixMyVid.Smoke -c Release -- .
./scripts/Crear_Instalador.ps1 -FrameworkDependent
```

The desktop build writes to `bin/Release/net8.0-windows/`. Run `Abrir_FixMyVid.cmd` from the checkout to open it. Tests generate synthetic media under ignored `tests/artifacts`; they need local FFmpeg/FFprobe and do not use the user's video library. Inno Setup 6 is needed only to build the installer.

For quick desktop feedback, run `dotnet run --project tests/FixMyVid.Smoke -c Release -- . --ui-only`. This renders the studio off screen and checks selection, editor state, the subtitle key controls with an in-memory callback and layout. Use `dotnet run --project tests/FixMyVid.Smoke -c Release -- . --studio-only` to include synthetic media analysis, thumbnail decoding, conversion, restoration and clip export through the desktop controls. Inspect the `Studio-*.png` and `Compact-*.png` captures in the reported artifacts folder. Run the full suite as well to exercise the media bridge, queue, watch folders, conversions and restoration.

Run `dotnet run --project tests/FixMyVid.Smoke -c Release -- . --benchmark` with the native [RIFE](../tools-preparation/rife-stream/README.md) and [SPAN](../tools-preparation/span-stream/README.md) workers staged and the SPAN model package installed. Both runs use the same deterministic 12-second clip and output settings as the PNG baseline. The JSON report records total time, decoded frame count and peak intermediate PNG bytes. Append `--cugan` to benchmark Real-CUGAN with its verified package and a worker built with Real-CUGAN support. Append `--esrgan` for paired Real-ESRGAN CLI and streaming benchmarks of the film and animation models, with decoded frame count and SSIM. Stage the verified Real-ESRGAN package and build the worker with Real-ESRGAN support first. The smoke suite checks audio separately with a synthetic clip that includes a hard cut.

On the development PC, RIFE + SPAN took 17.0–20.9 s with the streaming worker and 23.2–27.3 s with PNG batches. Peak intermediate PNG storage fell from 54.0 MiB to zero. RIFE + Real-CUGAN took 21.4–24.7 s with the streaming worker and 29.8–30.9 s with PNG batches. Its peak intermediate PNG storage fell from 40.4 MiB to zero. All configurations produced 576 decoded frames per run.

The paired Real-ESRGAN benchmark measured 394.7 s with PNGs and 352.3 s streaming for x4plus. Peak PNG storage fell from 87.0 MiB to zero, with SSIM 0.9958. AnimeVideo v3 2× took 22.5 s with PNGs and 14.2 s streaming. Peak PNG storage fell from 47.0 MiB to zero, with SSIM 0.9960. Each run produced 576 frames at the same output resolution and cadence.

### Library performance and caching

Run `dotnet run --project tests/FixMyVid.Smoke -c Release -- . --benchmark-library` for 12 off-screen filter edits on 10,000 rows and five scans of 30 synthetic videos. It checks cold, warm, one changed file, one damaged entry and forced rescan. Times include process startup for the scans. Cache hit counts and matching decisions are assertions. Timings depend on the machine.

The desktop passes the last successful scan's raw FFprobe entries over stdin only for library analysis. The combined keys and payloads are capped at 4,194,304 characters. Keys include the absolute path, byte length and UTC modification time of the video and FFprobe executable. Identical lengths and timestamps can conceal replacements. Use **Rescan folder** to bypass the cache. Opening another library also clears it. Playback rules run on every scan, and preview, conversion and integrity checks read the source independently.

On the 1.1.0 development machine, the off-screen filter benchmark measured a median of 7.23 ms and a maximum of 59.57 ms per edit. Scanning 30 synthetic videos took 1,816 ms cold, 806 ms on a profile switch with all 30 probes reused, and 1,807 ms on a forced rescan. Changing one timestamp or damaging one entry retained 29 hits. These are local measurements of library operations only.

### Desktop 1.2.0 validation · 2026-12-20

The Release build completed without warnings or errors. All 478 local checks and 20 simulated NVENC fallback runs passed. The unsigned installer passed installation, shortcut launch, a synthetic conversion and uninstall in Windows Sandbox build 26100 with .NET 8 provisioned. The output survived uninstall and the original SHA-256 stayed unchanged. SmartScreen, the runtime prompt and the first model download were outside this test.

### Desktop 1.1.0 validation · 2026-12-19

The Release build passed 442 local checks with no skips, warnings or build errors. All 20 isolated simulated HDR10 NVENC fallback runs also passed. In three paired runs of the same filter benchmark, the median per edit ranged from 49.63 to 59.98 ms before the refactor and from 7.19 to 8.77 ms after it.

Windows Sandbox build 26100 started without the .NET 8 Desktop Runtime. After provisioning the runtime, the release installer passed version and bundled worker checks, Start menu launch, a synthetic conversion and uninstall. Both media files survived uninstall, and the original SHA-256 matched. The test excluded SmartScreen, the interactive runtime prompt and the first optional model download. See the [release notes](https://github.com/fabre14/FixMyVid/releases/tag/v1.1.0) for the installer digest and CI links.

### Desktop stability validation · 2026-12-18

The Release build with .NET SDK 8.0.423 and FFmpeg 8.1.2 passed 419 checks without skips. After adjusting the subtitle key header contrast, the UI-only run passed 93 checks including the new foreground assertion. These runs overlap. All 20 isolated simulated HDR10 NVENC fallback runs passed.

An independent replay with synthetic inputs confirmed that a hidden mark disables execution, two series sharing S01 stay separate, and replacing a paused 160×90 source with a 1280×720 file stops the job before publication. Two watch rules each wrote to the configured destination after removing and rediscovering one pending job. A 27-hour estimate displayed all 27 hours. A synthetic OpenSubtitles key was encrypted, read back and removed using in-memory storage. No live provider account, network share, physical TV or installer was exercised in this pass.

### Reading the restoration profile

Run `dotnet run --project tests/FixMyVid.Smoke -c Release -- . --benchmark --esrgan --streaming-only` for one instrumented native pass per Real-ESRGAN model. Omit `--streaming-only` to collect the paired CLI runs and SSIM again. The same profile fields are available in the SPAN and Real-CUGAN benchmark reports. Use `--benchmark --esrgan --memory-stress` for one 60-second animation run that repeats the original fixture five times.

- The native worker reports GPU/model initialization and cumulative per-frame inference separately. The inference timer includes the model call and frame conversion around it. RIFE counts actual interpolations and leaves repeated frames out of the inference count.
- FFmpeg's `-benchmark_all` measures its video decode, encode and flush calls in their respective processes. Process CPU and elapsed time are reported separately. Even an FFmpeg call can include pipe backpressure. In particular, the source decoder prints encode calls for writing raw frames to the pipe. Read these alongside the process CPU time. Finalization measures the interval from final FFmpeg exit through output validation and publication.
- The CLI is an opaque process. Each batch reports elapsed and CPU time, including model startup and PNG I/O. Its separate model-load and inference fields are null. The PNG adapter and final encoder each have their own process record.
- Windows PDH samples `GPU Process Memory(*) / Dedicated Usage` every 250 ms for the active job process IDs. Global and per-stage peaks use simultaneous process totals. RAM uses working set. The four time windows include sample counts, peaks and medians for assessing sustained growth. Shared allocations and spikes between samples can affect interpretation. If Windows or the driver does not expose a matching counter, dedicated VRAM is null with a status string.
- Pipeline stages overlap. Cumulative calls, process elapsed time, CPU time and job wall time describe different measurements.

On the profiled 12-second fixture, x4plus ran for 319.7 s with 313.6 s inside scaler inference and 2,057 MiB of sampled dedicated VRAM. AnimeVideo v3 2× ran for 12.8 s with 10.2 s inside scaler inference and 540 MiB of sampled dedicated VRAM. Both runs processed 576 output frames. The 60-second animation repeat processed 2,880 frames. In the last two quarters its median working set was 607.2 and 607.7 MiB, and median dedicated VRAM stayed at 542.3 MiB.

## Source map

| Area | Responsibility |
| --- | --- |
| `src/FixMyVid.Desktop/MainWindow.xaml.cs` | Desktop navigation, library events and inspector |
| `MainWindow.Library.cs`, `OutputPlan.cs` | List and table layouts, track changes, batch summaries and expected filenames |
| `MainWindow.Thumbnails.cs` | Cancellable FFmpeg previews for realized rows and a 96-frame memory cache |
| `LibraryViewModel.cs` | Filtered rows, batch safety, focused fallback and season matching |
| `WorkflowQueue.cs`, `WorkflowAutomation.cs` | Scheduling, durable state, presets and watch rules |
| `MainWindow.Conversions.cs`, `MainWindow.Preview.cs` | Conversion and track workflows |
| `MainWindow.Subtitles.cs`, `MainWindow.Rename.cs`, `MainWindow.Settings.cs` | Respective desktop workflows |
| `MainWindow.Tasks.cs` | Busy state, progress display and output locations |
| `MediaTask.cs` | Shared PowerShell progress, cancellation and cleanup for direct and queued work |
| `RestorationEditor.xaml.cs`, `RestorationEngine*.cs` | Recommendations, samples, picture preparation, frame processing and output encoding |
| `MediaBridge.cs` | Request construction, typed transport, process execution and response errors |
| `MediaModels.cs` | Data returned by the media engine, independent of WPF |
| `App.xaml` | Shared visual styles |
| `FixMyVid.Legacy/analizar_pelis_mejorado.ps1` | Active shared media engine, despite its historical folder name |
| `FixMyVid.Legacy/profiles.json` | Playback compatibility profiles |
| `tests/FixMyVid.Smoke` | Executable UI and real-media regression suite |

The desktop uses an incremental MVVM approach. Keep library decisions testable without WPF in `LibraryViewModel`. The `MainWindow.*` partials still coordinate dialogs, workspace navigation and rendering. `MediaTask` and `MediaBridge` own the PowerShell process lifecycle. The desktop uses .NET 8 and WPF with no additional NuGet dependencies.

## Historical and optional components

`fixmyvid-web`, `FixMyVid.LocalEngine`, `FixMyVid.LocalLauncher` and `site` preserve the earlier browser workflow and public landing. They are not included in the normal desktop build. `Compilar_FixMyVid.ps1 -IncludeCompanions` explicitly rebuilds the optional companions.

The old Windows Forms interface remains in the shared PowerShell engine. Removing that code requires extracting the shared media functions first; deleting the historical folder would break the current desktop application. Old executables are no longer copied into new desktop builds.

Older browser architecture and packaging documents in `docs` are historical references. Start with [beta notes](BETA_0.3.md), [cleanup notes](CLEANUP.md) and the [changelog](CHANGELOG.md).
