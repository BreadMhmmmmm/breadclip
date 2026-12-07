# Bread Clip — Signature Splash Animation Handoff

Date: 2026-11-30  
Scope: Replaced the internal toaster/popping-bread splash animation in `LaunchSplash` with the resolution-independent **Signature Reveal** vector animation and custom startup sound cues while preserving the splash window container, bounds, corner radii, frosted backdrop, progressive UI reveal, and startup lifecycle.

> **Codex coordination note:** Left `HANDOFF.md`, `Core\Audio\*`, `docs\audio-studio\*`, `Verification\AudioStudio*`, `Verification\Program.cs`, and `InstantReplay-Portable-20261026\InstantReplay-win-x64*` untouched to avoid colliding with concurrent `feature/audio-studio` work.

## 1. Modified & Added Source Files

- [SignatureLogoVector.cs](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/Tray/SignatureLogoVector.cs) (new)
  - Independent resolution-independent vector geometry (`WordmarkPath`: `5547` points, `9` outer contours + `4` inner bowl cutouts; `ClipPath`: `1236` points) extracted from the approved lowercase `bread` + bread-clip reference layout.
  - Exposes layout anchor coordinates (`ClipStartX = 0`, `ClipEndX = 467.0`, `ClipTop = 5.7`, `WordmarkRight`) for synchronized clip-to-wordmark reveal.
- [SplashTimeline.cs](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/Tray/SplashTimeline.cs)
  - Replaces toaster keyframes with `SplashPhase` (`Intro`, `Slide`, `Lock`, `Hold`, `Reveal`) and `SplashCue` (`Intro`, `Swoosh`, `Lock`, `Reveal`) over `RevealTime = 2.20` seconds:
    - `0.00–0.30s` (`Intro`): clip fade-in (`0 -> 1` over `240 ms`) and scale-in (`0.90 -> 1.00` over `260 ms`) at left origin (`ClipStartX`).
    - `0.30–1.10s` (`Slide`): smooth left-to-right sweep to `ClipEndX`, continuously uncovering `bread` behind the moving clip via `RevealMaskRight`. Once past `SlideEnd` / `WordmarkRight + 3`, `RevealMaskRight` returns `null` so no residual clip edge ever bisects lowercase `d`.
    - `1.10–1.35s` (`Lock`): micro-overshoot settle (`<= 1.4` logo units, zero bounce) locking into final composition.
    - `1.35–2.20s+` (`Hold`): static hold (pixel-identical through slow initialization past `2.20s`; no breathing, pulsing, or looping).
  - Preserved `ExpansionDuration = 0.45`, `RevealStart = 0.08`, `RevealDuration = 0.75`, and `Expansion(double t)`.
- [LaunchArtwork.cs](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/Tray/LaunchArtwork.cs)
  - Replaces bitmap atlas sprite compositing with anti-aliased vector rendering in `Draw` / `DrawContent`.
  - Paints `WordmarkPath` in `WindowTheme.Text` and `ClipPath` in theme accent (`WindowTheme.Accent` with `>= 2.2` contrast fallback to `AccentSelected` / `Text`).
  - Adds subtle clip-only motion trail echoes when `ClipVelocity > 0.12f`; no glows, gradients, or strokes added to the wordmark.
