# Test report (2026-12-07)

Final code: `0ddc442`, version 0.349.0-preview. Tests used private profiles, sample clips and a private temp folder. The user's own Bread Clip was not touched.

## 0.350

- Suite 100/100. `text-blur`, `track-motion`, `editor-gestures`, `share-sheet`, `sidebar`, `editor-rail` and the three audio checks pass.
- `menu-motion` fails on one measure: a 35 ms pause when three pages are pressed quickly. Every single press passes.
- `pane-motion` passed 7 of 9 runs. One failure also occurs in the build before Text and Blur (1 of 5 runs). The other, one pale frame on first open, was seen once and is unexplained.
- Text and blur were exported through both encoder paths, whole and with trim, crop, zoom with filter, and slow motion. Saved frames were compared with the preview for the whole and cropped cases.
- A 30 s 1440p60 export with eight overlays took 9.1 s, against 5.8 s with only a crop. Zoom, filter and overlays together took 25.9 s.

## Run on the final code (0.349)

| Check | Result |
|---|---|
| Default suite | 100 of 100 |
| `editor-gestures`, `share-sheet` (new), `pane-motion` (new) | Passed |

Run just before the version number changed:

| Check | Result |
|---|---|
| `sidebar` | 4 of 4 |
| `editor-rail` | Passed, after its list of controls was updated to the new design |
| `compression-drag` | 3 of 3: the compressed file reached a test window. Not tried with Discord itself. The check had placed its window under the app |

Run earlier in 0.349 work: `tiny-effects-smoke` (one-frame speed, filter and zoom in a 5-minute clip), `video-effects-smoke`, `editor-on-video`, `trim-duration`, `compression-close`.

Of 27 older checks that failed, 23 failed the same way on 0.348. `editor-hierarchy` also fails on both; it expects the old Share button and layout. These failures may hide newer ones.

Package: 508 files verified. **It was not launched**, because the user's own copy was running.

## Run on 0.348 (`6bc7d81`)

| Check | Result |
|---|---|
| Default suite | Exit 0, 102 PASS lines |
| `editor-gestures`, `editor-on-video`, `editor-rail` | Passed. Pane motion: median 4-5 ms a frame, worst 22 ms. Sound effects drag: median 11-14 ms, worst 35 ms |
| `editor-prewarm` (new) | 3 passed |
| `sidebar`, `sidebar-badge`, `sidebar-card-motion` | Passed |
| Missing and reconnecting microphone and output | Passed earlier in 0.348 work; that code did not change afterwards |
| Caption position in exports | The real drawing code placed captions within about 1 px of the preview's formula at 3 sizes. The video reader was a stand-in; **no captioned video was exported** |
| Package | 508 files verified; launched with a private profile for timing only |

Only the version number and one space in a check changed after these runs. Older editor checks still fail as they did before.

## Run on 0.347 (`31cbb5c`)

| Check | Result |
|---|---|
| Default suite | 99/99 |
| `capture-resume-smoke` (new) | 5 passed: same screen, three interruptions, a screen of a different size, stopping while interrupted, and a screen that never returns. Saved clips cover the time before, during and after the gap. Black bars measured in the different-size clip |
| Capture, storage and encoder failures; rolling timing; capture cadence; `tray-smoke` | Passed |
| Package | 508 files verified; stamped `31cbb5c`. **Not launched** |

The suite and the failure, timing and cadence checks ran just before the version number and a stricter duration test were added; app code did not change. The tray messages and indicator after an interruption have no check of their own. The interface checks below were not rerun.

## Run on 0.346 (`6063841`)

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
| `scroll-splash`, `interaction-polish`, 16 older editor modes | Outdated or already failing before the audit |
| `customisation` | Times out |

Whether each is an app fault or an outdated check was not established. `settings-game` is not accepted by the runner.

## Not tested

- Launching or everyday use of the 0.349 package.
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
