# Test report (2026-12-07)

Final code: `6063841`, version 0.346.0-preview. Tests used private profiles, sample clips and a private temp folder. The user's own Bread Clip kept running and was not touched.

## Run on the final code

| Check | Result |
|---|---|
| Release build | 0 errors; existing nullable and not-awaited warnings remain |
| Default suite (`BufferChecks`) | 99/99 |
| `editor-rail` / `settings-board` / `customisation-board` | 7 / 5 / 10 passed |
| `dock-layout` | 26 passed: ten sizes with the sidebar open and closed, and resizing on another page |
| `resilience` | 5 passed: empty, random and cut-off clips, a good clip afterwards, reduced motion |
| Package | 508 files verified; stamped `6063841`. **Not launched** |

`customisation-board` needed its window-size step corrected after the suite ran; that changed only the check.

## Run earlier on the audit branch

| Check | Result |
|---|---|
| UI scan (`UiAudit`), before the damaged-clip fix | 154 page states: 0 overflows, overlaps, unnamed controls or small targets |
| `monitor-move`, before the damaged-clip fix | Passed on the real 2560x1440 and portrait 1080x1920 monitors |
| Microphone and playback reconnect, `onboarding-smoke`, `capture-options-smoke` | Passed; device loss was injected, not physical |
| Capture, encoder, storage and export failures; shortcuts; storage folder; start-up targets; Media Foundation; tray; 30/144/240 switching; rolling timing; 60 FPS cadence | Passed |
| `home-customisation-restart`, `audit-settings-recovery` | Passed: Home layout survives a new process; invalid settings fall back to defaults |
| `home-sidebar-motion`, `navigation-routes` | Passed, as in the original version |
| `recording-soak` | 37/37 saves over 37 minutes |
| `theme-matrix` | 14 themes on 4 pages inspected at reduced size |
| Tab order | Loops on four pages (43/38/41/37 controls), none unnamed |

## Failing, and failing in the original version too

| Check | Reason |
|---|---|
| `motion-interactions` | Sidebar part passes (84-88 frames); then stops at "Home widget shrank below its supported layout" |
| `exit-motion` | "Selection exit did not fade through intermediate colours" |
| `library-motion` | "Continuous view retained headings or lost clips" |
| `sidebar-card-motion` | The test process crashes while painting |
| `scroll-splash`, `interaction-polish`, 16 older editor modes | Outdated or already failing before the audit |
| `customisation` | Times out |

Whether each is an app fault or an outdated check was not established. `settings-game` is not accepted by the runner.

## Not tested

- The packaged app running, including start-up time: only one copy can run and the user's was open.
- Real games, game FPS cost and anti-cheat.
- Physically unplugging devices, sleep and wake, `device-loss-smoke`, `physical-capture-smoke`: these could disturb the user's recorder or display.
- Real 125-200% scaling, Snap gestures, High Contrast, a real screen reader.
- A genuinely full disk (disk-full errors were injected), other GPUs, surround hardware, recordings over 37 minutes.
- Every control by hand, and restart persistence of every setting. Coverage is by the checks above.
- Discord Connect with a live recording.

## Tool limits

- Windows Performance Analyzer is not installed and needs administrator approval; built-in profiles were used.
- Playwright and Chrome DevTools only suit web pages, so they were used for concepts, not the app.
- Context7 needs a sign-in and was not used.
