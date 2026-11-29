# A/V marker diagnostic

Build Release and exit other recorder instances. Minimize fullscreen games, pause other audio, and keep the primary desktop available for a small test window for about 15 seconds:

```powershell
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- av-marker-smoke .\gameplay-validation\av-markers-001 --fps 144
```

Quiet offline checks and reinspection of an existing marker run are available separately:

```powershell
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- av-marker-checks
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- inspect-av-markers .\gameplay-validation\av-markers-001
```

Neither command starts playback, opens a window, or starts desktop capture. Reinspection requires evidence from this marker harness; historical CSV marker recordings use a different format.

The output directory must be new. The cap defaults to 30 FPS and accepts 1–144. The test explicitly centers its window on the captured primary display and checks that screen mapping before recording. It displays six short green markers and plays matching quiet 1 kHz beeps through the default multimedia endpoint. It leaves volume settings unchanged. Closing the window cancels the sequence and waits for recording cleanup before closing.

The test records paint-call boundaries and playback request times against the capture clock. It decodes the replay to find green center-pixel transitions and PCM16 audio peaks above 100. Audio peaks separated by more than 500 ms are treated as distinct onsets. It requires exactly six onsets of each kind; other audio, an obscured marker, or an unsupported decoded pixel layout makes the run invalid. Video decoding and CPU pixel reads occur only in this offline diagnostic.

Evidence includes `run.json`, `markers.json`, `recorder.jsonl`, `replay.mp4`, copied source MP4s in `sources/`, and `timing.json` after successful analysis. The temporary rolling buffer is removed; evidence is retained. Each timing row reports video onset relative to paint submission, audio onset relative to the playback request, and audio minus video onset.

Offsets include compositor/playback latency, sample timeline rebasing, frame quantization, AAC behavior, and detection thresholds. Paint submission is not physical display presentation, and playback requests are not acoustic output. A successful live run confirms marker detection and cleanup; offline reinspection checks the evidence and decoded onsets only. Neither certifies physical A/V synchronization or resolves an intermittent outlier by itself. No timing compensation is applied to production recording.

## Status, 19 October 2026

The Release solution builds with zero warnings/errors. All 32 regression checks passed, including three new offline marker checks: six finite ordered request records are required, repeated green video frames create only one onset, and stereo audio onsets remain correct across packet boundaries, silence, threshold-level samples, and full-scale negative PCM values. Invalid PCM formats are rejected. The inspector no longer accepts empty marker evidence or claims cleanup it did not perform. Regression diagnostics contain deliberately injected errors from the existing failure tests; the regression executable exited successfully.

The live command rejects an invalid 145 FPS cap before creating files, showing a window, or accessing capture. Its native marker run is pending a clear desktop and paused background audio; the new offline checks do not establish capture-to-MP4 timing. Prior non-silent headset loopback verification is documented in [AudioLoopback.md](AudioLoopback.md).

Evidence: [32 regression results](../gameplay-validation/20261019-quiet-marker-checks/regressions.txt) and [diagnostics](../gameplay-validation/20261019-quiet-marker-checks/diagnostics.txt).

## Native result, 20 October 2026

A primary-display capture at the 144 FPS cap detected all six visual/audio markers. Windows selected **R25f-30 (NVIDIA High Definition Audio)** as the default multimedia endpoint. This result is specific to that endpoint; the earlier confirmed BlackShark headset was available but was not selected as the default during this run.

| Marker | Video minus paint request | Audio minus playback request | Audio minus video |
| --- | ---: | ---: | ---: |
| 1 | 0.8 ms | 19.7 ms | 19.4 ms |
| 2 | 21.6 ms | 16.4 ms | -4.6 ms |
| 3 | 16.6 ms | 17.2 ms | 0.7 ms |
| 4 | 17.4 ms | 18.0 ms | 0.8 ms |
| 5 | 16.4 ms | 15.3 ms | -1.0 ms |
| 6 | 11.0 ms | 13.9 ms | 3.0 ms |

