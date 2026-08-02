# Fix My Vid v0.1.6-alpha

## What this alpha includes

- **Fix My Vid Local**: the recommended lightweight browser-first installer. One visible, on-demand Windows launcher opens the local browser dashboard and starts a private loopback engine only for that session.
- **Fix My Vid Complete**: the lightweight installer for users who also want the native Windows desktop interface.
- This test release is framework-dependent and requires the Windows .NET 8 Desktop Runtime, which the installer checks before continuing.
- Local analysis, conversion, media-track selection, subtitle workflows, batch language profiles, episode rename tools and OpenSubtitles search using the user's own credential.
- A streamlined Library-first flow: tick files once, then use the contextual action bar. Every tool displays the current selection and returns to Library to change it; no separate hidden action queues exist.
- Explicit conversion choices and a command preview before any FFmpeg work starts. Recovery, conversions and media actions retain progress, cancellation and completion feedback.

## Install choices

- **FixMyVid-Setup-0.1.6-alpha-framework-dependent-local.exe** is the recommended browser-first installation.
- **FixMyVid-Setup-0.1.6-alpha-framework-dependent.exe** includes Fix My Vid Local plus the optional Desktop application.

## First use

1. Run **Fix My Vid Local** from the Start menu or desktop shortcut.
2. The launcher opens the local dashboard and displays a six-digit pairing code. Enter that code in the browser once.
3. Grant only the media folder you intend to analyse. The launcher is the only component that can grant folders.
4. If FFmpeg/FFprobe are not detected, configure an installation you already trust from the dashboard settings. They are not downloaded or installed by Fix My Vid.
5. Review each plan before running it. New output files use `_fixed`; the source is preserved.
6. For a download that is readable but was never closed correctly, add it to **Incomplete download recovery** in Media tools. Fix My Vid creates a separate `_recovered.mkv` after validating it; the original is never changed. Readable MKV is the best candidate, while a missing MP4/MOV final index can only be recovered on a best-effort basis.

The public download page is [fixmyvid.pages.dev](https://fixmyvid.pages.dev). It is a static information and download site only; the browser dashboard, pairing and media processing remain local to the PC.

## Known alpha limitations

- FFmpeg and FFprobe are required for analysis and conversion but are not bundled or installed. On first use, the local dashboard explains the requirement, links to the [official FFmpeg download page](https://ffmpeg.org/download.html), and lets the user save the full paths to both executables for their Windows account.
- This installer is not code-signed yet. Windows SmartScreen may show a reputation warning for an alpha build.
- There is no automatic updater yet; update by installing a newer release over this one.
- The local dashboard is available only while Fix My Vid Local is open. Closing it intentionally ends the local session and all pairing tokens.

## Privacy boundary

Media processing stays on the PC. The Engine listens only on `127.0.0.1`; it is not reachable from the network, does not start with Windows and is stopped when Fix My Vid Local closes.
