# Gameplay capture validation

## EA FC 27 active match capture — 22 October 2026

A short rolling capture saved 30.625 seconds of 1920×1080 NVIDIA H.264 video from an active Rush match. Frames inspected at 3, 15, and 28 seconds show different match action. FC27 was foreground at all 34 pre-save checkpoints. All 4,409 video frames and the 30.635-second AAC track fully decoded; audio was non-silent (peak −8.6 dBFS, RMS −20.2 dBFS). WASAPI used the default R25f-30 NVIDIA playback endpoint. No recorder drops or recording errors were reported, shutdown removed the temporary buffer, and no recorder process remained.

Capture averaged 43.9 FPS; the approximately 144 FPS encoded timeline includes repeated frames. This does not establish 144 distinct captured frames per second. Recorder CPU including startup/save was 17.0% of one core; sampled working set/private memory peaked at 166.8/369.2 MiB, with 180.1 MiB working set at exit. These are recorder observations, not a controlled game-performance comparison. Audio identity and physical A/V synchronization were not independently established by signal/track-duration checks. Higher distinct capture rates, long-session stability, and EA FC performance impact remain unverified. [Report and evidence](../gameplay-validation/20261022-131235-fc27-match-audio-144/report.md).

## EA FC 27 menu capture — 21 October 2026

A 35-second direct capture at the 144 FPS cap succeeded with EA FC foreground at all 35 recording checkpoints. A 30-second save request selected 11 segments and produced 31.646 seconds of 1920×1080 H.264 video; all 4,557 frames decoded at a 144 FPS encoded rate. Capture delivered 56.6 FPS, so the output includes repeated frames. NVIDIA hardware encoding reported zero backlog drops and one segment-boundary drop. Average sink submission was 0.04 ms; CPU including startup/save was 13.5% of one core. Sampled working set peaked at 163.5 MiB, with 164.9 MiB at exit. Normal shutdown removed the buffer and left no recorder process.

The sampled frame shows EA FC's Personal Settings load screen, not active match footage. WASAPI used the BlackShark V3 Pro - Chat endpoint and produced a fully decodable, silent AAC track. The user confirmed the game was temporarily muted. Active gameplay with audible game audio remains pending; this run does not measure game-performance impact or physical A/V synchronization. The separate ETW benchmark denial did not prevent this capture/save check. [Report and evidence](../gameplay-validation/20261021-fc27-capture-144/report.md).

A [follow-up capture](../gameplay-validation/20261021-150828-fc27-gameplay-audio-144/report.md) saved 31.804 seconds of 1080p video and fully decoded all 4,579 frames, with zero reported drops and normal cleanup. EA FC was foreground at all 35 recording checkpoints. Three sampled frames showed the same settings-load screen, which the user confirmed was still displayed. Its AAC track was also silent. This repeats menu-capture validation; active match/practice footage and audible game audio are still pending.

## Wardogs capture validation — 4 October 2026

Windows 11 x64; Wardogs foreground on the 2560×1440 display. The initial two runs used the original direct-surface rolling pipeline and NVIDIA H.264 Encoder MFT, with WASAPI loopback audio. The game was foreground at every sampled checkpoint; active gameplay versus menu content was not independently classified.

| Measurement | One-minute save | Five-minute save |
| --- | ---: | ---: |
| Decoded video duration | 60.433 s | 301.338 s |
| Decoded video frames / rate | 1,813 / 30 FPS | 9,040 / 30 FPS |
| Decoded audio duration | 60.437 s | 301.355 s |
| Decoded PCM16 audio peak / RMS | 0.0 / -20.2 dBFS | 0.0 / -19.2 dBFS |
| Capture / encoder submission rate | 54.2 / 28.1 FPS | 58.4 / 30.0 FPS |
| Encoder backlog / boundary drops | 0 / 0 | 0 / 0 |
| CPU, percentage of one core, including startup and save | 10.9% | 8.4% |
| Peak process working set, including save | 212.6 MiB | 240.0 MiB |
| Peak private memory | 188.6 MiB | 211.9 MiB |
| Average sink submission time | 0.07 ms | 0.02 ms |

