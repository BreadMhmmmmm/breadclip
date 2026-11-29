# Offline remux verification

Build Release, then provide a directory containing at least three compatible H.264 MP4 segments:

```powershell
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- remux-checks .\qpc-calibration-av-segment-debug-seventh\segments
```

The check reads the first three MP4 files in ordinal path order. It remuxes them in an isolated temporary fixture using a nonzero recording origin and a deliberate 125 ms gap before the second segment. It compares SHA256 hashes of every compressed source/output sample, counts samples, checks presentation timestamps and durations within 1 ms for container rounding, fully decodes the video, and confirms unchanged source file hashes. Its temporary output is removed on exit. No screen capture, visible window, or audio playback occurs. CPU copies of compressed samples and decoded frames occur only during offline verification.

When source samples expose `MFSampleExtension_DecodeTimestamp`, the check also compares rebased decoding timestamps within 1 ms, using presentation time as the implicit output decode time if the attribute is absent. It prints the number of source samples carrying that attribute, so a run without it is not reported as decoding-timestamp coverage. The [25 October inspection](../gameplay-validation/20261025-remux-decode-timestamps/report.md) found none in five native fixture samples; no production behavior was changed from that initial observation.

The optional `reordered-video-smoke <new-evidence-directory>` verification command requests two B pictures from a hardware encoder using a synthetic 320×180 GPU image sequence. It captures no screen and plays no audio. It decodes the generated clip, records native source timestamps and encoder identity, and reports inconclusive if no reordered sample times are observed, rather than claiming B-frame coverage. A bounded [two-path attempt](../gameplay-validation/20261025-reordered-video/report.md) produced only I/P slices. No production codec settings were changed and no software encoding was performed.

The user subsequently authorized `reordered-video-smoke <new-directory> --software-fixture` to use Windows' built-in software encoder solely for a synthetic offline clip. That clip reproduced silent loss: 270 submitted H.264 samples became 148 output samples. Simply rebasing DTS still lost one sample. Production now rejects unequal DTS/PTS with an explicit unsupported-timing error; equal explicit timestamps move together. The fixture verifies rejection, partial-file cleanup before temporary-fixture disposal, and unchanged source hashes. It does **not** assert B-frame remux support. See [software-fixture results and scope](../gameplay-validation/20261025-reordered-video/software-report.md). Normal remux/audio/error checks continue to pass.

`remux-checks <segment-directory> [output-copy.mp4]` can preserve its initial remux output for diagnosing failed packet comparisons. The optional copy uses `File.Copy` without overwrite; its parent directory must exist. This is a verification-only artifact and is retained on comparison failure.

The check also exercises a PCM file longer than its pinned prefix, a file truncated below that prefix, failure cleanup and repaired retry, and a damaged second video segment. Export now rejects missing recorded audio bytes instead of silently converting them to synthesized silence. Files may still grow after snapshotting; export reads only the declared prefix. See the [25 October reproduction and fix](../gameplay-validation/20261025-remux-input-integrity/report.md).

Controlled source-reader result checks cover end-of-stream with a returned final sample and error flags with or without a sample, including error combined with end-of-stream. The video reader now returns the final sample before advancing and rejects errors immediately. These checks inject flags into the reader's result handler using native samples and a real source reader; they are not evidence of naturally occurring flags or previously damaged user clips. See [read-result reproduction and proof](../gameplay-validation/20261025-video-read-results/report.md).

The reader also rejects zero or negative video sample durations before sink submission and releases the rejected sample. The offline checks inject each invalid duration with and without end-of-stream; the zero-duration case failed before the guard. Normal sparse and saved 144 FPS inputs retain payload/timing/decode coverage. See [duration validation evidence](../gameplay-validation/20261026-invalid-video-durations/report.md). This protects export from malformed timing; it does not repair historical clips or resolve the native encoder stall.

