# Audit checklist

Resume here. Branch `audit/2026-12-comprehensive`. Raw evidence: `artifacts/audit-20261207/` (not in Git).
Status: `[x]` done with evidence, `[~]` partly done, `[ ]` not started, `[!]` blocked.

- [x] Checkpoint of 0.345.0-preview (`224da10`) and audit branch
- [x] Baseline build, suite (96/96) and 122 screenshots
- [x] Isolated UI scanner (`audit/tools/UiAudit`)
- [x] P1 and log/thumbnail fixes (`41ede35`)
- [x] First layout, icon and wording fixes (BC-004 to BC-015)
- [x] Editing pane concepts rendered and compared. **User chose B (tool rail), 2026-12-07**
- [x] Settings concepts (3) rendered and compared. **User chose B (cards), 2026-12-07**
- [x] Customisation concepts (3) rendered and compared. **User chose A (categories with fixed preview), 2026-12-07**
- [x] Build editing pane B: `editor-rail` check 7/7, suite 98/98, scan of 164 page states clean except 6 small Home/Clips targets. Dark and Light only
- [x] Build Settings B: `settings-board` check 5/5, suite clean, foreground scan of 134 page states clean except 6 small Home/Clips targets. Dark and Light only. Discord "Connect" not tried with a live recording
- [x] Build Customisation A: `customisation-board` check 10/10, suite clean, foreground scan of 154 page states with no overflow or overlap. The scan found 5 unnamed colour buttons (50 results); fixed and covered by the check, scan not repeated. 6 small Home/Clips targets remain. Dark and Light only. Older checks: `scroll-splash` and `interaction-polish` fail as before, `customisation` times out as before, `customisation-polish` now passes its Customisation part and now passes fully (BC-036 was an outdated check)
- [x] Replay controls in narrow and full-size windows (user request, BC-039)
- [~] Functional inventory: covered by the checks in `TEST_REPORT.md`; Home layout restart tested. Not every control by hand or every setting across a restart
- [~] Performance: original against current, first window and a 30-minute recording measured (`PERFORMANCE_REPORT.md`). Packaged start-up timed on 0.346; game FPS and runs over 2 hours outstanding
- [~] Motion: pane, sidebar, routes, rapid switching and reduced motion checked. Smaller animations not reviewed one by one
- [~] Scaling: simulated client sizes, plus real moves, half-width, maximise, minimise and restore on 2560x1440 and portrait 1080x1920 at 100% (`monitor-move`). Real 125/150/200% scaling, Snap gestures and other monitor sizes outstanding. The 1094 px minimum (chosen by the user) means a half of a 1920 px screen cannot hold the window
- [x] Themes: 14 themes on 4 pages inspected at reduced size; main text contrast at least 4.5:1
- [~] Accessibility: names, target sizes, Tab order and contrast checked; High Contrast and a real screen reader outstanding
- [~] Recording stress: capture, encoder, storage and export failures, shortcut lifecycle, folder change, two real screens, 30/144/240 FPS switching, 60 FPS cadence and Media Foundation fallback pass (`stress.sh`, private TEMP). Long sessions, real games and game FPS, sleep/resume, physical unplugging and low disk outstanding. `device-loss-smoke` and `physical-capture-smoke` not run: they could disturb the user's live recorder or display
- [~] Failure scenarios: suite, injected device loss and disk-full, damaged clips. Physical unplugging, sleep/wake and a really full disk outstanding
- [x] Independent review of `224da10..d028bd0`: no P0/P1, 4 P2, 8 P3. Fixed as BC-040 to BC-046; BC-047 and BC-048 remain. Later commits not independently reviewed
- [x] 0.347.0-preview (BC-017, BC-055), HANDOFF.md, package built and 508 files verified. 0.347 package not launched
- [x] 0.348.0-preview: "On the video" editing pane (user chose concept 2), BC-022 to BC-025, BC-047, BC-048, BC-054. Package built, 508 files verified, launched with a private profile for timing
- [x] 0.349.0-preview: user feedback on the editing pane, BC-056 to BC-059. Package built, 508 files verified, **not launched** (the user's 0.348 was running)
- [x] 0.350.0-preview: Text, Blur, menu and track motion, separate audio, BC-060 to BC-063. Package built, 508 files verified
- [x] All reports written. No screen recordings

## Commands (Git Bash, source root)
```
./tools/dotnet10/dotnet.exe build InstantReplay.sln -c Release --nologo
./tools/dotnet10/dotnet.exe exec Verification/bin/Release/net10.0-windows10.0.22621.0/win-x64/BufferChecks.dll
./tools/dotnet10/dotnet.exe build audit/tools/UiAudit/UiAudit.csproj -c Release --nologo
./tools/dotnet10/dotnet.exe exec audit/tools/UiAudit/bin/Release/net10.0-windows10.0.22621.0/win-x64/QaAudit.dll <new output folder>
```
