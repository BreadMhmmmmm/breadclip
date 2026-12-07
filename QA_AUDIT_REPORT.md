# Bread Clip — Comprehensive Application Audit & Stress Test Report

**Target:** `Bread Clip` (`0.343.0-preview` / `C:\Users\ashas\Downloads\InstantReplay.Poc`)  
**Audit Date:** 2026-12-02  
**Audit Type:** Baseline Pre-Release QA, Functional, Multi-Resolution Scaling, Visual Consistency, Animation, Performance & Accessibility Audit (Zero Production Edits)  
**Test Environment:** Windows 11 x64 (`10.0.22621`), `.NET 10.0.403`, Primary Display `2560×1440` (`AMD Radeon(TM) Graphics` @ 240 Hz), Secondary Portrait Display `1080×1920` (`NVIDIA GeForce RTX 4070 Ti` @ 239 Hz)  
**Artifacts Directory:** [artifacts/qa-audit-20261202](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202)

---

## 1. Executive Summary

Bread Clip has a strong technical core — its default 96-check buffer/audio/lifecycle suite, hardware capture/replay save paths, gaming-mode policies, and modernised **Customisation → Indicator & Pets** split inspector are well engineered and stable during active recording (`~0.72%` of 1 CPU core idle overhead, `~401–643 ms` replay saves).

However, **five blocking or major production issues** and multiple layout/accessibility gaps make the current build **Not Yet Ready for Commercial Production Release**:

1. **Automated Suite & Core Feature Regressions:** `DesktopCompanionChecks` fails (`The layered window did not distinguish transparent space from the sprite`), `NvencSmoke` fails (`A 60 FPS source bypassed the 30 FPS share cap`), `CaptureCadenceChecks` fails 60 FPS cadence verification, `EdgeTabSmoke (welcome)` fails (`Capture initialization ran during the welcome animation`), and `DistributionChecks (onboarding-smoke)` throws `Win32Exception (6): The handle is invalid`.
2. **Startup & UI Thread Responsiveness Hitches:** Although isolated headless tray startup measured `721.9 ms`, cold windowed startup with splash + control warming in `QaAudit` took `25.67 s` until full settle, and `ui-responsiveness-profile` measured a **`1,099.2 ms` max UI dispatch stall** and **`206.1 ms` max paint spike** during library thumbnail scrolling.
3. **1080p / 125% (`1536×824`) & 1440p Home Widget Clipping:** On `Home`, the right-hand `DashboardWidgetColumn` vertically clips the **Audio (`Mic volume`)** card at `1536×824` and slices the **Specs (`CPU`/`GPU`)** card across `1920×1040`, `2560×1392`, and `1094×939` with no visible scroll affordance.
4. **Compact-Window (`1536×824` / `1094×939`) Control Overflows & Overlap:** `Settings → Recording` buttons (`Choose recording screens...`, `Save exclusions`) overflow their container bounds (`Right=765 > ParentW=754`, `Bottom=41 > ParentH=32`), `CustomisationPage` footer `Reset customisation` clips (`Bottom=43 > ParentH=40`), `Clips` toolbar buttons overlap by 4 px horizontally, and `Home` `ArrangeHomeLayout` overlaps its `GlassLayout` container across all resolutions.
5. **Library Scaling Bottleneck & Accessibility Gaps:** Listing metadata for 5,000 tagged clips takes `1,094.6 ms` median (`46.6 MB` allocated per call), and 46 interactive controls across pages have click targets smaller than `24×20 px` (`17×16` icon buttons, `18×18` dial steppers, `19 px` tall `ModernNumberBox` inputs).

---

## 2. Category Scorecard (Out of 100)

