# Bread Clip production readiness audit

21 November 2026 NZDT. Baseline: 0.273.0-preview. Current source and the separate audit package were validated without replacing the user's running installation.

## 1. Executive summary

The audit fixed a settings recovery failure that could block startup, restored the console recorder's build, corrected a clipped setup heading, and reduced redundant work during replay segment publication and library scans. The full solution builds. The default verification suite, short recording and replay tests, and portable integrity verification passed. The available evidence supports continued controlled beta testing. Public-release sign-off remains open because of high-refresh capture shortfalls, variable UI frame pacing under load, and unverified endurance, hardware and gaming coverage.

### Existing behavior and technology inventory

| Area | Existing behavior and ownership |
| --- | --- |
| Capture and recording | .NET 10 x64, Windows Graphics Capture, D3D11, display topology notifications and game-window capture. RollingSession coordinates capture; RollingRecorder rotates independently decodable segments, limits encoder admission and owns replay history. SegmentBuffer leases pin files during saves. Mp4Remuxer publishes completed MP4s. |
| Encoding and audio | Direct NVIDIA NVENC H.264 where supported; hardware Media Foundation H.264 path on other adapters. D3D11 conversion, reusable GPU sample/encoder pools, WASAPI system/process/microphone inputs, timestamped PCM, gain/mute and independent audio tracks. |
| Library | ClipLibrary enumerates completed MP4s, associates sidecar tags/markers and validates rename/recycle paths. Gallery handles searching, views, sorting/grouping, selection, thumbnails and previews. The disk thumbnail cache is count- and size-bounded. |
| Editing and sharing | PreviewEditor handles playback, trim, framing/crop, effects, audio mix, captions, edit history and saving copies. Compression, Discord presets, native file drag, reels and separate audio exports use the existing media pipeline. Captions use an optional local runtime. |
| Desktop UI | WinForms tray/window with WPF interop. Home, Clips, Settings, Customization, editor, diagnostics, overlays and dialogs. Shared native frame clock drives UI motion. Hidden-window handling releases preview assets and suspends dashboard metrics. |
| Setup and settings | Separate first-run, recording, appearance and creator settings. Splash, interactive setup, compatibility subprocess, folder picker, resumable setup and guided tour. Themes, fonts, mascots, recording indicators and sounds remain selectable. |
| Windows integration | Single-instance mutex, global shortcuts, tray lifecycle, optional Windows sign-in entry, DPI-aware layouts, display switching and localized Windows shell interactions. |
| Release and diagnostics | Self-contained portable x64 package, hash manifest, feed-based update and staged installer scripts. Local capture diagnostics and crash logging. ConsoleHost and Verification exercise media and Windows interop. |

### Audit checklist

- [x] Inventory current application, console host, package and verification entry points.
- [x] Collect before/after fixture and process samples, with workload limits recorded.
- [x] Reproduce and fix startup fallback, build failure and compact setup clipping.
- [x] Validate library scan and replay buffer changes with media and state checks.
- [x] Verify a newly published portable package and its compatibility probe.
- [ ] Dedicated beta gates remain open. See sections 4, 7 and 8.

## 2. Issues discovered

