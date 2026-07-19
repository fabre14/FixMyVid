# WPF Migration Status

The root WPF application is the primary interface. `FixMyVid.Legacy` remains a complete, runnable fallback until every workflow has reached parity.

## Internal bridge

The WPF application starts the legacy PowerShell engine without its Windows Forms UI and exchanges compact JSON on standard output.

| Bridge command | WPF status | Safety behavior |
| --- | --- | --- |
| `-BridgeAnalyze` | Implemented | Reads media with `ffprobe`; no video files are changed. |
| `-BridgeConvert` | Implemented | Re-analyzes selected files, runs either each file's safe recommended plan or a user-chosen action validated for the entire batch, and creates `_fixed` outputs only after WPF confirmation. |
| Optional post-conversion validation | Implemented | When enabled in Settings, every output produced by conversion or a stream profile is reopened with FFprobe and must contain readable streams. It is off by default. |
| WPF conversion cancellation | Implemented | WPF creates a cancellation signal read by the active FFmpeg plan. Cancellation keeps completed outputs and removes only the active partial `_fixed` output. |
| WPF conversion progress | Implemented | The bridge writes structured current-file progress to a temporary channel which WPF displays as a determinate overall percentage and current filename. |
| WPF conversion ETA | Implemented | WPF estimates remaining time from elapsed work and the structured per-file progress, recalculating as FFmpeg advances. |
| `-BridgePreviewConvert` | Implemented | Re-analyzes the selected files and returns the exact FFmpeg command and destination for each plan without starting FFmpeg or changing files. |
| `-BridgeInspectTracks` / `-BridgeApplyTracks` | Implemented | Reads a reference file's streams, validates chosen positions across the batch, requires WPF confirmation, and creates `_fixed` outputs. |
| `-BridgeApplyLanguageProfile` | Implemented | Selects audio and subtitle tracks by language for each file independently, can retain only the best bitrate/channel audio per language, and can remove, retain all, or retain selected subtitle languages before optionally converting audio to AC-3. |
| `-BridgeEmbedSrt` | Implemented | Embeds a local Spanish SRT into selected videos after explicit confirmation, optionally replacing existing subtitle tracks, and creates `_fixed` MKV outputs. |
| `-BridgeMatchSrtBatch` / `-BridgeEmbedSrtBatch` | Implemented | Matches one SRT per selected episode by normalized name, then SxxExx; WPF shows the safe-match preview and skips ambiguous or missing entries. |
| `-BridgeExtractSubtitles` | Implemented | Exports selected subtitle positions from the batch next to each video; text formats can be converted to SRT and image-based formats are refused for direct SRT conversion. |
| `-BridgeGetSettings` / `-BridgeSaveSettings` | Implemented | Shows FFmpeg/FFprobe diagnostics and stores tool paths plus an optional OpenSubtitles key in the current user's encrypted Windows registry storage. The key is never returned to WPF. |
| `-BridgeSearchOpenSubtitles` / `-BridgeDownloadOpenSubtitle` | Implemented | Searches one selected video with the encrypted personal key, returns SRT candidates for review, saves the chosen SRT externally, and optionally embeds it after further confirmation. |
| Rename bridge commands | Implemented | Provides offline and online batch renaming with SxxExx detection, collision checks, a WPF preview, explicit confirmation, and matching subtitle/metadata/artwork sidecar renaming. |
| `-BridgeSearchTvmaze` / `-BridgePreviewTvmazeRename` / `-BridgeApplyTvmazeRename` | Implemented | Searches public TVmaze without a user key, lets the user select the series, loads episode titles, previews collision-safe names, and renames only after confirmation. |
| `-BridgeSearchOnlineSeries` / `-BridgePreviewOnlineRename` / `-BridgeApplyOnlineRename` | Implemented | Unifies TVmaze, TMDb, TheTVDB and OMDb under the same WPF series-selection, safe preview and batch-rename flow. Providers needing a personal key refuse safely until it is configured in Settings. |
| Provider-key settings | Implemented | TMDb, TheTVDB (including optional PIN) and OMDb keys can be stored from WPF using the existing encrypted per-user Windows storage; their values are never returned to the UI. |

## Migration rules

1. A workflow is migrated only after its safety preview and validation remain available in WPF.
2. Original media is never overwritten; conversions retain the `_fixed` convention.
3. The legacy executable stays available until the WPF feature has been compiled and checked end-to-end.
4. The WPF project owns the user interface; the PowerShell engine remains an implementation bridge during the transition, not a second visible application.
5. Reaching parity means preserving every legacy action in WPF and then extending it; a shortcut that merely launches the legacy window is not considered a migrated workflow.
