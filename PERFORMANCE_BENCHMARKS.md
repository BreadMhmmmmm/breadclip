# Bread Clip compatibility performance measurements

Ryzen 7 7800X3D, RTX 4070 Ti, 32 GB DDR5, Windows 11 Home x64 build 26300. Raw results are in `artifacts/hardware-audit`. The available storage inventory includes NVMe SSDs and a USB device. Only this PC was measured.

| Hidden-tray metric, single roughly 15-second run per build | Before | After |
|---|---:|---:|
| Startup callback | 177.0 ms | 195.1 ms |
| CPU as percentage of one logical core | 1.24% | 1.75% |
| Median working set | 63.68 MiB | 63.57 MiB |
| Median private bytes | 17.26 MiB | 17.22 MiB |
| Peak working set | 69.01 MiB | 68.87 MiB |

This is a single pair, not a stable performance trend. CPU and startup were higher in the second run. The patch changes encoder discovery and introduces no recurring work. Repeat the pair under controlled desktop load before attributing the difference.

- Generated-motion Balanced 60 FPS capture and replay save passed. The 1920×1080 output delivered **60.26 samples/s**. Sample gaps were **16.67 ms median / 25.00 ms p95 / 25.02 ms p99**, with zero gaps over 100 ms. Both displays passed the capture cadence probe. The earlier UI audit's 606×1080 portrait result is a different workload and cannot be used as an A/B baseline.
- Native encoder failure, capture failure and failed export tests ran against real D3D11 and media components with injected faults. Capture recovered via a fresh session and an export retry produced a decodable clip. The audio loopback smoke exercised the active WASAPI endpoint.
- Previous same-PC UI measurements remain in `PRE_RELEASE_UI_AUDIT.md`: 100 playable clips, scroll paint interval 5.89 ms p95, dispatch interval 28.87 ms p95, resize harness 352.7 ms p95. These were callback/layout timings on the earlier UI build.
- No controlled game FPS/1% lows, GPU or VRAM telemetry, sustained recording resource comparison, HDD throughput, or dedicated replay-save latency pairing was collected in this pass. Benchmark procedure is in `COMPATIBILITY_TEST_GUIDE.md`.