| Severity / component | Reproduction, root cause and impact | Fix and verification |
| --- | --- | --- |
| P0 / recording preferences | In an isolated settings file set the quality to an unknown string, or use a settings file over 4 KiB. Several startup loaders deliberately threw InvalidDataException but their catch filters excluded that exception. The invalid quality fixture exited with an unhandled exception and the tray constructor uses the same loader. | Catch the validation exception in the affected readers, using their existing defaults and diagnostics. The focused test and default suite passed. The fixture asserts the settings file stays byte-for-byte unchanged. |
| P1 / console recorder build | Build InstantReplay.sln in Release. ConsoleHost expected Task of nullable int after the shared hotkey queue moved to timestamped requests, producing CS0029 at both read sites. | Consume the current request type and handle save requests. Rebuilt the full solution and executed continuous capture and repeated console replay saves. |
| P2 / replay buffer CPU | The chronological completion path repeatedly sorted retained entries and rescanned them for the latest end. This is avoidable under the buffer lock. | Fast-path strictly chronological additions and retain the newest end, which stays in the buffer while retention is positive. Out-of-order completion still sorts. Retention, lease, competing rotation and playable replay tests passed. |
| P2 / library listing | Valid tagged clips incurred an extra media FileInfo and metadata read despite MP4 enumeration already having returned that metadata. Large tagged libraries made the overhead measurable. | Reuse the enumerated metadata when validating note identity. Preserve path, size/timestamp validation, reparse exclusions, partial-file handling and sort order. The 10–5,000-clip profile asserted every tag and count. |
| P2 / setup text clipping | At a 620 × 620 client size in Daylight, the final heading displayed “You’re ready to” while the label contained the full title. The autosized label only used its measured width inside the full-width row. | Let setup headings fill their allocated row. Reproduced with the compact screenshot, then verified that “You’re ready to roll” was fully visible. Both preferences and the footer are visible. Compatibility details can be reached by scrolling. |
| P2 / display-loss fixture | The WGC size mismatch injection changed the display record while the frame callback compares a separately stored capture width. The timeout left the intended failure path untested. | Update the fixture to change the compared width, leaving Windows topology and production code alone. The four injected closures/mismatches and a fresh capture after cleanup passed. |

## 3. Performance results

Windows 11 Home build 26300, Ryzen 7 7800X3D (8 logical processors reported), 31.1 GiB RAM, RTX 4070 Ti driver 32.0.16.2124, AMD Radeon integrated adapter, SSD storage. Primary is 2560 × 1440 and secondary is 1080 × 1920 portrait. WMI reported 239/240 Hz. Exact display refresh and tested capture cap are separate measurements.

The table reports process CPU as a percentage of **one logical core**. Idle compares fresh verification processes using the stock and audit assemblies, fixture preferences, recording disabled, a hidden tray and 15 one-second samples after warmup. Capture compares the same rebuilt console host with stock versus audit Core on the same secondary display, at the same requested 30 FPS. Screen content and host load were live, so small differences are observations rather than causal performance claims.

| Metric | Before | After | Change |
| --- | ---: | ---: | ---: |
| Idle CPU | 1.01% | 1.13% | +0.12 pp |
| Idle working set, median | 58.85 MiB | 58.32 MiB | −0.53 MiB |
| Idle private memory, median | 14.54 MiB | 14.41 MiB | −0.13 MiB |
| Host ready time, one sample per build | 2,200 ms | 2,234 ms | +34 ms |
| 30 s continuous recording CPU | 2.33% | 2.49% | +0.16 pp |
| Continuous recording private memory, mean | 132.69 MiB | 131.17 MiB | −1.52 MiB |
| Replay CPU with four save requests | 10.42% | 11.83% | +1.41 pp |
| Replay private memory, mean / peak | 191.47 / 225.30 MiB | 190.40 / 222.41 MiB | −1.07 / −2.89 MiB |
| Replay working set, mean / peak | 173.18 / 210.25 MiB | 175.11 / 209.84 MiB | +1.93 / −0.41 MiB |
| Replay save latency, four 10 s requests, median | 264.83 ms | 214.34 ms | −50.49 ms |
| 30-clip UI scroll p95, paired rerun callbacks | 9.29 ms | 6.74 ms | −2.55 ms |
| 30-clip UI reflow p95, paired rerun callbacks | 9.96 ms | 7.47 ms | −2.49 ms |

UI runs used the same fixture command and source clip. The foreground workload and machine contention were uncontrolled. The immediate stock/audit rerun improved, while the earlier run worsened from 7.71 to 31.64 ms scroll p95 and 7.36 to 16.60 ms reflow p95. The spread precludes an animation speedup claim. One proposed frame-clock change was dropped after a poor trial. General 96-clip stress while FC27 was foreground measured 29.08 ms animation p95, 25.53 ms scroll p95 and 66.47 ms dispatch p95, with a 745 ms maximum dispatch interval. These are callback measurements on the secondary display, with no compositor or input-to-photon proof.

