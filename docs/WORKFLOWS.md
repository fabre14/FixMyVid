# Presets and watch folders

## Save and apply a preset

In **Conversion** or **Restoration**, including the inline crop and loudness tools, choose the settings and open **Presets**. Give the preset a name and optional description, then save it in the studio panel. **Import** and **Export** exchange versioned JSON presets. Exported presets contain settings and track positions, without source file paths or account credentials.

Choose **Add selected files to queue** in the preset manager or open **Presets & watch folders** from the main sidebar. The app checks conversion eligibility against the current selection and validates restoration options against each source before running. A preset with crop enabled detects bars on each source and reports a failure if it cannot find a safe crop. Audio track numbers refer to the order in each source. Choose an all-track R128 preset when every audio track should be normalized. Codec, size, cadence, color handling and encoder settings are part of the preset.

## Watch a folder

1. Open **Presets & watch folders**, choose **New rule**, and select separate input and output folders, extensions and a preset.
2. Save the rule. New and edited rules start paused.
3. Use **Activate / pause** to start scanning. An active rule also picks up existing eligible input files. Enable **Include subfolders** if needed.

Scanning runs while the desktop app is open. Active rules scan about every five seconds. A file must keep the same size and modification time across observations for at least ten seconds and allow an exclusive read. This is a stability check. Files on storage that cannot grant exclusive access wait until a later scan. Junctions and other reparse points are excluded. Inputs and outputs may not overlap across watch rules.

Jobs use the existing queue controls, concurrency limit and output-folder serialization. Pausing a rule stops new discoveries. Use **Pause queue** or **Cancel job** to control already queued work. The queue remembers each watched file revision by path, size and modification time even after completed jobs are cleared. To retry a failed watched job, use **Retry** in the queue.

The versioned catalog is stored atomically at `%LOCALAPPDATA%\FixMyVid\workflows.json`. Watch receipts and enqueued jobs are saved together in the queue snapshot.
