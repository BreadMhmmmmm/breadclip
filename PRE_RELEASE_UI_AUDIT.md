# Bread Clip pre-release UI audit

## Findings and patches

| Severity | Finding | Change |
|---|---|---|
| P1 | Startup always maximized the app despite storing the previous window state. Saved bounds smaller than the current minimum were also discarded, even when constrained by a monitor. | Restore the saved window state and use valid saved bounds to select the monitor for startup and the splash. Keep the existing minimum and work-area clamping. |
| P1 | On Home, the microphone device selector could paint over its caption and level meter. | Place both in a dedicated row above the selector. Derive the caption width from the meter position. |
| P1, open | The current 1094×939 minimum can prevent half-width Snap at 1080p and requires a taller window than 1280×720 on a larger monitor. The previous user-selected minimum remains in force. | The harness exercises the smaller client areas by bypassing the minimum. A native Snap pass and a decision on changing the supported minimum are needed. |
| P1, open | The resize harness spends hundreds of milliseconds in some synchronous size/layout passes. | Retain the baseline and final measurements for a focused trace of native drag behavior. |
| P1, open | The quality dropdown smoke reported a reversal in opacity or settling motion. | The harness captured frames. Reproduce on the same desktop with a paired baseline and inspect the opening and dismissal paths before changing motion. |
| P1, open | Splash reveal missed the smoke's pacing budget. | Reveal callback p95 was **34.17 ms** with four intervals over 33 ms. Trace the launch handoff and retest before release. |
| P1, open | The editor Share form smoke could not select the expected 1080p option after loading a valid fixture. | The separate compression dialog and native export checks cover different paths. Verify the editor-to-share handoff with pointer and keyboard before deciding if this is a UI defect or a stale test. |

Production files: `Tray/RecorderWindow.Preferences.cs`, `Tray/AudioDevicesCard.cs`. Verification files: `Verification/ScalingRegressionChecks.cs`, `Verification/DistributionChecks.cs`, `Verification/AudioTracksSmoke.cs`.

## Evidence and scope

- Baseline native WinForms fixture screenshots: `artifacts/pre-release-ui/baseline`. The two `matrix-*` sets cover Home, Clips, Settings, Customisation, Storage, Help and Editor at 1920×1080 and 2560×1440 client dimensions. The fixture also captures compact and Snap-like dimensions and Toaster.
- Full-screen display size and application client size are distinct. These captures use exact synthetic client sizes on the available desktop. The hardware has a 2560×1440 landscape primary display and a 1080×1920 portrait secondary display.
- The application uses per-monitor DPI awareness and DPI-aware form layout. The existing automated geometry suite covers DPI math at 96, 120, 144, 168 and 192 DPI. Actual 125–200% Windows scaling, mixed-DPI moves, native Snap, different taskbar positions and live mouse dragging remain unverified.
- Final images are in `artifacts/pre-release-ui/final`. `audio-before-after.png` shows the readable Home microphone caption at both sizes. The final fixture reopened a saved window inside the monitor work area, then exercised Home, Clips, Settings and Customisation at 1440×900 and 1280×720 alongside the baseline viewport set. The fixture verified widget bounds, the compact Settings icon, and Toaster switch states.
- Captured 28 Home theme images, one per atmosphere per target viewport. All 14 presets applied during resizing and passed the primary text contrast assertion. `theme-contact.png` shows Replay Controls across the palettes. This matrix covers Home, with theme-dependent content on other routes still open.
- The empty Clips library opened and closed in its own native fixture. The regular visual run used one playable sample. The large-library scan used generated metadata and placeholder files, so it does not establish scrolling or thumbnail performance for a large playable library.
- Setup and tour captures are in `artifacts/pre-release-ui/setup-retest`. The isolated update popup passed app-bound placement, safe release-note presentation, dismissal and Update action selection with fixture metadata. The update test did not install a live update.
- Compression dialog idle, progress and completed states are captured in `artifacts/pre-release-ui/compression-dialog`. Quality dropdown frames are in `dropdowns`; splash timing is in `splash-redesign/normal.json`. Remaining visual coverage includes menus, tooltips, other editor dialogs, complete loading/error states, and physical DPI.
- Large-library scrolling beyond 100 playable files, memory and GPU use under gameplay, long recording, and live animation under capture load require controlled follow-up.

## Performance observations

| Workload | Baseline | Final |
|---|---:|---:|
| Scripted window size/layout p50, 129 samples | 138.4 ms | 135.7 ms |
| Scripted window size/layout p95 | 307.5 ms | 352.7 ms |
| Scripted window size/layout maximum | 762.4 ms | 544.2 ms |

The harness sets bounds, forces layout and pumps messages on each step. These are synchronous call timings, not presented frame times or native drag timings. The one-run p95 increased by 45.2 ms, while the worst sample fell. This supports another controlled resize trace before sign-off.

- Hidden tray, one approximately 15-second run: **1.23% of one CPU core**, **63.65 MiB** median working set, **17.27 MiB** median private memory. Peak working set and private memory were **68.86 MiB** and **23.06 MiB**. No paired idle baseline or GPU telemetry was collected.
- Tagged-library listing medians at 10, 100, 1,000 and 5,000 entries: **1.08 / 9.33 / 83.46 / 369.13 ms**. At 5,000, the maximum was **395.33 ms** and median allocation was **46.59 MB**. The harness measures listing work, not thumbnail decode or UI scrolling.
- A native secondary-display gallery with 100 playable fixture files scrolled through 442 paint updates. Scroll paint intervals were **5.89 ms p95 / 12.87 ms p99 / 77.58 ms max**, with 10 thumbnails reported. Dispatch intervals were **28.87 ms p95 / 189.52 ms p99 / 238.41 ms max**. Discord was foreground; these are callback and paint timings, not presented frames or gaming measurements.
- Generated-motion capture and replay save passed. The reported portrait-display MP4 delivered **60.14 samples/s**, with **25.01 ms p95** gap and no gaps over 100 ms. The run exercises timed capture and MP4 output on this PC. Gameplay frame time, prolonged capture, recording-time resize and GPU contention remain unverified.

## Functional checks

- Release build succeeded. The default regression suite passed **91/91**, including layout math, settings, updater validation, fixture audio and failure handling.
- Native share validated encoded-video preservation, overwrite refusal and cancellation cleanup. Hotkey lifecycle passed live rebinding, conflict handling, repeat suppression and shutdown.
- The standalone compression dialog passed all three quality presets, free/custom layout, output decoding, upload limits, file drop eligibility, cancellation and cleanup. The separate editor Share form check still fails before opening this dialog.
- Audio passed three independently adjustable tracks, a three-second edit retaining all sources, and compression to a single mix with selected gains applied. The old smoke assertion expected retained tracks in the compressed copy, contrary to the documented behavior. A separate crop/trim smoke passed with the generated audio-bearing fixture. The first attempt used a silent source and failed the test's required audio-stream assertion.
- Onboarding and contextual tour passed after updating the smoke to edit inside the live dropdown. The original test looked for a modal form.
- Interactive coverage remains open for clip deletion, live storage relocation, physical microphone and loopback hot-swap, native Snap, and resizing while recording. Local update flow coverage here uses fixture metadata and default updater tests.

## Release assessment

Hold release review open. Physical DPI and Snap, native resize responsiveness, dropdown and splash motion, and the editor Share handoff remain open gates. No update was pushed, published, or distributed.
