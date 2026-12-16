# Related recordings: what decisions 10 and 11 of #269 would touch today

*Note, 2026-12-15, frozen. The two measurements [#269](https://github.com/Bamo16/crateside/issues/269)
(Notice when a cited Hooktheory page changes, count its newest reading, and gate related recordings on the
user) asks for before its ADR. Figures are **MEASURED** unless tagged **READ** (a judgement from addresses and
the judge's notes) or **NOT MEASURABLE** (the stored data does not hold it). Stored data only, on copies of the
ledger, the tempo cache and the stem tags taken 2026-12-15; no page was requested from any site. Nothing in
#269's decisions is changed here; where a number argues against one, it says so.*

## Headline

- **Decision 10 takes away a counted page from 7 latest verdicts, 9 if two borderline pages go too** (of 777
  latest verdicts, 236 of which count a page the judge found). Calculated confidence moves on 5 of the 9: three
  High to Medium (one of them borderline), one High to Low and one Medium to Low (the two Low results are shown at
  their recorded High until the review list is seen, ADR 0119's hold). Of the seven without the borderline
  pair, three keep their confidence, and one of those (Ai Maeda) loses its "over a dissent" mark.
- **Decision 11's hint would almost never show on an ordinary page** (1 of 52 stored readings, 2%), and that one
  is a 7/4 song. It shows on 34% of the pages that are the same title under another artist, and a random
  tempo ratio lands in a 1% semitone window 32% of the time, so on those pages the hint is a coin toss with
  a semitone label. **This argues for a narrower window than 1%:** 0.25% would cut the chance rate to 8% and
  still holds the issue's own example (138 to 164 BPM is 0.07% off +3 semitones).
- **Neither question can be settled on true related recordings from stored data.** Pages the judge found are
  stored with a key and no BPM, so not one of the nine related pages has a stored tempo (below).

## 1. Latest verdicts that count a page the judge found whose song is not the track's

Method. For each latest verdict, every page its basis counts (gold or silver, ADR 0119) was matched to the
evidence source it came from; **found by the judge** is `FoundBy` = `judge` there (the page is in none of the
lookup's pages or candidates). Of 305 such counted pages on 236 verdicts (213 gold, 92 silver; 215 Hooktheory,
83 Musicnotes, 7 other sites), the page's artist and song were compared with the track's from the address
(Hooktheory and Musicnotes addresses carry both) and the judge's note on the source. **READ**: 258 are the
track's own song under a spelling, arranger, publisher or game-title variant (*Forget You* for *Fuck You*,
*Forest Maze* for *Beware the Forest's Mushrooms*); 38 Musicnotes addresses are opaque (`mtd.asp?ppn=...`)
and their notes name the same song's original key, none another song; 9 are not the track's song:

| track | the page the judge found | relation | tier | confidence before | calculated after |
|---|---|---|---|---|---|
| Paul Russell, *Lil Boo Thang* | Hooktheory, The Emotions, *Best of My Love* | interpolated source | gold | High (row 2) | High (row 3: Musicnotes and 3 detectors) |
| Caramella Girls, *Caramelldansen (Speedy Mixes)* | Hooktheory, Caramell, *Caramelldansen* | the original of a speed-up | gold | High (row 3) | Medium (row 9: 3 detectors, no page) |
| naeleck, le shuuk, *Dies Irae* | Hooktheory, Verdi, *Requiem: Dies Irae* | sampled work | silver | High (row 3) | Medium (row 9) |
| Rainych, *Say So (Japanese version)* | Hooktheory, Doja Cat, *Say So* | the song it covers | gold | High (row 3) | **Low** (row 11), held at High |
| Gloria Estefan, *Turn the Beat Around* | Hooktheory, Vickie Sue Robinson, *Turn the Beat Around* | the original it covers | gold | Medium (row 4) | **Low** (row 13), held at High |
| Ai Maeda and others, *Futari no Mojipittan* | Hooktheory, Kotoba no Puzzle, base song | rearranged cover; the note says the tab does not cover it | gold, states another key (A minor) | Medium (row 7, "over a dissent") | Medium (row 9, no dissent) |
| M.C. Hammer, *U Can't Touch This* | Anatomy of Tone, Rick James, *Super Freak* | sampled work | silver | High (row 3) | High (row 3: the Hooktheory page remains) |
| *borderline:* Justin Timberlake, T.I., *Medley: Let Me Talk to You / My Love* | Hooktheory, Justin Timberlake, *My Love* | one song of the medley | silver | High (row 3) | Medium (row 9) |
| *borderline:* Drowning Pool, *Bodies* | Hooktheory cheat sheet, C phrygian | not a song page at all | silver | High (row 3) | High (row 3: a second page remains) |

What this says. The decision is narrow: 7 of 236 (3%). What a track would show changes for two (High to
Medium); the two Low results stay at High under the review-list hold until the maintainer has seen the list, and
*Turn the Beat Around*, calculated Medium today, would **show High (held) while calculated Low**: the hold doing
what ADR 0119 says, not a new fact. *Lil Boo Thang*,
the issue's example, stays High on its Musicnotes page and three detectors. No number argues against decision 10.
It does show that decision 9 would be asked for on a handful of tracks, not a library's worth.

Two things that the count leaves out. **27 counted pages have no source row at all** (a page the refresh or the
user's choice put in, not the judge's), and a page the judge cited that is the same song on another site is
**READ** as ordinary; the 38 opaque addresses are the weakest part of the 258.

## 2. Decision 11's hint over every stored page reading

Rule as written. Page BPM off the track's warped BPM by more than 3%, and the ratio (track over page) within 1%
of 2^(n/12) for a whole n from 1 to 11 either way. Warped BPM is the sidecar's tempo from the tempo cache
(ADR 0038), the Instrumental stem's, per track (636 tracks hold one; where a track has several sidecars they agree within 1%).
Page BPM is the first tempo the page lists; reading any of its section tempos instead adds one candidate
reading to the shows below (18 instead of 17) and none to the ordinary pages.

**What is stored.** 630 readings in the ledger (runs' lookups, the refreshed pages, the user's two added pages):
247 Hooktheory, 307 Ultimate Guitar and 76 Musicnotes. **Only Hooktheory readings carry a BPM**, and only pages a
lookup fetched do (the lookup's pages and its candidates, "the exact title under no artist the track credits").
That is 161 distinct pages on 115 tracks, and 103 of them sit on a track with a warped BPM. After one reading per
page, 102 readings on 70 tracks:

| population | readings | off by more than 3% | half or double time within 3% | the hint shows at 3% and 1% | shows at 3% and 0.25% |
|---|---|---|---|---|---|
| ordinary pages (the lookup's pages, by a credited artist) | 52 | 10 | 5 | 1 | 1 |
| candidates (same title, another artist) | 50 | 47 | 2 | 17 (34%) | 6 (12%) |
| **the nine related recordings of the table above** | 0 stored | n/a | n/a | **NOT MEASURABLE** | **NOT MEASURABLE** |

- **Ordinary pages.** 19% (10 of 52) are off by more than 3%, and half of those are half-time or double-time
  (excluded by the 1 to 11 rule); two are 5% to 25% off. Only *Pink Floyd, Money* shows the hint
  (page 121 and 125 BPM, track 135.6: about +2 semitones, in a song in 7/4). Reading the page's other section
  tempos instead of the first changes nothing here. That is the issue's "half-time sections, loose BPM entries"
  case, and the rule's own 1 to 11 range already absorbs most of it. **The hint holds up on ordinary pages.**
- **Related recordings.** **READ**: of the 102, none has a judge's note calling it a sample, cover or speed-up
  (four notes use those words about other things). The 50 candidates are other artists' songs of the same title:
  the stored data says nothing about whether any is a cover. They show the hint 17 times, which is the chance
  rate (below), so the hint cannot tell them apart from a related recording.
- **Why 1% is wide.** For a ratio chosen at random between 1 and 2, the 11 windows of plus or minus 1% cover
  32% of it, 16% at 0.5% and 8% at 0.25%. Observed on the candidates: 34%, 20%, 12%. On ordinary pages the
  narrower windows lose nothing here (1 of 52 at every width). **Another threshold separates better in the
  only way this data can show:** keep the 3% floor, narrow the semitone window to 0.25% to 0.5%. Whether a real
  speed-up falls inside it is the issue's *Caramelldansen* example (page 138, track 164: ratio 1.1884 against
  2^(3/12) = 1.1892, 0.07% off); a speed-up or a pitch-shifted copy is made by a fixed ratio, so a tight window
  should hold them.
- **Octave folding.** Folding the page's BPM by an octave toward the track's before the test adds at most one
  reading to a population at any width, so it does not change the picture.

## What would make question 2 measurable

The judge's cited pages are stored with a key and no BPM. A page's BPM, read once when the judge cites it (the
page's own `tempo` field, one request the lookup already pays for other pages), would give each related
recording a stored tempo, and this measurement could be run again on the nine and every later one.

## Provenance

Ledger snapshot by `VACUUM INTO` through a read-only connection; the tempo cache and stem tags copied; every
figure from scratch copies, none from the running app. The judge's cited pages and their counted state come from
`LedgerStore.Read()` over the copy; the without-the-page confidence from the same reader with those nine
pages removed (a scratch-only hook, not committed), so it is the calculation ADR 0119 states and the review-list
hold as it stands.
