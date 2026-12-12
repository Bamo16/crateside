# Hooktheory page history: what contributors changed, and what the pages did after import

*Note, 2026-12-09, frozen. A measurement, no design. Figures are **MEASURED** unless tagged.
Scripts: `scripts/hooktheory_page_drift.py` (the current pages, without login) and
`scripts/hooktheory_history.py` (the history, with a logged-in session). The first run of this note
found the history pages login-gated and could not measure them; a second run, with a logged-in
session, did.*

## Headline

- **Every section of 245 ledger pages was read, 3,084 of 3,151 versions** (98%): 631 sections, 388
  distinct editors. 38 versions on 20 late-alphabet pages were not read because the session ended
  (below), and 29 old versions have no score to read.
- **Key is the most contested field after chords and melody.** 108 of 245 pages (44%) and 181 of 631
  sections (29%) ever changed key, in **431 changes**. 178 of those 431 (41%) return the section to
  a key it already had in an earlier version: edit wars and reverts, not progress.
- **The maintainer's reading holds for the flips themselves and is incomplete as a rule.** A flip
  within one collection did not, in itself, move a section out of its collection in 69 of 91 sections
  that had one. But 22 of those 91 later left it, and **more than half of all key changes (234 of 431) go to
  another collection or to a non-diatonic scale**, so a page that has flipped within a collection is
  not thereby a page whose collection is settled. Detail in item 3.
- **After crateside imported them, 36 of 245 pages (15%) got a new version** (102 versions); the
  key moved on 4 of those pages (6 changes). Three current verdicts rest on a reading that has since
  changed: *Ready to Go*, *Caramelldansen (Speedy Mixes)* (both found before) and *Lollipop* (a
  one-step mode change in one section).

## How crateside reads a page today

- **Current page**: `GET hooktheory.com/theorytab/view/<artist>/<song>`. The page is a Next.js app;
  the song object sits in the `self.__next_f.push([...])` flight payload, found by the anchor
  `"sections":[{"wikiHash"` (`HooktheoryPageReader` in `HooktheoryTab.cs`; the Python mirror is
  keydetect-harness `scripts/hooktheory.py`). It holds, per section: `name`, `hash`, `wikiHash`,
  `key`, `scale`, `tempo`, `meter`, `rel` (the progression), `pctChord`, `pctMelody`, `historyHref`;
  and per song: `contributors.names`, `contributors.lastEditor` (`{name, date}`, epoch ms),
  `youTubeID`, `sectionStats`.
- **Per-section score**: `GET api.hooktheory.com/v1/songs/public/<hash>?fields=ID,xmlData,song,jsonData`,
  no login. `jsonData` is the Hookpad score: `keys` (tonic, scale, beat), `tempos`, `meters`, `chords`,
  `notes`, `youtube` (id, `syncStart`, `syncEnd`). The same route answers for the hash of **any
  past version**, so old scores are public once the hash is known; the hash is the part behind the
  login.
- **Fetching**: `scripts/page_refresh.cs` (`HostSpacing`, one request a second per host, stops on
  403/429/5xx). A page costs 1 + one request per section.

## What the history pages hold (login needed)

- **`/theorytab/history/<artist>/<song>/<section>`**: answers 200 with a session, `307` to
  `/login?next=...` without. **Any section slug returns every section's list**, so one request per
  song covers the whole song. In the page's flight payload, `sectionGroups[]` holds per section a
  `versions[]` list: `num`, `hpId` (the version id), `date` (`YYYY-MM-DD HH:MM:SS`), `editor`,
  `editorDeleted`, `comment` (`"null"` when empty) and `isCurrent`.
- **`/theorytab/version/id/<hpId>`**: the version's own song `hash` (also in the "Edit from this
  version" link: `idOfWiki`, `idOfSong`), `youTubeID`, the editor and date, "Newer/Older" links. It
  carries no key, BPM or chords; those come from the score API with the version's hash. A version
  costs two requests: the page (login), then the API (none).
- A version's score is the whole Hookpad document, so **every field a contributor edits is
  readable per version**: key list, tempos, meters, chords, melody, the video id and its sync times.
- Versions numbered 1..N per section; the newest is `isCurrent`. A section is its own list of
  versions, so "a section was added" is a new list whose version 1 is later than the page's first
  edit. A removed section cannot be seen (it would be absent from the list).
- A few versions have no score hash on their page (29 old versions, 2015 to 2026): nothing to read.

## What logging in involved

- A logged-in session's `Cookie` header, sent to `www.hooktheory.com` only, with a browser-like
  User-Agent; the score API needs no login and was never sent the cookie. Nothing from the session
  was saved (only parsed fields).
- **How long it lasts**: the session answered for about an hour of steady requests, one a second
  (roughly 14:20 to 15:15 local): it dropped once for a single request (a redirect to login on one
  version, fine on retry) and about 13 minutes of requests later redirected every history and version page to
  `/login` (a `307`, no 401/403). The same login had held in the browser for one to two months
  before this run, and the browser was logged out afterwards too, so the end was most likely
  triggered by the volume of requests, not by the session's age. A full re-read of this size would
  likely need to go slower, or be split across days.
- No 403, 429 or 5xx happened in any request.

## What a contributor can change

Everything in the Hookpad score, on a per-section basis, with a comment. Counted between consecutive
versions of one section (2,467 pairs among the 3,084 versions read; one version can change several):

| changed | pairs |
|---|---|
| chords | 1,576 |
| melody | 1,513 |
| video sync (start or end) | 517 |
| BPM | 494 |
| key (opening key or key list) | 431 |
| video (another YouTube id) | 186 |
| meter | 78 |
| nothing visible in the score (comment only, or fields not compared) | 148 |

The BPM changes (494) by size: within 5% 349; 5% to 25% 65; **half or double time 38**; 25% or more
33; first tempo kept and the list changed 9. Sections: 280 of 631 were created more than a day after
their page's first version. Versions come with a comment 58% of the time (1,786 of 3,084). Editors
per page: 1 on 45 pages, 2 to 5 on 111, six or more on 83; the five most active editors made 882
versions (29%); 5 versions are by deleted accounts.

Most common combinations: chords alone 433; melody alone 323; chords and melody 296; key with chords
and melody 224 (a key change is usually a re-transcription, not a relabel); chords, melody and sync
133; BPM, chords, melody and sync 77.

## Key changes (item 2)

Versions with no key in the score (29, blanked) are skipped. Of 631 sections, **181 ever changed
key, on 108 of 245 pages, 431 changes in all**:

| kind of change (opening key, version to the next) | changes |
|---|---|
| same collection (relative major/minor, or another mode of the same seven notes) | 190 |
| other collection, 1 step on the circle of fifths (the scales differ by one note) | 95 |
| other collection, 2 steps | 29 |
| other collection, 3 or more steps | 91 |
| non-diatonic scale on one side (harmonic minor, phrygian dominant) | 19 |
| opening key kept, a later key in the list changed | 7 |

| key changes in one section | sections |
|---|---|
| 1 | 83 |
| 2 | 43 |
| 3 | 18 |
| 4 | 15 |
| 5 to 9 | 21 |
| 11 | 1 |

178 of the 431 changes return a section to a key it already had. Comparing each section's first
keyed version with its current one (486 sections with two or more): **356 have the same opening
key**, 53 sit in another key of the same collection, 41 one step away, 1 two steps, 22 three or
more, 13 non-diatonic.

