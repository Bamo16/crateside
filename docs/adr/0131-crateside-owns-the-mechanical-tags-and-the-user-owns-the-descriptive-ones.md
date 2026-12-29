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

## Where crateside differs today

This ADR changes no behavior. Each of these is work to do:

1. **A Key or mode tag removed in Live stays removed.** A hidden keyword is never written back, so the
   mechanical key is not restored.
2. **A file with half a key** (a tonic with no mode, or the reverse) is left as found.
3. **A `Genres` or `Familiarity` value crateside wrote before and no longer wants** is not taken over when
   the user adds it again in Live: it reads as crateside's own and is taken off.
4. **A `Type` tag changed in Live** is kept, but not taken over: crateside's own pages still go by what
   the file was made as.
5. **The year shown for a track** is the earliest of the source's, the files' and MusicBrainz's
   ([ADR 0118](0118-release-year-label-and-cover-are-filled-from-musicbrainz.md)), so a later year the
   user types into a file does not replace it. The album and label in a file's tags already win.

`Camelot` and `Tempo` are rewritten whatever was done to them, `Genres`, `Familiarity` and `Lead`/`Sparse`
additions and removals are taken over, and `Meter` is carried to the track's other stems. These agree with
the decision.
