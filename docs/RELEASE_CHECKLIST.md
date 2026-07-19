# Release Checklist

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
