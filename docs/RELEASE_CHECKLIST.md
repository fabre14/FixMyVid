# Windows desktop release checklist

## v1.0.0 candidate

- [x] Run the local smoke suite on the accumulated desktop changes. The segment-selector build passed 368 checks with zero build warnings or errors.
- [ ] Verify **Windows smoke tests** on the exact 1.0.0 candidate commit in GitHub Actions, including the Node.js 24 action versions. Hardware-dependent coverage varies by runner.
- [ ] Verify the hosted installer smoke job. It checks installation, startup, the Start menu shortcut and uninstall on a fresh Windows runner with .NET already available.
- [ ] Test the interactive installer in a clean Windows x64 VM. Record the Windows version, SmartScreen behavior and whether the .NET 8 Desktop Runtime download prompt appears on a VM without that runtime.
- [ ] After installing the runtime, verify launch from the shortcut, FFmpeg and FFprobe configuration, a synthetic conversion and the first verified optional model download. Test uninstall and confirm the source and converted media survive.
- [x] Align the desktop, installer and changelog version at 1.0.0.
- [ ] Verify the final package contents and record its size and SHA-256. Update the download page when the release asset is available.
- [ ] Verify the final signature and timestamp before distributing a signed stable installer. The current local candidate is unsigned. See [code signing](CODE_SIGNING.md).

The build is framework-dependent. Run `./scripts/Crear_Instalador.ps1 -FrameworkDependent` from the repository root. Read the [candidate notes](CHANGELOG.md) for user-facing changes and limits. After reviewing the release gates, tag the exact validated commit as `v1.0.0` and push that tag. Create the GitHub release from the tag using the v1.0.0 changelog entry, attach the verified installer and include its SHA-256. Confirm the download from the public landing.
