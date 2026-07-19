# Fix My Vid Local Engine — Phase 2

`FixMyVid.LocalEngine` is the local-first foundation for the browser-facing version of Fix My Vid. It runs only on `127.0.0.1`, starts the existing local FFprobe analysis bridge, and never uploads media or exposes FFmpeg command execution as an HTTP endpoint.

## Current API

- `GET /health` is public and discloses no media data.
- `POST /v1/analyze` creates an asynchronous local analysis job.
- `GET /v1/jobs/{id}` returns the job state and its analysis result.
- `GET /v1/profiles` returns the local compatibility profiles available to a paired browser.

The launcher retains a private `X-FixMyVid-Engine-Token`. Browser clients first exchange the displayed one-time pairing code at `/v1/pairing/exchange` and then receive a temporary token held only in memory. The launcher alone grants a folder through the native folder picker; analysis requests outside those roots are rejected. The engine accepts typed requests only; it does not expose shell, PowerShell, or raw FFmpeg command endpoints.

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

1. Add typed conversion, tracks, subtitle and rename jobs with streamed progress and cancellation.
2. Create the web UI as a static client.
3. Add a browser extension/native-messaging bridge for `app.fixmyvid.com`; no public origin will be given direct unauthenticated access to the local engine.
