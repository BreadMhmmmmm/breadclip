## Automatic game metrics (Build 110)

A foreground-window event hook identifies games immediately, with a 500ms fallback. Already-running games are discovered at startup. Detection keeps working while recording is off. The detected game is selected by default in the guided check.

The optional automatic FPS setting is on by default for this requested feature. It checks the pinned observer's trace access once per game process, then samples only while that game is foreground. Live presentation-rate updates use the most active swap chain and a recent two-second interval window. A completed recording-off sample can supply a five-minute, same-process/configuration baseline; the widget labels its difference as "vs off sample", not proven recorder overhead. The explicit off/on/off comparison remains available. Automatic monitoring never toggles recording or clears history.

Changing game/focus/recording/configuration cancels the old observation before another starts. Guided checks suspend automatic observations; app exit awaits cleanup. Trace failures are cached per process to avoid repeated failed launches. FC27 still denies trace access in the tested environment: automatic detection is verified, an actual game FPS/impact value is unavailable. No permissions or game protections are bypassed.

## In-app check (Build 109)

Home → System & storage → Check FPS impact, also available in the live-stats window. Select an open game and acknowledge the unsaved-history warning. Trace access is checked before recording is stopped. The user switches to a repeatable foreground scene; three 20-second samples run off/on/off, each with five seconds settling. The original recording state is restored on completion/cancel/error unless the user changed recording/settings or the app is exiting. No hidden baseline gathering runs during ordinary recording.

CSV frame events are parsed in memory, bounded to 200,000 rows and 32 swap chains. PID and game process creation time are checked. Positive intervals from the most active chain are used, excluding its first interval. Different dominant chains, insufficient data, a foreground loss, changed recorder state/settings, or over 5% baseline drift reject the comparison. Same scene/settings remain the user's responsibility. Frame caps can hide headroom. The signed, pinned PresentMon executable adds about 1 MB; there is no service, injection, elevation, persistent event log or cloud dependency.

The widget labels results as a **last check** of presentation-rate change, with time/profile in the detail card. It clears the result when recording configuration changes. This is not displayed FPS or a causal guarantee of lost FPS. Existing CPU/RAM/storage sampling continues independently when tracing is unavailable.

# Game impact comparison

`MeasureGameImpact.ps1` runs three windows: recording off, rolling recording on, recording off. Defaults are 15 seconds settling and 60 seconds measuring per window, about four minutes total. Replay export is excluded.

## Requirements

- Windows 11 x64, PowerShell 7.2 or newer, and a Release build of the console recorder.
- A running game with a repeatable stationary scene or benchmark. Keep graphics settings, frame caps, camera, and background activity unchanged. Exit other InstantReplay instances.
- The portable [PresentMon 2.6.0 x64 console executable](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.0). The same pinned executable is now shipped under `Telemetry/` for Bread Clip’s opt-in in-app FPS check. The developer script still uses its separate `Verification/Tools/` copy. No installer, service, account, or cloud connection is used during measurement.

Download the official asset into `Verification/Tools/PresentMon-2.6.0-x64.exe`. The script checks its SHA256:

```text
b2a706bc6ad475749e3b7e3409263aa1e6906d45bdcf993f6dbc0f660188f1af
```

The downloaded asset matched GitHub's release digest and had a valid Authenticode signature on 4 October 2026. `Verification/Tools/` is ignored. The published `Telemetry/` copy is hash-checked before each in-app check and includes Intel’s MIT license.

## Run

Get the current game PID; do not reuse a PID from an earlier session. The display number is the console recorder's one-based display selection.

```powershell
Get-Process -Name '*Wardogs*' | Select-Object Id, ProcessName
pwsh -File .\Verification\MeasureGameImpact.ps1 -GameProcessId <current-pid> -DisplayNumber 2
```

Start the script. It first runs a one-second PresentMon startup check with the measurement tracking options, without recording video or requiring game focus. If that succeeds, switch to the game. Before each window it waits up to two minutes for the game to stay foreground for three seconds. No observer or recorder runs during that wait. Keep the same scene foreground throughout settling and measurement. Children launch without visible windows. A sampled focus change stops the comparison, closes the owned observer session, and requests normal recorder shutdown; it does not produce a successful report. Foreground is sampled once per second during measurement, so short focus changes can be missed.

Raw CSVs, observer logs, recorder logs, process samples, `summary.csv`, and `report.md` go into a new `gameplay-validation/*-frame-times/` directory. The recording-on child receives `quit` and finalizes normally after its window. Each observer uses a unique ETW session name; failure cleanup stops only that owned session. The script does not change permissions or request elevation. The successful 4 October runs used process-ID targeting without elevation. Later EA FC attempts failed with access denied, including confirmed administrator launches on 21 October. Elevation alone has not resolved that failure. Running the measurement script elevated also elevates its temporary recorder child; the normal tray application does not require administrator rights.

## Interpret

