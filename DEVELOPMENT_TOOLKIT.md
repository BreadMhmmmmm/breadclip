# Bread Clip Development Toolkit

Status date: 2026-12-05. The toolkit is isolated from production dependencies.
See [the detailed setup handoff](DEVELOPMENT_TOOLKIT_HANDOFF_2026-12-05.md) for today's work, evidence, current app state and follow-up steps.

## Environment

- Main app: native WinForms/WPF interop, .NET 10 Windows, PerMonitorV2 DPI.
- Separate marketing site: React 19 and Vite 6.
- Toolchain: Node 26.1.0, npm 11.13.0, Git 2.56.0, Python 3.12.4,
  project-local .NET SDK 10.0.403 and runtimes 10.0.14.
- Tests: existing Verification project and BufferChecks harness, with targeted
  navigation, scaling, media, animation and performance checks. No new test
  framework was added.

## Installed and verified skills

The Skills CLI was checked with npx skills@latest --help and list. The upstream
Emil collection currently publishes 21 skills; the 12 requested design and
motion skills below are pinned to commit f2a50de0df80919bea4a498af1c7d2b38bce5ebf.
Their files are project-local under .agents/skills and have no external runtime
dependencies.

| Skill | Purpose | Source and revision | Location and verification |
| --- | --- | --- | --- |
| animate | Motion decisions and implementation | emilkowalski/skills, f2a50de | .agents/skills/animate; SKILL.md and lock entry verified |
| apple-design | Apple-inspired interaction principles | emilkowalski/skills, f2a50de | .agents/skills/apple-design; upstream hash matched and lock entry verified |
| animation-performance | Web frame-budget guidance | emilkowalski/skills, f2a50de | .agents/skills/animation-performance; upstream hash matched and lock entry verified |
| ask-emil | Route to an appropriate Emil skill | emilkowalski/skills, f2a50de | .agents/skills/ask-emil; SKILL.md and lock entry verified |
| break-ui | Check worst-case content behavior | emilkowalski/skills, f2a50de | .agents/skills/break-ui; SKILL.md and lock entry verified |
| choreograph | Coordinate related motion | emilkowalski/skills, f2a50de | .agents/skills/choreograph; SKILL.md and lock entry verified |
| emil-design-eng | General UI polish and interaction review | emilkowalski/skills, f2a50de | .agents/skills/emil-design-eng; upstream hash matched and lock entry verified |
| fix-layout-shift | Diagnose shifting layout | emilkowalski/skills, f2a50de | .agents/skills/fix-layout-shift; SKILL.md and lock entry verified |
| gestures | Drag and direct manipulation | emilkowalski/skills, f2a50de | .agents/skills/gestures; SKILL.md and lock entry verified |
| improve-animations | Read-only motion audit | emilkowalski/skills, f2a50de | .agents/skills/improve-animations; SKILL.md and lock entry verified |
| learn-taste | Turn design feedback into project rules | emilkowalski/skills, f2a50de | .agents/skills/learn-taste; SKILL.md and lock entry verified |
| review-animations | Review motion quality | emilkowalski/skills, f2a50de | .agents/skills/review-animations; SKILL.md and lock entry verified |
| impeccable | Design critique and visual craft | pbakaus/impeccable, c709980c8075c30e8b70c964dc52f85d98ba9198, v4.13.1 | .agents/skills/impeccable; official launcher v0.1.35 verified against its SHA-256 manifest |
| ui-ux-pro-max | Search native and web design guidance | nextlevelbuilder/ui-ux-pro-max-skill, 6bebbb93e759b849b259e86804f1b281aacd3ddc | .agents/skills/ui-ux-pro-max; local Python WPF search passed |
| screenshot | Capture desktop and app windows | Preinstalled OpenAI Codex skill; no repository commit metadata | C:\Users\ashas\.codex\skills\screenshot; SKILL.md present; Windows capture handled by Computer Use |
| playwright-interactive | Persistent browser and Electron testing | Preinstalled OpenAI Codex skill; no repository commit metadata | C:\Users\ashas\.codex\skills\playwright-interactive; SKILL.md present; not used for native WPF |
| breadclip-quality-gate | Route proportionate design, functional, visual and performance checks | Bread Clip project skill, local | .agents/skills/breadclip-quality-gate; SKILL.md verified; no runtime dependencies |

The pre-existing breadclip-design-system, breadclip-performance and
breadclip-quality-assurance skills remain authoritative and unchanged. Their
project-owned copies have no upstream commit metadata. The pre-existing
frontend-design skill remains preserved; it is not selected by default because
its guidance overlaps Impeccable and is web-focused.

