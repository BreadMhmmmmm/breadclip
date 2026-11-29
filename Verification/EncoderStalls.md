# Native encoder stalls

The [isolated setup/drain profile](../gameplay-validation/20261023-encoder-latency-comparison-001/report.md) reproduced a five-second finalization wait without live capture, audio, or rolling retention. The low-latency experiment was reverted because its benefit was not established. Production encoding settings are unchanged.

## Save admission fix

Review found that save-triggered rotation still held the forwarding semaphore while waiting for an encoder slot. It now waits outside that gate, then rechecks the source/boundary and capacity. A competing rotation that already closed the requested boundary leaves the newer source open. The single two-second save deadline, two-encoder bound, and timer policy remain. Audio snapshots now follow the selected video's full span to retain available audio across PCM segment boundaries.

All 40 regressions pass. Controlled native handoff/remux and audio-span checks pass; the previously omitted synthetic tone is preserved within 1.2 ms, and live export failure/retry plus cleanup pass. One native verifier attempt crashed before exercising the new audio-span fixture; the identical repeat passed. Its cause remains untriaged. See [patch evidence and limitations](../gameplay-validation/20261023-save-admission-forwarding/report.md). This application-level fix does not resolve native encoder stalls.

## Pending-save retention correction

A [24 October deterministic reproduction and native export check](../gameplay-validation/20261024-pending-save-retention/report.md) found that waiting for encoding before pinning could let retention delete requested video/audio. Saves now pin available history before waiting, merge later completions, and refresh growing pinned PCM metadata after the existing audio barrier. Early pinning adds no disk flush. The new regression failed before the patch; all 42 checks and native H.264/AAC export now pass. A tone appended after the initial pin is preserved within 1.2 ms, and failure/success paths release expired files. A live save also decoded and cleaned up. This protects replay contents during waits; native encoder stalls remain unresolved.

## Recording-level Media Foundation lifetime

The retained crash dump places the faulting native thread in NVIDIA's H.264 MFT/Windows work queue; another thread was in `MFShutdown` at dump capture. This narrows investigation but does not prove causation. A native queue probe reproduced a missing recording-level platform reference. The recorder now holds that reference through encoder/export handoffs and releases it on disposal after draining those operations.

All 41 regressions, five native handoff/audio-span runs, and the updated 80-session profiler passed. Maximum measured finalization in the profiler was 62.62 ms; no rare stall or crash recurred. The crash is not proven resolved. See [dump findings, lifetime patch, and limits](../gameplay-validation/20261023-native-verifier-triage/report.md). The profiler now records its recording-wide runtime lifetime; older runs used the previous lifetime.

## Collect the next trace

The [subsequent six-minute continuous display run](../gameplay-validation/20261023-runtime-lifetime-desktop-144/report.md) reproduced a 5,023.49 ms finalization pause while the recording-level MF reference was held. Recording recovered with zero errors; the five-minute H.264/AAC replay fully decoded, retention remained bounded, and shutdown removed the buffer. The platform lifetime correction does not eliminate native finalization stalls. No crash occurred in that bounded run; controlled capture-error recovery and four consecutive fresh-session saves also passed.

Close EA FC and fully exit the EA app, including its tray icon, then right-click `Trace encoder stalls.cmd` in the project folder and choose **Run as administrator**. The preflight rejects remaining EA FC, EA Desktop, and EA AntiCheat game-service processes by name and PID before starting WPR. It does not close processes or stop services. Windows requires elevation for WPR's GPU/thread trace. The workload reads one desktop frame and runs 80 short hardware-encoder sessions, two concurrently. The workload limit is three minutes; WPR saving may take longer.

This uses installed Windows `wpr.exe`, its `GPU.light` profile in file mode, and the existing verification binary. No reset, installation, driver change, or security-setting change is performed. WPR adds diagnostic overhead, so this is not a recorder performance benchmark.

Evidence stays in a new `gameplay-validation/*-encoder-trace` folder:

- `encoder.etl`: system-wide GPU activity and CPU scheduling/stacks, for investigating a native wait. This can include local process/path metadata; it is not uploaded.
- `trace-session.json` and `wpr.log`: owned session identity and native command results.
- `profile/run.json`, `trials.jsonl`, and `summary.json`: encoder identity, assembly hash, process ID, QPC frequency/timestamps, and timing distributions.
- `workload.stdout.txt`, `workload.stderr.txt`, and any `failure.txt`.

