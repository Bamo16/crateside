# 0133 - A DrumSep cut takes its song's warp once Live has analyzed it

- Status: Accepted
- Date: 2026-12-30
- Builds on [ADR 0043](0043-a-borrowed-warp-is-finished-and-says-where-it-came-from.md) (lending a warp),
  [ADR 0046](0046-a-filed-tracks-warp-guide-is-kept-outside-ableton.md) (where drum stems are kept) and
  [ADR 0059](0059-a-sample-arrives-at-one-loudness.md) (drums stay at 0 dB).

## Context

A drum stem can be split into six cuts (Kick, Snare, Hh, Toms, Ride, Crash) outside crateside. They are
kept under `DrumSep\<song>\` in the folder of kept warp guides. When a cut is first dragged into Live,
Live writes its analysis file with its own transients and no saved clip. Nothing can be written before
that, since only Live makes its transient list.

## Decision

- **Once Live has analyzed a cut, crateside writes the song's saved clip and warp into that analysis
  file**, keeping the rest of it, Live's transients and waveform overview, as it is. The first drag of a
  cut comes in unwarped; every later one is warped.
- **A cut is matched to its song by its tags**, the upload the provenance comment names, as every stem
  is. The file name must end `(Drums) (<part>)` and the tags name a DrumSep model. Anything else is left.
- **The lender is chosen as for any lent warp**: a warp the user saved on an instrumental, karaoke stem
  or kept source, and none when two of them differ. An auto warp is never lent.
- **The cut must be the lender's length, and a drum stem's where one is on disk.**
- **A saved clip on a cut that crateside did not write is the user's** and is never replaced.
- **A cut crateside wrote follows as other copies do**: a save or true-up from the warp view writes it
  again; a save in Live reaches it only while its lender is in Staging.
- **The clip is at 0 dB**, as drums are. Kick, Snare and Hh take drum colors of their own (palette
  indexes 14, 19 and 44), the rest the drum stem's.
- **Only analysis files written after crateside first looked are acted on unasked.** Older ones are
  listed, and written if asked, by `POST /api/drum-cuts/warp`.
- It goes with lending: `Warps:LendAutomatically` off, nothing is written unasked.