| Category | Score | Justification & Evidence |
| :--- | :---: | :--- |
| **Functional Reliability** | **72 / 100** | Default 96/96 core buffer/error/session suite passed, Audio Studio discovery & storage relocation passed. However, `desktop-companion`, `nvenc-smoke`, `capture-cadence-60`, `welcome-startup-smoke`, `onboarding-smoke`, `customisation-smoke`, and `editor-smoke` failed under test execution. |
| **Visual Consistency** | **81 / 100** | Dark (`Breadify`) and Light (`Daylight`) palettes, typography (`Inter`), card surfaces (`#14171D`), and the redesigned `Indicator & Pets` split inspector are cohesive. Deducted for clipped bottom cards on `Home`, empty placeholder clip boxes, orphaned `Mode -> Off` sub-label in Settings, and duplicated `Include microphone` labels in `Settings → Audio`. |
| **Responsive Scaling** | **68 / 100** | `Customisation → Indicator & Pets` scales cleanly down to `1094×939`, but `Home` clips `Audio`/`Specs` widgets at `1536×824`, `1920×1040`, and `2560×1392`, `Settings` buttons overflow horizontally/vertically below `1920px`, `Customisation` footer clips `Reset customisation`, and `1440p` top tiles stretch excessively wide with unused horizontal whitespace. |
| **Animation Quality** | **76 / 100** | `ui-responsiveness-profile` showed tight `16.2 ms` p95 frame pacing on motion clocks and `8.1 ms` p95 scroll frame intervals, and quality icon clipping is resolved. Deducted because `CustomisationStudioChecks` failed tab-slide progression at 140 ms (`Customisation selection did not slide toward its next tab`) and scroll paints hit `206.1 ms` max. |
| **Performance & Optimisation** | **74 / 100** | Idle tray CPU (`0.72%` of 1 core, `57.5 MiB` working set) and replay saves (`401–643 ms`) are excellent. Deducted for `1,099.2 ms` max UI dispatch stall, `25.67 s` cold windowed settle time, GDI growth (`259 → 593` handles across navigation without reclamation), and `1,094.6 ms` / `46.6 MB` cost to list 5,000 clips. |
| **User Experience** | **78 / 100** | Clean single-window workflow, intuitive `Replay controls` strip, immediate save feedback, and high-clarity `Selected Mascot Spotlight`. Hurt by duplicated Audio settings labeling, narrow 110 px Settings sliders under wide 42% label columns, non-discoverable scrolling on `Home` right column / `Home layout` bottom card, and empty dotted placeholders in `Recent clips`. |
| **Accessibility** | **64 / 100** | Most Settings & Customisation switches expose `AccessibleName`, keyboard nudging works on `IndicatorPlacement`, and contrast in both Light/Dark themes is strong. Failed on **46 undersized click targets** (`17×16` home widget icons, `18×18` `-`/`+` dial buttons, `19 px` numeric inputs, `15×48` quality chevron) and **6 missing `AccessibleName` attributes** (`SegmentedControl` instances on `Indicator & Pets`). |
| **Production Readiness** | **65 / 100** | Core capture/muxing is resilient, but release is blocked until automated regressions (`DesktopCompanion`, `NvencSmoke` 30 FPS share cap, `CaptureCadence60`, `Welcome` splash race), `Home`/`Settings` clipping, and UI thread stalls are resolved. |

**Overall Weighted Readiness Score: 72.3 / 100 (Pre-Production / Remediation Required)**

---

## 3. Production Readiness Assessment

- **Can Ship Today?** **No.**
- **Critical/Major Gates Before Public Production Release:**
  1. Resolve all **5 automated runtime failures** (`BUG-001` through `BUG-005`).
  2. Eliminate **P1 UI clipping & control overlaps** on `Home`, `Settings → Recording`, `Clips`, and `Customisation` footer (`BUG-006` through `BUG-009`).
  3. Investigate **GDI object accumulation (`259 → 593`)** and the **`1.09 s` UI dispatch / `206 ms` paint spike** (`BUG-010`, `BUG-011`).
  4. Resolve **5,000-clip library enumeration quadratic/allocation bottleneck** (`BUG-012`) before power users build multi-hundred-gigabyte libraries.
  5. Remediate accessibility click-target sizes (`< 24 px`) and missing `AccessibleName` fields (`BUG-017`, `BUG-018`).

---

## 4. Complete Prioritised Bug Register

### P0 — Critical Failures

#### `BUG-001` | Desktop Companion Layered Window Hit-Test / Transparency Failure
- **Page / Component:** `Tray\DesktopCompanion.cs` (`DesktopCompanionChecks.cs:57-59`)
- **Severity:** **P0** (Fails `desktop-companion` smoke check; desktop overlay click-through/hit-testing broken)
- **Steps to Reproduce:** Run `BufferChecks desktop-companion`.
- **Expected:** Corner pixel `(1, 1)` passes click-through (`WindowFromPoint != window.Handle`), while sprite center (`sprite.X + Width/2, sprite.Y + Height/2`) hits `window.Handle`.
- **Actual:** Throws `System.InvalidOperationException: The layered window did not distinguish transparent space from the sprite.`
- **Evidence:** [02-desktop-companion.err.txt](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/logs/02-desktop-companion.err.txt)
- **Root Cause:** Layered bitmap alpha channel around `(1, 1)` or sprite center fails alpha hit-test threshold (`UpdateLayeredWindow` / `CreateParams`).
- **Recommended Fix:** Audit `Present()` bitmap alpha clearing and `_sprite` hit region bounds at initial show before pill expansion. **Complexity:** Medium.

