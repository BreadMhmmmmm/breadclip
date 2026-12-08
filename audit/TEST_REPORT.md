# Test report (2026-12-07)

Final code: `0ddc442`, version 0.349.0-preview. Tests used private profiles, sample clips and a private temp folder. The user's own Bread Clip was not touched.

## 0.355

- **Fault 1 — 1:1 edge dragging (`WindowMorph` `Order.Track`)**: `window-resize` passed all 5 pages (`Home` drag `p50=1.8ms p95=9.9ms`, `Clips` `1.6/3.6ms`, `Edit Clip` `2.1/7.6ms` down from `317–325ms` med / `411–421ms` p95, `Settings` `2.4/10.4ms`, `Customisation` `3.0/8.3ms`), rapid reversals, and reduced motion. Desktop `window-drag` (`Home,Edit Clip`, `artifacts/audit-20261208/window-drag-run1`) passed all 22 checks including new edge-drag tests `9-edge-right`, `10-edge-bottom`, and `11-edge-corner` (`Morph: med=4.2ms, p95=6.0–7.1ms`).
- **Fault 2 — Editing pane landing alignment (`PaneStage` + `TimelineWorkspace.OnLayout`)**: Desktop `pane-motion` passed **5/5 consecutive runs** (`artifacts/audit-20261208/pane-v2-run-1`..`5`); `10-open-1280` held `after landing: furthest from the last 0.6` across all 5 runs (`0 px` vertical video jump).
- **Multi-monitor & dock layout**: `dock-layout` passed 26 checks; `monitor-move` passed across both displays (`2560x1392` and portrait `1080x1872`, minimum `1078x939` fitting `1080x939`).
- **Trim/export/indexing & NVENC VBR/compression quality**:
  - `trim-export-quality-smoke`: fractional trim `EditedClipAudio` alignment **PASS**, `OfflineQuality` (`attempt=0 preset=P6 tuning=HighQuality rc=Vbr aq=True taq=True mp=NvEncTwoPassFullResolution`), `LiveCapture 1080p60` (`P4 LowLatency Vbr aq=False`: steady `p50=4.58ms p95=6.37ms`, `avgBitrate=3.64 Mbps`, `peak1s=3.90 Mbps`), `LiveCapture 1080p240` (`P1 LowLatency Vbr aq=False`: steady `p50=4.37ms p95=6.40ms`), 30 FPS share compress (`3762 KB` / `1504 kbps`), and trim+crop + `Waveforms` re-indexing (`nvenc`: `240` indexed frames; `mf`: `240` indexed frames).
  - `nvenc-live-reuse-smoke` (`DISPLAY2` `323` samples, `DISPLAY1` `418` samples, `0` zero-duration samples), `compression-smoke`, `editor-smoke`, `shared-audio-check`, `sound-effects-checks`, `4k-smoke`, and default `BufferChecks` suite (**100/100**) all **PASS**.
- **Package**: `artifacts/portable-20261208-v0.355.0-preview/BreadClip-win-x64.zip` (`508` release files verified, SHA256 `F6FF605C9D7111EB8E73AEC377B8767866B967071C0D4BEADB640C94BAD51A22`).
- **Not tested**: `125–200%` display scaling, the packaged build by hand, and resizing/capturing with a live game running.

## 0.353

- **Individual-widget FLIP overhaul** (`WindowResizeAnimator` v2): near-critically damped spring (`stiffness = 380, damping = 39, mass = 1` Max/Restore; `460/43/1` Snap), dual `Before` + `After` snapshots via `WM_WINDOWPOSCHANGING` & pre-`ScMaximize`/`ScRestore` capture, synchronous post-resume `LayoutShell` + `_shell.PerformLayout()`, breakpoint-aware continuous manual drag, and automated frame-by-frame trajectory & contact-sheet verification (`artifacts/audit-20261208/resize-v2-run5/contact-sheets/`).
- Suite **100/100** passed (`BufferChecks.dll`), `dock-layout` **26/26** (+6 return checks) passed, `window-resize` **PASS** across all 5 pages (`240 Hz`, `med=4.2 ms`, 0 stationary drift faults, 0 rapid-reversal jumps, reduced-motion clean) and all 7 1440p/1080p contact sheets visually verified (`dock-save` `maxStep = 0–14%`).
- Note: Interactive DWM screen-filmed checks (`track-motion`, `menu-motion`) and `Graphics.CopyFromScreen` remain blocked inside the isolated terminal desktop (`exebox`), so contact sheets are captured from live in-process Direct2D/GDI FLIP frames (`DebugFrameCaptured`) and `PrintWindow` settled frames.
- Package: 508 files verified (`artifacts/portable-20261208-v0.353.0-preview-flip/BreadClip-win-x64.zip`, SHA256 `A10F188DD8B719AC455C08B0BA5B4A9E84455DABB683F34F66981686A4FFD47C`).

