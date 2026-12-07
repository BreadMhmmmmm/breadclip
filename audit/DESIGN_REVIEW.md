# Design review (2026-12-07)

Home and Clips were the references. `DESIGN.md`, `WindowTheme`, `UiScale` and `MotionTokens` remain the source of truth.

| Area | Problem | Now |
|---|---|---|
| Editing pane | Three tabs, then cards inside cards; about one card visible at 1366x720 | Rail with nine tools and Export; one tool at a time, same place every time |
| Settings | Long sections with uneven spacing | Cards in one, two or three columns; one Apply bar for changes that need it |
| Customisation | Long page with the preview scrolling away | Six categories with the preview always in view |
| Replay controls | Seven items squeezed into one row in narrow windows | Four full cards with the actions in a row below; wide windows keep one row with a wider side column |
| Portrait monitor | Window wider than the screen, stretched Audio card, missing crop labels | Fits, normal card height, labels shown |

Before and after images are in `screenshots/`.

**Themes.** All 14 built-in themes were rendered on Home, Clips, Settings and Customisation at 1600x1000. Contact sheets of all four pages were inspected at reduced size with no broken surfaces seen. Body, secondary and muted text on panels, secondary text on the background, and button text on the accent are all at least 4.5:1. Other colour pairs were not measured.

**Motion.** Pane open, close and move were checked frame by frame. Rapid tool switching and pane toggling settle on the last request. With motion off, pages, the sidebar, editing tools and the pane reach their end state with no animation frames (`resilience`; forced in the test, not through Windows). A middle frame of the sidebar with the two-row Replay controls was inspected. Smaller animations were not reviewed one by one.

**Remaining.** Windows High Contrast, a real screen reader and real 125-200% scaling were not tested. No screen recordings were made.