The direct save timer ran from RollingSession.SaveAsync invocation through its return. The four requests per build produced 6.1–6.9 MB clips with similar 12–13 s keyframe-aligned spans. Maximum latency was 337.09 ms stock and 277.16 ms audit. These foreground conditions were uncontrolled, so the result is descriptive.

Seven samples per fixture after a warmup. Listing clips are metadata-only sentinels and timings exclude thumbnail decode and scrolling. The buffer fixture publishes 1,200 synthetic entries, snapshots them, and disposes the buffer without encoding.

| Workload | Before median | After median | Change |
| --- | ---: | ---: | ---: |
| 10 tagged items | 2.35 ms | 1.73 ms | −26% |
| 100 tagged items | 29.25 ms | 21.28 ms | −27% |
| 1,000 tagged items | 233.56 ms | 149.54 ms | −36% |
| 5,000 tagged items | 962.66 ms | 891.88 ms | −7% |
| 1,200 replay segment entries | 105.61 ms | 93.45 ms | −12% |

At 5,000 clips median managed allocation dropped from 47,072,504 to 46,592,504 bytes, with maximum sampled wall time rising from 990.15 to 1,321.02 ms. The listing change removes one redundant path/metadata operation per valid tagged clip. The buffer fixture includes disposal cost and does not establish a reduction in full capture process CPU.

## Gaming Performance and Hardware Efficiency Audit

1. **CPU and RAM.** See paired results above. The 30 s recording and ~45 s replay samples were decoded and both builds worked. Background idle CPU and ready-time changes fall within the uncertainty of a single paired run. Replay with saves showed higher observed CPU and comparable process memory. No host-wide efficiency claim.
2. **GPU and VRAM.** Per-process GPU utilization and dedicated memory counters yielded no usable samples for the capture comparison. The generated GPU conversion profile verified three input views were reused for 240 submissions. 16.40 ms was CPU-side wall time including flush, with GPU execution time unmeasured.
3. **Recording and replay.** Continuous console output decoded at 27.4 / 28.6 effective FPS for a 30 FPS cap. Four replay saves on each build decoded for both video and audio. Audit audio/video integrity was separately verified by Tray smoke and timed remux tests. The multi-rate tray test decoded approximately 30.1, 116.3 and 148.8 FPS under nominal caps of 30, 144 and 240. A cap alone does not establish delivered cadence. The live game/display content, competing workload and encoder throughput were not isolated.
4. **Game FPS and 1% lows.** PresentMon was attempted against the running FC27 process. ETW session creation failed with access denied. No comparable game-FPS, input, frame-time, or no-Bread-Clip baseline was produced.
5. **Under-load UI.** Existing scrolling and nested animation completion passed functional checks under FC27 foreground. Recorded worst intervals were above a smooth 60 FPS target. The trial frame-clock patch was discarded. Clock behavior, easing and visual transitions are unchanged apart from the setup heading layout correction.
6. **Background resource ownership.** The existing shared clock stops when subscribers drain and relaxes cadence when no window is visible. Hide releases gallery/poster/preview assets. Minimize releases preview/audio analysis and stops the hover preview. Capture continues independently. The audit measured the hidden tray only. Visible-versus-minimized GPU deltas, storage bus I/O, shutdown timing and long-session VRAM were not measured.
7. **Remaining profiling work.** Use an isolated game session and an ETW-capable account to compare each requested game condition with repeatable content, including idle, recording, replay save and UI interaction. Collect GPU engine, dedicated memory and disk counters alongside game FPS and 1% lows.

## 4. Compatibility matrix

