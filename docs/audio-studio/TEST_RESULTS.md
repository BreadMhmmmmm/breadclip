# Audio Studio test results

| Check | Result |
| --- | --- |
| Baseline Release solution build | Passed, 0 errors. |
| Isolated hidden tray and replay save reference runs | Passed. Four replay saves returned valid size/duration. Timing and test limits are in PERFORMANCE.md. |
| Release solution build after adding discovery | Passed, 0 errors, 69 existing warnings. |
| Native Audio Studio discovery | Passed. 84 endpoints and 30 sessions observed. The test opened a shared client without playback and verified its own Windows session, endpoint role, mix format, unchanged default playback endpoint and pre-cancellation. Only counts were logged. |
| Cable smoke analyzer self-test | Passed. Stereo PCM16 and float32 positives, swapped channels, missing tail and stale post-stop tones. Verification Release build passed with 0 errors. Live WASAPI cable proof requires the guest prototype. |
| Microsoft WaveRT sample build | Passed. Pinned unmodified sample built with EWDK 28000.3231, x64 Debug, exit 0. Driver signing and catalog generation disabled for this compile-only proof. Logs in `artifacts/audio-studio-ewdk-baseline-28000/build.log`. |
| Lab cable patch application | Passed with `git apply --check --index` against Microsoft revision `d49bb7d72f3651952b2b6e4ad28d14fe2247eb69`. |
| Patched lab driver x64 Debug | Passed using EWDK 28000.3231, single MSBuild node. Parallel Rebuild hit an MSBuild RemoveDir task instantiation error. The build emitted an unsigned SYS and INF. Evidence in `artifacts/audio-studio-cable-prototype/build.log`. |
| Release solution build after driver patch | Passed with 0 errors and 69 existing warnings. Read-only Windows discovery and cable signal self-test both passed again. |
| Native PCM queue | Passed with MSVC /W4 /WX. FIFO order, wraparound, queued-data overflow, oversized write, zero-filled underrun, explicit discard and clear. Evidence in `artifacts/audio-studio-cable-prototype/queue-check.log`. |
| Default regression suite | Incomplete. Stopped at 45 seconds after Gaming Mode, Home layout, sidebar motion and replay game attribution passed. Rerun after the lab patch stopped at the same point. The next check is AppUpdateChecks.Core, which has a documented stall on this host. Evidence in `artifacts/audio-studio-cable-prototype/regression.log`. |
| Self-contained guest verifier | Windows x64 publish passed and the executable passed its analyzer self-test. The selected .NET and Windows Desktop runtimes are bundled. Guest execution is pending. |
| Headless Windows guest boot | Incomplete. VirtualBox software emulation reached virtual TPM firmware, but no guest framebuffer or Windows Setup was observed after about five minutes. VM state saved. See `artifacts/audio-studio-cable-prototype/guest-boot.log`. |
| Endpoints, external microphone, Discord, OBS, DSP, UI/DPI, failover, signing and soak | Pending. Discovery is read-only. No virtual device or Studio UI has been installed, shipped or validated. |

Hardware evidence is limited to the local Windows 11 x64 Ryzen/RTX reference PC and its active shared playback setup. Intel CPUs and graphics, AMD GPU encoding, laptop hybrid, USB/interface, Bluetooth transitions, other Windows builds, clean guest/production installation and user-facing Sonar comparison are unverified.

- The patched INF passed WDK InfVerif /w. Inf2Cat generated the 10_GE_X64 catalog with zero errors and warnings from the compiled package in artifacts/audio-studio-cable-prototype/guest-driver-catalog. Signing, driver loading and the live WASAPI check remain pending.

- Retested acceleration with a fresh, diskless and network-disabled VirtualBox probe using the native Windows hypervisor backend. WHvSetupPartition returned E_ACCESSDENIED again. The probe was unregistered, the lab remains saved, and host Memory Integrity stayed enabled.

- The self-contained endpoint-list verifier ran on the host and reported no active lab devices. The existing analyzer self-test passed and invalid arguments exited with status 1. The positive endpoint-list case requires the installed guest driver.

- The two-pass cable verifier built in Release and passed synthetic PCM16 and float32 checks. Fixtures reject a 20 ms aligned dropout, channel leakage, swapped channels, missing tail, unexpected tones from the other run, and audible lead or tail. Actual driver transport remains untested.

- The WaveRT teardown patch applied to the pinned source, rebuilt with EWDK 28000.3231 and passed INF validation. Inf2Cat generated a fresh x64 catalog with zero errors and warnings. The unsigned package and two-pass verifier are staged on AudioStudioGuestTestTeardown.viso. Stream shutdown remains untested in the guest.

- The native PCM queue matched a fixed-seed reference FIFO over 10,000 mixed operations. Frame-aligned writes, reads, overflow, underrun, discard and reset were exercised, including output-boundary checks. MSVC /W4 /WX passed. This is a single-threaded queue test. WaveRT callbacks and timing still require guest validation.

- Reproduced the lab driver from a fresh copy of tracked files at Microsoft revision d49bb7d72f3651952b2b6e4ad28d14fe2247eb69. The committed patch applied with git apply --index, the clean EWDK 28000.3231 x64 Debug build passed, and InfVerif /w accepted the result. See artifacts/audio-studio-cable-clean-check/build.log. Signing and catalog generation were off for this build.

