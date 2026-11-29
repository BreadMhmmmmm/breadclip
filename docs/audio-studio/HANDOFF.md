# Audio Studio handoff

Current milestone: Phase 2, endpoint/session discovery verified and the lab WaveRT cable compiled. Guest endpoint proof and the native real-time engine remain open.

- Code changed: Core/Audio/AudioStudioDiscovery.cs, Verification/AudioStudioDiscoveryChecks.cs, Verification/AudioStudioCableChecks.cs, Verification/Program.cs.
- Lab driver source: driver/0001-lab-cable.patch, applied to the pinned Microsoft sample. Focused queue test: driver/PcmQueueChecks.cpp.
- Documentation changed: docs/audio-studio, top-level HANDOFF.md.
- Rollback: use local branch audio-studio-baseline (`d19d526`) or artifacts/audio-studio-source-baseline.zip. This ZIP is a source checkpoint, not an app package.
- Decisions: use documented Windows/app routing where supported, validate a WaveRT cable before adding system-wide UI, keep advanced processing in user mode, reuse the existing replay clock/buffer/muxer, and require approved fallback destinations for private audio.
- Open dependencies: The accelerated guest runs the activated Windows 11 Enterprise evaluation in audit mode with networking disconnected. Clean pre-driver snapshot bac76a33-1ced-480f-9582-64eb3c3458fc is available. The guest-test-signed cable starts as oem1.inf and exposes both endpoints. Shared render initialization fails because the driver rejects the non-notification WaveRT buffer request. A guest-only diagnostic changed that callback status to STATUS_DEVICE_NOT_READY, and all three WASAPI probes changed from 0x80070032 to 0x80070015. Production signing remains open.
- Known issues and failed checks are in TEST_RESULTS.md. No Studio-specific defect was observed in the exercised discovery path.

From the source root:

```powershell
git switch feature/audio-studio
.\tools\dotnet10\dotnet.exe build .\InstantReplay.sln -c Release --nologo -v q
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll audio-studio-discovery
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll audio-studio-cable
```

**Next implementation task:** support the WaveRT cyclic buffer requested by the shared engine. Preserve the independent notification path, bounded PCM transfer, format and DRM guards. Replace the guest-only diagnostic driver and rerun the render initialization and two-pass cable checks.