- `Presents/s` is the rate of application presentation calls; it is not displayed FPS, GPU render time, or a measurement of generated frames. Display, GPU, and input tracking are disabled to reduce observer overhead.
- Mean, P95, and P99 describe positive intervals between presents on the game's most active swap chain. The first interval is excluded because it can begin before the capture window. All swap chains remain in the raw CSV.
- Compare the recording-on rate with the mean of both off baselines. Keep the before/after drift visible; a scene change or drift can invalidate an apparent difference.
- Short windows or less than five seconds settling are marked as instrumentation smoke checks. Foreground status does not prove that the scene stayed constant. A frame cap can hide available performance headroom.

A brief off/on/off smoke completed against Wardogs, collected frame intervals in all windows, and exited the recorder cleanly. Its five-second windows and zero settling do not establish gaming performance. See the [smoke report](../gameplay-validation/20261004-180944-frame-times/report.md) and its adjacent raw CSVs and logs.

An invalid-display failure check stopped the measurement during the recording-on window. The script stopped its owned observer session and retained the recorder's error log; subsequent process and ETW session checks found no recorder/observer process, owned session, or temporary buffer remaining. Its evidence is in [the failure run](../gameplay-validation/20261004-181034-frame-times/on/recorder.stderr.txt).

A target-exit check launched a short-lived test process and let it exit during the foreground wait. The script detected its exit before starting a recorder or ETW observer.

## First full comparison

Three 60-second windows completed on 4 October 2026, with 15 seconds settling per window. Wardogs was foreground at all 180 measured checkpoints. Presentation rates were 237.72/s before, 237.82/s while recording, and 237.98/s afterward: a -0.01% change against the mean baseline, with 0.11% baseline drift. Recording-on P99 interval was 5.461 ms; the two off baselines were 5.533 and 4.895 ms. Recorder CPU during the measured window was 7.12% of one core; sampled working set peaked at 207.73 MiB. There were zero encoder-backlog or segment-boundary drops and no logged recording errors. Shutdown left no recorder/observer process, owned ETW session, or temporary buffer.

This single comparison shows similar application presentation cadence in the sampled scene. Scene content, unchanged camera/settings, and frame caps were not independently verified. It does not establish displayed-frame performance, available GPU headroom, performance in other gameplay, or A/V synchronization. Repeat with a confirmed representative workload and known frame-cap settings before making a general performance claim.

[Full report](../gameplay-validation/20261004-183203-frame-times/report.md), [raw summary](../gameplay-validation/20261004-183203-frame-times/summary.csv), [process samples](../gameplay-validation/20261004-183203-frame-times/process-samples.csv), and [recorder log](../gameplay-validation/20261004-183203-frame-times/on/recorder.stderr.txt).

## Recording frame-rate option

The [23 October EA FC retry](../gameplay-validation/20261023-fc27-menu-240-cap-impact-144/report.md) used the user-selected menu scene and reported 240 FPS game limit, independently of the 144 FPS recorder cap. The unelevated startup preflight again failed with native `StartTraceW` code 5. Recording never started and no off/on/off comparison was collected. Prior elevated denials remain relevant; another elevation prompt alone is not an established remedy. This requested scene would measure menu behavior, without establishing active-match performance.

The user deferred that developer comparison. On 6 November they requested an in-app FPS-impact widget; its preflight still reports the observed EA FC trace restriction without changing permissions.

Pass `-FrameRate 144` (or any whole number from 1 through 144) to choose the recorder cap for an off/on/off comparison. It defaults to 30 FPS. This is independent of the game's frame cap and the display refresh rate; keep the game's settings unchanged across all phases. The report records the requested recorder cap. Prior measurements used 30 FPS and do not establish performance at 144 FPS.

## EA FC trace-start failure, 20 October 2026

The EA FC 27 comparison at a 144 FPS recorder cap stopped during the first recording-off window. PresentMon exited with code 6: `failed to start trace session: access denied`. No recording-on child started, no comparison report was produced, and a process check found no recorder or PresentMon process left running. This is a Windows trace permission failure, not a gameplay-performance result.

The saved configuration read before measurement was 2560x1440, VSync enabled, refresh setting 240 Hz, and the in-game frame limiter disabled. Saved configuration does not prove active runtime settings, an external driver cap, or an unchanged representative scene. The observed scene was not independently classified.

Failure handling originally checked PresentMon's nonzero exit twice, reporting the same startup error again as a cleanup failure. The script now saves/checks observer exit status once in its cleanup block and parses frame data only after a successful observer exit. A one-off administrator helper in `gameplay-validation/20261020-run-admin-comparison.ps1` records a transcript and completion/failure status, retains the existing focus/cleanup checks, and changes no Windows group membership or game settings.

Evidence: [trace error](../gameplay-validation/20261020-132943-fc27-144-frame-times/off-before/presentmon.stderr.txt) and [saved configuration snapshot](../gameplay-validation/20261020-132943-fc27-144-frame-times/game-settings.json).

