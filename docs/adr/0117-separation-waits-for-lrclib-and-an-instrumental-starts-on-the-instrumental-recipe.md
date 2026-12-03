# 0117 — Separation waits for LRCLIB, and an instrumental starts on the Instrumental recipe

- Status: Accepted
- Date: 2026-12-03
- For [#184](https://github.com/Bamo16/crateside/issues/184). Decided by the maintainer on
  2026-12-03, all three calls as design brief 27 recommended
  (`docs/design/briefs/27-lrclib-before-separating.md`). Adds to
  [ADR 0077](0077-a-track-that-is-not-on-youtube-is-keyed-by-its-source-and-named-from-its-tags.md)'s
  recipes and near-silent vocal flag; does not touch
  [ADR 0090](0090-a-vocal-stem-is-lead-or-sparse-measured-from-its-audio.md)'s "lyrics are not
  used".

## Context

A track that is already an instrumental was separated for six or seven minutes of GPU into a vocal
stem of silence, and only afterwards did the loudness stage flag it as near-silent. Where LRCLIB
knows a track, its `instrumental` mark agreed with the library every time Bamo measured it
(2026-11-04: 26 of 44 instrumentals marked, none of 153 vocal tracks). Search results are noisy:
titles that carry the artist, and entries of other cuts at other lengths. One wrong mark was seen,
on *Caramelldansen (Speedy Mixes)*.

## Decision

- **Separation waits for LRCLIB's answer**, at most three tries. A track is held
  (`SkipCause.AwaitingLookup`) while it has a judged artist and title, its audio held, no plan the
  person or a folder said, and no settled answer. A track with no judged name or no audio is never
  held, and a cut the person asked for is never held.
- **The ask** is `/api/get` with the full artist, title and the source's own duration; on a 404,
  `/api/search` by the first credited artist and the title with an edition's tail taken off
  (`(Radio Edit)`, `(Extended Mix)`, `(2017 Remaster)`; a remix's bracket stays). A `/get` hit
  decides alone. A search hit counts only with the same first artist and a duration within three
  seconds, and the answer is instrumental only when **every** counted hit says so.
- **An instrumental whose plan is still unsaid** gets the Instrumental recipe (the source and the
  drum guide). Any other answer changes nothing. The answer, its tries and whether it set the plan
  are kept in `ledger.db`'s `LrclibAnswers` table; lyrics are never kept.
- **Tracks already queued count too**: every judged, unseparated track with no plan said is asked
  about, not only new arrivals.
- **The row says why.** *LRCLIB: instrumental* shows while the plan is still the one the answer
  set, with *Separate in full*: before separation it states the usual plan (so the answer is not
  applied again); after, it opens the re-cut to it. While held, the row reads *asking LRCLIB*.
- One request a second at most; LRCLIB states no limit.

## Consequences

- A newly judged track waits a few seconds before separation while the worker asks. When LRCLIB
  cannot be reached it waits two minutes between tries, so at most about six minutes.
- The near-silent flag stays as it was: it still catches an instrumental LRCLIB does not know.
- crateside's genre lookup also hears "Instrumental" for some songs (Camellia, *Together forever,
  my lovely lovely video game cartridges*). That is not used here; it is a separate signal.