Capture reported zero rate-limit, backlog, or boundary drops and removed the rolling buffer on shutdown. NVIDIA hardware H.264 encoding was used. Capture delivered 51.6 FPS, so the 144 FPS encoded timeline includes repeated frames. The earlier approximately 304 ms visual outlier did not recur in these six samples; this does not prove it resolved or calibrate physical display/acoustic timing.

The first offline analysis rejected the decoder's 8,355,840-byte RGB32 allocation because it expected 8,294,400 tightly packed bytes for 1920x1080. The extra allocation accommodates 1088 rows. The inspector now refreshes format information on media-type changes, uses native two-dimensional buffer pitch/bounds when available, and supports signed stride and padded allocations in its linear fallback. The retained recording was reanalyzed successfully without another capture or playback. Production capture/encoding code was unchanged.

The Release verification build passed with zero warnings/errors. All 33 regressions passed, including the new padded/signed-pitch pixel-layout check and rejection of buffers too small for their declared rows. Headset timing remains to be measured after restoring the intended Windows playback output.

Evidence: [run metadata](../gameplay-validation/20261020-122344-av-markers-144/run.json), [timing measurements](../gameplay-validation/20261020-122344-av-markers-144/timing.json), [source requests](../gameplay-validation/20261020-122344-av-markers-144/markers.json), [recording logs](../gameplay-validation/20261020-122344-av-markers-144/recorder.jsonl), and [33 regressions](../gameplay-validation/20261020-122344-av-markers-144/regressions.txt).

## Headset attempt, 20 October 2026

The next run confirmed **Speakers (BlackShark V3 Pro - Chat)** as the default multimedia output. Capture and shutdown completed with zero reported drops and removed the rolling buffer, but analysis found zero visual markers and one audio onset instead of six. The retained frame shows EA FC's squad screen on the captured primary display, without the marker window. This run is invalid for timing measurement; no headset timing result is reported.

The exact reason the marker was absent (window placement or coverage by the game) was not established. The harness previously used automatic screen centering. It now explicitly positions the window on the selected capture display and verifies that mapping; new run metadata also records marker screen/bounds. The verification build passed with zero warnings/errors. A retry still requires the game minimized and other audio paused. No production capture or audio routing behavior changed.

Evidence: [run metadata](../gameplay-validation/20261020-124049-av-markers-headset-144/run.json), [marker requests](../gameplay-validation/20261020-124049-av-markers-headset-144/markers.json), [retained decoded frame](../gameplay-validation/20261020-124049-av-markers-headset-144/decoded-frame-2s.png), and [recording logs](../gameplay-validation/20261020-124049-av-markers-headset-144/recorder.jsonl).

## Successful headset retry, 20 October 2026

After the user minimized EA FC and paused other audio, the retry used **Speakers (BlackShark V3 Pro - Chat)** with the 144 FPS cap and detected all six visual/audio markers. Run metadata confirms that the marker and capture both used `DISPLAY2`. Recording reported zero rate-limit, backlog, or boundary drops and removed the rolling buffer after shutdown.

| Marker | Video minus paint request | Audio minus playback request | Audio minus video |
| --- | ---: | ---: | ---: |
| 1 | -0.4 ms | 21.8 ms | 22.5 ms |
| 2 | 15.1 ms | 19.9 ms | 4.9 ms |
| 3 | 14.6 ms | 22.2 ms | 7.8 ms |
| 4 | 11.6 ms | 23.2 ms | 11.7 ms |
| 5 | 8.3 ms | 16.0 ms | 8.7 ms |
| 6 | 12.4 ms | 14.2 ms | 2.0 ms |

NVIDIA hardware H.264 was used. Capture delivered 53.4 FPS, so the encoded 144 FPS timeline includes repeated frames. The earlier approximately 304 ms visual anomaly did not recur in this short run. Source playback/compositor latency, timestamp rebasing, quantization, and detection thresholds still apply; the small negative video offset is within those uncertainties. This is a synthetic saved-clip observation, not a physical display/acoustic timing calibration, gameplay-impact measurement, or proof that intermittent anomalies are resolved. No production timing compensation was added.