At least 2 GiB free space is required initially; the workload stops if available space drops below 1 GiB. On workload failure or timeout, only its own child process is terminated and the trace is saved. If saving fails, only that unique WPR instance is cancelled. No default or unrelated trace is stopped. An existing incompatible trace can prevent startup; the script reports the failure without starting the workload. If both stop and cancellation fail, the error includes the exact owned-instance cleanup command. A forcibly closed terminal or power loss may require that manual cleanup; the instance name remains in `trace-session.json`.

The script reports trace collection completion separately from any performance conclusion. A rare stall must occur during tracing before its wait can be investigated. The [first successful trace](../gameplay-validation/20261023-162528-884-243f6732651b41e389a7988cbb3b8cac-encoder-trace/report.md) contains a clean 80-session run: all clips passed sample checks, representative clips decoded, maximum measured setup was 303.71 ms, and maximum finalization was 48.78 ms. Neither stage exceeded one second, including warmups (maximum setup 415.61 ms). The original Core hash is unchanged. No stall interval was available for targeted ETL analysis, which was not performed; the ETL is retained as a clean-run reference. Native setup/drain stalls remain unresolved. Forced GPU-reset testing remains deferred.

## Observe a live close without ETW

`ObserveEncoderWait.ps1` starts its own desktop rolling recorder at the 144 FPS cap for at most six minutes. The new `segment_closing` event precedes frame-source completion; the observer pairs it with `segment_written`. If a close remains pending for one second, installed Windows `dbghelp.dll` writes one local native minidump of that owned child. After the segment completes, the observer saves a short replay and stops. It checks exit, recorder errors, and buffer removal. A thirty-second shutdown grace precedes termination of an unresponsive owned child.

Run with PowerShell 7 from the project folder:

```powershell
& pwsh -NoProfile -File .\Verification\ObserveEncoderWait.ps1 -DisplayNumber 2
```

No administrator token, ETW session, reset, or installation is required. Exit other recorders first. Evidence stays under a new project `gameplay-validation` folder. The dump contains native stacks/modules and thread/memory-region metadata, without full process memory or GPU textures. `-ProbeOnly` checks collection after the first completed segment. The preflight dump was readable: 44 threads, no exception stream, clean child exit and buffer removal.

`InspectNativeDump.py` reads an existing dump through installed Windows `dbgeng.dll` and enumerates native thread stacks. Python is a developer-only dependency. It uses local module exports, without symbol-server access; nearest exports are not exact private function names. Normal observation dumps use the selected thread context, while exception dumps select their exception context.

A close-to-publication delay can include encoder setup, queued frames, finalization, release, or publication. Snapshot collection adds overhead and may miss a short wait. Inspect stacks and completed segment timings before classifying the delay. This observer establishes neither a performance pass nor a stall fix. Forced GPU reset remains deferred.

The [first six-minute observation](../gameplay-validation/20261023-encoder-wait-observation-001/report.md) completed 120 segments with zero recorder errors and clean buffer removal. Maximum close-to-publication was 86.39 ms; maximum finalization was 63.01 ms. No threshold crossing occurred, so no targeted dump was collected. All 41 regressions and pure tracking checks passed. The preflight replay fully decoded with nonzero audio. Native stalls remain unresolved.

A [second six-minute observation](../gameplay-validation/20261023-encoder-wait-observation-002/report.md), using unchanged code, also completed 120 segments without errors or backlog/boundary drops and removed its buffer. Maximum close-to-publication was 47.53 ms and finalization 29.52 ms. No targeted snapshot was triggered. Two clean bounded runs do not establish a fix for the earlier five-second pause; no encoder-setting change is justified by this evidence.

## Observe the isolated profiler without ETW

The same observer can now monitor the existing 80-session frozen-frame profiler:

```powershell
& pwsh -NoProfile -File .\Verification\ObserveEncoderWait.ps1 -EncoderProfile
```

This captures one image from the current primary display, stops live capture, then runs forty pairs of six-frame hardware-encoder trials. It preserves the two-encoder bound and a three-minute workload limit, with a thirty-second cleanup grace. No audio playback, rolling buffer, ETW session, administrator token, installation, or reset is needed. `-DisplayNumber` applies only to the live rolling mode; the existing profiler uses the primary display.

The profiler emits `encoder_trial_started`/`encoder_trial_completed` events around each actual encoding operation. A trial pending for two seconds triggers at most one local owned-child snapshot. This covers setup as well as frame submission, finalization, release, and publication; completed timing fields and native stacks are still needed to classify the wait. The observer lets all eighty trials finish, checks every completion plus the profile summary and child exit, and retains the profile under `profile/`. `-ProbeOnly` exercises snapshot collection after the first completion, without treating the snapshot as evidence of a stall. A preflight that ends without a completed dump now fails explicitly.

