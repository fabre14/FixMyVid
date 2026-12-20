# Persistent desktop queue

In the editor, open the arrow next to the main action and choose **Add to queue**. Check the destination, then press **Add to queue** to submit the job. **Settings** sets the default dispatch for new sessions and shares the parallel-job limit with **Queue**. Conversion batches create one job per source file so a retry affects only that file. Samples and command previews remain interactive.

The **Queue** view shows the source, operation, status, progress, ETA when available and output. New completed jobs show the published file. Conversion records from older builds may only show the folder. The ETA includes total hours and disappears when the job finishes. Move pending jobs up or down to change priority. Retry failed, cancelled or interrupted jobs individually. Clearing completed jobs removes their queue records.

**Pause queue** keeps active jobs running and stops dispatching new ones until resumed. Cancellation of an active job uses the underlying engine's cancellation mechanism. The limit defaults to one active job across the queue and can be set from one to four. Jobs targeting the same output folder run sequentially. Lowering the limit takes effect as running jobs finish.

The queue records the full path, length and last-write time when a source is added. Before each attempt the app opens the file for shared reading and checks that revision. If it changed or the original revision is unknown, the job fails before starting the media engine. Rescan the source, review your settings and add a new job. Retrying retains the original revision. The check cannot distinguish replacements that deliberately preserve both size and modification time.

The queue lives at `%LOCALAPPDATA%\FixMyVid\queue.json`. The app holds a Windows file lock for the life of the queue, writes a versioned JSON snapshot to a temporary file in the same directory, flushes it, and replaces the previous snapshot. Parameters, paths, order, pause state, concurrency and available progress estimates persist. The app updates live progress at most every two seconds per job. Progress alone triggers a shared disk checkpoint at most once every 30 seconds. State changes such as pause, start and completion save immediately, including the latest reported progress.

On close, Fix My Vid requests cancellation of its active queue jobs and waits for them to finish cleanup. Jobs left running in the last snapshot after an unexpected exit are marked **Interrupted** on next launch. Check the destination before retrying an interrupted job, particularly if the app closed just as an output was being saved. Pending jobs resume on startup if the queue was running.

The smoke suite includes a simulated interrupted snapshot, controlled concurrency and retry tests, plus a real queued remux and restoration through the production engines.
