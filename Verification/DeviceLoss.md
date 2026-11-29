# Native D3D device-loss observation

Forced GPU-reset validation is deferred by user choice on 23 October 2026. Native GPU-reset handling remains unverified. This opt-in diagnostic observes the existing recorder; it never resets the GPU, disables a display adapter, changes TDR settings, or invokes driver-control tools.

## Observation and required evidence

`device-loss-smoke <new-directory>` registers `ID3D11Device4.RegisterDeviceRemovedEvent` on the exact recorder-owned device and records `GetDeviceRemovedReason`. Capture uses the primary display at the default 30 FPS cap. Audio is disabled in the diagnostic so an endpoint change cannot mask video-device behavior.

It first saves a baseline video, then writes `ready.json` and waits up to ten minutes. Native reason/event checks occur every 200 ms in verification only. The production recorder gains no polling, thread, dependency, or reset control.

Only native reasons `DXGI_ERROR_DEVICE_REMOVED`, `DEVICE_HUNG`, `DEVICE_RESET`, or `DRIVER_INTERNAL_ERROR` establish device loss. An event, display flash, capture closure, or unrelated failure with a healthy native device does not certify GPU reset.

- Exit **0** requires native device loss, recorder failure, cleanup, baseline decoding, and a new session that saves and decodes after recovery.
- Exit **1** indicates a test failure, including an observed native loss without recorder failure within ten seconds, or a cleanup/restart error.
- Exit **2** means no native device loss was established. Normal cleanup and baseline decoding are still required.

Write `finish.signal` inside the evidence directory after the manual action. A prior replay is preserved outside the rolling buffer, and the bounded five-minute buffer remains in effect. `result.json` records the native reason, event observation, recording failure, cleanup, and fresh-session result. Automatic restart is not implemented; recovery verification explicitly starts a new session.

## Manual action

Open **Test GPU recovery.cmd** normally; administrator access is not required. This standalone console waits for Enter before starting capture. Once it prints **READY**, perform the shortcut and press Enter in that same console immediately after the desktop returns. The console shows the observation deadline. Type `cancel` to stop without confirming an action. The result records the console-confirmation time while observation is active, so returning to chat later cannot lose that confirmation.

Windows' **Win+Ctrl+Shift+B** graphics recovery shortcut can briefly blank displays and affect GPU applications. Save work and close games before trying it. It may only refresh the display stack; the diagnostic treats it as inconclusive unless the recorder's D3D device reports actual loss. A flashing screen or audible beep is insufficient evidence. Stronger driver/hardware resets require a separate decision and are not performed by this test.

## Checks on 23 October 2026

- Build succeeded; [39/39 regressions passed](../gameplay-validation/20261023-device-loss-regressions.txt), including rejection of healthy-device/audio/unrelated error codes as evidence of GPU reset.
- [Normal-stop preflight](../gameplay-validation/20261023-device-loss-preflight-001/result.json): native observer registration succeeded, reason remained `0x00000000`, removal event stayed unsignalled, capture/encoding resources and the rolling buffer were released. The baseline fully decoded 91 frames over 4.026 seconds.
- The preflight's expected exit code **2** confirms it did not falsely certify a GPU reset. No reset was requested or performed during that check.
- [Interactive console preflight](../gameplay-validation/20261023-151612-788-device-loss-interactive/result.json) passed startup gating, confirmation during observation, normal shutdown, buffer removal, and decoding of 105 video frames over 4.011 seconds. It used automated Enter input only; no recovery shortcut or reset was performed. Its expected exit code 2 confirms that console confirmation alone does not certify device loss. Redirected keyboard input is rejected before capture starts; [guard evidence](../gameplay-validation/20261023-device-loss-interactive-redirected.txt).

The [manual recovery attempt](../gameplay-validation/20261023-device-loss-manual-001/report.md) was inconclusive: during its 14:41–14:51 NZDT observation window, the native reason stayed healthy, the removal event stayed unsignalled, and recording logged no errors. Shutdown and baseline decoding passed. The user confirmed the action about sixteen minutes after observation ended; the action's exact time is unknown. This does not validate native GPU-reset handling.

The [coordinated console attempt](../gameplay-validation/20261023-152931-524-device-loss-interactive/report.md) removed the timing ambiguity: the user confirmed the shortcut 27.7 seconds into active observation. The native reason remained `0x00000000` and the removal event stayed unsignalled. Cleanup and decoding of the earlier baseline passed. The shortcut did not establish native D3D device loss, so GPU-reset handling remains unverified. Repeating the same shortcut does not supply the missing native fault.

Deferred by user choice: installing additional graphics diagnostics and forcing a controlled native device-loss event. `dxcap.exe` was not found on PATH or in Windows System32. Resuming this work requires a new user request. No production device-loss handling change has been made on the basis of simulated exceptions or screen refresh alone.
