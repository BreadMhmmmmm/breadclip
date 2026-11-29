# Gaming Mode validation and handoff

## What changed

- **Settings → Recording → Gaming Mode** offers Off, Automatic, and On. Off is the default for existing users. Automatic starts when the existing foreground tracker identifies a supported game and holds the active state for three seconds after focus moves away. The interface resumes as soon as Bread Clip itself regains focus. Exclusions match game titles or executable names. Manual On overrides automatic detection.
- The foreground tracker already uses an out-of-process Windows event hook with a 500 ms fallback. Gaming Mode uses those samples and adds no release timers, game hooks, background tasks, or elevated permissions. Launcher and game detection still use Bread Clip's existing rules.
- With the recorder UI in the background, Gaming Mode suspends replay dock decoration ticks, Save Clip border animation, hover previews, editor playback, thumbnail jobs, and routine dashboard, audio device and storage polling. Cached thumbnails are retained. An editor preview paused by Gaming Mode can resume when the same clip is still open. A replay saved while the UI is in the background refreshes the library on return. An explicitly opened Live Stats popout keeps sampling.
- WGC capture, hardware encoding, rolling buffer retention, replay muxing, audio routing, shortcuts, and capture failure recovery keep their existing configuration and execution paths. Capture & Audio Health now identifies Gaming Mode and shows existing encoder backlog and segment boundary counters. Intentional rate limiting is excluded from that count. Existing logs and notifications continue to report capture, audio, and disk failures.

The main changes are in `Tray/GamingMode.cs`, `Tray/ForegroundGameTracker.cs`, `Tray/TrayApplicationContext.Creator.cs`, `Tray/CreatorSettings.cs`, `Tray/RecorderWindow.GamingMode.cs`, and the existing dashboard, clip gallery, and Capture Health renderers. The recording counter reads are in `Core/Diagnostics/RecorderStats.cs`, `Core/Buffer/RollingRecorder.cs`, and `Core/RollingSession.cs`.

## How to reproduce

Build Release, then run from the source root:

```powershell
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll gaming-mode-core
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll library-preview .\artifacts\share-badges-fixture .\artifacts\gaming-mode-profile-new gaming-mode
```

The native fixture launches a separate desktop window while the recorder stays visible in the background. It alternates Normal and Gaming Mode twice, samples the existing timer counts, process CPU, RAM and capture backlog, then saves a replay and checks that the same hardware recording session stays active. It also checks manual UI resume and attempts foreground return. The fixture uses its own clips and preferences. Its output directory must be new. The source directory may contain a small sample MP4 or be empty.

## Measured desktop comparison

Windows 11, RTX 4070 Ti, direct NVENC at 30 FPS with Balanced quality, a 2560×1440 capture display and gameplay, microphone, and Discord capture enabled. Each pair compares the same live recorder session with Off and On, in roughly four-second windows. Raw data is in `artifacts/gaming-mode-331-validated/gaming-mode-profile.json`.

| Per sample | Normal (2 samples) | Gaming Mode (2 samples) |
| --- | --- | --- |
| Process CPU, percent of one logical core | 18.7–20.6% | 6.6–9.0% |
| Replay dock decoration timer callbacks | 65 each | 0 each |
| Dashboard metrics timer callbacks | 1–2 | 0 |
| Working set | 369–377 MiB | 369–370 MiB |
| Private bytes | 362–367 MiB | 361–363 MiB |
| Capture backlog drops | 0 each | 0 each |

The hardware session stayed active across all mode changes. A replay saved in Gaming Mode took 794 ms. Media Foundation decoded 380 video frames over 12.512 seconds and 587 audio buffers over 12.523 seconds. The native fixture verified manual Off resumed metrics and decoration. Windows did not transfer foreground focus back to the recorder fixture, so a real foreground round trip remains a release check. The policy regression covered automatic Alt-Tab hysteresis, exclusions, overrides and persistence.

Release built with zero errors. The Home, Clips, Settings and Customisation sidebar checks passed at simulated 1080p and 1440p. The full suite stalled at the existing updater check and was stopped. The portable verifier passed 508 files.

## Release limits and next checks

The controlled desktop fixture is not an in-game FPS comparison. A repeatable A/B/C benchmark still needs a game with a reproducible scene and identical display, graphics, driver and capture settings. Use PresentMon or CapFrameX to compare median average FPS, 1% lows and frametime percentiles across repeated runs. Use GPU engine and memory counters or WPR for GPU usage and VRAM. Align the game traces to recorder logs and decode saved MP4s to compare dropped frames, save latency and A/V skew.

Before treating the feature as production validated, exercise real fullscreen and borderless games, rapid Alt-Tab, crash and restart, sleep and resume, device loss, mixed displays, and recording with mic and separately routed Discord audio. Repeat on NVIDIA, AMD and Intel encode hardware. Capture Health still has no direct sensor for live A/V skew or system-wide GPU pressure. Avoid adding a polling diagnostic until a reproducible problem requires one.

## Rollback

Set Gaming Mode to Off under Settings → Recording to resume the normal work policy immediately. For a binary rollback, exit Bread Clip through the tray and launch the previous self-contained 0.330 preview from `artifacts/portable-20261128-theme-picker-330/BreadClip-win-x64/`. The new preferences are optional fields in `creator-tools.json`; 0.330 ignores them. Keep the same clip directory. Do not replace files in a running installation.
