# Rolling-buffer memory check

## Latest recording-lifetime follow-up, 23 October 2026

The [six-minute maximum-cap run](../gameplay-validation/20261023-runtime-lifetime-desktop-144/report.md) passed with the recording-scoped MF reference: a 302.061-second replay fully decoded 38,803 video frames at 128.5 FPS, plus 302.080 seconds of non-silent AAC. All 52 recording samples after second 306 held 99–100 completed segments; shutdown removed the buffer. Early/late working set averaged 162.55/166.64 MiB and private memory 302.82/303.96 MiB. No encoder-backlog drops occurred; two late boundary frames were dropped. EA FC was foreground throughout with scene/settings unclassified, so this is not a controlled desktop-only or game-impact result.

A 5,023.49 ms finalization pause recurred while the MF reference was held. Recording continued with zero logged errors. The lifetime correction does not eliminate that stall; its native cause remains unknown. Four controlled capture-error cases followed by a fresh session with four consecutive saves also passed. This bounded run does not establish multi-hour memory or crash stability.

## Run the check

Build the Release solution, exit other InstantReplay instances, then run in PowerShell 7.2 or later:

```powershell
.\Verification\MeasureBufferMemory.ps1 -DisplayNumber 2 -DurationSeconds 600
# Optional recorder cap; default is 30 FPS:
.\Verification\MeasureBufferMemory.ps1 -DisplayNumber 2 -DurationSeconds 600 -FrameRate 144
# Two-hour desktop stability run:
.\Verification\MeasureBufferMemory.ps1 -DisplayNumber 2 -DurationSeconds 7200 -FrameRate 144
```

Use the display number printed by the console host. The default ten-minute run crosses the five-minute retention limit and measures another five minutes of recording. No fixed scene or foreground application is required. Screen content and game settings remain unclassified; this check makes no game-impact or action-to-sound timing claim.

The duration accepts 10–7200 seconds. The two-hour run uses the same bounded recorder, saves only its final five-minute replay, and reports observations rather than automatically declaring memory growth to be a leak. Keep the selected display connected and Windows awake for the intended duration; the script does not change power or display settings. Replay decoding runs after capture stops and may take several additional minutes.

The script samples working set, private memory, CPU time, completed video segment count, and buffer file size about once a second. GPU dedicated/shared memory is sampled about every ten seconds when counters are available. Sampling can miss brief peaks, and the observer itself consumes resources.

At the end it saves the previous 300 seconds, requests clean exit, checks for recording errors and buffer removal, and decodes the complete H.264/AAC replay. A full run must decode at least 299 seconds of video. The script preserves the replay and evidence in a new `gameplay-validation/<timestamp>-buffer-memory/` directory:

- `run.json`: selected display, requested duration/frame-rate cap, recorder/core binary hashes.
- `process-samples.csv`: observations, including export/shutdown samples.
- `console.txt` and `recorder.jsonl`: application output and structured events.
- `decode.txt`: full replay decoding results.
- `summary.json`: peaks and average working set/private memory for seconds 120–240 and the final two minutes of recording.

A failed run retains its available logs and samples, requests graceful exit, and terminates only its own child process if cleanup cannot finish within fifteen seconds. Forced termination can leave a buffer for the application's abandoned-buffer cleanup. Runs shorter than 330 seconds are marked **SMOKE ONLY** and cannot verify full retention.

## Segment timing diagnostics

Completed `segment_written` events include encoder setup, MP4 finalization, sink-writer COM release, maximum GPU copy call time, and maximum sink submission call time. These are wall-clock call durations, not measurements of hardware encode latency. They are aggregate fields on the existing segment event; there is no per-frame logging.

`encoderSetupStagesMs` splits setup into these fixed stages:

| Field | Work measured |
| --- | --- |
| `mediaFoundation` | Media Foundation startup |
| `deviceAndMediaTypes` | DXGI device manager, attributes, and video media types |
| `sampleAllocator` | Native GPU input sample allocator initialization |
| `sinkWriter` | MP4 sink-writer creation and output-stream creation |
| `inputType` | `SetInputMediaType`, including encoder negotiation |
| `videoProcessor` | Native video-processor configuration to preserve input frame timing without frame-rate padding |
| `beginWriting` | `BeginWriting` |
| `encoderIdentification` | Transform identification and hardware-encoder availability check |