## Within one collection or another (item 3)

The maintainer's reading to test: *flips within one collection make the tonic ambiguous but confirm
the collection, so they should not lower confidence in the Camelot number; flips to other collections
are different evidence.*

- **What fits.** *Stay*: every flip in all three sections is Bb minor and Db major, one collection
  (Db). Verse 1 to 9 alternate Bb minor, Db major, Bb minor, ..., and the newest edit (2026-12-02)
  says "This song is in Db major, not Bb minor"; the page now states Db major. Of the 91
  sections with at least one same-collection flip, **69 kept one collection across every version**.
  *Around the World*: A minor, E dorian, E minor, A dorian, G major, all one collection (G).
- **What contradicts or qualifies it.**
  1. **22 of the 91 sections later left the collection** (listed in the second table below), so a
     within-collection flip is not by itself a sign that the collection is confirmed. Examples:
     *Get Lucky* verse (F# minor / B dorian flips, then C mixolydian and F# locrian in between),
     *Closer* chorus (Ab major / F minor, then Db major), *Tik Tok* verse (F major, Bb dorian, D
     minor, C major), *Bohemian Rhapsody* lead-out (D major, A major, Eb major).
  2. **Other-collection changes are as common as same-collection ones** (215 against 190), and
     95 of them differ by one note only (minor to dorian, major to mixolydian on the same tonic, or the
     neighbouring collection): the Camelot number moves one step on the wheel in those, not a different
     key family. Editors state it themselves ("Changed key to G dorian because I don't hear any
     E-flats", "reverted vandalism again").
  3. **Reverts dominate.** 41% of all changes restore an earlier key, and several pages swing between
     collections on purpose (*Heaven Is a Place on Earth* chorus: E major, F minor, E major on one day, then
     Db major, E major on another). One flip is not a measurement of ambiguity; it can be vandalism or a one-person
     disagreement. The reading's rule is not contradicted for flips that stayed within
     one collection (69 of 91 sections).

Sections that had a same-collection flip and later left the collection (22 of 91; `v<n> key`):

- evanescence/bring-me-to-life Bridge: v1 G major v2 E minor v3 E minor v4 E harmonicMinor v5 E harmonicMinor v6 E harmonicMinor
- beyonce/crazy-in-love-ft-jay-z Chorus: v1 D dorian v2 G dorian v3 G dorian v4 G dorian v5 G dorian v6 D minor v7 D minor v8 D minor
- bts/dynamite Chorus: v1 E major v2 Db minor v3 E major v4 Db minor v5 E major v6 E mixolydian v7 Db phrygian v8 E mixolydian v9 E major
- bts/dynamite Chorus Lead-Out: v1 Db minor v2 E mixolydian v3 Db phrygian v4 E lydian v5 E major
- daft-punk/around-the-world Verse: v1 A minor v2 E dorian v3 E minor v4 E minor v5 E minor v6 E minor v7 A dorian v8 A dorian v9 A dorian v10 A dorian v11 A dorian v12 A dorian v13 A dorian v14 A dorian v15 G major
- daft-punk/around-the-world Chorus: v1 E dorian v2 E minor v3 E minor v4 E minor v5 E minor v6 E minor v7 E minor v8 G major
- daft-punk/get-lucky Verse: v1 F# minor v2 F# minor v3 B dorian v4 B dorian v6 B dorian v7 B dorian v10 F# minor v11 B dorian v12 B dorian v13 B dorian v14 B dorian v15 C mixolydian v16 B dorian v17 F# minor v18 F# minor v19 B dorian v20 F# minor v21 B dorian v22 B dorian
- daft-punk/get-lucky Pre-Chorus and Chorus: v1 F# minor v2 F# minor v3 F# minor v4 B dorian v5 B dorian v6 B dorian v7 B dorian v8 B dorian v9 F# minor v10 B dorian v11 B dorian v12 B dorian v13 B dorian v14 F# locrian v15 B dorian v16 B dorian v17 B dorian v18 B dorian v19 F# minor v20 B dorian
- daft-punk/get-lucky Outro: v1 F# minor v2 B dorian v3 B dorian v4 B dorian v5 F# minor v6 B dorian v7 B dorian v8 B dorian v9 B dorian v10 F# minor v11 B dorian v12 B dorian v13 B minor v14 B dorian v15 B dorian v16 E mixolydian v17 B dorian v18 B dorian v19 F# minor v20 B dorian
- deadmau5/the-veldt Intro: v1 A major v2 A major v3 F# major v4 A major v5 E mixolydian v6 A major
- iggy-azalea/fancy Chorus: v1 Bb major v2 Eb major v3 Eb major v4 Eb major v5 Eb major v6 Eb major v7 C minor v8 C minor v9 C minor v10 C minor v11 C minor v12 C minor
- kesha/tik-tok Verse: v1 F major v2 F major v3 Bb dorian v4 Bb dorian v5 F major v6 D minor v7 D minor v8 C major v9 C major v10 D minor v11 D minor v12 D minor v13 D minor
- kesha/tik-tok Chorus: v1 F major v2 F major v3 F major v4 F major v5 D minor v6 D minor v7 C major v8 C major v9 D minor v10 C major v11 D minor
- mc-hammer/u-cant-touch-this Instrumental: v1 D dorian v2 A minor v3 A minor v4 A minor v5 Bb mixolydian v6 A minor
- muse/hysteria Verse: v1 C major v2 C major v3 C major v4 A minor v5 A harmonicMinor
- olivia-rodrigo/drivers-license Outro: v1 G minor v2 Bb major v3 F major v4 G minor v5 Bb major v6 Bb major
- queen/bohemian-rhapsody Chorus Lead-Out: v1 D major v2 A major v3 A major v4 A major v5 A major v6 Eb major/A major v7 C minor/A major v8 Eb major/A major v9 Eb major/A major v10 Eb major v11 Eb major
- soundgarden/black-hole-sun Chorus Lead-Out: v1 Ab dorian v2 Ab dorian v3 Ab dorian v4 Ab dorian v5 Eb minor v6 Ab dorian v7 G dorian v8 Ab dorian v9 G dorian v10 Ab dorian v11 Ab dorian v12 Ab dorian v13 Ab dorian v14 Ab dorian
- stevie-wonder/superstition Chorus: v1 Eb minor v2 B lydian v3 Eb minor v5 Eb minor v6 Eb minor v7 Eb dorian v8 Eb dorian v9 Eb dorian v10 Eb dorian v11 Eb dorian
- the-chainsmokers/closer-ft-halsey Pre-Chorus: v1 Ab major v2 Ab major v3 Ab major v4 F minor v5 Ab minor v6 Ab major v7 F minor v8 Db major v9 Ab major v10 Ab major
- the-chainsmokers/closer-ft-halsey Chorus: v1 Ab major v2 Ab major v3 Ab major v4 Ab major v5 F minor v6 Ab major v7 F minor v8 Db major v9 Ab major v10 Ab major v11 Ab major v12 Ab major
- travis-scott/sicko-mode Solo 1: v1 Ab phrygian v2 Ab phrygian v3 Db minor v4 Db minor v5 Db phrygian v6 Ab phrygian v7 Ab phrygian v8 Ab phrygian v9 Ab phrygian v10 Ab phrygian v11 D phrygian v12 D phrygian v13 D phrygian v14 Db phrygian v15 Db phrygian v16 Db minor v17 Db phrygian v18 Db phrygian v19 Db phrygian v20 Db phrygian

The 234 changes to another collection or a non-diatonic scale are in the appendix, individually.

## After the ledger first cited a page (item 4)

| | count |
|---|---|
| pages cited by the ledger | 245 |
| pages with a version after the ledger first cited them | **36 (15%)** |
| versions after first citation | 102 |
| days from first citation to the first later version | median 42, max 100 |
| key changes after first citation | 6, on 4 pages |
| of those: same collection / other, 1 step / other, 2 steps / other, 3+ steps | 2 / 1 / 1 / 2 |

(The previous run's "37 pages edited after first citation" used the page's last-edit date; this run
counts versions.)

**Latest verdicts whose cited page changed key after the run** (3):

| song | verdict | confidence | decided by | run | reading at the run | reading now | kind |
|---|---|---|---|---|---|---|---|
| Republica, Ready to Go | D Ionian | High | Judge | 2026-08-10 | Chorus: D mixolydian | Chorus: D minor | other collection, 2 steps |
| Caramella Girls, Caramelldansen (Speedy Mixes) | F# Ionian | High | Judge | 2026-09-27 | Verse, Chorus: F# major | Intro, Verse, Chorus: Eb major | other collection, 3+ steps |
| Lil Wayne, Lollipop | D Aeolian | High | Judge | 2026-09-11 | Chorus: D minor | Chorus: D dorian (other sections D minor) | other collection, 1 step |

*Lollipop* was not found before: one chorus changed from D minor to D dorian after the run; the other
three sections stayed D minor and the verdict is D Aeolian.

**Ready to Go**, full history (one section; the page's only section):

| v | date | editor | key | BPM | video | comment |
|---|---|---|---|---|---|---|
| 1 | 2017-05-12 | MJacquelinae | D minor | 126 | 5yOCrXC8G3g | Dsus2 ought to be a barre chord. |
| 2 | 2020-01-30 | Vaz123 | D minor | 126 | 5yOCrXC8G3g | rests |
| 3 | 2024-06-05 | MusicEndorser3546 | D minor | 130 | 5yOCrXC8G3g | |
| 4 | 2026-02-22 | Nickyguns05 | D mixolydian | 130 | 5yOCrXC8G3g | changed key to D Mixolydian |
| 5 | 2026-08-16 | saverofthewo | D minor | 130 | 5yOCrXC8G3g | changed the chords and melody to be more accurate |

The run on 2026-08-10 read v4 (D mixolydian); six days later v5 put it back to D minor with new
chords and melody. The verdict (D Ionian, High) rests on the v4 reading.

**Caramelldansen (Speedy Mixes)**, full history (the page's three sections; the Intro is new):

| section | v | date | editor | key | BPM | video | comment |
|---|---|---|---|---|---|---|---|
| Intro | 1 | 2026-09-30 | eljest | Eb major | 138 | 8INsFwQV6tc | |
| Verse | 1 | 2018-03-25 | WaywardChronicler | F# major | 161 | zvq9r6R6QAY | |
| Verse | 2 | 2026-09-30 | eljest | Eb major | 138 | 8INsFwQV6tc | Corrected to original version of the song, file the remix as "Caramell... |
| Chorus | 1 | 2014-12-06 | mforssner | F# major | 164 | zvq9r6R6QAY | |
| Chorus | 2 | 2026-09-30 | eljest | Eb major | 138 | 8INsFwQV6tc | Corrected to original version of the song |

The run on 2026-09-27 read the speedy mix (F# major, 161 to 164 BPM, the remix's video); three days
later the page was changed to the original song (Eb major, 138 BPM, another video) and the remix was to
be filed as its own page. **The page now describes another recording**, so the verdict (F# Ionian) now
sits on a page about a different track; the BPM, key and video all changed together.
Only key changes were matched to verdicts; the other changes after citation (102 versions) are in
the table above. No re-judge is asked for here.

## What else changes (item 5)

See "What a contributor can change" for counts. In short: chords and melody are edited in 64% and
61% of version pairs, sync (start or end) in 21%, BPM in 20%, video in 8%, key in 17%, meter in 3%.
The BPM changes include 38 half or double time; the others are mostly refinements within 5%.

## Fetch: what was run

| | |
|---|---|
| history pages (one per song, 251 URLs: 245 answered, 6 not found) | 251 requests, 250 s |
| version pages (login) + score API (no login) | 3,113 versions, about 6,200 requests |
| total requests (incl. probes) | about 6,470 |
| wall time of the fetch | about 56 minutes, one request a second per host |
| stopped by | the session ending (redirect to login), not by a 403, 429 or 5xx |
| not read | 38 versions on 20 pages (late in the alphabet), plus 29 with no score |

The ledger copy was read, never written; the page and score files are scratch and were deleted
(no HTML was kept). Raw outputs are not committed; `hooktheory_history.py` reproduces them (`history`,
`versions`, `analyze`, `show`).

## Earlier results of the anonymous run (still valid)

The current-page comparison of the previous run (251 URLs, 245 live, 882 requests) stands: 37 pages
edited after the ledger first cited them by last-edit date; two verdicts then flagged (*Ready to Go*,
*Caramelldansen*), a third (*Lollipop*) added above. Of the 245 pages, **40 state different keys in
different sections: 7 within one collection, 33 across more than one**; 10 have a score that changes
key inside a section. A page whose sections disagree across collections is common (14%).

## Appendix: key changes to another collection, or to a non-diatonic scale

`other collection, n steps` counts steps on the circle of fifths between the two collections;
the comment is the editor's own.

| page | section | versions | date | editor | change | comment |
|---|---|---|---|---|---|---|
| evanescence/bring-me-to-life | Bridge | v3>v4 | 2022-11-14 | Stational | E minor > E harmonicMinor | fixed key |
| 2pac/california-love | Chorus | v1>v2 | 2024-05-11 | deleted | G mixolydian > G minor | G minor. |
| 2pac/california-love | Chorus | v5>v6 | 2024-08-04 | deleted | G minor > G dorian | Changed key to G dorian because I don’t hear any E-flats |
| 2pac/california-love | Intro | v2>v3 | 2024-05-11 | deleted | G mixolydian > G minor | G minor. |
| 2pac/california-love | Intro | v3>v4 | 2024-05-12 | chicknz | G minor > G mixolydian | accidentals, chords |
| 2pac/california-love | Intro | v4>v5 | 2024-06-06 | deleted | G mixolydian > G minor | It is NOT in G Mixolydian |
| 2pac/california-love | Intro | v8>v9 | 2024-08-04 | deleted | G minor > G dorian | Changed key to G dorian because I don’t hear any E-flats |
| 2pac/changes | Chorus | v3>v4 | 2025-09-25 | keiraabanks | G major > G mixolydian | Changed the key to G Mixolydian and changed E7sus2 chords to |
| adele/someone-like-you | Verse | v1>v2 | 2014-05-31 | lind1997 | A major > C major | Faster |
| adele/someone-like-you | Verse | v2>v3 | 2014-08-25 | mforssner | C major > A major | Changed key to A major and fixed the melody |
| adele/someone-like-you | Verse | v7>v8 | 2016-04-13 | tomassamot | A major > G major | somone l yu adele |
| adele/someone-like-you | Verse | v8>v9 | 2017-03-14 | mforssner | G major > A major | Changed the key back to A major |
| adele/someone-like-you | Verse | v11>v12 | 2018-07-13 | Leslieann08 | A major > F major | made the beats faster and changed it to F major. |
| adele/someone-like-you | Verse | v12>v13 | 2018-09-24 | mforssner | F major > A major | reverted vandalism again |
| azealia-banks/212 | Chorus | v2>v3 | 2026-08-06 | ktchiqwatt | F# minor > F# dorian | changed to Dorian, made small adjustments to melody |
| backstreet-boys/everybody | Chorus | v1>v2 | 2022-11-17 | Stational | Bb minor > Bb harmonicMinor | fixed key!!!!!!! keeyz nuts!!! |
| backstreet-boys/everybody | Instrumental | v2>v3 | 2022-11-17 | Stational | Bb minor > Bb harmonicMinor | fixed keyyyyyyyyyyy :) :) :) :) :) :) :) :) :) :) :) :) :) : |
| backstreet-boys/everybody | Verse and Pre-Chorus | v1>v2 | 2024-02-11 | WhizzoLightred | Bb harmonicMinor > Bb minor/Bb harmonicMinor | I corrected some of the notes and chords. |
| beastie-boys/sabotage | Bridge | v2>v3 | 2026-09-09 | Nickyguns05 | Ab minor > Ab dorian | Dorian mode |
| beastie-boys/sabotage | Instrumental | v2>v3 | 2026-09-09 | Nickyguns05 | Ab mixolydian > Ab dorian | changed mode to dorian and chords to i7sus4 |
| beastie-boys/sabotage | Intro | v1>v2 | 2026-09-09 | Nickyguns05 | Ab mixolydian/Ab dorian > Ab dorian | Dorian mode and changed majority of chords to a i7sus4 |
| belinda-carlisle/heaven-is-a-place-on-earth | Chorus | v2>v3 | 2022-10-16 | Jefd | E major > F minor |  |
| belinda-carlisle/heaven-is-a-place-on-earth | Chorus | v3>v4 | 2022-10-16 | Jefd | F minor > E major |  |
| belinda-carlisle/heaven-is-a-place-on-earth | Chorus | v4>v5 | 2023-02-02 | justindiaz | E major > Db major |  |
| belinda-carlisle/heaven-is-a-place-on-earth | Chorus | v5>v6 | 2023-02-02 | Quentin136 | Db major > E major | no |
| belinda-carlisle/heaven-is-a-place-on-earth | Verse and Pre-Chorus | v3>v4 | 2023-02-02 | justindiaz | E major/D major > Db major |  |
| belinda-carlisle/heaven-is-a-place-on-earth | Verse and Pre-Chorus | v4>v5 | 2023-02-02 | Quentin136 | Db major > E major/D major | no |
| beyonce/crazy-in-love-ft-jay-z | Chorus | v1>v2 | 2015-08-18 | ktchiqwatt | D dorian > G dorian | changed to D Dorian and redid the chords. Still not sure if  |
| beyonce/love-on-top | Chorus | v1>v2 | 2023-04-02 | WhizzoLightred | Db major > C major | Put the chorus in the right key |
| beyonce/single-ladies | Chorus | v1>v2 | 2021-09-28 | jackscores01 | E major > E mixolydian | This song is in Mixolydian b6 which isn't an option, so I ma |
| bomfunk-mcs/freestyler | Intro | v2>v3 | 2015-12-02 | jaqu | E minor > E dorian | Changed to E-Dorian VII-IV-i |
| britney-spears/toxic | Chorus | v4>v5 | 2014-08-29 | ipidev | C minor > G minor | Transposed to gm to avoid the supermode bass glitch on the D |
| britney-spears/toxic | Chorus | v5>v6 | 2015-01-19 | Quaeria | G minor > C minor | Changed Cm7(b5)/Gb - G7/F into Ab - G7. Changed key signatur |
| britney-spears/toxic | Pre-Chorus | v2>v3 | 2022-03-15 | Stational | C minor > C dorian | fixed key label |
| bruno-mars/uptown-funk | Chorus | v6>v7 | 2023-09-25 | deleted | D dorian > D minor |  |
| bruno-mars/uptown-funk | Chorus | v7>v8 | 2023-12-23 | deleted | D minor > D dorian |  |
| bruno-mars/uptown-funk | Intro and Verse | v1>v2 | 2018-08-29 | townplanner1989 | F minor > D dorian | replaced Intro and Verse |
| bruno-mars/uptown-funk | Intro and Verse | v2>v3 | 2023-09-25 | deleted | D dorian > D minor |  |
| bruno-mars/uptown-funk | Intro and Verse | v3>v4 | 2023-09-25 | Quentin136 | D minor > D dorian | reverted |
| bts/dynamite | Chorus | v5>v6 | 2024-02-02 | deleted | E major > E mixolydian | Changed scale from major to Mixolydian because E Mixolydian  |
| bts/dynamite | Chorus | v8>v9 | 2024-05-03 | Quentin136 | E mixolydian > E major | E major |
| bts/dynamite | Chorus Lead-Out | v1>v2 | 2024-02-02 | deleted | Db minor > E mixolydian | Changed scale from C# minor to E Mixolydian as it changes in |
| bts/dynamite | Chorus Lead-Out | v3>v4 | 2024-05-03 | deleted | Db phrygian > E lydian | ok I changed it to E lydian for real this time |
| bts/dynamite | Chorus Lead-Out | v4>v5 | 2024-05-03 | Quentin136 | E lydian > E major | I don't get why you're constantly repeating something I said |
| caramell/caramelldansen | Chorus | v1>v2 | 2026-09-30 | eljest | F# major > Eb major | Corrected to original version of the song |
| caramell/caramelldansen | Verse | v1>v2 | 2026-09-30 | eljest | F# major > Eb major | Corrected to original version of the song, file the remix as |
| carly-rae-jepsen/call-me-maybe | Chorus | v18>v19 | 2017-10-30 | kcxlo99 | G major > F major | call me baby |
| carly-rae-jepsen/call-me-maybe | Chorus | v19>v20 | 2017-10-31 | aylictal | F major > G major | reverting tab back to most previous edit.  kcxlo99 is corrup |
| carly-rae-jepsen/call-me-maybe | Chorus | v25>v26 | 2023-03-06 | Jasperdiaz | G major > C major |  |
| carly-rae-jepsen/call-me-maybe | Chorus | v26>v27 | 2023-03-06 | Quentin136 | C major > G major | go away |
| childish-gambino/redbone | Chorus | v2>v3 | 2019-07-03 | minorityofthemajor | Eb minor > D minor | again it is in d minor not d sharp |
| childish-gambino/redbone | Chorus | v3>v4 | 2022-01-30 | Stational | D minor > Eb minor | fixed key |
| childish-gambino/redbone | Chorus | v8>v9 | 2026-06-27 | RachC | Eb minor > D minor | New YouTube video, changed the key to D minor, which is the  |
| childish-gambino/redbone | Intro | v1>v2 | 2019-07-03 | minorityofthemajor | Eb minor > D minor | it is in d minor not d sharp minor |
| childish-gambino/redbone | Intro | v6>v7 | 2022-01-30 | Stational | D minor > Eb minor | fixed key |
| childish-gambino/redbone | Intro | v8>v9 | 2026-06-27 | RachC | Eb minor > D minor | New YouTube video, changed the key to D minor, the one Redbo |
| childish-gambino/redbone | Verse | v2>v3 | 2026-06-27 | RachC | Eb minor > D minor | New YouTube video, changed the key to D minor, which is the  |
| crystal-waters/gypsy-woman | Chorus | v3>v4 | 2020-10-11 | ethxn | A minor > D minor | oh right this is in D minor lol |
| daft-punk/around-the-world | Chorus | v1>v2 | 2017-05-14 | aylictal | E dorian > E minor | ibid. |
| daft-punk/around-the-world | Verse | v1>v2 | 2017-05-14 | aylictal | A minor > E dorian | inclined to also make this dorian although the IV is ambiguo |
| daft-punk/around-the-world | Verse | v2>v3 | 2017-05-14 | aylictal | E dorian > E minor | saving as minor. |
| daft-punk/get-lucky | Outro | v12>v13 | 2023-02-23 | justindiaz | B dorian > B minor |  |
| daft-punk/get-lucky | Outro | v13>v14 | 2023-03-29 | Quentin136 | B minor > B dorian | I had no idea one of the Jefd clones ever defaced this. Path |
| daft-punk/get-lucky | Pre-Chorus and Chorus | v13>v14 | 2024-06-11 | deleted | B dorian > F# locrian |  |
| daft-punk/get-lucky | Pre-Chorus and Chorus | v14>v15 | 2024-06-11 | deleted | F# locrian > B dorian |  |
| daft-punk/get-lucky | Verse | v14>v15 | 2024-06-11 | deleted | B dorian > C mixolydian |  |
| daft-punk/get-lucky | Verse | v15>v16 | 2024-06-11 | deleted | C mixolydian > B dorian |  |
| deadmau5/the-veldt | Intro | v2>v3 | 2015-03-29 | Arko | A major > F# major | Just a different scale, to see what it looks like. |
| deadmau5/the-veldt | Intro | v3>v4 | 2015-03-29 | tnorris | F# major > A major |   |
| dr-dre/still-dre | Chorus Lead-Out | v2>v3 | 2024-04-09 | deleted | A minor > Bb minor | cm11b5b9 is really just bbm/c. Bb minor |
| dr-dre/still-dre | Chorus Lead-Out | v3>v4 | 2024-10-09 | monke23 | Bb minor > A minor | corrected key. its A minor pitched up, not Bb minor pitched  |
| dr-dre/still-dre | Instrumental | v4>v5 | 2014-11-24 | tnorris | Bb minor > A minor | Changed key |
| dr-dre/still-dre | Instrumental | v8>v9 | 2020-06-26 | Vaz123 | A minor > Bb minor | tempo, Bb minor, chords [it sounds closer to Bb minor to me  |
| dr-dre/still-dre | Instrumental | v10>v11 | 2023-03-09 | DisplayName | Bb minor > A minor | Changed the key and synced the video |
| dr-dre/still-dre | Instrumental | v12>v13 | 2024-04-09 | deleted | A minor > Bb minor | Bass; Bb minor |
| dr-dre/still-dre | Instrumental | v13>v14 | 2024-10-09 | monke23 | Bb minor > A minor |  |
| dr-dre/whats-the-difference | Instrumental | v1>v2 | 2024-10-09 | monke23 | F# minor > B minor |  |
| ellie-goulding/salt-skin | Solo | v1>v2 | 2022-06-02 | Stational | C minor > C harmonicMinor | it's so EASYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYYY |
| ellie-goulding/salt-skin | Solo | v2>v3 | 2022-06-03 | Quentin136 | C harmonicMinor > C minor |  |
| ellie-goulding/salt-skin | Solo | v3>v4 | 2022-06-03 | Quentin136 | C minor > C harmonicMinor | Changed key to C harmonic minor |
| eminem/the-real-slim-shady | Instrumental | v8>v9 | 2022-03-31 | Stational | C minor > C harmonicMinor | fixed key and chords |
| eminem/without-me | Intro | v1>v2 | 2024-08-08 | JerichoScott | F# minor > G minor |  |
| eminem/without-me | Verse | v1>v2 | 2024-08-08 | JerichoScott | F# minor > G minor |   |
| foo-fighters/learn-to-fly | Chorus | v2>v3 | 2020-11-28 | Vaz123 | B major/B minor/B major > B mixolydian | fixed a ton of stuff [sdf n ] |
| iggy-azalea/fancy | Chorus | v1>v2 | 2014-06-09 | Yuume | Bb major > Eb major | Changed the key, melody and chords. |
| jay-z-and-alicia-keys/empire-state-of-mind | Chorus | v1>v2 | 2014-07-30 | socsy | Db major > F# major | Changed to F# (Gb) Major to tonicize the 3rd chord in the pr |
| jay-z-and-alicia-keys/empire-state-of-mind | Chorus | v2>v3 | 2014-10-05 | indijinouz | F# major > C major | Transposed |
| jay-z-and-alicia-keys/empire-state-of-mind | Chorus | v3>v4 | 2014-10-05 | indijinouz | C major > F# major | Oops I'm just fixing the change I made. I thought I was work |
| jay-z/dirt-off-your-shoulder | Chorus | v2>v3 | 2026-02-19 | WhizzoLightred | F minor > F dorian |  |
| john-newman/love-me-again | Verse | v1>v2 | 2022-05-29 | Dr_Jackhammer | G minor > G dorian | Converted to parallel dorian |
| kelly-clarkson/since-u-been-gone | Verse | v1>v2 | 2015-01-10 | MalletsGirl | G major > G mixolydian | I think that this section is in mixolydian because of the F  |
| kesha/tik-tok | Chorus | v6>v7 | 2024-05-19 | deleted | D minor > C major | Duplicate page reported! Can you delete this, Hooktheory? |
| kesha/tik-tok | Chorus | v8>v9 | 2026-06-25 | stopmakingmesignintoeverything | C major > D minor |  |
| kesha/tik-tok | Chorus | v9>v10 | 2026-06-28 | brodycrews | D minor > C major |  |
| kesha/tik-tok | Chorus | v10>v11 | 2026-07-30 | InfinityBlaze79 | C major > D minor |  |
| kesha/tik-tok | Instrumental | v1>v2 | 2026-06-28 | brodycrews | D major > D minor | The key is wrong. |
| kesha/tik-tok | Verse | v2>v3 | 2013-08-07 | muck | F major > Bb dorian | TIK TOK EDIT |
| kesha/tik-tok | Verse | v4>v5 | 2013-08-08 | tranceffect | Bb dorian > F major | Reverted back to Hooktheory's original analysis due to recen |
| kesha/tik-tok | Verse | v7>v8 | 2024-05-19 | deleted | D minor > C major | Duplicate page reported! Can you delete this, Hooktheory? |
| kesha/tik-tok | Verse | v9>v10 | 2026-03-14 | DisplayName | C major > D minor |  |
| kongos/come-with-me-now | Intro | v1>v2 | 2022-03-24 | Stational | Eb minor > Eb dorian | fixed key and tempo |
| korn/freak-on-a-leash | Intro | v1>v2 | 2022-05-14 | Artman | G minor > D phrygianDominant | Fixed the chord progression. It seems very complicated to in |
| kotoba-no-puzzle/futari-no-mojipittan | Pre-Chorus and Chorus | v1>v2 | 2022-11-07 | BedrockSolid | B major > A minor/A major | Fixed key from B major to A major, added key change so that  |
| la-bouche/be-my-lover | Bridge | v1>v2 | 2025-09-11 | nero86 | E minor > Db minor | changed key to C# minor, changed the video |
| la-bouche/be-my-lover | Chorus | v1>v2 | 2025-09-11 | nero86 | E minor > Db minor | reduced length to 8 bars (3 bars from intro removed), change |
| lil-wayne/lollipop | Chorus | v3>v4 | 2026-11-03 | fender | D minor > D dorian |  |
| lil-wayne/lollipop | Verse | v1>v2 | 2023-04-25 | WhizzoLightred | C major > D minor | The song is in D minor. |
| linkin-park/burn-it-down | Chorus | v1>v2 | 2018-09-21 | YugGuy | D minor > D dorian | Changed from minor to dorian |
| linkin-park/burn-it-down | Intro | v1>v2 | 2013-12-02 | tnorris | D minor > D dorian | Changed key to d dorian |
| macklemore/thrift-shop | Bridge | v1>v2 | 2022-11-07 | Jefd | Ab dorian > Ab minor |  |
| macklemore/thrift-shop | Bridge | v2>v3 | 2022-11-07 | Quentin136 | Ab minor > Ab dorian | i'm so sick of this guy |
| macklemore/thrift-shop | Chorus | v2>v3 | 2022-11-07 | Jefd | Ab dorian > Ab minor |  |
| macklemore/thrift-shop | Chorus | v3>v4 | 2022-11-07 | Quentin136 | Ab minor > Ab dorian | btw y'all I have emailed the support team asking Jefd to be  |
| macklemore/thrift-shop | Instrumental | v2>v3 | 2022-11-07 | Jefd | Ab dorian > Ab minor |  |
| macklemore/thrift-shop | Instrumental | v3>v4 | 2022-11-07 | Quentin136 | Ab minor > Ab dorian | using this site feels like a chore now because of this Jefd  |
| macklemore/thrift-shop | Instrumental | v5>v6 | 2024-11-19 | JohnCena2 | Ab dorian > Ab minor | and there is NO E# note, so it’s G# natural minor |
| macklemore/thrift-shop | Instrumental | v6>v7 | 2025-01-11 | chicknz | Ab minor > Ab dorian |  |
| madcon/beggin | Chorus | v2>v3 | 2026-01-24 | frtzkng | D minor > D harmonicMinor | Changed C6 to Bb/F and scale to Harmonic Minor |
| madonna/material-girl | Verse | v4>v5 | 2017-06-23 | rxan90 | C major > C mixolydian | C mixol |
| madvillain/all-caps | Instrumental | v1>v2 | 2020-08-28 | ethxn | C minor > Db minor | C#m |
| madvillain/all-caps | Intro | v1>v2 | 2018-01-27 | Ashur4 | Db minor > C minor | Should it be in C or C# ? |
| madvillain/all-caps | Intro | v2>v3 | 2020-08-28 | ethxn | C minor > Db minor | C#m |
| madvillain/all-caps | Intro | v3>v4 | 2020-08-29 | Vaz123 | Db minor > Ab minor | G# minor, removed chords [fyi i didn't mess up the melody an |
| madvillain/all-caps | Intro | v4>v5 | 2026-05-24 | camerabob1 | Ab minor > Db minor |  |
| mc-hammer/u-cant-touch-this | Instrumental | v4>v5 | 2026-06-29 | Jefd4 | A minor > Bb mixolydian |  |
| mc-hammer/u-cant-touch-this | Instrumental | v5>v6 | 2026-06-29 | Cfiore1230 | Bb mixolydian > A minor | Get a job |
| michael-jackson/beat-it | Intro | v8>v9 | 2025-09-13 | MusicEndorser3546 | Eb minor > D major |  |
| michael-jackson/beat-it | Intro | v9>v10 | 2025-09-13 | Baraniscool | D major > G major | changed the key to G Major. |
| miike-snow/genghis-khan | Verse | v1>v2 | 2016-07-27 | LiquidPlutonium | D minor > D dorian | Removed unnecesarry borrowed chords by chaging mode to doria |
| miley-cyrus/party-in-the-usa | Intro | v2>v3 | 2024-01-10 | deleted | F# major > B minor |  |
| miley-cyrus/party-in-the-usa | Intro | v3>v4 | 2024-01-10 | JerichoScott | B minor > F# major |  |
| moby/south-side | Verse | v1>v2 | 2023-12-28 | fender | B major > Db mixolydian |  |
| muse/hysteria | Verse | v4>v5 | 2022-09-09 | Stational | A minor > A harmonicMinor | fixed key |
| muse/time-is-running-out | Bridge | v3>v4 | 2022-10-29 | Stational | A minor > A harmonicMinor | fixed key |
| nelly/hot-in-herre | Intro | v3>v4 | 2024-02-11 | WhizzoLightred | E minor > E phrygian | Phrygian |
| nelly/hot-in-herre | Intro | v4>v5 | 2025-06-13 | PeteD | E phrygian > E minor | The F is best interpreted as a subV chord. |
| nelly/hot-in-herre | Intro | v6>v7 | 2026-04-16 | MusicEndorser3546 | E minor > E dorian | dorian |
| nine-inch-nails/head-like-a-hole | Chorus | v1>v2 | 2026-05-31 | smaybius | E major > E minor | E-minor |
| nine-inch-nails/head-like-a-hole | Chorus | v4>v5 | 2026-10-24 | butteruser7 | E minor > E phrygian | chords and changed scale to Phrygian |
| nine-inch-nails/la-mer | Verse | v1>v2 | 2026-03-25 | camerabob1 | C major > C mixolydian |  |
| nsync/bye-bye-bye | Verse | v4>v5 | 2024-09-03 | nigga | Ab minor > E harmonicMinor |  |
| nsync/bye-bye-bye | Verse | v5>v6 | 2024-09-04 | Quentin136 | E harmonicMinor > Ab minor | reverted |
| olivia-rodrigo/drivers-license | Outro | v2>v3 | 2024-08-12 | abegail | Bb major > F major |  |
| olivia-rodrigo/drivers-license | Outro | v3>v4 | 2024-08-12 | Quentin136 | F major > G minor | lol nope |
| pharrell-williams/happy | Chorus | v2>v3 | 2014-01-19 | Turbo | F minor > F mixolydian | converted to F mixolydian |
| pharrell-williams/happy | Chorus | v12>v13 | 2020-08-31 | PeteD | F mixolydian > F minor | Changed key to F minor. The A natural in the F7 chords is a  |
| pharrell-williams/happy | Intro and Verse | v8>v9 | 2020-03-20 | Vaz123 | F minor > F mixolydian | ibid |
| pharrell-williams/happy | Intro and Verse | v10>v11 | 2020-08-31 | PeteD | F mixolydian > F dorian | Changed key to F Dorian. The A natural in the F7 chords is a |
| pharrell-williams/happy | Verse | v5>v6 | 2017-08-18 | DR54M | F mixolydian > F minor | changed to minor mode |
| pharrell-williams/happy | Verse | v7>v8 | 2020-03-20 | Vaz123 | F minor > F mixolydian | F Mixolydian |
| pharrell-williams/happy | Verse | v8>v9 | 2020-08-31 | PeteD | F mixolydian > F dorian | Changed key to F Dorian. The A natural in the F and F7 chord |
| pixies/where-is-my-mind | Intro | v2>v3 | 2019-11-22 | Bearcat4242 | E major > D minor | Working on an arrangement for this song that'll be presented |
| pixies/where-is-my-mind | Intro | v4>v5 | 2023-04-06 | Artman | D minor > E major | Fixed everything basically. Key, melody, chords, tempo. |
| porter-robinson/language | Pre-Chorus and Chorus | v3>v4 | 2020-08-29 | Vaz123 | F dorian > F# minor | changed it to an actual part in the song [ fsd dfsdfs bnmdfs |
| quad-city-djs/space-jam | Intro | v1>v2 | 2021-08-01 | Stational | B minor > B dorian | fixed key notation |
| queen/bohemian-rhapsody | Bridge | v1>v2 | 2015-08-28 | jtullis | A major > Eb major | Chorus moved here |
| queen/bohemian-rhapsody | Bridge | v5>v6 | 2024-08-10 | Quentin136 | Eb major > A major/Eb major | Edited the bridge so it encompasses the entire "I see a litt |
| queen/bohemian-rhapsody | Chorus Lead-Out | v1>v2 | 2015-08-28 | jtullis | D major > A major | Bridge moved here |
| queen/bohemian-rhapsody | Chorus Lead-Out | v5>v6 | 2024-08-05 | Quentin136 | A major > Eb major/A major | changed this section to the guitar solo |
| republica/ready-to-go | Chorus | v3>v4 | 2026-02-22 | Nickyguns05 | D minor > D mixolydian | changed key to D Mixolydian |
| republica/ready-to-go | Chorus | v4>v5 | 2026-08-16 | saverofthewo | D mixolydian > D minor | changed the chords and melody to be more accurate |
| rob-zombie/superbeast | Intro | v1>v2 | 2015-05-13 | jtullis | Db minor > Ab minor | changed to G# minor, fixed some chords, added melody |
| rob-zombie/superbeast | Intro | v3>v4 | 2022-08-08 | Stational | Ab minor > Ab harmonicMinor | fixed key |
| rob-zombie/superbeast | Intro and Verse | v3>v4 | 2022-11-01 | Stational | Db minor > Db phrygian | fixed key |
| seal/kiss-from-a-rose | Chorus | v3>v4 | 2021-08-29 | Stational | G dorian > G minor |  |
| seal/kiss-from-a-rose | Chorus | v12>v13 | 2026-05-25 | SomeoneWhoMakesMusic | G minor > G mixolydian | Changed mode from Major to Mixolydian as this section is pur |
| seal/kiss-from-a-rose | Chorus | v13>v14 | 2026-05-27 | acruzmusictheorist | G mixolydian > G minor | changed the key |
| seal/kiss-from-a-rose | Intro | v2>v3 | 2015-12-10 | aylictal | G mixolydian > G dorian | dorian. |
| seal/kiss-from-a-rose | Intro | v10>v11 | 2023-11-29 | devaski | G dorian > G minor | Corrected key to G minor borrowing the tonic from the parall |
| seal/kiss-from-a-rose | Intro | v18>v19 | 2026-05-25 | SomeoneWhoMakesMusic | G minor > G mixolydian | Changed mode from Major to Mixolydian. The intro has an impl |
| seal/kiss-from-a-rose | Intro | v19>v20 | 2026-05-27 | acruzmusictheorist | G mixolydian > G minor |  |
| seal/kiss-from-a-rose | Pre-Chorus | v2>v3 | 2025-09-25 | keiraabanks | G phrygianDominant > G minor | Changed from G Phrygian to G minor |
| seal/kiss-from-a-rose | Pre-Chorus | v5>v6 | 2026-05-25 | SomeoneWhoMakesMusic | G minor > G mixolydian/G minor/G mixolydian | Changed 1st bar and 7th+8th to Mixolydian to clarify where m |
| seal/kiss-from-a-rose | Pre-Chorus | v7>v8 | 2026-05-31 | acruzmusictheorist | G mixolydian/G minor/G mixolydian > G major/G minor/G major |  |
| seal/kiss-from-a-rose | Pre-Chorus | v8>v9 | 2026-07-06 | RachC | G major/G minor/G major > G minor | Given the major tonic is prominent, we'll treat this as a bo |
| seal/kiss-from-a-rose | Verse | v2>v3 | 2013-03-25 | Hooktheory | Ab minor > Ab major | Transposed to parallel major |
| seal/kiss-from-a-rose | Verse | v4>v5 | 2014-03-23 | tnorris | Ab major > G mixolydian | Changed to Gmix |
| seal/kiss-from-a-rose | Verse | v6>v7 | 2015-12-10 | aylictal | G mixolydian > G dorian | dor. |
| seal/kiss-from-a-rose | Verse | v12>v13 | 2023-11-29 | devaski | G dorian > G minor | Fixed timing and bar positions to actual phrasing that inclu |
| seal/kiss-from-a-rose | Verse | v19>v20 | 2025-08-11 | fender | G minor > G phrygianDominant | Phrygian Dominant makes more sense for this section. Edited  |
| seal/kiss-from-a-rose | Verse | v20>v21 | 2025-08-11 | Quentin136 | G phrygianDominant > G minor | Reverted. I heavily disagree on labeling this as phrygian do |
| seal/kiss-from-a-rose | Verse | v22>v23 | 2026-05-25 | SomeoneWhoMakesMusic | G minor > G mixolydian | Changed entire section to Mixolydian. The first 11 bars + 2  |
| seal/kiss-from-a-rose | Verse | v23>v24 | 2026-05-31 | acruzmusictheorist | G mixolydian > G minor |  |
| seal/kiss-from-a-rose | Verse | v24>v25 | 2026-07-06 | RachC | G minor > G mixolydian | The primary mode of this section of the song is Mixolydian.  |
| soundgarden/black-hole-sun | Chorus | v1>v2 | 2016-05-20 | tnorris | Eb major > Ab major | Eb to Abmaj |
| soundgarden/black-hole-sun | Chorus | v3>v4 | 2017-10-09 | magicguy38 | Ab major > G minor | Put in correct key - song is 1/4 step sharp |
| soundgarden/black-hole-sun | Chorus | v6>v7 | 2021-09-11 | Stational | G minor > Ab minor |  |
| soundgarden/black-hole-sun | Chorus | v8>v9 | 2022-04-10 | Artman | Ab minor > Ab major |  |
| soundgarden/black-hole-sun | Chorus | v13>v14 | 2026-02-17 | Baraniscool | Ab major > G major | changed the key to G because that was the original key befor |
| soundgarden/black-hole-sun | Chorus | v14>v15 | 2026-03-03 | aquaneutral | G major > Ab major | oh also the chords are a bit different than the last time i  |
| soundgarden/black-hole-sun | Chorus | v15>v16 | 2026-03-07 | Baraniscool | Ab major > G major | reverted back to the previous edit. |
| soundgarden/black-hole-sun | Chorus | v17>v18 | 2026-09-08 | KingLeonidas2 | G major > Ab minor | chords and key changed |
| soundgarden/black-hole-sun | Chorus | v24>v25 | 2026-09-21 | altfuture | Ab minor > Ab dorian |  |
| soundgarden/black-hole-sun | Chorus Lead-Out | v6>v7 | 2026-02-17 | Baraniscool | Ab dorian > G dorian | changed the key to G because that was the original of the so |
| soundgarden/black-hole-sun | Chorus Lead-Out | v7>v8 | 2026-03-03 | aquaneutral | G dorian > Ab dorian | changed the timing of the notes between bar 4 and 5, besides |
| soundgarden/black-hole-sun | Chorus Lead-Out | v8>v9 | 2026-03-07 | Baraniscool | Ab dorian > G dorian | reverted the key but kept the timings and added a pick up ba |
| soundgarden/black-hole-sun | Chorus Lead-Out | v9>v10 | 2026-09-17 | butteruser7 | G dorian > Ab dorian | changed tempo to 106 and made melody and chords more accurat |
| soundgarden/black-hole-sun | Instrumental | v2>v3 | 2026-02-17 | Baraniscool | Bb minor > A minor |  |
| soundgarden/black-hole-sun | Instrumental | v3>v4 | 2026-03-03 | aquaneutral | A minor > Bb minor | added some rhythm in the ii chord. also changed the key. |
| soundgarden/black-hole-sun | Instrumental | v4>v5 | 2026-03-07 | Baraniscool | Bb minor > A minor | reverted back to the previous edit. the contributor guide li |
| soundgarden/black-hole-sun | Instrumental | v6>v7 | 2026-09-17 | butteruser7 | A minor > Bb minor | changed tempo to 106, changed key to Bb minor, and made chor |
| soundgarden/black-hole-sun | Intro | v4>v5 | 2017-06-26 | theguyknownaspi | Ab dorian > G dorian | fixed the harmony according to this: https://www.youtube.com |
| soundgarden/black-hole-sun | Intro | v7>v8 | 2017-09-15 | Threxx | G dorian > G minor | minor |
| soundgarden/black-hole-sun | Intro | v10>v11 | 2021-09-11 | Stational | G minor > Ab minor |  |
| soundgarden/black-hole-sun | Intro | v14>v15 | 2026-02-10 | Nickyguns05 | Ab minor > Ab mixolydian | Changed key to mixolydian mode |
| soundgarden/black-hole-sun | Intro | v16>v17 | 2026-02-17 | Baraniscool | Ab mixolydian > G mixolydian | The song was actually recorded in G not Ab but was pitched u |
| soundgarden/black-hole-sun | Intro | v17>v18 | 2026-03-03 | aquaneutral | G mixolydian > Ab mixolydian | who switched the keys around? |
| soundgarden/black-hole-sun | Intro | v18>v19 | 2026-03-07 | Baraniscool | Ab mixolydian > G mixolydian | I did. Did you even read why I did it? |
| soundgarden/black-hole-sun | Intro | v19>v20 | 2026-09-03 | KingLeonidas2 | G mixolydian > Ab minor | chords changed |
| soundgarden/black-hole-sun | Verse | v4>v5 | 2017-06-26 | theguyknownaspi | Ab major > G dorian | cleaned up the harmony |
| soundgarden/black-hole-sun | Verse | v8>v9 | 2021-09-11 | Stational | G dorian > Ab dorian |  |
| soundgarden/black-hole-sun | Verse | v14>v15 | 2022-04-10 | Artman | Ab dorian > Ab mixolydian |  |
| soundgarden/black-hole-sun | Verse | v21>v22 | 2026-02-17 | Baraniscool | Ab mixolydian > G mixolydian | changed the key to G because that was the original key of th |
| soundgarden/black-hole-sun | Verse | v22>v23 | 2026-03-03 | aquaneutral | G mixolydian > Ab mixolydian | though i understand it's not in 440hz tuning, it should be c |
| soundgarden/black-hole-sun | Verse | v23>v24 | 2026-03-07 | Baraniscool | Ab mixolydian > G mixolydian | while yes that's true, I still think the song is in G not Ab |
| soundgarden/black-hole-sun | Verse | v25>v26 | 2026-09-07 | KingLeonidas2 | G mixolydian > Ab mixolydian | chords altered |
| soundgarden/black-hole-sun | Verse | v31>v32 | 2026-09-20 | altfuture | Ab mixolydian > Ab major |  |
| stevie-wonder/superstition | Chorus | v6>v7 | 2023-02-18 | Dr_Jackhammer | Eb minor > Eb dorian | Converted to parallel dorian |
| stevie-wonder/superstition | Intro | v3>v4 | 2023-02-18 | Artman | Eb minor > Eb dorian | Dorian. Halved tempo. Swing. Included only the main keyboard |
| the-chainsmokers/closer-ft-halsey | Chorus | v7>v8 | 2021-08-27 | PeteD | F minor > Db major | Changed key to Db major since it sounds like it comes to res |
| the-chainsmokers/closer-ft-halsey | Chorus | v8>v9 | 2021-08-30 | Stational | Db major > Ab major | fixed key, it is NOT Db major |
| the-chainsmokers/closer-ft-halsey | Pre-Chorus | v4>v5 | 2020-08-31 | d21s33 | F minor > Ab minor | The song is not in F minor. It is in A flat major. |
| the-chainsmokers/closer-ft-halsey | Pre-Chorus | v5>v6 | 2020-08-31 | d21s33 | Ab minor > Ab major | It is in A flat major |
| the-chainsmokers/closer-ft-halsey | Pre-Chorus | v7>v8 | 2021-08-27 | PeteD | F minor > Db major | Changed key to Db major since it sounds like it comes to res |
| the-chainsmokers/closer-ft-halsey | Pre-Chorus | v8>v9 | 2021-08-30 | Stational | Db major > Ab major | fixed the key, it is NOT Db major |
| the-prodigy/omen | Verse | v1>v2 | 2021-05-02 | Dr_Jackhammer | G major > B minor | Converted to minor. |
| tlc/no-scrubs | Chorus | v7>v8 | 2026-09-07 | RachC | Ab minor > Ab harmonicMinor | Harmonic minor |
| tlc/no-scrubs | Verse and Pre-Chorus | v1>v2 | 2013-07-06 | tnorris | Bb major > Ab minor | Changed key to reflect the song |
| travis-scott/sicko-mode | Solo 1 | v4>v5 | 2026-03-14 | laurencedeclan | Db minor > Db phrygian |  |
| travis-scott/sicko-mode | Solo 1 | v5>v6 | 2026-03-15 | laurencedeclan | Db phrygian > Ab phrygian |  |
| travis-scott/sicko-mode | Solo 1 | v10>v11 | 2026-04-13 | laurencedeclan | Ab phrygian > D phrygian |  |
| travis-scott/sicko-mode | Solo 1 | v13>v14 | 2026-04-13 | laurencedeclan | D phrygian > Db phrygian |  |
| travis-scott/sicko-mode | Solo 1 | v15>v16 | 2026-04-13 | laurencedeclan | Db phrygian > Db minor |  |
| travis-scott/sicko-mode | Solo 1 | v16>v17 | 2026-04-13 | laurencedeclan | Db minor > Db phrygian |  |
