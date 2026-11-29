# Bread Clip pre-release UI handoff

Source: `C:\Users\ashas\Downloads\InstantReplay.Poc`. Evidence: `artifacts/pre-release-ui`. Keep the installed copy and user profile out of test fixtures. Release requires the user's review.

- [x] Capture the current build at 1080p and 1440p client sizes and compact window sizes. Baseline: `artifacts/pre-release-ui/baseline`.
- [x] Restore saved windowed/maximized state and prevent overlap in the Home microphone row.
- [x] Build Release, pass 91 default checks, and capture the final viewport and 14-theme Home matrix.
- [x] Pass setup/tour, hotkeys, update popup, editor trim and crop, audio-track edit/compression, standalone compression dialog, native sharing, and generated 60 FPS capture. Measure hidden tray and 100-playable-clip gallery.
- [ ] Reproduce native Snap and DPI transitions on Windows at the requested scales. Assess the window minimum before making a change.
- [ ] Trace native drag, quality dropdown, and splash pacing. Verify the editor-to-share handoff after the failed segmented quality assertion.
- [ ] Complete interactive deletion, storage relocation, active recording resize, large playable library and hardware/gameplay checks described in `PRE_RELEASE_UI_AUDIT.md`.

From the source root:

```powershell
& .\tools\dotnet10\dotnet.exe build .\InstantReplay.sln -c Release --nologo -v q
$checks = '.\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll'
& .\tools\dotnet10\dotnet.exe $checks
$env:BREADCLIP_PRE_RELEASE_UI = '1'
& .\tools\dotnet10\dotnet.exe $checks scaling-visual-proof artifacts/pre-release-ui/new-visual-run sample.mp4
```

Use a fresh evidence folder per run. Wait for the verification executable to exit before rebuilding the same output folder. The visual harness uses a native WinForms window with synthetic client dimensions at the monitor's actual DPI. Repeat physical DPI, window dragging and Snap checks on the relevant Windows display configurations separately.

Focused commands for a new run:

```powershell
& .\tools\dotnet10\dotnet.exe $checks onboarding-smoke ./artifacts/pre-release-ui/setup-next
& .\tools\dotnet10\dotnet.exe $checks audio-tracks-smoke sample.mp4 ./artifacts/pre-release-ui/audio-next
& .\tools\dotnet10\dotnet.exe $checks capture-cadence-60-smoke ./artifacts/pre-release-ui/cadence-next
```

Use `library-preview <fixture-directory> <new-evidence-directory> dropdowns` and `splash-redesign` for motion follow-up. The `share-form` mode expects a true 1080p fixture named `source.mp4`. The prior attempt is in `share-form-retest.log`. Run `compression-dialog-smoke <fixture.mp4> <new-evidence-directory>` for the dialog itself.