- In the activated, hardware-accelerated Enterprise evaluation guest, DevGen and PnPUtil installed the test-signed cable and reported Started (oem1.inf). Windows exposed Speakers (Bread Clip Lab Cable) and Microphone Array (Bread Clip Lab Cable). The verifier was updated to accept those exact names and confirmed both active endpoint IDs. Its first live test failed in shared render AudioClient.Initialize with 0x80070032 (request not supported), before any PCM verification. Guest evidence is in C:/BreadClipLiveCable.log and artifacts/audio-studio-cable-prototype/guest-live-wasapi-initialize-failure.png. Rollback and default-role stability remain untested.

- The guest render probe independently attempted shared polling in the endpoint mix format, shared event mode in that same format, and the original PCM16 event request with conversion. All returned 0x80070032. The endpoint mix format reported 48 kHz stereo extensible float32. This rules out a failure unique to the verifier's PCM16 conversion request. The miniport callback producing the failure is still unconfirmed. Evidence is in artifacts/audio-studio-cable-prototype/guest-render-probe.png.

- Confirmed the failing callback with a guest-only A/B build. Only AllocateAudioBuffer changed from STATUS_NOT_SUPPORTED to STATUS_DEVICE_NOT_READY. Shared polling, shared event, and PCM16 event with conversion all changed from 0x80070032 to 0x80070015. The guest is currently on the diagnostic build. The tracked driver patch does not include this diagnostic. Evidence: artifacts/audio-studio-cable-prototype/guest-callback-probe.png. No PCM transfer was observed.

- Live proof passed on the accelerated Windows 11 Enterprise evaluation guest with the test-signed cyclic-buffer driver revision 23.59.59.1. Shared mix polling, shared mix event, and PCM16 event with conversion all initialized. The self-contained WASAPI verifier passed both playback/capture runs, including stereo isolation and silence before playback and after stop. Evidence: artifacts/audio-studio-cable-prototype/guest-cyclic-live-pass.png and guest C:/BreadClipCyclic.log. Long-run timing, cyclic underruns under load, default roles, rollback and production signing remain unverified.

- Guest package removal passed. PnPUtil removed the lab device and all three matching lab-only packages. The verifier found no active lab endpoints afterward, and Windows still listed the guest High Definition Audio speakers and microphone. No pre-install evidence of individual default roles was captured, so default-role preservation and clean snapshot restore remain unverified. Evidence: artifacts/audio-studio-cable-prototype/guest-rollback.png and guest C:/BreadClipRollback.log.

- The Release verifier's read-only defaults command reported all six Windows render and capture default roles on the host. All six endpoint IDs matched before and after reinstall in the accelerated guest. The immediate transport check failed continuity. Two of three settled trials passed. The failed 700/1300 Hz run reported 99 good blocks, 13 low-level blocks, zero leaking blocks and at least one interior gap. The screenshot clips the exact gap count. Evidence is in artifacts/audio-studio-cable-prototype/guest-default-roles.png and guest C:/BreadClipDefaultRoles.log. The dropout cause and default roles after removal remain unverified.

- After an isolated guest restart, the frame-reporting verifier completed 12 two-pass shared WASAPI trials on the same cyclic driver. Six passed and six failed. Observed first bad blocks included capture frames 20,160 and 88,320, approximately 420 ms and 1,840 ms from capture start, on different tone pairs. These are analyzer block positions and do not identify the driver event or exact number of dropped samples. Evidence is in artifacts/audio-studio-cable-prototype/guest-frames-final-1795993665990.png and guest C:/BreadClipContinuityFrames.log.

- The guest rejected the WPR Audio file profile with 0x80070032. A provider-only logman session for Microsoft-Windows-Audio started and stopped successfully and wrote guest C:/BreadClipAudio.etl. Six of 12 trials failed while tracing, matching the previous untraced failure count. Correlation to a specific Windows Audio event or driver buffer operation remains unverified. Evidence: artifacts/audio-studio-cable-prototype/guest-logman-1795994171117.png.

- The verifier now includes a UTC request window and process ID with validation failures so future traces can be narrowed to the relevant pass. Release build to an isolated output directory and the synthetic cable analyzer passed. The request window bounds user-mode capture and does not provide a hardware timestamp. The earlier trace lacks the new markers, and the guest showed a black screen during its trace read. Live validation of the new output remains open.

- Added a deterministic native queue fixture for callback batching. When capture requests 20 ms after render has supplied 10 ms, the queue inserts 10 ms of silence even though render subsequently brings aggregate movement in line. The fixture and the existing 10,000-operation FIFO check passed with EWDK MSVC /W4 /WX. This establishes a possible failure mechanism and does not attribute the guest dropouts to it.

- Recovered access to the guest command prompt from Windows setup and confirmed C:/BreadClipAudio.etl survived the restart (69,828,608 bytes). Get-WinEvent found no matches for Microsoft-Windows-Audio event IDs 18, 19, 26-49 and 142 in that file. Evidence: artifacts/audio-studio-cable-prototype/guest-trace-events-1795995177988.png. The filtered result does not establish whether the required events were enabled or whether the driver reported buffer loss.

- EWDK x64 Debug built with lab counters for capture queue underrun bytes, capture ring skips, and render full-wrap bytes. The diagnostic format string is present in the SYS. The patch reverse check passed against the build source. The driver logs a per-capture summary when capture stops. The build is unsigned and guest collection is pending.

- Recovered provider events 123 and 124 from the previous ETL, confirming Get-WinEvent could read Microsoft-Windows-Audio events from the file. The earlier glitch-ID query still returned no matches.
