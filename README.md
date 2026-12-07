# Bread Clip

Windows 11 x64 recorder with a native clips/settings window, tray host, and console proof of concept. It records H.264 video into short MP4 segments and saves a recent interval as one MP4 without re-encoding the video.

## Preview 0.341.0

The app and taskbar icon now use the Bread Clip mark from the splash screen. The Clips tab uses the supplied video-frame play icon.

## Preview 0.342.0

Capture initialization overlaps the splash, and Home appears with settled recording controls. The splash uses a lower render cadence. Companion dragging avoids repainting its sprite on every pointer event, and a successful save gets a larger pixel thumbs-up reaction. The dock Record switch is taller and Save Clip has its own accent tile.

## Preview 0.340.0

The desktop companion opens and closes on the shared high-refresh motion clock, shows an On/Off recording switch and rolling duration in minutes, and gives a brief pixel-style selfie after a clip saves successfully. Its theme-tinted dock is subtly translucent.

## Preview 0.336.0

Restoring Bread Clip now explicitly restores the native window and requests foreground activation, keeping it in the expected Alt+Tab order. If Windows blocks focus stealing, the taskbar flashes once.

## Preview 0.335.0

Editor compression keeps the original clip selected and removes its temporary edit input when finished. The portable Windows package includes the .NET runtime, so a separate .NET installation is not required.

## Preview 0.334.0

When entering Home or Clips, the incoming page glides beneath Replay Controls as the dock fades into place.

## Preview 0.332.0

Page transitions use a stable viewport when Replay Controls appear or disappear. Save Clip lettering keeps its size while the sidebar resizes the button.

## Preview 0.331.0

Gaming Mode in Settings → Recording pauses background interface work while recording continues. Share copy badges have a subtler finish, and the Save Clip label moves with the sidebar resize.

## Preview 0.330.0

Compressed badges use Discord purple, switching to white on purple themes. Theme switching keeps shared fonts valid, and Add Widgets repaints exposed Home content as it closes.

## Preview 0.329.0

Share copies display Compressed and Edited badges. Breadclip Stats shows Now playing with rounded game artwork.

## Preview 0.328.0

Sidebar resizing clears cards against the page canvas, preserves antialiased preview corners, and keeps the New badge attached without snapshot trails. Replay estimate text and Home clip actions follow the shared sidebar motion.

## Preview 0.325.0

Game and Edited labels are back below the preview, aligned to its right edge.
Sidebar resizing now clears the destination snapshot's old preview and redraws
the footer against the same interpolated frame, keeping image, border and text
together on Home and Clips.

## Preview 0.322.0

The Home widget picker expands from Add widgets with its surface and previews
revealing together. Open and close transitions reverse smoothly.

## Preview 0.314.0

The widget edit plus and remove icons no longer sample a parent dashboard surface,
which could paint a dark rectangle behind them.

## Preview 0.313.0

The widget edit plus and remove icons use the active page canvas without a
contrasting square behind them.

## Preview 0.312.0

Widget edit icons now paint cleanly over the themed page background, avoiding
mispainted fragments from the controls behind the dock.

## Preview 0.311.0

Widget editing now opens a popout beside the add button with a clearly labeled
New widgets list, a dock preview, Move widget, Cancel and Done. The plus and
remove controls show only their icons, without opaque button backgrounds.

## Preview 0.308.0

Choose Edit widgets on Home, then drag anywhere on a widget to change its order. The cards wiggle in edit mode and slide out of the way during a drag. Done saves the order, and Escape cancels. The dock stays on the right in the two-column layout.

## Preview 0.307.0

Use the swap button in the Home header to exchange Saved clips and the widget panel. Choose Reorder widgets to drag the cards into order, then select Done. Replay controls stay at the top.

## Preview 0.306.0

Home's pencil button opens Customise Home. Drag a section grip to put Replay controls at the top or bottom and the widget panel on either side. Other sections move into place before you drop. Add widgets opens a searchable gallery; widget grips offer size and order actions on right-click, and × hides an optional widget. Done saves locally; Escape or Cancel restores the previous arrangement. Existing capture settings and saved clips are preserved.

## Preview 0.305.0

Home’s widget column no longer paints a blurred cached snapshot over live content. Its small theme-aware scroll cue appears only while more widget content remains and fades away at the bottom. The System, Audio and Specs column stays aligned with Saved clips; Memory uses a distinct warm, theme-aware accent.

## Preview 0.304.0

Home’s two guide dividers are removed temporarily. The CPU accent now follows the selected theme, and more of Specs remains visible above a softer bottom fade. Sidebar motion uses the same smooth, reversible curve for the panel, toggle and saved clip previews. The Clips toolbar’s sort, refresh, folder and select-all controls now animate on hover; Mark all as seen and Show all use a restrained theme accent, with a stationary arrow.

## Preview 0.298.0

Saved clip cards and previews now resize continuously with the sidebar on Home and Clips, preserving their video crop and playback state through reversals. Replay length and frame-rate knobs keep a fixed size on hover without the legacy circular halo.

## Preview 0.291.0

Home widgets follow the active atmosphere. The microphone picker opens without outlining the device field, and the mic volume heading is centered with its icon.

## Preview 0.290.0

The Home mic gain track follows the thumb’s colour, display details use dividers, and the Replay Controls panel has a raised edge. Recording quality follows the smallest selected display.

## Preview 0.287.0

This unsigned Windows 11 x64 preview improves 1080p widget readability, prevents the Toaster theme from shrinking widget text twice, and keeps sidebar animation on the buffered paint path. Automated regression checks passed 92/92; the 1080p/1440p visual and Home sidebar resize proofs passed. Physical mixed-monitor verification and gameplay-load animation checks remain outstanding; this preview is not public-release sign-off.

## Export-first editor and native navigation (build 089)

Editor tabs are **Export, Video, Audio, Captions**; opening a clip selects Export
for immediate Share clip access. The borderless collapse chevron lives inside
Clip tools. Collapsing leaves a slim tools rail with an accessible reopen control.

Page/panel snapshots paint through the native shared frame clock instead of
an extra WPF animation window, avoiding its game-background rendering throttle.
Page entrances use an opaque, unscaled slide with a gentler arrival. Inspector
movement takes 260 ms after preparation. Pending layout commits settle before
movement; covered controls skip redundant paints, then repaint before handoff.
Interactive UI priority is scoped to the transition and restored on cancellation.
Capture, live playback and encoding retain their existing paths.

Live-game tests report timing rather than treating the controlled 50 ms budget
as guaranteed. Saturated systems can still produce stalls, especially maximized
panel resizes. There is no game-FPS-impact certification.

## Compression recovery, framing and optional captions (build 088)

Compression now pauses the current editor instead of clearing its preview,
timeline and export controls. Done/cancel retain the open editor; a newly edited
copy is restored and awaited when required.

Video tools offer exact zoom percent/slider, X/Y positioning and centering,
free/original/16:9/9:16/1:1/4:3 crop presets, corner handles and thirds guides.
Invalid numeric crops retain the last valid frame. Reset all edits lives in the
bottom inspector footer with a default-No confirmation.

The inspector now has Video, Audio, Captions and Export sections. AI captions
are an optional ~237 MB local download, with speaker detection, editable
text/labels, preview and burned-in edited/shared exports. The child worker uses
two below-normal-priority CPU threads, exits after each operation and uploads
nothing. No AI runtime/model is included in the main portable package. See
Tray/Captions/README.md for limits, pinned sources and licensing.
## Editor organisation and action alignment (build 087)

Save Clip follows the Home layout's right-hand column when space permits, with
matching outer edges and gutters. Compact windows retain one toolbar row and a
readable settings area. Clip browsing keeps the same action alignment.

The editor inspector has three sections: **Video** (magnify, trim, crop, reset),
**Audio** (master and individual source levels/mute) and **Export** (Discord share,
edited copy, voice export and file actions/details). Tab switches preserve edits
and scrolling; Ctrl+Tab / Ctrl+Shift+Tab cycles sections while focus is inside
the inspector. Audio controls and timeline sliders share their existing gain
state, including restoring the last audible level after mute. Crop overlay editing
ends when leaving Video, while the chosen crop remains in the export.

Playback/fullscreen use unboxed icons with unchanged hit targets/focus cues.
**Clips** before the heading returns to the library; labelled **Previous/Next**
with skip icons and a clip counter browse files without leaving the editor.

## Capture cadence, navigation and screen selection (build 086)

Capture leaves two native source opportunities per selected output frame, rather
than allowing Windows' 16 ms minimum-update throttle to compete with a 60 FPS
software gate. On supporting Windows versions, 60 FPS uses an 8.333 ms native
interval; the output cap is still 60 FPS. Lower-rate capture can retain its existing
native throttle. This prevents a cadence conflict, not GPU starvation: uncapped
games can use the GPU time needed by capture/conversion/encoding. Leave roughly
5–10% GPU headroom by capping the game's frame rate if recordings stall. The app
does not change game settings, and existing missing video frames cannot be restored.

Page bodies use an opaque, eased directional push at native text scale. The small
heading area stays anchored and transitions its labels independently. Sidebar
highlight/foreground colour follow one position; child controls paint together
to avoid trails from mismatched repaint/state-animation clocks.

Recording selectors keep individual displays, the selected multi-screen group,
**All screens** and **Custom screens…** separate. Selecting a single display,
including the previous group's first screen, explicitly switches to that screen.
Quality/FPS changes preserve the chosen group. All screens selects the currently
connected displays; it does not automatically start recording future connections.

## Recording overhead (build 085)

UI animation and scrolling share one per-thread frame clock with a native timer
fallback when background WPF composition slows down. A timer-resolution request
exists only while an interaction is animating and is released at idle. Gallery
scrolling queues paints rather than synchronously repainting inside frame callbacks.

NVIDIA recording reuses up to two direct NVENC sessions per selected monitor,
instead of recreating the encoder and GPU converter every three seconds. Each
segment still starts with an independent IDR/SPS/PPS; hardware time stays monotonic
and MP4 sample times remain local. Failed sessions are discarded. Pools drain
before the capture device/platform is released. This retains a bounded amount of
GPU/session memory until recording stops, trading repeated driver setup for reuse.
Intel/AMD hardware encoding is unchanged.

GPU conversion caches at most four input views and reuses its stream descriptor.
Audio pruning runs when the next segment actually expires, a retention setting
changes, or a pin is released. Temporary PCM uses normal stream flushes rather
than forcing disk-cache writes at every segment boundary. Quality, FPS, selected
screens, microphone timing and replay duration are unchanged. Synthetic setup and
allocation improvements do not establish an in-game FPS gain; other simultaneous
recorders and multi-screen capture still add load.

## Screens, duration and motion (build 084)

Choose **Recording display → Custom screens…** on Home/Clips, in Settings, or
from the tray Display menu. Select one or more connected screens. Save Clip and
the primary shortcut snapshot every selected screen and create separate,
screen-labelled MP4s. Each screen has its own capture/encoder/audio timeline;
unsupported encoder-session capacity fails visibly and cleans up every session.
More screens increase GPU, memory and temporary-storage use. The generated-video
first-run compatibility probe still checks one encoder, not simultaneous capacity.

**Duration → Custom…** accepts 1 second through 24 hours. The selected duration
is persisted and used by Save Clip, the primary shortcut and the tray's Configured
duration action. Audio/video buffers retain the requested history, with at least
five minutes retained for the fixed duration shortcuts. Increasing duration does
not restart capture, but additional history must build from that point. Estimates
include every selected screen; temporary PCM/segment storage can exceed final MP4 size.

Latest clip PiP follows new **recorded** clips and loads them paused, including
when another clip was playing. Press Play to watch. Edited/share copies don't
replace the latest recording. Its Home icon has the same unboxed PiP treatment
as System & storage.

Customisation uses an animated palette icon and eight independent indicator colour
presets. Sidebar/subsection highlights move on click; page changes use eased
crossfades without rescaling text. Motion follows compositor frames, with a native
timer fallback for the recording-only overlay. Reduced motion remains respected.

The Clips gallery scrolls its owner-drawn viewport without native pixel copying.
It prepares/resizes thumbnails off the UI thread, caches complete card rasters,
prefetches nearby rows and bounds its in-memory images to 128 cards. Hover playback,
selection, keyboard navigation, accessible names and the native scrollbar remain.

