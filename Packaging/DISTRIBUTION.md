# Bread Clip distribution readiness

Current source is 0.280.0-preview (see `Tray/InstantReplay.Tray.csproj`); it is a testing build, not a certified public release. The notes below were last written at Build 089 / 0.89.0-preview and may lag newer builds.

The 60 FPS native-source cadence check passed on the currently connected display.
Recent gameplay clips were around 41 actual FPS with up-to-one-second frame gaps,
correlating with encoder stalls. A nominal profile cannot guarantee frame delivery
when an uncapped game saturates GPU resources. Controlled game-load testing remains
required; the native-source interval change is not a measured gameplay stability fix.

Multi-screen capture uses hardware encoding sessions for every selected monitor.
Direct NVENC retains up to two sessions per monitor for overlapping segment
handoffs, rather than reopening them every three seconds. This bounded reuse
reduces driver setup but retains native resources until recording stops; other
recorders also consume the driver's session capacity.
The setup probe verifies a single session; simultaneous encoder capacity varies
by GPU/driver. Two physical displays were tested at 720p/30 FPS. This does not
certify every combination of monitor count, resolution and FPS. Custom retention
is bounded at 24 hours and consumes temporary video and uncompressed audio storage.

## Supported target

Windows 11 22H2 or newer, x64, Direct3D 11 and Windows Graphics Capture,
Media Foundation and a supported hardware H.264 encoder. Windows N needs
Media Feature Pack. ARM64, 32-bit Windows, macOS and Linux are not supported.
NVIDIA uses direct NVENC API 12.2; Intel and AMD use hardware Media Foundation.
Missing/unsupported hardware fails visibly; video never silently falls back to CPU.
The setup probe verifies generated 720p video encoding and decoding, not all
quality/FPS combinations or gameplay performance. Unsupported PCs may use the library.

## What is prepared

- Self-contained .NET 10 LTS portable ZIP; no separate .NET installation or admin rights.
- Versioned files, dependency notices, SHA256 manifest and ZIP checksum.
- First-run compatibility check in a time-limited child process; no capture during setup.
- Display, quality, FPS, optional microphone (off by default), folder and shortcut setup.
- Explicit recording-on-open choice; Settings can change it. Help can reopen the tour.
- Existing users keep settings, clips and startup behavior. Incomplete setup never enables recording.
- Local files; no accounts, telemetry or automatic upload. System audio may include conversations.

## Public-release gates still open

1. Choose a legal publisher and obtain code signing. Sign app-owned EXE/DLLs,
   timestamp signatures, then regenerate manifest/ZIP. Signing does not guarantee
   immediate SmartScreen reputation. The preview remains unsigned.
2. Confirm distribution rights for mascot/reference artwork, fonts, dependencies,
   and codec/NVENC terms for the intended distribution. Included notices are not legal clearance.
3. Test the matrix below on real machines. No universal FPS-impact percentage is established.
4. Review security/privacy and write release notes/support instructions. Do not
   publish personal logs, crash dumps or clips. Establish runtime/driver update maintenance.
5. Re-run dependency vulnerability audit, regression and clean-machine install checks
   for every release. Select a stable version only after release gates are complete.

## Required machine matrix

| Area | Required checks | Evidence status |
| --- | --- | --- |
| GPU | NVIDIA, AMD, Intel; integrated and hybrid laptops; missing/old drivers | NVIDIA RTX 4070 Ti exercised; other PCs pending |
| Performance | App off/on repeatable game scene, same cap; CPU/GPU/RAM, frametimes and disk I/O; long play/save/export | Local functional checks only; cross-PC benchmarks pending |
| Capture | 1080p/1440p/4K, 30–240 FPS where supported; multi-monitor, scaling, HDR, sleep and display loss | Broader hardware matrix pending |
| Audio | USB/Bluetooth/default devices, disconnect/reconnect, mic permission denied, Discord absent/present | Broader device matrix pending |
| Failures | Low disk, read-only/removable folders, codec timeout/crash, cancel export, shortcut conflict | Automated checks plus real-machine cases required |
| Packaging | Clean supported PC without .NET, standard user, extract/upgrade/remove, retained user data, AV/SmartScreen | Clean-machine and signed-download tests pending |
| Accessibility | Keyboard, high contrast, reduced motion, 100–200% DPI, screen reader labels | Full manual review pending |

## Reproduce a preview

From the source root, run PowerShell:

```powershell
.\tools\dotnet10\dotnet.exe build .\Verification\BufferChecks.csproj -c Release
.\tools\dotnet10\dotnet.exe .\Verification\bin\Release\net10.0-windows10.0.22621.0\win-x64\BufferChecks.dll
.\Packaging\PublishPortable.ps1 -DotnetPath .\tools\dotnet10\dotnet.exe
.\Packaging\VerifyPortable.ps1 -PackageDirectory <extracted-BreadClip-win-x64>
```

Use a fresh output directory. The verifier's `-PublicRelease` rejects preview versions and unsigned
app binaries; it does not replace the manual release gates above. Hashes detect
accidental corruption; an unsigned manifest cannot establish publisher identity.

Users extract the entire folder and run `Bread Clip.exe`. Keep all files
together. Exit from the tray before replacing an installed folder. Keep the old
folder for rollback; settings and clips live separately under LocalAppData/InstantReplay
or the chosen clips folder. Removing app files does not delete user data. Portable
currently means no installer, not that settings travel with the EXE.

References: [.NET support](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core),
[SmartScreen](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation),
[Windows N](https://support.microsoft.com/en-us/windows/experience/platform-variants/media-feature-pack-for-windows-n).


## In-app preview updates (Build 136+)

Settings → App & keys checks public releases from `BreadMhmmmmm/breadclip`.
Startup checks can be disabled there. Checks contact GitHub for release metadata;
clips, audio, logs and settings are not uploaded. Downloading and installing require
user actions. GitHub accounts are not required for clients.

Upload `BreadClip-win-x64.zip` and its `.sha256` file as assets of a versioned
GitHub preview release (for example `v0.136.0-preview`). Keep the ZIP asset name
unchanged. The updater validates GitHub's SHA256 asset digest, ZIP boundaries,
all manifest file hashes and the executable version. Downloaded content is trusted
from this specific HTTPS repository; these checks do not replace publisher signing.

Installation stages beside the current folder, waits for a clean app shutdown,
retains the old folder for rollback and reopens the app. Saved data must be outside
the application folder. Failed installs report their result in App & keys.
Versions older than Build 136 need one manual update to receive this updater.
