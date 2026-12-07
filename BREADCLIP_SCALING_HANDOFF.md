# Bread Clip Scaling Handoff

Updated 2026-11-30 (by Antigravity alongside Codex's active `feature/audio-studio` work). Source root: `C:\Users\ashas\Downloads\InstantReplay.Poc`.

## Follow-up: Extending `UiScale` to Clips, Settings, Customisation, Help, Storage & Editor (2026-11-30)

- **Scope:** Extended `UiScale` across non-Home application surfaces while leaving the approved Home page (`DashboardView*.cs`, `SystemSpecsCard.cs`, `AudioDevicesCard.cs`, `RecordingToolbar*`) and all Codex `feature/audio-studio` files (`Core/Audio/*`, `docs/audio-studio/*`, `Verification/AudioStudio*`, `Verification/Program.cs`, `HANDOFF.md`) untouched.
- **Root causes fixed:**
  - `PreferencePages`, `FormSection`, `SectionStack`, and `SectionHeading` used fixed heights, paddings, margins, and unscaled `new Font(UiFonts.Family, 12, FontStyle.Bold)` headings (and `FormSection.Dispose()` disposed `_heading` — replaced with cached `UiScale.Font(...)` without disposal).
  - `RoundedButton` `StackedIcon` layout (`Tray/WindowTheme.cs`) hardcoded 28px icon + 54px vertical stack height, which clipped tab labels when Settings/Customisation navigation height scaled below 70px at 1080p.
  - `ThemePresetPicker` / `ThemePresetButton` and `HomeLayoutDiagram` (`Tray/CustomisationPreviews.cs`) used `DeviceDpi / 96f` instead of `UiScale.LayoutScale` / `UiScale.Px` / `UiScale.Font`, leaving atmosphere/mascot tiles oversized at 1920×1080.
  - `SearchField`, Clips library toolbar (`_libraryToolbar`), Settings/Customisation footers, Help/Storage pages, `TimelineControlsBar` lane pills, and Editor header buttons (`_compressHeader`, `_quickShare`, `_saveEditedHeader`) lacked `UiScale` synchronization inside `RecorderWindow.Dashboard.cs:LayoutShell`. On 1920×1080 (`UiScale.FontScale` 0.85 accessibility floor vs `0.771` width scale), `"Share to Discord"`, `"Speed"`, and `"Filters"` needed font-measured minimum widths to prevent ellipsis truncation.
  - `WaveformTimeline.MinimumContentHeight` reserved only 8px below `AudioTop` when `_tracks.Count == 0`, clipping `"This clip has no audio track"` vertically below the filmstrip at both 1080p and 1440p; added a 28px `NoAudioReserve` only when no tracks exist.
  - Light-mode and theme/typeface switching (`Breadify` Bahnschrift -> `Light` Inter): `TrayApplicationContext.SetAppearance` fires `AppearanceChanged` before `WindowTheme.Configure`, and `GlassLabel` / `RoundedButton` measured `NoPadding` GDI text without keying on `WindowTheme.Light` or triggering `LayoutShell` after `WindowTheme.Configure`. Added `RecorderWindow.RefreshScaledThemeLayout()` inside `WindowTheme.Configure`, included `WindowTheme.Light` in `scaleKey` and `GlassLabel._measureKey`, and aligned `Light`-mode measurement with GDI+ `DrawString` / `UiFonts.Present(Font)`.
- **Files edited:**
  - `Tray/WorkspaceControls.cs`
  - `Tray/PreferencePages.cs`
  - `Tray/WindowTheme.cs`
  - `Tray/WindowTheme.Palette.cs`
  - `Tray/CustomisationPreviews.cs`
  - `Tray/CustomisationPage.Studio.cs`
  - `Tray/SearchField.cs`
  - `Tray/TimelineWorkspace.cs`
  - `Tray/WaveformTimeline.cs`
  - `Tray/RecorderWindow.cs`
  - `Tray/RecorderWindow.Dashboard.cs`
  - `Tray/RecorderWindow.Customisation.cs`
- **Verification (isolated build at `artifacts/scaling-verify-bin` to avoid locking Codex's active `Verification\bin\Release` PID 17620 process):**
  - Release build (`BufferChecks.csproj`): **0 errors**, 70 warnings.
  - `scaling-core`: **exit 0**.
  - `scaling-visual-proof` (`1920×1080` and `2560×1440` simulated viewports at 96 DPI + `960×700` / `1094×939` compact viewports): **exit 0**. Visually inspected 1080p and 1440p captures across Home, Clips, Settings, Customisation, Help, Storage, and Editor (with no remaining truncation or clipping).
  - `customisation-smoke`: passed Dark + Light Customisation studio/theme/Home captures (visually verified `"Customisation"`, `"Recenter indicator"`, and all wrapped notes unclipped in `customisation-light.png` and `home-light.png`) before failing on the pre-existing stale `CustomisationChecks.cs:112` `"MoveClips"` assertion removed in `0.307.0`.
  - Limitation: physical `1920×1080` monitor check and live visual review with the user remain to be done next.

## Follow-up: Audio widget font-handle crash (0.288.0-preview)

- Evidence: a friend’s 0.286.0 build threw `System.ArgumentException: Parameter is not valid` from `Font.ToHfont()` while `AudioDevicesCard.SetDensity` assigned a font during dashboard resize/layout.
- Fix: validate the native GDI font handle before assigning density-scaled Audio widget fonts; fall back through Segoe UI, the Windows message font, and generic sans-serif. Log fallback use. Added valid/disposed-font regression checks.
- Proof: Release build succeeded (0 errors; existing warnings only), `BufferChecks` passed **92/92**, and the isolated scaling visual proof exited successfully with 59 artifacts.
- Portable preview package: `C:\Users\ashas\Downloads\Bread Clip 0.288.0-preview-font-fix\BreadClip-win-x64.zip`; verifier passed **508 files, hashes, paths and private-data exclusions**. ZIP SHA-256: `6F444DCC184F30770B0C75AAAA7865B59ED7D3A5610FCC53B5EBFA482DD63D1F`.
- Published as GitHub prerelease `v0.288.0-preview` with the ZIP, checksum and release metadata. The local source checkout has no `.git`, so GitHub created the tag from `main` at `9e66e18`; that source snapshot does not include this local patch. The distributed ZIP is the verified patched binary, but source and binary are not yet aligned in the repository.
- The friend’s physical PC has not been retested; the exception is handled defensively, but the particular font/device combination that triggered it is not yet reproduced locally.

## Follow-up: 1080p text and motion (0.287.0-preview)

- Root cause confirmed in Toaster: widget density already reduced text for 1080p, then material styling reduced Specs values by another 25%, Audio device labels by 20%, and the idle game title by 25%. The compounded reduction made text too small within the scaled panels.
- Kept the approved Toaster reductions at the 1440p reference size and added readable minimum sizes when 1080p density would compound them. Widget geometry, colors, and theme styling stay unchanged.
- Removed synchronous `Update()` calls from sidebar selection, page-transition cover frames, and window-move paths; repainting now uses the existing invalidation/buffered paint flow.
- Proof: isolated visual matrix and `BufferChecks` 92/92 passed. Final Home sidebar responsive proof passed at 1920×1080 and 2560×1440. At 1080p expand/collapse presented 25/23 frames with max gaps 17.3/18.0 ms; at 1440p 22/22 frames with max gaps 17.2/18.0 ms.
- The route-motion harness exercised Home/Clips/Settings/Help and clip opening, then failed its editor-return focus/cache assertion. Recorded as a failed focused run, not a full pass. Physical monitor/DPI and heavy-game UI pacing remain unverified.
- Artifacts: `artifacts/scaling-1080-typography-final3/`, `artifacts/home-sidebar-responsive-proof-final/`, `artifacts/nav-transition-1080-proof-final2/`.
- Clean local test build: `C:\Users\ashas\Downloads\Bread Clip 0.287.0-preview-final\Bread Clip.exe` (508-file portable manifest verified; not published).

## Objective and constraints

Finish resolution-independent scaling without redesigning the approved Home page. Fix the Specs and microphone widgets at 1920×1080/100%; extend and verify the existing shared density system at 1080p and 1440p across primary pages. Preserve themes, neumorphic depth, animation behavior, settings, controls, recording quality, and low idle overhead. Use isolated profiles and generated/test media; do not modify the portable installation or user data.

## Repository state

- Source: `C:\Users\ashas\Downloads\InstantReplay.Poc`.
- `.git` is absent; branch/status cannot be reported. Do not run destructive Git operations.
- Prior task changes are present: 960×700 minimum, compact editor header row, and work-area fitting for Compression/replay pop-out. Preserve them.
- Last recorded Release build: 0 errors, 68 warnings. Last default suite: 91/91 passed. A focused share-form check did not reach the dialog because the supplied clip failed the test's 1080p selection assertion; this remains unverified, not a product failure diagnosis.
- Prior responsive visual artifacts: `artifacts/responsive-layout/after-minfix`. They include 1920×1080 but no 2560×1400 full-page matrix.

## Existing scaling architecture

- `Tray/UiScale.cs`: one `UiScale` source of truth; PerMonitorV2-aware logical viewport, `Scale`, `FontScale`, `DpiScale`, `LayoutScale`, shared `Px`/`Font`/`DensityFont`/`Radius` tokens. Reference is 2560×1400 client pixels at 100% DPI.
- `Tray/RecorderWindow.Dashboard.cs:LayoutShell`: updates `UiScale` on shell resize and applies shared shell/sidebar tokens.
- `Tray/HomeLayoutPlan.cs`: owns Home widget columns, density-by-width, and card bounds.
- `Tray/DashboardView.Customisation.cs:LayoutWidgetColumn`: computes actual available Home dimensions and applies a common density to System, Specs, and Audio; content sizes are then applied to widgets.
- `Tray/SystemSpecsCard.cs`: density-aware font, pill grid, display chips and neumorphic painting. Main methods: `SetDensity`, `ComputePillGrid`, `HeightForWidth`, `OnLayout`, `OnPaint`.
- `Tray/AudioDevicesCard.cs`: density-aware fonts and inline/non-inline layouts. Main methods: `SetDensity`, `OnLayout`, `PaintSurface`.
- Other shared UI areas use a mixture of `UiScale` tokens and existing native layout primitives. Do not add a parallel scaling mechanism or apply global transforms.
- Design/QA instructions: `.agents/skills/breadclip-design-system/SKILL.md` and `.agents/skills/breadclip-quality-assurance/SKILL.md`.

## Current findings

- Confirmed defect: `ModernComboBox` fixed every dropdown row at 32 px and the default popup at 280 px while the shared layout density scales down at 1080p. The shared control now scales these values using `UiScale` and retains 32/280 px at the 1440p reference viewport.
- At the 1920×1080 runtime viewport, the microphone dropdown measured 24/210 px; at 2560×1440 it measured 32/280 px. Its selected long device label stayed on one line and within the control in the current fixture. Synthetic extra-long names were not tested.
- `SystemSpecsCard` and `AudioDevicesCard` visible child bounds are asserted inside each card at both target viewports. Captures show the approved Home composition intact and no visible overlap or clipping in Specs/Audio.
- Full target-size captures now cover Home, Clips, Settings, Customisation, Storage, Help, and sample-backed Editor at 1920×1080 and 2560×1440. Review artifacts: `artifacts/scaling-final-20261126-proof/`.
- Viewports were exercised in a live WinForms runtime and captured with `DrawToBitmap` at 96 DPI; viewport sizes were simulated. Physical monitor/DPI transitions were not tested. Onboarding, modal, open-dropdown, alternate-theme, and synthetic long-name visual captures remain outstanding.
- Do not change working Home dock, saved clips, sidebar or transitions without rendered evidence. The two target widgets showed no remaining layout defect in the inspected captures.

## Checklist

- [x] Read project handoff and authoritative Bread Clip design/QA instructions.
- [x] Record prior repository, scaling architecture, constraints, and last known test results.
- [x] Capture Home at 1920×1080 and 2560×1440; preserve the approved overall layout.
- [x] Inspect Specs/Audio bounds and visible controls at both sizes; no clipping or overlap found.
- [x] Scale shared dropdown row/popup dimensions through `UiScale` while preserving 1440p reference dimensions.
- [x] Capture Home, Clips, Settings, Customisation, Storage, Help and fixture-backed Editor at both target viewports.
- [x] Add proof assertions for visible Specs/Audio child containment and microphone dropdown row/popup dimensions.
- [x] Inspect all 14 target captures; no confirmed layout regressions. Existing Customisation/Help scrollbars are expected for content extending past the viewport.
- [x] Release build: 0 errors (68 warnings in full build; 2 in final incremental build).
- [x] Default `BufferChecks`: 91/91 passed. Scaling visual proof exited 0.
- [x] Update `HANDOFF.md` and this handoff with evidence and limitations.
- [ ] Verify synthetic very long hardware/device names, alternate light-theme captures, onboarding/modal states, and open dropdown states.
- [ ] Perform physical monitor/DPI and non-maximized window tests; current 1080p/1440p viewport sizes were simulated at runtime DPI 96.

## Validation commands

```powershell
.\tools\dotnet10\dotnet.exe build .\InstantReplay.sln -c Release --no-restore
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll
```

The existing visual entry point is `scaling-visual-proof <output-dir> <sample.mp4>`; inspect its generated images rather than treating compilation as visual proof. Final captures: `artifacts/scaling-final-20261126-proof/`. DPI values computed by tests are simulated; distinguish them from real monitor/DPI validation. Record any focused test failure and whether it occurred before or after exercising modified UI.

## Exact next steps

1. Continue only if broader certification is requested: extend visual proof to onboarding/dialogs, light theme, open popup menus and long synthetic hardware/device names.
2. Run 125%/150% physical monitor moves, mixed-DPI changes and windowed/Snap layouts; record actual device DPI and inspect captures.
3. Keep the existing screenshots and 91/91 check results as the baseline. Avoid repeating the full app audit or changing Home without new defect evidence.