`remux-duration-rejection-check <invalid-mp4> <valid-mp4>` exercises the complete rejection/cleanup/retry path using existing files. The first input must contain a nonpositive-duration compressed video packet; the second must have positive durations. It requires the specific duration error, no final/partial output before fixture disposal, a decodable retry at the same destination with unchanged compressed payloads, and unchanged source hashes. A [retained historical replay check](../gameplay-validation/20261026-real-duration-rejection/report.md) passed with 68 nonpositive-duration packets among 35,568 packets; the valid retry preserved and decoded all 430 frames. It performs no capture or playback.

The current check also exports synthetic PCM at 8, 44.1, 48, 88.2 and 96 kHz, covering mono and stereo. It verifies AAC rate/channel metadata, full audio decoding, a timed tone without playback, and unchanged compressed H.264 payloads and video timestamps. Windows' AAC encoder rejected 96 kHz input before the patch. Unsupported AAC rates now use the built-in sink-writer resampler during export, producing 48 kHz AAC; 44.1/48 kHz keep their rate. Capture PCM stays at the device's native rate. See [sample-rate reproduction and proof](../gameplay-validation/20261025-aac-sample-rates/report.md).

## Result, 19 October 2026

The Release build passed with zero warnings/errors. Three historical three-second segments yielded 270 unchanged compressed H.264 samples and 270 decoded video frames over 9.125 seconds. Maximum presentation timestamp difference was 0.0002 ms; duration difference against the expected MP4 timeline was zero. Source file hashes remained unchanged.

The first check incorrectly required every original sample duration to remain unchanged even across the deliberately inserted gap. Native MP4 muxing extended the preceding frame's duration by exactly 125 ms while preserving later presentation timestamps. The check now explicitly expects that hold; no production muxing change was needed. Its decoded average is 29.6 FPS because the extra gap is represented by holding a frame, not adding/re-encoding frames.

This verifies compressed sample preservation and timeline handling for these inputs. It does not prove that source capture timestamps match physical presentation, resolve the earlier visual timing outlier, test audio alignment, or measure game performance. The inputs are historical recordings; they are not evidence about the current capture pipeline.

Evidence: [successful check](../gameplay-validation/20261019-offline-remux-confirmed/console.txt), [diagnostics](../gameplay-validation/20261019-offline-remux-confirmed/diagnostics.txt), and [initial failed duration assumption](../gameplay-validation/20261019-offline-remux/diagnostics.txt).

## Current 144 FPS capture segments, 20 October 2026

The same check passed against three segments from the successful BlackShark headset marker run at the 144 FPS cap. It preserved all 1,294 compressed sample payloads byte-for-byte and decoded 1,294 frames over 9.111 seconds. Maximum timestamp difference was 0.0002 ms and expected-duration difference was zero; source file hashes remained unchanged. The decoded average of 142.0 FPS includes the test's deliberately inserted 125 ms frame hold and is not the selected recording cap.

This extends sample-preservation evidence to the current encoder pipeline at its maximum cap. It still does not establish gameplay impact or physical A/V timing. Evidence: [remux result](../gameplay-validation/20261020-124545-av-markers-headset-retry-144/remux-check.txt) and [capture metadata](../gameplay-validation/20261020-124545-av-markers-headset-retry-144/run.json).

## Variable-rate encoder output, 22 October 2026

After disabling native frame-rate padding, the encoder cadence check produced four irregularly timed H.264 samples over three seconds at the 144 FPS cap. Three copies of this segment passed the existing remux proof: all 12 compressed payloads were unchanged, timestamps/durations stayed within 0.2813 ms of the expected nonzero-origin timeline and deliberate 125 ms gap, every frame decoded, and source hashes were unchanged. See [the native result](../gameplay-validation/20261022-encoder-cadence-remux.log). This is a controlled timestamp fixture, not a gameplay or throughput measurement.

The subsequent desktop marker replay preserved all six visual onset timestamps from its source segments within 0.0084 ms. All 1,592 source frames selected by the save and all 1,592 replay frames decoded with FFmpeg; native Media Foundation onset measurements independently agreed within 0.0001 ms. The first visual marker's -10.5 ms offset against its paint request was already in source segment 0. This localizes that observation before remuxing without establishing its cause or resolving historical intermittent timing shifts. See [source/export analysis](AvMarkers.md#offline-sourceexport-localization).
