# crateside: a search box in the header that opens a song's page

Issue: #263 (a search box in the header that opens a song's page)

For a Claude Design session (`docs/agents/design.md`, ADR 0057), then a build agent; Bamo reviews first.
Read `docs/design/DESIGN.md` first (*Palette*, *Type*, *Shared controls* for `TrackSearchBox`, *Page headers*).
Behaviour is settled; this brief asks only for the **visual placement** of the box.

## What crateside is

A dark, warm, Blazor web app Bamo keeps open beside Ableton Live while he prepares DJ-style mashups from
a music library: tracks move through stages (staged, separated into stems, warped, in the library), and
each track has a song page. Everything is for one person on a desktop browser, used for hours.

## The ask

Every page has a header with the brand and four tabs (Dashboard, Tracks, Tools, Settings). Add a **search
box** to it, on every page. Typing a song's name and pressing Enter opens that song's page. Design:

1. The box's width and place in each header shape (below).
2. Its place beside the Shade header's running cells.
3. The breakpoint where the box and the four tabs stop fitting, and the **collapsed** form: a `⌕` button
   that opens the box across the header's full width.
4. The collapsed button's open and closed states, and how it closes.

The dropdown under the box is the existing `TrackSearchBox` component (built in #262, Tools search uses the
Tracks matcher), reused as is: do not redesign its rows. Design only the box, the button and where the
dropdown anchors.

## The header today

`PageHeader` (`src/Crateside/Components/PageHeader.razor` and `.css`) draws `<header class="top">` with
`BrandNav` (`BrandNav.razor`): the 18px brand mark and the word `crateside` (15px, 600), and the four tabs
(12px, 500, `--text-50`; the active tab `--text` with a 2px `--amber` underline; 14px apart; the four are
**212px wide** together). The header is a grid on `--surface` with a 1px `--line-strong` bottom rule.
There are **four shapes**, a closed set. The issue and DESIGN.md say three; the code has a fourth, **Pin**,
which the song page uses (decision 1 below).

| shape | pages | height | markup |
|---|---|---|---|
| **Bar** | Dashboard (`/`), Tools (`/tools`) | 95px, 1.75rem margin below | Brand cell (256px wide): brand on top, tabs beneath, padding 18/22. The grid's second column (`1fr`, **1044px empty at 1300**) holds nothing. |
| **Flush** | Settings (`/settings`) | 95px, no margin; sits on the content | Identical to Bar. |
| **Shade** | Tracks (`/tracks`) | 100px, sticky at the top | The same brand cell, then three cells: *Separation* and *Judging* (each `minmax(0,1fr)`: a label, a count, a status dot and name, a Pause button, a progress rule), then *Claude quota* (fixed 300px; two meters). Columns `max-content minmax(0,1fr) minmax(0,1fr) 300px`, cells divided by 1px rules. |
| **Pin** | Song page (`/song/<videoId>`) | **38px**, sticky (`--pin-nav`), 1.25rem margin below | One slim row: brand then tabs on the **same line** (tabs start at x=141, end at x=353), 26px apart, padding 0 22px. The Player pins directly beneath and takes `--pin-nav` as its own `top`, so this height cannot change. |

In Bar, Flush and Shade the tabs sit **under** the brand, so "right of the tabs" means the empty space to the
right of the brand cell (Bar, Flush) or has no free space at all (Shade). Only Pin has brand and tabs on one
line.

### Screenshots (live app, headless Edge, header plus 30px)

Taken 2026-12-07 against `http://localhost:5027`, in `docs/design/images/header-search-2026-12-07/`. Each shape at 1300, 1000
and 760 px wide. Bar is shown twice (Dashboard, Tools); the two are identical.

| shape | 1300 | 1000 | 760 |
|---|---|---|---|
| Bar (Dashboard) | [png](../images/header-search-2026-12-07/bar-dashboard-1300.png) | [png](../images/header-search-2026-12-07/bar-dashboard-1000.png) | [png](../images/header-search-2026-12-07/bar-dashboard-760.png) |
| Bar (Tools) | [png](../images/header-search-2026-12-07/bar-tools-1300.png) | [png](../images/header-search-2026-12-07/bar-tools-1000.png) | [png](../images/header-search-2026-12-07/bar-tools-760.png) |
| Flush (Settings) | [png](../images/header-search-2026-12-07/flush-settings-1300.png) | [png](../images/header-search-2026-12-07/flush-settings-1000.png) | [png](../images/header-search-2026-12-07/flush-settings-760.png) |
| Shade (Tracks) | [png](../images/header-search-2026-12-07/shade-tracks-1300.png) | [png](../images/header-search-2026-12-07/shade-tracks-1000.png) | [png](../images/header-search-2026-12-07/shade-tracks-760.png) |
| Pin (a song page) | [png](../images/header-search-2026-12-07/pin-song-1300.png) | [png](../images/header-search-2026-12-07/pin-song-1000.png) | [png](../images/header-search-2026-12-07/pin-song-760.png) |

