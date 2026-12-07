# Fix My Vid

**Make your videos playable again.** Fix My Vid is a Windows desktop app for checking media compatibility, fixing playback problems and restoring older videos. It processes files on your PC and saves new copies beside the originals.

[Restoration guide](docs/RESTORATION.md) · [Build and test](docs/DEVELOPMENT.md) · [Changelog](docs/CHANGELOG.md) · [Report an issue](https://github.com/fabre14/FixMyVid/issues/new/choose)

![Fix My Vid showing the media library and a recommended Dolby Vision fix](docs/images/desktop.png)

## What you can do

| Task | Where to start |
| --- | --- |
| A video will not play in Plex or on your TV | Open its folder and select **Recommended fix** for the suggested remux or conversion. |
| Dolby Vision plays with purple colors | Use **Recommended fix** to convert supported Dolby Vision to HDR10. Use **Advanced conversion** for SDR when needed. |
| Keep selected audio or subtitles | Use **Choose tracks** to select what goes into the new file. **Subtitle tools** imports or extracts subtitles. |
| Restore a low-resolution video or animation | Open **Restore and upscale** and choose a goal. Try Lanczos, lightweight shaders or a dedicated AI model and compare a 20-second sample. |
| Clean up a DVD, TV recording or noisy dialogue | Detect or override field order, recover film cadence, clean the picture at its original size or add a cleaned audio track. |

## Get started on Windows

From this repository, build with the **.NET 8 SDK**:

```powershell
./scripts/Compilar_FixMyVid.ps1
./Abrir_FixMyVid.cmd
```

The desktop app requires **.NET 8 Desktop Runtime**, FFmpeg and FFprobe. Set their paths in **Settings** if they are outside your system path. The [build guide](docs/DEVELOPMENT.md) covers the installer, optional AI components and regression tests.

Select a folder, choose a video and pick an action. Check the suggested output before starting, or generate a short sample in **Restore and upscale**.

## Restoration and HDR

Lanczos and native picture cleanup can preserve verified HDR10 in HEVC Main 10. The app tests hardware encoding and uses software encoding when the HDR metadata cannot be verified in the hardware probe. Existing AI picture models process SDR. RIFE can double the frame rate alongside supported upscalers, and the sample view shows the measured processing rate. [Supported methods and hardware](docs/RESTORATION.md)

Compatibility depends on the device and player. For a useful bug report, include the player or TV model, the media format and the action you tried. A short test clip or FFprobe summary is enough to start. [Issue templates](https://github.com/fabre14/FixMyVid/issues/new/choose)
