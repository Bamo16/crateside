# 0121 — Tempo tags default to six bands, named with the other octave

- Status: Accepted
- Date: 2026-12-06
- For [#245](https://github.com/Bamo16/crateside/issues/245). Amends
  [ADR 0113](0113-tempo-tags-fold-a-warps-tempo-into-one-octave.md)'s band count and tag name. The
  fold (80–160 BPM), the two nearest bands per file and the backing pass that derives them stand.

## Context

Twelve bands proved too many to scan in Live's browser, and the name `≈87 · 174` read at first as
a range. Changing either renames every tag, so the backing pass must take the old tags off rather
than add the new ones beside them.

Measured on 2026-12-06 from the warp tempos crateside keeps (`tempos.json`), over the 1,235 warped
files that exist under the library and Staging:

- Folded into 80–160, they cover the whole octave: 5th percentile 83, median 114, 95th 150, with
  peaks near 85 (hip hop and halved DnB), 120–128 (house) and 147. No gap would suit uneven bands.
- Unfolded, they run from 53 to 219 BPM: 225 files sit at 160–226 (they fold to 80–113) and 31 at
  57–80 (they fold to 113–160). None is above 226.
- Files per tag with two tags per file: 4 bands 518–717, 6 bands 265–520, 8 bands 200–405,
  12 bands 122–300.

## Decision

- **Six bands by default**, centres about 85, 95, 107, 120, 135 and 151. A tag reaches files up
  to one band's width either side of its centre (each file carries the two centres around it), so
  six bands reach about ±12 %, twelve about ±6 %.
- **The count is a setting**: Settings → *Tempo tags* → *Bands per octave*, one of 4, 6, 8 or 12,
  kept in `tempo-tag-settings.json`. The status line lists the tags the chosen count makes.
  `CratesideKeywords` knows the names of all four counts, so a tag any of them makes is writable.
- **The name is the band's centre in 80–160, then the other octave tracks reach, in
  parentheses**: `≈85 (170)`, `≈95 (190)`, `≈107 (214)`, `≈120 (60)`, `≈135 (67)`, `≈151 (76)`.
  Below the fold's middle (113, √2 × 80) the other octave is the double; above it, the half,
  because that is where the library's unfolded tempos are (none above 226, 31 at 57–80). Leading
  with the 80–160 centre keeps the order Live showed for #242: Live lists the bands numerically,
  so the list runs 85, 95 … 151 whatever the count.
- **The name is not a setting.** Every name choice renames every tag again, and the parenthesis
  already says both octaves; one fixed form keeps the list stable.
- **A change of count or name replaces the old tags.** `TempoTags.Reconcile` removes every
  `Tempo|` keyword before adding the two the warp calls for, and a file carrying a `Tempo|`
  keyword the writer would not write (an old name, a count since dropped) is still rewritten:
  the backing runner counts any `Tempo|` keyword as one its rewrite takes off, as it does a
  retired genre. The store is Live's `Ableton Folder Info` XMP, which the writer replaces per
  file, so the old tag leaves the file in the same write that adds the new one. The change lands
  on the next backing pass, within five minutes.

## Considered options

- **`≈87/174`.** Short, but the slash reads as division or as a ratio.
- **`≈87 · 174`** (ADR 0113). Read as a range.
- **Higher octave first, or one octave only, as a setting.** The higher-first form puts 3-digit
  doubles above 200 at the head of half the tags; one octave only loses the DnB reading the
  maintainer already uses. Neither earned a setting of its own.
- **The double on every band** (`≈151 (302)`): names a tempo no file in the library has.
- **Eight bands by default**: ±9 % reach and up to 405 files per tag; six halves the list of
  ADR 0113 with a reach still inside a usable stretch for a mashup.

## Consequences

- Live lists a tag while some indexed file carries it. Whether Live drops an old name from its
  tag list as soon as no file carries it, or keeps it until removed in its tag editor, is not
  measured; the maintainer's first check after this lands says which.
- A ±12 % tag finds pairings that need a noticeable stretch; a finer search is one click in
  Settings (8 or 12).
