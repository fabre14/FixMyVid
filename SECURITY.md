# Security policy

## Local-first model

Fix My Vid is designed so that media processing stays on the user’s computer. The local engine binds only to `127.0.0.1`, requires a temporary pairing token for media operations, and accepts analysis only inside folders explicitly granted through the native launcher.

The browser interface is not a media upload service. It is a local control surface for the user’s companion engine.

## Secrets and local data

Never commit API keys, access tokens, personal media paths, analysis reports, generated `_fixed` media, FFmpeg binaries, `.env` files, or per-user settings. The repository `.gitignore` excludes the common generated and local-only locations.

## Reporting a vulnerability

Please do not open a public issue for a potential vulnerability. Report it privately to the project maintainer with:

- a clear description of the impact;
- reproducible steps or a minimal proof of concept;
- the version or commit tested.

The project maintainer will acknowledge the report, investigate it, and coordinate a fix before public disclosure where appropriate.
