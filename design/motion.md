# Bread Clip motion

Build 110 uses the attached 20-animation reference’s ease-out entrances / no-bounce guidance as one shared motion family: cubic-bezier(.2, .8, .2, 1), in MotionTokens.Ease. It reaches the destination directly with no overshoot.

- Current durations are in the table in `DESIGN.md` and `Tray/MotionTokens.cs`. This file no longer repeats them.
- Press feedback keeps a stationary hit target. Popups preserve native input and accessibility.
- The sidebar and inspector use a smooth start and stop (`InspectorEase`); the rest of the family eases out.
- Disclosures, timeline track reveals, style-grid reflow and recording-tab resizing reuse the shared family.

Only one navigation indicator is painted. Hover fills are suppressed while selection moves; rapid selection retargets from the current fractional bounds. Native controls retain keyboard focus, capture and accessible names. Reduced motion and high contrast settle directly. Scrolling keeps its existing velocity-preserving damped motion; scrubbing, measurement values and direct drag resizing remain direct. Existing decorative icon loops/glows keep their cyclic timing.

Proof: gameplay-validation/20261106-110-settings-game/motion-final.log (529 paint intervals; p95 13.5 ms, max 15.8 ms). These are UI paint callbacks, not game/rendered FPS.