| Configuration | Test type / result |
| --- | --- |
| Windows 11 x64, Ryzen 7 7800X3D, RTX 4070 Ti | Physical. Direct NVENC generated output probe, desktop capture, audio/video decode, two display orientations, package runner and fixture UI tested. 240 FPS delivery was below cap in this workload. |
| AMD integrated adapter in the same system | Detected. The compatibility probe selected NVIDIA. Dedicated AMD encoding was not exercised. |
| Display mismatch, closed capture, missing or replaced monitor | Injected state changes into active WGC sessions. Failure and cleanup assertions passed. No cable or driver was reset. |
| Microphone disconnect | Injected fault into a live capture session. Video stayed active and replay decoded. Physical unplug, virtual devices and default endpoint switching across vendors were not tested. |
| Windows 11 22H2 minimum and other Windows 11 builds | Platform gate inspected. No other build or VM exercised. |
| Windows 10, x86, ARM64 | Outside the current package's declared requirements. Startup platform gate requires Windows 11 22H2+ and x64 OS/process. |
| Entry-level/older NVIDIA, RTX 30 and 50 series, AMD H.264, Intel integrated/Arc, hybrid and battery modes | No physical or virtual verification on those classes. The non-NVIDIA path uses Media Foundation and checks availability of a hardware encoder. |
| HDR/ultrawide, 60/120/144/165 Hz hardware and full 100–200% DPI matrix | Not run. Portrait/landscape and compact setup were observed on the local setup. |
| Game graphics APIs, anti-cheat, fullscreen mode switches | FC27 foreground during UI timing only. No API/anti-cheat certification or controlled fullscreen mode matrix. |

## 5. Animation and UI improvements

1. **Setup, final step.** The screenshot comparison confirms the full heading is visible. The editor chevrons, startup preferences, estimate and save actions remained available. Truncated shortcut text in compact mode remains accessible through its editor. Windows sign-in startup and the native folder interaction were not performed against live user settings. [Before](../artifacts/production-audit/onboarding/setup-compact.png) · [After](../artifacts/production-audit/distribution-retest/setup-compact.png)
2. **Clips library.** Fixture scrolling and game-section reflow completed. The saved screenshot can include a transient overlay from another Windows application, so use the timings and fixture assertions for the motion result. No new animation design was shipped.
3. **Tour and editing.** Setup verification follows Home, Clips, sample editor, Video/Audio/Captions, Save, Compress and Discord, then verifies return to Home and sample cleanup. Five editor openings and closings completed at open p95 13.94–17.83 ms and close p95 4.44–8.20 ms. Appearance and Indicator scroll fixtures completed at 14.13 and 13.65 ms p95. Sidebar, navigation and animation interruption checks were exercised at the fixture level. Keyboard order, contrast across every theme and screen-reader behavior still need a dedicated manual pass.

## 6. Codebase cleanup

No features, dependencies, media assets or historical evidence were deleted. The legacy folder dialog is referenced by the UI profiling harness while the current workflow uses the native picker. Historical benchmark scripts point at .NET 8 output directories and need refresh before being used as current release automation. NuGet reported no vulnerable packages from its advisory source across the four solution projects. This is advisory coverage, with no audit of system codecs, optional downloaded runtime or publisher signing.

Security review focused on MP4 and sidecar path validation, reparse-point exclusion, no-overwrite and partial-output handling, worker argument passing and update staging. The updater checks an HTTPS release URL, download SHA-256 and extracted file manifest. Local logs can contain file paths and diagnostics. No telemetry was added and no recordings were sent to an external service.

## 7. Test results

