# Audit report (2026-12-07)

**Result.** 0.349.0-preview builds, passes the default suite and has a verified package. No P0 was found. All three P1s are fixed. No recorded issue remains open. This is not a claim that Bread Clip is bug-free: real games and physical device or display changes are untested.

## What mattered most

| Finding | Result |
|---|---|
| A microphone that dropped out stayed missing until restart (BC-001, P1) | Reconnects without losing replay history; injected loss only |
| Unplugging the playback device could stop recording and clear replay history (BC-016, P1) | Recording continues and sound reconnects; injected loss only |
| Changing the Windows output while recording left clips silent (BC-035, P1) | The new output is followed |
| A screen disconnecting or changing size cleared replay history (BC-017) | History is kept and recording continues; one real interruption in the user's log resumed after 770 ms |
| Launching Bread Clip did nothing while it was only in the tray (BC-055) | The window opens |
| The log had grown to 489 MB (BC-002) | Bounded |
| Surround outputs could record silence (BC-037) | Converted; no surround device to test with |
| Window froze for about 5.7 s soon after first opening (BC-051) | Longest stall 0.43 s in the 0.348 package (BC-022) |
| Damaged clips showed an error code in a pop-up, then no explanation (BC-053) | Plain message on the page |

## Redesigns (chosen by the user)

The editing pane was rebuilt in 0.348 as "On the video": each tool is used on the picture, beside a wider pane with titled tools. 0.349 reworked it from the user's feedback: smoother pane, simpler Zoom and Speed, precise editing of tiny sections, a new Export tab and clearer final buttons. Settings B (cards) and Customisation A (categories with a fixed preview) are built. Replay controls were made roomier in narrow and portrait windows at the user's request.

## Performance

Idle CPU, memory, save time and interface timing show no meaningful difference from the original. See `PERFORMANCE_REPORT.md` for figures and limits.

## Open

No recorded issue. See `TEST_REPORT.md` for what is untested.

## Review

An independent review covered `224da10..d028bd0`. Later commits (Replay controls, review fixes, first-window stall, panel height and damaged clips) have tests but no independent review.

## Documents

`BUG_REGISTER.md`, `TEST_REPORT.md`, `PERFORMANCE_REPORT.md`, `DESIGN_REVIEW.md`, `REDESIGN_CONCEPTS.md`, `CHANGELOG.md`, `FINAL_RECOMMENDATIONS.md`, `screenshots/`. No screen recordings were made; motion was reviewed from captured frames.
