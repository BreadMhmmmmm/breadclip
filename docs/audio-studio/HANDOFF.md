# Audio Studio handoff

Current milestone: Phase 2, endpoint/session discovery verified and the lab WaveRT cable compiled. The guest cable has carried real stereo PCM. Transport continuity and the native real-time engine remain open.

- Code changed: Core/Audio/AudioStudioDiscovery.cs, Verification/AudioStudioDiscoveryChecks.cs, Verification/AudioStudioCableChecks.cs, Verification/Program.cs.
- Lab driver source: driver/0001-lab-cable.patch, applied to the pinned Microsoft sample. Focused queue test: driver/PcmQueueChecks.cpp.
- Documentation changed: docs/audio-studio, top-level HANDOFF.md.
- Rollback: use local branch audio-studio-baseline (`d19d526`) or artifacts/audio-studio-source-baseline.zip. This ZIP is a source checkpoint, not an app package.
- Decisions: use documented Windows/app routing where supported, validate a WaveRT cable before adding system-wide UI, keep advanced processing in user mode, reuse the existing replay clock/buffer/muxer, and require approved fallback destinations for private audio.
- Open dependencies: The accelerated Enterprise evaluation guest passed the two-pass live WASAPI cable smoke with cyclic WaveRT buffer support. The clean pre-driver snapshot is available. Guest package removal passed. All six default endpoint IDs matched across reinstall. Comparison after removal, snapshot restore, sustained timing, multiple clients, production signing and hardware validation remain open.
- Known issues and failed checks are in TEST_RESULTS.md. After a guest restart, six of twelve two-pass transport trials failed. Interior gaps occurred at different capture positions and on both tone pairs. The cause is unknown.

From the source root:

```powershell
git switch feature/audio-studio
.\tools\dotnet10\dotnet.exe build .\InstantReplay.sln -c Release --nologo -v q
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll audio-studio-discovery
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll audio-studio-cable
```

**Next implementation task:** correlate the intermittent dropout with render and capture positions, queue occupancy, underruns and full-wrap discards. Repeat the sustained transport check and compare default endpoint IDs after removal before wiring the routing engine.

The original guest returned to a black screen after reset and is paused. BreadClip Audio Recovery is a linked clone of the clean pre-driver checkpoint and reached the Administrator sign-in screen. Its optical media is AudioStudioBufferDiagnosticsRecovery.viso, which adds the self-contained verifier archive to the diagnostic runner media. Confirm the audit desktop before preparing guest-only signing and the lab device. The original guest's trace remains on its disk.

The recovery guest ignored a graceful shutdown request. A cold start with all three optical drives empty reached the Windows sign-in background but did not provide a usable sign-in or desktop. Guest keyboard and a mouse click on the power menu did not open controls. This rules out the attached diagnostic image as a requirement for the failure. Keep the original guest preserved and use a fresh Windows setup rather than repeatedly resetting the same checkpoint.

Created BreadClip Audio Fresh Lab with a new 80 GiB dynamically allocated VDI, no NIC or audio passthrough, and the stock Enterprise evaluation ISO. A cold boot with guest-only keystrokes reached Windows Setup. Setup advanced through the license screen and then stayed on Please wait before showing disk selection. The new VDI was still at its initial size at last check. Both earlier guests are preserved.

Fresh guest setup progressed to Ready to install without another reboot. Verified that the new lab VDI is the only writable disk and there are no shared folders, then started Windows 11 Enterprise Evaluation installation. Setup advanced from 9% to 10%. Evidence: artifacts/audio-studio-cable-prototype/fresh-install-1796013446921.png.

The fresh Windows 11 Enterprise Evaluation install reached a normal desktop after completing offline setup with a local BreadClipLab account and optional privacy settings disabled. The isolated guest has no NIC and the local account has no password. The desktop watermark reports the evaluation is expired while offline. Evidence: artifacts/audio-studio-cable-prototype/fresh-desktop-1796017317367.png. Clean checkpoint, guest evaluation activation, optical tool slots and guest test signing are still pending.

The fresh guest completed shutdown. Saved the powered-off checkpoint fde21cc9-a77e-458c-bbc4-f169e3920f4c and attached the diagnostics and EWDK discs. The next boot reached the Windows spinner, then a black console. Temporarily attached NAT to attempt free evaluation activation, then disconnected the link when the desktop did not appear. Activation and live driver testing remain unverified.

Fresh guest black screen cleared after the Windows display reset shortcut (Win+Ctrl+Shift+B) sent only to the VM. Microsoft reported successful Enterprise Evaluation activation over temporary guest NAT, then the link was disconnected before guest-only test signing was set. Disabled monitor and standby timeouts in the guest. Guest restart requested to apply test signing. Evidence: artifacts/audio-studio-cable-prototype/fresh-test-signing-1796022129163.png. Next verify the restarted desktop, prepare the disposable signing certificate and verifier, and run buffer diagnostics.

The fresh guest now runs driver 23.59.59.2 in Test Mode with its link disconnected. All eight traced continuity trials failed and each exercised all three driver loss paths. Compare a traced batch with a no-collector control on the same guest, and add one bounded first-event frame marker per loss path before tuning buffer timing. The runner now requires the actual DevGen instance ID. On the existing diagnostic disc the older script still has the original guest ID.

The fresh guest is now on 23.59.59.3. In the timestamped batch, 5/8 trials failed and all 13 capture summaries showed queue underruns only. The next implementation task is a bounded queue reserve experiment with a matching no-reserve control and a latency check. Keep the analyzer thresholds unchanged.

The guest has the lab-only 23.59.59.4 reserve experiment. It did not meet the continuity gate. Keep 23.59.59.3 as the no-reserve baseline. The next task is to distinguish startup/drain underflow from in-tone underflow and confirm whether the two WaveRT streams advance using a common timing origin before considering more buffering.

The 23.59.59.4 reserve driver subsequently passed 20 consecutive short two-pass trials without DebugView. Keep it as a lab candidate. Next run a longer continuous signal without DebugView and measure onset with a matched 23.59.59.3 control before accepting the reserve.

The 23.59.59.4 reserve candidate passed the 60-second shared WASAPI continuity test with DebugView off. The new verifier command is audio-studio-cable sustain <render ID> <capture ID>. Next measure the transport latency with a matched no-reserve control.

The no-reserve control is complete. The reserve is the better lab candidate in the sequential same-guest comparison, although its 6/8 timing batch confirms remaining intermittent failures. The reserve package is restored in the guest. Next verify repeated sustained transfer under defined load and distinguish actual in-tone loss from verifier capture startup.

Repeated 60-second testing still fails intermittently with the reserve. The updated verifier gates playback on actual capture startup. Next reproduce the long run with this verifier and correlate interior gaps with guest scheduling and the driver's queue consumption.