## Home controls and save sound (build 083)

The pencil icon on Home enters arrangement; each visible card has an × to hide
it without deleting clips. Restore individual cards in Customisation → Home layout,
or use Restore Home widgets if all cards are hidden. A checkmark finishes editing.
Customisation → Indicator has Recenter indicator beside the placement preview,
returning it to top centre while preserving rotation, colours and size.
Arcade is the default confirmation sound for new/reset preferences; saved sound
choices remain respected.

## Indicator corner placement (build 082)

Indicator positions now anchor the visible silhouette instead of its transparent
animation canvas. Collapsed and expanded indicators reach all screen corners,
including when rotated. The preview uses the same alignment calculation, and
save animations retain a fixed window while the visible shape stays anchored.

## Customisation studio (build 081)

Customisation has four separate sections: Appearance, Indicator, Home layout and
Sounds. Light mode uses warm paper cards, a stone sidebar, soft input surfaces
and darker accents. Eight theme presets include Canvas, Matcha, Porcelain,
Rose milk, Espresso, Tidal, After hours and the original Night toast.

Rotate the whole indicator from -180° to 180°, with monitor-safe positioning.
Home's interactive diagram shares the real layout rules: drag cards, hide widgets,
choose full rows, and preview compact or desktop layouts. Four layout presets
and four indicator presets provide starting points without changing capture.

Save sounds include Soft chime, Pop, Arcade and Windows notification. Import a
WAV, MP3 or M4A up to 8 seconds and 20 MB; it is copied into the per-user Sounds
folder as bounded PCM WAV. Moving the original is safe. Preview/Stop is explicit;
cue volume applies to built-in and custom audio, with Windows controlling its own cue.
Existing appearance settings migrate with defaults for the new options.

## Customisation and live latest-clip window (build 080)

Customisation adds Dark/Light/Follow Windows themes, custom accent/background
colours and a draggable recording-indicator placement preview. Indicator shape,
colours, opacity, size, waveform, pulse, save notices/sound and visibility are
configurable. The real overlay remains click-through and capture-excluded.

Home widgets can be reordered, hidden or given a full row. Arrange Home exposes
drag handles; the page also provides keyboard move controls and restore defaults.
The latest-clip PiP button opens independent muted playback with debounced live
updates, including while the main window is hidden. Playback is suspended before
renaming/recycling its file, and the watcher follows storage-folder changes.

Appearance is atomic per-user data in `appearance.json`, separate from capture
preferences. Theme/layout changes do not restart recording or clear history.
See [component notes](design/Customisation.md).

## Distribution preview and first-run setup (build 079)

Targets .NET 10 LTS, published self-contained for Windows 11 22H2+ x64. First-run
setup checks generated-video hardware encoding in an isolated, time-limited process,
then offers display, profile, microphone, folder, shortcut and recording-on-open choices.
No screen or microphone capture starts during setup; new-user microphones default off.
Incomplete setup stays pending; existing users retain their startup behavior. Settings
can change recording-on-open, and Help reopens a read-only tour.

See [distribution readiness](Packaging/DISTRIBUTION.md) for support boundaries,
package verification and the outstanding signing, licensing and real-machine test gates.
This is an unsigned preview, not a universal-PC performance certification.

## Cold-start transitions and sliding tools (build 078)

The sidebar arrow now moves and rotates with the sliding edge instead of crossfading between two positions. The editor's right tools panel uses the same slide and synchronized viewport resizing, including rapid reversal. The decorative bread above Share clip is removed, leaving more space for editing tools.

The compositor's native handle is created while hidden, with its HwndTarget background explicitly themed. Rendering is committed through DWM before exposing or changing native pages. This fixes the full-window white first-use frame reproduced in display recordings. Fresh-process recordings tested both first-collapse and first-page navigation, including page-heading order and blank-frame checks.

## Sliding sidebar and shortcut footer (build 077)

The sidebar opens and closes with a 340 ms eased slide. Its divider and content viewport move together; responsive layouts blend briefly while resizing, and the live controls settle at their final bounds. New compositor layers present before the animation clocks start, avoiding the first-frame upload hitch. Rapid reversals resume from the current edge; resize, hide and reduced motion release the cover safely.

The footer reads **[mapped shortcut] saves replay**, updates immediately after remapping, and stays independent of the Save Clip duration selection. The shared refresh icon now uses a clockwise arc with a correctly aligned arrowhead.

## Clips library and 4K (build 076)

Choose **Select** on Clips to mark videos, **Select all**, or **Select all non-edited**. Selections apply to the current search results; filtering removes hidden selections. **Delete selected** asks once, then moves those files to the Recycle Bin. Edited classification follows the existing `Edit-` filename convention. Ctrl+A selects all while the gallery has focus; Escape leaves selection mode. Selecting cards suppresses hover playback and editor opening.

**Open folder** uses Windows Shell item IDs to reveal the selected video (or newest result) at its physical location, including redirected AppData paths. Thumbnail loading now prefetches nearby rows through two bounded priority workers, keeps 128 images in memory and reuses up to 512 thumbnails on disk. Painting visits only visible cards; hover playback pauses during smooth scrolling and repaints only its card.

**Ultra · 4K (2160p)** records up to 3840×2160 at 50 Mb/s and 60 FPS. Smaller displays retain their native resolution. 4K edited copies retain their resolution; Discord compression presets remain unchanged. The selected Clips icon has a subtle bob, tilt and squeeze loop; inactive icons remain still and reduced motion is respected.

## Hover autoplay (build 075)

Hover over saved video cards on Home or Clips, or the video in Home’s latest-clip panel, for a muted autoplay preview. Playback starts after a short 200 ms hover and loops while the pointer stays there. Moving away restores the thumbnail; switching pages, hiding or minimizing the window releases playback. Clicking still opens the normal editor.

One shared native player serves the window. Reusable preview frames are capped at 640×360 and about 30 FPS, preserving the existing painted card layout and click targets. Unsupported/unavailable videos retain their thumbnail. Hover playback does not modify saved files, recording settings or export quality.

## Softer dock corners (build 074)

The dock outline uses a pixel-aligned inset stroke, with its gold highlight fading around the corners instead of being cut by a hard path clip. This preserves the top accent while blending curved edges into the canvas.

## Consistent Home and Clips headers (build 072)

Build 073 also shows the same live Recording/Standby status tag beside the Clips heading. It reuses the existing status control and the shared header spacing.

The dashboard heading is **Home**, with “Capture your best moments with instant replay.” underneath. Home and Clips share the same title-row minimum height, subtitle spacing and margins so the capture dock stays at the same vertical position during navigation.

## Smooth page transitions (build 071)

Home, Clips, Settings and clip opening now fade at native pixel scale. The outgoing frame is presented before page controls change, avoiding empty-cover flashes and bitmap text shimmer. Native video is included explicitly in transition snapshots. Visible gallery thumbnails and Home posters prepare behind the cover for up to one second, so ordinary cold loads do not pop in at handoff; slow files can continue loading afterward. Rapid clicks retarget the current frame, and resizing cancels stale covers. Reduced motion remains supported.

Validation evidence is in `gameplay-validation/20261101-071-navigation`: compact/maximized navigation checks, render-callback pacing, and an actual approximately 120 FPS display recording with frame analysis. Callback timing is not a GPU presentation or game performance measurement.

## Video magnifier (build 069)

Build 070 makes **Ctrl+wheel** zoom toward the point under the cursor: scroll up to zoom in and down to zoom out. The source point stays under the cursor through interrupted animations, with framing clamped to the video edges. Black margins are ignored. The result remains part of exported framing.

Open a clip and choose **Magnify** in the editing tools: Fit, 125%, 150%, 200%, 300% or 400%. Drag the zoomed video to reposition it; click the video and use arrow keys for smaller adjustments. Ctrl+wheel changes zoom, and Ctrl+0 or the Fit button restores the full frame. Zoom transitions respect reduced motion and keep playback running.

This framing applies to the whole trimmed selection in **Export copy** and **Share clip**. Exports use the existing GPU crop pipeline, retain the selected pixels without upscaling, and keep the original file. Zoom resets when opening another clip. The existing Crop video tool remains available for custom rectangles.

## Plain sidebar arrow and Save Clip label (build 068)

The sidebar collapse/expand arrow has no button box, with hover/press feedback and a keyboard-focus underline. Its 32×32 target fits within the sidebar in both states. The main save action now reads “Save Clip,” with matching help, empty-library and indicator hints.

## Reference Clips icon and configurable save folder (build 067)

Clips now uses the supplied bread-clip image with a transparent background and cutout. Selected icons keep its toast colour; inactive icons remain grey. The recording-start status has no mascot and reads “Alt+S · Save replay” without a duration number (using the configured shortcut).

Choose **Settings → Storage & shortcuts → Change folder** to select the default location for new clips. The app validates write access, saves the setting and updates the library/storage views without restarting capture or clearing replay history. Existing clips stay in their original folder. Complete/reset any unfinished clip edits before changing folders. An unavailable configured folder at startup falls back to the original local Clips folder with a warning; its saved preference is retained for retry.

## Cleaner gallery and wider compact waveform (build 066)

The gallery no longer overlays “Scroll for more clips” on its bottom fade. The collapsed recording indicator has a waveform twice as long and its green dot sits 11 logical pixels farther left, within the same tab size. Expanded layout, live-audio response and motion remain unchanged.

## Home greeting (build 065)

The Home page heading now says “Welcome to Bread Clip!” on launch and after returning from another page.

## Smoother expansion and live audio activity (build 064)

Edge Tab keeps fractional shape/dot/text positions throughout its animation and reuses a native drawing surface instead of allocating a bitmap/DC per frame. The “Clip saved” text fades at a constant size rather than resizing tiny glyphs during expansion. The toast-coloured dash is now a small waveform driven by captured gameplay, microphone and Discord activity after their volume settings. It samples the existing capture streams without opening another audio device, stays flat in silence and settles smoothly. Reduced motion leaves the waveform still. Dimensions, opacity, sound and capture exclusion remain.

## Softer expanded corners (build 063)

Corner rounding now grows with the tab's height, preserving the collapsed shape's proportions throughout expansion. The saved notice has roughly 9 px lower corners instead of a fixed 6 px at 100% scaling. Size, text, translucency and animation timing remain unchanged.

## Wider save notice with smaller text (build 062)

The expanded “Clip saved” tab is another 20% wider, rounding to 211×45 pixels at 100% scaling. Only its saved-message text is 20% smaller (8.8 pt instead of 11 pt), with the dot and label centered together. Height, resting size, opacity, smooth motion and success sound remain unchanged.

## Larger saved notice (build 061)

The expanded “Clip saved” notice is 33% wider and taller than build 060, rounding to 176×45 pixels at 100% scaling. Its text and dot remain centered. The resting tab, smooth motion, opacity and success sound are unchanged.

## Compact save confirmation (build 060)

Successful saves expand the resting 95×29 tab only to 132×34 pixels at 100% scaling. The notice shows just “Clip saved” beside the status dot, with no branding or shortcut subtitle. The existing smooth expansion/hold/contraction and Windows success chime remain; a separate notification balloon is omitted while Edge Tab provides the confirmation. Startup and manually requested recording details retain their full layout. Switching between details and the compact notice animates from the current size without snapping.

## Smooth save confirmation (build 059)

Successful saves now reveal “Recording saved” with a 440 ms eased expansion, a brief hold and a 360 ms contraction. The recording dot moves continuously, while the mascot and text fade/scale inside the growing shape. A fixed transparent canvas avoids native-window resizing on every frame. Interrupted transitions continue from the current shape; reduced motion shows the confirmation immediately. The existing dimensions, 60% background opacity, capture exclusion and click-through behaviour remain.

## Taller, less transparent recording tab (build 058)

Edge Tab's neutral background is now 60% opaque. Both states are 20% taller, rounded to 95×29 and 405×82 pixels at 100% scaling. The existing artwork is vertically centered with extra padding rather than stretched. Independent symbol opacity, smooth mirrored edges, pulse, input transparency and capture exclusion remain.

## Clearer recording-tab translucency (build 057)

