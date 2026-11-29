# Recording frame-rate cap

The cap accepts whole numbers from 1 through 144 FPS. The default is 30 FPS. The core validates the range before capture, encoding, or session startup allocates native resources. The selected value controls both WGC frame admission and the input/output Media Foundation media types.

Where supported, startup also reads WGC's native minimum update interval. If that interval is slower than the selected cap permits, it is set to zero and software admission continues enforcing the cap. An interval that already permits the selected rate is preserved, including the observed 16 ms native interval at the default 30 FPS cap. The optional `IGraphicsCaptureSession5` interface is queried at runtime; `E_NOINTERFACE` retains native behavior on older Windows. Other native failures propagate through existing startup cleanup. Startup JSON records support and original/effective intervals.

The tray offers 30, 60, 90, 120, and 144 FPS plus a small native custom-value dialog. Its setting is persisted with a temporary file and atomic publication. A corrupt, out-of-range, or oversized settings file logs the error and defaults to 30 FPS without rewriting the original. Persistence failure leaves recording active at its selected cap and reports that the preference could not be saved.

A frame-rate change drains and disposes the old session before starting another. It clears unsaved history, as stated in the menu and dialog, and prevents incompatible H.264 frame-rate parameters from being mixed in a replay. Saving/exit disables reconfiguration until the existing operation completes. Saved clips are preserved. Monitor refresh rate and the game's own FPS limit are independent settings.

Higher caps can increase encoding work. Capture still uses the same bounded queues and GPU sample pool. Bitrate remains 8 Mbps at every cap, so higher rates can reduce quality per frame. Actual distinct frames depend on display refresh, capture delivery, and screen activity. As of 22 October, native video-processor frame-rate conversion is disabled: sparse input keeps its original timestamps/durations rather than being padded with extra encoded frames. Segment boundary holds can still reuse an image; the selected cap does not guarantee that many distinct frames.

## Commands

```powershell
dotnet run --project .\InstantReplay.Poc.csproj -c Release -- rolling 2 .\saves --fps 144
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- frame-rate-checks
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- frame-rate-tray-smoke
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- encoder-cadence-smoke .\new-cadence-evidence
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- capture-cadence-smoke .\new-capture-cadence-evidence
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- inspect .\clip.mp4 --audio --fps 144
.\Verification\MeasureBufferMemory.ps1 -DisplayNumber 2 -DurationSeconds 30 -FrameRate 144
```

`MeasureGameImpact.ps1` also accepts `-FrameRate 1..144` for the recorder. This does not change the game's settings. Invalid or repeated `--fps` options are rejected before Windows capture capability checks run.

## Verification, 16 October 2026

The full Release build passed with zero warnings/errors. All 29 regression checks passed, including cap boundaries, console argument preservation, preference replacement, rejection of invalid/corrupt preferences, and removal of temporary files after failed preference publication.

The isolated native tray test recorded at 30 FPS, changed to 144, then changed to a custom 47 FPS. It saved and completely decoded H.264/AAC clips at each rate, confirmed the final persisted choice, waited for an accepted save during repeated exit requests, and removed the rolling buffers and test profile. It does not change the user's settings or retain the test clips. The custom dialog was constructed at the maximum value without displaying it during the test.

| Selected cap | Decoded frames | Video span | Decoded rate |
| --- | ---: | ---: | ---: |
| 30 FPS | 135 | 4.502 s | 30.0 FPS |
| 144 FPS | 719 | 4.999 s | 143.8 FPS |
| 47 FPS | 236 | 5.023 s | 47.0 FPS |

Media Foundation Source Reader derives MP4 rate metadata from sample timestamps. The verifier now treats the requested rate as an upper bound, allowing 1% above it for container endpoint rounding; lower averages are valid. It still decodes every video/audio sample. Application input validation continues to reject every cap above 144. The historical measurements below predate removal of frame-rate padding.

