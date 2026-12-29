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
  the metadata lookups already use crateside's HTTP. A MusicBrainz cover is shown only where no
  file carries a picture (amended 2026-12-07, below). Nothing is written into the audio files.
- **When it runs.** `ReleaseFillWorker` takes every track with a judged artist and title and a
  duration and no settled answer, one at a time, never paused, so the existing library fills once in
  the background. `NoAnswer` is tried up to three times; `NoMatch` is final until the track's source
  is swapped, which drops the fill.

## Consequences

- A matched YouTube track shows a year and a label on its song page, and a real cover when its files
  carry none; a track whose tags already say these keeps them.
- A track whose recording MusicBrainz lacks, or only has at another length, shows what it showed.
- MusicBrainz sees one request a second from crateside, whichever lookup asks.

## Amended, 2026-12-07: the year, label and cover are the song's first release

MusicBrainz keeps a remaster, a remix or a new mix of a song as a recording of its own, first
released on the reissue that carried it. A length match can land on one: Queen – *Bohemian
Rhapsody* (`BSTsnWoslP4`) matched the 2001 DVD-Audio 5.1 mix (356 s against the original's 355 s),
so the song page said 2001, DTS Entertainment and the DVD's cover. Re-fetching the 436 filled
tracks on 2026-12-07, the rule above reproduced every stored year, so the fault was the rule and not
the data.

- **The length match still decides which recording the track is.**
- **Then one more search** (`limit=100`) asks for recordings with the matched title, the first
  credited artist's id and a first release no later than the matched year. Among those with the same
  title (a remaster note dropped, a remix or version note kept) and the same artist ids, and an
  official album, single or EP with no secondary type, the earliest gives the **year**, and its
  earliest such release the **label and cover**. Nothing earlier keeps the matched recording's own.
- **A take of its own is dated by itself.** A matched recording whose disambiguation says live,
  acoustic, demo, karaoke, instrumental, remix, cover, unplugged, rehearsal or re-recorded looks for
  nothing earlier, and such recordings are never taken as the original. A different mix of the same
  take (a 5.1 or mono mix) is folded.
- **A release with an empty date** counts as undated, not as the earliest.
- **Existing fills are asked again.** A ledger migration drops every `Filled` row, so the worker
  fills those tracks again in the background under this rule; `NoMatch` and `NoAnswer` rows stay.
  Only MusicBrainz's side is dropped: a source's own year or label still wins on the page.
- The tracks whose year or label change are listed in
  [the 2026-12-07 note](../notes/2026-12-07-release-year-reissues.md).

## Amended, 2026-12-07: the source's own facts win, the cover included

MusicBrainz only fills what the source lacks, field by field. The cover was the exception: it
replaced a YouTube track's embedded picture on screen. A file's own embedded cover now always wins
(Boys Noize – *Sireneh*, `I-S_KVXMyjg`, carries a 544 by 544 picture and shows it), and the
MusicBrainz cover is shown only where none of the track's files carries a picture. The album, year
and label in a file's tags win when present, as before; MusicBrainz fills only the empty ones, and
a blank label tag counts as empty. StemForge writes yt-dlp's album and year into new downloads, so
those tags are expected on them and the fill narrows to what a download lacks.

## Amended, 2026-12-07: only a roughly square picture counts as a cover, and a kept fill is re-checked

- **A cover is roughly square.** A file's embedded picture wins over the MusicBrainz cover only when
  its width over height is within **0.9 to 1.1** (measured from the extracted picture's header). A
  plain YouTube download's only picture can be the 16:9 video thumbnail; that is not a cover, so the
  MusicBrainz cover wins over it. With no MusicBrainz cover, the thumbnail still shows. A picture
  whose size cannot be read counts as square. The tolerance is a guess, not a measurement.
- **A kept cover remembers what it was chosen from.** Next to the kept picture the cache stores the
  stamps of every file (the audio files and the filled cover) that were looked at. A different list,
  or none recorded (every cover kept before this change), looks again, once. So a MusicBrainz cover
  kept before the embedded cover won (Sireneh, `I-S_KVXMyjg`) gives way, while a track whose audio
  has no usable picture is not probed on each request.

## Amended, 2026-12-23: the year is the earliest of the source's and MusicBrainz's, and no label is filled

**The year** is the earliest release year among what the source said, the year tags of the track's
files and the fill. A tie goes to the source. An upload date is not a release year, and a year before
1890 or past next year is dropped. This replaces "the source wins" for the year only; album, label
tag and cover are unchanged. crateside now reads the files' year tag, so a year StemForge writes into
a YouTube download counts.

Measured on 2026-12-23 over the 596 YouTube uploads in Bamo's library, with `stemforge-cli fill-tags
--dry-run` for yt-dlp's year and the ledger for MusicBrainz's: 337 have both, 256 agree and 81
differ. 215 have only yt-dlp's year, 19 only MusicBrainz's, 25 neither. On the 62 differing songs
whose year is well known (judged from general knowledge, not a second database):

| rule | exact | within a year | off by 5 or more |
|---|---|---|---|
| earliest of the two | 45 | 54 | 5 |
| yt-dlp first | 33 | 46 | 12 |
| MusicBrainz first | 24 | 39 | 16 |

yt-dlp errs late on remasters and compilations (N.W.A – *Straight Outta Compton*, `9OJStAZz1bc`:
2002 against 1988); MusicBrainz errs late when the length match lands on a reissue (Chamillionaire –
*Ridin'*, `F_TuSBUXgmE`: 2020 against 2005). Neither often errs early. Where it does, a later version
is dated by its original (Gloria Gaynor's 1982 *Never Can Say Goodbye* as 1974).

**No label is taken from MusicBrainz**, asked for or shown; a label tag in a file still shows. 285 of
356 matched library songs had one. Most of a sample of 40 were plausible, some were a licensee or a
parent company, and under an unchanged rule 92 of 436 recordings gave a different earliest release a
few days after the fill (2026-12-07), so the label moves with MusicBrainz's data. Nobody needs it
enough to check it. The ledger's `Label` column stays, unwritten.

## Amended, 2026-12-28: a year the user typed wins

[ADR 0131](0131-crateside-owns-the-mechanical-tags-and-the-user-owns-the-descriptive-ones.md) makes
a file's year descriptive. A year the user typed into a file is shown, whatever the source and
MusicBrainz say, an earlier year included; several typed years give the earliest.

A file does not say who wrote its year, so crateside records the years that were written without the
user, by the source the file names (the ledger's `TrackYears` table):

- **A download or a separation** adds the years of the files it has just written.
- **A track with no record** whose files are already in the library or Staging is recorded with the
  years they carry then. Those include anything written before this amendment, by the download, by
  `stemforge-cli fill-tags` or by hand, and none of them can be told apart.

A file's year is the user's when its track has a record, the year is not in it, and either the record
was made as the files arrived or it holds some year. So on a track that was already there with no
year at all, a year that appears is not taken for the user's: a tag-filling run would look the same.
A file that names no source is never taken to carry a typed year. No file is changed by any of this.
