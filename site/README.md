# Fix My Vid public landing page

This folder is a deliberately static public landing page. It contains no pairing, local-engine URL, media API, telemetry, upload control, or user secret.

It links users to the GitHub release downloads and explains the local-first product model. The paired dashboard remains a separate artifact in `fixmyvid-web` and is served only by Fix My Vid Local at `127.0.0.1` while the launcher is open.

## Preview

Open `index.html` in a browser, or serve this directory with any static host.

## Deployment

Publish the contents of this folder to a static host (for example GitHub Pages, Cloudflare Pages, Netlify or Vercel static hosting). Before publishing, update the download links if the release version changes and configure a custom domain only after it is available.

For GitHub Pages, this repository includes a manual **Deploy public landing page** workflow. In repository **Settings → Pages**, choose **GitHub Actions** as the source. Then run that workflow from the Actions tab; it deploys only this `site` folder and does not start or expose the local engine.