| Check | Result |
| --- | --- |
| Release solution build | Initially failed in ConsoleHost. Final build passed with warnings. |
| Default verification suite | 84 baseline and 85 audit checks passed, including lease retention, overflow and cadence fixtures, capture error classification, config, library paths, UI logic and media behavior. |
| Invalid preferences regression | Baseline crashed on unknown quality. Audit recovered to defaults for unknown/oversized settings and preserved the file contents. Added to the default suite. |
| Library and replay microbenchmarks | Passed 10, 100, 1,000 and 5,000 tag/count assertions and 1,200 segment snapshot. |
| Continuous recording and repeated replay saves | Both 30 s files and all eight replay saves decoded. Each replay also decoded AAC audio. Four saves per build, temporary capture roots isolated. |
| Tray state, microphone injection and settings during capture | Passed 30/144/240 cap selection, cancelled reconfiguration, active-session recovery and shutdown concurrent with save. Microphone disconnect was injected in a separate real capture. |
| MP4 publication failure, unavailable segment destination | Passed injected storage and export failures, existing output preservation, retry decode, partial cleanup and lease release. |
| WGC injected failures and restart | Initial stale fixture timed out. Corrected fixture passed all four injections and restart. |
| Scripted A/V timing and save retention | Passed timestamp and deterministic AAC onset checks through segment handoffs, including delayed audio appended after a save was pinned. |
| Duplicate startup | A second startup launch exited successfully while the original process remained alive. |
| Portable package | Published and checked 508 files, hashes, paths and private-data exclusions. SHA-256: 9EFFD5623D3D7C882BF0D77648BA7BC7A59F5083F1E57360B756DB8C349262AB. |
| Distribution and setup | Compatibility worker ran real NVENC generated video, isolated cancellation and timeout. Setup/tour passed, including the five additional atmosphere presets and Daylight compact evidence. Initial distribution run used the system apphost without .NET 10. Rerun set DOTNET_ROOT and DOTNET_ROOT_X64 to the bundled SDK. |
| Gaming ETW | Blocked by trace session access denied. |
| Longer captures, power and destructive hardware conditions | No 30-minute or two-hour run in this audit. The live desktop had concurrent user workloads and lacked a dedicated capture target for a controlled endurance run. No actual system disk fill, physical disconnect, driver reset, sleep/lock/hibernate, or forced production process crash. Native disk-full classification was executed in the suite. |

Test artifacts are under [artifacts/production-audit](../artifacts/production-audit/). Fixture observations do not imply actual sign-in, installer migration/reinstall, OS permission revocation, real large-video library rendering at 5,000 clips, or accessibility conformance.

## 8. Outstanding risks

- **P1 release gate:** Delivered high-refresh capture under gaming load is unverified. The 240 cap smoke captured ~149 FPS on this workload. Determine whether monitor cadence, workload, native capture availability, conversion or encode throughput is limiting before advertising performance.
- **P1 release gate:** Physical GPU, audio endpoint, display and sleep/resume recovery matrix plus unattended endurance remain open. Existing simulation and 30–45 s captures cover only some failure paths.
- **P2:** Visible UI timing varied materially under live load. Navigation, editor pane, layout and scrollbar timing need a controlled capture with identical foreground content and compositor telemetry.
- **P2:** Physical update/reinstall, actual sign-in startup, folder picker interaction, downgrade compatibility, and user-facing accessibility have partial or no validation. Screen-reader and DPI matrices remain open.

## 9. Recommended future improvements

| Priority | Improvement and benefit | Expected performance impact | Complexity / behavior |
| --- | --- | --- | --- |
| P1 | Reproducible ETW gaming matrix across supported adapters with game, engine and VRAM counters. Identifies the actual bottleneck for player frame times and capture cadence. | Measurement only, with optimization decisions driven by results. | Medium / no change |
| P1 | Run 30-minute and two-hour capture, controlled disk-full and sleep/restore tests in an isolated environment. Validate decodable saved outputs and resource plateaus. | Measurement only. | Medium / no change |
| P2 | Trace worst UI paint/dispatch intervals with the same game, library and window state on each run. Target cache/layout work only after attributing the bottleneck. | Potentially lower latency under load, size unknown. | Medium / appearance and motion preserved |
| P2 | Smoke-test clean install/update, DPI snap layouts and UI Automation on a physical Windows matrix. Helps identify inaccessible controls and release regressions. | Measurement only. | Medium / no change |

## Follow-up audit — recovery feedback and runtime measurements

