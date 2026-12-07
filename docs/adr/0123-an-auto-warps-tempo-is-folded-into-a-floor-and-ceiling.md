# 0123 — A steady reading's tempo is folded into a floor and ceiling

- Status: Accepted
- Date: 2026-12-07
- For [#265](https://github.com/Bamo16/crateside/issues/265). Amends
  [ADR 0048](0048-stems-arrive-in-staging-already-warped.md) and
  [ADR 0054](0054-a-starter-warps-marker-sits-on-a-beat-the-loud-transients-place.md): the auto
  warp is written at the reading's tempo as folded, not as read. The reading, its drift gate, the
  refinement and the 10 ms check stand, and run at the tempo as read.

## Context

beatdetect reads from about 40 BPM to a little over 200 and chooses the octave from the onsets, so
a slow, sparse track can come in at a tempo no pairing would use. A game track carried only by a
tambourine (Super Mario RPG – *Let's Play 'Geno'*, `file~105b581c924828db`) reads 53.35 BPM; at
106.70 it sounds right and pairs with a vocal without halving it. For most steady tracks either
octave works (The Chainsmokers, Halsey – *Closer*, `r7zTKRonHXM`, at 95 or 190), so nothing needs to
choose an octave, only to keep tempos inside the range a library uses.

Measured on 2026-12-07 over 1,161 readings on one library: the highest is 206.29. With the default
range, doubling is the only direction that acts today.

## Decision

- **A steady reading's tempo is folded into a floor and a ceiling**, 60 and 220 BPM by default:
  doubled while below the floor, halved while above the ceiling. A reading exactly on a limit
  stays. A drifting reading is never folded and gets no auto warp, as before.
- **A saved warp, and a tempo set with `×2` or `/2`, are never folded.** Neither is the ledger's
  estimate.
- **The tempo is refined and checked to hold at the tempo as read**, and the fold is applied to
  the result. The range changes the octave, never whether a track gets an auto warp. Drift is
  judged on the raw reading.
- **Doubling** keeps every beat of the reading on a beat, so the marker is placed as before.
  **Halving** drops every other beat (every fourth for a quarter): when the downbeat is sure (0.6
  confidence, as before) the marker goes on a beat that keeps it; otherwise on the first beat the
  transients place, and the reasons say it may be the off-beat. The clip still starts on a bar
  line.
- **Where the fold lives.** `BeatReader` stamps each reading it hands out with the range in force
  (`BeatReading.Fold`, not stored). `BeatReading.FoldedBpm` is the figure; `TrackTempo` takes it as
  the headline for a reading, with `FoldedFrom` as the raw figure for the note
  (`crateside's reading · doubled from 53.35`). `AutoWarpGrid.Bpm` is the folded tempo and
  `ReadBpm` the one the transients are checked at. Anything presented as the reading itself (the
  evidence panel's line beside a saved warp, the API's reading, the stored readings) stays raw.
- **The reasons lead with the fold and the limit in force when the warp was written**
  (`WrittenAutoWarp.Fold`): `read 53.35, doubled to 106.70 (below the 60 BPM floor); marker on
  beat 1: …`.
- **The range is a setting**: Settings → *Auto warps* → *Tempo range*, two whole numbers, each 20
  to 999, the ceiling at least twice the floor so every tempo has an octave inside the range, kept
  in `warp-settings.json`. An entry that breaks a rule is not saved, and the status line says why.
  A change applies at once to the BPM shown; a staged stem that still holds an auto warp is
  rewritten to it on the next pass (a file change, or within ten minutes); saved warps and library
  files are not touched.
- **Tempo tags** (ADR 0113, ADR 0121) need no change: they come from finished warps only and fold
  into their own octave.

## Consequences

- The tempo bins, Tracks, Track details, Tools, search and *How the auto warps fared* see the
  folded tempo, with auto warps Off too.
- A halved auto warp whose marker could not be checked against a sure downbeat may sit on the
  off-beat; the reasons say so.
