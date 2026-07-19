@echo off
set "APP_PATH=%~dp0FixMyVid.exe"
if not exist "%APP_PATH%" (
  echo Build the modern application first with: dotnet build .\FixMyVid.csproj --configuration Release
  pause
  exit /b 1
)
start "" "%APP_PATH%"
