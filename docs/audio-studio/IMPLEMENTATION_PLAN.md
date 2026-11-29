# Milestones and exit criteria

| Phase | Deliverable | Exit criteria |
| --- | --- | --- |
| 1. Audit | Source checkpoint, parity, architecture, measured baselines, dependency and driver review | Build and reference measurements recorded with gaps visible. |
| 2. Infrastructure | Endpoint/session discovery, one guest virtual cable, native real-time engine, basic level/mute, notification and recovery | A separate client receives tagged PCM from a render-to-capture pair. Prove isolation, silence after disconnect, uninstallation and defaults unchanged. Extend to actual playback buses only after this gate. |
| 3. DSP | Smoothing, EQ, original presets, ChatMix, mic and chat processing, suppression and spatial feasibility | Deterministic impulse/sweep, threshold, failure, stability and latency checks. Test effects against bypass under a matched workload. |
| 4. Routing | App assignment workflow, device fallback and distinct personal/stream mixes | Validate real application routes, OBS capture, per-bus isolation, and approved fallback without leaking private audio. |
| 5. Replay | Replay Mix and named tracks, processed/raw selection, Gaming Mode and health | Verify session continues under mode switches, independent track content and valid A/V timing. Test legacy clips and recordings. |
| 6. Interface | Themed pages, onboarding, controls, navigation and resize | Native automation, real control actions, keyboard, high contrast, reduced motion, screenshots, compact/1080p/1440p/ultrawide and DPI. |
| 7. Production | Signed deployment, recovery, security, compatibility and measured performance | Installer rollback, Secure Boot/HVCI, hardware matrix, soak, staged update/rollback, explicit release approval. |

Discovery and an isolated driver experiment are independent. Wiring or advertising system-wide controls is gated on proof of the driver and core engine. Keep all work on feature/audio-studio until acceptance.
