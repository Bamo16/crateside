# 0120 — Unticking a stem mid-cut stops the cut, or drops the stem

- Status: Accepted
- Date: 2026-12-06
- For [#237](https://github.com/Bamo16/crateside/issues/237). Amends
  [ADR 0027](0027-a-shortfall-is-stated-and-never-acted-on.md)'s "the destructive half stays
  refused while a cut is in flight" for lines still coming.

## Context

ADR 0027 let a tick land during a cut and refused every untick until the cut finished, because the
separator may be writing the file being dropped. That holds for a file on disk. It does not hold for
a line still **coming**: there is nothing on disk to drop yet. The refusal left the user watching
the GPU spend minutes on a stem they no longer wanted, with the tick they could not clear.

One `stemforge-cli separate` run makes every preset of its recipe, one after another, plus the
drums guide. A single stem cannot be taken out of a run that is already going, so unticking one
stem has to mean something for the whole run.

## Decision

Unticking a coming preset during a cut records the plan change at once, as a tick already did, so
the line leaves "coming" straight away. What happens to the running cut depends on what else it is
making:

- **The cut makes nothing still wanted** (every preset it was launched with is now unticked): it is
  stopped. crateside records the separation `Canceled` first, so the drain's settle does not read
  the ended run as a failure, then ends that run's own process tree, found by the PID and start
  time on its job and nothing else. What the run wrote since it started (this track's stems, and
  files not yet tagged under the separator's own names) is recycled. `Canceled` is not a strike,
  and leaves the track owed a run: the next recipe is read from the new plan, so it makes only
  what is still missing (nothing, for a re-cut that was adding only that stem).
- **The cut still makes a wanted preset:** it runs to the end, and the unticked stem is recycled as
  the run lands, before the handoff can take it. The GPU time already spent on the wanted stems is
  not thrown away. Ticking the stem back on before the run lands keeps it.

A run's job now records the presets it was launched with, beside its promise (ADR 0042). A record
from before this has none, so nothing it makes can be judged unwanted: the run is never stopped,
and the unticked stem is dropped as it lands.

Unticking a file already on disk, or the kept source, still waits for the cut to finish. The plan
still has to keep something.

## Consequences

- Stopping wastes what the run had made of presets that are all unwanted anyway; letting it finish
  wastes nothing that is wanted. Neither wastes a wanted stem.
- Which stems to drop as a run lands is kept in memory. A cut adopted after a restart lands the
  stem unticked before the restart, and it can be unticked again once the cut has finished.
- A run that ends on its own in the instant between the look and the stop is put back as it was
  and settled like any ended run; the unticked stem is dropped when it lands.
- A stopped run's added-source guides (ADR 0103), which run after the track's own, are stopped
  with it and cut by the next run, since they are still owed.