Edge Tab now uses a neutral near-black background at about 41% opacity instead of applying 75% opacity to the entire window. Text, mascot and recording symbols compose independently, retaining their brightness as more of the desktop shows through. The border is softer and the shortcut uses brighter text for readability. High contrast retains an opaque background. The wider shape, smooth edges, pulse, input transparency and capture exclusion remain.

## Smoother, wider recording indicator (build 056)

Edge Tab is 25% wider in both states: 95×24 logical pixels compact and 405×68 expanded. Per-pixel alpha replaces the binary window region, smoothing the slanted edges and curved corners against the desktop. Plain charcoal at approximately 75% opacity, the green pulse, focus/input transparency and capture exclusion remain. The small surface is composed at the existing 20 Hz pulse cadence; there is no new timer or capture work.

## Stronger recording glow and matched slants (build 055)

Edge Tab now has a plain charcoal backdrop at approximately 75% opacity, with the glass gradient and reflective highlight removed. Both slanted sides and lower corners use mirrored geometry with the same angle. A wider green halo grows and brightens with the existing pulse, while the dot stays visible. Symbol/text layout, reduced-motion behaviour, capture exclusion and click-through behaviour are retained.

## Translucent Edge Tab and recording pulse (build 054)

The recording indicator now has straight vertical sides with small rounded lower corners. Its dark gradient, fine highlight and approximately 85% native window opacity give it a subtle glass-like finish without adding backdrop-blur dependencies. The green dot gently pulses over 2.2 seconds, using a small-area redraw at 20 Hz; tab layout stays still. Reduced motion keeps the dot steady, and hiding/stopping/disposal stops the pulse. High-contrast mode uses an opaque surface at creation. Capture exclusion, click-through behaviour and Windows-border fallback remain intact.

## Edge Tab recording indicator (build 053)

The selected second concept adds a small, steady tab at the top centre of the recorded display. It briefly expands when recording starts or a replay saves; the tray's **Show recording status** action reveals the current shortcut on demand. It never takes keyboard focus or intercepts clicks. The window is excluded from capture, so it does not appear in saved clips. At rest it has no animation or polling timer.

The tray host requests borderless access using Windows' documented API. Only an Allowed result and a successfully excluded indicator window enable borderless capture; otherwise the normal Windows border stays. If the indicator becomes unavailable during recording, the host restores the Windows border. Capture Off, failure and Exit hide the tab and stop its timers. Existing console/verification capture defaults keep Windows' border. No game injection or new dependencies were added.

Windows can show a one-time consent prompt. Full-trust portable apps may receive Allowed directly, as verified on this PC. Other capture apps can independently require Windows' border. The tab is a normal topmost desktop window; exclusive-fullscreen games may cover it. Gameplay performance impact and high-DPI/multiple-monitor hardware changes were not benchmarked in this update.

## Home cleanup (build 052)

Save replay now matches the dock's full height, with no toaster alongside it. Its hover shimmer, save notification and confirmation sound remain. Settings have more space around their dividers; the toast edge follows the complete rounded top. Home shows CPU/RAM values without graphs; the live-stats pop-out retains history charts. Latest clip keeps folder access in its three-dot menu, and Saved clips opens through its heading/card or the Clips sidebar instead of an Open library button.

## Replay Command dock (build 051)

The selected third dock concept separates recording status, display and shortcut on the upper row from quality, FPS, duration and estimated size on the lower row. Save replay remains outside the settings deck and spans both rows; its silver toaster and successful-save feedback remain intact. Compact and wide windows use the same hierarchy. Quality labels shorten based on the actual value space.

The recording control is a rectangular switch: its thumb slides right with the toast accent for On, and left with a neutral finish for Off. It keeps native keyboard/focus/accessibility behavior and changes state only after the recording owner confirms the operation. Busy operations disable it. Turning recording off still clears unsaved replay history; saved files stay intact. Capture, encoder and audio implementations are unchanged.

## Raised recording deck and responsive Home (build 050)

The recording settings now sit on a raised charcoal deck with a fine toast-colour rim. Save replay remains separate and runs one short, clipped shimmer when hovered. The effect stops on pointer exit, disable, hide or minimize and respects reduced motion.

Home includes an additional recent-clip row (up to 15 clips), with a subtle cached thumbnail blur/fade at the bottom while more content remains. Scroll to reveal the full cards; the fade clears at the end. Captions and images use the same viewport coordinates when scrolling. Audio and System & storage now have separately rounded, responsive sections, aligned device fields and chart captions. The PiP icon opens the existing independent live-stats window. Capture, encoding and export behavior are unchanged.

## Quiet Studio layout and Bread Clip branding (build 049)

Home follows the selected first concept: Saved clips is the primary area, a smaller latest-clip preview sits alongside it in wide windows, and audio/system/storage information sits below. Narrow windows move the preview above the gallery and stack the utility groups. The same typography, palette, controls and navigation apply at both widths. Short windows scroll the Home content instead of shrinking text or covering persistent controls. Open library retains the full collection.

The shared recording toolbar uses a tighter 64-pixel field/action height. Save replay stays separate after Estimate, with recording control, configurable shortcut and toaster feedback intact. Thumbnails use proportional cover crops for their card slots; the recorded and edited video is unchanged. Existing native icons, mascot artwork, Inter font, hover/press feedback and route transitions are reused.

Window titles, tray menus, notifications and portable package branding now say Bread Clip. The new ZIP is `BreadClip-win-x64.zip`. Existing executable names, single-instance identity, settings and clips paths remain compatible, so renaming the app does not create a second recorder or move user data. Capture, audio, encoder, replay/export behavior and shortcuts are unchanged.

## Compact controls and independent live stats (build 048)

The toolbar's Shortcut control changes the global 30-second replay shortcut without restarting capture. Choose Ctrl or Alt with a letter, number or function key. The native hotkey thread registers the replacement before releasing the current binding, so conflicts retain the working shortcut. Preferences, Help and status hints use the chosen combination; other duration shortcuts remain unchanged.

Narrow toolbar fields abbreviate the selected quality to its resolution and duration to `30 s` or `1 m`–`5 m`. Dropdown lists retain full preset names. A top sidebar arrow manually collapses or expands navigation; automatic sizing remains the default until used. Settings fields share short hover transitions, and the Record switch uses a rounded square with toast-colour On and neutral Off states.

System & storage opens a separate live-stats window with an optional Keep on top control. The existing sampler continues while either window is visible and stops when both are hidden/minimized/closed. This is a normal desktop window, not an injected game overlay; exclusive-fullscreen games can cover it. CPU remains the recorder's share of total logical CPU capacity, not measured game FPS impact. The window also retains private-memory, profile and encoder details.

The clips bar now shows `clip bytes / (clip bytes + available free bytes)`, excluding unrelated files on the drive. Free space is still shown as a byte value. Chart time labels have a separate gap below their traces.

## Recording controls and system tracking (build 047)

Home's latest-clip preview no longer has ambient lighting, and Open library uses a text-only button. Save replay and its toaster sit outside the settings group, which ends after Estimate. The shared toolbar includes a recording switch: Off stops capture and clears unsaved replay history; On starts a fresh buffer on the selected available display. Saved files stay intact. Settings can be applied while off without starting capture. Launching the app still starts recording automatically.

System & storage shows the last minute of recorder CPU and working-set RAM, using the existing visible-window metrics timer and at most 61 samples. Gaps in sampling remain visible. The storage bar distinguishes clip space from other drive use and free space; drive usage is not all attributed to the recorder. These metrics do not measure gaming FPS impact.

## Larger Saved clips (build 046)

The latest-clip panel is smaller, with roughly 40% of the main column now allocated to Saved clips. Its larger heading and Open library action accompany up to three directly openable thumbnails, using a compact variant of the existing gallery. Full browsing, keyboard access, metadata, cancellation and thumbnail cleanup remain available. The main Clips gallery keeps its existing layout.

## Clearer text and simpler Home (build 045)

Settled text uses Windows' native ClearType renderer, with label measurement using the same renderer to avoid clipped headings and wrapped settings notes. Opacity and transformed text retain the existing compositing path. The bundled Inter font and theme remain in use.

Home groups the latest clip with a compact library summary, alongside audio devices and combined system/storage information. The duplicated recent-clips list is removed; Open library still provides the complete list. The layout keeps two columns in smaller supported windows, hides the redundant Home subtitle, and shows microphone Apply/history-clearing information only when an input change is pending. Capture settings, estimates, Save replay, folder access and detail routes remain available.

## Microphone continuity (build 044)

Microphone packet timing now follows the WASAPI device sample position, anchored to capture QPC at startup and actual discontinuities. Per-packet QPC jitter no longer inserts silence or drops contiguous microphone samples. Device-position gaps retain missing time; resets establish a new anchor. Playback/gameplay/Discord capture paths are unchanged. Existing recordings keep their original audio; missing samples in older clips cannot be recovered by this fix.

## Sharing file paths (build 043)

Drag and Copy file resolve the completed export's physical path from an opened file handle before creating the Windows file-drop payload. Packaged launchers can redirect individual AppData files even when their parent directory resolves normally; external apps such as Discord need the physical file location. The transfer checks the measured positive file size and upload budget again. Voice export Copy uses the same path resolution. No file upload happens automatically.

## Direct NVIDIA encoding (build 041)

On NVIDIA capture adapters, recording, editing and compression now use the direct NVENC H.264 API. This bypasses `nvEncMFTH264x.dll`, the native Media Foundation wrapper implicated in three recorder crash dumps. Other adapters retain the existing Media Foundation encoder selection. NVIDIA initialization failures are reported rather than silently falling back to that wrapper or software encoding.

Windows.Graphics.Capture textures pass through a D3D11 video processor for scaling/cropping and BT.709 NV12 conversion, then into one registered NVENC surface. No raw capture frames are copied to managed memory. Only compressed H.264 bytes pass to Media Foundation's MP4 muxer; Media Foundation still supplies decoding and AAC. Software-decoded input to editing/compression requires one native NV12 upload.

The managed MIT-licensed `Lennox.NvEncSharp` 2.2.0 binding adds about 157 KiB and requires an NVIDIA driver supporting NVENC API 12.2 or newer. It uses the installed System32 driver API; CUDA helper/native binaries are excluded. Encoding uses P1, CBR, no B frames or lookahead, and synchronous submission to keep surface ownership bounded. This favors capture latency; compression throughput may be lower than the previous asynchronous MFT path. Frame-rate/profile limits remain unchanged. Gameplay stability and game performance are separate measurements; passing short regression checks does not establish either.

See [crash evidence and validation](gameplay-validation/20261030-cod-crash/report.md).

## Content motion (build 031)

The current motion system supersedes the historical timing notes below. Home/Clips/Settings use 220 ms content transitions with 12 DIP directional travel; clip open/back use 280 ms and a restrained 0.985 depth scale. A 200 ms sidebar pill moves behind persistent native buttons. All share cubic-bezier (0.22, 1, 0.36, 1), with no bounce. Layout, palette and typography are unchanged.

The existing WPF compositor blends UI snapshots instead of repainting full-page bitmaps on a WinForms timer. Outgoing content remains until ready; rapid navigation replaces the active transition. Cached thumbnails, library scroll and selected-clip focus survive back navigation. Press feedback is shared, ordinary text updates do not animate, and reduced motion disables transforms. Recording/encoding remain unchanged. See [motion tokens and behavior](Tray/Theme.md) and `Verification/NavigationMotionChecks.cs` for route, interruption, compositor-pixel and continuity checks.

## Solid dark surfaces (build 027)

Glass transparency has been removed. The main background, sidebar, panels, status bar and native title bar use solid dark surfaces, with Mica/acrylic disabled. Toast accents, the original Codex pet and existing functionality remain unchanged. See [Tray/Theme.md](Tray/Theme.md).

## Toast accent palette (build 025)

The shared accent tokens now use warm wheat `#E2B36F`, lighter crumb hover `#F1C98B`, toasted pressed `#C5924F`, selected navigation `#EFC68D` and crust chart detail `#A57A46`. Buttons, links, selection, focus and progress/chart indicators inherit the palette. Charcoal surfaces, the original Codex pet, green recording status and all behavior are preserved.

## Codex pet mascot (build 024)

The caption/app icon and the single mark above Share now use the original idle sprite of the user's selected Codex cloud pet. This supersedes build 023's generated toast artwork. The three-page redesign, placement limits and all behavior are preserved. Only a small static PNG/icon is embedded; the original sprite sheet stays in project sources. See [asset provenance](Tray/Assets/README.md).