An additional quiet offline remux check used the first three newly captured segments. All 1,294 compressed H.264 payloads remained byte-for-byte unchanged, all 1,294 video frames decoded, and source file hashes were unchanged. With the deliberately inserted 125 ms gap and nonzero origin, maximum timestamp difference was 0.0002 ms and expected-duration difference was zero. See [remux verification](Remuxing.md).

Evidence: [run metadata and marker bounds](../gameplay-validation/20261020-124545-av-markers-headset-retry-144/run.json), [timing measurements](../gameplay-validation/20261020-124545-av-markers-headset-retry-144/timing.json), [source requests](../gameplay-validation/20261020-124545-av-markers-headset-retry-144/markers.json), [recording logs](../gameplay-validation/20261020-124545-av-markers-headset-retry-144/recorder.jsonl), and [remux check](../gameplay-validation/20261020-124545-av-markers-headset-retry-144/remux-check.txt).

## Desktop result after cadence fixes, 22 October 2026

The existing native marker check passed at the 144 FPS cap after disabling encoder frame-rate padding and removing the WGC native throttle when it blocks the selected cap. All six visual and audio onsets decoded from the saved replay. Capture and marker used `DISPLAY2`; the default multimedia endpoint was **R25f-30 (NVIDIA High Definition Audio)**, 48 kHz stereo. Volume settings were unchanged.

| Marker | Video minus paint request | Audio minus playback request | Audio minus video |
| --- | ---: | ---: | ---: |
| 1 | -10.5 ms | 17.1 ms | 27.8 ms |
| 2 | 10.6 ms | 16.3 ms | 5.9 ms |
| 3 | 9.1 ms | 20.7 ms | 11.7 ms |
| 4 | 7.0 ms | 16.8 ms | 10.0 ms |
| 5 | 11.0 ms | 20.3 ms | 9.9 ms |
| 6 | 7.6 ms | 13.1 ms | 5.6 ms |

NVIDIA hardware H.264 encoded the replay. Capture delivered 1,846 frames at 130.3 FPS; 1,595 frames were submitted at 112.6 FPS. The 256 reported drops were rate-limit skips; encoder-backlog and segment-boundary drops were zero. Console CPU use was 26.8% of one core and final working set was 162.5 MiB, including the short marker workload and export. These are not steady-state game-performance measurements. Startup logs confirm the native update interval changed from 16 ms to zero.

The recorder logged no errors, removed its temporary rolling buffer, and left no recorder/verification process running. The diagnostic exited with code zero. Production code was unchanged for this check.

The first visual onset precedes its paint request by 10.5 ms on the saved timeline. The diagnostic includes timestamp rebasing and frame quantization and does not measure physical display presentation or acoustic output. No compensation was applied. The historical large intermittent timing anomaly did not occur in these six samples; its resolution is not established. This desktop result also does not verify headset timing after the fixes or gameplay impact.

Evidence: [run metadata](../gameplay-validation/20261022-desktop-av-native-144/run.json), [timing measurements](../gameplay-validation/20261022-desktop-av-native-144/timing.json), [marker requests](../gameplay-validation/20261022-desktop-av-native-144/markers.json), [recording logs](../gameplay-validation/20261022-desktop-av-native-144/recorder.jsonl), and [saved replay](../gameplay-validation/20261022-desktop-av-native-144/replay.mp4).

### Offline source/export localization

An offline OpenCV/FFmpeg comparison decoded all 1,595 frames in the six retained source segments and all 1,592 frames in the replay. The additional three source frames belong to segment 5, closed after the save; source segments 0–4 contain exactly the replay's 1,592 frames. No new capture or playback was needed.

