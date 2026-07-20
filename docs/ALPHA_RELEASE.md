# Fix My Vid Alpha 1

## What this alpha includes

- **Fix My Vid Local**: one visible, on-demand Windows helper that opens the local browser dashboard. It starts the private loopback engine only while its window is open.
- **Optional Desktop application**: choose the Complete install type to add the native Windows interface.
- Lightweight framework-dependent packaging (about 2.5 MB): the installer checks for the required Microsoft .NET 8 runtimes and never installs them automatically.
- Local analysis, conversion, media-track selection, subtitle workflows, batch language profiles, episode rename tools and OpenSubtitles search using the user's own credential.

## Install choices

- **Fix My Vid Local only** is the browser-first installation.
- **Complete** includes Fix My Vid Local plus the optional Desktop application.

## Requirements

- Fix My Vid Local requires the x64 **.NET 8 Windows Desktop Runtime** for its launcher and the x64 **.NET 8 ASP.NET Core Runtime** for its private local engine. The installer checks both before installing and can open the official Microsoft pages when either one is missing.
- FFmpeg and FFprobe must be available locally for analysis and conversions. They are not included in this alpha installer.

## Known alpha limitations

- FFmpeg and FFprobe are required for analysis and conversion but are not bundled or installed. Configure an existing copy or obtain one from the [official FFmpeg download page](https://ffmpeg.org/download.html).
- This installer is not code-signed yet. Windows SmartScreen may show a reputation warning for an alpha build.
- There is no automatic updater yet; update by installing a newer release over this one.
- The local dashboard is available only while Fix My Vid Local is open. Closing it intentionally ends the local session and all pairing tokens.

## Privacy boundary

Media processing stays on the PC. The Engine listens only on `127.0.0.1`; it is not reachable from the network, does not start with Windows and is stopped when Fix My Vid Local closes.
