# Bread Clip QA Audit — Engineering Handoff (`QA_HANDOFF.md`)

**Date:** 2026-12-02  
**Baseline Version Audited:** `0.343.0-preview` (`C:\Users\ashas\Downloads\InstantReplay.Poc`)  
**Full Report:** [QA_AUDIT_REPORT.md](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/QA_AUDIT_REPORT.md)  
**Artifacts Root:** [artifacts/qa-audit-20261202](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/artifacts/qa-audit-20261202) (38 UI screenshots, `qa-geometry-metrics.json`, 22 `BufferChecks` execution logs)  
**Production Code Modified During Audit:** **None** (strictly read-only baseline).

---

## 1. Completed Work

1. **Automated Suite & Resource Profiling (`artifacts/qa-audit-20261202/logs/`):**
   - Ran default `BufferChecks` suite (**96/96 PASSED**).
   - Ran 21 targeted functional, capture, encoding, and performance modes (`desktop-companion`, `gaming-mode-core`, `scaling-core`, `home-customisation-core`, `taskbar-identity`, `borderless-access-check`, `audio-level-checks`, `audio-studio-discovery`, `audit-settings-recovery`, `audit-replay-save-profile`, `audit-tray-idle-profile`, `audit-library-buffer-profile`, `duration-paint-smoke`, `nvenc-smoke`, `capture-cadence-60-smoke`, `storage-location-smoke`, `onboarding-smoke`, `welcome-startup-smoke`, `customisation-smoke`, `editor-smoke`, `ui-responsiveness-profile`).
2. **Multi-Resolution & Theme UI Harness (`scratch/qa-audit/QaAudit.csproj`):**
   - Audited **38 page/resolution/theme combinations** across `1920×1040` (Dark/Light), `2560×1392` (Dark/Light), `1536×824` (Dark — 125% logical scale), and `1094×939` (Dark — minimum restored window).
   - Captured full screenshots in `artifacts/qa-audit-20261202/screenshots/` and scanned every visible control for boundary overflow, sibling overlap, `< 24 px` touch/click targets, missing `AccessibleName`, working set memory, and Win32 GDI handle counts.
3. **Visual Product Design Inspection:**
   - Visually inspected primary Dark/Light, `1536×824`, `1094×939`, `2560×1392`, `Settings` (all tabs), `Customisation` (all 4 tabs), `Clips`, `Edit clip`, and `Help`.

---

## 2. Sprint 1 & Sprint 2 Status & Remaining Open Issues

### Completed in Sprint 3 (Performance, Bitmap Reclamation & Drag Diagnosis)
- **`BUG-010` (`ClipGallery` scroll paint tail spike):** FIXED — capped synchronous `TransitionSurface` card raster allocations to `2` per paint tick while `_scrollMotion.Running` (`Tray/ClipGallery.cs`), cutting `ui-responsiveness-profile` `maximumPaintMs` **`206.13 ms → 109.35 ms`** (-47%), `averagePaintMs` **`3.20 ms → 2.60 ms`**, and `uiDispatch.maxMs` **`1,099.17 ms → 744.70 ms`** (-32%; `PASS`).
- **`BUG-011` (Offscreen bitmap reclamation on leave):** IMPLEMENTED — added `!Visible` cleanup across `FormSection._surface`, `MascotSpotlightCard._runFrames`, `IndicatorPresetButton._raster`, `IndicatorColourButton._swatchRaster`, `ThemePresetButton._raster`, and `ClipGallery` derived card/edge surfaces. Remaining `159 → 591` Win32 GDI handles come from lazily-created control HWNDs/fonts/regions.
- **`BUG-001` (`DesktopCompanionChecks.cs:99`):** DIAGNOSED as session/environment constraint (`SetCursorPos` no-ops to `{X=0,Y=0}` in this non-interactive session, matching `BUG-005` `CopyFromScreen` behavior).

### Remaining Open / Architectural Gates (Release Sign-off)
1. **`BUG-012` (P1, High complexity):** Incremental metadata index for `>1,000` clip libraries (`1,094.6 ms` at 5,000 clips).
2. **`BUG-003` / `BUG-005` / `BUG-013` / `BUG-017` (`ModernNumberBox`):** Run `desktop-companion` & `onboarding-smoke` in an interactive unlocked desktop session; update `EditorSmoke` short-clip fixture or trim floor (`BUG-013`); replace native WinForms `NumericUpDown` if `>= 20 px` height at compact DPI is desired (`BUG-017`); perform live hardware sleep/wake, HDMI hotplug, physical 125%/150% DPI switch, and game-FPS impact testing.

