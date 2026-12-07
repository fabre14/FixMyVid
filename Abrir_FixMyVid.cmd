@echo off
set "APP_PATH=%~dp0bin\Release\net8.0-windows\FixMyVid.exe"
if not exist "%APP_PATH%" (
  echo Build Fix My Vid first with scripts\Compilar_FixMyVid.cmd.
  pause
  exit /b 1
)
start "" "%APP_PATH%"
