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

The VM is `BreadClip Audio Studio Lab` (`782fba93-17e8-4f36-b337-09b9e35f170e`), with two SATA DVD slots for the Windows and EWDK ISOs. Clipboard, file transfer, drag/drop and host microphone passthrough are disabled. The host refused the default VirtualBox engine at `WHvSetupPartition` with `E_ACCESSDENIED`. `VBoxManage modifyvm "BreadClip Audio Studio Lab" --vm-execution-engine recompiler` booted the empty guest without changes to host protections. Software emulation is suitable for trying functional checks, with latency or throughput evidence requiring accelerated or physical hardware.

The verified Oracle installer, sample ZIP and `Windows11_Client_x64_en-gb_26300_9457.iso` are staged in `E:\BreadClip-Lab\Media`. The Windows ISO matched Microsoft's published SHA-256 (`7E3F373BD3C2321B5D5125DFCF718DFBF1A0ABC50A267118669951890DF98A5D`) and is attached at SATA port 1. Port 2 contains `AudioStudioSample.viso`, a read-only disc exposing only the pinned sample ZIP and its included upstream license. After guest setup, copy or extract that ZIP to the guest before swapping the disc for the EWDK ISO. Host file sharing remains disabled.

Windows guest setup requires its own license or applicable evaluation terms. Microsoft presents the [Enterprise WDK license](https://learn.microsoft.com/en-us/legal/windows/hardware/enterprise-wdk-license-2026) before download. Take a clean guest snapshot before driver installation. The software-emulated guest is slow even during firmware startup. The driver build command has not run.

The unmodified Windows ISO remains available. Its initial boot failed after the DVD key prompt timed out. SATA port 1 now uses `WindowsLabSetup.viso`, which references the verified ISO and Microsoft's `efisys_noprompt.bin` extracted from the same ISO. The wrapper changes the EFI optical boot entry only. Windows Setup and its license still apply. If this trial fails, remount the original ISO at SATA port 1 and respond to the DVD boot prompt.

Before touching routes, record the guest default endpoint IDs and roles. Test first with explicit endpoint selection only. Verify that an independent WASAPI client receives channel-tagged PCM, stop/restart yields silence without stale data, and app/guest restart and unplug recover. Record added latency and test multiple simultaneous readers. Roll back by returning apps to their original inputs/outputs, removing only the known test device/package, and comparing defaults or restoring the guest checkpoint.

The initial cable smoke uses explicit device IDs and the exact friendly names `Bread Clip Lab Render` and `Bread Clip Lab Capture`. It expects 48 kHz stereo and accepts PCM16 or float32 shared capture. After installing the prototype in the guest, run `BufferChecks.exe audio-studio-cable "<render endpoint ID>" "<capture endpoint ID>"`. The command checks stereo isolation with different tones and requires captured silence after playback ends. It does not write captured audio to disk. Run `BufferChecks.exe audio-studio-cable` without IDs for the analyzer self-test. Preserve the upstream protected-content handling when replacing the sample's render-to-file and capture-tone behavior.

For production, validate INF, HLK, Microsoft dashboard signature, Secure Boot and Memory Integrity on supported Windows versions. Microsoft account enrollment, certificate, eligible signing path and test hardware are open. [Signing offerings](https://learn.microsoft.com/en-us/windows-hardware/drivers/dashboard/driver-signing-offerings) · [Test signing](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/the-testsigning-boot-configuration-option) · [Hyper-V requirements](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/Install-Hyper-V).

The portable updater cannot silently install or replace this package. An explicit driver setup/uninstall and compatible version check are required. No driver installed or signed.