The subsequent approved `RunAs` launch started Windows' consent process but returned a canceled elevation request; the user reported no visible UAC prompt. No administrator measurement started. Session checks found the launcher and Explorer in the same Windows session, with UAC and secure-desktop prompting enabled. The reason the prompt was not visible remains unconfirmed; no security policy was changed.

For a direct local launch, open EA FC 27, then find `Run gameplay test.cmd` in the project folder using Explorer and select **Run as administrator**. This invokes the same one-off helper through the installed PowerShell runtime. Windows handles administrator approval; the launcher does not bypass it. It uses a new evidence path, leaves its console open to show completion/failure, and retains the existing focus and cleanup checks.

## Administrator trace denial, 21 October 2026

The manual runs `manual-admin-7977-14400-fc27-144-frame-times` and `manual-admin-8172-3945-fc27-144-frame-times` passed the administrator guard and game foreground/settling checks. PresentMon then exited with code 6 and access denied during the first baseline. No recording-on phase ran. Keeping EA FC focused does not resolve this failure. The cause of the administrator denial remains unconfirmed.

The launcher now prints the native failure, preserves it in `FailureReason` in the status JSON, and reports the actual elevation state even if the administrator guard fails. The one-second startup check rejects a denied observer before any focus wait or settling period. It preserves full stdout/stderr while limiting the console exception detail to 1,200 characters.

After a failed startup check, `TraceStartupProbe.cs` tries one uniquely named, short-lived realtime ETW session, then tests basic enable permissions for PresentMon's required providers. It records each native return code in `observer-preflight/trace-probe.json` and stops only its own session in `finally`. It never changes permissions. Kernel-Process access denied is tolerated by PresentMon; other enable denials are not. The probe omits event-ID filters and `OpenTrace`, so successful basic checks do not prove that full PresentMon startup works. PresentMon's generic startup error covers session creation, provider enabling, and opening the consumer; see its [v2.6.0 trace implementation](https://github.com/GameTechDev/PresentMon/blob/v2.6.0/PresentData/PresentMonTraceSession.cpp).

Verification: Release build and PowerShell syntax checks passed. A native non-administrator run with FC27 running stopped immediately with the error visible, recorded `StartTraceW` code 5, and never reached `off-before`. Follow-up checks found no recorder/PresentMon process or owned ETW session. Evidence: `gameplay-validation/20261021-130533-observer-preflight-denial`. An administrator run of the updated diagnostic is still needed to locate the previously observed elevated denial.

The subsequent `manual-admin-11709-11829-fc27-144-frame-times` run confirmed an administrator token and `StartTraceW` code 5 in the independent native probe. This probe failed before any provider was enabled. The full PresentMon test was rejected before the foreground wait. The original elevated permission failure is still unresolved; this is not a recorder failure or a performance result.

For a focused follow-up, close EA FC and the EA app, then run `Check trace access.cmd` as administrator. It invokes `InspectTraceAccess.ps1` without requiring a game or recording video, and saves token groups/privileges, game-process context, the default ETW permission query, and native probe results in a fresh `*-trace-access` directory. The [EventAccessQuery API](https://learn.microsoft.com/en-us/windows/win32/api/evntcons/nf-evntcons-eventaccessquery) reads default permissions for an unregistered GUID. The script never calls permission-writing APIs, edits the registry, or stops another application's sessions. A game-closed comparison cannot by itself prove an anti-cheat cause, since services/drivers may remain loaded.

The `20261021-142654-089-trace-access` run was elevated at high integrity, with enabled Administrators and Performance Log Users memberships. The default permission query succeeded and its descriptor allows Administrators `0x120fff`, including realtime session creation. The native session creation still returned code 5. Its context also recorded FC27 PID 21824 and EADesktop PIDs 25044/25424 still running, so it does not establish behavior with EA FC closed. The diagnostic now rejects those processes by name/PID before querying permissions or starting a trace; it never closes them automatically. The underlying trace denial remains unresolved.

### Game-closed comparison

The administrator run `20261021-143054-634-trace-access` recorded zero game-related processes. Default permission lookup, `StartTraceW`, all six provider enable calls, and owned-session shutdown succeeded. The same basic probe had failed at session creation while EA FC/EA Desktop were running. This establishes an observed difference between those environments; it does not identify which process, service, or driver caused the restriction. No Windows permissions or security settings were changed.

The PresentMon comparison remains unavailable in the observed EA FC environment. Its startup failure now explains the ETW restriction and that no recording-on measurement occurred, while retaining the native error as the inner exception and full logs. Further identical administrator retries are not useful. This does not establish whether a gameplay clip can be captured or quantify recorder impact: the recorder uses WGC/D3D11/Media Foundation and has no PresentMon/ETW session dependency. Direct gameplay clip verification and performance measurement on a workload that permits ETW remain separate checks. The successful basic probe omits PresentMon event filters and `OpenTrace`, so it is not a full PresentMon compatibility test.

