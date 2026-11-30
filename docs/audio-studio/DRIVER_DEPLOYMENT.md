# Virtual audio driver deployment

## Evaluation

- [SysVAD](https://github.com/microsoft/Windows-driver-samples/tree/main/audio/sysvad) demonstrates WaveRT, endpoint topology and APO plumbing. It produces synthetic capture/loopback data and does not provide the required cable or mixing implementation.
- [Simple Audio Sample](https://github.com/microsoft/Windows-driver-samples/tree/main/audio/simpleaudiosample) is a smaller candidate for a first render/capture pair. Replace sample render-to-file and capture-sine behavior in the [WaveRT stream](https://github.com/microsoft/Windows-driver-samples/blob/main/audio/simpleaudiosample/Source/Main/minwavertstream.cpp) with PCM transport. Preserve cursor, packet and notification semantics, validate formats and buffer math, preallocate bounded nonpaged storage, silence underruns and clear data on ownership change. Pin a reviewed upstream revision and preserve applicable notices.
- [Thesycon TVirtAudio SDK](https://www.thesycon.de/eng/virtual_audiodriver.shtml) is a commercial fallback. Verify redistribution, branded endpoints, signed package maintenance, channel limits, HVCI, x64/ARM64 and vendor support before considering paid licensing. No dependency selected or purchased.
- An APO can modify data in an eligible endpoint graph but does not replace virtual endpoints. Neither WASAPI loopback nor process-specific capture publishes audio to a selectable microphone.

## Setup and safety gates

The host runs Windows 11 Home 26H2 (26300.9974). The lab VM is registered under VirtualBox 7.2.22, with Windows and build tools still to be installed. Use the disposable Windows 11 x64 guest with checkpoints and matching [WDK or EWDK](https://learn.microsoft.com/windows-hardware/drivers/download-the-wdk). Develop an isolated test package with unique hardware IDs. Use [DevGen/PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/devcon-migration) and guest-only test signing. Do not install experimental drivers on the host or change host boot settings.

### Set up this machine

1. Use [VirtualBox for Windows](https://www.virtualbox.org/wiki/Downloads), or an existing Windows VM with snapshots. Windows Home has no supported full Hyper-V role. VirtualBox can coexist with the running Windows hypervisor, with a possible performance penalty. If it cannot boot with the host's current protections, use another lab machine or existing guest. [Oracle host and hypervisor guidance](https://docs.oracle.com/en/virtualization/virtualbox/7.2/user/troubleshooting.html)
2. Use [Windows 11 x64 installation media](https://www.microsoft.com/en-us/software-download/windows11) with a suitable guest license, or [Microsoft's Enterprise evaluation](https://www.microsoft.com/en-us/evalcenter/evaluate-windows-11-enterprise) if eligible. Suggested local setup: 4 vCPU, 8 GB RAM, 100 GB dynamically allocated disk, UEFI and TPM 2.0. Put the VM, snapshots and ISOs on `E:\BreadClip-Lab` to keep them off the system disk. The host has 31.1 GiB RAM and the E: drive had 635.5 GiB free when checked.
3. Take a clean snapshot. Mount Microsoft's [Enterprise WDK ISO](https://learn.microsoft.com/en-us/windows-hardware/drivers/download-the-wdk#enterprise-wdk-ewdk) in the guest from a local volume. It includes the matching SDK, WDK and C++ build tools. From the mounted ISO run `LaunchBuildEnv.cmd`.
4. Copy the prepared Microsoft sample into the guest, keeping the upstream license. The local sparse checkout is `artifacts/audio-studio-wavert-upstream`, verified at commit `d49bb7d72f3651952b2b6e4ad28d14fe2247eb69`. From the EWDK shell, in the copied `audio\simpleaudiosample` directory, run:

   ```bat
   msbuild SimpleAudioSample.sln /m /p:Configuration=Debug /p:Platform=x64
   ```

   This is the baseline compilation check. The upstream sample alone does not pass audio between render and capture. Record the exact EWDK version and build output before adapting the sample.

The VM is `BreadClip Audio Studio Lab` (`782fba93-17e8-4f36-b337-09b9e35f170e`), with separate SATA DVD slots for Windows, the sample ZIP and EWDK. Clipboard, file transfer, drag/drop and host microphone passthrough are disabled. The host refused the default VirtualBox engine at `WHvSetupPartition` with `E_ACCESSDENIED`. `VBoxManage modifyvm "BreadClip Audio Studio Lab" --vm-execution-engine recompiler` booted the empty guest without changes to host protections. Software emulation is suitable for trying functional checks, with latency or throughput evidence requiring accelerated or physical hardware.

Input safety: VirtualBox's per-user `GUI/Input/AutoCapture` is set to `false`. The lab's per-VM `GUI/MouseCapturePolicy` is `Disabled`, the pointing device is a USB tablet, and the default frontend is headless. If an interactive guest session is needed, use the VirtualBox soft keyboard for firmware input and avoid manual keyboard capture. Oracle documents the mouse capture option under [Advanced Topics](https://docs.oracle.com/en/virtualization/virtualbox/7.2/user/AdvancedTopics.html).

The verified Oracle installer, sample ZIP and `Windows11_Client_x64_en-gb_26300_9457.iso` are staged in `E:\BreadClip-Lab\Media`. The Windows ISO matched Microsoft's published SHA-256 (`7E3F373BD3C2321B5D5125DFCF718DFBF1A0ABC50A267118669951890DF98A5D`). Port 2 contains `AudioStudioSample.viso`, a read-only disc exposing only the pinned sample ZIP and its upstream license. Port 3 contains `EWDK_br_release_svc_prod1_28000_261009-2239.iso`. The EWDK download matched Microsoft's content length, mounted read-only, and contained valid Microsoft-signed x64 MSBuild. Its kit version is 28000.3231. Host file sharing remains disabled.

Windows guest setup requires its own license or applicable evaluation terms. The user approved the [Enterprise WDK license](https://learn.microsoft.com/en-us/legal/windows/hardware/enterprise-wdk-license-2026) before download. Take a clean guest snapshot before driver installation. The software-emulated guest is slow even during firmware startup. The pinned, unmodified sample built on the host with EWDK 28000.3231 in x64 Debug. This was compile-only with signing and catalog generation disabled. No driver was loaded. See `artifacts/audio-studio-ewdk-baseline-28000/build.log`.

The unmodified Windows ISO remains available. Its initial boot failed after the DVD key prompt timed out. SATA port 1 now uses `WindowsLabSetup.viso`, which references the verified ISO and Microsoft's `efisys_noprompt.bin` extracted from the same ISO. The wrapper changes the EFI optical boot entry only. Windows Setup and its license still apply. If this trial fails, remount the original ISO at SATA port 1 and respond to the DVD boot prompt.

Before touching routes, record the guest default endpoint IDs and roles. Test first with explicit endpoint selection only. Verify that an independent WASAPI client receives channel-tagged PCM, stop/restart yields silence without stale data, and app/guest restart and unplug recover. Record added latency and test multiple simultaneous readers. Roll back by returning apps to their original inputs/outputs, removing only the known test device/package, and comparing defaults or restoring the guest checkpoint.

The initial cable smoke uses explicit device IDs and the exact friendly names `Bread Clip Lab Render` and `Bread Clip Lab Capture`. It expects 48 kHz stereo and accepts PCM16 or float32 shared capture. After installing the prototype in the guest, run `BufferChecks.exe audio-studio-cable "<render endpoint ID>" "<capture endpoint ID>"`. The command checks stereo isolation with different tones and requires captured silence after playback ends. It does not write captured audio to disk. Run `BufferChecks.exe audio-studio-cable` without IDs for the analyzer self-test. Preserve the upstream protected-content handling when replacing the sample's render-to-file and capture-tone behavior.

For production, validate INF, HLK, Microsoft dashboard signature, Secure Boot and Memory Integrity on supported Windows versions. Microsoft account enrollment, certificate, eligible signing path and test hardware are open. [Signing offerings](https://learn.microsoft.com/en-us/windows-hardware/drivers/dashboard/driver-signing-offerings) · [Test signing](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/the-testsigning-boot-configuration-option) · [Hyper-V requirements](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/Install-Hyper-V).

## Build the Bread Clip lab patch

Apply `driver/0001-lab-cable.patch` to a writable checkout of Microsoft’s Windows-driver-samples at `d49bb7d72f3651952b2b6e4ad28d14fe2247eb69`. Keep the upstream license and Git attributes so Git preserves the INF encoding. From the Microsoft repository root:

```powershell
git apply --check --index "<Bread Clip source>/docs/audio-studio/driver/0001-lab-cable.patch"
git apply "<Bread Clip source>/docs/audio-studio/driver/0001-lab-cable.patch"
cd audio/simpleaudiosample
```

From the x64 EWDK build environment:

```bat
msbuild SimpleAudioSample.sln /m:1 /nr:false /p:Configuration=Debug /p:Platform=x64 /p:SignMode=Off /p:EnableInf2cat=false
```

The output under `x64/Debug/package` is compile-only. The prototype ID is `ROOT\BreadClipLabCable` and the service is `BreadClipLabCable`. Verify the advertised endpoint names against MMDevice in the guest before supplying IDs to the smoke. The prototype forwards accepted event-driven stereo PCM16 packets at 48 kHz, clears queued PCM on state changes, zero-fills capture underruns and drops oldest data on overflow. It accepts the non-notification cyclic buffer used by the Windows shared engine and copies only the consumed render interval. It clears queued PCM when a sampled interval spans a full buffer. The notification path still rejects partial end-of-stream packets. A nonzero DRM content ID or restrictive rights block transport until the render pin is reopened. The queue self-test can be compiled with MSVC `/W4 /WX /EHsc` and `audio/simpleaudiosample/Source/Inc` on the include path.

The local lab’s headless boot reached its virtual TPM firmware, with no framebuffer or Windows Setup observed after about five minutes. The VM is saved so it can resume without repeating firmware startup. Its disk remains at the 2 MiB empty allocation. Headless boot evidence is in `artifacts/audio-studio-cable-prototype/guest-boot.log`.

A self-contained x64 verifier ZIP is staged at `artifacts/audio-studio-cable-prototype/GuestVerifier-win-x64.zip`. Extract the entire folder before running BufferChecks.exe. It includes .NET and Windows Desktop runtimes. `E:\BreadClip-Lab\Media\AudioStudioVerifier.viso` references only that ZIP for future read-only transfer. Guest media attachment and reading are pending.

The portable updater cannot silently install or replace this package. An explicit driver setup/uninstall and compatible version check are required. No driver installed or signed.

On the subsequent headless resume, UEFI rejected the no-prompt wrapper with “No mapping.” SATA port 1 now holds the verified original Microsoft ISO. The UEFI menu went black following optical media replacement, and the VM is saved. See artifacts/audio-studio-cable-prototype/guest-resume.log. Windows Setup was not observed.

The unsigned SYS, validated INF and generated x64 catalog are in artifacts/audio-studio-cable-prototype/guest-driver-catalog. The read-only E:/BreadClip-Lab/Media/AudioStudioGuestTest.viso stages the package and self-contained verifier. Use them only after Windows setup and a clean guest checkpoint.

After installing the test driver in the isolated guest, run BufferChecks.exe audio-studio-cable list to find the exact render and capture IDs. The command reports only active endpoints with the expected lab names and directions. Use the IDs explicitly for playback and capture. The updated self-contained verifier archive is artifacts/audio-studio-cable-prototype/GuestVerifier-endpoint-list-win-x64.zip.

Use the latest self-contained verifier at artifacts/audio-studio-cable-prototype/GuestVerifier-two-pass-win-x64.zip. The same explicit-ID command now opens two sequential playback/capture runs with distinct tones and checks continuous stereo and silence before and after each run.

## Guest-only install and rollback

After the host restart, retest the native backend. In a working disposable Windows x64 guest, take a clean powered-off snapshot before enabling guest test signing or trusting a test certificate. Record the default playback, capture and communications devices. Attach the read-only AudioStudioGuestTestTeardown.viso from E:/BreadClip-Lab/Media and copy its Driver folder to a new writable guest directory. Extract the verifier ZIP beside it. Keep host sharing and microphone passthrough disabled.

1. Enable test signing in the lab guest only and restart the guest. If guest policy prevents this, stop and use a suitable isolated guest. Keep host boot and code-integrity settings untouched. [Microsoft test-signing requirements](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/the-testsigning-boot-configuration-option)
2. In the guest, use a dedicated code-signing certificate with the private key kept in the guest. Trust its public certificate in the guest. Use SignTool to sign SimpleAudioSample.sys with SHA-256, regenerate simpleaudiosample.cat with Inf2Cat for 10_GE_X64, then sign that catalog with SHA-256. Signing the SYS first keeps the catalog hash consistent. [Microsoft test-signing packages](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/test-signing-driver-packages)
3. In an elevated guest shell, use DevGen from the matching kit, then stage and install the package:

   ~~~powershell
   devgen /add /bus ROOT /hardwareid 'ROOT\BreadClipLabCable'
   pnputil /add-driver .\Driver\SimpleAudioSample.inf /install
   ~~~

   Record the instance ID DevGen prints and the published INF name (oemNN.inf) from PnPUtil. Confirm those IDs belong to the Bread Clip Lab Cable before proceeding. [DevGen](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/devgen-command-syntax) · [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax)
4. Confirm the driver is started and the recorded Windows defaults are unchanged. Run BufferChecks.exe audio-studio-cable list, then run the two-pass smoke with the explicit render and capture IDs. Record failures and negotiated formats before changing any endpoint settings.
5. For rollback, close the verifier and any apps using the endpoints. Run pnputil /remove-device with the captured lab instance ID, then pnputil /delete-driver with the captured oemNN.inf and /uninstall. Check that the lab endpoints vanished and the original defaults still match. Restore the clean snapshot to reverse guest test-signing and certificate changes, including after an incomplete install. Avoid deleting a driver by its sample filename alone.

The host verified that VirtualBox recognizes the new VISO as read-only and that the ZIP includes the verifier and its runtime. Guest attachment, signing, installation, rollback and live audio remain untested.

The diagnostic x64 Debug package is staged as read-only optical media at E:/BreadClip-Lab/Media/AudioStudioBufferDiagnostics.viso. Inf2Cat accepted lab revision 23.59.59.2 with zero errors and warnings. The media includes the unsigned SYS and INF, the UTC-marker verifier DLL, and the Authenticode-verified Microsoft Sysinternals DebugView CLI with its license. Use guest-only signing and regenerate the catalog after signing the SYS. Collect BreadClipCable lines with dbgviewcli64.exe --kernel --no-win32 --filter BreadClipCable:* --clock-ms --duration 90. No diagnostic package has been installed yet.

AudioStudioBufferDiagnosticsRunner.viso additionally stages RunBufferDiagnostics.ps1. From the guest's elevated audit desktop, pass the existing public lab certificate via -CertificatePath and the instance ID returned by DevGen via -DeviceInstanceId. The runner requires guest test signing and the existing verifier, confirms the installed lab device and revision, compares all six default roles and records eight trials plus a filtered kernel log. Accept the Microsoft DebugView license in the guest before running the collector. The PowerShell parser and host rejection check passed. Guest execution is pending while the console is black.
