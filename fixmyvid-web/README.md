# Fix My Vid Web

The first browser-facing interface for Fix My Vid. It is a static Next.js client: it does not accept media uploads and it never invokes FFmpeg itself.

## Local development

1. Build and run `FixMyVid.LocalLauncher.exe` from the parent project.
2. Grant a media-library folder in the native launcher.
3. Start the web client:

```powershell
npm.cmd run dev
```

4. Open `http://localhost:3000` and enter the one-time pairing code shown by the launcher.

The browser token is held in browser-local storage only, never sent to a remote service. Closing the native launcher invalidates it; the next launcher session detects the stale token and requires a new pairing code.

## Current scope

- Detect a local engine at `127.0.0.1:34873`.
- Pair a browser with the one-time launcher code.
- Display the media folders explicitly granted in the native launcher.
- Select a local playback profile and start an FFprobe analysis.
- Poll the local job and present status filters, file-level results and compatibility details.
- Explain the local-only privacy boundary.

The web workspace can now review safe local conversion plans, run a confirmed conversion queue, show progress and request cancellation. Conversions create adjacent `_fixed` files and never overwrite originals. The next block migrates the advanced track, subtitle and episode-rename workflows already available in the desktop application.
