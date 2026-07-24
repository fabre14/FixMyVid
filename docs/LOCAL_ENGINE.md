# Fix My Vid Local Engine — Phase 2

`FixMyVid.LocalEngine` is the local-first foundation for the browser-facing version of Fix My Vid. It runs only on `127.0.0.1`, starts the existing local FFprobe analysis bridge, and never uploads media or exposes FFmpeg command execution as an HTTP endpoint.

Release builds include a static dashboard at `GET /app/`. The dashboard is built from `fixmyvid-web` and copied into the Fix My Vid Local output. The launcher hosts this Engine code in-process and opens the local address directly, so the production media UI does not rely on a hosted HTTPS page making privileged requests to loopback HTTP.

## Current API

- `GET /health` is public and discloses no media data.
- `GET /app/` serves the bundled local dashboard and its static assets; it does not expose media data by itself.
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

`FixMyVid.LocalLauncher` is the single native executable presented to browser-first users as **Fix My Vid Local**. It starts the Engine as a private loopback child process, creates a fresh six-digit pairing code and a private launcher token for each launch, opens the local dashboard automatically, and stops the Engine when it closes. It is not a Windows service or a background startup task.

1. Open `FixMyVid.LocalLauncher.exe`.
2. Grant one or more local media-library folders through its native folder picker.
3. Choose **Open local dashboard** and enter the displayed one-time pairing code.
4. The paired browser receives an in-memory token and can only request work inside the explicitly granted folders.

The pairing code can be exchanged once. The paired browser can retain its local token across tab or browser restarts while the launcher remains open. Closing the launcher stops the in-process engine and invalidates all browser tokens and folder grants. No credential, media path, or analysis result is sent to a remote service by this component.

The engine's browser CORS policy is restricted to local development origins (`localhost` / `127.0.0.1`) and the planned public-site origin. The packaged dashboard uses its same local origin. The engine is not a public network service.

## Development run

```powershell
dotnet run --project .\FixMyVid.LocalEngine\FixMyVid.LocalEngine.csproj -- --port 34873 --access-token development-token --ffprobe "C:\path\to\ffprobe.exe"
```

Use the health endpoint to confirm that the service is local:

```powershell
Invoke-RestMethod http://127.0.0.1:34873/health
```

The current release installer intentionally does not bundle FFmpeg or FFprobe. It detects common WinGet FFmpeg installations and preserves a user-provided executable path through Local Settings. When paths are saved, the running local session adopts them immediately. The explicit `--ffprobe` parameter and `FIXMYVID_FFPROBE_PATH` environment variable remain available for development and custom installations.

## Next implementation stages

1. Build a closed-alpha installer that packages the desktop app, launcher, engine and local dashboard.
2. Publish a separate public landing/download site; it must not receive media or act as a direct control origin for the local engine.
3. Add diagnostics, update checks and installation recovery flows before public beta.