#### `BUG-002` | 60 FPS Share Compression Bypassed 30 FPS Cap
- **Page / Component:** `Core\Encoding\Mp4Transcoder.cs:31-90` (`NvencSmoke.cs:46`)
- **Severity:** **P0** (Fails `nvenc-smoke`; Discord/share exports can exceed Discord size/FPS target expectations)
- **Steps to Reproduce:** Run `BufferChecks nvenc-smoke <dir>`.
- **Expected:** 60 FPS source compressed with default share preset re-encodes down to `<= 30 FPS` (`compressed.Reencoded == true`).
- **Actual:** Throws `System.IO.InvalidDataException: A 60 FPS source bypassed the 30 FPS share cap.`
- **Evidence:** [15-nvenc-smoke.err.txt](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/logs/15-nvenc-smoke.err.txt)
- **Root Cause:** `Mp4Transcoder.CompressAsync` defaults `maximumFrameRate = 60`, allowing 60 FPS clips to pass the rate check `(rate >> 32)/(uint)rate <= maximumFrameRate` without re-encoding.
- **Recommended Fix:** Explicitly enforce `30` FPS in Discord/share presets (or restore `maximumFrameRate = 30` when targeting share upload limits if intentional, or align `NvencSmoke`). **Complexity:** Low.

#### `BUG-003` | Capture Initialization Runs During Launch Welcome Animation
- **Page / Component:** `Tray\TrayApplicationContext.Launch.cs` / `Tray\RecorderWindow.cs` (`EdgeTabSmoke.cs:58`)
- **Severity:** **P0** (Causes startup contention & fails `welcome-startup-smoke`)
- **Steps to Reproduce:** Run `BufferChecks welcome-startup-smoke <dir>`.
- **Expected:** Capture / WGC initialization waits until welcome splash presentation completes (`capturedDuringWelcome == false`).
- **Actual:** Throws `System.IO.InvalidDataException: Capture initialization ran during the welcome animation.`
- **Evidence:** [19-welcome-startup-smoke.err.txt](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/logs/19-welcome-startup-smoke.err.txt)
- **Root Cause:** Extending prewarm/startup activity during launch splash overlaps with `FramePresented` while `_startupReady` / rolling capture initialisation triggers concurrently.
- **Recommended Fix:** Gate `TrayApplicationContext` capture startup strictly on `LaunchPresentation` completion, while keeping UI handle warming decoupled from DXGI/WGC capture start. **Complexity:** Medium.

#### `BUG-004` | 60 FPS Capture Cadence Drops Below Expected Threshold Under Synthetic Load
- **Page / Component:** Capture Pipeline (`CaptureCadenceChecks.cs:92`)
- **Severity:** **P0** (Core recording smoothness regression)
- **Steps to Reproduce:** Run `BufferChecks capture-cadence-60-smoke <dir>`.
- **Expected:** Recorded 60 FPS Balanced MP4 sustains `58.0–61.5` samples/sec with `maximumGapMs <= 100`.
- **Actual:** Throws `System.IO.InvalidDataException: Generated-motion recording did not maintain its expected 60 FPS cadence.`
- **Evidence:** [16-capture-cadence-60.err.txt](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/logs/16-capture-cadence-60.err.txt)
- **Root Cause:** Frame pool cadence on primary `240 Hz` / secondary `1080p` setup missed expected 60 FPS sample window or hit a frame gap > 100 ms.
- **Recommended Fix:** Profile `CaptureCadenceChecks` JSON output (`actualSamplesPerSecond`, `maximumGapMs`) and audit WGC frame pacing/timer coalescing on multi-display 240 Hz setups. **Complexity:** High.

#### `BUG-005` | Onboarding Welcome Dialog Throws Invalid Handle (`Win32Exception 6`)
- **Page / Component:** `Tray\WelcomeDialog.cs` (`DistributionChecks.cs:283`)
- **Severity:** **P0** (First-run onboarding crash risk)
- **Steps to Reproduce:** Run `BufferChecks onboarding-smoke <dir>`.
- **Expected:** Welcome setup dialog opens cleanly and runs tour.
- **Actual:** Throws `System.ComponentModel.Win32Exception (6): The handle is invalid.`
- **Evidence:** [18-onboarding-smoke.err.txt](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/logs/18-onboarding-smoke.err.txt)
- **Recommended Fix:** Inspect `WelcomeDialog` / `DistributionChecks.cs:283` for premature `Handle` / DWM / PInvoke call prior to handle creation or post-disposal. **Complexity:** Low–Medium.

