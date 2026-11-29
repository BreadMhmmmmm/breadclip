# Monitor disconnect and resolution verification — 23 October 2026

## Confirmed defect

The main 2560×1440 display (`DISPLAY2`) is connected directly to the PC. Two user-confirmed cable disconnect/reconnect attempts left WGC running without a `GraphicsCaptureItem.Closed` notification.

- [Attempt 1](../gameplay-validation/20261023-physical-monitor-001): recording reached the 180-second limit; the finalized video decoded 2,813 frames over 180.012 seconds.
- [Attempt 2](../gameplay-validation/20261023-physical-monitor-002/recorder.jsonl): native enumeration at 23:19:21 UTC on 22 October showed only `DISPLAY1`; `DISPLAY2` returned at 23:19:32 UTC. WGC still reported no closure. The manually stopped video decoded 2,129 frames over 99.700 seconds.

These attempts reproduce missed disconnect detection; they are not passing failure-handling tests. Attempt 2's `incompleteOutputRemoved` field describes absence of an unfinished file; its normally finalized `interrupted.mp4` remains as evidence.

## Patch

Each WGC capture now owns a hidden native top-level window and message thread. Its window procedure handles `WM_DISPLAYCHANGE`, including sent broadcasts that do not appear as queued messages. Notifications trigger native display enumeration; there is no frame polling or additional package.

A missing selected display, or replacement of its original monitor handle, uses the existing disconnect failure path. Changed dimensions use the resolution-change path. Recording stops and reports the error. Automatic reconnection is not implemented; a new session refreshes display enumeration. Shutdown joins the notification thread and destroys its window before releasing capture resources.

## Software checks

- [37/37 regressions](../gameplay-validation/20261023-display-regressions.txt) passed, including sent and posted notifications targeted only at the owned window, callback exception containment, immediate/concurrent/repeated disposal, and window/thread removal.
- The opt-in `capture-failure-smoke` additionally injects missing-display and replaced-handle expectations into the capture object, then sends a notification only to its owned window. Windows display settings remain intact. Existing checks require original-error propagation, rejected later saves, one failure/stop event, held-frame and buffer cleanup, and a playable earlier save. A fresh session then saves again.
- [Native capture checks](../gameplay-validation/20261023-topology-capture-smoke.txt) passed for size mismatch, closure callback, missing display, replaced handle, and fresh-session saves. All five saved replays fully decoded with AAC audio.

## Physical follow-up

The [first patched-build attempt](../gameplay-validation/20261023-physical-monitor-003/result.json) reached its 180-second limit with zero display-change events and no missing-display snapshot. Its finalized video fully decoded 5,377 frames over 180.145 seconds, and capture resources were disposed. No cable action was confirmed during this attempt; it does not validate the physical fix.

The [second patched-build attempt](../gameplay-validation/20261023-physical-monitor-004/result.json) also reached its 180-second limit with no display-change events. The finalized video decoded 5,392 frames over 180.151 seconds, and resources were disposed. The user confirmed reconnection about 80 seconds after capture had stopped; the action's exact time is unknown. This attempt remains inconclusive. The manual diagnostic now allows ten minutes so physical interaction is less likely to miss the recording window.

## Successful physical check and restart

The [ten-minute-window attempt](../gameplay-validation/20261023-physical-monitor-005/result.json) passed with the user confirming cable reconnection. Capture started at 13:43:49 NZDT and reported `Selected display disconnected or capture was closed.` at 13:45:50 on 23 October. Capture shutdown logged about 94 ms later. The diagnostic exited with code 0, disposed native resources, and left neither an output MP4 nor a partial MP4.

The separate SystemEvents observer recorded no topology snapshot before shutdown. The shared failure message does not distinguish the native topology listener from WGC's closure callback, so this physical result confirms disconnect handling without identifying which callback fired. Targeted native-message checks separately cover the new listener.

After reconnection, a [fresh tray integration check](../gameplay-validation/20261023-physical-monitor-005/restart-tray-smoke.txt) recorded and saved at the 30 FPS cap, fully decoded 125 video frames over 4.498 seconds and AAC over 4.501 seconds, and removed its temporary buffer on exit. Audio was silent; this checks track decoding, not audible sound or synchronization. Test clips and settings were isolated from user data.

## Successful physical resolution change

The [resolution-change attempt](../gameplay-validation/20261023-physical-resolution-001/result.json) passed after the user changed the main display from 2560×1440 to 1920×1080 and confirmed restoration. Capture reported `Display resolution changed during recording.` at 13:50:26 NZDT on 23 October; shutdown logged about 173 ms later. The diagnostic exited with code 0, released capture/encoder resources, and removed incomplete MP4 output.

A fresh Windows screen query confirmed `DISPLAY2` was primary at 2560×1440, with `DISPLAY1` at 1080×1920. The subsequent [tray save/restart check](../gameplay-validation/20261023-physical-resolution-001/restart-tray-smoke.txt) passed: 124 video frames fully decoded over 4.506 seconds, AAC decoded over 4.523 seconds, and the temporary buffer was removed. Audio was silent; audible capture and synchronization were not tested here. No production-code change was required for this check.

The diagnostic's separate SystemEvents observer again recorded no topology snapshot before capture shutdown. The shared error does not identify whether the native topology callback or a WGC frame-size check detected the change first.

GPU reset and automatic recovery remain unverified. [Native filesystem exhaustion through audio writes, video encoding, and replay export](NativeDiskFull.md) now passes. Recording stops on disconnect or resolution change; the restarts above were new sessions.

To repeat: run `physical-capture-smoke <new-directory>`, wait for `READY`, then disconnect/reconnect the selected display. The check records video only so audio-endpoint changes cannot mask video failure. It ends when capture fails, `finish.signal` is written, or ten minutes expire.
