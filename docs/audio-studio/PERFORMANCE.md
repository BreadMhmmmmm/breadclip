# Audio Studio performance

Measured before Audio Studio source edits on Windows 11 26H2, Ryzen 7 7800X3D, RTX 4070 Ti. Existing app remained open. Profile runs used isolated preferences and a secondary display.

| Fixture | Observed result |
| --- | --- |
| Hidden Tray, replay off, 15.19 s measured | 0.72% of one logical core, median 60.93 MiB working set and 14.32 MiB private bytes. Peaks 68.67/22.43 MiB. |
| Existing desktop app, 12.02 s observation | 6.89% of one logical core, 348.53 MiB working set and 726.89 MiB private bytes at sample end. Background workload and runtime state uncontrolled. |
| Four 10 s replay saves, 30 FPS on secondary display | 192.48–410.67 ms, median 331.56 ms, resulting durations 10.09–12.77 s. Direct NVENC segment events recorded. |
| Existing desktop app, separate five-sample GPU counter observation | 12.63–15.17 summed GPU engine percentage points across 15 counters per sample, 573.52 MiB dedicated process usage. Engine totals are not whole-GPU utilization, and the workload was uncontrolled. |
| Audio path latency and gameplay frame time | No valid matched samples yet. Replay save wall time is unrelated to audio path latency. |

Raw isolated profiles are in artifacts/audio-studio-baseline. Earlier comparisons and ETW access limits are in docs/PRODUCTION_READINESS_AUDIT.md. No Audio Studio performance improvement claimed.

Measure game only, replay, Sonar, Studio basic, Studio advanced, and Studio + replay on the same scene/cap/driver/audio route in repeated runs. Collect total and process CPU, working/private memory, GPU engines and VRAM, FPS/1% lows, disk I/O, frame-time distribution, callback DSP time, discontinuities and long-run queue occupancy. Measure loopback impulses through independent endpoints and correlate audio/video markers. Report Sonar and Studio added latency separately. Record device rate, period, sample format and channel mask. Capture no personal audio or audio session identifiers in benchmark outputs.

Targets are under 1 total-system CPU percentage point, under 100 MiB incremental working set, under 10 ms basic processing latency where supported, negligible hidden GPU, no material gaming frame-time regression and no underruns in sustained normal workloads. DSP candidates for a separate benchmark: [RNNoise](https://github.com/xiph/rnnoise) (BSD-3-Clause, mono 48 kHz frames), [WebRTC audio processing](https://webrtc.googlesource.com/src/+/refs/heads/main/modules/audio_processing/) (voice chain and AEC, verify transitives and reference alignment), [Steam Audio](https://github.com/ValveSoftware/steam-audio) (HRTF candidate, verify component and data notices). No dependencies adopted.

The compile-only lab cable preallocates a 7,680-byte PCM queue per adapter and reuses the sample’s active WaveRT timer. Queue capacity is a bound on stored audio. Measure actual transport latency, occupancy, CPU, discontinuities and idle behavior after guest installation.

### Virtual cable onset comparison

On the same offline Windows guest with DebugView stopped and the same verifier, the first 700/1300 Hz pass in each of eight short trials averaged 25.95 ms without the reserve (17.46 to 34.18 ms) and 32.49 ms with the 8 ms reserve (27.49 to 36.78 ms). The mean difference was 6.55 ms from the Play request to the first audible callback. This measures the whole user-mode request and callback path, including Windows buffers and scheduling. The batches were sequential. Host load was not controlled. The result is not a driver-only latency measurement or proof of meeting the production latency target. Guest logs are in C:/BreadClipQpcDiagnostics and C:/BreadClipReserveDiagnostics.
