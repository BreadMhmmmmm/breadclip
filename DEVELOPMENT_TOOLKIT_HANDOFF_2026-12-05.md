# Bread Clip Development Toolkit Handoff

**Date:** 2026-12-05 (Pacific/Auckland)  
**Project:** `C:\Users\ashas\Downloads\InstantReplay.Poc`  
**Purpose:** Handoff of the professional design and development toolkit setup and the initial validation completed today.

## Status

The project-scoped toolkit and its documentation are in place. The production app dependencies were not changed. The Release build and the existing `BufferChecks` suite passed. Initial live-app validation is partial: navigation was checked through the actual running app on the second monitor, but visual captures, preference-changing checks and live performance profiling were not completed.

The remaining checks are deferred because Bread Clip was already running with the user's profile and active replay recording while the user was gaming. The app's single-instance lock prevented a second isolated-profile instance. Do not close the active app or disable recording to work around this; that may discard unsaved replay history.

## Work completed

### Skills and Codex configuration

- Verified the Agent Skills CLI with `npx skills@latest --help` and `npx skills@latest list`.
- Installed the requested design and motion skills project-locally under `.agents/skills/`, pinned in `skills-lock.json`:
  - `emilkowalski/skills` at `f2a50de0df80919bea4a498af1c7d2b38bce5ebf`: `animate`, `apple-design`, `animation-performance`, `ask-emil`, `break-ui`, `choreograph`, `emil-design-eng`, `fix-layout-shift`, `gestures`, `improve-animations`, `learn-taste`, and `review-animations`.
  - `pbakaus/impeccable` at `c709980c8075c30e8b70c964dc52f85d98ba9198` (v4.13.1).
  - `nextlevelbuilder/ui-ux-pro-max-skill` at `6bebbb93e759b849b259e86804f1b281aacd3ddc`.
