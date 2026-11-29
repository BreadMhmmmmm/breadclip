# Audio loopback check

Build Release, exit other recorder instances, then run:

```powershell
dotnet run --project .\Verification\BufferChecks.csproj -c Release -- audio-loopback-smoke
```

This opt-in check records the primary display at the default 30 FPS cap. It plays a three-second, 1 kHz stereo tone at 3% digital amplitude with short fades through the same default multimedia endpoint used by WASAPI loopback. Volume settings remain unchanged. A muted or zero-volume endpoint is reported before playback; the check never unmutes it. This check is excluded from the default regressions because it produces sound and captures the desktop.

The check requires loopback initialization, playback completion, exported audio samples, non-silent decoded AAC, no recording errors, and removal of the temporary rolling buffer. Test clips and their isolated directory are removed on exit. It reuses the existing NAudio dependency and MP4 inspector; application capture and encoding behavior are unchanged.

## Result, 19 October 2026

The full Release solution built with zero warnings/errors. The native check passed using **Speakers (BlackShark V3 Pro - Chat)**:

| Measurement | Result |
| --- | ---: |
| Decoded audio | 284 buffers / 6.059 s |
| Peak signal | -29.4 dBFS |
| RMS signal | -36.6 dBFS |
| Recording errors | 0 |
| Rolling buffer / test files | Removed |

This establishes non-silent playback-to-loopback-to-AAC integration on that endpoint. Other applications playing concurrently could contribute signal; the check does not identify the captured tone, measure acoustic output, or verify action-to-sound timing. Applications routed to another playback endpoint are not covered. Prior silent desktop checks remain valid silence-handling evidence.

Evidence: [console](../gameplay-validation/20261019-audio-loopback/console.txt) and [structured events](../gameplay-validation/20261019-audio-loopback/diagnostics.txt).

## Device invalidation, 22 October 2026

A two-hour stability repeat stopped after about 12 minutes with `AUDCLNT_E_DEVICE_INVALIDATED` (`0x88890004`) on the R25f-30 endpoint. The user confirmed a device or power-state change. Recording finalized and stopped; no recorder process or buffer remained at review. No replay had been requested yet, so this is failure/cleanup evidence rather than export validation.

This specific capture failure now names the unavailable device and advises reconnecting/selecting a working Windows output and restarting recording. The original COM error remains available as the cause and in structured capture logs. A cached device name avoids accessing invalidated device properties in the error handler. The recorder preserves the descriptive error through failure propagation and shutdown. A new regression covers the native cause, guidance, unchanged unrelated errors, and buffer cleanup; all 34 checks passed. Automatic audio-device recovery is not implemented. See [the interruption report](../gameplay-validation/20261022-181647-two-hour-terminal-fixed-144/report.md).
