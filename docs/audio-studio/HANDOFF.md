# Audio Studio handoff

Current milestone: Phase 2, endpoint/session discovery verified and the lab WaveRT cable compiled. Guest endpoint proof and the native real-time engine remain open.

- Code changed: Core/Audio/AudioStudioDiscovery.cs, Verification/AudioStudioDiscoveryChecks.cs, Verification/AudioStudioCableChecks.cs, Verification/Program.cs.
- Lab driver source: driver/0001-lab-cable.patch, applied to the pinned Microsoft sample. Focused queue test: driver/PcmQueueChecks.cpp.
- Documentation changed: docs/audio-studio, top-level HANDOFF.md.
- Rollback: use local branch audio-studio-baseline (`d19d526`) or artifacts/audio-studio-source-baseline.zip. This ZIP is a source checkpoint, not an app package.
- Decisions: use documented Windows/app routing where supported, validate a WaveRT cable before adding system-wide UI, keep advanced processing in user mode, reuse the existing replay clock/buffer/muxer, and require approved fallback destinations for private audio.
- Open dependencies: the local x64 lab passed TPM initialization and rejected the no-prompt optical wrapper. The original Microsoft ISO booted past the DVD prompt through the UEFI Boot Manager. The guest read 632 MB from the DVD. The latest headless resume stayed at the boot splash for over seven minutes with no new optical reads. The VM is saved. Use a working hardware-accelerated Windows guest for live validation. Windows Setup remains unobserved. Resume it headlessly or use an accelerated, isolated Windows guest. Take a clean checkpoint after Windows setup. EWDK is staged and the patched lab driver compiles. Production still needs publisher/Microsoft signing and a hardware validation route. See DRIVER_DEPLOYMENT.md.
- Known issues and failed checks are in TEST_RESULTS.md. No Studio-specific defect was observed in the exercised discovery path.

From the source root:

```powershell
git switch feature/audio-studio
.\tools\dotnet10\dotnet.exe build .\InstantReplay.sln -c Release --nologo -v q
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll audio-studio-discovery
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll audio-studio-cable
```

**Next implementation task:** finish Windows setup in the isolated guest and take a clean checkpoint. Build a guest-test-signed package, install only in that guest, enumerate the two lab endpoints and run the WASAPI cable smoke with their explicit IDs. Verify endpoint identity and shared-format negotiation, stop/restart, protected-content blocking, and capture silence before adding the routing graph or UI. See DRIVER_DEPLOYMENT.md.
