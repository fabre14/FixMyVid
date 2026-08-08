# Fix My Vid v0.2.3-alpha

## What this alpha includes

- **Fix My Vid Desktop**: one lightweight Windows application. It opens as a normal desktop app; no browser, pairing code, loopback engine or separate launcher is part of the primary product flow.
- This test release is framework-dependent and requires the Windows .NET 8 Desktop Runtime, which the installer checks before continuing.
- Local analysis, conversion, media-track selection, subtitle workflows, batch language profiles, episode rename tools and OpenSubtitles search using the user's own credential.
- A streamlined desktop flow: choose a folder, let it analyse automatically, tick files once, choose an outcome from the contextual action bar, then review and run the safe local plan.
- File Details is inspection-only. The left-side checkboxes are the only control that changes what an action will touch.
- Explicit conversion choices and a command preview before any FFmpeg work starts. Recovery, conversions and media actions retain progress, cancellation and completion feedback.

## Install choices

- **FixMyVid-Setup-0.2.3-alpha-desktop-framework-dependent.exe** is the desktop-first installer.

## First use

1. Run **Fix My Vid** from the Start menu or desktop shortcut.
2. Choose or drop the media folder you intend to analyse. Analysis starts locally and automatically.
3. If FFmpeg/FFprobe are not detected, configure an installation you already trust from Settings. They are not downloaded or installed by Fix My Vid.
4. Tick the files to process, choose an outcome, review the plan, and run it. New output files use `_fixed`; the source is preserved.

The public download page is [fixmyvid.pages.dev](https://fixmyvid.pages.dev). Media processing remains local to the PC.

## Known alpha limitations

- FFmpeg and FFprobe are required for analysis and conversion but are not bundled or installed. On first use, the local dashboard explains the requirement, links to the [official FFmpeg download page](https://ffmpeg.org/download.html), and lets the user save the full paths to both executables for their Windows account.
- This installer is not code-signed yet. Windows SmartScreen may show a reputation warning for an alpha build.
- There is no automatic updater yet; update by installing a newer release over this one.
- Browser-first Local remains experimental in the source tree, but is not installed by this desktop-first alpha.

## Privacy boundary

Media processing stays on the PC. The Engine listens only on `127.0.0.1`; it is not reachable from the network, does not start with Windows and is stopped when Fix My Vid Local closes.
