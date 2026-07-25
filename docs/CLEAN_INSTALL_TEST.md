# Clean-install test plan

This check is required before moving the alpha to a wider beta. It verifies the browser-first Local installer on a Windows machine that has no previous Fix My Vid installation, no user settings and no FFmpeg installation.

## Test environment

- Use a disposable Windows Sandbox or an isolated Windows 10/11 Pro virtual machine.
- Do not copy the developer workspace or any existing `%LOCALAPPDATA%` Fix My Vid settings into the environment.
- Start with no FFmpeg or FFprobe available on `PATH` or through a WinGet installation.

## Expected flow

1. Download and run `FixMyVid-Setup-0.1.2-alpha-local.exe` from the public release page.
2. Confirm that the installer detects or asks for the Windows .NET 8 Desktop Runtime before it proceeds. The Local package installs only for the current Windows user.
3. Confirm that installation does not create a Windows service, scheduled task or automatic start-up entry. Open **Fix My Vid Local** and confirm that it shows a pairing code and that closing the window stops the local dashboard.
4. Pair the browser at the local dashboard. The workspace must show the **Enable local media tools** panel instead of failing or opening the legacy app.
5. Download/install FFmpeg using a user-chosen method. Paste the full `ffmpeg.exe` and `ffprobe.exe` paths into the panel and choose **Save and check tools**.
6. Confirm that the panel disappears, library analysis becomes available, and no application restart is needed.
7. Grant a small test folder, analyse it, inspect a file and run one non-destructive `_fixed` conversion.
8. Close Fix My Vid Local. Confirm that `http://127.0.0.1:34873/app/` is no longer reachable and a newly opened browser tab cannot reuse the previous session.

Record Windows version, installer version, whether SmartScreen was shown, FFmpeg source/version, and any screenshots or logs in the GitHub issue created for the test.
