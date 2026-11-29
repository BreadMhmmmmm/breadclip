---
name: breadclip-quality-assurance
description: Bread Clip's visual, interaction, accessibility, resize/DPI, and hardware-compatibility QA checklist. Load before completing UI changes, before shipping a build, or when auditing regressions across pages and Windows configurations.
---

# Bread Clip Quality Assurance

Systematic verification standard for Bread Clip. Complements `impeccable` (`audit.native.md`, `critique-rubric.md`, `harden.md`) and `ui-ux-pro-max` (`pro-rules.md`) with Bread Clip's concrete pages, Windows desktop matrix, and automated verification commands.

## 1. Automated Verification Gates (Always Run After Code Changes)

From `C:\Users\ashas\Downloads\InstantReplay.Poc`:
1. **Release build (0 errors):**
   ```powershell
   .\tools\dotnet10\dotnet.exe build .\InstantReplay.sln -c Release --nologo -v q
   ```
2. **Default regression suite (all checks must pass; judge by `N/N checks passed`, as stderr JSON logs cause PowerShell exit code 1):**
   ```powershell
   .\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll
   ```
3. **Targeted opt-in smokes when touching that subsystem:**
   - Window / Alt+Tab / shell identity: `taskbar-identity`
   - Capture / cadence / high-refresh: `capture-cadence-60-smoke <dir>`, `capture-high-refresh-profile <dir>`, `high-refresh-probe <dir> 240 4`
   - Tray / audio / failures: `tray-smoke`, `audio-loopback-smoke`, `microphone-smoke <dir>`, `capture-failure-smoke`, `export-failure-smoke`
4. **Portable packaging & manifest verification (never overwrite shipped/rollback folders in place):**
   ```powershell
   .\Packaging\PublishPortable.ps1 -DotnetPath .\tools\dotnet10\dotnet.exe
   ```
   Confirm `PASS 508 release files, hashes, paths and private-data exclusions.`

## 2. Visual Consistency Audit (Every Page & Surface)

Inspect every affected surface for alignment, clipping, z-order overlap, contrast, and theme adherence:
- **Home:** Replay controls header (`On/Off` switch, `"Replay controls"` title, `Game Only`, shortcut, Apply), 4 tiles (`Display`, `Quality`, `Frame rate`, `Replay length`), Save Clip button, Saved Clips gallery (hover scale, `"New"` badge z-order, smooth scroll + scrollbar), System & Storage (folder-change icon, live stats pop-out), Specs, Audio card.
- **Pop-out windows:** Duplicate recording controls window (two-way sync with main app, main controls remain visible), Live Stats PiP, Latest Clip PiP.
- **Clips library:** Search, sort, All games filter reflow animation, selection mode, virtual scroll + live scrollbar, hover autoplay, Create Reel.
- **Editor:** Video preview + fullscreen, trim handles + live playhead tracking, visual/audio/SFX/speed/filter track toggles (pane pops out only after adding/selecting an item), undo/redo/reset, Export/Compress/Voice/Captions tabs.
- **Settings, Customisation, Storage, Help:** Smooth scrolling + live scrollbar across all tabs, all 13 themes + light/dark/High Contrast + mascots.
- **First-run Setup & Tour:** 1080p Balanced default, clean borderless summary dropdowns (no X button, click-off closes, fits without scrolling), tour speech bubble outline & mascot spacing.

## 3. Resizing, DPI Scaling & Resolutions

- Test compact/minimum window (`1060×760`), standard (`1360×920`), wide (`1920×1080`, `2560×1440`), and sidebar expanded vs collapsed — verify zero clipped text, zero overlapping controls, and no vertical card jumps during horizontal sidebar resize.
- Check `PerMonitorV2` DPI scaling (`100%`, `125%`, `150%`, `200%`) and portrait + landscape multi-monitor setups.

## 4. Animation Smoothness & Accessibility

- Verify smooth 1:1 tracking (trim drag, sliders, scrollbars, popups), clean mid-flight interruption/reversal, and consistent Home ↔ Clips fade.
- Verify **Reduced Motion** (`UiMotion.Enabled == false`) settles immediately with no stuck states.
- Verify **High Contrast** keeps readable borders/text/indicators.
- Verify **Keyboard & Screen Reader**: logical Tab order, Enter/Space/Escape/Arrow keys, `AccessibleName` & `AccessibleDescription` on all icon-only buttons and custom controls.
- Verify **Alt+Tab / Taskbar** displays `"Bread Clip"` alongside the logo.

## 5. Windows Hardware & Data-Safety Matrix

- Check compatibility assumptions across NVIDIA (direct NVENC 12.2+), AMD/Intel (hardware Media Foundation), integrated/hybrid laptops, multi-monitor, USB/Bluetooth audio endpoints, and Windows 11 22H2+ x64.
- Verify user data safety: existing `settings.json`, clip sidecars (`.mp4.breadclip.json`), saved clips, and rollback folders are never broken, overwritten, or deleted.
