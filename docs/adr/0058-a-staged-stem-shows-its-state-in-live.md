# 0058 — A staged stem shows its state in Live

- Status: Accepted; amended by [ADR 0059](0059-a-sample-arrives-at-one-loudness.md), which has crateside
  write the clip gain as well as the color, in the library too; *Place beat* no longer given since
  [ADR 0054](0054-a-starter-warps-marker-sits-on-a-beat-the-loud-transients-place.md)'s amendment
  of 2026-10-19; *Key caveat* and *Odd bars* also set by a **track mark** the maintainer sets
  (#128, #86), and *Key caveat* by a verdict whose sections have different centers (2026-10-20) or that
  reads as not sure ([ADR 0119](0119-a-verdict-shows-what-it-rests-on-and-its-confidence-is-calculated-from-that.md), 2026-12-29)
- Date: 2026-10-17
- Amends [ADR 0043](0043-a-borrowed-warp-is-finished-and-says-where-it-came-from.md): crateside
  may rewrite a sidecar the user saved, to set its color and nothing else. Builds
  [#130](https://github.com/Bamo16/crateside/issues/130).

## Context

Since auto warps (ADR 0047, ADR 0048), a stem reaches staging in one of several states: a
auto warp with its marker on a beat, an auto warp holding only the tempo, a warp lent from a sibling,
or nothing. Live does not show which, so the maintainer had to switch to crateside to learn what a
stem dragged into a set needs.

Live has two places crateside can write to:

- **The clip color.** Live applies the `ColorIndex` saved in a sidecar's default clip when the
  sample is dragged in, whatever the random-color preference. MEASURED in #130: three auto warps
  given 0, 14 and 27 came in pink, red and light gray. `ColorIndex` numbers the 70-color palette
  row by row, 14 to a row, from 0 at the top left.
- **The browser's seven Collections.** A file's Collections are in the folder's tag store, as
  `ablFR:colors`, a bag of numbers 1 to 7 beside `ablFR:keywords`. MEASURED in #130. Live's index
  holds them as `files.colors`, a bitmask with bit *n* for Collection *n* and bit 0 always set.
  MEASURED here: the three labeled staging files read 237 (2, 3, 5, 6, 7), 5 (2) and 3 (1).
  Live keeps the Collections' names in `Library.cfg`, which it rewrites on quit, so crateside
  cannot name them; the maintainer named them by hand.

## Decision

**The warp state is a Collection; the clip color says only the stem's kind.**

| Collection | name | crateside puts a staged stem in it when |
|---|---|---|
| 1 red | Mine | never: the maintainer's |
| 2 orange | Check beat *(named Auto warp from 2026-12-06: it says what the stem holds)* | it holds an auto warp on the grid |
| 3 yellow | Place beat | it holds a tempo-only auto warp *(no longer given from 2026-10-19: there are no tempo-only auto warps. crateside still owns 3, so a stem left in it is taken out)* |
| 4 green | Warped | it holds a warp the maintainer saved, or one lent from it |
| 5 blue | Warp by hand | it holds no auto warp: its tempo drifts or is unread |
| 6 purple | Key caveat | its verdict is modal, LOW or withheld, has sections in different centers, reads as not sure (amended 2026-12-29, #270), or the maintainer marked the track as changing key |
| 7 gray | Odd bars | the maintainer marked its track as not consistent 4/4: a bar that gains or drops beats, a meter that changes, or a whole track in 3/4 or 6/8 (amended 2026-10-18, #86) |

- **2 to 5 are one per stem, in staging only.** A stem whose sidecar is with Live (#97) keeps the
  state it had until Live is done. An auto warp is *on the grid* when its first marker is on beat 1,
  which is where crateside puts it once the transients place a beat (ADR 0054).
- **6 and 7 are marks on every stem of the track**, in staging and the library, since they are
  what the maintainer wants to see while picking a sample. 6 is set by the verdict or by the
  *Changes key* mark (#128), 7 by the *Odd bars* mark (#86). Both marks are set in crateside's
  Track details and kept in `track-marks.json`. **crateside owns 7 from 2026-10-20**: one put
  there by hand on a track that is not marked is taken away. The color a library sidecar carries
  is ADR 0059's to withhold; these are Collections in the tag store, which backing writes in the
  library, so they are not covered by it.
- **crateside changes only the Collections it owns**: 2 to 6 today. Any other the file is in
  stays.
- **On import, 2 to 5 go.** A file moved into the library arrives keyed in the index alone (ADR
  0023), and backing writes its entry. That one write now also carries its Collections: the
  ones the index holds, without the warp states and with the track's marks. An entry already
  backed is kept current in the same pass. Collections are written only onto an entry that has a
  key or is getting one, because an entry without one would make Live drop the key the index
  holds.
- **Staging is written once a minute**, by the warp worker, in one write of every change.

**Clip colors: the hue says the stem's kind; the shade keeps two songs apart.**

| kind | cells (row, column, from 1) |
|---|---|
| Drums | r1 c2 |
| Vocals | r1 c4–c6, r2 c4–c5, r3 c4–c6 |
| Instrumentals, karaoke and the kept source | r1 c8, c9, c11, c12, r2 c7–c9, c11 |

- The shade is picked from the song's upload ID, so it is stable across runs and machines, and
  two songs' stems of one kind usually differ (1 in 8 collide). The clip's name already says which
  song a stem is from, so nothing tries to make a song's vocal and instrumental match.
- **crateside owns the color of every staged sidecar with a saved default clip**, the
  maintainer's included: they recolor clips in an arrangement and never save a default clip for
  its color. On a sidecar it did not write, crateside changes `ColorIndex` and nothing else; AbleKit
  writes a sidecar back byte for byte. A sidecar crateside wrote stays crateside's after a
  recolor. A sidecar without a saved clip is left alone: whether Live keeps the manual flow for a
  sidecar holding only a color was never tested, and nothing now needs it.
- A cell whose clip label turns white is swapped in the table; nothing else changes with it.

## Consequences

- **What Live does with a Collection crateside writes into the store is not yet seen.** Keywords
  written there reach the index (ADR 0017), and Collections sit beside them, but the first write
  is the test. If the browser does not show them, the store is the wrong place.
  **Amended 2026-10-17: MEASURED.** On the first run the browser showed every staged file's
  Collections within the minute, with *Mine* kept beside a warp state (Daft Punk's drums) and
  *Odd bars* kept where the maintainer had put it (the GYARI instrumental).
- **The import is inferred, not watched.** That the move carries Collections in the index, as it
  carries keywords, and that the next write drops the warp states, is ADR 0023's mechanism applied
  to a field it was not measured on. A Collection the maintainer adds by hand to a library file
  goes into the store through Live, and stays.
- **Collections in the store before this ADR are overwritten** where crateside owns them: the
  maintainer's test labels on three staged files took the old meanings.
- **A stem's state shows within a minute of changing**, a library file's within a backing pass.