The dropdown itself is not pictured: the running app predates #262's `TrackSearchBox` (built after the last
restart), so describe it from the component's rules below.

### Measured widths (px)

| shape | window width | brand cell | free space beside it |
|---|---|---|---|
| Bar, Flush | 1300 / 1000 / 760 | 256 | 1044 / 744 / 504 |
| Shade | 1300 | 256 | Separation 372, Judging 372, Quota 300 |
| Shade | 1000 | 256 | Separation 222, Judging 222, Quota 300 |
| Shade | 760 | 256 | Separation **102**, Judging **102**, Quota 300 |
| Pin | 1300 / 1000 / 760 | brand 93 + tabs 212 = 375 | 925 / 625 / 385 |

**Shade is already broken at 760.** The two running cells are 102px wide, their labels and counts overprint
each other (*Separation 0 waiting* over *Judging 0 waiting*), and the page scrolls sideways (document width 930px
in a 760px window). The box must not make this worse; if the design fixes the Shade cells at narrow widths, say so
(decision 6). Bar, Flush and Pin are clean at all three widths.

## Tokens, fonts, colours (from DESIGN.md)

- Palette: `--bg` `#141310` page, `--surface` `#1b1a15` header, `--raised` `#23211a` inputs and buttons, `--text` `#ece7dc`, text tiers `--text-75/-60/-50` for prose and `--text-40/-35/-30` for labels and decoration only. Lines: `--line` and `--line-strong` (white at 6% and 8%).
- Colour means state and nothing else: teal = the machine is working, amber = your turn, red = needs attention, green = done. **The search box is monochrome**: no teal, amber, red or green anywhere in it, including its focus ring. Brand amber (the mark, the active tab's underline) is not a state colour; leave it alone.
- Type: IBM Plex Sans for text, IBM Plex Mono for numbers, keys, counts and shortcut hints.
- Shared inputs today: `TrackSearchBox`'s input is a **dashed 1px border** (`rgba(255,255,255,0.18)`), radius 6, padding 6/10, 14px type; focus changes the border to `rgba(255,255,255,0.4)` and removes the outline. Its dropdown is `--raised`, radius 8, at least 420px wide, absolutely over the page, rows 13.5px. Tools' *Working on* uses the placeholder `⌕ Search tracks by name, video ID or YouTube link`; the component's default is `⌕ Search tracks`. The Tracks page has its own, different filter, `Find a track`, which must not be confused with the header box.
- Reduced motion is honoured everywhere; the app's only animation is the running chip's pulse. Add no motion beyond a short open and close of the collapsed box (and none under reduced motion).

## What the box must hold

- Placeholder: `⌕ Search tracks` is the default; propose the wording (it must still read at the narrowest inline width).
- The `⌕` glyph: in the placeholder or as a leading icon, your call. The collapsed button is the same glyph alone.
- A hint of its shortcuts, if there is room: `/` focuses the box from anywhere except a text field; `Ctrl+K` focuses it everywhere. Draw the hint (a quiet mono `/` or `Ctrl K` at the right edge, `--text-40` or stronger) or say it should not be drawn; it hides while the box has text or focus.
- A visible **focus ring** that is not a state colour and passes 3:1 against `--surface`.
- Tab order: after the four tabs, before the page content. Button and box carry an accessible name.
- Keyboard behaviour (settled): up and down move the highlight, Enter opens the song, Ctrl+Enter or a middle click opens it in a new tab, Esc clears the box, a second Esc leaves it.

## Decisions to make

Recommend an answer to each, with a drawing.

1. **Pin.** The issue says "all three shapes"; the code has a fourth. Pin is 38px tall and its brand and tabs share one line, so the box sits to the **right of the tabs** there, the only shape where that phrase is literal. Draw Pin as a fourth shape, with the box height that fits 38px (the player pins beneath, so the header cannot grow).
2. **Bar and Flush: where in the 95px header?** The tabs are under the brand, so the box has no tab to sit beside. Options: right-aligned in the empty second column on the brand's line, or on the tabs' line, or a block of fixed width at the right. Give its width at 1300, 1000 and 760, and say whether Bar and Flush keep the two-row brand cell or move the tabs beside the brand like Pin (this changes the header's look on three pages, so give a reason if you propose it).
3. **Shade: where beside the running cells?** The header is full: brand cell, two running cells, a 300px quota cell. Options: in the brand cell (under or beside the brand), as a thin row above the cells, or sharing a running cell's width. State what gives (cell width, or a narrower quota). Show it at 1300 and 1000.
4. **The breakpoint.** The width at which the box plus the four tabs no longer fit on one line, per shape, and why that number. In Pin the tabs end at x=353, so the box fits inline until roughly the window's width less 353 minus margins; in Bar, Flush and Shade the answer depends on decisions 2 and 3. A single breakpoint for all shapes is preferred; if shapes differ, say so. The app must work from about **700px** up to wide.
5. **The collapsed button and what it opens.** The `⌕` button's size (a target of at least 32px is wanted, but the header may not grow), its place, and its states (rest, hover, focus, open). When open, the box spans the **header's full width**, over the brand and tabs, with the dropdown beneath: say what covers what, whether the brand and tabs dim or hide, and how the dropdown's 420px minimum behaves at 700px. It closes on Esc or a click outside, and returns focus to the button.
6. **Shade at 760.** Is it in scope to fix the overlap and sideways scroll the current Shade header has at 760px (Separation 102px, Judging 102px)? A collapsed-box design that leaves it as is must say so; one that fixes it should say how (stacked, hidden labels, a narrower quota).

## Constraints

- **The tabs never move.** The four tabs keep their x and y in every shape, with the box present, collapsed or open (open covers them, it does not shift them). The header's purpose is that the tabs do not jump between pages.
- **The header does not grow taller**: 95px Bar and Flush, 100px Shade, 38px Pin. If one must, say by how much and why.
- **Nothing overflows sideways** at any width from 700px up.
- No state colour in the box; no new tokens unless justified in one line. Reuse `--raised`, `--line-strong`, `--text-50`.
- Reuse `TrackSearchBox` and its dropdown rows as they are: at most 8 rows, each with a 28px cover, name, Camelot code, BPM, and a state chip only for a track not simply in the library; *Recent* when empty and focused (the last 8 song pages opened); a last row *All N matches on Tracks →*; *Not in crateside · Add it…* for a link or video ID crateside lacks; *No exact match · closest spellings*; *Nothing matches*. The dropdown is 420px wide at least, over the page, under the box or button.
- The Tracks page's own `Find a track` box, and Tools' *Working on* picker, stay as they are.

## States to draw

For each of Bar, Flush, Shade and Pin, at 1300, 1000 and 760 (or the widths either side of your breakpoint):

1. Inline box at rest.
2. Focused and empty (shows *Recent*).
3. Typing, with results (use any three tracks, for example *Pink Floyd - Money*, *Queen - Bohemian Rhapsody*, *Earth, Wind & Fire - September*).
4. Collapsed `⌕` button at rest, hover, focus.
5. Collapsed button opened across the full header width, with the dropdown under it.

## Not designed here

The dropdown's rows and wording, the matcher, the song page's own header (the strip under the Pin header), the Tracks page's filter chips, and the keyboard rules. Settled in #263 and #262.

## What to hand back

As `docs/agents/design.md` says, in one commit on `master`, then a comment on #263 (a search box in the header that opens a song's page) with the commit, the handoff's path and the artifact link:

- **`docs/design/handoffs/33-header-search.md`**, a new file in the shape of `handoffs/32-tempo-at-a-glance.md`: `Handoff 33: …`, the canvas and its turns, then one section per shape with exact widths, heights, offsets, the breakpoint, the collapsed button and its states, and the answer to each decision above.
- **`docs/design/canvases/Crateside Header Search.dc.html`**, the artifact's snapshot.
- **`docs/design/ARCHIVE.md`**: index lines for both.
- Touch nothing else: DESIGN.md, this brief and the code are the build's.