The stage spans share contiguous timestamp boundaries and remain covered by `encoderSetupMs`. They include scheduling delays; a long span locates the affected setup stage without proving that the native call itself caused the delay.

## First attempt

The first ten-minute attempt stopped after roughly 62 seconds when the closed segment encoder exceeded the two-second rotation admission wait. Segment 18 took 8.018 seconds for 3.000 seconds of media, indicating about five seconds of additional session time. It completed near the timeout, but recording had already entered the stop-and-report path. This was before the extra stage timing fields were added, so the delayed native stage is unknown.

Capture stopped, encoders drained, the temporary buffer was removed, and no replay was produced. This is a failed long-run validation, not evidence of memory stability. Logs and samples: [first attempt](../gameplay-validation/20261004-192727-buffer-memory/).

## Ten-minute follow-up

The instrumented follow-up completed on 4 October 2026 using display 2 (2560×1440), the NVIDIA H.264 MFT, and the bounded input sample pool. The requested capture period was 600 seconds; total recording/export/shutdown elapsed time was 605.31 seconds. Wardogs was foreground at all 583 recording checkpoints, but scene content, settings, frame cap, and user input were not classified.

| Measurement | Observed value |
| --- | ---: |
| Decoded video | 9,078 frames / 302.602 s / 30 FPS |
| Decoded audio | 302.592 s |
| Recorder CPU, including startup/export | 8.9% of one core |
| Working set average, seconds 120–240 / final two minutes | 210.0 / 218.2 MiB |
| Private memory average, same windows | 281.8 / 302.8 MiB |
| Peak working set / private memory, including export | 246.8 / 330.1 MiB |
| Sampled peak dedicated / shared GPU memory | 207.2 / 16.2 MiB |
| Maximum completed video segments during recording | 101 |
| Peak recording buffer size, including PCM/partial output | 348.7 MiB |
| Encoder backlog / segment-boundary drops | 0 / 0 |

Retention held at 100–101 completed segments after five minutes. Private memory rose during filling, then declined from an intermediate peak; its late-window average still exceeded the early settled average by 21.0 MiB. Working set increased by 8.2 MiB between those windows. This bounds the observed footprint for this run; it does not prove multi-hour stability or absence of leaks. Neither decoded track duration nor foreground focus verifies action-to-sound synchronization.

The maximum measured encoder setup call span was 6,256.7 ms; MP4 finalization peaked at 292.0 ms and writer release at 61.2 ms. Maximum GPU copy and sink submission call spans were 10.7 and 15.7 ms. These durations include scheduling delays and do not identify driver versus system causes. The first run's delayed stage remains unknown. The follow-up logged no errors and removed its buffer.

After this run, rotation was hardened to recheck completed encoders when a timeout continuation resumes late. This preserves the two-encoder limit and reports an actual completed encoder failure instead of replacing it with a stale timeout. A still-pending encoder continues to trigger the existing bounded stop-and-report policy. Two deterministic regressions delay the continuation until the closed encoder finishes or recording fails; all 25 regression checks passed. A subsequent ten-second native save/decode/cleanup check passed with this change; the ten-minute evidence predates this final guard and is identified by its binary hashes.

Evidence: [run metadata](../gameplay-validation/20261004-193319-buffer-memory/run.json), [summary](../gameplay-validation/20261004-193319-buffer-memory/summary.json), [samples](../gameplay-validation/20261004-193319-buffer-memory/process-samples.csv), [segment timings](../gameplay-validation/20261004-193319-buffer-memory/recorder.jsonl), and [decode result](../gameplay-validation/20261004-193319-buffer-memory/decode.txt).

## Setup-stage follow-up, 16 October 2026

A sixty-second capture with the new stage fields saved and decoded 1,780 video frames over 59.339 seconds at 30 FPS, with 59.328 seconds of AAC audio. All 22 completed native segment events included the seven nonnegative, finite stage spans, and their sums were covered by total setup time. Encoder-backlog and segment-boundary drops were zero, no recording errors were logged, and shutdown removed the buffer. FC27 was foreground at all 56 recording checkpoints; its scene and settings were not classified. This short run is a smoke test, not a retention or game-impact measurement.

The first encoder took 503.9 ms to set up: input-type negotiation accounted for 379.2 ms and encoder identification for 102.2 ms. Across the run, input-type negotiation averaged 141.4 ms and peaked at 379.2 ms; sample allocator initialization peaked at 0.91 ms and `BeginWriting` at 11.45 ms. The earlier multi-second delay did not recur, so these measurements do not establish its cause or prove it fixed.

