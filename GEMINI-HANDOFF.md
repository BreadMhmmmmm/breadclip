# Handoff to Gemini: edge dragging and the editing pane (from 0.354.0-preview)

Written by Claude, 2026-12-08. Two faults to fix. Delete this file when both are done and recorded in `HANDOFF.md` section 8.

The user wants motion that feels "smooth and Apple like". They judge it by using the app, so judge it on film of the real screen.

## Where things stand

- Branch `audit/2026-12-comprehensive`, local only. `fef0261` is 0.354; `d94ce07` is your 0.351-0.353 work, committed unchanged.
- Windows start-up opens `artifacts/portable-20261208-v0.354.0-preview` (changed and read back on 2026-12-08, at the user's request). Your notes say 0.352 and 0.353 were set, but the registry still held 0.349: read the value back after changing it. The user's running copy was still 0.353.
- `website/`, and the website entry in `HANDOFF.md`, are Antigravity's uncommitted work. Do not commit, change or revert them.

### What 0.354 changed
Your 0.353 animation did not cover dragging the title bar. Windows changes the size inside its own move loop, so the user saw two layouts at once, then half-painted controls, then the animation.

- `Tray/WindowMorph.cs`: draws the whole window on its own thread (Direct2D on a DirectComposition surface).
- `Tray/RecorderWindow.Morph.cs`: starts it at `WM_WINDOWPOSCHANGING`, lays the real window out once at 1/255 opacity, then reveals it.
- It handles maximise, restore, snap and pulling free. `_titleMove` (SC_MOVE) separates these from edge drags, where `_isDragResizing` is true.
- `WindowResizeAnimator` is now used only for layout jumps during an edge drag.

**Keep this working.** Do not go back to a child control drawn over the form: it cannot hide a slow layout.

## Fault 1: dragging a window edge is slow

Time for one step of an edge drag, from `window-resize`, in ms:

| Page | 0.354 median | 0.354 p95 | 0.353 median, same evening |
|---|---|---|---|
| Home | 114-116 | 146-153 | 127 |
| Clips | 84 | 93-100 | 89 |
| Edit Clip | 317-325 | 411-421 | 346 |
| Settings | 132-136 | 144-145 | 139-145 |
| Customisation | 104-110 | 125-128 | 110-115 |

Your own run earlier that day was faster on four pages (Home 78, Clips 60). 0.353 also measured slower when repeated that evening, so compare old and new builds back to back.

**Known**
- A step is a synchronous layout, then repaint. In one trace of a programmatic size change on Home (not an edge drag), `base.OnResize` took 108 ms, and 71 ms more passed before `SizeChanged` was raised.
- Every step also calls `CaptureResizeRegions()` in `RecorderWindow.OnResize` (about line 2387). Once the animator is running, every step also takes a full window snapshot (`CaptureLiveAfterSnapshot`). The cost of each has not been measured.

**Not known:** which controls take the time. Profile before changing anything, starting with Edit Clip.

**Suggested order**
1. Time layout, paint, region capture and snapshot separately per step, per page.
2. Remove repeated work: nested `PerformLayout` calls, layout of hidden pages, font or scale changes, timeline and filmstrip redraws.
3. If that is not enough, consider `WindowMorph`'s approach for edge drags: the picture follows the edge every frame while the real window is laid out less often behind it. That is a larger change, so explain it to the user first.

**Suggested target** (mine, not the user's): the edge stays with the pointer and steps have a p95 under 16 ms. If a page cannot reach that, report the real figure.

**Test gap:** `window-resize` sends its own size steps and never drags a real edge. Add a filmed edge drag to `Verification/WindowDragChecks.cs`: right edge, bottom edge and corner, slow and fast, crossing the width where the sidebar collapses.

## Fault 2: the editing pane's picture jumps as it lands

`pane-motion` reports `10-open-1280: picture changed after landing` (15-20 frames, about 595-717 ms after the press). It failed in all three runs on 2026-12-08: two on 0.354 code, one on 0.353. You recorded 3/3 passes on 0.351. Whether something since then caused it is not established.

**Evidence:** `artifacts/handoff-0.354/pane-jump-settled-difference.png` shows the jump frame, the settled frame, and the difference.
- The video sits about 3 px higher in the moving picture than in the real editor.
- The pane's edge and grip are about 1 px further left.
- The pane's own contents match.

So the picture stays up slightly out of place, then the real controls replace it.

**Where to look**
- `Tray/PaneStage.cs`: `Move` works out the video's place from `inset`, `_gap` and `_aspect`. `SettledAsync` and `Lower` do the handover.
- `Tray/TimelineWorkspace.cs`, about lines 105-130: calls `SettledAsync`, then `Lower`.

**To check first, not confirmed:** log the stage's bounds, `_video` rectangle and `Shown` just before `Lower`, beside the real `VideoSurface` picture bounds and pane width. A 3 px vertical difference may mean the real preview has a different height or aspect from the one the stage assumed at this window size. Fix that mismatch; do not loosen the check or hide it with a fade.

**Done when** `pane-motion` passes at least five runs in a row, with the other window sizes still passing.

## Running the checks

Use Git Bash in the app folder. Evidence folders must be new each time.

```
./tools/dotnet10/dotnet.exe build InstantReplay.sln -c Release --nologo -v q
X=Verification/bin/Release/net10.0-windows10.0.22621.0/win-x64/BufferChecks.dll
./tools/dotnet10/dotnet.exe exec $X library-preview artifacts/audit-20261207/tracks-fixture <new folder> <mode>
./tools/dotnet10/dotnet.exe exec $X
```

- The last line runs the main suite: 100/100 on 0.354.
- Modes that must still pass: `window-drag`, `window-resize`, `dock-layout`, `monitor-move`. `resize-polish` already fails on 0.353 ("Sequence contains no matching element").
- Set `TEMP` and `TMP` to a private folder for tests.
- `window-drag` moves the real mouse. These modes also open windows on the user's screen. **Ask the user before each session of them**; their earlier "go" covered my runs only.
- `window-drag` options: `RESIZE_FILM` (path to ffmpeg; films the main screen at 120 fps), `RESIZE_PAGES` ("Home,Edit Clip"), `RESIZE_ONLY` ("1-drag,2-drag"; `none` films nothing), `RESIZE_TRACE=1`.
- Films show whatever is on the user's screen. Keep them local and delete them afterwards, as I did.
- Copies of my scripts are in `artifacts/handoff-0.354/`. `rzmany.py` and `rzsheet.py` make frame sheets, and still use paths under `artifacts/audit-20261207/`.

## Rules

- Never close the user's running Bread Clip, write into a package folder, or start a package beside it. Starting one without `--data-directory <private folder>` uses the user's real settings and clips.
- Never touch port 8765.
- No new dependencies, always-running timers, or changes to settings or clip file formats. Respect `UiMotion.Enabled`.
- Keep each file's line endings.
- Bump `Version` in `Tray/InstantReplay.Tray.csproj` and package to a new folder. Update `HANDOFF.md` section 8, `audit/TEST_REPORT.md`, `audit/BUG_REGISTER.md` (next ID BC-065) and `audit/CHANGELOG.md`.
- Commit locally, adding files by name. Do not push.
- Report what was measured, including what still fails.

## Not tested in 0.354

The packaged build by hand, 125-200% display scaling, and resizing with a game running.
