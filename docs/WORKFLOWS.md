# Presets and watch folders

## Selection and outputs

Drop a single folder to scan it, or one or more supported videos from the same drive or share to restrict analysis to those files. Rescans and playback-profile changes preserve this scope. Open a folder to return to a folder scan.

Marked rows take precedence over the focused row. If a filter hides marked rows, **Show all** restores the full list and focuses a marked item. **Keep visible marks** narrows a partially visible batch. **Clear batch** returns to the focused file. **Select detected season** adds readable visible episodes with the same folder, series name and season. Files without a title prefix require an identifiable series folder.

Use **Show output** after a conversion, cut or web export to locate the published file. Multiple results are listed under **Outputs**. In **Conversion tools → Subtitle tools → OpenSubtitles API key**, enter or remove a personal key. Windows encrypts it for the current user.

## Save and apply a preset

In **Conversion** or **Restoration**, including the inline crop and loudness tools, choose the settings and open **Presets**. Give the preset a name and optional description, then save it in the studio panel. **Import** and **Export** exchange versioned JSON presets. Exported presets contain settings and track positions, without source file paths or account credentials.

Choose **Add selected files to queue** in the preset manager or open **Presets & watch folders** from the main sidebar. The app checks conversion eligibility against the current selection and validates restoration options against each source before running. A preset with crop enabled detects bars on each source and reports a failure if it cannot find a safe crop. Audio track numbers refer to the order in each source. Choose an all-track R128 preset when every audio track should be normalized. Codec, size, cadence, color handling and encoder settings are part of the preset.

## Watch a folder

1. Open **Presets & watch folders**, choose **New rule**, and select separate input and output folders, extensions and a preset.
2. Save the rule. New and edited rules start paused.
3. Use **Activate / pause** to start scanning. An active rule also picks up existing eligible input files. Enable **Include subfolders** if needed.

Scanning runs while the desktop app is open. Active rules scan about every five seconds. A file must keep the same size and modification time across observations for at least ten seconds and allow an exclusive read. This is a stability check. Files on storage that cannot grant exclusive access wait until a later scan. Junctions and other reparse points are excluded. Inputs and outputs may not overlap across watch rules.

Jobs use the existing queue controls, concurrency limit and output-folder serialization. Pausing a rule stops new discoveries. Use **Pause queue** or **Cancel job** to control already queued work. Each rule remembers the preset ID, output folder and file revision (path, size and modification time). Separate rules can send the same revision to different destinations. Changing the preset or output can dispatch existing files when the rule is reactivated. Clearing completed jobs retains receipts. Receipts from older builds without rule IDs still suppress that revision across rules to prevent unexpected reprocessing on upgrade.

Use **Retry** after a transient failure. When removing an unfinished watched job, **Detect again** releases its receipt and **Skip this revision** keeps it. Active rules can rediscover released files on the next scan. Pause the rule first if you need to defer rediscovery.

The versioned catalog is stored atomically at `%LOCALAPPDATA%\FixMyVid\workflows.json`. Watch receipts and enqueued jobs are saved together in the queue snapshot.
