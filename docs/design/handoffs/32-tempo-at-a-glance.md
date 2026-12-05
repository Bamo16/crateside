# Handoff 32: tempo at a glance, the BPM figure and the tempo chip

Brief 32, issues #243 (the figure) and #244 (the tempo labels) · built against `f830361`
Canvas: `Crateside Tempo At A Glance.dc.html`. **1a** is the Tracks table at 1440px: first the
column test (amber `177.97`, amber `~84`, `128.00`, dim `~97`, `~126` with a filled pennant, `119.50`,
dim `145.32` in one column), then every case in the brief with two hovers drawn open (the `2 tempos`
chip on Travis Scott – *SICKO MODE*, the `~72` figure on Huey – *Pop, Lock & Drop It*), then the worst
cases. **1b** is Track details' BPM cell, note and tempo strip for every case. **1c** is the
reference: each figure look and each chip, one line each.

Rows titled *Made Up* are invented. In every row the key, confidence, genre and state are filler for
context, not checked against the library. The strips in 1b are drawn from the brief's section
figures (bars and tempos), not read from the sidecars bar by bar, so their ticks are illustrative.
Two notes are placeholders, not `TempoFormat`'s words: Aiobahn – *fade into blue*'s `runs 0.044 fast` and
Beastie Boys – *Sabotage*'s `not tight`. The build writes whatever `TempoFormat` says.

**The rule:** weight says whether a figure is exact, colour says where it comes from, and the thing
beside it says why it is not exact. Nothing new is coloured.

## 1. The figure (1a, 1c)

The Tracks BPM cell is unchanged in place: 84px, IBM Plex Mono 14 with tabular numbers, right-aligned on
the decimal point. The figure is the integer part, then a **decimal slot 3ch wide** that is always
reserved, so every integer digit sits in the same column.

| figure | weight | slot | example |
|---|---|---|---|
| exact | 600 | `.` and two decimals | `128.00`, `121.29` |
| not exact | 400 | empty, or the pennant | `~72`, `~126` ⚑ |

- **A `.00` is drawn at 45% opacity of the figure's own colour**: a span around the `.00`,
  `opacity: .45`. Any other decimals are at full strength (`121.29`, `119.50`). The tail stays
  visible, so a whole exact figure keeps the long shape that tells it from `~128` at a distance,
  and the two-thirds of exact figures that end in `.00` still read as whole numbers.
- **Not exact** is `~` and a whole number. The `~` sits left of the digits, so the digits stay in
  the same column as an exact figure's.
- **Colour**, the only three: `--text` for the maintainer's warp; `--amber` for not warped and his
  turn; `--text-50` for not warped and not his turn. The `.00` rule applies on top
  (`177.97` amber stays amber at full strength; a dim `145.00` has its `.00` at 45% of `--text-50`).
- **The pennant** (`OffMarkGlyph`, unchanged: 7×9, filled `--text` at 80% from 10 ms by the end, hollow 1px
  `--text-60` below) sits in the empty decimal slot, 4px after the figure, centred on the line.
- **The hover** is the figure's note, one line, as built today (`steps in its grid · from your warp`).
- This replaces DESIGN.md's "two decimals with `.00` dropped": an exact figure always shows two decimals.
  The 500-weight secondary figures follow the same rule; summaries (`Bin`, `Range`) are unchanged.

## 2. The tempo chip (1a, 1c)

At most one per row, in the 150px notes column, after red flags and *Auto warp*.

- **Style**: the neutral note chip as built. IBM Plex Sans 10.5/500, `--text-60`, 1px
  `rgba(255,255,255,.2)` border, radius 4, padding 1px 6px. No new colour.
- **Texts**: `drifts 5%`, `drifts <1%`, `part drifts`, `2 tempos`, `3 tempos`, `2 tempos · drifts`,
  `2 tempos · part drifts`. The count of tempos always comes first.
- **Numbers are mono.** `5%` and `<1%` come after the word with `margin-left: .4em`. The count in
  `2 tempos` comes before the word, with the same `.4em` on its right, so the gap is the same.
- **The widest**, `2 tempos · part drifts`, draws about 120px, inside the 150px column with room to spare.
  It is never truncated when it is first. A red flag that comes first may shrink with an ellipsis
  (`flex: 0 1 auto; min-width: 0`), as the row chips already do.
