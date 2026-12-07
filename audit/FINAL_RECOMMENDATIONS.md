# Final recommendations

## Needs the user
1. Restart Windows once to confirm 0.347 starts with the normal profile. The start-up entry was repointed on 2026-12-07 with approval; keep that package folder in place.
2. Play one game for a few minutes with recording off, then on, to measure the FPS cost.
3. While recording: unplug the headset or microphone, sleep and wake the PC, change the screen resolution (a real test of BC-017), start recording with the microphone unplugged and then plug it in (BC-047), and change Windows scaling to 125% or 150%.
4. Decide whether Windows start-up should open 0.349; it still opens 0.347.
5. Install the caption tools and export one clip with a moved caption.

## Worth doing next
| Item | Why | Size |
|---|---|---|
| Two-hour and overnight recording runs | 30 minutes does not rule out a slow leak | Small, unattended |
| Independent review of the commits after `d028bd0` | They have tests but no second reviewer | Small |

Editing tools to offer: cut out the middle of a clip, freeze frame, text on the video, fades, loop the selected moment. None is built.

## Housekeeping
- Repair or retire the older UI checks listed in `TEST_REPORT.md`; they hide new failures.
- `artifacts/` was about 141 GB when last recorded. Nothing was deleted.
- Code signing and licence review are still open release gates in `HANDOFF.md`.