The native check required running outside the restricted execution sandbox because Windows denied `GraphicsCaptureSession.IsSupported()` inside it with HRESULT `0x80070005`. That exposed an uncaught console startup exception. Capability checking, display enumeration/selection, and shutdown-handler setup now share the existing console error boundary. The real sandbox denial was verified to produce a structured `recording_failed` event and exit code 1 without an unhandled exception; the full Release solution built with zero warnings/errors.

Evidence: [run metadata](../gameplay-validation/20261016-150301-buffer-memory/run.json), [setup stages](../gameplay-validation/20261016-150301-buffer-memory/recorder.jsonl), [decode result](../gameplay-validation/20261016-150301-buffer-memory/decode.txt), and [summary](../gameplay-validation/20261016-150301-buffer-memory/summary.json).

## Desktop retention at 144 FPS, 19 October 2026

A six-minute desktop run used display 1 (2560x1440, scaled to 1920x1080), the NVIDIA H.264 MFT, and a 144 FPS recording cap. Recording/export/shutdown took 362.27 seconds; offline decoding ran afterward and is excluded from recorder resource measurements. ChatGPT was foreground at all 354 recording checkpoints.

| Measurement | Observed value |
| --- | ---: |
| Fully decoded replay | 43,547 frames / 302.417 s / 144.0 FPS |
| Decoded AAC duration | 302.421 s, silent |
| Recorder CPU, including startup/export | 8.4% of one core |
| Working set average, seconds 120–240 / final two minutes | 160.0 / 165.5 MiB |
| Private memory average, same windows | 282.0 / 281.9 MiB |
| Sampled peak working set / private memory, including export | 237.0 / 351.1 MiB |
| Sampled peak dedicated / shared GPU memory | 230.3 / 11.9 MiB |
| Peak recording buffer size | 196.2 MiB |
| Reported rate-limit / backlog / boundary drops | 0 / 0 / 0 |

Completed video segment count held at 100–101 across all 53 recording samples after second 306. In total, 122 segments completed, showing old-file expiry while recording continued. The saved five-minute window spans 101 whole segments and slightly exceeds the request. Shutdown removed the temporary buffer and logged no errors. Maximum encoder setup and finalization call spans were 360.5 and 8.5 ms; the earlier multi-second setup delay did not recur in this run.

Capture delivered 41.6 FPS, so the 144 FPS output contains repeated frames. The AAC track contained silence, with silent-gap filling reported throughout. This run verifies desktop retention, export, full decoding, and cleanup at the maximum cap; it does not establish 144 distinct captured frames per second, audible loopback capture, action-to-sound timing, gameplay impact, or multi-hour memory stability. Sampled peaks can miss brief allocations.

Evidence: [run metadata and binary hashes](../gameplay-validation/20261019-000730-buffer-memory/run.json), [summary](../gameplay-validation/20261019-000730-buffer-memory/summary.json), [samples](../gameplay-validation/20261019-000730-buffer-memory/process-samples.csv), [segment timings](../gameplay-validation/20261019-000730-buffer-memory/recorder.jsonl), and [decode result](../gameplay-validation/20261019-000730-buffer-memory/decode.txt).

## Desktop retention after native pacing fixes, 22 October 2026

A six-minute desktop run exercised the updated native WGC interval and encoder frame-cadence behavior at the 144 FPS cap. Recording/export/shutdown completed in 363.24 seconds. The 101-segment replay fully decoded to 36,215 video frames over 302.346 seconds at 119.8 FPS. WGC delivered 151.0 FPS before admission; encoder submission averaged 119.3 FPS. All 11,608 reported skips were intentional rate limiting; encoder-backlog and boundary drops were zero.

| Measurement | Observed value |
| --- | ---: |
| Working set average, seconds 120–240 / final two minutes | 153.3 / 161.9 MiB |
| Private memory average, same windows | 253.5 / 265.5 MiB |
| Peak sampled working set / private memory including export | 227.2 / 330.5 MiB |
| Sampled peak dedicated / shared GPU memory | 227.3 / 12.1 MiB |
| Recorder CPU including startup/export | 14.4% of one core |
| Peak recording buffer storage | 169.1 MiB |
| Completed segment count after expiry began | 100–101 |

