# Bread Clip Design System

## Product and authority

Bread Clip is a minimal, local-first Windows 11 gameplay capture app built with
.NET 10, WinForms and WPF interop. Its design should feel precise, calm,
keyboard-friendly and unmistakably Bread Clip. Keep gameplay and useful status
in focus; keep application chrome quiet. The existing Home and Clips designs
remain the product reference.

For native UI changes, this document and
.agents/skills/breadclip-design-system/SKILL.md take precedence over external
design references. Extend existing controls and tokens in Tray before adding
new primitives. The separate website uses its own design tokens.

## Visual foundations

### Colour and themes

The values below are the default dark palette in Tray/WindowTheme.cs. They are
reference values, not permission to hardcode colours into controls.

| Token | Default | Use |
| --- | --- | --- |
| Background | #0D0E10 | Main canvas |
| Shell | #101113 | Window and navigation shell |
| Surface | #16171A | Primary content surface |
| Raised | #1E1F23 | Raised controls and tiles |
| Input | #1A1B1F | Editable fields |
| HoverSurface | #1D1E22 | Hover feedback |
| Border | #28282C | Quiet separation |
| Text | #F7F7F8 | Primary text |
| Secondary | #A7A7B0 | Supporting text |
| Muted | #73737D | Low-priority metadata |
| Accent | #E2B36F | Bread Clip highlight and primary action |

Use semantic WindowTheme tokens for every control, including borders, hover,
selection and focus. AppearancePreferences and WindowTheme own custom colours,
contrast adjustments and theme-specific values. Preserve all 13 presets:
Breadify, OLED, Night toast, Espresso, Tidal, After hours, Blurple, Blurple
Night, Daylight, Canvas, Matcha, Porcelain and Rose milk. Test Follow Windows,
custom colours and Windows High Contrast. Keep the warm bread accent restrained;
do not add unrelated accent colours, gradients or glow.

### Type, spacing and shape

- Use UiFonts.Family for user-selected typography and Segoe Fluent Icons or
  existing Bread Clip artwork for interface icons.
- Page titles use the existing display heading. Section labels are 11–13 pt;
  controls and body copy 9–10 pt; metadata 8–9 pt in Secondary.
- Scale layout dimensions from DeviceDpi / 96. Keep 8–10% interior breathing
  room. Existing corner ranges are 12–22 px for cards, 6–10 px for buttons and
  inputs, and about 10 px for popups, before DPI scaling.
- Keep labels plain and short. Avoid stacked eyebrow labels, noisy uppercase
  text, decorative card grids and controls whose content is denser than their
  task requires.

## Component contracts

| Component | Design and interaction contract |
| --- | --- |
| Buttons | Prefer RoundedButton. Make primary, secondary and destructive intent clear. Respond on press without shifting layout. |
| Dropdowns | Prefer ModernComboBox or existing menu controls. Keep selection visible, keyboard-operable and anchored to its trigger. |
| Toggles | Prefer ModernCheckBox. Show the current state in text or shape, not colour alone. |
| Sliders | Prefer ModernSlider. Keep value, range and keyboard adjustment apparent. |
| Cards and widgets | Use SmoothPanel, SectionStack and existing dashboard tiles. Reserve borders for real grouping. |
| Tooltips and notices | Use brief, actionable copy; preserve accessible names and dismissible state where applicable. |
| Modals | Keep scope narrow, preserve focus, provide a clear close or cancel path and return focus to the opener. |
| Navigation | Extend NavigationSidebar. Keep route names and icons consistent; make collapsed state understandable. |
| Video previews | Keep media on black, preserve aspect ratio and input responsiveness while resizing. Stop hidden playback and poster work. |
| Recording controls | Preserve recording state, indicator geometry and shortcut feedback. Status must remain legible in every theme. |
| Settings | Group related controls under FormSection and SectionStack. Persist only through the existing validated preferences path. |
| Empty and loading states | State what is happening and the next useful action. Do not add fake data or decorative placeholders. |

Retain existing keyboard focus, tooltips, accessible names and keyboard
alternatives. Use the existing rounded controls, menus, panels and transition
compositor instead of duplicating them.

## Motion system

Use Tray/MotionTokens.cs and design/motion.md rather than scattering values.
The shared curve is cubic-bezier(.2, .8, .2, 1), with no bounce or overshoot.

| Token | Duration |
| --- | ---: |
| Press | 90 ms |
| Feedback | 160 ms |
| Inspector | 210 ms |
| Hover | 220 ms |
| Selection | 260 ms |
| Popup close / open | 270 / 360 ms |
| Disclosure | 300 ms |
| Sidebar | 370 ms |
| Route | 550 ms |
| Clip open / close | 520 / 560 ms |

Retarget interrupted layout motion from current bounds. Dragged items track the
pointer directly; input stays available while decorative motion is running.
Respect UiMotion.Enabled and settle immediately for reduced motion. Only animate
visible, changing UI; hidden or static indicators and previews should not keep
timers or render loops alive. Do not force the idle interface to render at the
display's maximum refresh rate.

## Responsive layout, accessibility and performance

Support windowed and maximized layouts at 1920×1080, 2560×1440 and 3840×2160,
including PerMonitorV2 scaling at common 100%, 125%, 150% and 200% settings.
Verify monitor moves, minimum window size, scroll reachability and text clipping.
Use DeviceDpi-aware layout rather than resolution-specific pixel assumptions.

All actions need keyboard access and visible focus. Preserve Windows High
Contrast, readable contrast, screen-reader names and reduced-motion behavior.
Never infer smoothness from a 60 FPS recording: use PresentMon for displayed
presentation intervals and report the measured display and refresh rate.
Keep idle CPU, GPU and memory use low; profile only the interaction or capture
path being changed.

## Reference principles

Use these for craft principles, not for Bread Clip branding or copied layouts:

- [Apple HIG: Motion](https://developer.apple.com/design/human-interface-guidelines/motion) and [Feedback](https://developer.apple.com/design/human-interface-guidelines/feedback): motion should clarify state and feedback, and remain considerate of accessibility.
- [Apple HIG: Design principles](https://developer.apple.com/design/human-interface-guidelines/design-principles): clear feedback and accessibility belong in the design from the start.
- [Linear UI refresh](https://linear.app/changelog/2026-03-12-ui-refresh): consistent headers and navigation help orientation; quieter sidebars let content lead.
- [Raycast Settings manual](https://manual.raycast.com/settings): grouped settings, adjustable interface size and keyboard shortcuts support compact desktop workflows.
- [WPF focus overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/focus-overview) and [accessibility best practices](https://learn.microsoft.com/en-us/dotnet/framework/ui-automation/accessibility-best-practices): keyboard navigation and automation names are baseline requirements.

Apply each principle only when it fits Bread Clip's existing native controls,
themes, interaction model and low-resource goals.
