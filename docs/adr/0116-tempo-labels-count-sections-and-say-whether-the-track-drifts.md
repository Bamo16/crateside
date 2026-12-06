# 0116 — Tempo labels count sections and say whether the track drifts

- Status: Accepted
- Date: 2026-12-02
- Decided by the maintainer on 2026-12-02, each call as design brief 32 recommended, except the
  drifting line: set at 12% that day, and put back to the brief's 10% on 2026-12-03 after he saw
  *Money* at 12% (`docs/design/briefs/32-tempo-at-a-glance.md`, handoff 32; #243, #244). Supersedes [ADR 0049](0049-a-bpm-shows-only-the-precision-crateside-can-vouch-for.md)'s
  "`128`, never `128.00`"; refines [ADR 0038](0038-a-warps-bpm-is-the-stable-tempo-that-holds-longest.md)'s
  *Mostly steady*.

## Context

The BPM figure carried five signals (two decimals or none, a `~`, weight, colour, a pennant) and
after weeks of use only the colour was read. `128` and `~128` were one character apart, while `128`
and `128.02` meant the same thing. The colour was not quite "warped or not": 26 rows with no warp
of the maintainer's were drawn like warped ones.

The tempo chips had three texts. Measured against the warps (brief 32), a third of the rows
carrying `changes tempo` or `part changes tempo` were wrong: 9 tracks played without a click had
caught a straight 8-bar run by chance and showed an exact figure; 4 were one tempo with splices
(*New Order – Blue Monday*, 130.41 / 130.57 / 130.83); 8 were one steady tempo with a short intro,
outro or break. The drift % counted endings (*Billy Joel – Piano Man* read 51% for a 5% wander).

Measured on the library's 627 warps (brief 32): every warp has 54% or more of its bars straight, or
28% or fewer. Steady sections differ by under 1% (splices) or by 9% or more (real changes). The
widest one-tempo drift is 8.9% between a track's slowest and fastest 16 bars (*Led Zeppelin – Fool
in the Rain*); the narrowest real change in a drifting track is 14.2% (*Pink Floyd – Money*). Real
sections hold 17 to 98 bars; intros, outros and breaks 4 to 14.

## Decision

**The figure.** Weight says whether it is exact, colour where it comes from, and the thing beside
it why it is not exact.

- Exact always shows two decimals, as Live's tempo field does: `128.00`, `121.29`. A `.00` tail is
  drawn at 45% so a whole tempo still reads as whole. Not exact is `~` and a whole number.
- Colour: normal for the maintainer's warp; amber when not warped and it is their turn; dim when not
  warped and not their turn.
- A warp that drifts is never exact. A warp with two or more tempos shows its longest section's.

**Sections and playing** (`TempoSections`, from `WarpTempo`'s bars and straight runs; bars are
Live's four-beat bars, silent ones left out):

- A bar is **straight** when it lies in a straight run (ADR 0038's 8 bars within 3 ms of one line).
  A straight bar's level is its run's tempo; any other bar's is the median of the 16 bars around it.
- A **tempo section** is a stretch of **16 bars or more** whose levels stay within **2%** while its
  bars are mostly straight, **10%** otherwise; a new one starts where the band would break. A
  section inside another's range (each median within the other's span ±1%) is the same tempo again.
  Under 16 bars is a **short part**.
- A warp **drifts** when under half its bars are straight; it **partly drifts** when half or more
  are but one stretch of 16 bars or more is not and that stretch's 4-bar tempos stay within 10% (a
  wider one is a ramp between sections); otherwise it is **steady**.
- The drift % is the spread of the 4-bar windows from the 5th to the 95th percentile, over the
  figure.
- Before a warp, a row has only the reading: `drifts` where the reading drifts, else nothing.

**The chip**, at most one, the number of tempos first: `2 tempos`, `2 tempos · drifts`,
`2 tempos · part drifts`, `drifts 5%`, `part drifts`; none for one steady tempo, short parts and
splices included. Its hover lists the sections longest first (`155.00 for 163 bars · 139.16 for 19
bars`), the range, or where the loose stretch lies. Track details' note says the shape in words and
names a short part or splices on a steady track; the tempo strip shows for every tempo with a chip
or a named short part, with its parts bracketed.

## Consequences

- With the decided lines the library counts 640 rows with no chip, 58 `drifts`, 6 `2 tempos`, 2
  `2 tempos · drifts` and 5 `part drifts` (all 711 rows, staging included, 2026-12-02), the brief's
  table exactly.
- The drifting line was 12% for a day (2026-12-02), where the greedy cut in *Pink Floyd – Money* fell
  later and read `~126 for 107 bars, ~132 for 78`, so its headline was `~126`. At 10% it reads
  `~136 for 96 bars, ~125 for 89` (2026-12-03), the brief's headline `~136`. The chips are unchanged
  (640 rows with no chip when staging held one more row, then 639; 58, 6, 2 and 5).
- `WarpTempo.Shape` keeps ADR 0038's classes for what still uses them (the grid check, the auto
  warp's fate, the Dashboard's drift panel); `TrackTempo.Drifts` now reads the playing instead.
- `WarpTempoReader.Version` 11 (10 before the line went back to 10%): every kept tempo is read again once.