The longer run lasted about 331 seconds. Between 120 and 320 seconds, working set ranged from 196.5 to 223.0 MiB and CPU averaged 6.7% of one core. Before export, retention held at most 101 closed video segments. During export, pinned segments briefly brought the count to 102. Peak temporary buffer size was 325.6 MiB, including PCM audio. Shutdown removed the temporary buffer. No capture, audio, or encoding errors were logged.

Media Foundation decoded every video frame and both audio tracks. Their endpoint differences were approximately 4 ms and 17 ms. These endpoint checks do not establish synchronization of visible actions with sound or resolve the intermittent marker timing outlier. There was no comparison of game frame times with recording enabled and disabled, and GPU memory was not sampled in these runs.

An audio-only follow-up decoded both tracks to PCM16 and confirmed nonzero audio signal. WASAPI captured the default playback endpoint; the signal was not independently identified as game audio. Audio-only results are retained in each run's `audio-signal.txt`.

Evidence:

- [One-minute console summary](../gameplay-validation/20261004-135114/console.txt), [process samples](../gameplay-validation/20261004-135114/process-samples.csv), and [decode result](../gameplay-validation/20261004-135114/decode.txt).
- [Five-minute console summary](../gameplay-validation/20261004-135447-five-minute/console.txt), [process samples](../gameplay-validation/20261004-135447-five-minute/process-samples.csv), [structured log](../gameplay-validation/20261004-135447-five-minute/recorder.jsonl), and [decode result](../gameplay-validation/20261004-135447-five-minute/decode.txt).

The solution build passed with zero warnings. The tray integration check also passed after making repeated exit requests await the same cleanup task; it saved and decoded a clip while exit was pending, then verified temporary-buffer cleanup.

## Owned GPU texture follow-up

The encoder now copies each capture surface into an independent GPU texture before releasing the capture frame. Windows returns that frame's original surface to its pool on disposal; it must not be retained afterward by the asynchronous encoder. The shared immediate context also uses D3D11 multithread protection. This change fixes that lifetime contract, without copying production video pixels through CPU memory. It does not establish that every earlier timing outlier had this cause.

A five-minute Wardogs foreground run using this change saved 101 segments into a fully decodable H.264/AAC MP4:

| Measurement | Owned GPU texture run |
| --- | ---: |
| Decoded video duration / frames / rate | 300.056 s / 9,002 / 30 FPS |
| Decoded audio duration / peak / RMS | 300.075 s / 0.0 dBFS / -19.0 dBFS |
| Capture / encoder submission rate | 58.4 / 29.9 FPS |
| Encoder backlog / boundary drops | 0 / 0 |
| CPU, percentage of one core, including startup and save | 8.5% |
| Peak working set / private memory, including save | 248.3 / 288.6 MiB |
| Sampled peak dedicated / shared GPU memory | 160.2 / 12.1 MiB |

Between 120 and 320 seconds, working set ranged from 194.6 to 226.3 MiB, private memory from 241.7 to 264.7 MiB, and CPU averaged 6.9% of one core. Dedicated GPU memory ranged from 149.3 to 152.3 MiB in that interval. Windows GPU memory counters were sampled about every ten seconds, producing 33 samples; brief peaks can be missed. The game was foreground at all 321 process checkpoints. Retention held at most 101 closed video segments before export and 102 during export. Shutdown removed the buffer, and no capture, audio, or encoding errors were logged.

The owned textures incur GPU allocation, copy, and memory cost. These separate game runs used different scenes and are not a controlled performance comparison. Game frame-time impact and action-to-sound synchronization remain unverified. The ownership regression check retains a DXGI media buffer, overwrites the source texture, disposes the copy wrapper, and verifies that the retained texture still contains the original pixels. All 12 regression checks, the encoder failure smoke, and the tray save/exit smoke pass; the build has zero warnings.

[Console summary](../gameplay-validation/20261004-171112-owned-gpu/console.txt), [process and GPU samples](../gameplay-validation/20261004-171112-owned-gpu/process-samples.csv), [structured log](../gameplay-validation/20261004-171112-owned-gpu/recorder.jsonl), and [decode result](../gameplay-validation/20261004-171112-owned-gpu/decode.txt).

## Bounded GPU sample pool follow-up

