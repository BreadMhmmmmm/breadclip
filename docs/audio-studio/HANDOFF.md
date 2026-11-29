# Audio Studio handoff

Current milestone: Phase 2, endpoint/session discovery verified. Driver and real-time engine work remain open.

- Code changed: Core/Audio/AudioStudioDiscovery.cs, Verification/AudioStudioDiscoveryChecks.cs, Verification/AudioStudioCableChecks.cs, Verification/Program.cs.
- Documentation changed: docs/audio-studio, top-level HANDOFF.md.
- Rollback: use local branch audio-studio-baseline (`d19d526`) or artifacts/audio-studio-source-baseline.zip. This ZIP is a source checkpoint, not an app package.
- Decisions: use documented Windows/app routing where supported, validate a WaveRT cable before adding system-wide UI, keep advanced processing in user mode, reuse the existing replay clock/buffer/muxer, and require approved fallback destinations for private audio.
- Open dependencies: finish Windows setup in the disposable x64 guest, then take a clean checkpoint. EWDK is staged and the pinned sample compiles. Production still needs publisher/Microsoft signing and a hardware validation route. See DRIVER_DEPLOYMENT.md.
- Known issues and failed checks are in TEST_RESULTS.md. No Studio-specific defect was observed in the exercised discovery path.

From the source root:

```powershell
git switch feature/audio-studio
.\tools\dotnet10\dotnet.exe build .\InstantReplay.sln -c Release --nologo -v q
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll audio-studio-discovery
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll audio-studio-cable
```

**Next implementation task:** adapt the pinned Microsoft Simple Audio Sample at `d49bb7d72f3651952b2b6e4ad28d14fe2247eb69` to replace its synthetic capture and render-to-file paths with bounded PCM transfer for one explicit render/capture pair. Build the change using the staged EWDK. Finish guest Windows setup and prove transport with the native cable smoke before app integration. The discovery snapshot has no production callers. Add notification ownership and engine supervision alongside the guest prototype.
