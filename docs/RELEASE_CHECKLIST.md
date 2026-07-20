# Release Checklist

## Alpha installer

- [ ] Build the Release outputs with `Compilar_FixMyVid.ps1`.
- [ ] Build the lightweight installer through `Crear_Instalador.ps1 -FrameworkDependent`.
- [ ] Test **Fix My Vid Local only**: launcher starts, dashboard opens at `/app/`, pairing works, and a granted folder can be analysed.
- [ ] Test **Complete**: optional Desktop shortcut starts and can analyse a folder.
- [ ] Test uninstall removes shortcuts and installed files without touching media libraries or user-created `_fixed` outputs.
- [ ] Confirm the installer clearly states that Local Engine/Launcher is mandatory for the web workspace and the Desktop app is optional.
- [ ] Test on a Windows account without .NET 8: installation must stop at the requirements page and open only official Microsoft runtime download pages.
- [ ] Test with x64 .NET 8 Windows Desktop Runtime and x64 ASP.NET Core Runtime installed: both Fix My Vid Local and the optional Desktop application must start.
- [ ] Test an installation with FFmpeg absent and confirm the product shows a helpful configuration path.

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
