# SignPath onboarding · 1.5.1 candidate

## Application draft

Fix My Vid is an MIT-licensed Windows desktop application maintained by Isaac Fàbregas. It analyzes local media and creates repaired, converted or restored copies. Subtitle Station includes offline English and Spanish OCR. We request signing for our .NET 8 WPF apphost, managed assembly and Inno Setup installer built from our repository on GitHub-hosted Windows runners. No signing of third-party binaries is requested. Please confirm the proposed artifact scope, apphost and installer handling, required publisher metadata and whether the same maintainer may review external contributions and approve signing.

- [Source](https://github.com/fabre14/FixMyVid), [website](https://fixmyvid.pages.dev/), [releases](https://github.com/fabre14/FixMyVid/releases), [policy](CODE_SIGNING.md)
- [Apply](https://signpath.org/apply) after reviewing [conditions](https://signpath.org/terms) and [GitHub integration](https://docs.signpath.io/trusted-build-systems/github). Supply your own contact details and actual project metrics. No approval or submission is implied.

## Before requesting production signing

1. Confirm repository ownership, MFA for all team members, roles, external PR review and protected tags. Confirm any additional reviewer requirement with the Foundation. Publish the policy link on the homepage and release pages. Only after approval add “Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/)” and the confirmed roles. Link [Code signing policy](https://github.com/fabre14/FixMyVid/blob/master/docs/CODE_SIGNING.md) in each release.
2. Review [third-party notices](THIRD_PARTY_NOTICES.md) and disclose runtime downloads, including model weights. Obtain confirmation on eligibility before enabling signing. The minimal CI rehearsal omits optional local restoration packs and app-local MSVC. Production requires the complete [audited native inventory](DEPENDENCY_AUDIT.md). Configure reviewed build steps for the native dependencies only after eligibility is resolved. Without them the workflow stops before submission. All profiles omit user settings and the .NET runtime. FFmpeg and FFprobe are external. Validate Windows x64 with .NET 8 Desktop Runtime and Visual C++ x64 installed and missing. Check which restoration modes are available and document prerequisites before replacing the standard download. Do not silently drop advertised features.
3. OCR baseline in scripts/ocr.sha256 covers the native files, models and notices. Three binaries matched runtimes/win-x64/native in TesseractOCR 5.5.11 (NuGet archive SHA-256 2A9CECA5AB824A94A2E3B15B22E68E1EA04466387C414AD56953F29308C5AD75). English and Spanish matched [tessdata_fast at 8816944](https://github.com/tesseract-ocr/tessdata_fast/tree/88169441a5a6de8aa40939d709b3db1ab4270774). Review licenses and compare upstream bytes before changing the inventory. Checksums alone do not establish licensing.
4. Install the official SignPath GitHub integration only for this repository. Require GitHub build origin, reviewed workflow and protected release tags in SignPath. Configure two ZIP artifact configurations with exact entries. Desktop contains FixMyVid.exe and FixMyVid.dll. Installer contains only FixMyVid-Setup-<version>-desktop-framework-dependent.exe. Require Authenticode SHA-256 and RFC 3161 timestamping. Confirm certificate, product and company attributes with the provider. No private key belongs in GitHub.
5. Protect GitHub environment **signpath-production** with approval and tag restrictions. Store a submit-only SIGNPATH_API_TOKEN as an environment secret. Set environment variables SIGNPATH_ORGANIZATION_ID, SIGNPATH_PROJECT, SIGNPATH_POLICY, SIGNPATH_DESKTOP_CONFIG, SIGNPATH_INSTALLER_CONFIG and SIGNPATH_CERT_SHA256 (64 hex characters, SHA-256 of DER leaf certificate, independently verified). Test with a separate nonproduction policy and test environment first. Never distribute a test-signed build.
6. Only once reviewed, set repository variable SIGNPATH_ENABLED to true. Run the manual workflow on a reviewed vX.Y.Z tag matching the project after successful CI. Approve both requests separately. The workflow has read-only repository permissions and never publishes. Inspect verified-windows-candidate, independently check signatures and checksum, then test clean install, upgrade, queue preservation, OCR, conversion and removal in disposable Windows. Verify an actual in-app upgrade before release. Never rebuild after signing.
7. The first signed installation needs independent manual verification because 1.5.0 only checks GitHub SHA-256. A changed signing certificate blocks automatic updates from pinned builds. Plan a reviewed transition before renewal or provide a separately verified manual upgrade. On compromise disable signing, revoke credentials, alert the provider and users, and withdraw affected downloads.

## Offline rehearsal

From a clean checkout in PowerShell 7 with .NET 8 and Inno Setup 6 installed, run each step once. Use a fresh checkout for subsequent attempts. Rehearsal has no signing credentials and produces an unsigned test installer only.

~~~powershell
./scripts/Signing.ps1 Build -Rehearse
./scripts/Signing.ps1 Package -Rehearse
./scripts/Signing.ps1 Verify -Rehearse
~~~

For a full rehearsal add -Full to all three commands on a machine with the staged native packs and app-local CRT. The regular local build remains separate. Never publish from tests/artifacts/sign-trial.
