# Performance report (2026-12-07)

Ryzen 7 7800X3D, RTX 4070 Ti, 32 GB, Windows 11; 2560x1440 and portrait 1080x1920 monitors at 100% scaling. Release builds run through the test host, not the packaged app. The user's own Bread Clip was running throughout, so whole-GPU figures include it.

## Original (`224da10`) against current, three runs each

Measured at `8141ef1`, before the first-window change. PC idle, runs alternated.

| Measure | Original | Current |
|---|---|---|
| Idle CPU, tray only (% of one core) | 2.4-3.0 | 2.2-2.5 |
| Idle private memory, median | 18.7-19.1 MB | 17.9-18.8 MB |
| Tray start to ready | 178-190 ms | 177-188 ms |
| Save about 12 s of replay (12 saves) | 54-148 ms | 51-128 ms |
| Animation callback interval, p95 / worst | 16.0-16.2 / 18.0 ms | 16.1-16.3 / 17.6 ms |
| Clip grid scroll interval, p95 / worst | 5.5-6.1 / 79 ms | 5.5-5.6 / 79 ms |

No meaningful difference. These are UI callbacks and paints, not frames presented on screen. The same profile also reports a gap of about 1 s on a low-priority Windows timer. Animation callbacks on the same thread stayed within 18 ms, so this is treated as timer starvation, not a freeze.

## First window

| | Original (2 runs) | Current (3 runs) |
|---|---|---|
| Window call returns | 1.90-1.93 s | 1.69-1.76 s |
| Longest stall afterwards | 5.67-5.81 s | 2.05-2.23 s |
| Reopen | 101-111 ms | 98-109 ms |

The stall is the editor being prepared in advance. It now lays its tool groups out once. Two seconds is still noticeable if the user clicks straight away; see `FINAL_RECOMMENDATIONS.md`.

## Long recording (`recording-soak`, one run)

1080p Balanced, 60 FPS, microphone off, one save a minute: 30 minutes hidden, 1 minute with the window open, 6 minutes switching pages (288 changes). All 37 saves succeeded; median 760 ms, worst 963 ms for 60 s of replay.

| Phase | CPU median (% of one core) | Private memory, start to end | GDI objects |
|---|---|---|---|
| Idle, hidden | 1.4 | 24 to 27 MB | 14 |
| Recording, hidden (30 min) | 5.9 | 227 to 286 MB | 14 to 18 |
| Recording, window open | 8.3 | 453 to 466 MB | 235 to 239 |
| Recording, switching pages | 40.8 | 688 to 759 MB | 387 to 410 |
| Idle, window open | 1.9 | 706 to 657 MB | 414 |
| Idle, hidden again | 1.6 | 407 to 344 MB | 282 |

- Most of the recording growth came in the first few minutes, then about 25 MB over the next 25. That is not proof of no leak; a run of two hours or more is needed.
- Memory while switching pages is high. It fell after stopping and hiding, but not to the starting level because the window is kept for fast reopening.
- Whole-GPU medians: 5% idle, 10% recording; encoder 1% and 6%; memory about 5.0 and 5.4 GB.

## Capture

`capture-cadence-60-smoke`: 59.9 and 60.0 FPS on the two monitors with generated motion. 240 FPS delivering about 150-175 was an earlier finding (BC-024). With a source presenting about 238 a second, saved clips hold 235-237 FPS on both monitors. Not measured under a heavy game.

## Packaged start-up

0.346 package with the BC-055 fix, private profile, recording off, 4 runs, user's app closed:

- First window handle after a tray start: 282-542 ms. One run each before the fix: 275 ms (0.345) and 258 ms (0.346).
- Window visible after a second launch: 1,636-2,362 ms.
- Longest stall afterwards: 2,414-2,902 ms.

The normal launch with the splash screen was not timed, the last two figures were not compared with 0.345, and 0.347 was not timed.

0.347 against 0.348, alternating, 3 runs each, private profile, recording off, window opened by the same message a second launch sends:

| | 0.347 | 0.348 |
|---|---|---|
| Window visible | 1,149-1,158 ms | 1,133-1,160 ms |
| Longest stall afterwards | 1,228-1,340 ms | 420-431 ms |

The machine was quieter than in the 0.346 runs, so compare only within this table.

## Editing pane (0.349, development build, 1440p60 clip, 240 Hz)

First movement is typically 30-60 ms after a press (75-120 ms on the first open), with a median frame of 4.2 ms. The longest gaps, about 60-150 ms, are at the hand-over once the pane is at rest. The share sheet starts moving about 200-250 ms after a press. A 5-minute 720p60 clip with one-frame effects exported in 30.2 s.

## Not measured

- Start-up of the 0.349 package.

Game FPS with recording off/idle/on/saving, presented frames, input latency, playback drops, disk throughput, sessions over 30 minutes, and other hardware.