- **The `+N` chip** (neutral, as built) covers the rest; its title lists them all. A tempo chip
  behind a red flag shows as `vocals near-silent` `+1` (1a, worst cases).
- **The chip's hover** (a `title`) for a tempo count lists the sections, longest first, each as figure,
  `for`, and bar count, joined by ` · `: `155.00 for 163 bars · 139.16 for 19 bars`. A drifting
  section uses its `~` figure: `~136 for 98 bars · ~125 for 87 bars`. For `drifts N%` the hover is
  the range and spread as the note words them, `drifts 79–84 · 5%`; for `part drifts`, where the
  stretch is, `the first 40 bars drift`.
- **No chip** for a steady track with one tempo. That includes one with a short intro, outro or break,
  or with splices (Andromedik – *Oblivion*, 174.00, a 14-bar intro). The grey *14-bar intro: no chip*
  beside its title in 1a is a canvas note, not UI.

## 3. Track details (1b)

**The BPM cell** is unchanged in size: the small `BPM` caps label, the figure as the 52px headline,
then the note. The figure takes section 1's rules at that size: 600 or 400, the `.00` at 45%, and
the colour. The pennant is 11×14, top-aligned, as built. The note is one line at `--text-60`, numbers in
mono, ` · ` between parts:

- `2 tempos · 155.00 for 163 bars, 139.16 for 19 · from your warp` (longest first, the bar count
  of the rest without `bars`);
- `2 tempos · drifts · ~136 for 98 bars, ~125 for 87 · from your warp`;
- `3 tempos · 140.00 for 64 bars, 100.00 for 32, 170.00 for 24 · from your warp`;
- `part drifts · the first 40 bars drift · from your warp`, or `24 bars drift from 1:38`;
- `drifts 79–84 · 5% · from your warp`; `<1%` adds `the hits sit off a straight grid`;
- `steady · a 14-bar intro ramps up from ~151 · from your warp`;
- otherwise `TempoFormat`'s note as today (`steady to the hundredth`, `steps in its grid`, `off its
  tempo · …`, `crateside's reading · …`, `ledger's estimate · not read yet`).

**The tempo strip** shows for every track with a tempo chip or a short part, not only a drifting one.
Without either there is no strip. What is built stays: the 28px edge column with the rounded high and low at
the left (mono 10.5, `--text-40`), the 44px plot between two `--line` rules, a `--text-75` tick per
four-bar window placed by time and tempo, the dashed `--text-35` line at the figure shown, and
times below. New:

- **Sections on the plot**: every second section (the 2nd, 4th…) gets a band behind its ticks,
  `rgba(255,255,255,.035)`, full height, so a tempo change reads as a change of ground as well as a jump.
- **Section brackets**: a row under the plot, between the plot and the times, 30px. Each section
  gets a bracket across its span, 6px tall, 1px `--text-40` on its two ends and its bottom. A short
  part (under 16 bars) gets the same bracket with a dotted bottom at `--text-30`.
- **Bracket labels**, 10.5px `--text-60`, numbers mono, 11px below the bracket's top:
  `139.16 · 19 bars`, `~125 · 44 bars`, `drifts · 40 bars` (the loose stretch of a `part drifts`
  track), `intro · 14 bars` (a short part, at `--text-40`). A section that returns to an earlier
  tempo adds `again` (`114.00 · 32 bars again`). A label starts at its section's left edge. If it would
  run into the previous label or off the plot, it is right-aligned to its section's end instead
  (*SICKO MODE*'s 19-bar opening, 1b).
- **A track with a chip but no sections** (`drifts N%`) has no bracket row and no bands. Its strip
  is today's.
- **Times**: `0:00`, each section's start, and the end, in mono 10.5 `--text-40`. A start within 8% of
  either end is dropped so it cannot collide.
- Ticks keep their title (`2:30–2:38 · ~112`).

## Not designed here

- The tempo tags' label (#245, `≈87 · 174`).
- The state column, the evidence panel's Tempo block and the warp view's tempo line, except that
  any figure they draw follows section 1.
- Filters for the new chips: none were asked for.