The segment count held at 100–101 for all 53 recording samples after second 306, while 122 segments completed overall. The saved AAC track fully decoded for 302.357 seconds but was silent. ChatGPT was foreground at all 350 recording checkpoints. No recording errors were logged; normal shutdown removed the temporary buffer, and no recorder/verifier process remained after inspection. Full-file offline decoding is excluded from recorder measurements.

The observed settled working-set/private-memory increases were about 8.6/12.0 MiB. This is a six-minute footprint observation, not a multi-hour leak-free guarantee, physical A/V timing check, or gameplay-impact result. The earlier multi-second encoder setup delay did not recur here; maximum setup was 489.6 ms, which does not prove the intermittent delay resolved. [Report and complete evidence](../gameplay-validation/20261022-134848-desktop-retention-native-144/report.md).

## Two-hour run and endpoint review, 22 October 2026

The maximum-cap run completed two hours with no recording errors, 100–101 retained segments throughout all 6,717 settled retention samples, and clean buffer removal. Early/late working set averaged 162.77/169.86 MiB; private memory averaged 297.72/317.20 MiB. GPU memory remained near 254 MiB in the broad early/late windows. This bounds observed usage, without proving leak-free operation. Foreground applications varied, including FC27; no controlled game-impact claim is made.

The rare setup stall recurred twice: about 6.23 seconds in input-type negotiation, followed by shorter stalls in the next segments. Recording continued; the underlying cause remains unknown.

Review of the saved replay found a zero-duration final compressed packet. The native decoder guessed an extra 2.66 seconds for that frame, so the original summary's 305.317-second decoded span does not describe the 302.659-second compressed timeline. The encoder now omits endpoint frames with no positive display duration, and the verifier rejects zero-duration compressed packets. Controlled encoder/remux checks and tray checks at 30/144/47 FPS pass after the fix, as do all 33 regressions. The retained long-run replay is correctly rejected by the stricter verifier; the two-hour run has not been repeated with the final fix. See [full report and evidence](../gameplay-validation/20261022-154732-two-hour-desktop-144/report.md).

The first corrected-build repeat was interrupted after 732 seconds by audio-device invalidation during a user-confirmed device or power-state change. Recording stopped and cleaned up, but never reached the planned replay save. Retention had remained at 100–101 segments. It does not complete the two-hour validation; see [interruption evidence and error-reporting fix](../gameplay-validation/20261022-181647-two-hour-terminal-fixed-144/report.md).

The next retry stopped on encoder admission after segment finalization took 5.020 seconds. The timer held the forwarding gate during its two-second wait and faulted just before the closed encoder completed. Timer rotation now defers without holding that gate or closing the current source, keeping the existing two-encoder/sample-pool bounds. A busy rotation still faults when the active segment reaches the 15-second age limit, checked on rotation attempts. Saves retain their existing bounded admission policy. All 36 regressions passed, including new non-blocking deferral and prolonged-stall cases; controlled native handoff/remux checks passed. Native driver stalls remain unexplained, and full long-run validation of the new timer policy is pending. See [failure and fix](../gameplay-validation/20261022-190811-two-hour-retry-144/report.md).

## Successful two-hour timer-deferral run, reviewed 23 October 2026

The subsequent 7200-second run completed without recorder errors and removed its buffer. The five-minute replay fully decoded 37,814 video frames over 300.393 seconds at 125.9 FPS; compressed and decoded spans agree, and AAC decoded for 300.395 seconds with nonzero signal. The stricter zero-duration-packet check passed.

Timer rotation deferred 21 times and recovered through native finalization pauses up to 5.145 seconds. The largest segment was 6.013 seconds. Settled sampled MP4 file counts ranged from 96 to 102 as older segments expired; 2,382 segments completed overall. No encoder-backlog drops occurred; six late boundary frames were dropped.

Early/late average working set was 168.66/176.44 MiB and private memory 323.55/340.65 MiB. Recording peaks were 189.48/356.56 MiB; export raised sampled peaks to 270.36/437.98 MiB. These two-hour observations do not prove absence of slower growth. Native input negotiation still paused up to 6.280 seconds; deferral resolves the observed timer-admission failure, not the native stalls themselves. Foreground was mostly FC27 with scene/settings unclassified. No physical A/V-sync or gaming-impact claim is made. See [complete result and evidence](../gameplay-validation/20261022-202657-two-hour-timer-deferral-144/report.md).