## Three-page UI refinement (build 023)

- Home, Clips and Edit Clip share the Carbon + Purple shell, page-heading scale, 12 px panel treatment and aligned content edges. Native Windows caption controls remain compact and preserve Snap, resize, maximise/restore and close-to-tray.
- The bread mascot appears as the small native caption/app icon and one 32 px mark immediately above Share. It is not added to page titles, dashboard widgets, library cards, thumbnails or captured video. [Asset provenance and prompt](Tray/Assets/README.md) are retained with the project.
- Clips has a flexible search field, stable sort/refresh/folder controls, a separate count/storage summary and a scannable thumbnail grid with clearer title/metadata hierarchy.
- The editor retains video, timeline/source sliders, trim/crop, file details and all export actions. A master-volume slider is bound to the existing percentage control without rounding imported gain values. The inspector shares the dashboard's quiet panel surface.
- Existing recording, replay, source audio, library, export, storage/performance calculations, shortcuts and preferences are preserved. No new runtime dependency; small branding resources are embedded.

## Carbon + Purple theme (build 022)

- The existing dashboard layout now uses carbon-black backgrounds, charcoal panels and one restrained purple accent. Shared C# tokens in `WindowTheme` own the palette; component roles and states are documented in [Tray/Theme.md](Tray/Theme.md).
- Selected navigation uses a 12% purple surface. Primary buttons have explicit default, hover and pressed colors; inputs remain neutral with focused/open purple borders. Metadata is grey; charts and active indicators use desaturated purple. Video and thumbnails keep their original colors, and recording status stays green.
- Feedback uses 140 ms ease-out transitions and page reveal uses 160 ms, with no bounce or card scaling. Media loading remains covered and cancelled transitions release their surfaces.
- Recording, clips, audio, storage/performance calculations, shortcuts, saved preferences and backend behavior are unchanged. No new dependency.

## Restrained Windows dashboard (build 021)

- Permanent Home / Clips / Settings sidebar with local Help; it collapses to icons on smaller windows. Native Windows caption controls preserve resizing, maximise/restore, Snap and close-to-tray.
- Blue-black palette, one blue accent, quiet borders and consistent Segoe / Fluent icon controls. Home has a compact header, labelled quality/FPS/duration/display selectors and a clear Save replay action with its bitrate-based estimate. Pending recording changes still require Apply and keep the existing restart safeguards.
- The recent clip dominates the 65/35 layout, with a bounded 960 px real thumbnail, play affordance, duration, dimensions, size, folder access and clip actions. The secondary stack contains the library, recorder CPU/RAM and storage; narrow windows stack the panels without overlap.
- CPU and working RAM describe this recorder process. RAM also shows its fraction of physical memory. Game FPS impact remains explicitly unmeasured. Storage continues to use the actual completed-file scan and drive capacity.
- The bottom status bar reflects recorder state, shortcut, local storage and active profile. Navigation retains the covered loading transitions; hover and selection feedback is subtle, respects reduced motion and does not scale cards.
- Existing capture, save, audio, editor, compression and data bindings are retained. No new dependencies, telemetry or network service.

## Navigation timing fix (build 020)

- Navigation starts a 200 ms outgoing slide/fade on click. Native media opening waits for those UI frames; delayed media stays behind the loading cover. The completed page enters over 360 ms with a damped spring. Back navigation reverses direction.
- A temporary, non-activating owned native window covers the WPF video HWND throughout loading and reveal. It closes and releases snapshots on completion, cancellation, resize, hide or exit. Repeated navigation starts from the currently drawn composite and cancels stale load waits.
- This replaces build 019's delayed entrance-only animation. Capture and encoding are unchanged.

## Motion and layout polish (build 019)

- Navigation covers the header, titles and page together with a damped spring transition. The native video host still lays out once. UI snapshots support surfaces up to 16 million pixels (including 4K), release on completion/cancel, and respect Windows client-area animation and high-contrast settings.
- Wheel scrolling preserves velocity when retargeted. Gallery, settings and inspector share the same bounded, critically damped motion; scrollbar input stops wheel animation. No animation timer runs after settling.
- Search uses a rounded native edit wrapper. Toolbar/header/transport rows size to their controls; capture and library toolbars wrap when space is limited. Selection, toggle, navigation emphasis and text changes animate; playback clocks and live CPU details update directly.
- **Max quality** names the existing 1440p/28 Mb/s profile. Its 144 FPS cap and saved settings identity remain unchanged.
- The estimate immediately before Save replay uses the active video bitrate, duration, mixed AAC and retained source tracks plus 1% container allowance. Apply pending quality/FPS changes first. FPS is displayed but does not multiply the fixed profile bitrate. Available history, content and whole-segment boundaries affect actual size.
- CPU and RAM have separate headings, values and a divider in the load widget. CPU remains process utilization, not measured game FPS impact. Private memory remains in Performance details.

## Editor polish and 1440p (build 018, historical)

- Navigation and inspector changes lay out the native video host once. A short-lived UI snapshot surface covers loading and blends the completed layouts; live capture frames stay on the GPU and are never used for these UI snapshots. Snapshots are released after the transition, respect reduced motion, and are skipped for UI surfaces above four million pixels.
- Audio preview readers initialize off the UI thread. Newest-clip opening waits for media, waveform and audio setup before revealing the editor; fast navigation cancels stale loads.
- Dropdown, checkbox and volume-slider faces are buffered child surfaces. Their native keyboard/accessibility behavior stays in the original controls; native hover painting stays underneath the custom face.
- Settings use explicit rows, a visible Quality control near FPS, responsive text, a wrapping folder path and bottom padding. Text measurement matches GDI+ rendering; UI checks cover 1060 × 760 and 1360 × 920 client sizes and scrolling to the last row.
- The live load widget and its details show working RAM and private memory alongside CPU. CPU remains a process-utilization reading, not measured game FPS loss.
- **1440p / 28 Mb/s** is available, up to **144 FPS** with this Media Foundation H.264 backend. Other profiles retain 240 FPS. Selectors, tray choices, saved preferences and capture entry points reject unsupported 1440p/240 combinations before stopping an existing session. Smaller displays are not enlarged. Edited copies retain up to 1440p; Discord share compression remains capped at 720p/30 FPS.
- Verified: 60/60 regressions; native capture/decode at 30/144/240 and 1440p/144 caps; single-size-change inspector transition; fullscreen/playback/trim, source audio, edit export, settings layout, input and cleanup checks. Windows/DPI combinations beyond those reviewed are not certified.

## Dashboard and glass update (build 017)

- Home has four different-size, clickable widgets: saved video count, latest clip, live recorder CPU, and clips storage. Performance and Storage open detail pages; latest opens its paused editor. Saves refresh the library and latest clip.
- The main client area uses Windows 11 compositor acrylic with a dark tint. Alpha-aware native containers and text keep the backdrop visible across the content, while tools and inputs stay readable. Small GDI UI surfaces are made opaque for DWM; captured video still stays on the existing GPU pipeline.
- CPU sampling uses process CPU delta / elapsed time / logical processors, updated once per second while the window is visible. **This is recorder CPU usage, not measured game FPS loss.** Performance details also show working/private memory, capture cap, profile and encoder.
- Storage scans completed MP4/M4A files without recursion or following linked files, off the UI thread. It displays folder bytes and drive free/total capacity. Scans do not overlap and refresh on library changes and every 30 seconds while visible. Inaccessible storage shows an unavailable state.
- Home, Clips and Settings navigation use short ease-out transitions; wheel scrolling is eased for gallery, dashboard, settings and inspector. Animation timers stop when complete/hidden and respect Windows menu-animation/high-contrast preferences.
- The editor tools arrow transitions between inspector layouts; video and timeline expand. Video fullscreen uses the same player, retaining position, audio gains and trim bounds. F11 toggles it; Escape or the fullscreen icon exits. Window hide/exit/navigation restores the player before releasing it.
- Trim handles show the horizontal resize cursor. Number/spin controls share the dark rounded style. **Edited first** groups generated `Edit-` files before other clips, newest within each group. Renaming away that prefix removes the grouping.
- No new package, background trace, game benchmark or capture-path change was introduced. Glass appearance follows Windows transparency support/settings. Other DPI and screen-reader combinations are not certified.

## Status

- Implemented: a native clip library (automatic paused preview, trim/crop/audio editing, play, rename, delete through Windows), display/FPS/audio-level settings, local compression and copy-file sharing for Discord, display selection, WGC capture, GPU-backed hardware H.264 encoding up to 1440p/144 FPS or 1080p/240 FPS with 30 / 60 / 120 / 144 / 240 FPS presets (default 30), the fixed 30-second console test, five-minute rolling storage, all six replay durations, H.264 MP4 remuxing, WASAPI system/process audio and microphone capture, tray menu, global hotkeys, structured logs, and resource cleanup.
- Verified: playable short and five-minute replays, 60 regression checks, export failure/retry, capture size-mismatch/closure cleanup and fresh-session recording, tray save/exit and frame-rate changes at 30/144/custom 47 FPS, and immediate/concurrent hotkey disposal. A ten-minute pooled-buffer run at 30 FPS and six-minute desktop runs at the 144 FPS cap completed with fully decoded five-minute replays and bounded retention. The latest two-hour run decoded 37,814 frames at 125.9 FPS, recovered through 21 deferred timer rotations, retained a bounded five-minute buffer, and cleaned up normally; see [memory and retention results](Verification/BufferMemory.md). Historical maximum-cap runs predated removal of frame-rate padding. One off/on/off presentation comparison also completed; broader performance claims remain unverified.
- Remaining validation: intermittent action-to-sound timing anomalies and encoder setup delays; a controlled gameplay comparison with known settings/frame cap; slower memory-growth investigation beyond the successful two-hour observation. Forced GPU-reset validation is deferred by user choice. Audio-device invalidation now reports the unavailable endpoint and restart guidance; automatic audio recovery is not implemented. Current latency reporting measures sink submission time, not hardware encode latency.
- Deferred: forced GPU-reset validation, NVENC/AV1. Device failures use stop-and-report paths; native GPU-reset behavior remains unverified and automatic restart is not implemented.

A [two-hour maximum-cap run](gameplay-validation/20261022-154732-two-hour-desktop-144/report.md) completed with bounded retention and clean shutdown. Working set averaged 162.8 MiB early and 169.9 MiB late; private memory rose from 297.7 to 317.2 MiB. It reproduced rare encoder setup stalls and exposed a zero-duration terminal video packet. That encoding defect is fixed and covered by native encoder/remux and tray checks; the stricter verifier rejects the old replay. Two subsequent repeats exposed audio-device invalidation and a timer admission timeout, both documented with their fixes. The latest [two-hour run](gameplay-validation/20261022-202657-two-hour-timer-deferral-144/report.md) completed with full H.264/AAC replay decoding, zero recorder errors, and clean buffer removal. Native setup/finalization stalls remain unexplained.

The first rolling segment now starts at its first captured frame's timestamp. This fixes a reproduced startup A/V offset caused by MP4 rebasing that frame to zero while audio still used recording-start zero. A controlled 250 ms delay preserves all three video timestamps, synthetic AAC onset is within 1.2 ms of the expected position, and the follow-up desktop marker check passes. See [the fix and verification](Verification/AvMarkers.md#first-segment-origin-fixed-22-october-2026). The historical intermittent midsegment anomaly remains unconfirmed.

## Thumbnail library and waveform editor

The library opens as a responsive grid of large real video thumbnails with duration,
date and file size. Search and newest/oldest/Edited first sorting help find a clip. Click a card
(or press Enter on a keyboard selection) to open a paused, large preview and inspector.
Back to library preserves selection; Previous/Next switches clips.

The editor uses a compact Back header, a larger video with its timeline directly
below it, and one full-height tools sidebar. Share clip and Export copy stay at
the top; trim, crop, master audio and file details scroll beneath them. Rename
and Delete remain at the bottom. Back returns to the library without stopping
recording. Native minimise, maximise/restore and close controls are available;
close hides to tray, while Exit stops recording. Quality/FPS and Save replay are on the library screen, and hotkeys
remain available while editing.

