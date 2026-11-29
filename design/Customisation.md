# Customisation components — build 084

IndicatorColourPreset applies only background/waveform/dot colours. Eight preview
buttons preserve position, rotation, visibility, theme and sound. NavigationSidebar
owns both vertical sidebar and horizontal subsection selections. Clicks retarget
the pill before page snapshot preparation; redundant layout passes do not cancel
an unchanged destination. Customisation's palette icon animates only when selected.

UiMotion uses the existing WPF compositor clock, retaining a native fallback when
the app is running only its recording indicator. ScrollMotion uses compositor
frames and unsubscribes on stop/hide/dispose. UiTransition yields after rendering
without waiting for an idle queue that thumbnail work can starve. Page crossfades
keep text at native scale, and all motion respects the existing platform policy.

ClipGallery owns a virtual scroll offset and native scrollbar, so ScrollWindowEx
does not copy visible pixels between buffered paints. Worker jobs build poster
rasters; complete non-hover card rasters cache text and borders. Hover/selection
stay live overlays. Cache keys include dimensions, DPI and theme colours; images
are bounded/disposed, and nearby-row queues avoid rebuilding for every scroll pixel.

Home's compact edit/finish icon retains tooltips and accessible action names.
Arrangement exposes separate drag handles and remove buttons; hiding uses the
existing persisted widget visibility and layout transition. All-hidden Home has
a restore action, and individual cards remain available in Customisation.
Recenter resets only indicator X/Y to top centre. Arcade is the default save cue;
explicit saved cues and the sound-enabled preference are unchanged.

The studio uses four independent scroll sections with persistent navigation:
Appearance, Indicator, Home layout and Sounds. Theme changes discard stale
subsection compositor covers. The preset picker measures the actual full-span
table width so its responsive rows neither clip nor retain empty space.

Eight visual presets apply only palette values. Light mode separates warm canvas,
stone navigation, paper cards and soft inputs; accent contrast is tested across
every preset. High Contrast retains the platform palette.

HomeLayoutPlan owns shared diagram/actual custom-layout geometry. Diagram drags
preview animated positions and commit on release; Escape/capture loss cancel.
Alt+Up/Down and explicit controls provide keyboard alternatives. Layouts are
responsive ordered grids rather than arbitrary overlapping rectangles.

IndicatorGeometry owns preview/live silhouettes and rotated bounds. The entire
indicator rotates on a fixed transparent canvas; expansion never reallocates its
window. Fit-to-monitor scaling includes rotation and expanded size. Placement
anchors the transformed visible silhouette inside that canvas, so transparent
padding cannot keep the compact tab away from a monitor edge. Preview/live
painting share this transform, including throughout save animation frames.

ConfirmationSounds uses existing NAudio/Media Foundation to import bounded audio
off the UI thread into atomic, content-addressed PCM WAV copies. Playback validates
managed filenames, format, duration and link/file bounds. Original media is never
modified; only managed basenames enter preferences. Stop/dispose releases playback.
The package excludes imported/user audio, and installation preserves Sounds files.

Extends the existing WinForms controls, palette and compositor. Recording and
export logic retain ownership of capture; appearance changes never reconfigure it.

| Component | Responsibility | Existing pattern extended |
| --- | --- | --- |
| AppearancePreferences | Validated atomic per-user UI state; safe defaults; version 1 | Separate settings files like first-run state |
| WindowTheme palette | Dark/Light/Windows/custom surfaces, readable foregrounds, native menus/title bars | Shared colour tokens and control painting |
| CustomisationPage | Theme, indicator and Home controls; persisted before application; restore defaults | SectionStack, FormSection, modern selectors/buttons |
| IndicatorPlacement | Drag preview; arrow keys 1%, Shift+arrow 5%; live placement during drag | Actual overlay remains click-through |
| Dashboard layout | Ordered visible widgets, full-row option, responsive stacking, empty recovery | Existing dashboard tiles and transition compositor |
| LatestClipWindow | Independent muted player, topmost option, bounded debounced refresh, folder switching | ClipPreview and VideoFullscreen |

Palette tokens cover backgrounds, elevated surfaces, inputs, borders, text,
accent gradients and status colours. Custom text/primary-button foregrounds
are selected for contrast; gradient stops are constrained for readability.
Video remains on a black surface. Indicator tint and symbols use independent
alpha. Windows High Contrast keeps an opaque indicator.

Home drag targets accept only the app's widget format and known widget IDs.
Native buttons retain keyboard focus, accessibility names and tooltips. On Home,
Alt+Up/Down on a handle reorders it; Customisation also has explicit move buttons.
Hidden widgets do not delete content or change recording/audio settings. Empty
Home has a restore action, and Customisation remains accessible in the sidebar.

Transitions reuse UiTransition. Palette changes discard stale compositor covers;
Home arrangement and finishing use the existing layout transition. Reduced motion
uses the existing UiMotion policy. Invisible/static indicators do not run pulse
timers; hidden Home audio/posters stop their unnecessary work.

Latest-clip playback owns one watcher and one refresh timer, disposed on close.
It handles source-folder changes and partial exports, never activates on a new
save, and releases media during rename/delete operations before resuming refresh.
It is excluded from Windows capture; failed exclusion is disclosed in its title.
No new recording session, upload, account, dependency or network service is added.

Limits: widget arrangement is a responsive grid (ordered cards/full rows), not
free placement over other controls. Indicator placement stays inside its recording
monitor and reserves room for expanded notices. Native borderless access remains
controlled by Windows. Themes customise app surfaces, not Windows file dialogs.
