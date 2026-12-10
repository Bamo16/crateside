# 0127 — A whole read at a dotted or triplet level defers to the windows

- Status: Accepted
- Date: 2026-12-10
- Amends [ADR 0048](0048-stems-arrive-in-staging-already-warped.md) and
  [ADR 0123](0123-an-auto-warps-tempo-is-folded-into-a-floor-and-ceiling.md): the auto warp is read
  and refined at the reading's tempo, and that tempo is now the windows' level where the whole read
  is a 4:3 or a 3:2 off it. The drift gate, the refinement and the check that one tempo holds stand.

## Context

*Summer* (Seven Lions, OAKS, `tqeWraoXsd0`) steadily holds 130 BPM, and crateside refused it an auto
warp: each stem said "the tempo steps part-way". The maintainer warped it by hand at 129.9986 over
all 113 bars. beatdetect had read the whole file at **173.33 BPM** (confidence 0.116), 4/3 of 130;
its candidates held 129.98 and 173.37 at the same score (0.135). Its 30 s windows read 86.6, 130.0,
130.0, 130.0, 86.7, 130.0: four at 130, two at 2/3 of it. The drift gate looks at the windows' own
majority and passed (130 steady), but the auto warp took the whole read, and the check of one
tempo then laid a 173 grid over a 130 track, which looks like steps in the offsets.

Across the 116 library tracks on 2026-12-10, *Summer* is the only one whose whole read differs from
its windows' majority by a ratio of 4:3 or 3:2 (in any octave); no track with an auto warp or a
saved warp changes.

## Decision

- **`BeatReading.SettledBpm`** is the whole read, unless a majority of the 30 s windows (at least
  three, more than half of all of them) agree on one tempo (`BeatReading.Steady`) and the whole
  read is 4:3 or 3:2 of that tempo in any octave, within 2%. Then it is that tempo, the median of
  the agreeing windows. A ratio of 2 or 1/2 is not this case: the fold of ADR 0123 handles octaves.
- **The auto warp, the headline tempo of a reading, and the fold use `SettledBpm`.** The reading
  itself, its evidence line and the stored readings stay as the filter gave them.
- **The beat and downbeat the filter placed under the whole read are dropped** for such a grid:
  they sit on the other level's lines. The first beat comes from the transients alone, as for a
  build with no beat offset, and the downbeat is a guess, so the reasons say so.
- **Real tempo steps still refuse.** Two stretches at 120 and 160 give no majority class, so the
  whole read stands and the check of one tempo (steps, a miss in ms) judges as before. A settled
  tempo that does not hold is still refused for the same reasons.

## Consequences

- A steady track whose whole read took a dotted or triplet level gets an auto warp at its real
  tempo, and shows that tempo before it has stems.
- A track whose windows mostly sit at one level and whose whole read is at 4:3 of it, but which
  truly changes tempo, is judged by the grid check at the majority tempo and refused if it does not
  hold.