- Added the project-specific `.agents/skills/breadclip-quality-gate/SKILL.md`. It routes tasks to the existing Bread Clip rules and proportionate test tiers; it does not copy third-party skill content.
- Confirmed the existing `breadclip-design-system`, `breadclip-performance`, and `breadclip-quality-assurance` skills remain in place. Kept the older `frontend-design` skill but marked it optional for native-app work.
- Confirmed the globally installed Codex `screenshot` and `playwright-interactive` skills exist at `C:\Users\ashas\.codex\skills\`. Playwright remains appropriate for the separate React website, not the native app.
- The final Skills CLI listing showed project skills available to Codex. It also flagged the local `impeccable` and `ui-ux-pro-max` copies as differing from their lock hashes. They were preserved, not overwritten. Review these diffs before any future reinstall/update.
- The CLI reported a medium Snyk warning for `emil-design-eng` about third-party content exposure. It is Markdown-only, with no scripts or package dependencies; treat external examples as untrusted evidence and keep `AGENTS.md` authoritative.
- Impeccable's verified engine ran. Its telemetry is disabled in user config and automatic hooks remain off.

### Design, project guidance and profiling tools

- Added `DESIGN.md` with Bread Clip's current identity, palette, typography, component patterns, motion tokens, accessibility rules, DPI/responsive requirements, and external reference principles. Existing Home and Clips designs remain authoritative.
- Updated `AGENTS.md` with selective skill routing, the quality gate, native-app automation guidance, and rules for keeping profiling and testing tools outside production dependencies.
- Added `DEVELOPMENT_TOOLKIT.md` with tool versions, installation inventory, verification evidence and limitations.
- Installed portable CapFrameX 1.9.2.4 under `tools/profiling/CapFrameX-1.9.2`. The official archive hash matched (`0c3374d382abb359439f8898bdaaa1c4e6a7cc0fdd936022c0ead0ca213bda08`); CapFrameX and bundled CX-PresentMon signatures verified. `portable.json` keeps configuration and output local. `run-capframex.cmd` uses the project's .NET runtime without changing system `PATH`.
- Reused Bread Clip's signed PresentMon 2.6.0 helper. Its CLI help ran; no duplicate standalone copy was retained.
- Verified Windows Performance Recorder is present and `wpr -profiles` lists CPU, GPU, disk, memory, audio and .NET profiles. No trace was started.
- Did not install WPA: it requires the Windows ADK Performance Toolkit component and administrator approval. Did not install FlaUI, desktop Playwright packages, Figma or Rive. No paid account was created. Mobbin MCP access was unavailable on the connected plan; no subscription or retry was made.

### Environment recorded

- Native application: WinForms/WPF interop, .NET 10 for Windows, PerMonitorV2 DPI.
- Separate website: React 19 and Vite 6.
- Node 26.1.0, npm 11.13.0, Git 2.56.0, Python 3.12.4, project-local .NET SDK 10.0.403 and runtime 10.0.14.
- Existing testing uses the `.NET Verification` project and `BufferChecks`; no test framework or production dependency was added.

## Verification evidence

### Passed

- `dotnet build InstantReplay.sln -c Release`: passed, 0 warnings and 0 errors in the toolkit setup run.
- `BufferChecks.dll`: **96/96 checks passed**.
- `scaling-core`: passed (exit code 0).
- `npx skills@latest list`: passed; Codex-visible project skills were listed.
- PresentMon 2.6.0 CLI help and Intel Authenticode signature: passed.
- CapFrameX official release SHA-256 and Authenticode checks: passed.
- UI UX Pro Max local WPF search: passed; returned native keyboard/accessibility guidance.
- Earlier audit evidence already recorded in `HANDOFF.md` also includes `navigation-routes` passing 13 Home/Clips/Settings/Customisation route legs, 96/96 regression checks, and prior responsiveness/idle profiles. Those historical measurements are not new measurements from today's live-app check.

### Live application check today

- The app was initially on the primary `\\.\DISPLAY2` 2560×1440 monitor. The user moved it to secondary `\\.\DISPLAY1` 1080×1920 and asked for control only on that display. The location was verified before UI input.
- UI Automation navigated the running app through Home, Clips, Settings and Customisation. Settings subsections Audio, Storage, and App & keys, plus the Customisation Home layout page, also loaded. The app was returned to Home.
- No clip was opened. No replay was saved, no settings/theme/layout preferences were changed, and the active recording state was left on. Bread Clip's status continued to report 60 FPS, Balanced; the game's window was not targeted.
- The active window was using the normal user profile and contained saved clips. A second isolated-profile run could not start because the running app held its single-instance mutex.
- The screenshot helper and the CUA screenshot view included an unrelated media overlay over the app. The attempted screenshot `artifacts/toolkit-validation/settings-secondary-1080x1920.png` was deleted. No clean screenshot was retained; do not cite that path as evidence.

### Not completed

- Clean screenshots of Home, Clips, Settings and Customisation.
- Theme switching, dropdown interaction, sidebar expansion/collapse, widget rearrangement, video-preview resizing and window resizing.
- PresentMon capture, live CPU/GPU/memory sampling, WPR trace, and a CapFrameX with/without-game comparison.
- Full isolated-profile smoke run. These remain unverified, not failed.

## Current app state and safety notes

- At the last check, Bread Clip was on Home on secondary `\\.\DISPLAY1` (1080×1920). The user moved it; Codex did not move it.
- The capture target reported by Bread Clip was still primary `\\.\DISPLAY2` (2560×1440), at 60 FPS, Balanced. Window placement and capture target are separate settings.
- The user was gaming on the primary monitor. Do not send clicks or keys to the primary display. Keep all Bread Clip UI input on the secondary display.
- Do not click Recording On/Off, Save Clip, reset controls, change themes, or rearrange widgets in the user's profile. Recording settings and replay history can be consequential.
- The source worktree already contained many unrelated application and asset modifications. The toolkit task did not edit C# application code, the website, or the protected `C:\Users\ashas\Downloads\InstantReplay-Portable-20261026\` tree. Do not revert unrelated work.

## Next steps for the receiving agent

1. Read `HANDOFF.md`, `AGENTS.md`, `DEVELOPMENT_TOOLKIT.md`, and this file. Select only the relevant skills from `.agents/skills/breadclip-quality-gate/SKILL.md`.
2. Before any computer interaction, re-check Bread Clip's actual window monitor. If the app is not on the secondary display, stop before sending input.
3. Wait until the user is no longer relying on the active recording/replay buffer. Do not close the current app to free the mutex without the user's confirmation that the unsaved replay history can be lost.
4. Inspect the single-instance mutex and supported data-directory options. If safe, create a genuinely isolated test profile and synthetic clips; never use or expose personal clip contents for screenshots.
5. Resolve the screenshot overlay issue without interacting with unrelated windows. Capture app-only screenshots to `artifacts/toolkit-validation/` and visually inspect each saved file before accepting it.
6. In the isolated profile, run read-only navigation first, then exercise dropdowns, theme changes with restoration, sidebar motion, Home layout rearrangement with restoration, window resizing, and synthetic preview resizing. Record exact pass/fail/skip results.
7. Only when gameplay is not at risk, capture process-specific PresentMon frame intervals and resource samples. Use CapFrameX only for a repeatable game scenario. WPA remains optional and requires administrator installation.
8. Update `DEVELOPMENT_TOOLKIT.md` and the Change log/Outstanding tasks in `HANDOFF.md` with exact commands, screenshot paths, metrics, and remaining limitations.

## Key files

- `HANDOFF.md` — project source of truth and change log.
- `AGENTS.md` — persistent development instructions.
- `DESIGN.md` — Bread Clip visual and motion system.
- `DEVELOPMENT_TOOLKIT.md` — inventory and verification report.
- `.agents/skills/breadclip-quality-gate/SKILL.md` — tiered QA router.
- `skills-lock.json` — pinned upstream skill revisions.
- `tools/profiling/README.md` — PresentMon, CapFrameX and WPR/WPA guidance.
- `tools/profiling/CapFrameX-1.9.2/` — portable CapFrameX installation and local data.