The Skills CLI reported one medium Snyk warning for emil-design-eng:
“Third-party content exposure detected (indirect prompt injection risk).”
The skill is Markdown-only with no scripts or package dependencies. External
examples are treated as evidence, and Bread Clip's AGENTS.md and design rules
remain authoritative.

Impeccable context ran using its checksum-verified engine. Its usage telemetry
is disabled in the user-level Impeccable config. Automatic Impeccable hooks
remain off; the project quality gate is manual and tiered.

## Applications and profiling

| Tool | Status and version | Verification and limits |
| --- | --- | --- |
| PresentMon | Existing 2.6.0 app helper | Signed by Intel; its CLI help ran. It remains the app's existing GameFrameObserver dependency and was not separately bundled or copied. |
| CapFrameX | Portable 1.9.2.4 at tools/profiling/CapFrameX-1.9.2 | Official GitHub v1.9.2 archive SHA-256 verified; main executable and CX-PresentMon signatures are valid. portable.json keeps data local; run-capframex.cmd uses the local .NET Desktop Runtime. No Vulkan layer or service registration. |
| Windows Performance Recorder | Windows 11 inbox tool | wpr -profiles lists CPU, GPU, disk, memory, audio and .NET profiles. An actual trace was not started. |
| Windows Performance Analyzer | Not installed | Requires Windows ADK Performance Toolkit and administrator approval; the current shell is not elevated. |
| Playwright package/browser | Not added to the desktop app | Playwright skill is available for the React website. The primary app is native; the existing Verification harness and Windows UI Automation are the compatible path. |
| FlaUI | Not added | Existing native verification plus Windows UI Automation cover this setup without another package. |
| Figma and Rive | Not installed | No local install was found. No account or subscription was created. |
| Mobbin MCP | Unavailable on the connected plan | The search returned “Mobbin MCP requires a paid plan.” No subscription was purchased and the search was not retried. |

CapFrameX requires the local .NET 10 Desktop Runtime and Visual C++ runtime;
both are present. Its release includes CX-PresentMon 2.6.1. The separate
PresentMon 2.6.1 download was not retained because Bread Clip already includes
signed PresentMon 2.6.0 for its frame observer.

## Project changes

- DESIGN.md defines Bread Clip's existing palette, typography, spacing, motion,
  accessibility, DPI and layout constraints without redesigning the app.
- AGENTS.md selects specialist skills by task and preserves the native app
  verification and performance workflow.
- .agents/skills/breadclip-quality-gate contains a tiered project QA router.
- skills-lock.json pins the official skill repositories and commits.
- tools/profiling contains portable CapFrameX and local launch/configuration
  documentation. No production application dependency changed.

## Initial validation

- Release solution build: passed, 0 warnings and 0 errors.
- PresentMon 2.6.0 CLI help: passed; Intel Authenticode signature valid.
- CapFrameX release archive: SHA-256 matched the official GitHub asset digest;
  main executable and bundled CX-PresentMon signatures valid.
- UI UX Pro Max local WPF search: passed and returned keyboard navigation,
  high-contrast and automation-name guidance.
- `npx skills@latest list`: passed; the project-local catalog exposes
  `breadclip-quality-gate` and the specialist skills to Codex. The CLI reports
  the local `impeccable` and `ui-ux-pro-max` copies differ from `skills-lock.json`;
  their project-specific adaptations were preserved rather than overwritten.
- Limited real-app smoke check: Windows confirmed the active Bread Clip window
  on secondary `\\.\DISPLAY1` (1080×1920). Native UI Automation navigation to
  Home, Clips, Settings and Customisation passed. No clip was opened and no
  settings, active recording state or saved preferences were changed. The
  existing single-instance process prevented a separate isolated-profile
  launch, so theme changes, layout edits, preview resizing and live performance
  sampling were skipped. The screenshot helper captured an unrelated media
  overlay over the app; that image was deleted and is not accepted as evidence.
  No clean app screenshot is available yet. Release build and 96/96
  BufferChecks were already passed as recorded above.

## Restart and future use

Project skills are under .agents/skills and listed by the Skills CLI. Start a
new Codex chat with InstantReplay.Poc as its project to refresh the session's
skill catalog and load breadclip-quality-gate. No Windows service or global
application restart is needed.

For each task, Codex reads AGENTS.md, selects breadclip-quality-gate and only
the specialist skills that apply, then reports the checks and evidence for the
change's tier. Use tools/profiling/README.md for profiling commands and setup.
