# Library integrity

The focused video receives a quick check after a short pause. Changing the selection cancels an unfinished automatic check. Expand **Source details** to view the result alongside the video metadata. Under **… → Analyze integrity**, run a quick or deep scan for the focused file, a marked batch or the entire library. Manual scans have a cancel button and open the details when they finish.

- **Quick** probes stream metadata and decodes up to ten seconds near the beginning, middle and end of longer files. It decodes up to 30 seconds in shorter files and checks each audio track for silence in its first 30 seconds.
- **Deep** decodes the complete video and audio streams and measures the peak of each audio track over the full file.
- If strict decoding fails on AC-3, the scanner checks each stream separately. A recoverable audio packet error produces a warning. A failed retry or empty audio output remains an error. This check does not repair the file.
- **Error** indicates a read or decode failure. **Warning** indicates a potentially silent track (peak at or below −60 dBFS), audio start differences above 0.5 seconds, duration differences above two seconds or 5% (whichever is larger), unidentified codecs or inconsistent HDR signaling. Timing checks use declared stream timestamps and durations when available. They do not measure lip sync. Subtitle checks cover codec identification. HDR checks cover signaling, not artistic intent or display behavior.

The table shows severity. The source inspector explains each finding and indicates the scan mode. Use the health filters or **Select files with health issues** to prepare a batch for Conversion. Restoration accepts one source at a time. Files that compatibility analysis cannot process remain available for diagnosis and export. Use **Export health report** to save JSON with relative filenames and findings. Results live in the current library session and are replaced when the library is rescanned.
