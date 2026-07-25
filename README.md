# Fix My Vid

**Make a media library easier to play — without uploading it anywhere.**

Fix My Vid is a local-first Windows media toolkit. It inspects video files with FFprobe, explains compatibility risks for TVs and direct-play setups, and prepares safe FFmpeg actions without overwriting the original media.

The project combines a complete Windows desktop application with an in-progress browser interface. The browser UI is only a control surface: analysis and conversions continue to run on the user’s own PC through a loopback-only local engine.

## Why Fix My Vid?

Modern media libraries are often technically valid but awkward in practice: a TrueHD audio track can make a TV transcode, image-based subtitles may not render on a USB player, or a codec/container combination may work on one app and fail on another.

Fix My Vid turns those details into clear, safe next steps.

- Inspect codecs, containers, HDR/Dolby Vision flags, audio and subtitle tracks.
- Check files against conservative Samsung, LG, Sony, Android TV and Plex profiles.
- Recommend safe remuxing or conversions, with a preview before changes happen.
- Keep the source file intact: generated media uses a `_fixed` suffix.
- Organize episodes, work with subtitles, and simplify multi-language files.

## Desktop application

The modern Windows app is the primary product. It includes folder analysis, compatibility filters, selected-file details, report export, conversion previews, safe FFmpeg conversion, media-track selection, subtitle embedding/extraction and batch actions.

The original Windows Forms implementation is preserved in `FixMyVid.Legacy` as a functional fallback while every advanced workflow is migrated to the modern interface.

### Build and run

Requirements: Windows, .NET 8 SDK/runtime, and FFmpeg/FFprobe available from PATH, a configured path, `tools\`, or a supported WinGet installation.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Compilar_FixMyVid.ps1 -Configuration Release
```

The modern application is produced at `FixMyVid.exe`. The local companion launcher is produced at:

```text
FixMyVid.LocalLauncher\bin\Release\net8.0-windows\FixMyVid.LocalLauncher.exe
```

### Alpha installer

The Windows releases offer two deliberately separate packages:

- **Fix My Vid Local** — the recommended lightweight browser-first installer. It is the single visible helper for dashboard users. Opening it starts a short-lived, loopback-only helper process and opens the dashboard; closing it stops that process completely. It does not install a Windows service, run at sign-in, or upload media.
- **Fix My Vid Complete** — the lightweight installer for users who also want the native WPF desktop application alongside Fix My Vid Local.

Build it after installing Inno Setup 6:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Crear_Instalador.ps1 -Configuration Release -FrameworkDependent -LocalOnly
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Crear_Instalador.ps1 -Configuration Release -FrameworkDependent
```

The recommended Local installer is written to `installer\output\local`; the Complete installer is written to `installer\output\framework-dependent`. Both require the Windows .NET 8 Desktop Runtime, which the installer checks before it starts. The Local package starts its private Engine only while its visible Launcher is open; closing the Launcher stops that child process and ends the local session.

FFmpeg and FFprobe are necessary for media analysis and conversion, but are not redistributed by this alpha installer; Fix My Vid detects a local installation and explains how to configure one when needed.

## Local web interface

`fixmyvid-web` is the source for the browser-style workspace. Release builds package its static dashboard with `FixMyVid.LocalLauncher`, which hosts the local Engine in-process and opens `http://127.0.0.1:34873/app/`. This keeps the interface, pairing and media engine on the same local origin rather than asking a public website to reach a loopback service.

### What actually runs

Users install and open only **Fix My Vid Local**. It has three internal responsibilities, not three resident applications:

- **Launcher** — the visible window that creates the pairing code, grants folders and opens the dashboard.
- **Local Engine** — a child process created only while that window is open. It binds only to `127.0.0.1`, never starts with Windows and is terminated when the window closes.
- **Dashboard** — static interface files served by that temporary engine; it is not a process, service or background task.

It does **not** upload video files, process media on a server, or expose FFmpeg as a public web command.

### Run the packaged local dashboard

1. Build the project with `Compilar_FixMyVid.ps1`.
2. Start `FixMyVid.LocalLauncher.exe`, grant a library folder, and choose **Open local dashboard**.
3. Enter the one-time pairing code displayed by the launcher.

The browser stores a local token for the lifetime of the launcher session. Closing the launcher stops the engine and invalidates all tokens and folder grants.

### Develop the dashboard

For UI development without packaging, run:

   ```powershell
   cd .\fixmyvid-web
   npm.cmd install
   npm.cmd run dev
   ```

Then open `http://localhost:3000` and enter the launcher pairing code. `npm.cmd run build:local` is the Windows packaging build; it is invoked automatically by the release build and copied into the engine output.

## Privacy and safety

Fix My Vid is designed around a strict local boundary:

- The local engine listens only on `127.0.0.1`, never on the network.
- A browser needs a launcher-generated pairing code before it can access media operations.
- The launcher is the only component that can grant folders.
- The web client can analyze only granted folders and cannot execute arbitrary shell, PowerShell or FFmpeg commands.
- Original videos are never overwritten. Conversions create adjacent `_fixed` files.
- API keys for optional metadata and subtitle providers are per-user and must never be committed.

See [Security](docs/SECURITY.md) for the disclosure policy and [Local engine](docs/LOCAL_ENGINE.md) for the local-engine contract.

## Compatibility profiles

Profiles are conservative playback guides, not guarantees for every firmware/app combination. Current profiles cover:

- Samsung Tizen UHD, QLED and Neo QLED families
- LG webOS UHD and OLED families
- Sony BRAVIA Android TV and Google TV families
- Generic Android TV / Google TV
- Plex Conservative Direct Play

Profiles live in `FixMyVid.Legacy/profiles.json` and can be selected in both the desktop app and the paired web workspace.

## Project structure

```text
FixMyVid.csproj                Modern WPF desktop application
src/FixMyVid.Desktop/          Modern WPF windows, views and application assets
FixMyVid.LocalEngine/          Loopback-only local HTTP engine
FixMyVid.LocalLauncher/        Native launcher, pairing and folder grants
fixmyvid-web/                  Next.js source for the paired local dashboard
site/                          Static public landing page; never controls local media
FixMyVid.Legacy/               Preserved Windows Forms/PowerShell fallback
docs/                          Architecture, security, roadmap and release notes
```

## Roadmap

The current web workspace can pair, select a profile, run local analysis, review exact FFmpeg conversion plans and execute a local conversion queue with progress and cancellation. It also supports advanced local stream selection, batch audio/subtitle language profiles, SRT embedding, safe batch SRT matching and subtitle extraction, episode rename workflows, local settings, incomplete-download recovery, and OpenSubtitles search using user-owned credentials. Recovery creates a validated adjacent `_recovered.mkv` copy, never modifies the source, and explains its likelihood by container type. All web-originated conversions create adjacent `_fixed` files and preserve the originals. The repository also includes a separate static landing/download site in `site`, which never controls the local engine or accesses user media.

Detailed progress is tracked in the [roadmap](docs/ROADMAP.md), [migration notes](docs/MIGRATION.md), and [change log](docs/CHANGELOG.md). The public alpha landing is deployed separately at [fixmyvid.pages.dev](https://fixmyvid.pages.dev); its hosting and strict separation from the local engine are documented in [Public landing deployment](docs/PUBLIC_LANDING.md).

## Credits and licensing

Fix My Vid uses FFmpeg/FFprobe locally. Any distribution must comply with the relevant FFmpeg license and the licenses/attribution requirements of optional providers such as OpenSubtitles, TVmaze, TMDb, TheTVDB and OMDb.
