# Fix My Vid

**Make a media library easier to play — without uploading it anywhere.**

Fix My Vid is a local-first Windows media toolkit. It inspects video files with FFprobe, explains compatibility risks for TVs and direct-play setups, and prepares safe FFmpeg actions without overwriting the original media.

The project combines a complete Windows desktop application with an in-progress browser interface. The browser UI is only a control surface: analysis and future conversions continue to run on the user’s own PC through a loopback-only local engine.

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

## Local web interface

`fixmyvid-web` is the first browser-facing workspace for Fix My Vid. It pairs with `FixMyVid.LocalLauncher`, shows only folders explicitly granted through the native folder picker, lets the user choose a playback profile, and presents compatibility analysis in a modern dashboard.

It does **not** upload video files, process media on a server, or expose FFmpeg as a public web command.

### Run the web workspace locally

1. Start `FixMyVid.LocalLauncher.exe` and grant a library folder.
2. In a second terminal:

   ```powershell
   cd .\fixmyvid-web
   npm.cmd install
   npm.cmd run dev
   ```

3. Open `http://localhost:3000` and enter the one-time pairing code shown by the launcher.

The browser stores a local token for the lifetime of the launcher session. Closing the launcher stops the engine and invalidates all tokens and folder grants.

## Privacy and safety

Fix My Vid is designed around a strict local boundary:

- The local engine listens only on `127.0.0.1`, never on the network.
- A browser needs a launcher-generated pairing code before it can access media operations.
- The launcher is the only component that can grant folders.
- The web client can analyze only granted folders and cannot execute arbitrary shell, PowerShell or FFmpeg commands.
- Original videos are never overwritten. Conversions create adjacent `_fixed` files.
- API keys for optional metadata and subtitle providers are per-user and must never be committed.

See [SECURITY.md](SECURITY.md) for the disclosure policy and [LOCAL_ENGINE.md](LOCAL_ENGINE.md) for the local-engine contract.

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
FixMyVid.LocalEngine/          Loopback-only local HTTP engine
FixMyVid.LocalLauncher/        Native launcher, pairing and folder grants
fixmyvid-web/                  Static Next.js browser interface
FixMyVid.Legacy/               Preserved Windows Forms/PowerShell fallback
```

## Roadmap

The current web workspace can pair, select a profile and run local analysis. Next milestones are safe conversion previews/execution with progress and cancellation, followed by web migration of tracks, subtitles and episode rename workflows.

Detailed progress is tracked in [ROADMAP.md](ROADMAP.md), migration notes in [MIGRATION.md](MIGRATION.md), and release history in [CHANGELOG.md](CHANGELOG.md).

## Credits and licensing

Fix My Vid uses FFmpeg/FFprobe locally. Any distribution must comply with the relevant FFmpeg license and the licenses/attribution requirements of optional providers such as OpenSubtitles, TVmaze, TMDb, TheTVDB and OMDb.
