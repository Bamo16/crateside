# 0048 — stems arrive in staging already warped, at crateside's own tempo

- Status: Accepted; amended 2026-10-19 (below): an auto warp is written only where one tempo holds on
  the beats; amended again the same day: a reading beatdetect calls moving is no longer refused
- Date: 2026-10-02
- Amends [ADR 0047](0047-a-starter-warp-and-where-transients-came-from.md). Builds
  [#77](https://github.com/Bamo16/crateside/issues/77).

## Context

ADR 0047 gives an auto warp keytag's `bpm.value`, and writes auto warp and borrowed warps in a
once-a-minute pass over staging. The user raised two problems with that on 2026-10-02:

- **The tempo.** An auto warp is meant to capture what crateside worked out about the track, and
  an outside figure can only make it worse. On the songs with a finished warp, crateside's own
  beatdetect reading of the instrumental (hpss, v1.1.0) matched the warped tempo exactly on 387 of
  492, and within an octave on 478. keytag's online-led recommendation matched on 258 of 405, and
  was outright wrong on 22 (Counts, 2026-10-02).
- **The wait.** A stem in staging without a sidecar might need the user's warp, or might be waiting
  for crateside's analysis, and the user cannot tell which. Previewing it in Live meanwhile makes
  Live write a sidecar first. The reading itself takes seconds; the wait came from the beat worker
  looking for unread instrumentals only every ten minutes.

## Decision

**At handoff, every stem's sidecar is worked out in the working set, before anything moves.** That
is a lent warp when a cut of the upload holds the user's warp, otherwise an auto warp. Each sidecar is
written the moment its stem lands in staging, and recorded at its staged path. The track's row says
it is still moving stems into Sample Staging until that is done.

**An auto warp's tempo is crateside's own beatdetect reading** of the batch's instrumental (then the
kept source, then karaoke), taken during the handoff and kept for the beat worker under the staged
path. keytag's figure is not used. A reading that drifts gives no auto warp, because one tempo would
misrepresent the track. A batch with no instrumental-like cut gets none either.

**The once-a-minute pass stays** for what happens later: lending once the user saves a sibling's
warp, and stems placed in staging by hand. It reads the tempo the same way, from the beat worker's
kept readings.

Both remain switched off (`Warps:LendAutomatically`, `Warps:WriteStarterWarps`) until the user has
checked a borrowed warp in Live.

**Amended 2026-10-19: an auto warp is written only where one tempo holds on the beats.** "A reading
that drifts" was judged by the interquartile range of the 30 s windows (under 0.1%), which misses a
tempo that wanders and comes back, a step, and a track beatdetect itself reports as moving.
MEASURED that day on the six auto warps in staging, laying each grid against the instrumental's
strong transients: two held (OutKast – *Hey Ya!*, within 1 ms over every 30 s; GYARI –
*アカリがやってきたぞっ* (*Akari ga Yattekita zo*), 4 ms) and four did not (Olivia Rodrigo –
*drivers license*, 34 ms; Rob Araujo – *Nineteen*, 27 ms with a step; Seal – *Kiss from a Rose*,
79 ms with five; Johnny Pearson – *Action in Memphis*, 83 ms, flagged as moving). The maintainer's rule: auto-warp only what can be done
properly, a steady tempo on a grid (not necessarily the downbeat); otherwise arrive unwarped and
say so.

- **The check.** The auto warp's tempo (the reading, refined on the transients as before) is laid
  against the reference stem's stronger transients, phased to fit them, and must hold: at least six
  10 s windows, no step, and every 30 s within **10 ms** of every other. A reading beatdetect reports
  as moving gets no auto warp.
- **A stem that fails gets [ADR 0059](0059-a-sample-arrives-at-one-loudness.md)'s clip with Warp
  off** and the *Warp by hand* Collection, an auto warp written before the check included, the next
  time crateside looks at it. An auto warp and a clip with Warp off replace each other as the tempo
  allows; a lent warp or the user's own is never replaced.
- **The threshold, MEASURED** over the 450 library tracks whose reading would give an auto warp,
  against the user's own warp of each: of 394 steady warps 345 pass (88%), of 22 with a step none,
  of 34 that change tempo 11 (ones a single tempo serves within 10 ms anyway). The steady warps'
  spread has a median of 4.1 ms and a 90th percentile of 11.7 ms; 8 ms would keep 314, 15 ms 370
  but let one stepped track through. Correcting the tempo for its measured drift first, as a
  true-up does, rescued only 4 more, so it was left out.
- **About one steady track in eight now arrives unwarped**, those on which one tempo drifts 10 to
  30 ms across the track. The check uses the transients the auto warp would carry: Live's where the
  stem has a Live analysis, else crateside's detector's; the measurement used Live's.

**Amended again 2026-10-19: a reading beatdetect calls moving is no longer refused**
([#135](https://github.com/Bamo16/crateside/issues/135)). The 10 ms check decides alone, with the
windows' drift as before. beatdetect 1.3.0 called GYARI – *アカリがやってきたぞっ* (*Akari ga
Yattekita zo*), which holds within 4 ms, moving (`tempo_wander` 1.831 on the instrumental, 0.055 on
its drums). MEASURED that day on the library's instrumentals with the maintainer's saved warp,
read whole by 1.3.0 with `hpss=1`, each laid against its Live transients exactly as an auto warp's
check is (`AutoWarpGateRealLibraryTests` runs the same on crateside's kept readings, which by
2026-12-03 came from four builds; it checks the gap between the two groups, since their shares move:
15 of 32 steady and 3 of 49 not steady held that day):

- **Steady warps (471): 45 read as moving, and 25 of them hold within 10 ms**, 21 of the 31 read in
  the right octave. The moving gate refused those 25 an auto warp they would have passed.
- **Warps that are not steady (71): 50 read as moving, and 4 of them hold within 10 ms.** These are
  the tracks a single tempo serves anyway, which this ADR already accepts. The other 46 fail the
  check by themselves.
- So the gate caught nothing the 10 ms check does not, and cost one steady track in nineteen.
  `BeatReading.Moves` is removed; the filter's `tempo_wander` and tempo segments are still kept in
  each reading.

## Consequences

- **With auto warps on, a handoff takes longer**, by one beatdetect run on the instrumental (the whole
  file, then each 30 s of it) and one decode per stem, all on the CPU.
- **Separation order and drum stems do not matter for the tempo.** It is read from the instrumental
  with hpss, which matched the AI drum stem on 2026-09-30 (#83).
- **What keytag's verdict does with BPM is now keytag's question** (keytag#2): crateside no longer
  needs it for anything it writes.