The encoder now uses the native Media Foundation video sample allocator to reuse owned input textures. Each encoder starts with two samples and can allocate at most eight. Ordinary frames are dropped if none is free; the segment's final frame waits at most two seconds before failing. Rolling recording rejects a third unfinished encoder session. The sixteen-surface limit covers recorder-owned encoder input textures, not capture-pool, driver, conversion, or encoder allocations.

A 65-second rolling run on the same display saved 21 segments and fully decoded the resulting H.264/AAC replay. Wardogs was foreground at all 65 process checkpoints; active gameplay versus menus was not classified.

| Measurement | Pooled GPU texture run |
| --- | ---: |
| Decoded video duration / frames / rate | 61.767 s / 1,853 / 30 FPS |
| Decoded audio duration / peak / RMS | 61.781 s / 0.0 dBFS / -17.1 dBFS |
| Capture / encoder submission rate | 57.8 / 29.6 FPS |
| Encoder backlog / boundary drops | 0 / 0 |
| CPU, percentage of one core, including startup and save | 10.1% |
| Sampled peak working set / private memory | 212.4 / 283.2 MiB |
| Sampled peak dedicated / shared GPU memory | 182.3 / 12.1 MiB |
| Average sink submission time | 0.03 ms |

GPU counters were sampled seven times, approximately ten seconds apart; brief peaks can be missed. Recording and export completed without logged errors, and shutdown removed the temporary buffer. This short run verifies allocator integration across segment rotations; it does not establish long-session memory stability, performance gains, or action-to-sound synchronization. The earlier intermittent marker timing outlier remains unresolved.

All 14 regression checks passed, including native allocator exhaustion at eight samples, reuse after release, retained texture pixels, and rejection of a third unfinished encoder. The real-capture encoder failure check and tray save/exit check also passed. The solution builds with zero warnings and errors.

Evidence: [reproduction script](../gameplay-validation/20261004-173209-pooled-gpu/run.ps1), [console summary](../gameplay-validation/20261004-173209-pooled-gpu/console.txt), [process and GPU samples](../gameplay-validation/20261004-173209-pooled-gpu/process-samples.csv), [structured log](../gameplay-validation/20261004-173209-pooled-gpu/recorder.jsonl), and [decode result](../gameplay-validation/20261004-173209-pooled-gpu/decode.txt).

## Recording-off/on/off presentation comparison

The pooled pipeline completed three 60-second PresentMon windows, each following 15 seconds settling. Input, GPU, and display tracking were disabled; these measurements describe application presentation intervals, not displayed FPS or GPU render time. Wardogs stayed foreground at all 180 sampled checkpoints. Replay export was excluded.

| Measurement | Off before | Recording on | Off after |
| --- | ---: | ---: | ---: |
| Positive presentation intervals | 14,259 | 14,266 | 14,281 |
| Presents per second | 237.72 | 237.82 | 237.98 |
| Mean interval | 4.207 ms | 4.205 ms | 4.202 ms |
| P95 interval | 4.600 ms | 4.599 ms | 4.556 ms |
| P99 interval | 5.533 ms | 5.461 ms | 4.895 ms |
| Recorder CPU during measurement, percentage of one core | — | 7.12% | — |

Recording-on presentation rate changed by -0.01% against the mean off baseline. The two baseline rates differed by 0.11%; recording-on P99 was within their range. Sampled recorder working set ranged from 150.34 to 207.73 MiB during the measured window. Across startup, settling, measurement, and shutdown, recorder CPU averaged 8.1% of one core, with 29.8 submitted FPS, zero encoder-backlog/boundary drops, and 26 completed segments. No errors were logged. Cleanup checks found no recorder/observer process, owned ETW session, or temporary buffer.

Scene content, camera/settings consistency, and frame caps were not independently verified. A cap can hide available GPU headroom, and one scene cannot establish performance across gameplay. These results do not resolve the earlier A/V timing outlier. The observed presentation cadence was similar in this comparison; a confirmed representative workload with known cap settings remains needed for a general gaming-performance claim.

[Measurement procedure](GameImpact.md), [report](../gameplay-validation/20261004-183203-frame-times/report.md), [raw summary](../gameplay-validation/20261004-183203-frame-times/summary.csv), [process samples](../gameplay-validation/20261004-183203-frame-times/process-samples.csv), and [recorder console summary](../gameplay-validation/20261004-183203-frame-times/on/recorder.stdout.txt).
