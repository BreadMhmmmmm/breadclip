# Bread Clip pre-release compatibility audit

## Fixed

| Severity | Finding | Patch and verification |
|---|---|---|
| P1 | A Media Foundation transform that did not expose a negotiated output type could stop inspection before the real H.264 transform. An unreadable registration name could also abort the entire hardware list. | Continue past transforms whose metadata cannot be read, stop at the end of the stream's transform chain, and ignore broken registration entries. Preserve the hardware-only gate. Nine synthetic cases enforce the policy and the full suite passed 92/92. This PC's recording route used NVENC, so the revised Media Foundation metadata path still needs physical AMD and Intel verification. |

Changed `Core/Encoding/MediaFoundationSinkWriterEncoder.cs`, `Verification/HardwareCompatibilityChecks.cs` and `Verification/Program.cs`. No dependencies changed. No visual, capture quality or encoder-selection policy changes.

## Hardware and dependency inspection

- Capture uses Windows Graphics Capture and a default native D3D11 device. Displays and audio endpoints are enumerated at runtime. Searched production C# for the development CPU/GPU models and a hardcoded Windows user directory and found no matches. This search does not cover all third-party code or historical fixtures.
- NVIDIA routing uses the selected adapter's PCI vendor ID, not a model string. The NVIDIA wrapper is a managed dependency; vendor driver support is needed when the direct path initializes. Non-NVIDIA recording uses Media Foundation H.264 hardware transforms. AMD AMF and Intel QSV are not called directly. DXGI GPU affinity and session behavior on hybrid machines need lab coverage.
- The probe actually encodes and decodes generated GPU frames in an isolated process. It also checks WGC availability. This does not qualify every preset or initialize an actual capture target. Users can choose a supported quality and FPS and can enter library-only mode when the probe fails.
- Core dependencies include NAudio WASAPI 2.2.1, Vortice D3D11 and Media Foundation 3.8.3, and NvEncSharp 2.2.0. The tray adds Vortice Direct2D 3.8.3. The local self-contained Windows x64 build ran its probe on a PC without system .NET 10. The framework-dependent development executable needs the bundled SDK/runtime for testing. A clean VM/Windows Sandbox and an actual signed installer or update were not verified.
- No direct AVX/SSE intrinsics were found in the scanned production C#. Native runtimes and dependencies remain subject to their own CPU requirements. No low-memory, HDD, constrained CPU, regional Windows, security-policy or sleep/resume qualification was completed.
- Replay has bounded GPU buffers and retained segments. Existing failure tests use disposable data. The full suite covers invalid preferences, update-origin/package guards, and simulated audio invalidation. The explicit capture, encoder, storage, export and loopback smokes passed. No physical unplug, full disk, GPU reset or interrupted live update was induced.
- `distribution-smoke` passed first-run setup, a missing probe worker, pre-cancellation, running cancellation, the 30-second timeout, child cleanup, library-only startup and the read-only tour. The first attempt used a framework-dependent fixture child without a .NET 10 runtime path. The rerun supplied the bundled runtime through `DOTNET_ROOT_X64` for that process only. The application probe used the self-contained build.

## Release gates

| Priority | Open issue or unverified scenario |
|---|---|
| P1 | Direct NVENC initialization failures still stop the NVIDIA recording route. There is no verified same-adapter Media Foundation retry, and no proof the driver could sustain the requested profile on fallback. Keep the existing fail-closed policy until an adapter/profile-aware hardware alternative is verified. |
| P1 | Media Foundation identity uses friendly names from driver metadata. Drivers that omit or disagree on the name fail closed. AMD/Intel and hybrid qualification remain open. |
| P1 | Sleep/resume, physical device loss, memory pressure, removable or slow storage, and sustained recording are unverified. Injected faults are useful coverage but do not certify physical recovery. |
| P1 | No representative clean Windows install, interrupted live update, or update-and-rollback with a fresh standard-user profile. |
| P1 | No controlled game-impact result or HDR/exclusive fullscreen/API coverage. The pre-release UI motion and DPI gates also remain open. |
| P2 | Windows N Media Feature Pack, older supported Windows 11 builds, multi-language paths and Windows security-product behavior require more representative environments. |

**Release assessment:** Hold public sign-off. The current NVIDIA PC passed the tested capture and failure scenarios. Physical AMD and Intel capture, clean-machine lifecycle and controlled gameplay evidence remain open. No update was pushed or released.
