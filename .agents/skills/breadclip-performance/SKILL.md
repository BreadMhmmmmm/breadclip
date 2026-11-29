---
name: breadclip-performance
description: Bread Clip's performance engineering contract for low CPU, GPU, VRAM, and RAM usage while preserving smooth animations during active gameplay. Load for any change to capture, encoding, audio, buffers, timers, scrolling, rendering, or background work.
---

# Bread Clip Performance Engineering

Low CPU, RAM, and GPU overhead is Bread Clip's **#1 priority**. Load alongside `animation-performance` when diagnosing UI jank; **this skill is authoritative** for all Windows desktop, capture, encoding, and measurement rules.

## 1. Non-Negotiable Architecture Rules

1. **GPU-resident capture & hardware encode:** Keep WGC frames on the GPU (`WgcDisplayCapture` → D3D11 → `NvencH264Session` / `MediaFoundationSinkWriterEncoder`). Never add per-frame CPU readback or silent software-encoding fallback.
2. **Preserve pipeline bounds:**
   - WGC frame pool: `FramePoolBufferCount(fps)` = `4` at ≤60 FPS, `5` at >60 FPS (headroom above 3 pinned pipeline frames without excess VRAM).
   - Capture channel ≤3 frames, encoder sample pool ≤8, unfinished segment encoders ≤2, NVENC session pool ≤2 per monitor (`NvencSessionPool`), full native drain on stop.
   - Bounded UI caches: `ClipGallery` thumbnail cache (48 in-memory + bounded disk cache), bounded metric history.
3. **Zero idle work:**
   - Hidden or minimized windows MUST stop all animation clocks, shimmer timers, hover previews, and dashboard metric sampling (`UiFrameClock` unsubscribes when callbacks drain and releases `timeBeginPeriod(1)`).
   - Visible unfocused windows may run smooth decorative/shimmer clocks (~30–40 FPS, `25–30 ms`), never tight spin loops.
   - Never add always-running timers, background polling, services, or network telemetry without documenting justification in `HANDOFF.md`.
4. **Opt-in heavy features:** AI captions (`Captions/worker.py`, below-normal priority, 2 CPU threads), Discord compression, export, and reels run only on explicit user action, remain cancellable, and leave zero idle processes.

## 2. Smooth UI Under Active Game Load

- **One coalesced clock:** Drive UI animations through `UiFrameClock.Current` rather than spawning per-control `System.Windows.Forms.Timer` loops.
- **Avoid expensive GDI+ / WPF pitfalls:**
  - Never force synchronous `Control.Update()` inside scroll/animation ticks when `Invalidate(dirtyRect)` suffices (avoids blocking frame callbacks during heavy GPU contention).
  - Invalidate minimal dirty rectangles (e.g., playhead column, hovered card, active border) instead of full-window repaints.
  - Reuse fonts, pens, brushes, and cached card rasters (`ClipGallery` opaque card cache avoids display-surface readback under uncapped games).
  - Avoid per-frame full-surface blur or translucent layered redraws.

## 3. Measurement-First Workflow

Never claim a performance improvement without before/after numbers recorded in `HANDOFF.md`:
- **Reference baselines** (`docs/PRODUCTION_READINESS_AUDIT.md`, Ryzen 7 7800X3D / RTX 4070 Ti):
  - Hidden tray idle: `~0.8–1.4%` of 1 logical core, `~58–60 MiB` working set, `~14–15 MiB` private memory.
  - 30 s recording: `~2.3–2.5%` core, `~131 MiB` private memory.
  - Replay saving: `~10–12%` core, `~190 MiB` private memory.
- **Required metrics for capture/encode/audio/UI-timer changes:** CPU % of one core, working set, private bytes, dropped frames (`rateDrops`, `queueDrops`, `segmentBoundaryDrops`), average/max sink submission time, and UI paint/scroll p95/p99 intervals.
- **Tools:** `Verification\BufferChecks.csproj` (`capture-high-refresh-profile`, `high-refresh-probe`, `UiResponsivenessProfile`), `PresentMon-2.6.0-x64.exe` (when ETW access is available), and `recorder.jsonl` structured timings.
