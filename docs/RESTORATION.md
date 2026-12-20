# Restore and upscale

Select one video and open **Restore** in the top navigation. Configure the job next to the library. Press **Restore video** to run it now or use the arrow beside the button to switch to **Add to queue**. Expand **Picture and encoding** to adjust advanced video settings. Choose **Video** or **Audio**, then use **Goal** to get a recommendation with a short explanation. In Video, choose **Film and TV** or **Animation**. **Choose a method** opens the full list for that content type.

The **Video** tab shows restoration, picture and output controls together. **Audio** shows the dialogue cleanup controls. Both tabs use the same panel height.

Drag the preview slider to find a scene using the reference frame. **Preview & compare** processes up to 20 seconds from that point and opens synchronized playback. With enough measured picture frames, Fix My Vid projects processing time at the effective output frame rate and shows the measured startup and finish separately. Samples from distinct positions with matching settings and backends can establish a range of observed rates. RIFE counts frames synthesized between originals, holds at scene cuts and the final duplicate separately. The streaming process compares decoded frames to flag a low-motion sample. For picture samples, **Replay side by side** plays the same interval side by side at equal display sizes. The left side shows the source after any selected color or interlace preparation and fits it with Lanczos. The right side shows the restored sample. Audio samples contain two tracks for comparison. Samples use the user's temporary folder. Full outputs are written beside the source.

- **Lanczos** fits video within 720p, 1080p or 2160p while keeping its proportions. It runs in FFmpeg without a model download.
- **FSRCNNX** for film and **Anime4K** for animation use shaders in FFmpeg's Vulkan libplacebo filter. They render at the model's native 2× scale, then fit the chosen output size. The shader path does not write temporary frame images.
- **ESPCN** is the lightweight recommendation for low-resolution film when the Windows x64 DNN bundle is included. Automatic mode tries DirectML and then the OpenVINO and ONNX Runtime CPU backends. See the [DNN bundle notes](../tools-preparation/dnn/README.md).
- **Real-ESRGAN** offers separate film and animation models and uses a Vulkan-capable GPU. A full film can take hours.
- **SPAN** uses a lightweight 2× model for modest enlargement and Nomos8k Medium for 4× inference. FFmpeg then fits the requested resolution. The optional [native SPAN worker](../tools-preparation/span-stream/README.md) loads the model once and streams raw video in standalone and combined RIFE jobs.
- **Real-CUGAN** offers animation upscaling with noise removal off, conservative or strong. The optional native worker supports 2×, 3× and 4× and uses the original verified model package. Compare fine lines and motion in the sample.
- **RIFE** doubles the frame rate at the original resolution, for example 24 → 48 FPS or 30 → 60 FPS. The bundled Windows x64 process loads RIFE 4.6 once per job and streams the pictures in memory. It holds the last frame of the preceding shot across hard cuts. The original CLI is available as a fallback. See the [RIFE streaming bundle notes](../tools-preparation/rife-stream/README.md).
- **Clean picture · keep resolution** offers mild noise and grain reduction, compression-block cleanup or debanding. Each option uses a different FFmpeg filter at the original resolution.
- **DeepFilterNet** reduces dialogue noise in a selected audio track on the CPU. The full copy adds a stereo AAC track and retains the original tracks, including HDR video. The audio sample includes the original stereo downmix and the cleaned version.
- **RNNoise** uses FFmpeg's arnndn filter for dialogue cleanup. It adds a selectable stereo track to the full copy and provides both tracks in the sample.

### Optional EBU R128 audio normalization

For one file, open **Library** and select **Normalize audio loudness (EBU R128)**. Choose one track or **Normalize all audio tracks** in the same panel and press **Create copy** to create a new MKV. Standalone normalization copies the video (including existing HDR signaling), subtitles, chapters and other muxable streams.

**Audio loudness** in **Restore** offers the same track choices for full-file picture jobs, including RIFE and **Keep HDR10**. It starts at **Off**. Picture samples retain their video-only workflow.

