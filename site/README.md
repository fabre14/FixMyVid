# Fix My Vid public landing page

This folder is a deliberately static public landing page. It contains no pairing, local-engine URL, media API, telemetry, upload control, or user secret.

It presents the current Windows desktop workflows and links to the published GitHub beta. The download section distinguishes the source candidate from the installer available today. The logo and desktop screenshot are copied from `docs/images/` because Cloudflare deploys only this directory. The page uses native scroll snapping on larger screens, with regular scrolling on small screens and when reduced motion is enabled.

## Preview

Open `index.html` in a browser, or serve this directory with any static host.

## Deployment

The live public site is currently deployed as a Cloudflare Pages Direct Upload project at `https://fixmyvid.pages.dev`.

The repository contains `.github/workflows/deploy-landing.yml` so future changes to `site/` can deploy automatically. Until its two secrets are configured, the workflow reports a successful skipped deployment instead of failing. It deliberately uses only a static upload: it has no build step, Pages Function, media API, pairing endpoint, telemetry, upload control or user secret.

To activate the automation, add these repository **Actions secrets** in GitHub:

- `CLOUDFLARE_ACCOUNT_ID` — the Cloudflare account ID for the `fixmyvid` Pages project.
- `CLOUDFLARE_API_TOKEN` — a custom token restricted to **Account → Cloudflare Pages → Edit**.

Do not commit either value. A locally authenticated Wrangler session can also publish manually:

```powershell
npx.cmd --yes wrangler pages deploy site --project-name fixmyvid --branch master
```

Before publishing a new release, update the download links if the release version changes and configure a custom domain only after it is available.
