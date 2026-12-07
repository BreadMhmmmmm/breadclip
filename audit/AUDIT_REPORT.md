# Audit report (2026-12-07)

**Result.** 0.346.0-preview builds, passes the 99-check suite and has a verified package. No P0 was found. All three P1s are fixed. Eight lower-severity issues remain open. This is not a claim that Bread Clip is bug-free: real games, physical device changes and the packaged app running are untested.

## What mattered most

| Finding | Result |
|---|---|
| A microphone that dropped out stayed missing until restart (BC-001, P1) | Reconnects without losing replay history; injected loss only |
| Unplugging the playback device could stop recording and clear replay history (BC-016, P1) | Recording continues and sound reconnects; injected loss only |
| Changing the Windows output while recording left clips silent (BC-035, P1) | The new output is followed |
| The log had grown to 489 MB (BC-002) | Bounded |
| Surround outputs could record silence (BC-037) | Converted; no surround device to test with |
| Window froze for about 5.7 s soon after first opening (BC-051) | About 2.1 s in development builds; still noticeable |
| Damaged clips showed an error code in a pop-up, then no explanation (BC-053) | Plain message on the page |

## Redesigns (chosen by the user)

Editing pane B (tool rail), Settings B (cards) and Customisation A (categories with a fixed preview) are built. Replay controls were made roomier in narrow and portrait windows at the user's request.

## Performance

Idle CPU, memory, save time and interface timing show no meaningful difference from the original. See `PERFORMANCE_REPORT.md` for figures and limits.

## Open

BC-017, BC-022, BC-023, BC-024, BC-025, BC-047, BC-048 and BC-054. The most important for users is BC-017: a display interruption clears replay history. Fixing it changes how capture works, so it needs approval.

## Review

An independent review covered `224da10..d028bd0`. Later commits (Replay controls, review fixes, first-window stall, panel height and damaged clips) have tests but no independent review.

## Documents

`BUG_REGISTER.md`, `TEST_REPORT.md`, `PERFORMANCE_REPORT.md`, `DESIGN_REVIEW.md`, `REDESIGN_CONCEPTS.md`, `CHANGELOG.md`, `FINAL_RECOMMENDATIONS.md`, `screenshots/`. No screen recordings were made; motion was reviewed from captured frames.