---

### P1 — Major Functional, Performance, or Layout Defects

#### `BUG-006` | `Home` Widget Column Vertically Clips `Audio` & `Specs` Cards Across Primary & Scaled Resolutions
- **Affected Pages / Resolutions:** `Home` at `1920×1040` (Dark/Light), `1536×824` (125% scaling), `2560×1392` (1440p), and `1094×939`
- **Expected:** All visible right-column cards (`Breadclip stats`, `Audio`, `Specs`) fit comfortably or display a clear vertical scrollbar inside `DashboardWidgetColumn`.
- **Actual:** At `1536×824`, the `Mic volume` slider is sliced vertically in half by the bottom status bar. At `1920×1040` Dark/Light, `Audio`'s bottom microphone control clips at the edge. At `2560×1392` & `1094×939`, `Specs` (`CPU Ryzen 7 7800X3D` / `GPU RTX 4070 Ti`) is sliced horizontally across its text row with zero visible scroll indicator.
- **Evidence:** [home_1536x824_Dark.png](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/screenshots/home_1536x824_Dark.png), [home_1920x1040_Dark.png](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/screenshots/home_1920x1040_Dark.png), [home_2560x1392_Dark.png](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/screenshots/home_2560x1392_Dark.png)
- **Recommended Fix:** Compact vertical padding inside `Breadclip stats` / `Audio` cards or enable explicit scrollable viewport height calculation + visible custom scrollbar on `DashboardWidgetColumn`. **Complexity:** Medium.

#### `BUG-007` | `Settings → Recording` Action Buttons Overflow Bounds at `1536×824` & `1094×939`
- **Affected Page:** `Settings` Section 0 (`Capture setup` / `Gaming Mode`)
- **Actual Behaviour:** Automated geometry scanner flagged `OVERFLOW_X` (`Right=765 > ParentW=754`) and `OVERFLOW_Y` (`Bottom=41 > ParentH=32`) on `RoundedButton` instances inside the right column of `FormSection`.
- **Evidence:** [qa-geometry-metrics.json](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/qa-geometry-metrics.json)
- **Root Cause:** `FormSection.Rows` assigns column 1 `58%` width, which falls below button + container bounds when `UiScale` tightens at `<= 1536px` width while `RoundedButton` minimum height (`38px`) exceeds its compact `Row` height (`32px`).
- **Recommended Fix:** Make `FormSection` scale row heights dynamically from button `Height + Margin.Vertical` and wrap wide controls cleanly. **Complexity:** Low.

#### `BUG-008` | `Home` `ArrangeHomeLayout` Button Overlaps `GlassLayout` Container on Every Resolution
- **Affected Page:** `Home` (all 6 resolution/theme runs: `1920×1040`, `2560×1392`, `1536×824`, `1094×939` Dark & Light)
- **Actual Behaviour:** `OVERLAP` detected between `ArrangeHomeLayout` (`23×23` `RoundedButton`) and sibling `GlassLayout` (`Intersect={X=1671,Y=351,Width=26,Height=26}`).
- **Evidence:** [qa-geometry-metrics.json](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/qa-geometry-metrics.json)
- **Recommended Fix:** Position `ArrangeHomeLayout` inside its dedicated header slot rather than overlapping the sibling `GlassLayout` widget grid, and enlarge it to >= `28×28 px`. **Complexity:** Low.

#### `BUG-009` | `Customisation` Tab-Slide Motion Check Fails & Footer `Reset customisation` Overflows at `<= 1536px`
- **Affected Page:** `CustomisationPage` (`CustomisationStudioChecks.cs:179`, `_footer` at `1536×824` & `1094×939`)
- **Actual Behaviour:**
  1. `CustomisationStudioChecks` failed: `Customisation selection did not slide toward its next tab. Before {X=2,Y=0,Width=579,Height=62}, after {X=2,Y=0,Width=579,Height=62}` (indicator bar remained frozen at X=2 after 140 ms).
  2. In `_footer` at `1536×824` and `1094×939`, `ResetAppearance` reports `OVERFLOW_Y` (`Bottom=43 > ParentH=40`) because `_footer.Height = UiScale.Px(54, 40)` (`40px` - `5px` pad = `35px`) cannot contain a `38px` tall `RoundedButton`.
