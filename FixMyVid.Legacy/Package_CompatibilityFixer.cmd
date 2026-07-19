@echo off
setlocal
set "SCRIPT_DIR=%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT_DIR%Package_CompatibilityFixer.ps1" -InstallPS2EXE
pause
endlocal