All six green onsets match between source segments and replay within **0.0084 ms** after reconstructing segment origins from the consecutive `segment_written` durations. FFmpeg replay onset timestamps agree with the existing native Media Foundation measurements within **0.0001 ms**. The first marker appears at 1.996 seconds in source segment 0 as well as in the export: its -10.5 ms offset against the paint request is already present before remuxing. This comparison does not locate that offset between capture, encoding, and source-container timestamp handling. It also does not reproduce or resolve the historical large intermittent shift.

The one-off [comparison script](../gameplay-validation/20261022-desktop-av-native-144/compare-source-markers.py), [measurements](../gameplay-validation/20261022-desktop-av-native-144/source-comparison.json), and [console output](../gameplay-validation/20261022-desktop-av-native-144/source-comparison.txt) are retained with the evidence. OpenCV is used only by this offline diagnostic; no application dependency or production timing compensation was added.

## First segment origin fixed, 22 October 2026

A controlled native fixture reproduced an initial timeline error. It supplied GPU frames at recording timestamps 0.250, 1.000, and 2.000 seconds, ending at 3.000 seconds. The recorder declared segment start zero, while the MP4 sink rebased the first frame to zero. Reconstructing timestamps from that metadata yielded 0.000, 0.750, and 1.750 seconds: all three pictures were 250 ms early against the audio recording clock. This isolates a startup-origin bug; it does not establish the cause of the historical intermittent midsegment anomaly.

`RollingRecorder` now declares its first segment start at the first captured frame timestamp. Encoder sample times are relative to that origin, and the existing audio remuxer trims/rebases PCM to the same origin. No constant compensation, CPU video copy, queue expansion, or new application dependency was added. Later segments retain their boundary seed behavior. Segment logs now include `startSeconds` and `endSeconds`; the marker inspector restores the recording origin when comparing clip timestamps against paint/playback requests. Historical logs without the new field retain their original zero-origin interpretation.

The new opt-in check can be repeated with:

```powershell
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- rolling-timing-smoke .\new-timing-evidence
```

The initial version briefly acquired one desktop GPU image, then fed three timestamped references through the real rolling recorder and hardware encoder. Synthetic PCM contained a tone at recording time 1.000 seconds; it was encoded into AAC without speaker playback. The corrected segment started at 0.250 seconds, reconstructed all three original timestamps within 1 ms, and fully decoded three video frames over 2.750 seconds. AAC onset was 0.7512 seconds against an expected 0.7500-second clip position. The temporary rolling buffer was removed. The command now also exercises the segment handoffs described below.

The Release solution built with zero warnings/errors, and all 33 default regressions passed. The subsequent desktop marker run at the 144 FPS cap detected all six visual/audio onsets on `DISPLAY2`, using the R25f-30 playback endpoint and NVIDIA H.264. Its clip origin was 0.0173139 seconds into the recording clock.

| Marker | Video minus paint request | Audio minus playback request | Audio minus video |
| --- | ---: | ---: | ---: |
| 1 | 12.4 ms | 19.3 ms | 7.1 ms |
| 2 | 10.9 ms | 19.4 ms | 8.7 ms |
| 3 | 11.2 ms | 13.8 ms | 2.8 ms |
| 4 | 10.9 ms | 16.9 ms | 6.9 ms |
| 5 | 5.2 ms | 21.8 ms | 16.8 ms |
| 6 | 5.0 ms | 15.7 ms | 10.9 ms |

Encoder submission averaged 114.5 FPS. Of 286 reported drops, all were rate-limit skips; encoder-backlog and boundary drops were zero. No recorder errors were logged, the buffer was removed, and no recorder/verification process remained. These six synthetic events do not certify physical A/V sync, headset timing, gameplay performance, or resolution of historical intermittent shifts.

