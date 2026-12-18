# Windows desktop release checklist

## Candidate

- Align `FixMyVid.csproj`, `installer/FixMyVid.iss` and the [changelog](CHANGELOG.md). Check the version in About and in the built executable.
- Build the Release smoke project with `-warnaserror`. Run the full suite, `--repeat-nvenc` and `--benchmark-library` as described in [Development](DEVELOPMENT.md).
- Verify the exact candidate commit in [Windows smoke tests](https://github.com/fabre14/FixMyVid/actions/workflows/ci.yml) and [Build Fix My Vid](https://github.com/fabre14/FixMyVid/actions/workflows/build.yml). Hosted runners can lack the optional native workers and GPU used in local testing.
- Check the installer smoke job for installation, startup, shortcut and uninstall. It rebuilds from source with the .NET runtime available.

## Package and publication

- Stage the native workers and their notices. Build with `./scripts/Crear_Instalador.ps1 -FrameworkDependent` and check the Inno Setup log for the expected files. Exclude developer settings, test fixtures and unrelated build outputs.
- Record installer size, SHA-256 and Authenticode status. Follow [code signing](CODE_SIGNING.md) when signing is available. Disclose an unsigned installer in the release notes and on the download page.
- Record interactive tests separately. A clean Windows x64 VM can exercise SmartScreen, the missing .NET 8 Desktop Runtime prompt, first optional model download and uninstall after a synthetic conversion.
- Tag the validated commit, attach the installer to its GitHub release and verify the downloaded SHA-256. Update the README and public landing after the asset is available.