- **Evidence:** [20-customisation-smoke.err.txt](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/logs/20-customisation-smoke.err.txt), [qa-geometry-metrics.json](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/qa-geometry-metrics.json)
- **Recommended Fix:** Set `_reset.MinimumSize = Size.Empty` + explicit height `UiScale.Px(42, 32)` inside `_footer` (`Height = UiScale.Px(54, 44)`), and investigate why `NavigationSidebar` indicator animation did not advance within 140 ms under `CustomisationStudioChecks`. **Complexity:** Low–Medium.

#### `BUG-010` | `1.09 s` UI Dispatch Stall & `206 ms` Paint Spike During Library Scrolling
- **Component:** `ClipGallery` / `UiResponsivenessProfile`
- **Actual Behaviour:** `ui-responsiveness-profile` measured `uiDispatch.maxMs = 1,099.17 ms` and `maximumPaintMs = 206.13 ms` (64× slower than the `3.20 ms` average paint time).
- **Evidence:** `ui-responsiveness-profile` output (`Command exited with code 0`).
- **Recommended Fix:** Defer synchronous bitmap decoding/card rasterization (`TransitionSurface` creation) onto background thread workers or cap card raster creations to 1 per paint tick when scrolling rapidly. **Complexity:** Medium–High.

#### `BUG-011` | GDI Object & Working Set Growth Across Navigation (`259 → 593` GDI, `255.5 → 489.3 MB`)
- **Component:** `RecorderWindow` / `PreferencePages` / `ClipGallery`
- **Actual Behaviour:** Navigating across 38 page/resolution/theme states + opening `Edit Clip` + 30 rapid nav clicks caused working set to grow from `255.5 MB` (`259` GDI objects) to `489.3 MB` (`593` GDI objects) with no drop back after settling.
- **Evidence:** `QaAudit` summary telemetry (`artifacts/qa-audit-20261202/qa-geometry-metrics.json`).
- **Recommended Fix:** Dispose offscreen `ScrollFrame` / `TransitionSurface` / `_raster` bitmaps proactively on page leave (`Visible == false`) or theme change instead of holding every page's cached raster simultaneously. **Complexity:** Medium.

#### `BUG-012` | Slow Clip Enumeration & High Allocation on Large Libraries (`1,094.6 ms` / `46.6 MB` at 5,000 Clips)
- **Component:** `Core` Clip Metadata Indexing (`audit-library-buffer-profile`)
- **Actual Behaviour:** Enumerating 5,000 tagged clips takes `1,094.58 ms` median (`1,455.14 ms` max) and allocates `46,592,504` bytes (`44.4 MiB`) per pass; 1,000 clips takes `522.46 ms` (`9.3 MB`).
- **Evidence:** [13-audit-library-buffer-profile.out.txt](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/logs/13-audit-library-buffer-profile.out.txt)
- **Recommended Fix:** Maintain an incremental JSON/SQLite metadata index file per library folder invalidated by `FileSystemWatcher` / mtime instead of parsing thousands of sidecar/file entries on every refresh. **Complexity:** High.

#### `BUG-013` | `Edit Clip` Transition Fails Duration Validation in `editor-smoke` on Short Sample
- **Component:** `Core\Encoding\VideoEdit.cs:27` / `EditorSmoke`
- **Actual Behaviour:** `ArgumentException: Choose an end after the start, within the clip (at least 0.1 seconds).`
- **Evidence:** [21-editor-smoke.err.txt](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/logs/21-editor-smoke.err.txt)

---

### P2 — Noticeable Usability, Animation, or Visual Consistency Issues

#### `BUG-014` | `Clips` Page Toolbar Button Overlap at Compact Width (`1536×824` & `1094×939`)
- **Actual Behaviour:** Two adjacent `RoundedButton` controls overlap horizontally by `4 px` (`Intersect={X=1236,Y=0,Width=4,Height=38}`).
- **Evidence:** [qa-geometry-metrics.json](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/qa-geometry-metrics.json)

#### `BUG-015` | Duplicated Labels & Cramped Sliders in `Settings → Audio`
- **Actual Behaviour:** Look at [settings_sec1_1920x1040_Dark.png](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/screenshots/settings_sec1_1920x1040_Dark.png): `Include microphone` in column 0 sits beside an oversized card titled `"Include microphone in clips"` (redundant), while `Gameplay / other apps`, `My microphone`, and `Discord` sliders are compressed into `< 15%` width next to an oversized `42%` blank label column.
- **Recommended Fix:** Make `Include microphone` a full-row (`Full(...)`) switch row matching `Settings → Recording` / `Customisation` `BEHAVIOUR`, and widen audio sliders to use available right-column space cleanly. **Complexity:** Low.

