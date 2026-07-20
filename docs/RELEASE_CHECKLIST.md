# Release Checklist

## Alpha installer

- [ ] Build the Release outputs with `Compilar_FixMyVid.ps1`.
- [ ] Build the recommended Local self-contained installer through `Crear_Instalador.ps1 -LocalOnly`.
- [ ] Build the optional Complete self-contained installer through `Crear_Instalador.ps1`.
- [ ] Test **Fix My Vid Local only**: launcher starts, dashboard opens at `/app/`, pairing works, and a granted folder can be analysed.
- [ ] Test **Complete**: optional Desktop shortcut starts and can analyse a folder.
- [ ] Test uninstall removes shortcuts and installed files without touching media libraries or user-created `_fixed` outputs.
- [ ] Confirm the installer clearly states that Local Engine/Launcher is mandatory for the web workspace and the Desktop app is optional.
- [ ] Test on a Windows account without a global .NET installation: both installed app options must start from their private runtime.
- [ ] Test an installation with FFmpeg absent and confirm the product shows a helpful configuration path.
- [ ] For a stable public release, follow [Windows code-signing guidance](CODE_SIGNING.md): sign and timestamp the final installer, then verify its Authenticode signature before upload.

1. Update `$script:AppVersion` in `analizar_pelis_mejorado.ps1`.
2. Update `README.md` current version and `docs/CHANGELOG.md`.
3. Update `docs/ROADMAP.md` when a planned feature is delivered or reprioritized.
4. Review third-party attribution/licensing notices (FFmpeg, OpenSubtitles, TVmaze, and active metadata providers).
5. Run:

```powershell
.\Compilar_VideoFixer.ps1
.\Package_CompatibilityFixer.ps1
```

6. Test `dist\CompatibilityFixer-<version>\CompatibilityFixer.exe`.
7. Upload the zip from `dist\` to GitHub Releases.

## Release Notes Template

```markdown
## Compatibility Fixer <version>

### Added

### Changed

### Fixed

### Known limitations
```