Follow-up baseline is the separately packaged build from the initial audit. The running installation remained at its original path and process ID. Test media and recorder buffers went to isolated directories beneath [production-followup](../artifacts/production-followup/). Limited-duration capture took place on the local Windows host.

### Confirmed findings and patches

| Severity | Reproduction and user impact | Root cause and patch | Verification |
| --- | --- | --- | --- |
| P2 / missing save confirmation | Save from the tray or global shortcut with saved-clip notices and the recording indicator preference enabled, but without an active overlay. The configured confirmation can be absent. | The balloon fallback was in the else branch of the same preference it required. Route to the balloon when no overlay handles the notice. Retain the existing preferences and suppress duplicate notices when indicators are active. | Default-suite regression covers no overlay, primary overlay, additional overlay and both preference opt-outs. Windows notification delivery remains subject to OS settings. |
| P2 / stale microphone state | Fault the primary microphone while video is active. The status remains stale until a separate recorder update. | Only terminal recorder failure had a tray lifetime observer. The tray now observes the existing microphone failure task, refreshes state and explains how to retry. The observer shares the session cancellation token. It does not restart video or clear replay history. | Injected a primary microphone error into a live session. Verified the interruption diagnostic, current microphone state, same active video session and a decodable saved replay. |
| P2 / ambiguous Save Clip feedback | Start a replay save from Home. While the control is disabled, the text still invites the user to save. | The button animation only communicated success. Reuse the same content transition to show “Saving clip…” until completion. | Release build and tray save/exit checks passed. The desktop button transition itself was verified by code inspection. |

### High-refresh capture investigation

The existing generated WPF motion fixture was extended to alternate **144, 240, 240, 144** on the same 239/240 Hz secondary portrait display. Each capture used the default Balanced preset and direct NVENC. Both source callback counters and saved compressed timestamps were inspected. Audio and video decoded on all four runs.

| Requested cap | WGC frames received | Rate / encoder-queue / boundary drops | Saved samples/s | Sample gap p95 / p99 / max |
| ---: | ---: | --- | ---: | --- |
| 144 | 972 | 187 / 0 / 0 | 126.63 | 12.50 / 12.50 / 70.84 ms |
| 240 | 1,014 | 0 / 0 / 0 | 164.72 | 12.50 / 20.84 / 41.67 ms |
| 240 | 1,071 | 0 / 0 / 0 | 174.76 | 12.50 / 20.84 / 33.34 ms |
| 144 | 840 | 126 / 0 / 1 | 102.54 | 20.84 / 41.68 / 70.85 ms |

The first observed shortfall at 240 FPS was at WGC frame arrival, before Bread Clip's rate gate and bounded encoder queue. The tested 240 FPS path requested a native 2.0833 ms update interval. Logged maximum sink submission time was 25.31 and 9.09 ms across the two 240 runs; maximum GPU copy time was 0.31 and 0.46 ms. These are submission and copy timings, with no direct presentation or GPU execution measurement. The fixture did not measure how often WPF produced a new compositor frame. It therefore cannot separate source presentation, DWM and WGC as the cause of the missed arrivals. No capture tuning was shipped. A/V durations were within 19 ms in these samples, with physical onset alignment and long-term drift outside this run.

### Library, editor and process performance

The library fixture created distinct files by copying generated playable media into a new library and starting with an empty thumbnail cache. It performed fast scrolling, prepared visible thumbnails and switched to grouped game reflow. Samples are paint callback intervals, with no compositor timing. The probe now records p99 and retains long scroll intervals in the general profile.

| Fixture | Scroll p95 / p99 / max | Reflow p95 / p99 / max |
| --- | --- | --- |
| 100 playable clips | 7.44 / 8.42 / 9.48 ms | 7.24 / 9.32 / 16.21 ms |
| 1,000 playable clips | 7.05 / 8.19 / 9.48 ms | 7.13 / 9.28 / 15.79 ms |