#### `BUG-016` | Orphaned `"Off"` Sub-Label Below `Gaming Mode → Mode` in `Settings → Recording`
- **Actual Behaviour:** In [settings_sec0_1920x1040_Dark.png](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/screenshots/settings_sec0_1920x1040_Dark.png), the word `"Off"` floats unaligned directly underneath `"Mode"` in column 0 with large vertical dead space above `"Excluded games"`.
- **Complexity:** Low.

#### `BUG-017` | 46 Undersized Click Targets (`< 24×20 px`) Across `Home`, `Clips`, `Settings`, `Customisation`
- **Actual Behaviour:**
  - `DashboardStorage`, `DashboardChangeClipsFolder`, `PopOutPerformance`, `CopySystemSpecifications`: **`17×16` / `17×17 px`** (below minimum touch/mouse accessibility targets).
  - `ReplayLengthDecrease` / `ReplayLengthIncrease` (`-` / `+` on duration dial): **`18×18 px`**.
  - `RecordingResolutionValue` chevron: **`15×48 px`**.
  - `ModernNumberBox` inputs (`Settings → Audio`, `Indicator & Pets`, `Sounds`): **`100×19` / `110×19 px`**.
- **Evidence:** [qa-geometry-metrics.json](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/qa-geometry-metrics.json)
- **Recommended Fix:** Increase hitboxes/padding on header action icons (`>= 26×26`), dial `+`/`-` steppers (`>= 24×24`), quality chevron (`>= 24 px`), and `ModernNumberBox` height (`>= 26 px`). **Complexity:** Low–Medium.

#### `BUG-018` | Missing `AccessibleName` on `SegmentedControl` Widgets (`Customisation → Indicator & Pets`)
- **Actual Behaviour:** Automated accessibility audit flagged `MISSING_ACCESSIBLE_NAME` (`x6`) on `SegmentedControl` instances (`Idle | Run | Kick` / `S | M | L`) where neither `AccessibleName` nor `Text` was set (whereas `PetRosterCard` filter had `AccessibleName` set).
- **Evidence:** [qa-geometry-metrics.json](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/qa-geometry-metrics.json)
- **Recommended Fix:** Add `AccessibleName` to `SegmentedControl` constructor and set `"Pet size"` / `"Spotlight animation mode"` automatically. **Complexity:** Low.

#### `BUG-019` | `Customisation → Home layout` Clips `Arrange on Home` Button at `1920×1040` Bottom Fold
- **Evidence:** [custom_home_layout_1920x1040_Dark.png](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/screenshots/custom_home_layout_1920x1040_Dark.png) shows `Selected widget` bottom action cut slightly before scroll, with no visible scroll hint until hovered.

---

### P3 — Minor Imperfections & Polish

#### `BUG-020` | Excess Horizontal Dead Space Inside `1440p` Top `Replay controls` Cards & Empty `Recent clips` Placeholders
- **Evidence:** At `2560×1392` ([home_2560x1392_Dark.png](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/screenshots/home_2560x1392_Dark.png)), top strip cards stretch wide while internal text/illustrations remain tiny center clusters; when `< 6` clips exist, 5 blank bordered boxes create visual noise compared to hiding unused grid slots or showing a clean drop/empty hint.

#### `BUG-021` | Compact Footer (`1094×939`) Crowds Status Text Against Bottom-Right Settings Cog
- **Evidence:** [custom_indicator_pets_1094x939_Dark.png](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202/screenshots/custom_indicator_pets_1094x939_Dark.png) bottom status bar places `60 FPS · Balanced` tight against the raised Settings gear icon.

#### `BUG-022` | Cold Windowed Startup (`QaAudit`) & Splash Timing Trade-off
- **Evidence:** `QaAudit` cold show + clip scan + prewarm settled in `25.67 s` in a full fixture load (`12-audit-tray-idle-profile` headless core startup was `721.9 ms`), indicating heavy synchronous/UI-bound initialization on windowed first open (`WarmBeforeSplashRevealAsync` vs welcome check conflict in `BUG-003`).

---

## 5. Multi-Resolution Scaling Assessment (`1080p` vs `1440p` vs `125%` vs `Compact`)

