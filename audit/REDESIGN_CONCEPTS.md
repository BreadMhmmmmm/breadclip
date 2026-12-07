# Redesign concepts

**Outcome (2026-12-07):** the user chose editing pane B, Settings B and Customisation A. All three are now built into the app; see `CHANGELOG.md`. The rest of this file is the original comparison.

These are working browser prototypes using Bread Clip's colours, font and Windows icons. Saving, importing, sharing and caption generation are placeholders. Native rendering, motion and performance still need testing after a concept is chosen.

## Editing pane (choose one)

Open `concepts/editor/index.html?c=A`, `?c=B` or `?c=C`. Renders of every state are in `concepts/editor/renders`.

**Problems today:** tools are split across three tabs, then cards, then nested cards. At 1366x720 only about one card is visible. The file details footer permanently takes 76 px. Timeline effects and their settings feel like separate places.

**All three:** keep every current editing control, undo/redo/reset, moving the pane left or right, hiding it, and I/O and Ctrl+Z/Y. File details move to the header. Selecting a timeline range opens its settings. Each tool has at most one "advanced" section.

| | A: Contextual inspector | B: Tool rail | C: Refined accordion |
|---|---|---|---|
| Idea | Shows the clip, or whatever is selected | Fixed icon rail, one tool at a time | One list, one section open |
| Switch between tools | 2 clicks (back, then tool), or 1 from the timeline | 1 click | 1 click, may need scrolling |
| Tool area height at 1366x720 | 576 px | 412 px | 412 px |
| Scrolling while editing zoom at 1366x720 | None | None | 646 px of content in 412 px |
| Timeline width at 1366x720 | 974 px | 1288 px | 1288 px |
| Preview at 1366x720 | 786x442 | 786x442 | 786x442 |
| See all current values at once | Yes, on the Clip view | No, only a dot on edited tools | Yes |
| Change from today | Largest | Medium | Smallest |
| Main weakness | Timeline is 24% narrower; controls change place | Rail icons need learning, and lose labels in short windows | Long list moves as sections open |

Preview size is the same because window height limits it in every layout. Hiding the pane does not enlarge a 16:9 preview at these sizes.

**Recommendation: B.** Tools stay in one place, each is one click away, zoom editing needs no scrolling in a small window, and the timeline keeps its full width. Choose A if you mostly edit by clicking the timeline. Choose C for the least change.

Interaction checks: 45 of 45 passed for each concept at 1920x1032 and 1366x720 (`concepts/editor/render.py`). Sizes are in `measurements.json`.

## Settings and Customisation (choose one for each)

Open `concepts/preferences/index.html?c=A&p=settings`, changing `c` to A, B or C and `p` to `settings` or `custom`. Themes, indicator styles, palettes, fonts and pet images come from the app. Folder pickers, shortcut capture, sound playback, font changes, the Run pose, layout presets and dragging the indicator are placeholders.

**Problems today:** large tabs and cards hold few settings. Quality and frame rate use nine large tiles. Pages mix settings with long explanations. Customisation changes are often made out of sight of their preview, and there is only one reset for everything.

**All three:** keep every setting. Each setting is one row with its control on the right. Apply appears only when a capture or audio change is waiting. Each customisation group gets its own Reset, alongside Reset customisation.

| | A: Structured | B: Modular | C: Unified |
|---|---|---|---|
| Idea | Category list, one page at a time | All groups as cards on one page | Settings and Customisation merged, with search |
| Settings at 1366x720 | 4 short pages, no scrolling on the first | Everything on one page, 1 px over | One long page |
| Customisation at 1366x720 | 6 pages; preview always visible | 1492 px of content in 630 px; preview scrolls away | Part of the same long page; preview repeats |
| Main weakness | Settings looks empty on large screens | Customisation is crowded | About 4700 px long; changes app navigation |

**Recommendation: B for Settings, A for Customisation.** Settings is small enough to see all at once. Customisation is larger, and its preview needs to stay in view while you change things. They share the same rows and controls, so they still look related.

Checks: 73 (A and B) and 74 (C) passed at 1920x1032, 1366x720 and 960x1032 (`concepts/preferences/render.py`). They cover access to every setting, clipping, Apply, Discard, resets and search.
