# Hooktheory page history: what can be measured, and what the pages did after import

*Note, 2026-12-09, frozen. A measurement, no design. Figures are **MEASURED** unless tagged.
Script: `scripts/hooktheory_page_drift.py`.*

## Headline

**The per-section history and version pages cannot be read without a Hooktheory login**, so the
measurement the brief asked for (every version of every section, with date, contributor, key, BPM,
chords) was **not done**. No account was created or used. What the anonymous pages do give, and what
crateside already stored, answers part of it, below. The question about *Stay*'s flips (relative
major/minor) cannot be tested from this data.

## How crateside reads a page today

- **Current page**: `GET hooktheory.com/theorytab/view/<artist>/<song>`. The page is a Next.js app;
  the song object sits in the `self.__next_f.push([...])` flight payload, found by the anchor
  `"sections":[{"wikiHash"` (`HooktheoryPageReader` in `HooktheoryTab.cs`; the Python mirror is
  keydetect-harness `scripts/hooktheory.py`). It holds, per section: `name`, `hash`, `wikiHash`,
  `key`, `scale`, `tempo`, `meter`, `rel` (the progression), `pctChord`, `pctMelody`, `historyHref`;
  and per song: `contributors.names`, `contributors.lastEditor` (`{name, date}`, epoch ms),
  `youTubeID`, `sectionStats`.
- **Per-section score**: `GET api.hooktheory.com/v1/songs/public/<hash>?fields=ID,xmlData,song,jsonData`,
  no login. `jsonData` is the Hookpad score: `score.sections[]` with `keys` (tonic, scale, startTick),
  `chords`, `notes`, and `score.youtube` (id, `syncStart`, `syncEnd`). It is the **current** score
  only; nothing in it carries a date or version. Keys inside a section (ADR 0104) come from here.
- **Fetching**: `scripts/page_refresh.cs` (`HostSpacing`, one request a second per host, stops on
  403/429/5xx, `PublishAot=false`). A page costs 1 + one request per section.
- **History**: `historyHref` is `/theorytab/history/<artist>/<song>/<section>`, and each version is
  `/theorytab/version/id/<id>`. **Both answer `307` to `/login?next=...`** for an anonymous client
  (checked on *Stay*, `history/.../verse` and `version/id/1102067`). The API has no history route
  (`.../history` returns the site's HTML, `.../versions` returns "bad hash"). The Wayback Machine holds
  no capture of any `theorytab/history` or `theorytab/version` page. `robots.txt` carries content
  signals; reading behind a login is not something this run did.
- **The one time the anonymous page gives**: `contributors.lastEditor.date`, the page's latest edit
  (*Stay*: 2026-12-02, `brodycrews`). Not the history, only its last entry.

## What was run

All 251 distinct `hooktheory.com/theorytab/view` URLs in the ledger's `Sources` (a copy of
`ledger.db`), **882 requests, 884 s, no 403/429/5xx**. 245 answered with a tab; 6 returned 404.
Each was compared with what the ledger recorded at run time (`Sources.States`, run `RecordedAt`)
and with earlier page snapshots crateside kept (`Runs.Lookups` on 122 runs, `page-refresh.jsonl`):
39 pages have one. Raw page reads are not committed (scratch); the script reproduces them.

## Results

| | count |
|---|---|
| pages read / with a tab | 251 / 245 |
| pages whose latest edit is after the ledger first cited them | **37** of 243 dated (15%) |
| days from first citation to that edit | median 43.6, range 0.7 to 100.2 |
| source rows whose page was edited after that run | 41 of 297 |
| of those 41: stated key still on the page | 36 |
| of those 41: page now states a key in the same collection (relative or modal sibling) | 2 |
| of those 41: page now states another key | 2 |
| of those 41: not comparable (non-diatonic scale on the page) | 1 |
| rows never edited since, key still on the page | 234 of 254 |

**1. Pages that changed key, how many times.** Not measurable (no history). Of the 37 pages edited
after we cited them, **4 source rows (3 pages) now state a key different from what we recorded**.

**2. Within a relative pair vs another key.** Of those: **same collection**, *Daft Punk, Around the
World* (we recorded A Dorian for the Verse and E minor for the Chorus; the page, edited 2026-10-31,
now states G major for both: the same seven notes, a different tonic; the ledger's later run of the
same day already read G major). **Another key**, listed individually:
- *Republica, Ready to Go*: we read D Mixolydian (run 2026-08-10); the page was edited 2026-08-16 and
  now states D minor (Chorus, 130 BPM).
- *Caramella Girls, Caramelldansen (Speedy Mixes)*: we recorded F# major (run 2026-09-27, a "base
  version" at 161 BPM); the page was edited 2026-09-30 and now states Eb major (138 BPM).

**3. After import, and verdicts resting on a changed reading.** 37 pages edited after first
citation (above). The latest verdicts whose Hooktheory reading now disagrees with the page *and* whose
page was edited after the run: **two**, both from the list above: *Ready to Go* (verdict D Ionian,
High) and *Caramelldansen* (verdict F# Ionian, High). Neither re-judge is asked for here (the
no-re-judging rule stands); the maintainer decides. The other mismatches in the raw output (about 20
rows) are not changes: the page was not edited since the run, and the cause is how the ledger worded the
reading (a section-specific or modal note such as "E Major, one section C# Mixolydian") or a page that uses
a scale outside the seven modes (`harmonicMinor`, `phrygianDominant`) that the comparison cannot place.
Read the script's output rather than this paragraph before acting on any one.

**4. What else changed** (earlier snapshot against now, 39 pages, 99 sections, snapshots from
2026-11-05 to 2026-12-08): **key 0, BPM 0, video sync 0, sections added or removed 0**; chord
coverage changed (more than 0.5 points) in 4 sections on 3 pages (*Nelly Furtado, All Good Things*, 2;
*Pitbull, Give Me Everything*; *David Wise, Jib Jig*); melody coverage 0. The snapshots are days to
weeks old, so this measures only recent edits. Contributors can, by Hooktheory's own design, also change
chords, melody, key, BPM and the synced video, but **what each past edit changed is exactly what the
login-gated history holds**; this run cannot count it.

**5. Against the maintainer's reading.** Nothing here contradicts it, and nothing here tests it: the
one same-collection edit (*Around the World*) fits it, but it is one page. The flip between relative
keys in *Stay* is not visible: the ledger recorded Db/C# major (2026-08-29), which the page's current
Verse (Db major) still matches, but the history that showed the flips is behind the login.

### The pages as they stand now (not history, but the same question)

Of 245 pages, **40 have sections that state different keys: 7 within one collection, 33 across more
than one**; 10 have a score that changes key inside a section. 35 pages state more than one
collection counting key changes inside scores. A page whose sections disagree across collections is
common (14%), so "the page states one key" is the minority case.

## What the maintainer should decide

Reading history needs a Hooktheory account's cookie. Whether to use one (terms, and the account's
standing) is his call; with it, the script's fetch step extends to `history/<section>` and
`version/id/<id>` at the same one request a second.
Without it, `lastEditor.date` on each page is the only dated change signal, and crateside could store
it at import and compare on refresh (a design question, not taken here).