The timeline shows actual decoded audio peaks. Click or drag to scrub, drag the
video-range handles to trim, and zoom 1x–16x with horizontal scrolling for finer
work. Arrow keys step one source frame; Shift+arrow steps one second. The inspector
supports wheel scrubbing over the timeline: down advances one frame, up goes back,
with partial wheel deltas accumulated and positions clamped to clip bounds. Stepping
uses sorted compressed-frame presentation timestamps, including variable-rate clips,
without decoding raw video for the index. The index is bounded to one million frames.
The inspector
also provides trim times, crop drawing, clip gain and a persistent Export editable copy
action. Playback always respects the current trim range; Play at its end restarts
at the trim start. Secondary actions use native Fluent icons with tooltips and
accessible names; save/share actions keep short captions.

The shared native controls use charcoal surfaces, a muted blue accent and rounded
dropdown fields with native popup lists and keyboard/accessibility behavior.
Windows 11 supplies tinted acrylic across the main background; dark tool surfaces
and alpha-aware controls preserve readability. No application blur loop or new dependency is used.

### Voice export

Choose **Export voice** in the editor. Select Microphone (the default when captured),
another retained source, or Final mix. Choose Small / Balanced / High compression
(96 / 128 / 192 kb/s AAC). The new M4A contains audio only, using the current trim,
source levels and master gain. Outputs are saved as `Voice-*.m4a` in the clips folder;
Copy file puts the exported file on the clipboard for pasting into a chosen chat.
The video library lists MP4s; voice files are available through Open clips folder.
Old mixed clips cannot isolate microphone voice. Estimates exclude container/padding
overhead; actual size is shown after export. Originals remain untouched, cancellation
removes owned partial output, and app exit awaits export cleanup.

New replays retain separate **Gameplay / apps**, **Microphone** (when captured),
and **Discord** (when connected) AAC tracks inside the same MP4. Each waveform
has its own 0–200% slider and mute button. These controls affect preview and the
exported mix; original source tracks survive editing for later adjustments.
The master gain applies to their sum. The player volume affects listening only.

A first mixed AAC track provides normal playback compatibility. A bounded ISO
BMFF UUID box stores source names and default gains; no sidecars are required.
Windows prefers higher-bitrate audio, so the 192 kb/s compatibility mix is above
the retained 128 kb/s sources. Source-reader indices are verified before publishing.
Discord compression explicitly uses the saved mix and emits one audio track.

Older MP4s still show **Mixed audio**: their individual sources cannot be recovered.
Discord users remain combined in the Discord source; this does not separate speakers.
Silent, missing, loading and failed-waveform states are explicit.

Thumbnail decoding is serialized and limited to requested visible cards with a
48-image cache, released when the gallery is hidden. Only one poster frame per
requested clip is copied to CPU memory. Waveforms use PCM packet analysis with
bounded peak bins (at most 60,000 per track); raw audio is not retained. Switching
clips or hiding cancels analysis; exit waits for native readers. These are offline
library operations and do not change the capture-to-encoder GPU path.

## Editing and quick recording controls

Recording quality and FPS are visible above the library. Choose Compact (up to 720p/4 Mb/s), Balanced (up to 1080p/8 Mb/s, the previous default), or High (up to 1080p/20 Mb/s), plus 30 / 60 / 120 / 144 / 240 FPS, then Apply quality / FPS. Smaller displays are not enlarged. A quality/FPS change restarts recording and clears unsaved history; existing clips stay intact. Both settings are remembered. These are capture bitrate targets; driver rate control and scene complexity determine actual file size.

Click a thumbnail to open the dedicated editor. Enter start/end seconds or use **In / Out** at the playhead. Normal Play stops at Out and restarts at In. Enable **Crop video**, then draw the retained rectangle; edge fields set percentages. Reset restores the full frame, interval and default audio levels. Waveform sliders adjust each saved audio source; **Master %** adjusts their sum. The player-volume slider only changes listening volume. Summed PCM saturates safely instead of overflowing.

**Export editable copy** writes a new `Edit-...mp4`, preserving the original and its retained source audio. Frame-accurate trims and crops use the shared GPU-backed Media Foundation transcoder, hardware H.264 policy and AAC. Edited output stays within 1080p and the source's nominal FPS (capped at 240). AAC padding can add about one audio packet at the end. Cancellation removes owned partial output; exiting waits for it. Recording levels in Settings apply to future replay saves; waveform levels edit the opened clip.

Preview mixes selected sources on demand using Media Foundation PCM readers,
the existing NAudio resampler and WASAPI output. Readers and buffers are bounded;
pausing stops audio output, and switching/hiding releases readers. Recording's GPU
video path is unchanged. Additional source AAC encoding happens during save/export.

Verification: `audio-tracks-smoke <source.mp4> <new-evidence-directory>` checks
three distinct tones, mono/44.1 kHz conversion, live source gains, the default-player
mix, retained tracks after trim, original preservation and cancellation. Native
window checks cover ordinary Play stopping/restarting at trim bounds and real
capture/save at 30, 144 and 240 caps. See [track-editor evidence](gameplay-validation/20261026-track-editor/report.md).

Verification: [preview editor and quality evidence](gameplay-validation/20261026-preview-editor/report.md).

## Recording levels and Discord sharing

Settings provides independent 0–200% recording levels for gameplay/other applications, microphone and Discord. Apply volume changes without clearing history; each save snapshots the current levels. They do not change listening volume or separate audio already mixed into an existing MP4. Mixing and AAC encoding happen only during export; video stays compressed.

Start the desktop Discord app before recording, or start it and Apply recording settings to reconnect. Windows process loopback captures its process tree separately and excludes that tree from the gameplay/other-apps stream. The latter includes all other playback, rather than only a selected game. Process clients initialize and run in the MTA, independently of the native STA window. If Discord closes/restarts, recording stops with reconnect guidance. Browser Discord and multiple Discord process trees are unsupported. WASAPI exposes Discord's combined output, so individual speakers must be adjusted inside Discord.

Select a clip → **Share clip**. The redesigned dialog defaults to **Discord free · 20 MB**, targeting at most **19.5 MB** for headroom. Discord's [official File Attachments FAQ](https://support.discord.com/hc/en-us/articles/25444343291031-File-Attachments-FAQ), checked 30 October 2026, says free accounts now have a 20 MB maximum (since August 2026), with some account experiments. Choose **Custom size** for a different decimal-MB limit (1–500). This is a documented preset; the recorder performs no online/account check.

Choose **Smaller / Balanced / Higher detail** for up to **480p / 720p / 1080p**, all capped at 30 FPS. Smaller uses a lower bitrate budget; the other choices prioritize detail at their resolution. Long clips may use lower resolutions to fit their bitrate, and small sources are never enlarged. The local Media Foundation pipeline retains GPU decoding/copying and the hardware H.264 policy with 96 kbps AAC. The actual finished size is measured and retried up to three times; impossible targets fail clearly. Originals are preserved, destinations are never overwritten, and cancellation removes partial files. An already-small mixed-only original is reused only if it also fits the selected resolution/FPS cap. Editable clips always produce a mixed-only share copy, excluding muted retained sources. Share first exports current trim/crop/audio edits.

During compression, the bread mascot changes from pale dough to golden toast with the real progress. Short progress/reveal transitions and restrained heat lines respect reduced-motion settings; animation stops hidden/minimized/idle. Completion replaces the cooking view with a bounded thumbnail and actual file size/dimensions. **Drag that card into Discord**, or use **Copy file** and paste with Ctrl+V. Both paths expose one completed local file through Windows' file-drop format and revalidate its path and measured size; changing settings clears the stale ready state. You choose when and where to send. The app does not log in or upload/send automatically. Compression adds GPU/disk work only while requested.

Export isolates decoded DXGI video surfaces in the existing eight-sample GPU pool before submitting them to the writer. This prevents a hardware encoder from retaining the decoder's finite surface pool and blocking the next read. Copies stay on the GPU, preserve decoder array-slice indices, and wait at most five seconds for an export surface while checking cancellation. CPU-backed decoded samples retain their existing path. Capture/recording is unchanged.

Run `compression-smoke <source> <new-evidence-directory> [maximum-bytes]` with the verification executable to check a particular clip and upload limit (default 1 MB), full decoding, original preservation, overwrite protection and cancellation cleanup. The 71% compression-stall regression and 10 MB source-specific check are documented in [compression evidence](gameplay-validation/20261030-compression-hang/report.md).

Verification: [sharing/audio evidence](gameplay-validation/20261026-sharing-audio/report.md). Native process-loopback isolation, automatic paused preview, three recording levels and hardware compression have targeted integration checks; these do not certify per-speaker separation, gameplay impact or physical A/V synchronization.

## Build and run

Physical cable testing reproduced a missed monitor disconnect: Windows removed the selected display while WGC omitted its closure notification. Capture now watches native display-topology notifications and stops if the selected monitor disappears or its handle changes. Sent/posted notification delivery and cleanup pass regression checks. A user-confirmed cable test now passes, including resource disposal and incomplete-file removal; a fresh tray recording then saved and fully decoded after reconnection. A physical resolution-change test also stopped and cleaned up correctly, followed by a successful fresh recording. See [display-change evidence and fix](Verification/DisplayDisconnect.md).

Requires Windows 11 and the .NET 10 SDK (10.0.403, pinned by `global.json`; a copy is in `tools\dotnet10`, so use `.\tools\dotnet10\dotnet.exe` in place of `dotnet`). NuGet restores `Vortice.Direct3D11`, `Vortice.MediaFoundation`, and `NAudio.Wasapi` (plus their dependencies). No external codec executable is required.

```powershell
dotnet build .\InstantReplay.sln -c Release
.\Tray\bin\Release\net10.0-windows10.0.22621.0\win-x64\InstantReplay.Tray.exe
# Console proof of concept:
dotnet run --project .\InstantReplay.Poc.csproj -c Release -- 2 .\capture.mp4
dotnet run --project .\InstantReplay.Poc.csproj -c Release -- rolling 2 .\saves
# Optional recording cap, from 1 through 240 FPS:
dotnet run --project .\InstantReplay.Poc.csproj -c Release -- rolling 2 .\saves --fps 144
# To choose a display interactively while keeping a custom output path:
dotnet run --project .\InstantReplay.Poc.csproj -c Release -- .\capture.mp4
dotnet run --project .\InstantReplay.Poc.csproj -c Release -- rolling .\saves
```

The app opens its saved-clips window and starts recording the primary display. Selecting a clip automatically loads a paused preview; Play or double-click starts it, with pause, seek and preview-volume controls. Playback is released when switching clips, opening Settings, hiding, or minimising the window; Rename preserves the MP4 extension and refuses overwrite; Delete uses Windows confirmation/recycling UI. Settings applies display, FPS and microphone together. Microphone capture starts enabled; the microphone toggle is remembered. Its actual device or failure appears in the recording status. The native window uses a dark palette, rounded actions, and separate thumbnail-gallery/editor views. Open clips folder launches Explorer directly instead of relying on folder associations. Closing the window hides it and keeps recording; use Exit recorder to stop. Double-click the tray icon, choose Open Instant Replay, or launch the EXE again to reopen the existing window. Right-click its icon to select another display, save the previous 30 seconds through 5 minutes, open the clips folder, or exit. Exit waits for an active save to finish. The Settings page shows the resolved clips-folder path. Packaged launchers can redirect AppData into their local cache; the app resolves the physical directory for Explorer and media playback, preserving existing files. Clips are normally stored locally in `%LOCALAPPDATA%\InstantReplay\Clips`; structured logs are in `%LOCALAPPDATA%\InstantReplay\recorder.jsonl`. The tray registers `Alt+S` to save 30 seconds, and `Ctrl+Alt+F2` through `Ctrl+Alt+F6` for 1 through 5 minutes. A display or device failure stops recording and can be retried by selecting a display from the menu. Successful saves play the configured Windows confirmation sound and update a persistent Last clip saved time in the tray menu and tooltip. Windows can suppress notification banners during games; the sound follows system-sound settings. The yellow capture border indicates ongoing screen capture, not completion of a save.