| Viewport | Layout Behaviour | Key Findings |
| :--- | :--- | :--- |
| **`1920×1040` (`1080p @ 100%`)** | Overall strong typography & spacing on `Customisation`, `Settings`, `Clips`, `Help`, `Edit Clip`. | `Home` clips bottom of `Audio` card; `ArrangeHomeLayout` overlaps; `Settings → Audio` sliders cramped. |
| **`2560×1392` (`1440p @ 100%`)** | Spacious, ultra-crisp `Indicator & Pets` split inspector (`Indicator style` + `Colour palettes` both cleanly visible!). | `Home` slices `Specs` (`Ryzen 7` / `RTX 4070 Ti`) at bottom right; top strip cards stretch wide with sparse interiors. |
| **`1536×824` (`1080p @ 125%` simulated)** | Compact sidebar & cards scale smoothly on `Indicator & Pets` & `Clips`. | `Home` slices `Mic volume` slider in half & pushes `Specs` completely out of view; `Settings sec0` buttons overflow; `Clips` buttons overlap by 4 px; `Customisation` `Reset` clips footer by 3 px. |
| **`1094×939` (`Minimum Restored`)** | Sidebar auto-collapses nicely; `Indicator & Pets` split stays usable without horizontal overflow! | `Home` slices `Specs` vertically; `Settings sec0` buttons overflow; `Customisation` `Reset` clips footer; bottom status bar tightens near gear icon. |

---

## 6. Performance & Resource Benchmarks

| Benchmark / Profile | Measured Metric | Assessment |
| :--- | :--- | :--- |
| **Idle Tray Overhead** (`audit-tray-idle-profile`) | Startup `721.9 ms`; Idle CPU **`0.72%` of 1 core** (`109.4 ms` / `15.17 s`); **`57.5 MiB`** working set (`16.9 MiB` private, `63.8 MiB` peak) | **Excellent** (meets lightweight background goal) |
| **Instant Replay Save Latency** (`audit-replay-save-profile`) | 4 saves (10.2–12.8 s, 5.56–6.88 MB): **`643.0 ms`, `401.6 ms`, `407.0 ms`, `404.4 ms`** | **Excellent** (sub-half-second steady-state muxing) |
| **Motion Clock & Scroll Responsiveness** (`ui-responsiveness-profile`) | Animation p95 **`16.19 ms`** (max `16.71 ms`); Scroll p95 **`8.11 ms`** (max `78.92 ms`); Avg Paint `3.20 ms`, **Max Paint `206.13 ms`**, **Max Dispatch `1,099.17 ms`** | **Needs Fix** (average is great, tail spikes freeze UI for >1s) |
| **Clip Library Metadata Enumeration** (`audit-library-buffer-profile`) | 10 clips: `4.93 ms` / `94 KB`; 100 clips: `62.7 ms` / `935 KB`; 1,000 clips: `522.5 ms` / `9.3 MB`; **5,000 clips: `1,094.6 ms` (max `1,455 ms`) / `46.6 MB`** | **Needs Fix** (linear/heavy allocation bottleneck) |
| **Windowed Multi-Page / Multi-DPI Sweep** (`QaAudit`) | Cold full settle `25.67 s`; 30 rapid nav clicks: `7,718.5 ms` (`~257 ms/switch`); **Memory `255.5 → 489.3 MB`**, **GDI `259 → 593` objects** | **Needs Fix** (raster/GDI retention across pages & cold open delay) |

---

## 7. Functional Testing Coverage Matrix

