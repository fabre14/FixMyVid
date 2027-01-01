# Subtitle Station

Open Subtitle Station in the header. On narrow windows the same button reads Subtitles. Start with a library video or open a video directly. To edit a standalone subtitle file use Import file. SRT, WebVTT, ASS and SSA are converted to editable cues. Export SRT, WebVTT or ASS. Conversion uses a plain timed-text representation, so fonts, effects and positions can change.

1. Choose a track and Load track. For bitmap subtitles choose English or Spanish if the language tag is missing or incorrect. OCR is local. Check text and timing, especially flagged cues.
2. Find a phrase or a timestamp and select a line for its still image. Edit the right column, use the ±100 or ±500 ms buttons to move the line, or edit In and Out and press Set times. Shift all adds an offset and optionally progressive drift. Undo timing rolls back a timing operation.
3. Play Scene for up to 30 seconds with surrounding dialogue, using the first audio track if present. Pause and scrub to a word, then use In here or Out here to set its timing. Loop repeats the preview. The overlay follows the current cue times and approximates the exported subtitles.
4. Apply to MKV copy replaces the track last loaded, or adds an imported subtitle file. Choose a new output name. Other video, audio, subtitle and attachment streams are copied where compatible. A failed timing or track-count check prevents publication. Review overlapping cues before saving.
