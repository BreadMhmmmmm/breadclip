---
name: breadclip-design-system
description: Bread Clip's authoritative native Windows 11 desktop design system. Load for any UI, layout, visual, theme, mascot, typography, spacing, border, or animation task in Bread Clip. Takes precedence over all third-party design skills.
---

# Bread Clip Design System

Authoritative design contract for **Bread Clip** (`.NET 10`, WinForms + WPF interop, PerMonitorV2 DPI). When third-party skills (`apple-design`, `emil-design-eng`, `frontend-design`, `impeccable`, `ui-ux-pro-max`) are also loaded, their *principles* apply, while **this skill governs every platform, surface, theme, and token decision**. Ignore web/CSS/React/Mica examples and canned greeting prompts from third-party skills.

## 1. Aesthetic Direction — Apple-Inspired Native Desktop Minimalism

- **Quiet precision:** Solid, calm surfaces with crisp hierarchy. Let gameplay video, waveforms, and active status lead; chrome recedes.
- **No glass/acrylic/Mica:** `WindowTheme.DarkTitleBar` explicitly disables Mica/acrylic (`backdrop = 1`). Never introduce live blur or translucent desktop backdrops.
- **No generic AI-slop patterns:** Avoid decorative gradients, arbitrary glowing cards, eyebrow-tag spam, uppercase label noise, rainbow accents, or emoji used as UI icons. Use `Segoe Fluent Icons` or custom antialiased vector artwork in `AppIcons.cs` / `AppBrand.cs`.
- **Direct manipulation & tactile craft:** Respond immediately on pointer-down (`PressMotion`, `MotionTokens.PressScale = 0.985`), keep hit targets stationary during press, and track drags 1:1.

## 2. Colour Themes & Mascots (Mandatory Compatibility)

Never hardcode hex colours or assume dark mode. Every control MUST derive colours from `WindowTheme` semantic tokens (`Background`, `Shell`, `Surface`, `Raised`, `HoverSurface`, `Input`, `Border`, `BorderHover`, `Text`, `Secondary`, `Muted`, `Accent`, `AccentHover`, `AccentSurface`, `AccentSelected`, `AccentForeground`, `RecordingActive`, `MediaBackground`, `Timeline*`) and respect `SystemInformation.HighContrast`.

Must look intentional and pass contrast across **all 13 built-in theme presets** (`Tray/AppearancePresets.cs`), custom user accent/background overrides, Follow Windows, and High Contrast:
- **Dark:** `Breadify`, `OLED`, `Night toast`, `Espresso`, `Tidal`, `After hours`, `Blurple`, `Blurple Night`
- **Light:** `Daylight`, `Canvas`, `Matcha`, `Porcelain`, `Rose milk`

**Mascots (`Tray/AppBrand.cs`):** Preserve full support for `Follow theme`, `Original`, and per-theme mascot sprites (`theme-mascots.png`, `blurple-mascots.png`, `theme-breads-uhd.png`). Keep the bread mascot confined to intentional brand moments (app branding, quality tiles, launch splash, tour callout, compression progress, share signature) — never scatter it decoratively.

## 3. Typography, Spacing & Component Hierarchy

- **Font system:** Use `UiFonts.Family` (user-selectable in Customisation) and `Segoe Fluent Icons` for glyphs. Keep scale clear and restrained:
  - Page titles: bold display heading (`_landingHeadingFont`)
  - Section/tile titles: bold 11–13 pt (`_tileLabel`, `_heading`)
  - Body & controls: 9–10 pt regular/bold; metadata/captions: 8–9 pt `WindowTheme.Secondary`
- **Spacing & geometry:**
  - Consistent rounded corners (`WindowTheme.Round`): cards `12–22 px`, buttons/inputs `6–10 px`, popups `10 px` (DPI-scaled via `DeviceDpi / 96f`).
  - Keep generous interior breathing room inside tiles/cards (8–10% inset so labels, sliders, and rings never hug borders).
  - Home dashboard (`HomeLayoutPlan.Studio` + `RecordingToolbar`): replay controls stay cleanly left of the System & Storage vertical divider; left/right columns share balanced top alignment and vertical fill.
- **Component reuse:** Prefer existing Bread Clip primitives before creating new ones: `RoundedButton`, `ModernComboBox`, `ModernSlider`, `ModernCheckBox`, `CaptureOptionsDropdown`, `SmoothPanel`, `FloatingScrollSurface`, `NavigationSidebar`, `SectionStack`, `FormSection`, `EditorToolGroup`, `SlidingValueLabel`.

## 4. Motion System (`Tray/MotionTokens.cs` & `design/motion.md`)

- **Shared curve:** `MotionTokens.Ease` (`cubic-bezier(.2, .8, .2, 1)`) — decisive ease-out with **zero bounce/overshoot**.
- **Canonical durations:** Press `90 ms`, Feedback `160 ms`, Inspector `210 ms`, Hover `220 ms`, Selection `260 ms`, Popup close `270 ms` / open `360 ms`, Disclosure `300 ms`, Sidebar `370 ms`, Route `550 ms`, Clip open `520 ms` / close `560 ms`.
- **Interruptibility & scrolling:** Retarget mid-flight from current fractional bounds; all scrollable surfaces use `SmoothPanel` / `ScrollMotion` (`highRefresh: true`) with live `FloatingScrollSurface` thumb updates (matching `ClipGallery`).
- **Accessibility:** Respect `UiMotion.Enabled` (reduced motion settles immediately) and `SystemInformation.HighContrast`.