- [SplashAudio.cs](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/Tray/SplashAudio.cs) & `Tray\Assets\Splash\`
  - Replaced legacy toaster/brush cues with three original 48 kHz, 16-bit PCM stereo WAV assets embedded via `Assets\Splash\*.wav`:
    - `signature-intro.wav` (`61,484` bytes, `0.32s`, triggered at `0.00s`)
    - `signature-swoosh.wav` (`165,164` bytes, `0.86s`, L->R stereo sweep triggered at `0.28s`)
    - `signature-lock.wav` (`69,164` bytes, `0.36s`, precision mechanical detent triggered at `1.10s`)
  - Removed the `SplashCue.Reveal` chime mapping; respects muted startup (`SaveSound = false`, `OutputOpened = false`, `CueCount = 0`).
- [LaunchSplash.cs](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/Tray/LaunchSplash.cs) & [CustomisationPage.Studio.cs](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/Tray/CustomisationPage.Studio.cs)
  - Updated `IntroMilliseconds = 2200` and removed `_audio.Trigger(SplashCue.Reveal)`. Preserved window sizing, backdrop, positioning, Progressive Reveal transition, `CompleteImmediately`, `Abort`, and `Finish`.
  - Updated Customisation Studio button label to `"Preview splash"` and passed `_context.Appearance` into preview launches.
- [PixelWelcomeChecks.cs](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/Verification/PixelWelcomeChecks.cs) & [SplashRedesignChecks.cs](file:///C:/Users/ashas/Downloads/InstantReplay.Poc/Verification/SplashRedesignChecks.cs)
  - Updated assertions for the 3 Signature Reveal WAV cues, vector `LaunchArtwork` rendering, and 2.20s timeline phases.

## 2. Obsolete Legacy Assets Removed

Confirmed zero remaining code or test references across `Tray\`, `Core\`, and `Verification\` before removing:
- `Tray\SplashPixelTitle.cs`
- `Tray\Assets\Splash\toaster.png`
- `Tray\Assets\Splash\bread-intro.png`
- `Tray\Assets\Splash\lever.png`
- `Tray\Assets\Splash\heating.wav`
- `Tray\Assets\Splash\pop.wav`
- `Tray\Assets\Splash\launch.wav`
- `Tray\Assets\Splash\steam.wav`
- `Tray\Assets\Splash\brush-a.wav`
- `Tray\Assets\Splash\brush-b.wav`
- `Tray\Assets\Splash\reveal.wav`

## 3. Verification & Startup Performance Results

All post-cleanup builds used isolated output `.\artifacts\splash-verify-bin`:
- Build (`tools\dotnet10\dotnet.exe build .\Verification\BufferChecks.csproj -c Release -o .\artifacts\splash-verify-bin --disable-build-servers -m:1 -p:UseSharedCompilation=false -nodeReuse:false`): **0 errors**, 70 pre-existing warnings.
- `BufferChecks.dll splash-cold` (post-cleanup): **PASS** (`exit 0`)
  - `firstPixel`: `153.92 ms` (vs `385.02 ms` in `gameplay-validation\20261110-150-splash\cold-final\cold.json` and `246.54 ms` in `gameplay-validation\20261110-155-widgets\packaged-cold\cold.json`)
  - `mainVisible`: `8401.83 ms` (vs `11713.45 ms` / `8313.57 ms`)
  - Frame pacing (`1607` frames): `median = 4.75 ms`, `p95 = 5.68 ms`, `max = 32.39 ms`, `over33 = 0` (vs `median = 8.39 ms / p95 = 16.42 ms` in `150-splash`, `median = 8.06 ms / p95 = 11.06 ms` in `155-widgets`)
  - Intro stalls (`Revealing: false`): **0** (all `24` intervals `> 16.7 ms` occurred solely during the untouched `Revealing: true` main-window expansion transition).
- `BufferChecks.dll library-preview ... splash-redesign`:
  - `normal` (`1500x950`, audio ON): **PASS** (`561` frames, `median = 4.78 ms`, `p95 = 9.30 ms`, `over33 = 0`, `stalls = []`, `cues = 3`, `output = true`).
  - `muted-wide` (wide, audio OFF): **PASS** (`544` frames, `median = 4.81 ms`, `p95 = 10.18 ms`, `over33 = 0`, `stalls = []`, `cues = 0`, `output = false`).
  - `maximized`: splash intro (`0..2.20s`) ran at `all.median = 4.80 ms`, `all.p95 = 12.78 ms`, `over33 = 0` (`1` intro frame at `20.32 ms`), then failed `SplashRedesignChecks` line 58 (`"Reveal pacing missed the 60 Hz budget materially"`) with `reveal.p95 = 29.52 ms` during the untouched post-`2.20s` fullscreen maximized `RecorderWindow` reveal.
- `SplashProofRunner` (post-cleanup): **PASS** (`exit 0`)
  - Verified `PixelWelcomeChecks.PetArtwork`, `PixelWelcomeChecks.Timing`, `SplashAudio` enabled (`CueCount = 3`) & muted (`OutputOpened = false, CueCount = 0`), and pixel-identical static hold across `1.35s`, `2.20s`, and `5.00s`.
  - Render timings: `Preload() = 0.0045 ms`; `800x540` (100% DPI) `mean = 1.28 ms` (`p95 = 1.97 ms`); `1600x1080` (200% DPI) `mean = 4.04 ms` (`p95 = 6.34 ms`).
- Proof media inspected visually: keyframes (`phase-0000ms.png` to `phase-2200ms.png`), multi-theme & multi-DPI static PNGs (`Daylight`, `Night toast`, `Breadify`, `Blurple`, `OLED`, `Matcha` at 100%/150%/200%), `zoom-d-daylight.png`, and `signature-reveal-proof.mp4` (`800x540`, `60 fps`, synchronized AAC audio).
