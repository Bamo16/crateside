# 0131 - crateside owns the mechanical tags and the user owns the descriptive ones

- Status: Accepted
- Date: 2026-12-28
- Gathers what [ADR 0052](0052-crateside-corrects-a-library-key-to-its-verdict.md),
  [ADR 0087](0087-crateside-tags-every-song-and-the-person-corrects-in-crateside-or-in-live.md),
  [ADR 0092](0092-a-meter-tag-set-in-live-records-that-the-track-was-heard-through.md),
  [ADR 0112](0112-camelot-tags-are-derived-from-the-key-tags.md) and
  [ADR 0113](0113-tempo-tags-fold-a-warps-tempo-into-one-octave.md) each decided for one group.

## Context

crateside writes several groups of tags, and a tag can also be changed in Live. Which side wins had been
settled group by group, and not for every group.

## Decision

The maintainer's decision. A tag is one of two kinds.

- **A mechanical tag is crateside's.** It states what crateside measured or ruled. A change made to it
  in Live is overwritten.
- **A descriptive tag is the user's.** It states how the user hears or files a sample. A change made in
  Live wins, a removal included, and crateside takes it over as the user's answer and never writes its
  own value back.

| tag | kind | why |
|---|---|---|
| `Key\|<tonic>`, `Key\|Major`, `Key\|Minor` | mechanical | the verdict's key; a different key is given to crateside, as the user's call |
| `Key\|<mode>` | mechanical | read off the verdict's tonal center |
| `Camelot\|<number>`, `Camelot\|A`/`B` | mechanical | derived from the Key tags |
| `Tempo\|<band>` | mechanical | derived from the warp's tempo; a wrong one is fixed in the warp |
| `Type\|Vocal`, `Type\|Instrumental`, `Type\|Loop` | descriptive | what the user uses the sample as; the preset is only the first guess |
| `Type\|Vocal\|Lead`, `Type\|Vocal\|Sparse` | descriptive | whether a vocal carries a mashup is a judgement of the ear |
| `Genres\|<name>` | descriptive | how the user files the song |
| `Familiarity\|<value>` | descriptive | who recognizes the song depends on the user's audience |
| `Meter\|<value>` | descriptive | set only by the user, as their word that the track was heard through |

**Open cases, settled here.**

- **Year, album and label** are descriptive. They are the source's facts in the file's own metadata, not
  Live tags; crateside writes none of them into an existing file, and a value the user types into a file
  is the user's.
- **Title and artist** in a file's metadata are descriptive, for the same reason.
- **The provenance comment** in a file's metadata is mechanical: it is how crateside knows which track a
  file belongs to.
- **Collections** are not tags. crateside owns the ones mapped to its meanings (warp state, Key caveat,
  Odd bars); what the user says about them is said in crateside. Every other Collection is the user's.
- **Where crateside has no value of its own** (no verdict with a key to tag, no warp tempo), there is
  nothing to overwrite with, and what Live holds stays.

## How an answer is told from what crateside wrote

- **A mechanical Key or mode tag removed in Live** is written back for a track whose verdict tags. A
  parked or withheld track, and a Key tag crateside itself took off, gain nothing. Half a key is
  completed on the same condition.
- **A `Genres` or `Familiarity` value crateside wrote before and no longer wants** can sit on a file
  for two reasons: it is crateside's leftover, or the user added it again. It is the user's only when
  that file was earlier seen without it in both the tag store and Live's index, so that Live had
  followed the removal before the value came back. Where Live indexes nothing under a folder, the tag
  store alone says; where the index cannot be read, nothing is recorded. Anything else is a leftover
  and is taken off. A value added again before crateside ever saw the file without it is therefore
  taken off once, and stays when added after that.
- **A `Type` tag** is read from Live's index, else from the tag store, else from what the file was
  made as.
- **A year** is told apart as [ADR 0118](0118-release-year-label-and-cover-are-filled-from-musicbrainz.md)
  says.
