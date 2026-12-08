# Handoff 33: a search box in the header

Brief 33, issue #263 · built against `fb4b89f`
Canvas: `Crateside Header Search.dc.html`, one turn. **1a** is Bar and Flush (Dashboard, Tools,
Settings) at 1300, 1000, 760 and 700, at rest, hovered, focused with *Recent*, and typing. **1b** is
Shade (Tracks) at 1300 and 1000, focused and typing, and 760 unchanged. **1c** is Pin (the song
page) at 1300, 1000, 760 and 700, the last two with the box clamped. **1d** is below 700px: the `⌕`
button at rest, hover and focus, and opened across the header in Bar, Shade and Pin. **1e** is the
reference: the box and the button, state by state, with their measurements.

The list under the box is `TrackSearchBox`'s, drawn from its CSS as built and not redesigned. The
covers, BPM figures, Camelot codes and the *staged* chip in the drawings are filler, not read from
the library.

**The rule:** the box lives in the brand cell, on the brand's line, at the same place on every page
that has a brand cell. It is small at rest and opens to the list's width when it is used. Nothing
in the header moves or grows, and nothing in it is coloured.

## 1. The box (1e)

| | rest | focused or typing |
|---|---|---|
| size | 107 × 28 | 420 × 28 (Pin: clamped, section 5) |
| border | 1px dashed white 18% (TrackSearchBox's) | 1px solid `--text-60` plus `box-shadow: 0 0 0 1px` the same |
| fill | `--bg` (TrackSearchBox's; it reads as an inset on `--surface`) | the same |
| text | placeholder `Search`, 13px, `--text-50` | placeholder `Song name, video ID or YouTube link`; typed text 13px `--text` |
| key hint | `/` at the right edge | hidden |

- **Radius** 6. **Padding** 0 5px 0 8px; children in a row with a 6px gap, centred.
- **The `⌕`** is a leading icon, not part of the placeholder: a 14px stroked magnifier (circle r 4.75,
  handle to the corner, stroke 1.5, round caps) in `currentColor`, `--text-50`, `aria-hidden`. Drawn as SVG
  so it is the same in every font; the brief's `⌕` character is its name, not its glyph.
- **The key hint** is `/` alone: IBM Plex Mono 11px, `--text-50`, in a 1px white-14% key, radius 3,
  padding 0 4px, line height 15px, pushed right (`margin-left: auto`). Not `Ctrl K`: it does not
  fit at 107, and one hint is enough to say the box has a key. Both keys go in
  `aria-keyshortcuts="/ Control+K"` and in the box's `title` (`Search tracks · / or Ctrl+K`). The
  hint hides while the box has focus or text.
- **Hover** (at rest): the dashed border goes to white 32%. Nothing else.
- **Focus ring**: the solid border and the 1px shadow make a 2px ring at `--text-60`, **5.8:1**
  on `--surface` (measured from the tokens). Monochrome, as asked. The outline is removed, as
  TrackSearchBox does; the ring replaces it.
- **Opening to 420** is instant: the box is positioned absolutely, so it lies over what is to its
  right and moves nothing. No animation.
- **Esc** clears the text; a second Esc blurs, and the box returns to 107. Clicking outside blurs.
- **Accessible name** `Search tracks` (`aria-label` on the input). **Tab order**: after the four tabs,
  before the page. In markup the box comes after `<nav>` inside the brand cell and is placed by
  CSS (below), so the DOM order is brand, tabs, box.
- **No new tokens.** Every value above is a token or a value TrackSearchBox already uses, except
  white 32% (hover) and white 14% (the key), which are one-offs like its 18% and 40%.

## 2. Bar and Flush (1a): decision 2

**In the brand cell, on the brand's line.** The box starts 12px after the word `crateside` and ends
where the tabs end: **x 127 to 234, 107 wide, y 14 to 42**, centred on the brand's line (brand at y
18, 20 tall). The tabs keep x 22 and their y (bottom at 77 in a 95px header); the box's bottom is
15px above them. The brand cell stays 256 wide (padding 18/22), so the second column is untouched.

- **The same at every width.** 107 at 1300, 1000, 760 and 700. Focused, 420 from x 127, so it ends at
  547: it fits the empty column down to 569px, under the breakpoint.
- **Bar and Flush keep the two-row brand cell.** Moving the tabs beside the brand, like Pin, would
  change three pages' look for no gain: the box already fits.
- **Why not the empty column, right-aligned.** It is free in Bar and Flush, but Shade has no such
  column, so the box would sit in a different place on Tracks than on Dashboard, Tools and
  Settings. The header exists so that the tabs do not jump between pages; the box should not jump
  either. In the brand cell it is in one place on four pages, and `/` reaches it from anywhere.
- CSS: make `.brand-cell` a grid, `grid-template-columns: max-content 107px` with a 12px column
  gap and the areas `"brand box" "nav nav"`; or keep it a flex column and place the box
  absolutely at `left: 127px; top: 14px`. Either keeps the cell `max-content` at 256.

## 3. Shade (1b): decision 3

**The same place as Bar: in the brand cell, x 127, 107 wide, y 14 to 42** (in a 100px header the
tabs sit 5px lower than in Bar; the box does not follow them, it follows the brand). Nothing gives:
the brand cell stays 256, the running cells and the 300px quota keep every pixel they have at every
width.

- Focused, the 420 box and the list under it lie over the Separation cell (and part of Judging at
  1000). The cells keep running beneath; they are covered only while the box has focus.

## 4. Pin (1c): decision 1

**Right of the tabs, x 379**: 26 after Settings ends at 353, the same 26 as between brand and tabs.
**107 × 28, y 5 to 33**, so 5px above and below in the 38px header. `--pin-nav` stays 38.

- Focused, it opens to `min(420, window width − 379 − 22)`: **420** at 1300 and 1000 (ends at 799),
  **359** at 760, **299** at 700.
- The list stays 420 wide. When the box is narrower than 420, the list **right-aligns with the box**
  (its right edge at the box's right edge, window − 22) and runs left under the tabs; at 760 it
  spans x 318 to 738. It never passes the window's right edge less 22.
- The list's top is the box's bottom + 4 (y 37), over the player that pins beneath. Give the list a
  `z-index` above the player's.

## 5. The breakpoint (1c, 1d): decision 4

**One breakpoint for all four shapes: below 700px, the box becomes the `⌕` button.**
`@media (max-width: 699.98px)`.

- **Why 700.** The tall shapes' box fits at any width (it lives in the 256px brand cell) and opens
  to 420 down to 569px. Pin is the binding one: its box opens from x 379, and below 700 it would
  open narrower than 300px, too short to read a song name in. 379 + 300 + 22 = 701. One number for
  all shapes keeps the header the same from page to page, and 700 is the app's floor, so at the
  sizes the app is used at (from 700 up) the inline box is always there. The button is for a
  narrow window or browser zoom (a 1000px window at 150% is 667 CSS px).
- **Nothing overflows sideways** at 700 or above: the widest thing added is the focused box with its
  list, clamped in Pin, inside the empty column in Bar and Flush, over the cells in Shade.

## 6. The collapsed button and the open bar (1d, 1e): decision 5

**The button**: a real `<button>`, **32 × 32**, radius 6, where the box starts: **x 127, y 12** in
Bar, Flush and Shade (it fits the brand's line: 12 to 44, tabs from 57), **x 379, y 3** in Pin (3px
above and below in 38). Header heights unchanged. `aria-label="Search tracks"`, `aria-expanded`,
`aria-keyshortcuts="/ Control+K"`.

| state | look |
|---|---|
| rest | 1px dashed white 18%, transparent, the magnifier at 16px `--text-60` |
| hover | `--raised` fill, the border solid, the magnifier `--text` |
| focus (keyboard) | `outline: 2px solid var(--text-60); outline-offset: 1px` |
| open | covered by the open bar; `aria-expanded="true"` |

**The open bar**: clicking the button, `/` or `Ctrl+K` opens a bar that **covers the header's whole
box** (full width, full height: 95, 100 or 38) on `--surface`, above the brand, tabs and running
cells. They are **hidden under it, not dimmed and not moved**: dimmed, they would sit half-visible
behind a field that has the focus, and covered they come back exactly where they were.

- In it: the box from **x 22** to 8px before the close button, focused at once. Bar, Flush, Shade:
  **32 tall at y 12**, 14px text (TrackSearchBox's own size). Pin: **28 tall at y 5**, 13px.
- **Close**: a borderless 32 × 32 button at the right, 22 in (y 12; Pin y 3), a 14px stroked ✕
  at `--text-60`, `aria-label="Close search"`, the same focus outline as the button.
- **The list** sits under the box at the box's bottom + 4, **as wide as the box** (592 at 680). The
  420 minimum yields to the box's width only below 464px, where 420 no longer fits; it never
  overflows the window.
- **Closes** on Esc (with an empty box; with text, the first Esc clears, as inline), ✕, a click
  outside, or picking a song. Focus returns to the button.
- **Motion**: the bar fades in and out over 120ms (opacity). None under
  `prefers-reduced-motion: reduce`.

## 7. Shade at 760 (1b): decision 6

**Out of scope here, and left as it is.** At 760 the running cells are 102 wide and overprint, and
the page scrolls sideways, exactly as today; 1b draws it unchanged. The box makes it no worse,
because it lives in the brand cell and takes nothing from the cells. The fix is the running cells'
own (a narrower quota, the counts under the labels, an icon Pause) and wants its own brief.

*Since then (2026-12-08):* below 900px the quota is 240 wide, the cells' side padding is 12 and
their label rows wrap (the counts sit under the labels); below 800px the table's gaps are 8. At 760
the cells are 132 wide, nothing overprints and the page no longer scrolls sideways. 1000 and 1300
are unchanged.

## 8. What the box does not change

- `TrackSearchBox`'s list, rows, wording and keyboard (↑/↓, Enter, Ctrl+Enter or a middle click
  for a new tab, Esc). The header box mounts it with a header variant of the input (sizes in
  section 1) and *Recent* as its empty list. Its own 14px dashed input stays as it is for Tools'
  *Working on*.
- The Tracks page's *Find a track* box, the song page's header strip, and the player's pinning.
