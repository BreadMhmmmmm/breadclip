# Compatibility audit handoff

Source is `C:\Users\ashas\Downloads\InstantReplay.Poc`. Keep tests in disposable profiles and write evidence under `artifacts/hardware-audit`. The user must review the results before release.

- [x] Trace adapter selection, H.264 paths, platform gate and onboarding probe.
- [x] Harden Media Foundation transform discovery and add nine synthetic hardware policy cases.
- [x] Release build and 92 default checks passed. Local self-contained probe, distribution smoke, generated 60 FPS capture, encoder/capture/storage/export failure smokes, and WASAPI loopback passed. Baseline/final idle and evidence limitations are in PERFORMANCE_BENCHMARKS.md.
- [ ] Verify AMD and Intel Media Foundation routes on representative physical hardware, including hybrid adapter routing.
- [ ] Verify clean-machine install/update and rollback, low-memory and HDD pressure, extended recording, device unplug, sleep/resume and gameplay frame time.

Commands and sharing boundaries are in `COMPATIBILITY_TEST_GUIDE.md`. Physical results and synthetic results belong in separate columns in `HARDWARE_COMPATIBILITY.md`.
