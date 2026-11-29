# Native filesystem exhaustion diagnostic

All three native disk-full paths passed on 23 October: [PCM audio writes](../gameplay-validation/20261023-140831-983-native-disk-full/report.md), and [video encoding plus replay export](../gameplay-validation/20261023-142705-629-native-disk-full/report.md). Each reached native `0x80070070`. Fatal recording errors stopped capture and removed the buffer; an export error preserved recording, released save leases, and allowed a successful retry after space was freed. Preserved clips fully decoded, and the VHD was detached and deleted. These tests exercise filesystem exhaustion, not failing physical storage or GPU reset.

Status on 23 October 2026: the first administrator run stopped at the disk-ownership check because Windows returned `File Backed Virtual` as text rather than numeric bus type 15. The image was detached and deleted before initialization, formatting, capture, or filler writes. [Failure evidence](../gameplay-validation/20261023-140546-373-native-disk-full/result.json).

The guard now accepts both observed representations. A regression check reproduced the conversion failure before the fix; all twelve ownership checks pass afterward, including rejection of physical and unknown bus names. PowerShell parsing and refusal of non-administrator execution also passed. The administrator rerun then completed the native filesystem-exhaustion check described above.

## Run

Right-click `Test native disk full.cmd` in the project directory and choose **Run as administrator**. The launcher defaults to **VideoExport**, covering those two native write paths in sequence. Both actual exhaustion phases passed. It uses Release binaries and built-in Windows Storage/DiskPart tools. Display number defaults to 2, at a 30 FPS recording cap. No game or sound is required.

For a different display, run from an administrator PowerShell 7 terminal:

```powershell
.\Verification\TestNativeDiskFull.ps1 -DisplayNumber 1
# Repeat the already-passed PCM audio exhaustion check instead:
.\Verification\TestNativeDiskFull.ps1 -Scenario Audio
```

The script creates one new 64 MiB VHD inside a new `gameplay-validation/*-native-disk-full` directory. It verifies the image path, capacity, file-backed bus type, and absence of system/boot flags before initializing or formatting that disk. It mounts only the new NTFS partition in its own diagnostic folder. No physical disk is selected for formatting.

For **VideoExport**, the same small filesystem is reused in two phases:

1. **Video:** only this worker's `TEMP`/`TMP` points inside the VHD. The verification code disposes and removes its recorder's audio source before capture starts, keeping this isolation outside the production API. After a completed H.264 segment is preserved outside the VHD, the parent fills the filesystem. The worker requires a native video disk-full error, rejection of later saves, held GPU-frame release, buffer removal, and full decoding of the earlier segment.
2. **Export:** the parent frees the filler and launches a fresh worker with its normal temporary directory. Recording buffers stay outside the exhausted filesystem. A baseline replay must exceed 128 KiB. The parent fills the VHD, then releases 64 KiB so a native output file can open before running out during export. The failed save must remove partial output and release video/audio leases while recording remains healthy. After the parent deletes the filler, another save must succeed with a later recording boundary; the baseline hash must remain unchanged. Both replays decode after recording stops, and the buffer must be removed.

Each fill attempt writes at most 64 MiB. The aggregate filler byte count can exceed 64 MiB because the same filesystem is filled twice, with space reclaimed between phases. The separate **Audio** scenario retains the original full-filesystem PCM test; audio or video may fail first in that scenario, so inspect the recorded cause.

Cleanup stops only the child it started, removes its mount path, detaches its exact image, and deletes the detached VHD. A forced recorder termination or cleanup failure fails the check. If image cleanup fails, the evidence retains the exact image path and error; an attached image is not deleted. Normal logs and the short earlier video remain outside the test filesystem. A virtual filesystem test does not simulate failing physical storage.

## Evidence and verification

- `result.json`: overall result, recorder assertions, filler bytes, detachment state, errors.
- `owned-disk.json` and `diskpart.txt`: image/disk setup evidence.
- `recorder.stdout.txt` / `recorder.stderr.txt`: recorder output and structured failures.
- `preserved-video-inspection.txt`: completed-segment decode result.
- `console.txt`: setup and cleanup transcript.

The **VideoExport** scenario stores worker signals, recorder logs, individual results, and preserved clips in `video/` and `export/`. A parent cancellation signal triggers cooperative native cleanup; a worker timeout or forced termination fails the overall check.

Run `Verification/TestNativeDiskFullGuards.ps1` without elevation to check the ownership guard with mocked Storage cmdlets. It performs no disk operations. [Guard results](../gameplay-validation/20261023-native-disk-full-guards.txt), [non-administrator preflight](../gameplay-validation/20261023-native-disk-full-preflight.txt).

The worker paths build cleanly and [38/38 regressions pass](../gameplay-validation/20261023-disk-worker-regressions.txt), including native/COM/SharpGen disk-full classification and rejection of unrelated failures. A [real desktop cancellation check](../gameplay-validation/20261023-native-disk-worker-cancellation.txt) passed for both workers: readiness, parent-triggered cancellation, one capture stop, and buffer removal. It used ordinary directories and never mounted or filled a disk. Run `Verification/TestNativeDiskFullCancellation.ps1` to repeat that check. The separate administrator run then verified actual video/export filesystem exhaustion as reported above.

The existing injected audio write/flush checks and occupied segment/export destination checks remain separate. No recorder code or runtime dependency was added for this diagnostic.
