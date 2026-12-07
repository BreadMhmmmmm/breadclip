# Redesign concepts

Nothing here has been built into the app. These are working browser prototypes using Bread Clip's colours, font and Windows icons. Saving, importing, sharing and caption generation are placeholders. Native rendering, motion and performance still need testing after a concept is chosen.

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

## Settings
Not started.

## Customisation
Not started.
