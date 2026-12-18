# Scene chapters and hardware guidance

In **Conversion**, select one video, choose **Create chapters from scene changes**, select **Run now** and press **Run**. FFmpeg detects hard cuts in the first video track using scdet. Chapter boundaries are at least one second apart. A new numbered MKV is written beside the original when at least one cut is found. The MKV copies all compatible streams and uses the detected chapters in place of any previous chapter list. If the source streams cannot be muxed into MKV, the action reports the FFmpeg error. This is an interactive conversion action.

The System area shows physical RAM available and, when detected, the free VRAM reported by a single NVIDIA adapter. VRAM is shown as unavailable on unsupported systems or when adapter selection is ambiguous. Figures are snapshots taken at startup.

The restoration editor suggests a queue limit using source and target dimensions, with a larger memory allowance for AI and RIFE. Unknown or constrained resources produce a recommendation of one job. Adjust the persisted limit manually in **Queue** or **Settings**. Estimates do not reserve memory. Native worker tiles are fixed by their binaries.

## Export individual segments

In **Split**, select one video and choose **Scenes and chapters**. The first analysis prefers existing chapters and falls back to scene detection. Switch to **Scenes only** to rerun detection without using chapters. The table shows each start, end and duration. Mark rows individually or use **All**, **None** and **Invert**. If analysis finds no segments, the Run action is disabled.

Use **Copy streams** and **Run now** to export directly, or **Add to queue** for independent extraction jobs. Pick a saved conversion or restoration preset to enqueue one processing job per selected segment. Preset jobs extract a temporary MKV, apply the preset to it and clean the temporary copy. Outputs use the Split / Web export folder in Settings, or the source folder when that setting is empty.

Copy mode starts at the first keyframe inside the range and can shorten the clip. A segment with no keyframe in its range reports an error without publishing a file. Audio and subtitle packet boundaries may differ slightly from the video. The tool uses timestamp references rather than thumbnails.

## Manual cut

Select **Split → Manual cut** and set **In** and **Out** on the timeline or enter `HH:MM:SS.mmm`. The duration and output filename appear below. **Copy streams** uses the first keyframe within the selection. **Precise · FFV1 / FLAC** decodes to the requested timestamps and losslessly encodes the first video stream and all audio tracks into MKV. It omits subtitle and attachment streams and rejects Dolby Vision and HDR10+ sources. Use **Run now** or **Add to queue** in the shared footer. Source files are read-only to both modes.

In **Split**, the reference frame follows the last edited In or Out point. FFmpeg sends a small image through a pipe and the editor discards stale requests while dragging. The thumbnail shows the source around the chosen time and may differ from the actual start of **Copy streams**, which starts at a keyframe in range. Use **Precise** for exact cuts.