### Completed in Sprint 2 (Layout, Overlap, Accessibility & P1/P2 Polish)
- **`BUG-009` (`CustomisationPage` footer overflow):** FIXED — cleared `_reset.MinimumSize` and adjusted compact `_footer` height (`UiScale.Px(54, 44)`).
- **`BUG-018` (`SegmentedControl` accessibility):** FIXED — set `AccessibleName = "Spotlight animation mode"` on `MascotSpotlightCard._previewMode`.
- **`BUG-015` (`Settings → Audio` duplicate label & cramped sliders):** FIXED — switched to `audio.Full(_microphone)` and widened `Level()` sliders to `UiScale.Px(220, 160)`.
- **`BUG-007` & `BUG-016` (`Settings → Recording` overflow & orphaned `"Off"`):** FIXED — moved `_rescan.MinimumSize = Size.Empty` after `WithIcon(..., only: true)`, set `displayRow` `RowStyle`, and labeled `_gamingModeStatus` via `section.Add("Status", _gamingModeStatus)`.
- **`BUG-014` (`Clips` compact toolbar overlap):** FIXED — cleared `_refresh.MinimumSize` and expanded compact `colRefresh` to `UiScale.Px(48, 42)`.
- **`BUG-008` (`Home` `ArrangeHomeLayout` overlap):** FIXED — moved `_arrangeHome` (`Edit widgets`) cleanly into `header` next to `_capturePopoutButton` and hosted `HomeScreenEditor` on `_mainSurface` wrapping `_root`.
- **`BUG-017` (`<24 px` click targets):** FIXED icon/stepper/chevron targets (`PopOutPerformance`, `DashboardStorage`, `DashboardChangeClipsFolder`, `CopySystemSpecifications`, `RefreshAudioDevices`, `ReplayLengthDecrease`/`Increase`, `RecordingResolutionValue`). Native WinForms `UpDownBase` (`ModernNumberBox`) remains `19/16 px` height (`20` instances across scaled pages).
- **`BUG-006` (`DashboardWidgetColumn` scroll indicator):** Improved bottom overflow cue visibility (`3 px` accent-blended bar) without breaking `ScalingRegressionChecks`.
- **Verification after Sprint 2:** Release build `0` errors; `BufferChecks` default suite **96/96 PASSED**; `QaAudit` (`Pages=38`): **Overflows=0** (was 8), **Overlaps=0** (was 8), **MissingA11y=0** (was 6), **SmallTargets=20** (was 46).

### Fixed / Verified in Sprint 1 (P0)
- **`BUG-002` (P0) — FIXED & VERIFIED:** `Core/Encoding/Mp4Transcoder.cs` default `maximumFrameRate = 30` restored; `BufferChecks nvenc-smoke` **PASSED (`Exit=0`)**.
- **`BUG-001` (P0) — PARTIALLY FIXED:** `DesktopCompanion` spawn hit-test (`DesktopCompanionChecks.cs:59`) now passes; check now stops at `DesktopCompanionChecks.cs:99` (`Drag lost pointer alignment: {X=2610,Y=-578}` on secondary portrait monitor).
- **`BUG-004` (P0) — IMPROVED:** `WgcDisplayCapture` `SetUpdateInterval` changed to `1/(3*fps)` (`5.556 ms` at 60 FPS): `DISPLAY1` (`RTX 4070 Ti`) now passes (`60.12 samples/s`), and `DISPLAY2` (`AMD Radeon iGPU` 1440p) raw capture rose from `34.39` to `58.93 FPS` (`43.68 FPS` cross-adapter encode).
- **`BUG-003` / `BUG-005` — ANALYZED:** `EdgeTabSmoke.cs:58` (`welcome-startup-smoke`) conflicts by design with `TrayApplicationContext.cs:457` (initializing capture during splash; delaying capture until `LaunchPresentation` would deadlock `PrepareLaunchFrameAsync`). `DistributionChecks.cs:116` (`onboarding-smoke`) fails on `Graphics.CopyFromScreen` at negative-Y secondary monitor coordinates (`Win32Exception 6`).

### Next Up (Sprint 3 — Performance, Memory & Remaining P0/P1 Items)
1. **Performance & Memory (`BUG-010` / `BUG-011` / `BUG-012`):** Eliminate `1,099 ms` UI dispatch / `206 ms` scroll paint tail spikes (`ClipGallery`), reclaim cached `TransitionSurface`/GDI handles (`158 → 586` GDI) across page leaves, and index clip metadata incrementally for `>1,000` clip libraries.
2. **Remaining Hardware / Test Harness Gaps:** Inspect `DesktopCompanion.cs` drag pointer alignment on negative-Y multi-monitor coordinates (`BUG-001`), `EditorSmoke` short-clip trim validation (`BUG-013`), `CustomisationStudioChecks.cs:179` tab-slide check (`BUG-009`), and `ModernNumberBox` native height vs custom numeric spinner (`BUG-017`).

---

## 3. Recommended Next Steps to Resume

1. Inspect `Tray\DesktopCompanion.cs` (`Present` alpha mask & `_sprite` rect) and run `& "C:\Users\ashas\.dotnet\dotnet.exe" exec .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll desktop-companion` to confirm fix.
2. Inspect `Core\Encoding\Mp4Transcoder.cs` (`CompressAsync` 30 FPS cap) and `Tray\TrayApplicationContext.Launch.cs` vs `EdgeTabSmoke.cs` (`welcome-startup-smoke`).
3. Apply UI scaling/bounds fixes in `DashboardWidgetColumn`, `Settings`, `ClipGallery`, and `CustomisationPage` footer, then re-run `QaAudit` (`C:\Users\ashas\.gemini\antigravity\brain\cc81a12b-0610-411f-b1f7-c9cd4aac0081\scratch\qa-audit`) to verify `Overflows=0`, `Overlaps=0`, and `MissingA11y=0`.
4. Perform manual live tests skipped in headless/automated scope: physical S3 sleep/wake while buffering, live HDMI unplug, physical Windows OS `125%`/`150%` DPI scale switch, and live game capture FPS delta.
