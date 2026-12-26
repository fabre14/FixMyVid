# Web export

Select a video and open **Web export**. Drag In and Out or enter HH:MM:SS.mmm. The frame follows the edited point. Changing destination keeps the range. **Full video** resets it. Choose a destination preset, then adjust any of its fields. Preset size and resolution values are starting points. Check the destination's upload rules for the specific board, account or service.

Choose MP4, WebM, MKV or MOV. The codec list shows the compatible software encoders detected in FFmpeg. For AV1, Fix My Vid tries libaom before SVT-AV1. WebM uses Opus and the other formats use AAC. Audio exports use the first source audio track and encode stereo. Turn off **Include audio** for a silent clip. Subtitles and additional audio tracks are omitted. Use Conversion to prepare an SDR copy of an HDR source first.

The maximum resolution fits within the corresponding 16:9 dimensions without enlarging the source. **Max seconds** limits the selected clip starting at In. Leave it empty to export through Out. In **Max size**, enter whole decimal megabytes such as 3, 6, 8 or 25, or use **Free** for quality-based encoding.

For a size target, the app reserves 6% for muxing overhead and deducts the audio budget from the available bitrate. It warns if the resulting video bitrate is low and blocks a budget below 80 kb/s. The supported two-pass encoders measure the video first. Before publishing, the app checks actual bytes and retries at a lower bitrate when possible. A file over the requested cap is never published.

Press **Export video** to run immediately or use the arrow next to it to switch to **Add to queue**. The output is named `<source>_web.<extension>` and saved in the selected export folder or beside the source by default. Numbered suffixes keep previous exports and the original safe.

In **Settings**, Web export reserves 6% of the size budget by default. Set the margin to 4–20% to trade video bitrate for more headroom. The selected MB cap is checked against the finished file. If it cannot be met, shorten the clip or raise the cap. Split and Web export can share an optional output folder. Leaving it blank saves beside the source.
