# FixMyVid.Legacy

This folder preserves the original PowerShell/Windows Forms application as a working fallback while Fix My Vid is migrated to WPF.

- `FixMyVid.exe` opens the full legacy application.
- `analizar_pelis_mejorado.ps1` contains the media rules and the internal bridge used by the modern WPF application.
- `profiles.json` remains the source of compatibility profiles for both applications.

The root WPF project is the primary application. Do not delete this folder until the WPF workflows have feature parity and have been verified.
