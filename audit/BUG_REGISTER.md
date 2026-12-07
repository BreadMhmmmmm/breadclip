# Bug register

Severity: P0 data loss/crash, P1 major, P2 moderate, P3 minor, P4 polish.
"Scan" means the isolated UI scanner; its sizes are simulated client sizes, not real Windows scaling.

## Fixed

| ID | Sev | Reproduce / actual | Expected | Root cause | Files | Evidence |
|---|---|---|---|---|---|---|
| BC-001 | P1 | Microphone drops out while recording; it stays missing until restart | Reconnects and tells the user | Capture ended on device loss with no retry | `WasapiPcmBuffer`, `RollingRecorder`, `RollingSession`, `TrayApplicationContext` | `microphone-reconnect-smoke`, injected fault. Physical unplug untested |
| BC-002 | P2 | `recorder.jsonl` grew to 489 MB | Bounded log | No rotation | `RotatingLogWriter` | Default suite check |
| BC-003 | P3 | Test profiles wrote to the real thumbnail cache | Isolated | Fixed path | `RecorderWindow` | Default suite check |
| BC-004 | P2 | Settings > Audio at 1366 wide or less: level value and % cut off | Fully visible | Fixed-width slider in a non-wrapping row | `RecorderWindow` | Scan, before/after images |
| BC-005 | P2 | Settings and Customisation pages show an unnecessary horizontal scrollbar with a white corner | Vertical only | Native scrollbar style left set after WinForms marked it hidden | `PreferencePages` | Scan: 14 without the fix, 0 with it |
| BC-006 | P2 | Number boxes 16 px tall and above their sliders | 26 px, aligned | NumericUpDown forces text height | `ModernNumberBox` | Small targets 58 to 6 |
| BC-007 | P3 | Number box arrows turn white in snapshots | Themed | Custom paint ignored print messages | `ModernNumberBox` | Before/after images |
| BC-008 | P2 | Indicator placement controls cut off at 1366x720 | Reachable | Mascot kept its full height | `CustomisationPage.Studio` | Before/after images |
| BC-009 | P3 | Microphone shown as scissors | Microphone | Wrong glyph mapping | `AppIcons` | Before/after images |
| BC-010 | P2 | Raw "process cannot access the file" under Windows startup on a new profile | Plain message, or no error | Log opened without write sharing; exception text shown | `WindowsStorage`, `RecorderWindow` | Before/after images |
| BC-011 | P3 | Monitor shown as `\.\DISPLAY1` | Number, model, size | Device name used as label | `Displays`, `RecorderWindow`, `TrayApplicationContext` | Image (Settings); tray menu by code only |
| BC-012 | P4 | "1 clips", "1 videos" | Singular | Fixed plural | `DashboardView`, `RecorderWindow.Library` | Code only |
| BC-013 | P4 | Blank icon on an update toggle | Icon | Unmapped glyph | `RecorderWindow.Updates` | After image |
| BC-014 | P4 | Developer layout note in Capture profile | Removed | Left-over text | `RecorderWindow` | After image |
| BC-015 | P3 | Discord status cut off in narrow columns | Wraps | No maximum width | `WorkspaceControls` | Before/after images |
| BC-021 | P2 | Editor tools area only about 190-250 px tall in small windows | One tool at a time beside a fixed rail | Stacked cards under a tab strip | `EditorToolRail`, `PreviewEditor.*` | `editor-rail` check, after images |
| BC-027 | P2 | Ctrl+Shift+S did nothing in the editor | Opens compression | `PerformClick` on a button that is never visible | `PreviewEditor.Shortcuts`, `RecorderWindow` | `editor-rail` check; old failure from code reading, not reproduced |
| BC-028 | P3 | Stray line across the preview while the pane opens or closes on a paused clip | Gone | Hidden player bar still copied into the animation | `ClipPreview`, `UiTransition` | Motion frames before/after |
| BC-029 | P3 | Export offered sizes above the clip's own until the size was changed | Locked as soon as the clip loads | Availability refreshed only on selection | `PreviewEditor.ShareForm` | `editor-rail` check |
| BC-026 | P4 | "Excluded games" used a plain native text box and a captions icon | Same frame as other inputs | Never styled | `RecorderWindow.Settings`, `SettingsBoard` | Screenshots before/after |
| BC-030 | P2 | With several screens selected, Apply stayed disabled after Settings reloaded | Works | Apply required a single selected display | `RecorderWindow` | From code reading; old failure not reproduced |
| BC-031 | P2 | New Settings page repainted endlessly, freezing the UI scan whenever the app was in front (audit branch only, never released; `0e94306` is clean) | 1 paint per idle second instead of 21 | Text and number boxes drew on their window after `WM_PAINT` had ended, which marks a composited page dirty again | `NativeControlSurface`, `ModernNumberBox` | `settings-board` idle check fails on the old code; foreground scan completes |
| BC-032 | P3 | Choosing a club pet tried to save an invalid in-app mascot and still said "Saved" | Desktop pet changes, mascot kept | Pet and mascot saved as one value | `CustomisationPage.Studio` | Old fault from code reading; new behaviour in `customisation-board` |
| BC-033 | P3 | "Move later" could not reach the last Home place | Reaches it | Off-by-one insert | `CustomisationPage.Studio` | Old fault from code reading; new behaviour in `customisation-board` |
| BC-034 | P3 | Customisation sliders wrote settings to disk on every step; full reset had no undo | One save after the drag; Undo | Saved per change event | `CustomisationPage.Studio` | Old fault from code reading; new behaviour in `customisation-board` |
| BC-016 | P1 | Unplugging the playback device stopped recording and cleared replay history (when game or Discord audio is not captured separately) | Recording continues and sound moves to the new output | Device loss was treated as a fatal recorder error | `WasapiPcmBuffer`, `RollingRecorder`, `TrayApplicationContext` | `playback-reconnect-smoke` with injected loss on the real output; no physical unplug |
| BC-035 | P1 | Changing the Windows default output while recording left capture on the old device, so clips were silent | Follows the default | Output chosen once at start | `WasapiPcmBuffer` | Old fault from code reading; new path in `playback-reconnect-smoke` with a simulated notification |
| BC-037 | P2 | Surround (5.1/7.1) or above 96 kHz outputs recorded video with no sound and no message | Mixed to stereo; a message if sound is unavailable | Format refused, error only logged | `WasapiPcmBuffer`, `TrayApplicationContext` | Format check in the suite; Windows conversion confirmed on a stereo output. No surround device tested |
| BC-019 | P2 | Window kept its 1094 px minimum after moving to a smaller monitor, so it ran 14 px off a portrait 1080 px screen | Minimum limited to the current monitor | Fitted only on opening and DPI change | `RecorderWindow` | `monitor-move` on two real monitors, failing before and passing after. 720p/768p height limit is covered by calculation only |
| BC-038 | P3 | Home Audio card stretched to about 1,080 px with large gaps on a portrait monitor | Normal height, Specs shown in full | Audio took all spare height | `HomeLayoutPlan` | Real before/after images; suite check. 2560x1440 layout unchanged |
| BC-039 | P3 | Replay controls cramped in narrow, half-width and portrait windows: small dial, shortcut keys touching, 138 px side column | Readable controls that use the width | One row held seven items at every width | `RecordingToolbar`, `RecordingDurationDial` | Four cards above one action row; `dock-layout` at 8 simulated sizes, sidebar open and closed; real portrait monitor. Dark only |
| BC-018 | P4 | `design/motion.md` durations disagreed with `MotionTokens.cs` | One source | Copied values | `design/motion.md` | Now points to `DESIGN.md` and `MotionTokens.cs` |
| BC-036 | P3 | `customisation-polish` stopped at the welcome splash | Check passes | Check expected the old 1,450 ms minimum; the app was right | `CustomisationPolishChecks` | Uses `SplashTimeline`; mode passes |
| BC-040 | P2 | Device notices said to apply settings to retry, which did nothing | Steps that work | Apply returns early when nothing changed | `TrayApplicationContext` | Notices now say to turn recording off and on. Read in code, not triggered live |
| BC-041 | P2 | Changing only levels during a microphone outage restarted capture and could end reconnection | Levels change, history kept | Early return required a working microphone | `TrayApplicationContext` | Code review; no dedicated check |
| BC-042 | P2 | If a new default output could not open, the retry loop could run every few ms | One retry per interval | Old client kept signalling | `WasapiPcmBuffer` | Client stopped while waiting; both reconnect checks pass. CPU during this state not measured |
| BC-043 | P3 | Export options and the output size estimate had no visible button after the editing pane change | Reachable by mouse | Section had no rail item | `EditorToolRail` | Export added to the rail; `editor-rail` |
| BC-044 | P3 | Export opened 180 px wide the first time, cutting off its labels | Full pane width | Width read from a section not yet laid out | `PreviewEditor.Sections` | `editor-rail` width check; images inspected |
| BC-045 | P3 | Discord Connect did nothing visible when Discord was closed | Says what to do | Apply found no change | `RecorderWindow.Settings` | Not tried with a live recording. Connect still applies other pending edits |
| BC-046 | P3 | Small review items: stale Apply bar, one device returning cleared the other's error, double reopen after unplug, audio track click did not scroll, window could stay oversized after restore | Correct state | See `audit/CHECKLIST.md` review entry | Several | Suite, `settings-board`, `editor-rail`, `monitor-move` pass; no dedicated check for each |
| BC-049 | P3 | Crop shape buttons (Original, 16:9, 9:16, 1:1) had no labels on the portrait monitor | Labels shown | Label box shrank with the layout, the font did not | `WindowTheme` | Real portrait images before and after; also in the original version |
| BC-050 | P3 | Guided tour highlighted the previous editing tool | Current tool | Tour picture taken before the highlight finished | `EditorToolRail` | Images of three steps; `onboarding-smoke` passes. Caused by the new rail |
| BC-051 | P2 | Window stopped responding for 5.7 s about half a second after first opening (original version, 2 runs) | Responsive | Editor prepared in advance, laying out every tool group repeatedly | `PreviewEditor`, `EditorToolGroup`, `RecorderWindow` | `first-window-profile`: now 2.0-2.2 s (3 runs). Editing pane images identical. Development build; still a visible stall |
| BC-020 | P3 | `TileMonitor2`, `RecordingPresetHigh` as small as 17 px wide on Home/Clips | Easy to click | Seven items squeezed into one row | `RecordingToolbar` | Fixed by the BC-039 layout; 0 small targets in three scans |
| BC-052 | P2 | Bottom of the Replay controls cut off after resizing to 1536x816 | Whole panel shown | The row count changed during layout and the page kept the old height. Caused by BC-039 | `RecordingToolbar` | 1 scan overflow in two runs before, 0 after; image inspected. `dock-layout` does not reproduce the original fault |
| BC-053 | P3 | Opening an empty, damaged or cut-off clip showed a pop-up with a raw error code, then "Select a clip to preview" | Plain message that stays | Failure text was cleared and shown through a message box | `ClipPreview`, `RecorderWindow` | `resilience`, message pixels checked. The check timed out on the pop-up before the fix |
| BC-017 | P2 | A screen disconnecting or changing size cleared replay history; recovery usually 5-7 s, once 37 s (user's log) | History kept | Any display change ended the capture and its session | `WgcDisplayCapture.Resume`, `GpuVideoProcessor`, `RollingSession`, tray | `capture-resume-smoke`: 5 passed. Interruptions were injected, not physical. Game-window capture still restarts when the window changes size or closes |
| BC-055 | P2 | With Bread Clip only in the tray after a tray start, launching it again did nothing | Window opens | No window existed to receive the second launch | `ActivationWindow`, `Program` | Reproduced in packaged 0.345 and 0.346; 4/4 packaged launches opened the window after the fix |

## Open

| ID | Sev | Issue | Notes |
|---|---|---|---|
| BC-022 | P3 | First window: about 1.7 s to show, then one stall of 2.0-2.2 s | Reduced by BC-051. Packaged: 1.6-2.4 s to show, then a 2.4-2.9 s stall |
| BC-023 | P3 | `SidebarMotionChecks` timeout/settle failure | Already in HANDOFF |
| BC-024 | P2 | 240 FPS delivers about 150-175 | Already in HANDOFF |
| BC-025 | P2 | 5,000-clip library is slow | Already in HANDOFF |
| BC-047 | P3 | A recorder started while the microphone or output is missing does not pick it up later in that session | Found by review |
| BC-054 | P4 | While the sidebar moves, the New badge is partly hidden on clips that have no thumbnail | Seen in a captured frame; correct once it stops. Not compared with the original |
| BC-048 | P4 | An oversized log from an older version stays until the next rollover | Left alone: removing it would delete user data |
