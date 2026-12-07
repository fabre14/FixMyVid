# Release Checklist

## Alpha installer

- [ ] Build the Release outputs with `scripts/Compilar_FixMyVid.ps1`.
- [ ] Build the recommended Local framework-dependent installer through `scripts/Crear_Instalador.ps1 -FrameworkDependent -LocalOnly`.
- [ ] Build the optional Complete framework-dependent installer through `scripts/Crear_Instalador.ps1 -FrameworkDependent`.
- [ ] Test **Fix My Vid Local only**: launcher starts, dashboard opens at `/app/`, pairing works, and a granted folder can be analysed.
- [ ] Test **Complete**: optional Desktop shortcut starts and can analyse a folder.
- [ ] Test uninstall removes shortcuts and installed files without touching media libraries or user-created `_fixed` outputs.
- [ ] Confirm the installer clearly states that Local Engine/Launcher is mandatory for the web workspace and the Desktop app is optional.
- [ ] Test on a Windows account without a global .NET installation: both installed app options must start from their private runtime.
- [ ] Test an installation with FFmpeg absent and confirm the product shows a helpful configuration path.
- [ ] For a stable public release, follow [Windows code-signing guidance](CODE_SIGNING.md): sign and timestamp the final installer, then verify its Authenticode signature before upload.

## Public alpha/beta release

- [ ] Update the version in `installer/FixMyVid.iss`, the public landing (`site/index.html`) and the release notes.
- [ ] Update `README.md`, `docs/CHANGELOG.md` and `docs/ROADMAP.md` when a feature or plan has changed.
- [ ] Review third-party notices and licensing: FFmpeg, OpenSubtitles and the active metadata providers.
- [ ] Build the Local installer:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts/Crear_Instalador.ps1 -Configuration Release -LocalOnly
```

- [ ] Build the Complete installer:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts/Crear_Instalador.ps1 -Configuration Release
```

- [ ] Run the clean-install test for Local and Complete. Record the Windows version, SmartScreen result and FFmpeg source.
- [ ] Upload the installers to a GitHub pre-release with clear names, exact sizes and hashes.
- [ ] Update the two download URLs, exact sizes and alpha/beta version in `site/index.html`.
- [ ] Confirm both public download links return the intended release assets.
- [ ] Verify `https://fixmyvid.pages.dev` shows the updated version. If deployment secrets are configured, GitHub Actions publishes the landing from `master`; otherwise publish it through authenticated Wrangler.
- [ ] For a stable public release, sign and timestamp installers and verify the Authenticode signature as described in [code-signing guidance](CODE_SIGNING.md).

## Release Notes Template

```markdown
## Compatibility Fixer <version>

### Added

### Changed

### Fixed

### Known limitations
```
