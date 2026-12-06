# 0118 — Release year, label and cover are filled from MusicBrainz where the source has none

- Status: Accepted
- Date: 2026-12-03
- For [#185](https://github.com/Bamo16/crateside/issues/185). Decided by the maintainer on
  2026-12-03, all four calls as design brief 28 recommended
  (`docs/design/briefs/28-release-from-musicbrainz.md`). Adds to
  [ADR 0077](0077-a-track-that-is-not-on-youtube-is-keyed-by-its-source-and-named-from-its-tags.md)'s
  `Release`, which keeps meaning what a source said; keeps its answers in the ledger as
  [ADR 0082](0082-the-persons-decisions-live-in-the-ledger-database.md) does.

## Context

A plain YouTube upload carries no album, label or release year, and the picture embedded in it is
the video's thumbnail. MusicBrainz knows many of these recordings (measured on 2026-11-04: 17 of 20
library tracks matched, 16 of 20 others, 1 of 5 video game tracks). A search for one title returns
several recordings that all score 100 at different lengths, and a hit's `length` can be null.

## Decision

- **One matcher.** `RecordingMatcher` takes the search hits (`limit=10`), keeps those whose `length`
  is within 3 seconds of the track's own duration, rejects a null `length`, then takes the highest
  score. Nothing within 3 seconds is no match.
- **One limiter.** `MusicBrainzGate` spaces every MusicBrainz request 1.1 seconds apart. The genre
  and familiarity lookups use it in place of their own delays; their matching is unchanged.
- **The year** is the matched recording's `first-release-date`. **The label and the cover** come from
  the **earliest official release of that recording**, an Album, Single or EP before a Compilation or
  a live release. `[no label]` is none. ISRC is not read: nothing uses it.
- **MusicBrainz's side is kept apart.** The ledger's `ReleaseFills` table holds the recording and
  release ids, year, label, release type, cover file and outcome (`Filled`, `NoMatch`, `NoAnswer`) by
  track key. `Release` is not changed. The song page's release line merges field by field: the
  source's value wins, an upload date counts as no year, and a filled field says `from MusicBrainz`.
- **The cover** is fetched from the Cover Art Archive (`front-500`) by crateside's own HTTP into the
  covers folder as `{key}.mb.jpg`, a name of its own so an import's own cover file is never
  overwritten. The house rule that downloads go through `stemforge-cli` is read as audio and video;
  the metadata lookups already use crateside's HTTP. A MusicBrainz cover **replaces a YouTube track's
  embedded thumbnail on screen** and is never shown before a picture in an import's own tags.
  Nothing is written into the audio files.
- **When it runs.** `ReleaseFillWorker` takes every track with a judged artist and title and a
  duration and no settled answer, one at a time, never paused, so the existing library fills once in
  the background. `NoAnswer` is tried up to three times; `NoMatch` is final until the track's source
  is swapped, which drops the fill.

## Consequences

- A matched YouTube track shows a year, a label and a real cover on its song page; a track whose tags
  already say these keeps them.
- A track whose recording MusicBrainz lacks, or only has at another length, shows what it showed.
- MusicBrainz sees one request a second from crateside, whichever lookup asks.