Five editor route cycles recorded open p95 13.73–19.60 ms, worst p99 21.15 ms and maximum 26.10 ms. Close p95 was 4.29–4.49 ms, worst p99 7.69 ms and maximum 10.40 ms. The earlier 745 ms dispatch incident was not reproduced or attributed. The library runs warmed thumbnails during use. They did not include a separate warm-cache restart, mixed corrupt files, rapid search or 5,000 playable clips.

| Paired measurement | Before | After | Change |
| --- | ---: | ---: | ---: |
| Hidden tray CPU, 15 s, percent of one logical core | 1.44% | 0.82% | −0.62 pp |
| Hidden tray working set, median | 58.62 MiB | 60.46 MiB | +1.84 MiB |
| Hidden tray private memory, median | 14.49 MiB | 15.28 MiB | +0.79 MiB |
| Hidden tray ready time | 1,886 ms | 1,810 ms | −76 ms |
| Four replay saves at the same schedule, median latency | 236.05 ms | 247.70 ms | +11.66 ms |

Each build used the same fixture host and four 10-second requests three seconds apart after a 12-second warmup. Outputs covered 12–13 seconds at segment boundaries. Raw runs and logs are in the evidence directory. These small samples have uncontrolled foreground load. They do not establish an efficiency gain or a material regression. Replay CPU under the same schedule and paired visible/minimized GPU, disk and handle counters were not collected in this follow-up.

### Release gates

| Gate | Status | Evidence needed to clear remaining gaps |
| --- | --- | --- |
| Release build and default regression suite | Passed | Final host compiled and all 86 checks passed. |
| Startup with malformed settings; first-run and tour | Fixture passed | Manual native picker selection/cancel, mixed-DPI monitor transfer, long names, keyboard focus and screen-reader navigation in light and dark themes remain open. |
| Save during exit and settings cancellation | Passed in the 30 FPS tray integration fixture | Rapid repeat input, replay warmup/history-reset messaging and measured on-screen save/failure feedback remain open. |
| Mic loss; missing/replaced display; WGC closure; publication failures | Simulated failures passed with actual capture and decode | Physical unplug, default endpoint change, display reconnection and driver reset require dedicated hardware testing. |
| Abnormal process termination | Passed for an owned console process in an isolated TEMP root | Killed after a completed save, artificially aged the abandoned buffer, restarted and saved again. The original clip hash was unchanged, both clips decoded and clean shutdown removed the new buffer. Killing mid-publication and checking actual tray recovery remain open. |
| Disk exhaustion, close during active export, 30-minute and two-hour endurance | Open | Use an isolated writable volume and dedicated capture target. Inject capacity loss without filling the host disk. Verify media and process/buffer cleanup throughout. |
| High-refresh delivery | Open | Present a known per-frame stimulus and independently count actual compositor frames on the selected monitor. Capture presentation/WGC correlation, queue depth and encoder timing. Repeat A/V onset and drift tests. |
| Large-library and UI stalls | Partial | Collect controlled cold/warm, mixed media and route/UI traces with identical foreground content. Attribute input-to-frame stalls to a stage. The current runs cover library scroll/reflow and editor routes. |
| Game performance / ETW | Blocked in initial audit | The prior PresentMon trace failed with “access denied” when creating the ETW session. Re-run with an authorized ETW account and a repeatable game workload. No current game-process comparison was made. |
| Physical power, Windows sign-in and update/rollback | Open | Test each independently in a disposable account/installation. No live registry or installation change was made. |

For an authorized lab, run the verified PresentMon binary from the checkout using the actual test game process ID. Keep the workload and capture duration fixed for each state.

```powershell
.VerificationToolsPresentMon-2.6.0-x64.exe --process_id <game-pid> --timed 60 --terminate_after_timed --output_file .artifactsgame-frame-times.csv
```

Release priority remains identifying the high-refresh source/presentation gap and running isolated endurance and physical recovery. The user-facing priority is proving that replay warmup, partial-save outcomes and retry paths are understandable on the actual desktop. The reported measurements do not quantify competitive-game FPS impact.