For a portable Windows x64 ZIP with .NET included, run `.\Packaging\PublishPortable.ps1` from PowerShell with the .NET 10 SDK on PATH, or pass `-DotnetPath <path-to-dotnet.exe>`. It publishes only the tray application into a new `artifacts/portable-*` directory, with usage instructions, dependency notices, a file manifest and ZIP checksum. Restore needs NuGet access when runtime packs are not cached. Trimming and single-file bundling are disabled to preserve WinRT/native loading and avoid extraction on launch. Extract the entire ZIP and run `InstantReplay.Tray.exe`; no installer, separate runtime or startup entry is needed. Recordings/preferences still use the per-user locations above. See [portable usage](Packaging/README.txt) and [extracted-package launch verification](gameplay-validation/20261026-portable-package/report.md). This is an unsigned prototype; the known diagnostic encoder stall remains unresolved.

Use the FPS dropdown above the library, in Settings, or in the tray for **30 / 60 / 120 / 144 / 240 FPS**. UI controls accept only these presets. Console diagnostics still accept whole-number caps from 1 through 240. The choice is saved in `%LOCALAPPDATA%\InstantReplay\settings.json`; invalid settings fall back to 30 FPS. Changing the cap restarts and clears the unsaved rolling buffer, as stated in the controls. Existing saved clips are preserved. This controls recording FPS; game frame caps and monitor refresh settings are independent. Higher settings increase encoding work; source refresh and screen activity limit the number of distinct captured frames. See [frame-rate verification](Verification/FrameRate.md).

The console display number is one-based and shown at startup; omit it to select interactively. Its first mode records video for 30 seconds. Rolling mode captures system audio from the default playback device with WASAPI loopback. If a global hotkey is already registered by another application, it is reported and the remaining hotkeys plus console commands stay available. You can also enter `save 30`, `save 60`, `save 120`, `save 180`, `save 240`, or `save 300`; enter `quit` to exit. The final argument in rolling mode is the save directory. Ctrl+C requests a clean stop. Existing output files are never overwritten.

Run the regression checks with `dotnet run --project .\Verification\BufferChecks.csproj -c Release`. This separate executable references the shared core and adds no packages. Its 60 checks include trim/crop validation, quality persistence, recording gains, compression size budgets, microphone mixing, saturation, mono/stereo conversion, resampling and persistent microphone settings, and cover clip listing, safe rename/path validation, frame-rate limits/arguments/preferences, buffer selection and retention, exact audio sample/prefix preservation, wrapped native error diagnostics, save leases, shutdown and failure cleanup, GPU texture ownership and pool limits, audio storage errors, saves queued across a recording failure, encoder admission timeout/failure and delayed continuation races, preservation of recording and cleanup errors, and offline marker evidence/onset detection and decoder pixel layouts. A physical-path check also verifies that shell/media paths refer to existing contents and preserve missing-directory errors. The native checks require D3D11 and an active Windows playback endpoint. The audio write-failure check briefly starts WASAPI loopback, injecting a disk-full exception into an isolated file stream; the default checks do not start screen capture. They do not validate gameplay performance or physical device and disk failures. Run `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- tray-smoke` for an opt-in tray integration check; it briefly records the desktop in an isolated settings/clips directory, saves and decodes a clip, removes the test data, and exits.

To verify an output through Media Foundation's decoders, run `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- inspect .\capture.mp4`. Add `--audio` for a rolling save to require and decode its AAC track. This is an offline check; it does not run during recording.

The verifier rejects zero-duration compressed video samples and native track read/decode errors. Use `inspect-video-timing <mp4>` for compressed versus decoded NV12 count, timestamp and endpoint-duration diagnostics without RGB conversion or audio playback.

Use `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- remux-checks <segment-directory>` for a quiet offline check against three saved H.264 segments. It verifies unchanged compressed sample bytes, timeline preservation, full video decoding, and unchanged source files. See [remux verification](Verification/Remuxing.md).

Use `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- inspect-audio .\capture.mp4` to decode only audio and report its PCM16 peak and RMS levels in dBFS. A silent track is reported as silent; signal level does not identify its source or verify A/V synchronization. These audio copies occur only in offline verification.

Use `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- audio-loopback-smoke` for an opt-in desktop/audio check. It plays a quiet three-second tone through the default multimedia playback endpoint, saves a short replay, requires non-silent decoded AAC, and removes its test files and rolling buffer. It does not change volume settings or run as part of the default regression suite. See [audio verification and limits](Verification/AudioLoopback.md).

An opt-in [A/V marker diagnostic](Verification/AvMarkers.md) is also available. It shows a small marker window, plays six quiet beeps, and compares decoded onsets with paint/playback request times. Valid 144 FPS runs detected all six markers on the R25f-30 and BlackShark Chat endpoints. Earlier audio minus video onset ranged from -4.6 to +19.4 ms on the monitor endpoint and +2.0 to +22.5 ms on the headset. The 22 October desktop check after the native pacing and frame-padding fixes detected all six markers on the monitor endpoint, with audio minus video from +5.6 to +27.8 ms, 112.6 FPS encoder submission, zero encoder-backlog/boundary drops, and clean buffer removal. These short synthetic observations do not certify physical A/V synchronization or rule out intermittent timing anomalies.

Run `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- encoder-failure-smoke` for an opt-in failure cleanup check. It briefly captures three display frames, disposes the first to force submission failure, and verifies that the encoder releases its read-ahead GPU frame and removes incomplete output. The third frame checks that forwarding releases a queued capture frame after recording fails without opening another encoder. Both checks pass; the submission check previously reproduced a resource leak.

Run `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- storage-failure-smoke` to check segment publication failure. It briefly records the primary display and blocks the second segment's destination with a directory inside its isolated temporary buffer. The native file move fails with HRESULT `0x800700B7`; the check verifies capture shutdown, error logging, rejection of a later save with the original error, removal of the partial MP4, and buffer cleanup. This does not simulate a full disk or a failure during a native write. The default regression suite also checks locked-file deletion failures, preservation of active save leases, marker release after the last lease, and successful cleanup retry. All 21 regression checks, this storage check, the encoder failure check, and the tray save/exit check passed on 4 October 2026.

Run `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- export-failure-smoke` to check recovery from a failed replay export. It records the primary display, blocks the final output name with a directory, and verifies that publication failure releases video/audio leases and removes the partial MP4 without faulting recording. Recording must advance before a retry fully decodes as H.264/AAC. A further save to the existing replay must fail without changing its contents; shutdown must remove the rolling buffer. The check seeds one short PCM silence packet to exercise audio leases even on an idle playback endpoint. It passed on 4 October 2026: 244 decoded video frames over 8.133 seconds at 30 FPS, with 8.149 seconds of decoded audio. It requires an active playback endpoint and removes its isolated test outputs.

Run `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- capture-failure-smoke` to exercise capture failure cleanup. It records and saves the primary display, then changes only the capture object's expected dimensions so a real WGC frame triggers the size-mismatch handler. A second recording invokes the capture-closed callback. Both checks require the original error, rejection of later saves, an unchanged stop timestamp after repeated close notifications, one failure/stop log event, release of the held GPU frame, buffer cleanup, and a playable previously saved replay. A fresh session then performs four consecutive saves and decodes its final replay. Display settings remain unchanged; this does not replace physical monitor-disconnect, mode-change, or GPU-reset testing. All 23 regressions, capture failure/restart, export recovery, and tray save/exit passed on 4 October 2026.

Run `dotnet run --project .\Verification\BufferChecks.csproj -c Release -- hotkey-lifecycle-smoke` to check immediate, concurrent, and repeated disposal across ten hotkey startups. It briefly attempts to register the existing six shortcuts without pressing them. Each disposal must wait for the native message thread to exit and close the request channel. This reproduced a startup/shutdown race: disposal could miss the thread id before the queue existed, leaving registrations alive. Disposal now waits for startup readiness, serializes concurrent callers, and reports a timeout if the thread cannot stop. The check and tray save/exit passed on 4 October 2026.

The audio failure checks inject HRESULT `0x80070070` into the existing PCM file writer. Waiting and subsequent audio snapshots, audio shutdown, and recorder shutdown preserve the original write error. A separate check fails both flush and close, verifying that both errors are retained, the stream is detached, and its OS handle is released. These are controlled exceptions. A later native NTFS exhaustion check reached the PCM writer with the same HRESULT, stopped capture, removed the buffer, and preserved a decodable earlier segment; a fresh tray replay passed afterward. Native video-write and replay-export exhaustion also passed: encoding stopped and cleaned up, while an export error preserved recording and a retry succeeded after space was freed. See [filesystem-exhaustion evidence](Verification/NativeDiskFull.md).

## Architecture

- `Core/`: shared capture, encoding, audio, buffer, muxing, platform, diagnostics, and rolling-session orchestration. Capture and encoder logic live here.
- `ConsoleHost/`: the 30-second test and rolling console commands.
- `Tray/`: WinForms `NotifyIcon` menu and lifecycle. It calls the shared rolling session; it contains no capture or encoder implementation.
- `Core/Platform/`: display enumeration, D3D11 device setup, texture interop, optional WGC update-interval interop, global hotkey registration, and a recording-scoped Media Foundation runtime reference. The recorder retains that reference through stop until disposal has drained all encoders/exports, avoiding platform teardown between operations.
- `Core/Capture/`: Windows.Graphics.Capture display source. It queues at most three GPU-backed frames, timestamps them with `SystemRelativeTime`, and drops frames when the queue fills or the selected recording cap is exceeded.
- `Core/Audio/`: event-driven WASAPI loopback capture. It timestamps packets with the WASAPI QPC position, converts small audio blocks to PCM16, and writes bounded three-second raw PCM segments to disk; the five-minute audio buffer uses about 55 MB at 48 kHz stereo. Packet timestamps map once to the nearest audio frame, then segmentation uses integer sample positions to avoid dropping samples through tick rounding. See [sample-preservation checks](gameplay-validation/20261025-audio-frame-rounding/report.md).
- `Core/Encoding/`: Media Foundation sink writer. Each capture surface is copied once on the GPU into a pooled encoder-owned D3D11 texture, then submitted as a DXGI surface buffer. The native sample allocator starts with two samples and caps each encoder at eight. No per-frame CPU bitmap copy is used. It writes to a temporary MP4 and publishes the output only after finalization succeeds. It reports the selected H.264 transform and rejects a software transform when a hardware H.264 transform is available.
- `Core/Buffer/`: rotates approximately three-second, independently decodable H.264 MP4 segments. Keeps approximately five minutes on disk, deletes expired segments, waits for closed segments to finish encoding before a save snapshots the buffer, drops queued frames that arrive behind a segment boundary, and pins segments while a save is using them. A late rotation cannot stamp its held frame earlier than that frame's capture timestamp; delays above 50 ms are logged. Buffer disposal rejects new work and keeps leased files and the active marker alive until the last save lease is released; repeated disposal is safe.
- `Core/Muxing/`: passes through compressed H.264 samples, encodes PCM audio as AAC, and inserts timestamped silence for missing audio intervals so the track covers the selected video span. Native 44.1/48 kHz audio keeps its rate; other supported capture rates use Windows' built-in resampler to produce 48 kHz AAC during export.
- `Core/Diagnostics/`: structured JSON events on stderr in console mode and in a local JSONL file in tray mode, including segment timing, size, and aggregate WGC timestamp age at stop. Console capture, drop, encoder submission, CPU, and memory summaries go to stdout. Submitted frames are counted at `WriteSample`; native video-processor frame-rate padding is disabled so sparse capture does not generate extra encoded frames merely to reach the selected cap.

Segment logs include recording start/end timestamps and eight setup-stage durations to distinguish GPU sample allocation, sink creation, input-type negotiation, video-processor configuration, writing startup, and encoder identification. See [timing diagnostics](Verification/BufferMemory.md). Console startup capability, display, and shutdown-handler failures use the same structured error handler as recording failures. Error events include complete .NET exception details so wrapped native HRESULTs, cause stacks, and aggregate cleanup failures remain available in local logs.

The capture source and encoder have separate interfaces. Frames remain GPU-backed through sink submission. Output follows the selected profile: up to 2560×1440/144 FPS or 1920×1080/240 FPS, defaulting to 30 FPS; larger displays are scaled while preserving aspect ratio. Capture limiting and both encoder media types receive the same validated value. Each session keeps a fixed cap so its remuxed segments have matching H.264 parameters. Actual delivery can be slower; original sample timestamps and durations preserve elapsed recording time without padding the stream to a constant frame rate. A held image remains visible for its sample duration.