## 0.352

- Suite 100/100. `dock-layout` (26 checks + 6 return checks) and `window-resize` (all 5 pages: Home, Clips, Edit Clip, Settings, Customisation) pass with 0 stationary layout drift faults.
- `WindowResizeAnimator` Direct2D FLIP metrics (`artifacts/audit-20261207/resize-final`):
  - **Apple Spring (Maximize / Restore):** 65–66 frames @ 240 Hz, median `4.2 ms`, p95 `4.3–4.7 ms`, max `4.6–7.7 ms`, total `267.1–275.7 ms` across all 5 pages.
  - **Precision Snap (Half / Quarter):** 55–56 frames @ 240 Hz, median `4.2 ms`, p95 `4.2–5.5 ms`, max `4.6–7.0 ms`, total `229.6–230.5 ms` across all 5 pages.
  - Rapid mid-animation reversal (Home, Edit Clip) and reduced-motion mode both pass.
  - Note: synchronous `Drag` microbenchmark (`Application.DoEvents(); window.Update()` in `WindowResizeChecks`) measures ~50–98 ms on GDI pages and ~333 ms on Edit Clip (`ElementHost` WPF `MediaElement` + `SmoothPanel` `WS_EX_COMPOSITED` sync repaint).
- Package: 508 files verified (`artifacts/portable-20261208-v0.352.0-preview/BreadClip-win-x64.zip`). Screen-filmed checks (`track-motion`, `menu-motion`) were blocked from the isolated terminal desktop (`exebox`).

## 0.354

- Suite 100/100. `window-drag` (new), `window-resize`, `dock-layout` and `monitor-move` pass.
- `window-drag` uses real mouse input. With `RESIZE_FILM` set to ffmpeg it films the real screen at 120 fps. Frames were inspected on Home, Clips, Edit Clip, Settings and Customisation.
- The motion drew a frame every 4.2 ms (median, 240 Hz); the longest gap was 17 ms. It starts about 40-125 ms after the size change, the time needed to picture the window.
- `pane-motion` (10-open-1280) and `resize-polish` fail in the same way on 0.353.
- Dragging a window edge is not changed and is slow: about 85-130 ms a step, 320 ms in the editor, on 0.353 and 0.354 alike.
- Not tested: 125-200% scaling, the packaged build by hand, a game running.

## 0.350

- Suite 100/100. `text-blur`, `track-motion`, `editor-gestures`, `share-sheet`, `sidebar`, `editor-rail` and the three audio checks pass.
- `menu-motion` passes (`ge-run-82`: `PASS every menu highlight glides`). After in-place retargeting in `Tray/SelectionGlide.cs`, `page-quick-presses` longest hold dropped from 35.5 ms to 11.6 ms (71 steps over 562 ms, largest leap 4%).
- `pane-motion` passes 3/3 consecutive runs (`pm-run-82` through `pm-run-84`), with 0 pale frames (`1-first-open` furthest 0.4) and 0 post-landing jumps (`11-close-1000` furthest 0.8 across all 3 runs), after setting dark background + initial double `DwmFlush` in `Tray/PaneStage.cs`, tightening `_pane` rest epsilon to `0.5` px in `Tray/TimelineWorkspace.cs`, and measuring `double` widths with `<= 0.5` landing in `Verification/PaneMotionChecks.cs`.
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
