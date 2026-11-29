# Build 209 — recording dock reference QA

final result: passed

## Source and comparison
- Source visual truth: gameplay-validation/20261119-dock209-qa2/reference.png (supplied reference).
- Native implementation: gameplay-validation/20261119-dock209-qa2/home-reference.png.
- Full-view comparison: gameplay-validation/20261119-dock209-qa2/comparison-full.png.
- Focused comparison: gameplay-validation/20261119-dock209-qa2/comparison-dock.png.
- Both full captures: 1706 × 922 physical pixels, 96 DPI. Native client: 1690 × 883 plus Windows frame. No browser/CSS runtime; this is the existing Windows application.
- Focused reference crop: x234,y84,width1451,height272. Implementation dock: 1454 × 280; comparison normalizes the dock to 1451 × 272. Surrounding application is preserved, not cloned from the reference.
- State: Midnight; recording on; Balanced 1080p; pending 240 FPS; 2:00 duration. Fixture uses an isolated shortcut and actual connected monitor, not the reference's machine labels.

## Fidelity surfaces
- Typography: existing privately loaded Inter for headings, settings and buttons; large centered resolution/FPS. Segoe UI Bold for the dial's native tabular numerals, measured 1:00 and 8:00 equal width. Raster translation preserves glyph weight and clips changing numbers inside their fixed bounds.
- Layout: unified 24px-radius outer container, header with original 104×40 recording switch and original 38×40 Apply button, 20px inset, 12px gaps, equal 172px control cards and Save Clip. Approximate reference card ratios, centered values and dial; Save Clip is inside the container rather than an unrelated full-height column.
- Colors: existing graphite/light theme tokens and Bread Clip green. Restrained borders and gradients; no added assets, fake controls, glow or dependencies. Light theme verified separately in dock-light.png.
- Assets: reused the application's existing video, film/frame-rate, history, monitor, save and confirmation icon system. No screenshot raster is shipped as UI. Gallery/media, sidebar, storage, Specs, audio and footer remain native and unchanged. Exact SF typography and layered mockup icon artwork are represented by the existing native font/icon system.
- Content: existing presets and recording values remain authoritative. Estimate uses the same actual bitrate calculation as the encoder. Dial's progress represents supported duration stops; its angle is not copied from the static mock's arbitrary arc.

## Comparison history
1. Initial capture (20261119-dock209-a): [P2] active border too bright; FPS value slightly oversized/too high; initial card proportions and Save Clip text needed adjustment. Camera title icon and monitor affordance needed alignment with the source.
2. Revised capture (20261119-dock209-b and 20261119-dock209-final): moved FPS content down, adjusted card ratios, added camera/monitor icons and restrained Save gradient. Motion tests found redundant refreshes overwriting the exposed direction state; unchanged time values now retain the direction. Text animation itself is retargeted from the visible raster.
3. Final capture (20261119-dock209-qa2): removed the active perimeter animation/glow in favor of a subtle state border; removed its idle timer. Reduced FPS font to 20pt and enlarged Save text to 14pt. Verified tabular Segoe UI dial numerals, clipped sliding text and monotonic synchronized arc/indicator samples. Opened and compared full and focused reference/implementation images together. No actionable P0/P1/P2 findings remain for the requested dock.

## Functional proof
- Native recording-dock check passed: previous/next buttons and disabled boundaries, every fixed duration, Custom dropdown anchored to the dial, actual Custom commit (95 seconds), one second/hour/24-hour formatting, Home key, pointer dragging, rapid alternating inputs, increasing/decreasing text direction, monotonic sweep samples, FPS-dependent estimate, pending quality/FPS preservation.
- Real isolated recording stayed active while duration controls changed. No user recorder was stopped. Native captures include dock-reference.png, dial-motion-00 through 11.png, dial-motion-contact.png and dial-motion.gif.
- Responsive captures: dock-1094.png, dock-900.png, dock-1690.png; controls remain inside bounds. Light capture: dock-light.png. Current application minimum window constraints remain authoritative.
- Clean build, zero warnings/errors. All 84 regressions passed (gameplay-validation/20261119-dock209-regressions.log).
- Reduced motion follows the existing UiMotion OS setting; no global user accessibility setting was changed to force a test. No claim of exhaustive every-game/GPU performance testing.

## Checklist
- [x] Preserve recording engine, persistence, hotkey, toggle and confirmation ownership.
- [x] Match the dock's reference structure and visual hierarchy.
- [x] Replace duration slider with an interactive native dial.
- [x] Verify actual recording, estimates, keyboard, pointer, custom duration and motion.
- [x] Compare dark/light and narrow/wide native renders.

## Follow-up polish
- P3: Exact macOS/SF font rendering and the reference's decorative layered frame-rate icon are not imported; existing Windows-native typography/icon assets are retained.
