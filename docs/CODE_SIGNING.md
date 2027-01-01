# Code signing policy

**Current status.** The public 1.5.0 installer is unsigned. SignPath Foundation has not approved this project. We plan to use SignPath Foundation for future Windows releases, subject to approval. See our [dependency audit](DEPENDENCY_AUDIT.md). Download from [official releases](https://github.com/fabre14/FixMyVid/releases). A matching SHA-256 checks the download against GitHub. It does not identify a Windows publisher.

## Responsibilities

Proposed author, reviewer of external changes and signing approver: [Isaac Fàbregas (@fabre14)](https://github.com/fabre14). Confirm these roles before activation. Require MFA on GitHub and SignPath, review outside contributions and approve each request manually after checking the source revision, build and file list. Never sign arbitrary uploads or third-party programs as our own.

Only the desktop executable, managed library and final Windows installer are proposed signing targets. Signed candidates require a trusted Windows signature, matching certificate SHA-256, timestamp and product version. Publish only tested bytes with the final checksum. SmartScreen may still show a warning.

## Privacy policy

Media, OCR and conversion run locally. Fix My Vid does not send media to a transcription service. File paths and job details may appear in local history, settings and logs. Review logs before sharing them in a public issue.

Online subtitle searches send OpenSubtitles the requested language, title derived from the filename and, when available, a movie hash and file size. Downloads use a subtitle identifier. Series lookup can send search terms, show identifiers and season numbers to TVmaze, TMDB, TheTVDB or OMDb. Configured API keys or tokens go to the corresponding provider. These optional services have their own privacy policies. Review the provider you select before searching.

Checking for updates contacts GitHub and identifies the application version. Installing an update downloads a release. Choosing certain restoration features can fetch engines and models from GitHub on first use. These services receive network request data such as IP addresses and the requested resource. See [GitHub privacy](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement) and [component sources](THIRD_PARTY_NOTICES.md). Windows may contact certificate services to validate signatures. See [Microsoft privacy](https://privacy.microsoft.com/privacystatement). External tools and network folders you configure are subject to their own policies.

Use Windows Settings → Apps → Installed apps to uninstall. Keep backups of your media and exported copies.

[Maintainer checklist](SIGNPATH.md)