FFmpeg `loudnorm` first measures each selected track, then processes it at **−23 LUFS integrated**, with a **−1 dBTP** target ceiling and **11 LU** as the processing range target. FFmpeg uses linear gain when the measurements permit it and dynamic normalization when the peak or range calls for it. Audible normalized tracks are encoded as FLAC at the original rate and channel layout. Silent tracks and tracks outside the selection are copied, and the engine checks the output channel formats, metadata and start timestamps. The restoration job finalizes audio in a temporary MKV after video encoding.

### Optional black-bar crop

In **Restore**, click **Detect black bars**. FFmpeg `cropdetect` checks three interior sections of a supported, unrotated video of at least three seconds. A suggestion requires matching paired bars throughout those samples. The app rounds the rectangle outward to even coordinates and dimensions. Frame-filling sections, varying rectangles or insufficient data withhold a suggestion.

Review the reported rectangle, then enable **Apply detected crop**. Generate a sample and use **Compare** to inspect the result at the same moment. Detection leaves the crop unchecked. Because the scan samples the file, review videos that switch aspect ratio during playback.

For a crop at the detected dimensions, select one file in **Library** and choose **Detect and crop black bars**. Detect and review the rectangle, enable **Apply detected crop**, then run or enqueue the job. The app re-encodes the video into a new MKV and copies the original audio, subtitles and attachments in full-file jobs. The crop follows cadence and color preparation and precedes optional cleanup, interpolation and scaling. It keeps the pixel aspect ratio before the scaler calculates the new display aspect. **Keep HDR10** uses the existing HEVC Main 10 path with static metadata verification.

### Optional pre-cleanup

Keep **Cleanup** on **Off** to use the standard picture pipeline. For noisy or heavily compressed SDR output, choose **Blocks · mild** for weak 8-pixel deblocking or **Noise and grain · mild** for gentle denoising. Both filters can soften detail. Generate a short sample to compare the result with the original pane, which leaves this filter off.

Pre-cleanup runs after field/cadence and color preparation and before RIFE or upscaling. This includes HDR10 explicitly converted to SDR. **Keep HDR10**, the dedicated 1× picture cleanup and audio tools use their own paths. With **Keep HDR10** selected, the pre-cleanup option is hidden and the HDR10 path keeps its existing metadata rules.

### Picture preparation and encoding

- **Field order** checks three short samples for progressive video, consistent field parity or a repeated 3:2 pattern. A confident detection can correct a mislabeled track. **Field order** also offers manual overrides and explicit inverse telecine to 23.976 FPS. **Keep source frame rate** deinterlaces without doubling cadence. RIFE accepts prepared inputs up to 30 FPS.
- **HDR output** offers **Keep HDR10** for Lanczos and native picture cleanup with verified limited-range PQ / BT.2020 input. It produces HEVC Main 10 and verifies the HDR signaling and available mastering metadata. Cleanup drops stale MaxCLL and MaxFALL values. HDR10 comparisons convert both panes to the same SDR preview. High-bit-depth SDR is dithered to 8 bits for the existing AI paths. Verified HDR10 can also be explicitly tone-mapped to BT.709 SDR. Dolby Vision, HDR10+ and HLG use their own compatibility paths where supported. See [HDR10 to SDR](HDR10_SDR.md).
- The output codec defaults to H.264 in MKV and also offers HEVC. Automatic SDR encoding tests NVENC, QSV and AMF at the requested size and on a short prepared source fragment. Automatic HDR10 tests NVENC on the source and verifies its static metadata. If hardware encoding fails during restoration, the app discards the partial output and retries once from the source with libx264 or libx265. Full picture outputs copy audio, subtitles and attachments from the source.
- **Combined RIFE jobs** stream frames at source size to the next stage through a Windows pipe. The application tries a named pipe first and uses an anonymous pipe where Windows blocks it. The bundled RIFE process writes raw frames directly to Lanczos, native shaders and ESPCN. With the native upscaling worker installed, RIFE also streams raw frames directly to SPAN, Real-CUGAN and Real-ESRGAN. Their CLI fallbacks use bounded PNG batches. AI video methods accept source sizes up to 1920 × 1080 and use a constant processing frame rate.

The app verifies optional AI component downloads. Media processing runs locally.
