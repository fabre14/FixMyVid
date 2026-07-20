# Fix My Vid Alpha 1

## What this alpha includes

- **Fix My Vid Local**: the recommended 53 MB, self-contained browser-first installer. One visible, on-demand Windows helper opens the local browser dashboard and hosts the private loopback engine in the same process.
- **Fix My Vid Complete**: the 97 MB installer for users who also want the native Windows desktop interface.
- Self-contained .NET runtime packaging: no system-wide .NET runtime installation is required.
- Local analysis, conversion, media-track selection, subtitle workflows, batch language profiles, episode rename tools and OpenSubtitles search using the user's own credential.

## Install choices

- **FixMyVid-Setup-0.1.0-alpha-local.exe** is the recommended browser-first installation.
- **FixMyVid-Setup-0.1.0-alpha.exe** includes Fix My Vid Local plus the optional Desktop application.

## Known alpha limitations

- FFmpeg and FFprobe are required for analysis and conversion but are not bundled or installed. On first use, the local dashboard explains the requirement, links to the [official FFmpeg download page](https://ffmpeg.org/download.html), and lets the user save the full paths to both executables for their Windows account.
- This installer is not code-signed yet. Windows SmartScreen may show a reputation warning for an alpha build.
- There is no automatic updater yet; update by installing a newer release over this one.
- The local dashboard is available only while Fix My Vid Local is open. Closing it intentionally ends the local session and all pairing tokens.

## Privacy boundary

Media processing stays on the PC. The Engine listens only on `127.0.0.1`; it is not reachable from the network, does not start with Windows and is stopped when Fix My Vid Local closes.
