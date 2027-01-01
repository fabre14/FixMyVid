# Fix My Vid 1.5.0

## Updates

Click the version in the top left or open Settings → Updates and history. The history ships with the application and works offline. Check for updates contacts the public GitHub releases API on demand. Only stable Windows x64 framework-dependent installers from fabre14/FixMyVid are eligible.

Download update checks the asset name, source URL, byte count and SHA-256 supplied by GitHub. It asks for confirmation before opening the installer. Close active editors and finish or cancel queued jobs first. Keep Windows security checks enabled. A matching digest does not establish a publisher identity. A development build started from bin/Release stays separate from a Windows installation.

## Smart Batch

Mark files, open Smart Batch and choose languages in priority order. The audio and subtitle selectors append codes. You can also enter the exact stream codes manually. A missing required language skips that file. Standard excludes forced and SDH tracks. Forced and SDH use track flags and title hints. The filters depend on correct source metadata.

Name and save a preset to reuse the choices. Select a saved name and press Load before reviewing. The optional TV rule follows the current analysis for SDR video and audio. Explicit subtitle selection takes priority. HDR tone mapping requires the HDR option. Check the per-file plan before continuing.

Create copies processes the reviewed jobs immediately. Add to queue uses the configured queue destination. For OCR jobs the approved text remains in local queue history so that a restart does not lose edits. Remove finished jobs to clear their entries. The queue checks the source stamp before running.

## Scene strip and fixes

Split and Web Export share a seven-frame strip. Click or drag near the nearest edge of a range, or hold Ctrl for In or Shift for Out. Use the time boxes for exact boundaries. In Restore, click a thumbnail to choose the comparison start. Thumbnails load in the background. The time controls remain available if extraction fails.

Choose one primary operation and add compatible audio normalization or subtitle removal. More tools reveals additional operations for the current selection. Specialized crop, two-pass normalization and chapter tools run separately. Preview commands shows the resulting plan before conversion.

Size estimates start with source bytes. The app subtracts the estimated sizes of removed or converted streams and adds 640 kb/s for each AC-3 output. Bitrates assume full-duration tracks. Container overhead can vary. Variable means a video encode or Dolby Vision decision is required. Unknown indicates insufficient stream data or an unpredictable subtitle conversion.