| Area / Check | Mode / Scope | Status | Notes / Evidence |
| :--- | :--- | :---: | :--- |
| **Core Buffer, Audio & Fault Injection** | `BufferChecks` default suite (96 checks) | **Passed (96/96)** | `01-default-suite.out.txt` |
| **Gaming Mode Policy & Exclusions** | `gaming-mode-core` | **Passed** | `03-gaming-mode-core.out.txt` |
| **DPI & Resolution Geometry Core** | `scaling-core` | **Passed** | `04-scaling-core.out.txt` |
| **Home Customisation Transactions** | `home-customisation-core` | **Passed** | `05-home-customisation-core.out.txt` |
| **Taskbar Shell Identity** | `taskbar-identity` | **Passed** | `06-taskbar-identity.out.txt` |
| **Capture Border Access API** | `borderless-access-check` | **Passed** | `status: Allowed` (`07-borderless-access-check`) |
| **PCM Audio Levels & Clipping** | `audio-level-checks` | **Passed** | `08-audio-level-checks` |
| **Core Audio Endpoint Discovery** | `audio-studio-discovery` | **Passed** | 84 endpoints, 27 sessions (`09-audio-studio-discovery`) |
| **Corrupt Settings Auto-Recovery** | `audit-settings-recovery` | **Passed** | `10-audit-settings-recovery` |
| **Duration Dial Paint Sweep** | `duration-paint-smoke` | **Passed** | 720 paints around arc boundaries (`14-duration-paint-smoke`) |
| **Storage Relocation & Rollback** | `storage-location-smoke` | **Passed** | `17-storage-location-smoke` |
| **UI Responsiveness & Retargeting** | `ui-responsiveness-profile` | **Passed (with tail spikes)** | `1,099 ms` dispatch / `206 ms` paint tail |
| **Desktop Companion Layered Window** | `desktop-companion` | **Failed** | `DesktopCompanionChecks.cs:59` (`BUG-001`) |
| **NVENC Direct + 30 FPS Share Cap** | `nvenc-smoke` | **Failed** | `NvencSmoke.cs:46` (`BUG-002`) |
| **60 FPS Capture Cadence** | `capture-cadence-60-smoke` | **Failed** | `CaptureCadenceChecks.cs:92` (`BUG-004`) |
| **Welcome Splash Startup Sequencing** | `welcome-startup-smoke` | **Failed** | `EdgeTabSmoke.cs:58` (`BUG-003`) |
| **Onboarding Setup & Tour** | `onboarding-smoke` | **Failed** | `Win32Exception (6)` (`BUG-005`) |
| **Customisation UI & Tab Slide** | `customisation-smoke` | **Failed** | Tab slide stationary at 140 ms (`BUG-009`) |
| **Editor Trim Validation Smoke** | `editor-smoke` | **Failed (fixture)** | `VideoEdit.Validate` failed on 2s sample (`BUG-013`) |
| **Home / Clips / Settings / Customisation / Help UI** | `QaAudit` (38 captures across 4 resolutions × Dark/Light) | **Partially Verified** | Overflows (8), Overlaps (8), SmallTargets (46), MissingA11y (6) |
| **Live Sleep/Wake & Monitor Unplug** | Manual physical hardware unplug / OS sleep cycle | **Not Tested** | Requires manual physical intervention |
| **Physical OS 125% / 150% DPI Change** | Windows display scale factor toggle | **Partially Verified** | Tested via logical viewport scaling (`1536×824`) rather than live OS registry DPI change |

---

## 8. Prioritised Remediation Roadmap

1. **Sprint 1 — Blockers & Test Regressions (P0):**
   - Fix `Welcome` splash vs capture startup ordering (`BUG-003`) so capture waits cleanly for splash dismissal while keeping UI light.
   - Fix `DesktopCompanion` layered hit-test transparency mask (`BUG-001`).
   - Restore/align 30 FPS cap in share compression (`BUG-002`) and inspect `WelcomeDialog` handle lifecycle (`BUG-005`).
   - Investigate 60 FPS frame gap on `240 Hz` multi-display setup (`BUG-004`).
2. **Sprint 2 — Scaling, Clipping & UI Polish (P1/P2):**
   - Fix `Home` right-column vertical overflow & add clear scroll affordance (`BUG-006`, `BUG-008`).
   - Fix `Settings → Recording` button row bounds, `Gaming Mode -> Mode` orphaned label, and `Settings → Audio` slider/duplicate-label layout (`BUG-007`, `BUG-015`, `BUG-016`).
   - Fix `Customisation` footer `Reset` height clipping (`BUG-009`) and `Clips` compact button overlap (`BUG-014`).
   - Enlarge `< 24 px` icon/stepper/input hitboxes (`BUG-017`) and set missing `SegmentedControl.AccessibleName` (`BUG-018`).
3. **Sprint 3 — Performance & Memory Lifecycle (P1):**
   - Dispose offscreen raster caches (`ScrollFrame` / `TransitionSurface`) on page exit to stop GDI (`259 → 593`) and RAM (`255 → 489 MB`) growth (`BUG-011`).
   - Async-decode library thumbnails to remove `1,099 ms` UI dispatch / `206 ms` paint stalls (`BUG-010`) and add incremental metadata indexing for >1,000 clip libraries (`BUG-012`).

---

## 9. Remaining Testing Limitations

- **OS-Level Live DPI & Hardware Interrupts:** Live Windows Display Scale switching (`125%`/`150%` OS sign-out DPI), physical HDMI/DP hot-unplug mid-recording, S3/Modern Standby sleep/wake recovery, and real fullscreen AAA DirectX/Vulkan game frame-time overhead benchmarks remain outside automated non-destructive test harness reach and should be manually spot-checked on a test bench before final GA.
- **Note on Audit Tooling:** A minor stdout/exit-code bug in the PowerShell batch runner (`Start-Process` handle check) printed `FAIL()` headers on console summary lines for checks 01/03/04/05/06/07/08/09/10/11/12/13/14/17 even when their `.out.txt`/`.err.txt` logs recorded **`PASS` with empty stderr**; every status in Section 7 above was verified directly against each log's stdout and stderr contents.
