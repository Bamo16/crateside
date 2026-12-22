# 0129 - A default clip starts on a bar line, and is moved there by shifting the beats

- Status: Accepted
- Date: 2026-12-21
- For [#177](https://github.com/Bamo16/crateside/issues/177) (flag a clip start that is off a bar
  line). Builds on [ADR 0072](0072-bars-are-numbered-as-lives-ruler-numbers-them.md) (Live's ruler
  numbers) and [ADR 0107](0107-a-warp-saved-in-crateside-is-the-maintainers-own.md)
  (the draft a warp save applies).

## Context

#177 flags a default clip whose start sits between two bars of Live's ruler (`22.3.4`, not `34`). The
maintainer's rule, 2026-12-21: **every default clip starts on a bar line of Live's ruler.** About twenty
library tracks were flagged. He fixed two by hand in Live (M83 *Go!*, DMX *What's My Name*): before, the
warp marker at 0.3035 s was beat 1 and the clip started at 22.3911 s, beat 34.5; after, the same marker
was beat 2.5 and the clip started at beat 36 (ruler 10), the audio untouched.

## Decision

- **The fix moves the beats, never the audio.** Every warp marker's beat, and every beat the default clip
  holds (start, end, loop and hidden loop, out marker), shifts by one `delta`, with the seconds
  unchanged. Each point of the audio keeps its sound and gains a new beat number, so a set plays as it
  did.
- **The target is the nearest bar line**; a start halfway between two goes to the later. `34.5` in 4/4
  becomes `36`, `delta` 1.5. A start within 1e-4 of a sixteenth note is taken from that sixteenth, not
  from the hair it was read back off.
- **It is the warp save's own draft**: a bar shift of `-delta` and the clip start set to the target bar
  (`ClipStartTrueUp`, applied by `WarpEdit.Apply`). It goes through `WarpEditor`, so every stem of the
  track changes together, each sidecar is backed up first, lent copies and added sources follow their
  rules (ADR 0111), the save is recorded and can be undone.
- **Only library tracks.** A track with any file still in Staging, or a warp guide waiting, is
  unfinished and is skipped and reported, not moved.
- **Bulk, with a dry run.** `POST /api/tracks/clip-starts/true-up` lists what it would change and
  writes nothing unless `dryRun=false`. Tracks has a button on the *Clip off a bar line* filter that
  names how many tracks and asks before it writes.

## Consequences

- Beat numbers in a track's markers change (+`delta`), so a note that quotes a marker's beat, for
  instance in a ledger or an issue, is stale once the track is trued up. The seconds are the stable
  coordinate.
- A track whose stems disagree about their warp is refused (`Disagree`) as any warp save is, and left
  as it was.