Evidence: [expected baseline failure](../gameplay-validation/20261022-rolling-origin-baseline.log), [baseline timestamp reconstruction](../gameplay-validation/20261022-rolling-origin-baseline/source-timing.json), [fixed native check](../gameplay-validation/20261022-rolling-origin-fixed.log), [fixed timestamps](../gameplay-validation/20261022-rolling-origin-fixed/source-timing.json), [33 regressions](../gameplay-validation/20261022-rolling-origin-regressions.log), [desktop check](../gameplay-validation/20261022-desktop-av-origin-fixed-144.log), [desktop measurements](../gameplay-validation/20261022-desktop-av-origin-fixed-144/timing.json), and [recording log](../gameplay-validation/20261022-desktop-av-origin-fixed-144/recorder.jsonl).

## Controlled segment handoffs, 22 October 2026

`rolling-timing-smoke` now drives two deterministic rotations through the existing recorder, closing segments at recording times 3 and 6 seconds and stopping at 9 seconds. It checks contiguous segment bounds, first-frame origin, boundary holds, source and replay packet timestamps, and three synthetic AAC tone onsets. Wall-clock rotation is cancelled inside this diagnostic; no production scheduling behavior changed.

All five reconstructed video timestamps matched 0.250, 1.000, 2.000, 3.000, and 6.000 seconds within 1 ms, both before and after export. The last two samples are the independently encoded boundary holds. The saved replay fully decoded five video frames over 8.750 seconds and 8.768 seconds of AAC. Synthetic audio onsets were 0.7512, 3.7512, and 6.7512 seconds, against expected clip positions 0.7500, 3.7500, and 6.7500 seconds.

The same three sources passed the existing compressed-payload remux check: all five payloads were unchanged, source hashes were unchanged, and maximum timestamp/duration difference was 0.4587 ms with a deliberately inserted 125 ms gap. Build passed with zero warnings/errors, and the native check exited zero after buffer cleanup. No speaker playback or new dependency was added.

This extends the timestamp regression proof across segment handoffs. Its reused desktop image and scripted timestamps do not exercise motion, real-time capture jitter, or physical A/V synchronization, and do not resolve the older intermittent midsegment anomaly. Production code was unchanged for this extension.

Evidence: [native result](../gameplay-validation/20261022-rolling-handoff-timing.log), [source timestamps](../gameplay-validation/20261022-rolling-handoff-timing/source-timing.json), [export video/audio timestamps](../gameplay-validation/20261022-rolling-handoff-timing/export-timing.json), and [recorder log](../gameplay-validation/20261022-rolling-handoff-timing/recorder.jsonl).

## Headset follow-up, 23 October 2026

The [current desktop check](../gameplay-validation/20261023-desktop-av-headset-current-144/report.md) captured all six visual markers on DISPLAY2 through the BlackShark V3 Pro - Chat endpoint, but detected seven audio onsets, including activity before the first requested beep. The user had confirmed other audio was paused; the source of the extra activity is not established. The run remains invalid for A/V pairing. Capture had no logged errors or encoder-backlog/boundary drops and cleaned up its buffer.

The inspector now preserves `onsets.json` before count validation fails. It retains every detection and keeps the existing acceptance thresholds. The rejected clip still rejects; a separate copy of the earlier valid six-marker fixture still passes with byte-identical timing output. Release build passed without warnings/errors. No production timing compensation was added.

The user later confirmed hearing test beeps plus other sounds. The playback environment was therefore not isolated; a retry requires stopping the other sounds. This does not identify their source or justify changing recorder timing.

### Successful current headset retry

The [subsequent retry](../gameplay-validation/20261023-desktop-av-headset-retry-144/report.md) decoded all six visual and six audio markers at the 144 FPS cap through the same headset endpoint on DISPLAY2. Video minus paint request ranged from +9.35 to +12.36 ms; audio minus video ranged from +3.54 to +11.18 ms. Recorder errors and encoder-backlog/boundary drops were zero, and shutdown removed the buffer. Detection thresholds and production code were unchanged; the mixed-audio run remains rejected.

This verifies the current synthetic headset capture/save path. Six events do not resolve the historical intermittent timing anomaly or measure physical display/acoustic sync or gaming impact. Detailed requests, detections, and timings are retained with the evidence.
