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
- [ ] Build Customisation A
- [ ] Functional inventory: every control, keyboard path, restart persistence
- [~] Performance: one 30 s live sample only. Packaged start-up, idle, recording, long-run memory and frame times outstanding
- [ ] Motion: rapid and interrupted use, reduced motion, token/document mismatch (BC-018)
- [~] Scaling: simulated client sizes only. Real DPI, snap, monitor moves outstanding
- [~] Themes: Dark and Light scanned; other themes outstanding
- [~] Accessibility: names and target sizes scanned; keyboard, contrast, screen reader outstanding
- [ ] Recording stress and game FPS
- [~] Failure scenarios: existing suite plus injected microphone loss; the rest outstanding
- [ ] Independent review of the diff
- [ ] Version bump, HANDOFF.md, packaged build and package verification
- [ ] AUDIT_REPORT, PERFORMANCE_REPORT, DESIGN_REVIEW, REDESIGN_CONCEPTS, TEST_REPORT, CHANGELOG, FINAL_RECOMMENDATIONS

## Commands (Git Bash, source root)
```
./tools/dotnet10/dotnet.exe build InstantReplay.sln -c Release --nologo
./tools/dotnet10/dotnet.exe exec Verification/bin/Release/net10.0-windows10.0.22621.0/win-x64/BufferChecks.dll
./tools/dotnet10/dotnet.exe build audit/tools/UiAudit/UiAudit.csproj -c Release --nologo
./tools/dotnet10/dotnet.exe exec audit/tools/UiAudit/bin/Release/net10.0-windows10.0.22621.0/win-x64/QaAudit.dll <new output folder>
```
