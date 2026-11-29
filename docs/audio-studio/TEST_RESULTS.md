# Audio Studio test results

| Check | Result |
| --- | --- |
| Baseline Release solution build | Passed, 0 errors. |
| Isolated hidden tray and replay save reference runs | Passed. Four replay saves returned valid size/duration. Timing and test limits are in PERFORMANCE.md. |
| Release solution build after adding discovery | Passed, 0 errors, 69 existing warnings. |
| Native Audio Studio discovery | Passed. 84 endpoints and 30 sessions observed. The test opened a shared client without playback and verified its own Windows session, endpoint role, mix format, unchanged default playback endpoint and pre-cancellation. Only counts were logged. |
| Cable smoke analyzer self-test | Passed. Stereo PCM16 and float32 positives, swapped channels, missing tail and stale post-stop tones. Verification Release build passed with 0 errors. Live WASAPI cable proof requires the guest prototype. |
| Microsoft WaveRT sample build | Passed. Pinned unmodified sample built with EWDK 28000.3231, x64 Debug, exit 0. Driver signing and catalog generation disabled for this compile-only proof. Logs in `artifacts/audio-studio-ewdk-baseline-28000/build.log`. |
| Default regression suite | Incomplete. Stopped at 45 seconds after Gaming Mode, Home layout, sidebar motion and replay game attribution passed. The next check is AppUpdateChecks.Core, which has a documented stall on this host. |
| Endpoints, external microphone, Discord, OBS, DSP, UI/DPI, failover, signing and soak | Pending. Discovery is read-only. No virtual device or Studio UI has been installed, shipped or validated. |

Hardware evidence is limited to the local Windows 11 x64 Ryzen/RTX reference PC and its active shared playback setup. Intel CPUs and graphics, AMD GPU encoding, laptop hybrid, USB/interface, Bluetooth transitions, other Windows builds, clean guest/production installation and user-facing Sonar comparison are unverified.
