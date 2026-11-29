# Interactive Home customisation — 0.306.0-preview

## Original behaviour and preserved invariants

Before this change, Replay controls occupied a separate, fixed shell row above Home. The default Studio renderer put System & Storage, Audio and Specs in the right column, even though old default JSON listed Audio before System. The existing Home editor used whole-card handles, immediately saved each drop/hide, and disabled Saved clips while editing. Non-default layouts used the generic card grid. Original source is retained under `gameplay-validation/20261127-home-customisation/source-before/`.

Capture state, recording preferences, output quality, hotkeys, clips, sidecars, video players and their HWNDs must survive layout operations. Home changes use appearance settings only and never call capture reconfiguration. The default rendered layout is retained. Known old default order is migrated to its actual displayed order so changing a size does not unexpectedly swap Audio and System.

## Shipped interaction

- Home's pencil button opens Customise Home. Right-click blank Home chrome or hold a section header for 550 ms to enter. Playback controls, sliders and recording buttons do not initiate editing.
- Drag Replay controls between top/bottom zones; drag the widget panel or Saved clips between left/right zones. Saved clips occupies the remaining space. All four arrangements are supported.
- Destinations are previewed while dragging. Pickup has a restrained lift; release settles over 330 ms, using the existing non-bouncing motion curve. Invalid drops return to the drag's starting layout. Rapid changes retarget from currently presented bounds.
- Individual widget grips reorder widgets. Click/right-click a grip (keyboard: Enter, Menu or Shift+F10) for order and Compact/Standard/Large sizes. × hides the widget. Add widgets opens a searchable, themed gallery with existing card snapshots or explicitly representative previews, size choices and Added states.
- Reset restores the default Home arrangement. Done atomically saves it. Escape/Cancel restores the pre-edit Home fields while retaining any independently changed theme/preferences. Failed saves retain the draft and use the existing error UI.
- Grips provide restrained wiggle feedback; functional controls keep stationary hit targets. Their existing playback/recording behaviour remains available outside an active drag/settle.
- Closing/hiding/minimizing or leaving Home cancels an unfinished edit. Narrow windows use a stacked, scrollable fallback without overwriting the preferred panel side.

## Ownership, persistence and resources

`HomeScreenEditor` owns the draft, native drag surface, handles and edit-only motion. `HomeLayoutSession` owns rollback and Home-only merges. `HomeWidgetRegistry` defines names, supported sizes, dimensions and data requirements. Existing controls are registered once in DashboardView; the layout engine consumes registry entries. Adding a widget requires a registry entry and existing-control registration, not a new layout algorithm.

The existing appearance file retains `Home` with widget order/visibility/size and adds versioned `HomeScreen` section positions. Unknown layout versions, null layout data, invalid sizes and missing section entries fall back safely. Existing mic, storage and recording preferences retain their own persistence. No new settings file or capture schema is introduced.

Motion reuses `UiMotion`, `UiFrameClock`, `UiTransition.Snapshot` and `TransitionSurface.Draw`. Snapshot images are captured at layout destinations, not per animation frame; native blits reuse their DIBs. Clip card and poster geometry is interpolated separately, preserving the poster crop/aspect and cached player state. Edit controls are excluded from snapshots. Widget rendering is clipped to the interpolated viewport. Handles follow scroll positions. Snapshots and gallery bitmaps are disposed on completion/cancel/close. Hidden System widgets skip usage paints. Existing audio visibility rules stop hidden meters/enumeration. No dependencies, capture workers, telemetry services or idle polling were added. The long-press timer is normally stopped, and edit clocks unsubscribe outside editing/visibility.

## Executed evidence

- Release solution build: 0 errors, 68 existing warnings.
- 69,984 calculated geometry combinations cover six widget orders, all visibility and size combinations, left/right placement, widths 600–3840 and scale inputs 1/1.25/1.5. Migration, missing/invalid data, persistence, draft merges and rollback checks passed. These scale inputs are geometry tests, not physical Windows DPI tests.
- Native fixture: all four arrangements at requested and actual client sizes 1060×760, 1920×1080 and 2560×1440; widget hide/restore and all sizes; rapid reversal; live WinForms handle preservation; themes; gallery/search; invalid drops and Escape. Latest full proof: `artifacts/home-customisation-native-blit/`.
- Native pointer attempts were unavailable in early fixtures and explicitly used direct WinForms drag events. The final native-blit fixture completed without that fallback. Drag screenshots are retained. This does not certify every mouse/driver or long-press path.
- Physical maximized windows ran on connected 1080×1920 portrait and 2560×1440 landscape displays; runtime DPI was 96 on both. Screenshots and dimensions are in the native-blit fixture's JSON.
- Fresh-process restart restored saved bottom/left placement and exited cleanly. Screenshot: `restart-restored.png` in the same fixture.
- Isolated recording continued through 12 layout changes and concurrent replay saving. The earlier clip decoded 176 video frames and 274 audio buffers. The final native-blit recording fixture is `artifacts/home-customisation-active-final/`; its video decoded 134 frames over 4.425 s. Output timing follows the existing segment-based saving implementation.
- The broad default suite was attempted and stopped after three checks at the previously documented `AppUpdateChecks.Core` stall. It is not a complete-suite pass. Log: `artifacts/home-customisation-default-checks.log`.
- The Impeccable detector returned no findings on the new native UI targets; this is a mechanical check, not visual sign-off.

## Animation comparison

Same single-clip fixture and requested window sizes, one run per implementation. Raw measurements: `artifacts/home-customisation-final2/home-customisation.json` (bitmap/GDI+) and `artifacts/home-customisation-native-blit/home-customisation.json` (native DIB blits).

| Measurement across changing arrangements | Bitmap/GDI+ | Native DIB blits |
| --- | ---: | ---: |
| Worst sampled paint callback | 25.63 ms | 4.82 ms |
| Distinct sampled intermediate layouts | 13–25 | 21–27 |
| Largest per-run p95 callback sampling gap | 35.16 ms | 17.12 ms |

These are app paint/callback samples; they do not measure DWM presentation, game FPS, GPU contention or certify constant 60 FPS. Snapshot/capture preparation time is outside paint timing. CPU/RAM/GPU/VRAM and gaming overhead have not been benchmarked for this feature.

## Remaining qualification

Physical 4K, actual 125%/150% display DPI, reduced-motion/High Contrast execution, screen readers, diverse hardware, gaming load and long sessions remain unverified. Full-component iOS rotation is deliberately restrained to grip feedback so live recording/audio hit targets remain stationary. The shared updater regression stall remains unresolved and blocks a full regression sign-off. This build is an unsigned local preview, not a published production release.
