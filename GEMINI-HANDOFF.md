# Handoff for Gemini: Bread Clip 0.350.0-preview

Written 8 December 2026 by Claude. `HANDOFF.md` stays the permanent project record; this file only covers the unfinished 0.350 work. Delete it when 0.350 is delivered.

**Update, 8 December: 0.350.0-preview is finished, checked and packaged. "State" and "Left to do" below are history; read `HANDOFF.md` section 8 and `audit/TEST_REPORT.md` for the results.** Still open: the user decides whether Windows start-up moves from 0.349 to 0.350.

## What the user asked for
1. Add "Blur an area" and "Text" to the editor.
2. Menu highlights must glide smoothly everywhere: tools, page navigation, customisation, all similar menus.
3. Timeline tracks must grow and shrink as one smooth movement, with no lines popping or colours flashing.
4. Edited and compressed clips must keep separate audio tracks.

The user wants it to feel Apple-made, with CapCut-style ease. They chose only Blur and Text from a longer list; do not add the other suggested tools.

## State
Branch `audit/2026-12-comprehensive`, local only, never pushed. The version number is still 0.349.0-preview.

| Item | State |
|---|---|
| Separate audio | Done and verified, commit `054ec5c` |
| Track motion | Done. Last run passed; the run before it reported three jumps, with other programs busy on the PC |
| Menu motion | Done. Last run had one fault: `page-quick-presses` held still for 34 ms. Text and Blur were added to the check afterwards and it has not been rerun |
| Text and Blur | Built and working, see below |
| Packaging, reports, version | Not started |

### Checked for Text and Blur
- `text-blur` passes: draw, move, resize, styles, colours, typing, long and empty text, duplicate, delete, undo, timeline rows and overlapping blocks.
- Exports were written through both encoder paths with trim, crop, zoom with filter, and slow motion. Saved frames were compared with the preview: placement and looks match.
- A 30 s 1440p60 export with eight overlays took about 9 s, against 6 s for a crop alone. Zoom, a filter and overlays together took 26 s; the same export without overlays has not been timed.
- Main suite 100/100. `editor-gestures`, `share-sheet` and `editor-rail` pass.

### Open question
`pane-motion` is inconsistent: two of four recent runs passed. The others each had one bad frame (one pale frame on first open; one change after landing at 1000 px wide). Runs comparing commit `054ec5c` with the current build were in progress: `artifacts/audit-20261207/pm-head-*` and `pm-new-*`. If only the new build shows it, suspect the native text box in the Text pane. A pale frame is now saved as `<name>-pale.png`.

## Where the code is
- Export: `Core/Encoding/VideoOverlays.cs`, `Core/Encoding/Nv12Overlay.cs`. Blur is applied before crop and zoom, text after.
- Preview: `Tray/ClipPreview.Overlays.cs`, `Tray/VideoBlurEffect.cs`, `Tray/Effects/Blur.hlsl`, `Tray/OnVideo/TextPainter.cs` (shared with export).
- Tools on the video: `Tray/OnVideo/OverlayTools.cs`.
- Pane and editing: `Tray/PreviewEditor.Overlays.cs`, `Tray/ColourChoices.cs`.
- Timeline: lanes 5 (Text) and 6 (Blur) in `Tray/WaveformTimeline.Effects.cs`.
- Checks: `Verification/TextBlurChecks.cs`.

## Left to do
1. Settle the `pane-motion` question.
2. Rerun `menu-motion`, then the audio checks (`audio-tracks-smoke`, `shared-audio-check`, `sound-effects-checks`) and the `sidebar` mode.
3. Set the version to 0.350.0-preview in `Tray/InstantReplay.Tray.csproj`.
4. Package into a new folder with `Packaging\PublishPortable.ps1`, then run `Packaging\VerifyPortable.ps1` on it.
5. Update `HANDOFF.md` sections 8 and 9 and the reports in `audit/`. The bug register ends at BC-059; add the bug where browsers and Discord played only the first audio track.
6. Remove the temporary worktree: `git worktree remove --force artifacts/audit-20261207/head`.
7. Report to the user. Windows start-up opens the 0.349 package; the user has not been asked about moving it to 0.350.

Tell the user:
- Separate tracks use part of a size limit, so compressed video quality drops slightly. Very small limits keep only the mix.
- Older clips dropped straight into Discord keep their old track order; sharing them through the new version fixes it.
- Highlight reels still have one mixed track.
- A blur box stays still; it does not follow a moving object.

## Commands (Git Bash, from the app folder)
```
./tools/dotnet10/dotnet.exe build InstantReplay.sln -c Release --nologo -v q
bash artifacts/audit-20261207/tb.sh <new run number> text-blur      # also track-motion, pane-motion
LIMIT=580 LINES_MAX=300 bash artifacts/audit-20261207/ge.sh <new run number> menu-motion
./tools/dotnet10/dotnet.exe exec Verification/bin/Release/net10.0-windows10.0.22621.0/win-x64/BufferChecks.dll
```
Use run numbers from 80. The motion checks film the real screen, so the mouse and other windows can disturb them. Set `TEMP` and `TMP` to `artifacts/audit-20261207/tmp` as `tb.sh` does.

## Constraints already in force
- From the project rules: low CPU, RAM and GPU use first; no new dependencies or always-running timers without a recorded reason; one agent edits at a time; never change existing packages or rollback folders.
- From the user's audit brief: preserve uncommitted work, keep existing features, use isolated test recordings, never touch personal clips, and do not claim results without evidence. Ask before major architecture changes, removing features, significant dependencies or destructive changes to user data.
- The user's own Bread Clip runs from `artifacts/portable-20261208-v0.349.0-preview` with their real profile. Test runs have used private data folders, and have not closed that copy.
- `website/` and the website entry in `HANDOFF.md` are Antigravity's uncommitted work and were left out of Claude's commits.
- Port 8765 is the user's own dashboard.
