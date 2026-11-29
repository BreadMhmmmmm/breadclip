# AGENTS.md – Bread Clip (source root)

Instructions for any coding agent (OpenAI Codex, Google Antigravity, others).

1. Read [HANDOFF.md](HANDOFF.md) first. It holds architecture, feature inventory, performance rules, known issues, tasks and decisions. It is the single source of truth.
2. This folder is the **source root**. Compiled/portable builds live in `C:\Users\ashas\Downloads\InstantReplay-Portable-20261026\InstantReplay-win-x64*` (never edit or delete them; the updater owns the rollback folders).
3. Preserve all features, design, animations, recording capability and performance. Low CPU, RAM and GPU use is the top priority. Measure before and after any change to capture, encoding, audio or UI timers.
4. Do not add always-running work, dependencies or telemetry without recording the reason in HANDOFF.md.
5. Do not change the settings schema or clip sidecar format in a way that breaks existing user data.
6. After any major change, outstanding-task change or important decision, update the Change log and Outstanding tasks in HANDOFF.md before finishing.
7. Run the verification suite (see HANDOFF.md section 7) before declaring work done.
8. **Design & Engineering Skills (`.agents/skills/`):** Shared between Google Antigravity and OpenAI Codex. Load **only** the skills relevant to the current task to avoid token bloat:
   - **Authoritative Bread Clip skills (always take precedence over third-party skills):**
     - `breadclip-design-system` — load for any UI, layout, theme, mascot, typography, spacing, border, or motion work.
     - `breadclip-performance` — load for any capture, encoding, audio, buffer, timer, scroll, or rendering work.
     - `breadclip-quality-assurance` — load before finishing UI changes, shipping builds, or running visual/DPI/accessibility/hardware audits.
   - **Vetted third-party reference skills (pure Markdown only; translate principles to native WinForms/WPF and ignore web/CSS/React/Mica snippets or canned greetings):**
     - `apple-design`, `emil-design-eng`, `animation-performance`, `frontend-design`, `impeccable`, `ui-ux-pro-max`.