Tracking uses separate segment/trial keys, so completions cannot close an operation of the other kind with the same index. Trial warmup gets a two-second threshold while live closes retain one second. Evidence records workload/Core hashes, token state, and configured limits. `result.json` now reports `completedOperations` and `observedOperation`; historical results retain their original segment-specific fields.

The observer also retains the event-pair elapsed time after completion and checks native setup/finalization/release durations. If a slow operation completed before the polling loop could take a dump, `result.json` reports `SlowEncodeCompletedWithoutSnapshot` and includes that completion as `observedOperation`. A run without a snapshot or a qualifying completed timing now reports `NoSnapshotTriggered`; this does not certify absence of a stall. Duplicate completion lines cannot erase earlier evidence. `EncoderWaitSnapshot` and `SnapshotPreflight` retain their meanings. Event-pair durations use log wall-clock timestamps; native stage timings provide separate elapsed-time evidence. See [reproduction and checks](../gameplay-validation/20261025-observer-completed-waits/report.md).

The [24 October verification](../gameplay-validation/20261024-isolated-encoder-wait-001/report.md) completed a normal profile and a snapshot preflight, eighty valid clips each, with representative full decoding. The normal profile's maximum measured finalization was 39.24 ms. The preflight dump was readable with 49 native threads, including Media Foundation/NVIDIA stacks; it was deliberately untargeted. The live observer still saved a decodable H.264/AAC clip and removed its buffer. No rare stall was reproduced and no encoder fix is claimed. Gameplay impact comparison and forced GPU reset remain deferred by user choice.

A [bounded follow-up attempt](../gameplay-validation/20261024-isolated-encoder-wait-004/report.md) completed three more profiles: 240 sessions, 1,440 compressed samples, and representative full decoding in each run. Maximum measured finalization was 191.95 ms; maximum complete trial duration including warmups was 558.60 ms. No two-second trial or targeted snapshot occurred. All children exited and the final process check was clear. The attempt stopped at its stated limit without source or encoder-setting changes; the rare native pause remains unresolved.

## Checks

The [25 October live observation](../gameplay-validation/20261025-live-encoder-wait-001/report.md) completed 120 segments on the retention-fix build with zero errors/backlog/boundary drops and clean buffer removal. Maximum finalization was 26.97 ms; no targeted snapshot was triggered. A [read-only settings follow-up](../gameplay-validation/20261025-live-encoder-wait-001/capture-settings.md) found Moments persisted as disabled. NVIDIA capture-related preferences are enabled, but current Instant Replay recording remains unconfirmed. These preferences and running processes do not establish competing encoders; overlay confirmation is needed before a controlled native-stall comparison. The native pause remains unresolved, and game-performance comparison stays deferred.

The user subsequently confirmed NVIDIA Instant Replay is Off. One [six-minute desktop follow-up](../gameplay-validation/20261025-replay-off-encoder-wait-001/report.md) completed 120 segments with zero errors/backlog/boundary drops and clean shutdown/buffer removal. Maximum finalization was 7.00 ms; no targeted snapshot was triggered. Reported feature states are retained with the run. This does not establish historical contention or a fix, and uncontrolled scene differences prohibit performance comparisons. No production patch was justified; a snapshot during an actual recurrence remains the next useful evidence.

`TestEncoderTraceLifecycle.ps1` mocks WPR and covers successful save, failed start, failed workload, failed stop, thrown stop, failed cancellation, and missing trace output. It verifies workload admission, owned-instance cleanup, and failure reporting without creating native traces.

`TestEncoderWaitTracking.ps1` checks live/trial thresholds, independent keys, duplicate/stale starts and completions, completion pairing, malformed input, clock ordering, oldest pending selection, completed slow-wait reporting, native timing fallback, and snapshot/preflight classification without starting capture or writing dumps.

All sixteen preflight/command/lifecycle checks passed, including named-process rejection, acceptance of unrelated/empty process lists, and actual argument construction against a mock executable. A read-only check against the running EA processes also rejected them with their PIDs. The Release build passed with no warnings or errors before this script-only update. The launcher also rejected a non-administrator token before starting any trace or capture.

The [first elevated collection](../gameplay-validation/20261023-161418-885-9fad68858d27451f9e27c6057b99b9b8-encoder-trace/report.md) failed with WPR error `0x80070005` (access denied), before the workload started. EA FC, EA Desktop, and EA AntiCheat were still running; process creation times predated the attempt. This matches the earlier trace-access failure with EA running, but does not identify the responsible component. No ETL was collected in that failed attempt. The subsequent collection passed the process preflight and successfully saved its owned trace.
