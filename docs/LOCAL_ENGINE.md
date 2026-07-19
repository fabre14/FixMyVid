# Fix My Vid Local Engine — Phase 2

`FixMyVid.LocalEngine` is the local-first foundation for the browser-facing version of Fix My Vid. It runs only on `127.0.0.1`, starts the existing local FFprobe analysis bridge, and never uploads media or exposes FFmpeg command execution as an HTTP endpoint.

## Current API

- `GET /health` is public and discloses no media data.
- `POST /v1/analyze` creates an asynchronous local analysis job.
- `GET /v1/jobs/{id}` returns the job state and its analysis result.
- `GET /v1/profiles` returns the local compatibility profiles available to a paired browser.
- `POST /v1/conversion-preview` returns safe FFmpeg plans for explicitly selected files.
- `POST /v1/conversions` starts a typed local conversion job; `DELETE /v1/jobs/{id}` requests cancellation.
- `POST /v1/tracks/inspect` returns the stream positions from a selected reference file; `POST /v1/tracks/apply` applies a validated selection to the explicitly selected files.
- `POST /v1/language-profile` applies a typed batch audio/subtitle language profile to the explicitly selected files.
- `POST /v1/subtitles/upload` and `/v1/subtitles/batch-upload` accept only small `.srt` files into a launcher-session temporary folder; they never send subtitle content to a remote service.
- `POST /v1/subtitles/embed`, `/v1/subtitles/batch-preview`, `/v1/subtitles/batch-embed` and `/v1/subtitles/extract` provide typed local subtitle actions for explicitly selected media files.

The launcher retains a private `X-FixMyVid-Engine-Token`. Browser clients first exchange the displayed one-time pairing code at `/v1/pairing/exchange` and then receive a temporary token saved only in that browser's local storage. It remains valid only while the same launcher session is open; closing the launcher invalidates it. The launcher alone grants a folder through the native folder picker; requests outside those roots are rejected. The engine accepts typed requests only; it does not expose shell, PowerShell, or raw FFmpeg command endpoints. Conversion requests are limited to existing files inside granted folders, are checked against the selected compatibility profile, and create non-destructive `_fixed` output beside the original.

## Local launcher and pairing

`FixMyVid.LocalLauncher` is the native companion executable. It starts the engine on loopback, creates a fresh six-digit pairing code and a private launcher token for each launch, and stops the engine when it closes.

1. Open `FixMyVid.LocalLauncher.exe`.
2. Grant one or more local media-library folders through its native folder picker.
3. In the future browser UI, enter the displayed one-time pairing code.
4. The paired browser receives an in-memory token and can only request work inside the explicitly granted folders.

The pairing code can be exchanged once. The paired browser can retain its local token across tab or browser restarts while the launcher remains open. Closing the launcher terminates the engine and invalidates all browser tokens and folder grants. No credential, media path, or analysis result is sent to a remote service by this component.

The engine's browser CORS policy is restricted to local development origins (`localhost` / `127.0.0.1`) and the planned `https://app.fixmyvid.com` origin. It is not a public network service.

## Development run

```powershell
dotnet run --project .\FixMyVid.LocalEngine\FixMyVid.LocalEngine.csproj -- --port 34873 --access-token development-token --ffprobe "C:\path\to\ffprobe.exe"
```

Use the health endpoint to confirm that the service is local:

```powershell
Invoke-RestMethod http://127.0.0.1:34873/health
```

The release installer will bundle FFprobe under `tools\ffprobe.exe`. Until then, the engine also detects common WinGet FFmpeg installations and can use `ffprobe` from PATH. The explicit `--ffprobe` parameter and `FIXMYVID_FFPROBE_PATH` environment variable remain available for development and custom installations.

## Next implementation stages

1. Add typed episode-rename preview/apply jobs.
2. Add OpenSubtitles search/download with explicit user-owned credentials.
3. Add a browser extension/native-messaging bridge for `app.fixmyvid.com`; no public origin will be given direct unauthenticated access to the local engine.
