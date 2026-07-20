# Windows code signing

## Why Windows currently shows an unknown publisher warning

The Alpha installer is not Authenticode-signed yet. Windows can therefore not identify its publisher and SmartScreen has no reputation history for the file. The warning is expected for an unsigned direct download; it does not indicate that Fix My Vid uploads media or installs a background service.

## Release path

Before a stable public release, obtain a trusted Authenticode code-signing certificate from a Microsoft-trusted certificate authority. The certificate holder should be the legal name that we want Windows to display as the verified publisher. Most current providers issue certificates with a hardware token or cloud-based private key after identity validation.

Sign the final Inno Setup installer and all user-facing executable files with SHA-256 and an RFC 3161 timestamp. Timestamping preserves the validity of a release after the signing certificate expires. The build should verify each signature before uploading the release.

Illustrative SignTool command (the certificate provider and secret-handling method are intentionally not hard-coded):

```powershell
signtool sign /fd SHA256 /tr <timestamp-url> /td SHA256 /a FixMyVid-Setup-<version>.exe
signtool verify /pa /v FixMyVid-Setup-<version>.exe
```

## SmartScreen expectations

A valid signature replaces **Unknown publisher** with the verified publisher name and protects integrity. It does not guarantee that SmartScreen will never warn on the very first downloads: reputation builds against the signed publisher identity over time. Keep the same certificate identity across releases and distribute from the official GitHub repository.

The Microsoft Store is the alternative with the strongest immediate consumer trust: a submitted MSIX package is re-signed by Microsoft after certification. That is a later distribution channel, not a requirement for the direct-download Alpha.

## Do not do

- Do not use a self-signed certificate for public downloads; it will not establish public trust.
- Do not commit a `.pfx`, certificate password, cloud-signing credential, or hardware-token secret to the repository.
- Do not sign intermediate or mutable installers and then replace their contents. Build, sign, verify, and upload the exact same immutable artifact.
