# Final recommendations

## Needs the user
1. Quit Bread Clip so the packaged start-up can be timed.
2. Play one game for a few minutes with recording off, then on, to measure the FPS cost.
3. While recording: unplug the headset or microphone, sleep and wake the PC, and change Windows scaling to 125% or 150%.

## Worth doing next
| Item | Why | Size |
|---|---|---|
| Keep replay history through a display interruption (BC-017) | Alt-tabbing or a resolution change can lose an unsaved moment | Large; changes capture lifecycle, needs approval |
| Pick up a microphone or output that appears after recording starts (BC-047) | Sound stays missing until recording is restarted | Medium |
| Build the editor in small steps, or after a quiet moment (BC-022) | Removes the remaining 2 s stall | Medium |
| 240 FPS delivery (BC-024) | Setting promises more than it delivers; consider labelling it meanwhile | Investigation first |
| Libraries of thousands of clips (BC-025) | Listing 5,000 tagged clips takes about 350 ms and 48 MB of allocations per refresh | Medium |
| Two-hour and overnight recording runs | 30 minutes does not rule out a slow leak | Small, unattended |
| Independent review of the commits after `d028bd0` | They have tests but no second reviewer | Small |

## Housekeeping
- Repair or retire the older UI checks listed in `TEST_REPORT.md`; they hide new failures.
- `artifacts/` was about 141 GB when last recorded. Nothing was deleted.
- Code signing and licence review are still open release gates in `HANDOFF.md`.
