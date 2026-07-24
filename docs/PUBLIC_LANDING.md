# Public landing deployment

## Purpose and boundary

`site/` is the public download and product-information site for Fix My Vid. It is deliberately separate from the paired local dashboard in `fixmyvid-web`.

The public site must never:

- accept media uploads;
- call `127.0.0.1`, the local engine or its `/v1` endpoints;
- handle pairing codes, folder grants or user API keys;
- execute FFmpeg or any local command.

It can link to public GitHub releases and documentation only.

## Current deployment

| Item | Value |
| --- | --- |
| Host | Cloudflare Pages Direct Upload |
| Public URL | `https://fixmyvid.pages.dev` |
| Pages project | `fixmyvid` |
| Source directory | `site/` |
| Runtime code | None — static HTML, CSS and headers only |

The `pages.dev` address is a suitable public beta/alpha address. A custom domain is optional and should not be added merely for branding.

## Continuous deployment

`.github/workflows/deploy-landing.yml` deploys changes to `site/` on `master`. It follows Cloudflare's Direct Upload CI workflow and needs two GitHub Actions secrets. Until they exist, it logs a notice and exits successfully without publishing:

| Secret | Value | Scope |
| --- | --- | --- |
| `CLOUDFLARE_ACCOUNT_ID` | Cloudflare account ID | Account identifier, stored as a secret for one consistent setup |
| `CLOUDFLARE_API_TOKEN` | Custom Cloudflare API token | Account → Cloudflare Pages → Edit |

Create the token in Cloudflare Dashboard → Account API Tokens → Create Token → Custom Token. Store both values in GitHub → repository Settings → Secrets and variables → Actions → New repository secret. The token must never be added to source code, release assets or documentation.

Until the secrets exist, use the authenticated local command:

```powershell
npx.cmd --yes wrangler pages deploy site --project-name fixmyvid --branch master
```

## Release checklist

1. Publish and test the Windows installer release on GitHub.
2. Update the alpha version, publication text, exact sizes and download URLs in `site/index.html`.
3. Test the public landing locally and confirm both download links resolve to the intended release assets.
4. Push the landing change. GitHub Actions deploys it automatically once the two secrets are configured.
5. Verify `https://fixmyvid.pages.dev` returns the revised title and release version.
