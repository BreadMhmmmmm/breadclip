# Bread Clip hardware compatibility

| Configuration | Capture and encoder path | Evidence status | Remaining verification |
|---|---|---|---|
| Ryzen 7 7800X3D, RTX 4070 Ti, 32 GB DDR5, Windows 11 Home x64 build 26300, NVIDIA driver 32.0.16.2124 | Windows Graphics Capture, D3D11, direct NVENC H.264 | Physically verified for the recorded workloads in PERFORMANCE_BENCHMARKS.md | Other Windows builds, driver versions, games, HDR, sleep and endurance |
| AMD Radeon integrated adapter present on the same PC | Detected by Windows. The tested process selected the RTX 4070 Ti | Untested for encoding and capture | Run with the Radeon adapter actually selected and record the actual Media Foundation transform |
| GTX and RTX 20/30/50 or newer | Direct NVENC on selected NVIDIA adapter. Requires an H.264-capable NVENC block and API 12.2-compatible driver | Expected compatibility based on code inspection, conditional. Each family remains physically untested | Test representative cards, including GTX models without an NVENC block and driver/session-limit failure |
| Radeon integrated / RX 5000, 6000, 7000, 9000 | Windows Media Foundation hardware H.264 if its driver registers an applicable transform | Expected compatibility based on code inspection, conditional. Synthetic selection gate tested separately | Record real 30/60 FPS output and stress higher rates separately |
| Intel UHD, Iris Xe, Arc, Core Ultra graphics | Media Foundation hardware H.264 through an available vendor transform | Expected compatibility based on code inspection, conditional. Synthetic selection gate tested separately | Select representative older and newer adapters, confirm actual encoder and decode output |
| Hybrid graphics laptop | D3D11 default hardware adapter. Windows/driver routing applies | Untested on physical hybrid laptop | Integrated and discrete paths, outputs attached to each adapter, battery and power transitions |
| Eight representative synthetic hardware profiles plus unnamed-transform case | Registration/selection policy with named synthetic transforms | Simulated. Exercises selection, no-registration and unexpected software outcomes | These tests do not certify actual driver discovery, adapter affinity, RAM pressure or device throughput |
| Windows 11 x64 22H2 and later | Runtime platform gate starts at build 22621, with Media Foundation, D3D11 and WGC required for recording | Automatically verified on the one test build for listed scenarios. Other builds untested | Standard user, clean stable Windows releases, Windows N both with and without Media Feature Pack |
| Windows 10, ARM64 or 32-bit Windows | Current release targets win-x64 and runtime rejects these OS/architecture cases | Unsupported | Separate engineering and native dependencies for ARM64 |
| CPU-only encoding | No supported production software fallback | Unsupported | Users can open the app in library-only mode if the compatibility probe fails |

## Minimum and recommended requirements

The enforced baseline is **Windows 11 x64 build 22621**, a D3D11 device, Windows Graphics Capture and a working hardware H.264 encoder. The portable build includes .NET 10. Windows supplies the media stack and the vendor driver supplies hardware encoding. Free space must cover concurrent replay segments and the saved file. Replay disk demand increases with bitrate, duration and display count.

An **8 GB RAM Windows 11 PC with an SSD and a confirmed hardware encoder** is a practical starting point for validation at 1080p. **16 GB RAM and SSD storage** give more room for gaming alongside the recorder. These are recommendations pending low-end tests. There is no measured RAM, CPU family or disk-throughput minimum. 4 GB, HDD and USB recording remain unverified. Do not treat minimum Windows compatibility as capacity for every recording preset.

## Audio and display coverage

WASAPI queries the endpoint's actual format and handles input through PCM conversion. Core tests exercise synthetic rates, mixes, audio storage errors and device invalidation. Physical Bluetooth, analog, USB, virtual Sonar, endpoint switching and missing microphone permissions remain separate tests. WGC capture does not need renderer-specific game hooks. Exclusive/fullscreen game behavior, DirectX/Vulkan/OpenGL workloads, modern HDR and protected-content behavior still require representative runtime tests.
