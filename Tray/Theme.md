# Bread Clip — Quiet Studio

## Build 163 — Soft Studio light theme

`WindowTheme` remains the single palette and appearance owner. Dark, Light and
Follow Windows use the persisted `AppearancePreferences.Theme`; Windows theme
notifications refresh the active palette only when Follow Windows is selected.
High Contrast continues to use system colors and bypasses decorative surfaces.

Light uses warm porcelain `Background` (#F7F6F3), stone `Shell` (#F0EDE8),
white `Surface`, charcoal `Text` (#252320), readable warm secondary text,
quiet stone borders and toasted-copper selection. Gold is reserved for primary
actions, active navigation, focus and meaningful data. Success, danger and
information retain distinct semantic colors. Media remains unfiltered; the
editor keeps its dark media stage and timeline in both application themes.

Shared controls read semantic tokens from `WindowTheme`. Timeline gains use a
separate dark-surface variant, so the editor's light-theme track controls retain
readable rails, thumb and focus treatment without changing page-level sliders.
The selected navigation pill remains a single eased, animated surface behind
the existing keyboard-accessible buttons. The System & Specs card stays in the
Home widget column with selectable/copyable hardware values.

Verification covers contrast for normal and timeline text, explicit Dark to
Light to Dark palette restoration, custom backgrounds, shared layout bounds,
and the existing settings/customisation checks in both themes. No capture,
recording, replay, edit, export or sharing path depends on theme state.

Build 078 gives the sidebar arrow its own vector layer: baked arrows are masked, and one chevron translates/rotates on the same easing clock as the panel edge. The shared PanelSlide compositor supports the editor's right inspector, whose opaque panel translates in/out while the video/timeline viewport resizes. Pending targets preserve rapid reversals. Share is now the first action; the decorative BreadMark row and its 44 px allocation are removed. Transition handles initialize hidden, and every new HwndSource receives an explicit dark HwndTarget clear color. Context-idle rendering plus DwmFlush commits presentation before native mutation/exposure. Actual fresh-launch recordings verify the fix, rather than relying only on offscreen snapshots or render callbacks.

Build 077 replaces the sidebar's root-only layout fade with a whole-shell compositor slide. Native bounds commit once behind the outgoing cover; shared before/after image brushes move the divider and resize the content viewport over 340 ms. Content snapshots match viewport width and blend over 90 ms to avoid displaced duplicate actions. Layer textures present before animation starts. Normal page fades stay at native scale. Reversal uses the current composited edge; resize/hide cancel safely and reduced motion remains immediate. The status footer uses the live mapped shortcut followed by "saves replay" in both painting and accessibility text. The shared refresh path ends at a tangent-aligned clockwise arrowhead.

Build 076 adds a Select/Done action beside Open folder on Clips and a wrapping action row for selecting all, selecting non-edited results, clearing selection and recycling selected files. Painted checkboxes preserve card geometry, accessibility and keyboard navigation. Hidden search results cannot remain selected. Open folder resolves the physical video and uses Shell item IDs. A shared bounded disk cache feeds two nearest-first workers per gallery; overscan, a 128-entry LRU, visible-only painting and regional video invalidation reduce scroll work. Hover decoding pauses during wheel motion. The Clips icon now has a visible but restrained selected-only bob/tilt/squeeze. Ultra · 4K joins both quality selectors with a 60 FPS cap; the existing dock and settings components provide its styling.

Build 075 adds muted hover autoplay to Home saved cards, the latest-clip video and the Clips gallery. One window-owned native MediaPlayer feeds reusable bounded frames into the existing GDI card painters, preserving rounded bounds, metadata badges, click hit targets, scroll and transition snapshots. Start after 200 ms; fade the first frame over 120 ms, respecting reduced motion; loop while hovered. Pointer identity checks avoid playback under another window. Mouse exit, list changes, navigation, hide/minimize and disposal release playback; failures retain the thumbnail without repeated retries. The latest-clip play glyph is hidden only during active preview.

Build 074 draws the recording dock on a half-pixel inset path with matching pixel-center alignment, keeping the entire one-pixel outline inside its surface. The toast accent uses a vertical alpha gradient along the full antialiased path instead of clipping a two-pixel stroke to a hard curve/rectangle mask. The top accent remains; corners fade into the side border. RectangleF rounded-path support preserves existing integer callers. Dividers and child-canvas surface sampling retain their existing geometry.

Build 073 shows the existing recording status pill on the Clips library as well as Home. Both use the same live state, typography and shared title-row height; no new status component or recording logic is introduced.

Build 072 labels the dashboard Home and shows its existing short subtitle. The shared header title row reserves the recording-pill height on both Home and Clips; title margins, subtitle font/margins and header padding remain shared. This prevents the Home-only status pill or a hidden subtitle from shifting the capture dock during page changes.

Build 071 uses compositor crossfades at native scale rather than resizing rasterized text. New covers warm transparently, then present the outgoing snapshot before native page mutation. Destination painting/video layout settles before capture; WPF hosts render explicitly into snapshots. Gallery and dashboard owners prepare visible artwork with bounded waits before reveal. Rapid retargeting tracks the pending route as well as the committed page; resize cancels stale surfaces. Metrics callbacks ignore resource disposal, including maximized-window teardown. Existing durations, reduced motion, sidebar feedback, recording and export behavior remain.

Build 070 anchors Ctrl+wheel zoom to the source point under the pointer. Input maps through the current animated video-plane transform, then places that source point at the cursor in the new framing. Rapid input resumes from the currently rendered frame. Target crops stay within the source; margins outside the displayed frame do not zoom. High-resolution wheel deltas scale proportionally. The same crop owns preview and export, and the Magnify hint explains pointer targeting.

Build 068 paints the sidebar toggle as a borderless glyph, preserving its hover
colour, press feedback, tooltip and native keyboard activation. Keyboard focus
uses a short underline instead of a box. Layout applies its 32×32 bounds after
WithIcon's default sizing, so it remains inside both sidebar widths. Save Clip
replaces the button's former Save replay label and its related UI hints.

Build 067 embeds the supplied bread-clip silhouette after imagegen background
extraction. AppBrand measures its alpha bounds once; AppIcons reuses it for the
Clips glyph with original toast colour selected, a grey alpha-preserving tint
inactive and the existing subtle selected animation. The recording-start group
is centered without a mascot; its shortcut line has no duration number.
Settings adds a persistent Change folder action beside Open clips folder.
Directory changes are write-validated and serialized with saves, preserve the
live session/history and old files, and rebind the library/storage UI. Pending
editor changes or exports block changing folders to protect unfinished work.

Build 066 removes only the gallery's Scroll for more clips overlay, retaining
its bottom fade and scrolling. In the collapsed tab the dot moves 11 logical
pixels left and the waveform grows from 20 to 40 logical pixels across the
same 11 history points. The gap clears the dot's glow, and both fit the existing
95×29 silhouette. Expanded geometry, audio sampling and animation remain.

Build 064 retains fractional visual bounds, dot positions and saved-text offsets;
the rounded TabBounds property is diagnostic only. A reusable top-down 32bpp DIB
backs the premultiplied-alpha surface, eliminating per-frame GetHbitmap/DC
allocation. It is recreated only on size/DPI changes and released on stop/dispose.
Saved-message text fades at constant size, rather than scaling glyphs each frame.
The toast dash becomes an 11-point audio-activity curve at the existing 20Hz
cadence, with attack/release smoothing and no signal-driven motion in silence.
WasapiPcmBuffer exposes a read-only PCM peak (stale after 250ms); RollingRecorder
combines levels after configured gains and the UI samples them without opening
another capture client. This is an activity envelope, not a sample-resolution
scope. Reduced motion keeps it flat. Native rendering/fallback behaviour remains.

Build 063 keeps the collapsed 6/28.8 corner-to-height ratio throughout the
morph, replacing a fixed 6px corner at every height. Saved-state lower corners
are about 9.4px at 96 DPI; full status details use about 17px. Existing mirrored
slants, per-pixel antialiasing, content layout and animation stay unchanged.

Build 062 increases saved-notice width by 20% to 210.672 logical pixels (211
at 96 DPI); height remains 45.22. A dedicated 8.8pt saved-message font is 20%
smaller than the former 11pt title. Measurement and painting share that font,
keeping the dot/label group centered; the font is disposed with the tab.
Status-details typography, resting size and existing feedback remain unchanged.

Build 061 enlarges only the saved notice by 33% on each axis, to 175.56×45.22
logical pixels (176×45 at 96 DPI). A shared SavedNoticeSize owns its target and
vertical centering. The 95×29 resting tab, status-details layout, text size,
opacity, success chime and existing smooth motion are retained.

Build 060 uses a 132×34 save notice instead of the 405×82 details panel. Only
the dot and Clip saved label appear. Physical size interpolates independently
from content cross-fades, so a save during a status reveal can shrink smoothly
without snapping. The label follows the dot and fits its remaining space while
fading in. Existing startup/manual details remain. The existing successful-save
SystemSounds.Asterisk call is reused; the redundant balloon is omitted when
Edge Tab is active. Dimensions, transparency and smooth timing otherwise stay.

Build 059 replaces the 140ms threshold-switched Edge Tab reveal with a 440ms
smoothstep expansion, 2.2s readable hold and 360ms contraction. A fixed 405×82
native canvas contains the changing centered silhouette: no HWND resizing per
frame. The existing 60% background and visual dimensions remain. Dot position
interpolates continuously; the dash fades out and expanded text/mascot fade and
scale in without clipped letters. Message changes cross-fade. UiMotion accepts
an optional easing function; existing callers retain their original curve.
AppBrand.DrawBread supports opacity while preserving default rendering. The
morph clock owns presentation during motion; the existing pulse owns idle
redraws. Reduced motion remains immediate. Capture/input/fallback are unchanged.

Build 058 increases only the neutral backdrop alpha to 153/255 (60%). Height
is scaled by 1.2 throughout the existing reveal animation: 28.8/81.6 logical
pixels, rounded to 29/82 at 96 DPI. Width remains 95/405. Equal extra vertical
padding centers the existing artwork without stretching fonts or symbols.
Mirrored slope, per-pixel edges, foreground alpha and pulse remain intact.
Smoke checks both resulting sizes, background composition and existing native
capture/focus/input/fallback invariants.

Build 057 separates backdrop opacity from foreground alpha. The native blend
uses constant alpha 255; the #080808 shape fill alone uses 104/255 (about 41%).
The outline uses alpha 70. Text, mascot, dash and pulsing dot retain independent
alpha, with brighter shortcut text. WindowTheme.DrawText accepts an explicit
transparentSurface option to use antialiased GDI+ text that preserves alpha;
existing opaque callers keep their native ClearType path. High contrast uses
an opaque fill. The frame remains premultiplied with smooth slanted edges.
Smoke covers neutral fill/opacity, independent readable text alpha, background
transmission over light/dark colours and existing native/capture invariants.

Build 056 widens Edge Tab by 25% (95×24 compact, 405×68 expanded logical pixels).
The binary Form.Region caused jagged outer edges despite GDI+ antialiasing.
RenderFrame now masks opaque, native-text content into a premultiplied-alpha
bitmap and UpdateLayeredWindow composes its fractional edge coverage against
the desktop. Constant alpha remains 190/255 (255 for high contrast); the same
mirrored geometry, glow and 20 Hz timer are retained. The small whole surface
is presented each pulse, with native bitmap/DC handles released immediately.
Presentation failure uses the existing Windows-border fallback. Smoke checks
cover fractional coverage on both edges/sizes, native presentation without
GDI leaks, capture exclusion, focus/input transparency, pulse and cleanup.

Build 055 uses a flat Surface backdrop and native window alpha 190/255, without
the glass gradient/highlight. Shared slope .18 and mirrored corner controls
produce matching side angles at compact and expanded sizes. The border uses
the same mirrored path inset by half a pixel. The green dot keeps its 2.2s pulse
and adds a radial alpha halo, varying by 3–6 logical pixels. Invalidation covers
the halo and remains local; no new timer or capture work is added. Symbol/text
positions remain unchanged. Native checks cover symmetry, alpha and visible
halo expansion/brightness as well as capture exclusion and cleanup.

Build 054 straightens Edge Tab's sides, using 6px bottom corners. Native layered
window alpha is 216/255 (255 for high contrast at handle creation). A dark
vertical gradient and fine specular edge create the glass-like finish. There is
no blur service or new dependency. A 2.2s cosine modulates only the green dot's
brightness, never extinguishing it. Its 50ms timer invalidates only the dot
region and stops on hide/off/disposal. UiMotion's reduced-motion setting leaves
the dot steady. Capture affinity, input transparency and status semantics stay
unchanged. EdgeTabSmoke checks native alpha, side geometry, changing dot pixels,
capture exclusion and pulse cleanup on stop/fallback.

Build 053 implements `design/20261031-edge-tab/selected.png` as an independent
native Form: 76×24 logical pixels at rest, 324×68 for a brief detail reveal.
The charcoal tab uses a steady green status dot and a small toast dash. Existing
mascot/Inter assets are reused in its expanded state. UiMotion owns 140ms
transitions; the detail timeout runs only during a reveal. NOACTIVATE,
TOOLWINDOW, LAYERED and TRANSPARENT native styles retain input/game focus.
WDA_EXCLUDEFROMCAPTURE is required before borderless recording starts. The
indicator follows the recorded monitor, independently of main-window visibility.
There is no game injection or persistent animation. Native rendering and actual
saved-frame capture exclusion are covered by EdgeTabSmoke.

Build 052 removes the ReplayToaster component and the redundant Home library/
folder buttons. The three-dot folder action and Clips navigation remain.
Save replay is 128px tall to match the deck. Lower fields reserve 16px gaps,
with separators centred in those gaps. The toast top edge clips the same
rounded outline as the deck, including its upper corners, rather than using
a shortened horizontal line. Home's compact health renderer shows live values
and the storage bar; the full stats renderer retains CPU/RAM history charts.

Build 051 implements `design/20261031-replay-command/selected-sliding-switch.png`
in the existing native shell. RecordingToolbar owns a 128px deck with a 44px
status/target/shortcut row and a 44px inline settings row, divided at y64.
Save replay is outside the deck and spans both rows. RecordingField owns inline
caption/value geometry; RecordingTargetSelector owns the confirmed status dot
and caption. RecordingSwitch retains its native CheckBox accessibility, focus
and keyboard provider and uses UiMotion for the rectangular thumb's horizontal
travel. Checked state still comes from TrayApplicationContext; no speculative
UI toggle can imply capture succeeded. Reduced motion settles immediately.
The same structure remains at compact widths; quality abbreviates according to
available value width. No new UI framework or capture dependencies were added.

Build 050 retains the selected layout with a raised recording deck, separately
rounded audio/system sections and an additional recent-clip row. DeckTop
(#2B2C31) and DeckBottom (#1B1C20) own its charcoal gradient; child surfaces
sample the same deck. A fine toast rim establishes hierarchy without glow.
Save replay has a single 720ms clipped hover sheen, suspended on exit, hide,
disable or minimize and disabled with reduced motion. Home thumbnails cache
small Gaussian-blurred copies for a 56px bottom fade only while more content
remains; the full library does not allocate the extra blur images. Scrolled
cards paint text/images in viewport coordinates to avoid native text drift.
The shared AppIcons PiP glyph opens the existing live-stats window.

Build 049 follows `design/20261031-responsive-concepts/01-quiet-studio.png`.
Home uses a primary clip gallery, supporting latest preview and a shared bottom
audio/system/storage band. At narrow widths the preview becomes a horizontal
row above the gallery and the utility groups stack. Typography is not scaled
down when resizing. Short viewports scroll Home content. Native caption controls,
sidebar, 64px recording fields, separate Save replay/toaster and status bar remain
available. The existing components, palette, Inter font, icons and motion system
below remain the design owners. Thumbnail cover crops are presentation only.

Branding reads Bread Clip throughout the shell and tray. Technical assembly,
mutex and user-data paths retain compatibility with existing installations.

`WindowTheme` owns the native application's palette. Components use these C# tokens instead of CSS or independent palettes.

| Role | Token | Value |
| --- | --- | --- |
| Main background | Background | #0D0E10 |
| Sidebar / caption | Shell | #101113 |
| Panels | Surface | #16171A |
| Elevated controls | Raised | #1E1F23 |
| Input fill / edge | Input / InputBorder | #1A1B1F / #2A2A2F |
| Default / hover edge | Border / BorderHover | #28282C / #34343A |
| Hover surface | HoverSurface | #1D1E22 |
| Main / secondary / muted text | Text / Secondary / Muted | #F7F7F8 / #A7A7B0 / #73737D |
| Primary action / active data | Accent | #E2B36F (warm wheat) |
| Primary action hover / pressed | AccentHover / AccentPressed | #F1C98B / #C5924F |
| Primary action text | AccentForeground | #0A0A0B |
| Selected navigation | AccentSelected | #EFC68D |
| Selection surface / subtle edge | AccentSurface / AccentBorder | Accent at 12% / 28% opacity |
| Secondary chart stroke | ChartSecondary | #A57A46 (toasted crust) |
| Progress track | ProgressTrack | #24242A |
| Status background / rule | StatusBackground / StatusBorder | #080809 / #1D1D21 |
| Recording status | Success | #48D17A |

Warm wheat/toast accents identify selected navigation, primary buttons, links, active controls, focus and chart values. Panels remain neutral. Thumbnails and video retain their original colors. Secondary text is used for small readable descriptions; Muted is reserved for tertiary/disabled content. Green is used for status only.

RoundedButton owns primary, secondary, link and sidebar states. RecordingSelector and ModernComboBox share one neutral input surface, native popup/keyboard/accessibility handling and a wheat-gold focused/open border. DashboardTile owns neutral card hover/focus, metrics and clip metadata.

`MotionTokens` owns motion: section changes 260 ms / 0.992 incoming scale, clip open/back 300 ms / 0.98 incoming scale (1.008 on return), with no lateral movement, sidebar selection 200 ms, feedback 140 ms and press 90 ms / 0.985 scale. Shared cubic-bezier (0.22, 1, 0.36, 1) has no overshoot. Ordinary labels update directly; entire route content transitions together.

`UiTransition` keeps the outgoing page until the destination is ready, then animates two immutable UI snapshots using the existing WPF compositor. PrintWindow preserves child HWND order for ordinary pages and native video; native print handlers retain custom control faces. There is no sequential exit phase or per-frame full-window GDI repaint. Only the content region is covered; sidebar, status and chrome remain interactive and stationary. Native controls/media lay out once. Interruption captures the current composite once, cancels old clocks and starts the newest navigation. Snapshots/clocks clear on completion, cancellation, resize, hide and exit. The small native cover is reused while the window is alive. Navigation layout is batched and unchanged label measurements are cached by text/font/width/padding/DPI.

`NavigationSidebar` paints one moving selection pill behind the same native buttons. `PressMotion` scales painted content without changing hit targets or layout. Gallery press opens only on release inside the same card. Thumbnail caches survive page changes (48 gallery entries plus one dashboard poster) and release when the application window hides. Windows disabled client-area animations/high contrast disable navigation and press transforms; no OS setting is changed.

## Solid surfaces (build 027)

The main background, sidebar, panels and status bar use the opaque palette colors above. The native title bar explicitly disables Mica and acrylic. The glass helper, opacity mappings and appearance-refresh hooks have been removed. The existing toast accents, hover/selection blending, animations and media rendering are retained.

Whole-window opacity and color-key transparency remain unused. Windows transparency settings are not read or changed.

## Page consistency and branding

Home, Clips and Edit Clip share one page-heading scale and aligned content edges. `DrawPanel`/`PanelRadius` own the 12 px panel treatment; the inspector and dashboard use the same renderer, while gallery cards use that radius with their selection state. Clips uses one search/sort/actions row and a separate library summary. Back is reserved for editor/detail navigation; the sidebar owns the main pages.

The warm pixel-art bread reinforces the neutral/toast palette. It appears in the native caption/app icon, the Save replay action and one `BreadMark` in `EditorActions` immediately above Share. No decorative mascot is added to headings, widgets, the gallery or video. It has no animation or idle timer. Native caption controls retain Windows behavior.


## Refined native workspace (build 032)

The selected Apple-inspired concept is implemented in the existing Windows Forms shell with the existing WPF video/compositor. There are no new runtime dependencies or capture/backend changes. Windows caption controls, keyboard navigation, accessibility, local files and settings remain native.

Primary actions use one restrained bread gradient: ToastLight #F8D499 to ToastCrust #CF974E at 65 degrees; dark labels retain contrast. Secondary controls remain neutral. AppIcons supplies the shared rounded monoline native vector family using semantic glyph IDs, with font fallback for less common icons. The real pet remains only in the native brand icon and above editor Share.

Home groups recorder CPU/RAM, clips and storage beside the latest clip and recent-file rows. CPU is recorder process usage; game FPS cost is explicitly unmeasured. The recording state appears beside the heading and in the persistent status bar. Clips retains search and Edited-first sorting with edited badges. Editor retains separate source waveforms/levels and puts export actions at the inspector bottom. Settings/help use FormSection and SectionStack, which cache section measurements instead of recursively autosizing on every route change. Recording levels stay bound to existing settings and preserve existing restart semantics.

Navigation keeps outgoing pixels visible while the destination prepares. A native UI turn commits final layout; awaiting WPF Render-priority work was vulnerable to starvation during rapid HWND changes. Compositor animation generations discard stale clock-completion events before they can stop a replacement. At completion the live controls repaint under the cover before it is released. Resizing, hiding, cancellation and reduced motion release covers/clocks. The existing route/depth timings and non-bouncing easing are retained.

Generated mockups are visual references. Production copy uses real settings, storage and encoder data, describes fixed bitrate accurately, uses Ctrl+Alt for every minute shortcut, and does not imply automatic uploads or individual Discord-voice separation.


## Graceful motion and native-surface fixes (build 033)

Routes crossfade over a stationary outgoing image. Incoming pages gently scale from0.992, clips from0.98, and returning content from1.008. Layout-only transitions fade without scaling. No spring/overshoot or horizontal slide is used. The existing compositor owns opacity/transforms; capture and video encoding are unchanged.

NativeControlPainting makes native button/combo WM_PRINT/WM_PRINTCLIENT use their custom face rather than a classic Windows frame. Painting is intersected with each control's client bounds. Normal screen WM_PAINT remains owned by Windows Forms and its buffering. ClearCanvas fills the visible clip using an opaque, non-antialiased background; Graphics.Clear must not erase neighboring content in a shared parent snapshot HDC. Rounded shapes then blend over that background with SourceOver to avoid dark alpha fringes.

The recording toolbar clears to the page background outside its rounded panel; its child selectors and save group use the panel surface inside the padded boundary. Pointer focus does not add selector outlines; open dropdowns and keyboard focus retain an accessible accent ring. Sidebar controls have no native non-client border. Save replay uses the standard save-disk silhouette with a visible top slot and lower label area.

ControlPaintChecks verifies rounded toolbar outer pixels, caption retention in combined snapshots, sidebar perimeter pixels and absence of a white native combo frame. Existing checks cover rapid navigation, clip open/back, resize cancellation, fullscreen, keyboard/dropdown behavior, and reduced-motion cleanup.


Snapshot z-order: all route snapshots use PrintWindow. DrawToBitmap reverses overlapping child siblings and can hide dashboard action buttons beneath tiles. The native print path now keeps custom faces, full toolbar captions and overlay commands intact. The paint regression includes full parent snapshots and outgoing dashboard actions, as well as individual control borders.


## Viewport, native popups and typography (build034)

DashboardView owns an undocked measured grid instead of mixing manual child bounds with DockStyle.Top. The grid tracks the current client viewport and scroll offset; wide layouts fill the full width/height, with right-side sections proportioned to available height. Compact layouts retain vertical scrolling. Maximize/restore cycles are checked separately from ordinary window resizing.

NotifyIcon now uses AppBrand.CreateWindowIcon rather than SystemIcons.Application. TrayApplicationContext owns and disposes its private icon when the notification icon exits. This is the same actual bread artwork used by the caption.

UiTransition hides the cover before clearing its sources/clocks. Clearing first can expose an empty/reset frame while the owned window is still visible. Normal routing, fade/scale timings, interrupted-navigation ownership and reduced-motion behavior are preserved.

ComboPopupSurface styles the existing native ComboLBox HWND with a dark theme, neutral frame and rounded region. Windows still owns keyboard selection, dismissal, scrolling and accessibility. Owner-drawn rows use the toast selection accent and a marker instead of the default focus rectangle. The subclass is released when its combo handle is destroyed/recreated.

UiFonts privately loads static Inter Regular and Bold for the process. No Windows font installation is performed. The app uses Inter for its content, dialogs and tray menu, with ClearType for opaque text and grayscale antialiasing for partially transparent text. Native Windows caption chrome retains its platform font. SF Pro is not bundled. Inter4.1 comes from https://github.com/rsms/inter/releases/tag/v4.1 and is redistributed under SIL OFL1.1; Fonts/LICENSE-Inter.txt is included in the portable package and third-party notices.


## Contour Studio (build 035)

Selected concept 1: opaque charcoal layers, restrained toast-gold actions and fine upper-edge highlights. SurfaceLight #23262B descends into Surface #16171A; EdgeLight #474A4F softly defines the top edge. DrawPanel owns the shared treatment used by dashboard, recent clips, gallery, inspector and settings. No glass or backdrop blur.

PaintCanvas samples the owner-relative gradient for toolbar children and grouped surfaces, so rounded containers have no rectangular flat-fill seams in live painting or native navigation snapshots. Capture selectors are separated by quiet rules; native combo popups and keyboard behavior remain unchanged.

The latest thumbnail sits in an inset media well with a centered Open/play affordance. The home thumbnail opens the existing editor; it does not imply an embedded player or draw inert scrubbing controls. Dashboard actions repaint their actual underlying card surface. Clips uses a viewport-sized percentage column. Navigation explicitly commits active-page docking after suspended visibility changes, avoiding stale page bounds that can clip the last card and folder action.

AppIcons.SaveReplay is a dedicated resolution-independent toast outline on the existing 24-unit icon grid. It is used only by Save replay; export/save-file icons retain their meaning. The actual pet branding is unchanged. Existing compositor motion, recording, audio and export behavior are preserved.

RecordingToolbar owns deterministic width-constrained row measurement and placement; the autosizing host reserves the complete wrapped Save row. Dashboard hover changes the divider/arrow or play affordance while preserving the shared gradient beneath overlapping actions.


## Independent cards and bread icon family (build 036)

System load, Saved clips and Storage are separate DashboardTile buttons with their own 12px outline, hover/focus affordance, accessible name and detail navigation. The joined overview wrapper is removed; sibling cards have16px clear gutters. Layout derives the wide preview column from its16:9 content and available height, within60–70% of the content width. The dashboard fills the maximized viewport; compact windows retain stacked scrolling. Wide cards use paired CPU/RAM rings, clip count/library size and saved-file/free-space metrics instead of small labels pinned to one corner. CPU is process usage; RAM's ring is working set divided by installed physical RAM. Game FPS impact remains unmeasured.

AppIcons.SaveReplay now draws the actual embedded pet artwork, with28px reserved in the button. E80F is a rounded gingerbread house with icing; E8A5 is a cartoon bag closure based on the user's supplied bread-clip photo, with its central opening and side slit; E713 is a soft six-lobed cog. The icons retain the24-unit optical grid, native scaling and existing keyboard/accessibility behavior. The pet is reused without another asset or package; these are native vector extensions, not new image/runtime dependencies.


## Audio dashboard and save hierarchy (build 037)

Home now uses a whole cartoon loaf. The right column is ordered Your audio, Saved clips, System & storage. The combined health panel retains separate performance and storage detail routes. CPU/RAM occupy the upper region and saved-file/free-space metrics the lower region; no game-FPS measurement is implied.

RecordingToolbar reserves one fixed action group and proportionally compacts its four selectors. Small selectors drop their redundant leading icon while keeping labels, values and native dropdowns. The action never wraps below the selectors at supported minimum width, including when Apply is visible. Muted labels, full-white values, fine settings dividers, a quiet warm edge and the gold Save replay button distinguish configuration from the main action.

A small native pixel toaster sits beside Save replay. Only successful TrayApplicationContext.SaveAsync completion calls ReplaySaved, covering menu/button/hotkey saves. Its800ms bread-pop uses the actual pet, clipped behind the slot; it stops on completion/hide and respects Windows reduced motion/high contrast. Idle drawing has no running animation timer. Existing sound/notification feedback remains.

Your audio shows the Windows default multimedia playback endpoint and the recorder's default communications or explicitly selected microphone. Apply validates availability before restarting capture and clearly states that unsaved history clears. Device names refresh on an MTA worker every5s only while Home is visible; unchanged item lists and open dropdowns are left intact. No Windows audio routing is changed. ModernComboBox, RoundedButton and the current native/accessibility/focus system remain the component owners.


## Unified toolbar, steel toaster and selected navigation loops (build 038)

RecordingField owns the shared72px caption/value layout for the four selectors and read-only Estimate field. The full-height Save replay action follows the estimate, then the silver pixel toaster. The estimate is no longer part of the action group. Compact widths keep all five fields, Apply (when needed), Save and toaster on one row.

RecordingToolbar.PaintSurface owns one solid Surface interior with a fine highlighted rim. PaintCanvas reuses that surface through all child HWNDs. ModernComboBox routes the closed selection owner-draw path (including ComboBoxEdit) through DrawFace instead of its popup-row fill. This removes text-background swatches while retaining the native popup, selection and accessibility behavior.

View in folder, Open library, Storage details and Browse all use the existing rounded secondary button style, icons, focus rings and press/hover treatment. Browse all is now a real child button with its own accessible action.

The toaster is a steel/silver8-bit appliance with stepped casing, twin slots, highlights, crumb tray, dial and side lever. The actual bread mascot still pops only after a successful save; the effect's duration and reduced-motion behavior are unchanged.

NavigationSidebar owns one80ms timer and a4s loop, invalidating only the selected icon area: Home steam, Clips flex/settle, Settings a slow60-degree rotation with sixfold symmetry. Other icons remain static. Selection stops the old loop immediately; Help, hidden/minimized windows, reduced motion and high contrast suspend looping. The timer and form event subscriptions are disposed with the sidebar. Route motion, recording, audio and export logic are unchanged.
# Build 069 — magnify preview and exported clips

The existing editor inspector owns a Magnify section above Trim. Its themed dropdown offers Fit through 400% with a Fit icon button, keyboard names and a short interaction hint. It shares the normalized crop with custom Crop video and the GPU export pipeline. Drag pans; arrows pan after focusing the video; Ctrl+wheel zooms and Ctrl+0 resets. Preset changes animate the clipped video plane over 180 ms with reduced-motion support. The viewport-sized plane owns transforms/clipping so MediaElement's aspect-ratio layout cannot shift letterboxed framing. Controls lock during export; clip release restores full framing.

