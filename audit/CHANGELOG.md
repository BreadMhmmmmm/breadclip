# Audit changes (0.345.0-preview to 0.355.0-preview)

Branch `audit/2026-12-comprehensive`, local only. IDs refer to `BUG_REGISTER.md`.

**0.355**
- Dragging any window edge or corner follows the pointer smoothly at full rate (`1.6–3.0 ms` median across all pages, `BC-065`), and multi-monitor portrait minimums update on arrival.
- The editing pane lands without jumping across all window sizes, including `1280` (`BC-066`).
- Fixed clip indexing, fractional trim, static crop, and zero-duration sample errors during editing and export (`BC-067`).
- Stabilized live capture bitrate with peak-constrained VBR (`LiveCapture`) without 3D shader overhead (`BC-068`), and upgraded offline export & share compression to NVENC `P6` two-pass AQ with higher quality ceilings and resolution-aware edit bitrates (`BC-069`).

**0.354**
- Maximise, restore, snapping and pulling a snapped window free are one smooth movement (BC-064).

**0.350**
- New Text tool: four styles, six colours, size, times and a fade. Words are placed and sized on the video.
- New Blur tool: drag a box on the video to hide something, as a blur, pixels or solid black.
- Menu highlights glide, and timeline tracks grow and shrink in one movement (BC-060, BC-061).
- Edited and compressed clips keep separate audio tracks. The full mix is the first audio track (BC-062, BC-063).

**0.349**
- Crop ratios no longer shrink the picture (BC-056). Share to Discord responds at once, in a sheet over the blurred editor (BC-057).
- The editing pane opens, closes and drags smoothly (BC-058).
- Zoom and Speed reworked. Tiny sections can be moved, stepped frame by frame and seen close up. Added Duplicate (Ctrl+D), snapping and easier delete.
- Sound effects are drawn at their true length. Audio's controls are no longer drawn on the video.
- New Export tab, pane icons and track chips. Save copy, Compress and Share to Discord sit on one header row.

**0.348**
- Tools are used on the video itself, with spring motion. Wider pane, titled tools, and every audio track visible on 1080p and larger windows.
- The window stays responsive after opening (BC-022), and large libraries refresh quickly (BC-025).
- A microphone or output missing at the start joins when it appears (BC-047).
- New badges and the status bar stay whole while the sidebar moves (BC-054). Oversized old logs are trimmed (BC-048).

**Recording and sound**
- Replay history is kept when a screen disconnects or changes size. The last picture is held during the gap, and a different size is fitted with black bars (BC-017).
- A lost microphone or playback device reconnects without clearing replay history; changing the Windows output is followed (BC-001, BC-016, BC-035).
- Surround and high-rate outputs are converted instead of recording silence (BC-037). Not tested on a surround device.
- Clear notices when sound is missing, with steps that work (BC-040 to BC-042, BC-045, BC-046).
- The log no longer grows without limit (BC-002).

**Interface**
- Launching Bread Clip while it is only in the tray opens the window (BC-055).
- New editing pane, Settings and Customisation pages.
- Roomier Replay controls in narrow, half-width and portrait windows (BC-039).
- The window and Home cards fit smaller and portrait monitors (BC-019, BC-038).
- The editor's Export options have their own button (BC-043, BC-044).
- Crop labels and the guided tour highlight fixed (BC-049, BC-050).
- The stall after first opening fell from about 5.7 s to about 2.1 s in development builds (BC-051).
- Replay controls are no longer cut off after some resizes (BC-052).
- Damaged clips explain the problem on the page instead of showing an error code (BC-053).

**Testing**
- New checks: `editor-rail`, `settings-board`, `customisation-board`, `dock-layout`, `monitor-move`, `theme-matrix`, `playback-reconnect-smoke`, `microphone-reconnect-smoke`, `recording-soak`, `first-window-profile`, `resilience`, `capture-resume-smoke`, and the `UiAudit` scanner.

Settings and clip sidecar formats are unchanged. No production dependencies were added.
