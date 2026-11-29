# Audio Studio progress

## Phase 1: repository and reference audit

- Source baseline: audio-studio-baseline (`d19d526`). Feature branch: feature/audio-studio. The source ZIP is artifacts/audio-studio-source-baseline.zip. Historical evidence, tooling binaries and existing portable installs remain outside the checkpoint and were left in place.
- Completed the repository audit, public Sonar review, reference architecture, driver path review and initial reference measurements. Controlled gameplay, path latency and matched GPU performance remain unmeasured. See PERFORMANCE.md.
- GG was installed and running background processes. Native automation found no Sonar window. No local GG audio behavior was tested or changed.

## Phase 2: read-only Core Audio discovery, in progress

- Implemented on-demand MMDevice endpoint discovery for both flows and every available state, Windows default roles, active shared mix formats, and session identity/state/volume/mute. Snapshots contain values only, with optional COM failure codes for unavailable format/session details. Work runs outside the UI thread, with cancellation. Nothing polls, opens a running PCM stream or changes Windows settings.
- Live Windows discovery passed against a session created by the test without playback. At the discovery milestone, the driver, native real-time engine and notifications were pending. No Studio controls appear in the app yet.
- No new packages or background services. No changes to the recorder, settings schema, device defaults or portable updater.
- Prepared the official Microsoft Simple Audio Sample at pinned revision `d49bb7d72f3651952b2b6e4ad28d14fe2247eb69` in `artifacts/audio-studio-wavert-upstream`. DRIVER_DEPLOYMENT.md now records the guest setup and baseline x64 build command. No host installation or test driver was run.
- Verified Oracle VirtualBox 7.2.22 and created `BreadClip Audio Studio Lab` on E:. The default hardware backend failed at `WHvSetupPartition` with access denied. The per-VM software recompiler booted the empty guest. The Microsoft WaveRT sample ZIP and verified Oracle installer are staged in `E:\BreadClip-Lab\Media`. Windows and EWDK setup remain pending.
- Downloaded the Windows 11 x64 English International ISO, matched its Microsoft-published SHA-256, attached it at SATA port 1 and started the VM in VirtualBox. VM state was verified as running. Guest Windows setup and Microsoft EWDK license acceptance are pending.
- Verified the pinned sample ZIP checksum and attached it at SATA port 2 as read-only VirtualBox optical media. During inspection, the software-emulated guest progressed past TPM firmware initialization into DXE. The EWDK ISO is still absent and the guest OS installation remains unverified.
- The original DVD boot reached Microsoft's key prompt and timed out. The guest disk was still empty. Extracted Microsoft's `efisys_noprompt.bin` from the verified Windows ISO and attached `WindowsLabSetup.viso`, a read-only VirtualBox image that imports that ISO with the no-prompt EFI entry. Restarted the empty guest. Windows Setup has yet to be observed.
- Added an opt-in two-tone WASAPI cable smoke to BufferChecks. Its analyzer passes isolated PCM16 and float32 and rejects swapped channels, missing post-stop capture, and stale audio. The endpoint smoke stays pending until the guest prototype is installed.
- The user reported loss of keyboard and mouse control during lab setup. Confirmed the guest disk was still uninitialized and powered off only the lab VM. VirtualBox reported `poweroff`. Confirm host input with the user before resuming work in the guest.
- The user confirmed host input returned and approved the Microsoft Enterprise WDK license and lab input changes. Verified per-user automatic keyboard capture off, lab mouse capture disabled, USB tablet pointing and headless default with the VM powered off.
- Downloaded and mounted EWDK 28000.3231 read-only, verified its Microsoft-signed x64 MSBuild, and attached it to guest SATA port 3. Built the pinned, unmodified Microsoft Simple Audio Sample in x64 Debug on the host with driver signing and catalog generation off. The lab VM is still powered off. Guest Windows setup and live driver testing remain pending.

- Added the reproducible WaveRT lab cable patch and a native queue check. One event-driven 48 kHz stereo PCM16 render pin feeds one capture pin. Transport is preallocated per adapter and discards stale data on stream changes. The sample's synthetic capture and disk writes were removed.
- Verified the patch against the pinned upstream Git index. EWDK 28000.3231 compiled x64 Debug with signing and catalog generation disabled. The queue checks and existing signal analyzer passed. Guest loading, live transport and latency are still pending.

- Published the verifier self-contained for Windows x64 and ran its analyzer. Saved the headless guest while it was in virtual TPM firmware. Live testing is blocked on a bootable isolated Windows guest.

- Resumed the lab headlessly. It passed TPM initialization and reached UEFI boot selection. The no-prompt optical wrapper failed with UEFI “No mapping.” Reattached the original verified Microsoft ISO to SATA port 1.
- WDK InfVerif passed in Windows Driver mode. Inf2Cat generated the Windows 11 x64 catalog with zero errors and warnings. The catalog and driver remain unsigned. The read-only AudioStudioGuestTest.viso stages that package and the self-contained verifier.

- Booted the original Windows ISO from the headless UEFI Boot Manager and answered the DVD prompt. VirtualBox recorded 632 MB read from the DVD. Saved the VM at the splash screen. Windows Setup remains unobserved. See artifacts/audio-studio-cable-prototype/guest-direct.log.

- Found Windows Hypervisor Platform disabled even though Virtual Machine Platform and the host hypervisor were active. Enabled HypervisorPlatform from elevated PowerShell with NoRestart. Windows reported RestartNeeded=True. After reboot, retry the native backend with a clean probe before changing the saved lab.

- Deferred the host restart while the PC is in use. Added and packaged read-only lab endpoint identification for use after the guest driver is installed.

- After the host reboot, the native hypervisor backend started successfully. The accelerated headless guest BreadClip WHP Post Restart booted Microsoft Windows 11 Setup and is saved at the product-key screen. The previous software-emulated VM stays saved. Windows guest licensing, guest installation and live audio testing remain pending.

- Microsoft documents a 90-day Windows 11 Enterprise evaluation with registration and no product key. Evaluation registration or a separately licensed guest is needed to continue from the retail product-key screen.

- The accelerated guest reached an audit-mode desktop after switching to VBoxSVGA with 128 MB VRAM. Took the clean powered-off snapshot before changing driver policy. Microsoft activated the 90-day evaluation through temporary NAT. Disconnected guest networking and enabled guest-only test signing. No host security policy changed.

- Implemented bounded cyclic WaveRT buffer support alongside the notification path. The test-signed revision passed three shared render initialization probes and two live playback/capture passes in the Windows guest.