On Windows versions exposing `MinUpdateInterval`, capture reads the native interval before startup. If it would block the selected cap, capture removes that native throttle and keeps software admission bounded by the selected rate. Otherwise the native interval is left as-is. Older Windows versions without the optional interface retain their native behavior. Startup logs record support and the original/effective interval; no SDK baseline upgrade or new dependency is required. See [native pacing verification](Verification/FrameRate.md).

The native pacing fix lifted observed capture-only admission from about 59.5 to 122–123 FPS at a 144 FPS cap, while the default 30 FPS mode remained at 30 FPS. An isolated tray replay encoded and fully decoded about 113 FPS at the maximum cap, with save/cleanup checks passing. These desktop checks do not establish constant 144 FPS or gaming impact; the earlier EA FC match result predates this fix.

Windows returns a capture surface to its frame pool when its capture frame closes. The encoder's DXGI buffer therefore retains an independent GPU texture until Media Foundation releases its sample. The native allocator then recycles that sample and texture. This adds GPU copy and memory cost to prevent the frame pool from changing pixels still used by the encoder. The shared D3D11 immediate context uses native multithread protection during copies and encoding. Microsoft's [capture-frame lifetime guidance](https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/screen-capture#process-capture-frames) and [sample allocator guidance](https://learn.microsoft.com/en-us/windows/win32/api/mfidl/nn-mfidl-imfvideosampleallocatorex) describe these lifetime requirements.

If all eight input samples are retained by an encoder, ordinary frames are dropped and counted as encoder-backlog drops. The last frame of a segment waits up to two seconds for a released sample before reporting an encoding error. Rolling recording permits at most two unfinished segment encoders. A timer rotation that finds the previous encoder busy leaves the current segment recording and retries on the normal three-second schedule, releasing the forwarding gate immediately. If a busy rotation observes an active segment at least 15 seconds old, recording stops; this age bound is checked at rotation attempts. Deferred segments can make a save exceed its requested duration by more than the usual three-second margin. A save-triggered rotation still waits up to two seconds for the previous closed encoder before closing the current segment and opening another session; forwarding pauses during that bounded wait, and a timeout or encoder failure stops recording. The admission guard still rejects any attempt to open a third unfinished encoder. Recorder-owned encoder input surfaces therefore remain capped at sixteen across those sessions. Capture-pool textures, driver allocations, and Media Foundation conversion/encoder allocations are separate from this cap. See [the observed finalization timeout and timer fix](gameplay-validation/20261022-190811-two-hour-retry-144/report.md).

Recorder shutdown rejects new saves, waits for accepted saves, and then drains capture and encoder work. Repeated stop and disposal calls await the same cleanup tasks, so one caller cannot release resources while another is still shutting down. Failed exports do not skip recording cleanup. Closing the console still depends on Windows allowing enough time for finalization; forced process termination cannot guarantee a completed save.

A recording failure cancels timer rotations and rejects new saves with the original error. Queued saves check that failure again after acquiring the rotation gate; queued capture frames are released unless ownership passes to an encoder. An export already remuxing leased files can finish. Shutdown preserves the first recording failure, and disposal aggregates distinct recording and cleanup errors while continuing resource release.

If deleting a stopped buffer fails, the deletion error is reported. The active marker remains locked while a save lease exists and is released after the last lease, even if a file cannot be deleted. This allows cleanup retry or later abandoned-buffer cleanup to reclaim the remaining files once the external obstruction is gone.

## Current limits

- Replay export rejects H.264 samples with distinct explicit decoding/presentation timestamps or backwards presentation times. A real B-frame fixture reproduced silent sample loss with the previous muxing path; unsupported timing now fails before publication and removes the partial MP4. Full B-frame export support remains outside this milestone. Software H.264 is used only by an explicitly requested offline verification fixture. See [reproduction and rejection checks](gameplay-validation/20261025-reordered-video/software-report.md).

A [native disk-full diagnostic](Verification/NativeDiskFull.md) passed on a temporary 64 MiB NTFS virtual filesystem. Real PCM writes hit disk full; capture stopped, the rolling buffer was removed, and an earlier completed video segment fully decoded. The test VHD was detached and deleted, and a fresh tray replay passed afterward. Native video encoding and replay-export exhaustion also passed with real Media Foundation disk-full errors; failed exports released leases and recording continued through a successful retry after space was freed.

- Saving includes whole segments that overlap the requested interval. The saved duration may exceed the requested duration by a few seconds. Each segment starts a new encoder session, which adds rotation overhead; its impact needs measurement over longer gaming sessions.
- The reported average sink submission time measures `WriteSample` call time. It is not hardware encode latency. Media Foundation's sink statistics call returned `E_INVALIDARG` on the tested hardware, so encode queue delay is not reported.
- Windows owns scaling and color conversion. Their placement on the GPU has not been verified on every driver.
- Monitor disconnects, resolution changes, capture/device errors, and write errors have stop-and-report paths, and a physical cable-disconnect test passed with a fresh recording afterward. A physical resolution-change test also passed with incomplete-file removal and a fresh decoded tray replay afterward. Device loss and failing physical storage still need testing; native audio/video-write and replay-export exhaustion passed on the temporary VHD. A safe invalid-parent output test returned HRESULT 0x80070003, logged capture shutdown, exited with code 1, and created no destination. Normal exit removes the temporary buffer; abandoned temporary buffers are removed on a later start after one hour, with a lock protecting active instances.
- Five-minute validation on the 2560x1440 display saved 300.9 seconds from 101 segments with H.264 video and AAC system audio. Windows Media Foundation's Source Reader decoded the full file: 9,028 video frames over 300.933 seconds and 14,106 AAC-to-PCM samples over 300.929 seconds. Both tracks start at 0; their decoded durations differ by about 4 ms. At 30-second checkpoints, the last-sample endpoint difference peaked at 31.979 ms, within one 30 FPS video frame.
- The earlier 11,670 ms track-span difference came from the audio reader ending at its last PCM sample while video continued to the selected segment end. The remuxer now fills leading, internal, and trailing gaps with timestamped silence and writes an AAC track whenever WASAPI is available. A no-packet save decoded to 31.23 seconds on both tracks; a PCM test preserved five 1.2 kHz tone bursts and filled 18.70 seconds of gaps, with both tracks decoding to 31.93 seconds.
- Fourteen rolling post-fix marker captures each contained 14 visible flashes and 14 tones. Earlier traces had intermittent video-only onset outliers of +287, +448, and +553 ms; one of those also had a +115 ms event. A later paint-timestamped capture had one visual event about 169 ms early. Of seven segment-preserving direct-surface runs, six showed no large outlier: video onsets were -2 to +72.7 ms from marker paint QPC, and paired audio/video onset differences ranged from -18.3 to +63.3 ms. One run had a video event 304.8 ms early while its audio onset was 48.6 ms late. That image and timestamp already appear in source segment 000004 at 2.467 seconds and in the final MP4 at 14.467 seconds; remuxing preserved the shift. A direct one-shot video-only comparison had no large interval outlier. A test-only GPU-copy path (copy each WGC texture into a fresh D3D11 texture before Media Foundation submission) completed five 30-second marker runs on the NVIDIA H.264 encoder: 69 of 70 expected visual events appeared, and the 69 detected onsets were 1.3 to 79.8 ms late with no large early outlier. All 70 audio tones appeared; paired A/V onset differences were -26.7 to +48.3 ms. One readback-enabled run saw all 14 WGC marker transitions, with encoded onsets 3.3 to 41.0 ms later. The copy result is promising but inconclusive because the original path was clean in six of seven prior segment runs; one copy run also missed the second visual marker while retaining all audio tones. Inspection of saved source segment 000001 confirmed the flash was already absent before remuxing; that run had no per-frame WGC pixel probe, so capture-side versus encoder-side loss remains unresolved. That early copy experiment had not been ported at the time of those measurements. In one 30-second run, GPU dedicated usage was 128.3 to 137.2 MiB; process working set across runs was 158.8 to 165.2 MiB. Marker-scene capture was 11.2 to 11.5 FPS; synthetic high-rate and two-minute GPU-memory tests are summarized below, these measurements came from a synthetic scene. The intermittent shift remains unexplained; A/V sync remains provisional. A clean repeat decoded to about 30.03 seconds of video and 30.05 seconds of audio. Audio uses the default playback device and supports mono/stereo PCM or float mix formats from 8 to 96 kHz; invalid WASAPI packet timestamps fall back to callback time.
- A temporary 30 Hz animated-label stress test captured 28.3 FPS on the texture-copy path and 28.7 FPS on the direct-surface path. Both retained all 14 visual and audio markers. Video onset errors overlapped: +6.4 to +70.6 ms for copying and +7.8 to +67.8 ms for direct surfaces; A/V differences were -25.0 to +41.7 ms and -21.7 to +45.0 ms, respectively. The copy run used 7.3% of one core and 168.9 MiB working set, with 135.4 MiB peak dedicated GPU memory; direct used 7.9% of one core, 165.8 MiB working set, and 92.3 MiB peak dedicated GPU memory. A 120-second copy-path run captured 29.2 FPS and remuxed 3,601 frames over 120.033 seconds. It used 5.2% of one core and 182.0 MiB working set; dedicated GPU memory ranged from 106.0 to 145.3 MiB, while the first and last ten samples averaged 130.1 and 133.4 MiB. Memory stayed roughly level over this two-minute synthetic test. These single-pair timing results show no measurable copy advantage, and the animated label does not represent a game workload.
- In that run, the recorder submitted 30.1 FPS to the encoder, with zero encoder-backlog drops; 10,683 frames were dropped at the 30 FPS limit from a 58.9 FPS capture source. CPU use was 6.3% of one core and process working set was 202 MiB. These are measurements from one system and display, not performance guarantees.
- A matched five-minute synthetic direct-surface versus GPU-copy A/B on the 2560×1440 display, with the 30 Hz marker visible throughout, produced playable 30 FPS H.264/AAC MP4s: 300.033 s / 9,001 frames direct and 300.100 s / 9,003 frames copy; both matched all 14 expected flashes. Copy video onsets were +1.8 to +41.2 ms from marker paint QPC. Recorder stats were 58.6 capture / 30.0 submitted FPS, 7.9% of one core, and 207.4 MiB working set direct; 54.4 / 29.1 submitted FPS, 9.4% of one core, and 210.9 MiB copy. Dedicated GPU memory stayed 85.2–97.4 MiB direct; copy ranged 132.4–188.5 MiB during capture, settling near 179 MiB after two minutes, and peaked at 231.3 MiB near capture shutdown. The copy path did not improve this synthetic result and used more GPU memory; that test did not measure gameplay.
- The one-shot 30-second test mode is still video-only. Console rolling mode captures default-device system audio. The tray app also records the Windows default communications microphone unless disabled in Settings. Microphone startup failures are reported and system audio remains available. A microphone disconnect during recording uses the existing stop-and-report path.
- Desktop smoke tests on the 2560×1440 display completed through the NVIDIA H.264 MFT with zero encoder-backlog drops. A timing check found the one-shot timer started after encoder initialization, extending a nominal 30-second file to 30.467 seconds. The timer now starts immediately after capture starts; the follow-up MP4 contained 900 compressed and decoded frames over exactly 30.000 seconds, with 304 source frames submitted and 117.1 MiB process working set. A rolling save contained 11.200 seconds of decodable H.264/AAC from four segments (336 video frames, 525 decoded audio buffers, 12.4 ms A/V span difference). The idle desktop supplied about 10 source FPS, with Media Foundation repeating frames for 30 FPS output; this does not measure game capture. Both modes exited cleanly, and rolling shutdown removed its temporary segment buffer.
- An interactive Ctrl+C test finalized a one-shot MP4 after 14.7 seconds; Media Foundation decoded all 441 video frames. Ctrl+C also stopped rolling mode after about 20 seconds, finalized its active segment, and removed the temporary buffer. The surrounding PowerShell terminal returned exit code 1 on interruption, so these tests verify cleanup and output rather than the application's exit code. After the boundary guard change, a short rolling save decoded to 9.237 seconds of video and audio at 30 FPS; the prior 304 ms visual outlier occurred midsegment, so that separate timing anomaly remains unresolved.
- The tray exposes display selection, frame-rate cap, save durations, clips folder, and exit. It persists the frame-rate cap, microphone choice and three recording levels. Display choice and detailed encoding settings are not persisted/exposed. Local Discord-size compression is available in the clips window.
- A Wardogs foreground capture saved and fully decoded a 301.338-second H.264/AAC replay at 30 FPS. Encoder submission reached 30.0 FPS with zero encoder-backlog or segment-boundary drops. CPU averaged 8.4% of one core, peak working set was 240.0 MiB including export, and working set ranged from 196.5 to 223.0 MiB between two and five minutes. Retention held at most 101 closed segments before export, and shutdown removed the buffer. Decoded audio was about 17 ms longer than video. See [game capture validation](Verification/GameplayValidation.md) for both runs and their limits; game FPS impact and action-to-sound synchronization remain unmeasured.

## Next milestone

Save-triggered encoder admission now leaves frame forwarding open while waiting, with the existing two-second deadline and two-encoder limit. Audio selection follows the actual saved video span; a reproduced missing-tone case and live export retry pass after the fix. See [save-path fixes and evidence](gameplay-validation/20261023-save-admission-forwarding/report.md).

The [pending-save retention fix](gameplay-validation/20261024-pending-save-retention/report.md) pins available video/audio before encoder waits, then merges later segments and refreshes growing PCM metadata. This prevents requested history from expiring while a save waits. All 42 regressions, native retained-tone export, and a short live save/decode/cleanup check pass. Early pinning adds no disk flush or raw-frame buffering. The underlying rare native encoder pause remains unresolved.

The [native verifier dump investigation](gameplay-validation/20261023-native-verifier-triage/report.md) found an NVIDIA H.264 MFT/work-queue fault and a concurrent `MFShutdown` stack at dump capture, without establishing causation. Recording now holds a Media Foundation platform reference across operation handoffs until disposal. All 41 regressions, five native handoff/audio-span runs, and an 80-session encoder profile pass after this lifetime correction. The rare crash and native stalls remain unproven resolved.

A [six-minute follow-up](gameplay-validation/20261023-runtime-lifetime-desktop-144/report.md) fully decoded a 302.061-second H.264/AAC replay, retained 99–100 segments after expiry began, and removed its buffer. Four controlled capture-error cases and four consecutive saves after restart also passed. A five-second finalization pause recurred with the platform reference held, confirming that native stalls remain unresolved. EA FC was foreground with unclassified scene/settings; no game-impact claim is made.

The [isolated encoder profile](Verification/EncoderStalls.md) reproduced a five-second native finalization wait without live capture, audio, or rolling storage. The experimental low-latency setting was reverted because a fix was not established. A subsequent bounded WPR trace completed with 80 valid clips and maximum finalization of 48.78 ms; the rare stall did not recur. The trace is retained as a clean-run reference. Native stalls remain unresolved.

A bounded [live close observer](Verification/EncoderStalls.md#observe-a-live-close-without-etw) can now collect one native snapshot of its own recorder when segment closing exceeds one second, without ETW or administrator access. Its preflight dump was readable with 44 thread stacks; child exit and buffer cleanup passed. Collection overhead and incomplete private/managed symbols limit interpretation. This is diagnostic tooling, with no encoder setting changes.

The [isolated profiler observer](Verification/EncoderStalls.md#observe-the-isolated-profiler-without-etw) adds the same collection to the existing 80-session frozen-frame workload, triggering after a two-second pending trial. The 24 October normal profile and snapshot preflight both passed; the preflight dump contained 49 readable native thread stacks. Live observer compatibility also passed. The rare pause did not recur; production encoding is unchanged. Gameplay performance comparison remains deferred by user choice.

The [first six-minute observer run](gameplay-validation/20261023-encoder-wait-observation-001/report.md) completed 120 segments with zero recorder errors, clean shutdown, and maximum finalization of 63.01 ms. No slow close occurred, so no targeted dump was taken. All 41 regressions passed and the preflight replay fully decoded. The intermittent native stall remains unresolved.

The [current desktop headset timing retry](gameplay-validation/20261023-desktop-av-headset-retry-144/report.md) decoded all six visual/audio markers at the 144 FPS cap, with audio following video by 3.54–11.18 ms, zero recorder errors or encoder-backlog/boundary drops, and clean buffer removal. The preceding mixed-audio attempt remains rejected. This short synthetic result does not establish physical A/V calibration, gameplay impact, or resolution of intermittent timing anomalies.

The latest [two-hour run](gameplay-validation/20261022-202657-two-hour-timer-deferral-144/report.md) passed after the terminal-frame and timer-deferral fixes: full five-minute H.264/AAC decoding, bounded retention, zero recorder errors, and clean shutdown. Native setup/finalization pauses still need investigation. Next validation focuses on a controlled gameplay-impact comparison and the intermittent timing/setup issues; forced GPU-reset testing is deferred by user choice. Synthetic error injection and foreground-process sampling do not replace these checks.

The [rolling-buffer memory check](Verification/BufferMemory.md) completed a ten-minute pooled-pipeline run and fully decoded a 302.6-second replay at 30 FPS. Retention held at 100–101 completed segments; early/late average working set was 210.0/218.2 MiB and private memory 281.8/302.8 MiB. A prior attempt stopped at an encoder admission timeout, and the follow-up recorded a 6.3-second setup span. Segment timing fields and timeout completion rechecks now aid diagnosis; the intermittent pause and multi-hour stability remain unresolved.

An optional [game impact comparison script](Verification/GameImpact.md) now measures application presentation intervals with recording off/on/off. A full three-window Wardogs comparison completed: recording-on presentation rate differed by -0.01% from the mean off baseline, with 0.11% baseline drift and 7.12% of one core used by the recorder during measurement. Scene consistency and frame caps remain unverified; this is not a general gaming-performance guarantee. PresentMon is used only by this developer check and is not shipped with the recorder.

EA FC 27 impact measurement remains blocked: elevated ETW session creation was denied with EA FC/EA Desktop running, while the basic trace/provider probe passed after both were closed. The responsible component is unconfirmed. The recorder itself does not use PresentMon or create ETW sessions; this benchmark failure does not establish gameplay capture compatibility or performance.

A subsequent [direct EA FC menu capture](gameplay-validation/20261021-fc27-capture-144/report.md) saved and fully decoded a 1920×1080 replay at the 144 FPS cap, with repeats from a 56.6 FPS capture source. The game was foreground at all 35 recording checkpoints. Audio was silent because the user had muted the game. That run did not verify active match footage or audible game audio and was not a game-performance measurement.

The [22 October active Rush match check](gameplay-validation/20261022-131235-fc27-match-audio-144/report.md) saved and fully decoded 30.625 seconds of 1080p match video and a non-silent AAC system-audio track, with zero reported recorder drops and clean buffer shutdown. Actual capture averaged 43.9 FPS; the approximately 144 FPS output includes repeats. This verifies a short match capture/save path, not 144 distinct captured FPS, physical A/V synchronization, long-session stability, or game-performance impact.

The encoder now uses a bounded native pool of owned GPU textures to prevent capture-pool surface reuse while encoding. Pool exhaustion/reuse and encoder-session limits are covered by regression checks. A short Wardogs foreground run through this pooled path fully decoded at 30 FPS with zero encoder-backlog drops; earlier five-minute owned-texture measurements remain historical. See [game capture validation](Verification/GameplayValidation.md) for the measurements and limits. Next, repeat the performance comparison with confirmed representative gameplay and known frame-cap settings, and check visible actions against audio to investigate the intermittent timing outlier. Physical monitor-disconnect and resolution-change checks passed, as did native audio/video-write and replay-export exhaustion on the isolated VHD. Forced device-loss validation is deferred by user choice. A [native device-loss observer](Verification/DeviceLoss.md) passed its normal-stop preflight. The coordinated console recovery attempt was inconclusive: user confirmation occurred during observation, but the shortcut left the D3D device healthy and no native removal event was observed. Native GPU-reset handling remains unverified; the user deferred forced reset testing on 23 October 2026. Automatic restart is not implemented. Local Discord-size compression is available in the clips window.



## Microphone audio

The app uses shared-mode WASAPI for the Windows default communications input or an explicitly selected active microphone from Home → Your audio. Selection is saved by endpoint ID; missing devices are reported without silently substituting another input. Applying an input restarts capture and clears unsaved replay history; saved clips stay intact. The card also identifies Windows’ default playback endpoint; it does not change Windows playback routing. Device enumeration uses the existing NAudio dependency and releases endpoint objects on its worker thread. Microphone PCM has the same QPC origin as video and loopback audio, with separate bounded disk segments. Saving pins audio histories before waiting for video encoders. Export aligns timelines, converts mono/stereo and sample rates with the existing NAudio components, and clamps mixed peaks to prevent PCM overflow. Tray replays retain the named microphone and other captured sources alongside their compatible AAC mix; source waveforms remain independently adjustable. Video remains H.264 remuxing without re-encoding. Save/export performs AAC encoding; preview resamples decoded audio on demand.

Run `BufferChecks.dll microphone-smoke <new-directory>` for an opt-in six-second microphone-input check. It leaves device/level metadata and logs, deletes test PCM, plays no sound and records no screen. `window-smoke` now checks live microphone startup, microphone-off persistence, saved MP4 playback, and capture at the existing three caps. `remux-checks <source-directory>` also checks both synthetic audio inputs at distinct onsets, unchanged H.264 packets, and rejection/cleanup of truncated microphone PCM. These checks do not establish speech intelligibility or game-specific A/V sync.




## Creator tools (Build 090 preview)

- The editor keeps up to 100 undo/redo states for trim, crop, timed zoom, speed, audio and captions. Use the header arrows, Ctrl+Z, Ctrl+Y or Ctrl+Shift+Z. Opening another clip starts fresh history; resetting edits is undoable.
- Ctrl+Alt+M marks a highlight while recording. Remap it in Settings → Storage & shortcuts. Save Clip retains those markers in a small `.mp4.breadclip.json` sidecar. The Video tab can jump to a marker or trim a chosen number of seconds around it. Rename/recycle follows the clip and its notes.
- Video → Zoom keyframes uses source-playhead times, 100–400% zoom, and focus percentages inside the base crop. Double-click a key to seek, then Add key replaces a key at the same time. Speed sections support 0.25–2×, cannot overlap, and keep audio pitch. More captured frames give smoother slow motion; frame interpolation is not added.
- Audio → Voice & mix protection lowers separate gameplay tracks during microphone/Discord speech and optionally limits the final mix. Mixed-only clips support the limiter. These effects run on demand in preview/export; source capture stays unchanged.
- Export → Sharing presets saves crop, named source levels, mix protection, caption preferences and upload quality/size. Trim and timed effects stay specific to each clip. Caption generation remains an optional local download.
- Clips can be searched/filtered by game. Detection reads the foreground executable only while recording, recognizes common launcher folders and known game names, and does not upload anything. The editor’s Game tag action allows manual corrections.
- Select 2–30 clips in Clips → Create reel to order and optionally trim them. Reels use one 1280×720 / 30 FPS H.264 encode, letterbox other aspect ratios and mix audio into one sharing track. Originals remain untouched. Two-hour total limit; cancellation removes owned partial output. No new dependency, model or idle processing worker was added.

## Timeline tools (Build 091 preview)

The editor groups related tools into icon-labelled cards. Advanced cards start collapsed; Export keeps Share clip, Export copy and Export voice at the top. Voice export becomes available when audio metadata is ready, independently of full waveform analysis.

In Video, tick **Zoom track** or **Speed track** to show an effect lane below Video / trim. Double-click the zoom lane to add a point, then drag it to retime. Selecting it opens the Zoom motion card for zoom/focus changes. Drag empty space on the Speed lane to create a region; drag its centre to move it or its edges to resize. Regions stay inside the clip and cannot overlap. Gestures snap to source frames and each completed drag is one undo step. Losing capture cancels a drag. Unchecking a populated track asks before removing its edits; Undo restores them.

With the timeline focused, Up/Down selects effects, Left/Right moves them by a frame (Shift: one second), Delete removes the selection, and Escape clears the selection. Native accessibility exposes each point/region. Export uses the same underlying timing model as the numeric controls.

Startup retains all saved recording targets. The recording indicator belongs to the selected recording screen; choose the game display in the dock when recording gameplay.
