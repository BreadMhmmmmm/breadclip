# Bread Clip compatibility test guide

## Local privacy-safe probe

On a fresh local test copy, run Windows PowerShell from the portable folder. This invokes the existing generated-video probe. It performs an actual encode and decode at 720p without recording the screen or microphone, and writes a report locally. Running it does not grant permission to send the report anywhere.

```powershell
$exe = (Resolve-Path -LiteralPath '.\Bread Clip.exe').Path
$report = Join-Path (Get-Location) 'compatibility-probe.json'
$process = Start-Process -FilePath $exe -ArgumentList '--check-system' -RedirectStandardOutput $report -PassThru
if (!$process.WaitForExit(35000)) { $process.Kill(); throw 'Compatibility probe timed out.' }
Get-Content -Raw -LiteralPath $report | ConvertFrom-Json
Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion
```

Share only with explicit consent. Review any screenshot, recorder log or export before sharing. Logs may contain fixture paths, device names and media paths. Never provide original personal clips. Record which adapter the probe selected, since the list of installed GPUs does not establish which one encoded the test.

## Source developer harness

From the project root:

```powershell
$sdk = '.\tools\dotnet10\dotnet.exe'
$checks = '.\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll'
& $sdk build .\InstantReplay.sln -c Release --nologo -v q
& $sdk $checks
& $sdk $checks audit-tray-idle-profile
& $sdk $checks capture-cadence-60-smoke ./artifacts/new-cadence-run
```

When running `distribution-smoke <self-contained-app.exe> <new-evidence-directory>` from source, set `$env:DOTNET_ROOT_X64 = (Resolve-Path '.\tools\dotnet10').Path` in that shell. The fault fixture launches the framework-dependent verification apphost as a separate child. Close the shell afterward to discard the override.

Use a disposable Windows account or VM for clean installation, failed updates, rollback, controlled disk-full and corrupt settings. Use physical GPUs for encoder or capture certification. The generated motion smoke opens a visible test window and can capture its display. Use a dedicated clean test display. Clear any private windows and use test audio.

For comparison, repeat runs at the same refresh rate, monitor, game scene, resolution, FPS preset, audio devices, replay duration and disk. Log idle, hidden tray, replay, recording, save, browsing, editing and export separately. Record process/whole-system CPU and RAM, disk bytes, GPU and video encoder utilization, VRAM, capture drop counters and output timing. For gaming, alternate baseline and replay runs with at least three runs per condition. Use an authorized frame-time trace, including average FPS, 1% low and percentile times. Repeat stress tests with 30-minute and two-hour workloads. Only label results physically verified after executing them on the named hardware.
