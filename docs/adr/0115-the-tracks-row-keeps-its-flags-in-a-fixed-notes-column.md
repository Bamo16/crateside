# 0115 - The Tracks row keeps its flags in a fixed notes column

- Status: Accepted
- Date: 2026-12-02
- Decided by the maintainer on 2026-12-02, each call as design brief 30 recommended
  (`docs/design/briefs/30-tracks-row-chips.md`, #226).

## Context

The flags sat inline after the title, so a long title pushed them right or off the row and they
started at a different x on every row. The "Switch to Instrumental" button made two rows 150 px
wider than the grid. At 2560 px the table stopped at 92rem and the right 40% of the screen was empty.

## Decision

- **One 150 px notes column** right after the title, shown only in a view where some row has a flag
  (decided from the whole list, not the visible rows). It holds the row's first flag and a `+N` chip
  for the rest; the `+N` hover lists them, and Track details lists all of them.
- **Order**: red flags (stale key tags, files not renamed, vocals near-silent), then Auto warp, then
  the tempo flag. `RowFlags` builds the list; the tempo flag's words and spread come from
  `TempoFormat`, so changing the tempo labels (#243, #244) is an edit there.
- **Five action flags stay.** "name pending" is information, not an action, so it moves into Track
  details. The "Switch to Instrumental" button moves to the stem list, under the near-silent
  explanation; the row keeps the `vocals near-silent` chip.
- **The title is the only elastic column**, ellipsized, with the full text as its hover.
- **Wide screens**: the rows and their header cap at `--table-tracks-rows` (120rem), left-aligned,
  while the filter bar and the other pages keep `--table-tracks`. From 1600 px two columns appear
  between genre and state: Familiarity and Tempo from (`warp`, `reading`, `estimate`, `typed`).

## Consequences

The first flag is cut with an ellipsis if it is wider than the column; no chip is wider than
150 px today (`part changes tempo` is the widest at about 110 px).