A separate 30-second console run on display 2 used `--fps 144` and the NVIDIA H.264 MFT. It saved 4,232 video frames over 29.405 seconds at 143.9 FPS, with 29.419 seconds of decoded AAC audio. Encoder-backlog and boundary drops were zero, and shutdown removed the rolling buffer. The source supplied about 54.6 captured FPS, so the encoded 144-FPS timeline includes repeated frames. The foreground process at all 27 recording checkpoints was `zen`, not EA FC 27; this is not evidence of gameplay impact. CPU averaged 15.9% of one core including startup/export. The run is too short to validate retention, long-session memory, or A/V action timing at 144 FPS.

Evidence: [run settings](../gameplay-validation/20261016-162321-buffer-memory/run.json), [summary](../gameplay-validation/20261016-162321-buffer-memory/summary.json), [decode](../gameplay-validation/20261016-162321-buffer-memory/decode.txt), and [structured log](../gameplay-validation/20261016-162321-buffer-memory/recorder.jsonl).

## Desktop verification, 17 October 2026

A user-requested 30-second desktop run used the sole active 2560x1440 display (selection 1), scaled to 1920x1080, with the recorder capped at 144 FPS. NVIDIA hardware H.264 produced 4,342 fully decoded frames over 30.171 seconds (143.9 encoded FPS). Capture delivered 37.5 FPS; the output includes repeated frames. All reported capture, backlog, and boundary drops were zero. Average sink submission time was 0.01 ms; this is not end-to-end encode latency.

Recorder CPU averaged 11.9% of one core including startup/export. Sampled peak working set/private memory were 141.9/289.5 MiB; sampled dedicated/shared GPU memory were 244.1/11.9 MiB. The recorder's final working-set reading was 145.0 MiB; periodic sampling can miss peaks. Shutdown removed the rolling buffer and logged no errors.

The AAC track decoded for 30.187 seconds but was silent, with silent-gap filling reported throughout. This verifies a valid audio track, not audible loopback capture or action-to-sound synchronization. ChatGPT was foreground at all 29 recording checkpoints. This desktop smoke check does not establish gameplay impact, five-minute retention, long-session stability, or 144 distinct captured frames per second.

Evidence: [run settings](../gameplay-validation/20261017-031306-buffer-memory/run.json), [summary](../gameplay-validation/20261017-031306-buffer-memory/summary.json), [decode](../gameplay-validation/20261017-031306-buffer-memory/decode.txt), and [structured log](../gameplay-validation/20261017-031306-buffer-memory/recorder.jsonl).

