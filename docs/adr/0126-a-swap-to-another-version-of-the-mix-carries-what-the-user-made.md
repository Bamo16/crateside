# 0126 - A swap to another version of the mix carries what the user made

- Status: Accepted
- Date: 2026-12-08
- Extends [ADR 0098](0098-a-source-swap-starts-the-track-over-from-the-new-upload.md) (a swap
  starts the track over) and amends rules 6, 8 and 12 of
  [ADR 0111](0111-an-added-source-is-warped-by-shifting-the-mixs-warp-by-its-measured-offset.md)
  (an added source is shifted by its measured offset). Issue
  [#268](https://github.com/Bamo16/crateside/issues/268).

## Context

*Swap source* was built for one mistake: a clean edit downloaded where the explicit release was
wanted. At the time it saved the detection and the verdict. There was no auto warp and no
alignment between sources, so a swap started the track over (ADR 0098), and whatever the user
had placed on the stems was lost with them.

ADR 0111 now measures how one file lines up with the mix. A clean edit and its explicit release
are the same recording, so the measurement can carry the user's work across.

Dem Franchize Boyz – *I Think They Like Me (Remix)*: the clean edit `zZvHa6-d8mw` was in Staging
with an auto warp and Bamo's clip start on the first verse's bar. The explicit
`kvxwWnyc8R0`, added as a source to be measured, read:

| span of the explicit file | offset to the mix | windows |
|---|---|---|
| 0–220 s | −381 samples (−8.64 ms) | 44 |
| 220–280 s | −498 samples (−11.29 ms) | 12 |
| 280–285.1 s | −10 871 432 samples | 2 |

That is three runs, so the verdict was *Edit* (rule 11), reached after 16.5 minutes, most of it
the four speed retries of rule 12. Bamo's lining-up by hand agrees: +8.6 ms to 3:34,
+11 ms from about 3:38, and a tail 3 s longer. The third run is that tail matching a hook 246 s
earlier in the mix. Rule 8 discounts a run away from the main offset only when the main offset
resumes after it, and at the end of a file nothing can resume.

Bamo's saved warp on this track is the auto warp with the clip start moved: the stems'
`savedOver.autoWarp` holds the auto warp it was saved over, and the markers are those.

## Decision

### The swap

1. **A swap measures the new file against the current mix before anything is recycled or
   separated**, by ADR 0111's measurement. It costs no GPU.
2. **The swap then asks: *Align and carry* or *Discard*.** *Discard* is ADR 0098's swap,
   unchanged, and drops the clip start with everything else. *Align and carry* is offered when
   something can be carried (rules 5–8). While the answer waits, the new file is a read-only lane
   in the warp view at its offset, to be listened to against the mix.
   The measurement belongs to the app, not to the page that asked: leaving the page does not stop
   it, and the offer waits in memory until the user answers (*Align and carry*, *Discard*,
   *Cancel*) or types a different URL. Opening the editor again, on any view of the track, shows
   the measurement under way (downloading, then measuring) or the held offer, and never throws it
   away. Until something is measured the button says *Measure against the mix*, since that is all
   pressing it does.
3. **A new file that does not line up is an ordinary swap.** Lining up a remix is not crateside's
   job.
4. **The swap is the only way in.** Add a source keeps its kinds; an added source cannot be made
   the Source from its line.

### What is carried

5. **Only what the user made is carried**: a saved warp, the clip start, hand markers,
   Lead / Sparse, familiarity. crateside's own outputs are made again from the new file: the auto
   warp, the beat readings, the name, cover and metadata lookups. The verdict stays, marked
   `judgedOnVideoId` (ADR 0098).
6. **A point in time carries by the run it sits in.** The clip start and each hand marker move by
   the offset of the run covering them; one no run covers is listed as not carried. The clip start
   then takes the new auto warp's bar line nearest that moment, and stays unset, with a note on the
   page, when no bar line lies within a quarter beat.
7. **A saved warp whose markers match the auto warp it was saved over, to within one sample, is an
   auto warp plus a clip start**: the auto warp is made again and only the clip start is carried.
8. **A saved warp with markers the user moved (a hand-warped intro, a retardando, a tempo change)
   carries only when the whole song is on one offset** (rule 9 of ADR 0111, with rule 11 below)
   **and every one of its markers lies inside a run.** A marker in a stretch no run covers stops
   the whole carry, and the page names the marker and the span: the stretch a hand warp took work
   over is where two versions are likeliest to differ, so no part of it is guessed. Each marker
   then moves by the offset of its own run, not by the midpoint, so inside a run it lands exactly;
   only the stretch between two markers that straddles a step changes length, by at most 5 ms.
   The file's head and tail are handled by ADR 0111 rules 16–18. Otherwise it is not carried, and
   the page says why.
9. **Stems cut after a carry go to Staging**, as ADR 0103 rule 5 has a swap's do, wherever the old
   stems were. A library track swaps as a staged one does: ADR 0103 rule 2 already lets a swap
   recycle a library file.
10. **The old upload stops being a source**, and its download is pruned as after any swap.

### Amending ADR 0111, for every added source

11. **Rule 6: runs within 5 ms of each other are one offset for the verdict.** Windows still group
    into runs at 0.5 ms and the reading lists each run. The offset written is the midpoint of the
    runs' extremes, so the worst marker error is half the spread (1.3 ms here, 2.5 ms at most).
    The 5 ms is the maintainer's choice, not a measured bound.
12. **Rule 8: a run at the head or tail of the added file that lands outside the mix at the main
    offset is repeated material**, listed as only in this file, and does not vote.
13. **Rule 12: the speed retry runs only when the user asks for it**, after a reading of
    *Edit* or *Not the same recording*, from the source's line or the swap.

### Not decided here

14. **No flag at intake for a clean edit.** A clean and an explicit release usually carry the same
    title, so the title says nothing, and YouTube Music's explicit mark is not in StemForge's
    metadata.

## Consequences

- The case above carries: its clip start is in the first run, and its auto warp is read from the
  explicit file. Under rules 11 and 12 it also reads *aligned* as an added source, at the midpoint
  −439.5 samples (−9.97 ms).
- Rule 11 can merge a real edit of under 5 ms. An added source's warp is then written up to 2.5 ms
  off on one side of it; a carried warp is not (rule 8), and only the beat straddling the step
  stretches. That is accepted.
- Rules 11 and 12 rest on one track. The other clean and explicit pairs in Bamo's library are the next
  evidence for it.
- A refusal now reads in one measurement, not five.

## Amendments (2026-12-19, #268, #235, #219)

- **Rule 11 widened: runs within 15 ms of each other are one offset**, not 5 ms, and the offset
  written is the mean of the runs' offsets weighted by their windows, not the midpoint of the
  extremes. A file on +0.27 / +0.28 s all the way through had read *Edit*. The 15 ms is a choice,
  not a measured bound: under one AAC frame (23 ms), over the 10 ms seen, far under the 100 ms or
  more of a real edit, which stays *Edit*. The worst marker error is now up to the spread, not half of it.
- **Rule 7 extended:** a saved warp whose two markers are the auto warp's own seconds with the
  tempo halved or doubled by the warp view's /2 and ×2 is crateside's own transform, not hand work.
  It carries whole (its two markers move by their runs), on a reading of *Edit* too.
- **Rule 2 extended:** for a reading of *Edit* with something to carry, a third answer carries at
  the main offset (the one most of the file sits on): "Line up at +0.275 s and carry". *Discard* is
  worded "Swap without carrying (start the warp over)". The measuring shows the windows done of the
  windows total (the total grows by the windows correlated a second time, away from the main offset).
- **A swap, a re-cut and the swap prompt look for the track's stems under the playlist's key and
  the upload an earlier swap cut them from**, whose tags the stems carry.
- **A lent warp is never overwritten by an auto warp** when its lender is gone (#235), as
  `PrepareUnwarpedAsync` already refused.
- **ADR 0111 rule 24:** a track the action log says the app moved to the library counts as
  finished even when its files were later moved back out by hand (#219), so added sources alone
  owe no drum guide.

## Amendment (2026-12-28, #268)

- **The carried clip start stays the user's.** It is saved over the new auto warp as the warp
  view's *Save the default clip* would, not written as part of the auto warp. Written as part of
  it, the clip start read as crateside's own: a second swap carried nothing, and a source added
  afterwards got an auto warp of its own that disagreed with the other stems.
