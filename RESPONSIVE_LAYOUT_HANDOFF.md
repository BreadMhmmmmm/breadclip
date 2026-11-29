# Responsive Layout Handoff

Updated 2026-11-26. Source root: `C:\Users\ashas\Downloads\InstantReplay.Poc`. Keep the live Bread Clip instance and its recording untouched. Use isolated verification fixtures and fresh artifacts for responsive tests.

## Baseline

- The app is .NET 10 WinForms with WPF interop and PerMonitorV2 DPI.
- `Tray/UiScale.cs` already provides density and font scaling based on a 2560×1400 logical reference. It clamps density to 0.68–1.35 and adjusts on shell resize/DPI changes.
- The initial main-window minimum was 1060×760. It is now 960×700 logical pixels; window restore and monitor work-area fitting use the same value.
- `Tray/RecorderWindow.Dashboard.cs` uses an 1180 logical-pixel sidebar breakpoint. During a manual resize the sidebar variant is held until resize-end; a user override can keep it expanded at narrow widths.
- `Tray/HomeLayoutPlan.cs` has separate 760 and 1100 width thresholds, and width-density thresholds 1240 and 1700. Existing tests cover scaling math and desktop screenshots at 1360×920 and larger, but not the requested narrow windows or full-page matrix.
- Baseline Release build completed with 0 errors and 68 existing warnings. Baseline UI resize layout-call timings: p50 137.7 ms, p95 316.5 ms, max 782.8 ms (127 samples).
- The live application window reported recording active. No interaction with that instance is part of this task.

## Goals and test coverage

- Test the requested logical client sizes: 1920×1080, 1600×900, 1280×800, 1200×700, 1024×768, 960×1080, and 800×600, plus the chosen minimum.
- Exercise maximize/restore, continuous resize sequences, automatic sidebar compact/expanded behavior, and DPI computation at 100–200%.
- Capture Home, Clips, Editor, Settings, Customisation, Setup, and representative dialogs where existing isolated harnesses permit.
- Preserve theme/layout tokens, functionality, and capture performance. Resize tests must use an isolated profile with recording disabled.
- Treat simulated DPI calculations separately from physical monitor/DPI validation.

## Audit findings to verify

1. Whether 800×600 can keep critical controls legible and reachable, especially on Home and Editor.
2. Whether the sidebar's manual expanded state can override compact navigation when content is constrained.
3. Whether Home's stacked/reflow thresholds align with actual available content width and are stable around breakpoints.
4. Whether dialogs with fixed minimum sizes fit the Windows work area and remain usable at compact heights.
5. Whether continuous resize causes excessive layout passes, font-cache growth, visual flicker, or layout-mode oscillation.

## Change log

- 2026-11-26: The 960×1080 editor capture showed the right-side Save/Compress/Discord action row clipped. At client widths below 1200 logical px, the title now occupies the first header row and actions move to a right-aligned second row; wide-window arrangement is preserved.
- 2026-11-26: Reduced the main-window minimum to 960×700 logical px after visual inspection of all main pages at that size. The 800×600 forced-size captures showed unusable clipping, so that size remains unsupported instead of being advertised as feasible. Updated saved-window restore, display work-area fitting, and DPI regression expectations to share the new minimum.
- 2026-11-26: Compression and replay pop-out windows now fit the current monitor work area when shown, preventing their fixed minimums from extending below a short desktop.
- 2026-11-26: Release build passed with 0 errors and 68 warnings. Default verification passed **91/91** with exit code 0. Responsive proof captured Home and Clips at all requested sizes; Settings, Customisation, and Editor at compact/portrait sizes including 960×700; continuous resize path produced 128 layout-call samples. After timings: p50 137.8 ms, p95 313.2 ms, max 770.4 ms. Compared with baseline, this is effectively unchanged; the harness measures synchronous layout-call duration, not presented frame pacing.
- 2026-11-26: Screenshots and raw resize timings are in `artifacts/responsive-layout/after-minfix`. DPI math is tested/simulated at 100–200%; physical monitor moves, actual Snap gestures, and live resize animation frame pacing were not exercised. Setup and all secondary dialogs were not visually captured at each compact size; Welcome already uses work-area fitting, while Compression and replay pop-out now call the shared fitter.
- 2026-11-26: The focused `share-form` visual/integration check was attempted but stopped before opening CompressionDialog: its existing test assumes the sample can select 1080p (`ShareQuality2`), and that assertion failed. The harness does not report the decoded source dimensions, so the fixture mismatch is not conclusively diagnosed. This is not counted as passing dialog verification.

## Remaining

- Visually exercise setup, audio export, folder picker, and update dialogs on compact-height and mixed-DPI monitors.
- Validate actual Windows Snap/restore and moving the window between physical monitors at different DPI values.
- Add presentation-frame pacing instrumentation if resize-animation smoothness needs a measurable performance claim.