A subsequent six-minute desktop run on 19 October 2026 exercised five-minute retention at the 144 FPS cap. It retained 100–101 completed segments after expiry began and fully decoded a 302.417-second replay containing 43,547 frames. Capture supplied 41.6 FPS, so frames repeat in the encoded output. See [retention, resource measurements, and limits](BufferMemory.md#desktop-retention-at-144-fps-19-october-2026).

## Frame-rate padding removed, 22 October 2026

A controlled native encoder check supplied four GPU samples at 0, 250 ms, 1 second, and 2 seconds, with a three-second endpoint and a nominal 144 FPS cap. Before the change, NVIDIA H.264 produced 432 encoded samples. After setting [MF_XVP_DISABLE_FRC](https://learn.microsoft.com/en-us/windows/win32/medfound/mf-xvp-disable-frc) on each video processor before streaming, the same fixture produced four samples. Their timestamps and durations matched within 1 ms, and all four frames decoded over three seconds. The source is one briefly captured image with four test timestamps; this does not simulate game motion or measure real-time throughput.

Three copies of the variable-rate segment remuxed without re-encoding: all 12 compressed payloads were unchanged, a nonzero origin and deliberate 125 ms gap were preserved, and maximum timestamp/duration difference was 0.2813 ms. Source file hashes were unchanged. The verifier accepted the lower average under a 144 FPS cap and rejected it under a 1 FPS cap.

The Release build passed with zero warnings/errors and all 33 default regression checks passed. The isolated tray cap-change/save/exit test passed at 30, 144, and 47 FPS caps, fully decoding H.264/AAC at all three. Observed video averages were 27.8, 54.1, and 43.8 FPS respectively; these are now allowed to reflect delivered samples rather than the requested cap. The first AAC track was silent, the other two contained nonzero audio. Test clips, settings, and rolling buffers were removed normally.

This removes proven unnecessary encoded-frame padding. It does not establish lower CPU/GPU usage in a controlled workload, resolve the earlier 43.9 FPS WGC delivery, verify 144 distinct captured FPS, or certify physical A/V synchronization. The capture source, queue/sample-pool bounds, codec, hardware requirement, and maximum cap are unchanged.

Evidence: [baseline failure](../gameplay-validation/20261022-encoder-cadence-baseline.log), [fixed cadence and variable-rate remux](../gameplay-validation/20261022-encoder-cadence-remux.log), [33 regressions](../gameplay-validation/20261022-cadence-regressions.log), and [tray integration](../gameplay-validation/20261022-cadence-tray.log).

## WGC native update throttle fixed, 22 October 2026

The native `MinUpdateInterval` getter returned 16 ms on this Windows 11 machine. The application had never configured it. A capture-only comparison, immediately disposing admitted frames without encoding/audio, observed 59.4 FPS with that default, 125.9 FPS with a zero native interval, 106.7 FPS with a 6.9445 ms interval, and 58.5 FPS after restoring the default. This isolates a native delivery limit independently of the encoder. Setting the native interval to the selected frame period performed worse than removing it here; software admission continues enforcing the selected cap.

Production now removes a native interval only when it would prevent the selected rate. Lower caps retain a native interval that is already fast enough. The optional interface is accessed through a small ABI wrapper using Microsoft's [IGraphicsCaptureSession5 definition](https://github.com/microsoft/windows-rs/blob/master/crates/libs/windows/src/Windows/Graphics/Capture/mod.rs) and [MinUpdateInterval property](https://learn.microsoft.com/en-us/uwp/api/windows.graphics.capture.graphicscapturesession.minupdateinterval). The .NET 8 / Windows SDK 22621 baseline stays intact. Unsupported interfaces retain the previous native behavior; that older-OS fallback was not physically tested on this machine.

| Capture-only mode | Effective native interval | Delivered / admitted frames | Admitted FPS |
| --- | ---: | ---: | ---: |
| Production, 144 FPS cap | 0 ms | 983 / 732 | 123.4 |
| Legacy interval, 144 FPS cap | 16 ms | 358 / 358 | 59.5 |
| Production, 30 FPS cap | 16 ms | 351 / 181 | 30.0 |
| Production repeat, 144 FPS cap | 0 ms | 916 / 734 | 122.4 |

These six-second windows verify increased capture delivery and unchanged 30 FPS admission. They do not establish constant 144 FPS, identify every remaining timing gap, or measure gaming impact. High-rate native capture can do more work; the low-rate default was preserved deliberately. No CPU video copies, extra frame-pool slots, or unbounded queues were added.

The Release build had zero warnings/errors. All 33 regressions passed. Native tray cap-change/save/exit verification passed at 30, 144, and 47 FPS, fully decoding video at 27.2, 112.9, and 44.5 FPS respectively, with valid AAC tracks and normal test profile/buffer cleanup. The 30 FPS audio track was silent; the other two contained nonzero audio. These short screen captures are functional checks, not a controlled game-performance comparison or long-session memory proof.

An attempted EA FC retest timed out before capture because the game did not remain foreground. The user then requested desktop checks only. The previous 43.9 FPS match result predates both the interval and encoder-padding fixes; no post-fix match-performance claim is made.

Evidence: [original isolation](../gameplay-validation/20261022-wgc-interval-isolation/results.json), [production capture results](../gameplay-validation/20261022-wgc-interval-fixed/results.json), [33 regressions](../gameplay-validation/20261022-native-interval-regressions.log), and [tray encode/save checks](../gameplay-validation/20261022-native-interval-tray.log).
