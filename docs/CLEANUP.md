# Desktop cleanup — 0.3.0 beta 2

## Completed

- The project explicitly includes only desktop sources and XAML. It no longer needs a growing exclusion list for web companions and tests.
- Window orchestration is grouped by workflow; response models are independent types in MediaModels.cs. Partial classes preserve existing WPF event bindings.
- Standard conversion, tracks, language profiles and subtitle tasks use one progress/cancellation lifecycle. Removed the duplicate conversion process builder and cleanup code.
- MediaBridge owns request construction, typed transport and engine errors. Removed redundant response-error checks from the UI.
- Removed unreachable migration placeholders and legacy-launch handlers; the build no longer copies the old Forms executable.
- Expanded compact XAML for readable changes, labelled filename search, removed decorative section numbering and preserved the established palette and workflows.
- Replaced contradictory README instructions with the current source map, build commands and installation explanation.

## Deliberate boundaries

The browser projects and old documentation are retained as clearly identified historical/optional components, not deleted or silently migrated. The large PowerShell file still contains both the active media engine and old Forms UI. Extracting its functions is a separate change requiring tests of those callers. This cleanup does not claim a complete engine rewrite or full MVVM conversion.

Future work should keep media rules out of the WPF event handlers, reuse MediaBridge and the shared task lifecycle, and run the smoke suite before publishing. Generated test outputs, binaries and installer artifacts remain ignored by Git.

## Verification

The existing smoke suite verifies all 13 desktop dialogs and real synthetic-media workflows, including exact track retention, H.264/AC3 conversion, subtitle failure cleanup and cancellation during encoding. Compilation, smoke tests and installer packaging are rerun after this refactor. Online providers and physical television playback remain outside this automated coverage.
