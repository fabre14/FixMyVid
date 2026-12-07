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

Run `dotnet run --project tests/FixMyVid.Smoke -c Release -- . --benchmark` with the native RIFE bundle and both upscalers staged to compare **RIFE + SPAN** and **RIFE + Real-CUGAN**. The benchmark repeats the same deterministic clip and parameters in reverse order and saves elapsed time, frame count and peak PNG batch size in a JSON report. It also measures the PNG adapter and final FFmpeg process, with a separate PNG decoder and H.264 encoder on a control clip. The model CLI timing includes PNG input and output, and pipelined measurements overlap.

On the development PC, SPAN took 23.2–27.3 s with a peak of 54.0 MiB of PNGs. Real-CUGAN took 29.8–30.9 s with a peak of 40.4 MiB. All four runs produced 576 frames. This is the baseline for testing a streaming SPAN adapter on the same input and encoder settings.

## Source map

| Area | Responsibility |
| --- | --- |
| `src/FixMyVid.Desktop/MainWindow.xaml.cs` | Library, selection and inspector |
| `MainWindow.Conversions.cs`, `MainWindow.Preview.cs` | Conversion and track workflows |
| `MainWindow.Subtitles.cs`, `MainWindow.Rename.cs`, `MainWindow.Settings.cs` | Respective desktop workflows |
| `MainWindow.Tasks.cs` | Shared task progress, cancellation and busy state |
| `RestorationWindow.xaml.cs`, `RestorationEngine*.cs` | Recommendations, samples, picture preparation, frame processing and output encoding |
| `MediaBridge.cs` | Request construction, typed transport, process execution and response errors |
| `MediaModels.cs` | Data returned by the media engine, independent of WPF |
| `App.xaml` | Shared visual styles |
| `FixMyVid.Legacy/analizar_pelis_mejorado.ps1` | Active shared media engine, despite its historical folder name |
| `FixMyVid.Legacy/profiles.json` | Playback compatibility profiles |
| `tests/FixMyVid.Smoke` | Executable UI and real-media regression suite |

The `MainWindow.*` files are partial sections of the same window: this is a practical separation of workflows, not a full MVVM migration. Business rules and media execution belong in the engine/bridge rather than new click handlers.

## Historical and optional components

`fixmyvid-web`, `FixMyVid.LocalEngine`, `FixMyVid.LocalLauncher` and `site` preserve the earlier browser workflow and public landing. They are not included in the normal desktop build. `Compilar_FixMyVid.ps1 -IncludeCompanions` explicitly rebuilds the optional companions.

The old Windows Forms interface remains in the shared PowerShell engine. Removing that code requires extracting the shared media functions first; deleting the historical folder would break the current desktop application. Old executables are no longer copied into new desktop builds.

Older browser architecture and packaging documents in `docs` are historical references. Start with [beta notes](BETA_0.3.md), [cleanup notes](CLEANUP.md) and the [changelog](CHANGELOG.md).
