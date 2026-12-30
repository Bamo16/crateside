# The API

crateside serves what its pages show as JSON, so a script or an agent can ask what state a
track is in without reading `ledger.db` (which holds the person's decisions too), `jobs.jsonl`, the stores under `%APPDATA%\crateside` and
the `.asd` sidecars one by one. It is on the app's own listener, `http://localhost:5027` when started
from the `run` task, and like the pages it answers on this machine only.

Reads are read-only; the only writes are named action endpoints, such as the re-judge below. Each endpoint calls the services the pages use and serializes their result, so
the API and the pages cannot disagree. A request first rebuilds the rows if they are more than 30
seconds old, as opening a page does.

## The schema

- **`/scalar`** browses every endpoint and type, and can send a request. Settings links to it.
- **`/openapi/v1.json`** is the OpenAPI 3.1 document the running app serves.
- **[`openapi.json`](openapi.json)** is the same document, committed. Building `src/Crateside` rewrites
  it, so an API change shows in the diff; CI does not rewrite it, and `OpenApiDocumentTests` fails
  there when the committed file is out of date.

Names are camelCase and enums are written by name (`"ReadyToWarp"`). Every property is written,
`null` included, so a missing field means the shape changed rather than that a value is absent.

A track's key is its **work key**: a YouTube video ID, or `<source>~<id>` for a track that is not on
YouTube (`soundcloud~242136202`, `file~3fa9c0d12be84471`; ADR 0077). Every `videoId` below holds
one, and `{trackKey}` in a path is one. A row also carries `release` (album, album artist, track and
disc numbers, genre, composer, organization, `ost`, a year with its `yearKind` of `Release` or
`Upload`, and `cover`'s file name) for a track taken in from a file or a site, and
`hasNearSilentVocal`, true when its vocal stem is more than 16 dB quieter than its instrumental.

## `GET /api/tracks`

The Tracks page's rows, narrowed by the page's own filters:

| query | means |
|---|---|
| `filter` | `Unfinished` (when not given), `InStaging`, `AutoWarp`, `InFlight`, `NeedsAttention`, `PageChanged`, `TempoDrifts`, `OffItsTempo`, `ClipOffBarLine`, `NotSure` or `All`, spelled exactly so; any other value is a 400 |
| `search` | names or a video ID; like the page's search, it looks through every track and ignores `filter` and `familiarity`. Case, accents and punctuation do not matter (`jay z` finds JAŸ-Z), spaces do not matter between words (`poplock`), and words match in any order across a track's names (`huey lock`). A video ID or a pasted YouTube link puts that track first, and a name holding the whole search as words in order comes before one with the words scattered. A key is not searched |
| `familiarity` | only rows whose familiarity is tagged as this |

When no track matches a `search` exactly, `rows` are the closest in spelling (at most 20, best first;
a track's upload titles are not compared) and `nearMatches` is `true`; it is `false` for exact hits
and for any request without a `search`.

`confidence` is calculated from the verdict's `basis` (ADR 0119); `recordedConfidence` on the verdict is
what the decider wrote, `Unknown` where the judge wrote none. A track's detail carries `basis` on its
verdict (readings with their stance, pages with tier and stance, `yourCall`, `overDissent`,
`placedSecondCentre`, `corpus`, `keptTagged`, `line`), and each row carries `basisWord` and `basisLine`.
`keptTagged` is a verdict already tagged that the calculation now puts at LOW: its `confidence` stays the
one it was tagged under, its key stays tagged and `basisWord` ends `, not sure` (ADR 0119).
`basisWord` is `page-backed`, `detectors only`, `mixed evidence` (the judge chose a key the evidence
stands against) or `your call`, and null for a withheld verdict.

A page on `basis` also carries `history`, every reading held of it oldest first (`at`, `isTimed`, the
page's last edit as `editedAt` and `editor`, and the `keys` it then stated); the last is the one counted.
`change` says how that reading differs from the one the verdict rested on (`kind`, `sections`,
`editedAt`, `editor`), else null, and `related` is a related recording (`relation`, `shift`,
`confirmed`): an unconfirmed one is the judge's proposal and does not count. The basis and each row
carry `pageChanged`, true while a counted page has a `change` (ADR 0132).

A key the user chose without being sure is `notSure` on the verdict, on the basis (with `newEvidenceAgainst`,
the reason a later page or reading names another key, else null) and on each row (with `notSureEvidence`)
(ADR 0127). Its `recordedConfidence` is `Unknown` and its `confidence` is calculated from the rest of the
basis, so it can read LOW while its key is tagged: any call of the user's, sure or not, releases and tags
the stems, and a not-sure one puts them in the Key caveat Collection. `basisWord` reads `your call, not sure`.
The `NotSure` filter lists these rows; one with `notSureEvidence` is also in `NeedsAttention`.

`decidedBy` says who made a row's verdict: `Judge`, `Rules` (crateside's own rules) or `Person`
(chosen on the song page); `waitingForPerson` is true for a track the rules left open while no judge
is set up (ADR 0076). `NeedsAttention` includes such a track.

`Off its tempo` comes furthest off first; the others keep the page's order. A 503 means the rows
have never been read, and its `detail` says why.

The example is `curl "http://localhost:5027/api/tracks?filter=InStaging"` against a synthetic
track, the same state the API's tests stand on. Each row is the whole `TrackRow` the pages draw.

```json
{
  "rows": [
    {
      "videoId": "Zx3TrackA01",
      "detailsHref": "song/Zx3TrackA01",
      "playlistItemId": null,
      "title": "The Examples - Synthetic Song",
      "derivedTitle": null,
      "isRenamed": false,
      "statedSourceUrl": null,
      "isSourceSwapped": false,
      "samplesLeftInLibrary": 0,
      "uploads": [
        {
          "videoId": "Zx3TrackA01",
          "role": "cut from"
        }
      ],
      "hasSeveralUploads": false,
      "nameSource": "Files",
      "awaitingRename": 0,
      "renameScope": "1 file + folder info",
      "renameDetail": "Renames the files in Staging and their entries in Ableton's tag store, so the tags follow the name.",
      "verdict": {
        "timestamp": "2026-10-01T12:00:00+00:00",
        "song": "the examples - synthetic song",
        "artist": "The Examples",
        "title": "Synthetic Song",
        "displayName": "The Examples - Synthetic Song",
        "sourceUrl": "https://music.youtube.com/watch?v=Zx3TrackA01",
        "sourceVideoId": "Zx3TrackA01",
        "judgedOnVideoId": null,
        "center": {
          "tonic": "F#",
          "mode": "Aeolian",
          "collapsed": "F# minor",
          "isModal": false,
          "name": "F# minor"
        },
        "mixed": false,
        "sections": [],
        "key": "F# minor",
        "mode": "Aeolian",
        "isCollapsed": false,
        "modalKey": null,
        "confidence": "High",
        "decidedBy": "Judge",
        "bpm": null,
        "restates": null,
        "hasTaggableKey": true
      },
      "lookalike": null,
      "song": "the examples - synthetic song",
      "genre": null,
      "familiarity": {
        "song": "the examples - synthetic song",
        "listeners": 1200,
        "pageviews": 50000,
        "wikidataItem": "Q42",
        "lookedUpAt": "2026-10-01T12:00:00+00:00",
        "lookupVersion": 1,
        "settled": null
      },
      "marks": [
        "OddBars"
      ],
      "artistAndTitle": {
        "artist": "The Examples",
        "title": "Synthetic Song"
      },
      "key": "F# minor",
      "confidence": "High",
      "decidedBy": "Judge",
      "bpm": null,
      "tempo": null,
      "beats": null,
      "tempoDrifts": false,
      "offItsTempo": false,
      "runningStage": null,
      "runningSince": null,
      "gaveUpAt": null,
      "gaveUpStrikes": 0,
      "gaveUpFor": null,
      "retrying": null,
      "deletions": [],
      "isLibraryOnly": false,
      "hasUpload": true,
      "plan": {
        "presets": [
          "vocal_full",
          "instrumental_full"
        ],
        "keepSource": false,
        "addedSources": [],
        "adoptedSamples": []
      },
      "isAddedByUrl": false,
      "isBackfill": false,
      "canForget": true,
      "parkedFor": null,
      "waitingForJudge": false,
      "waitingForPerson": false,
      "acquisition": null,
      "gpuPosition": null,
      "samples": [
        {
          "path": "C:\\Music\\Staging\\Synthetic Song (Instrumental - Full).flac",
          "label": "Instrumental - Full",
          "kind": "Preset",
          "presetId": null,
          "abletonKey": "F#m",
          "isKeyTagged": true,
          "isPremium": null,
          "isInLibrary": false,
          "hasDefaultClip": true,
          "warpBorrowedFrom": null,
          "tempo": null,
          "beats": null,
          "sourceVideoId": null
        }
      ],
      "hasWarpGuide": false,
      "folder": null,
      "stagedSince": null,
      "state": "ReadyToMove",
      "inventory": {
        "files": [],
        "isClassified": false,
        "presets": [],
        "hasSource": false,
        "isFinished": false,
        "hasWarpGuide": false,
        "unrecognized": []
      },
      "recipe": {
        "presets": [
          "vocal_full",
          "instrumental_full"
        ],
        "extractDrums": true,
        "keepSource": false,
        "format": "flac",
        "expectedOutputs": 3,
        "passes": 3,
        "estimate": "00:06:00"
      },
      "shortfall": {
        "presets": [
          "vocal_full",
          "instrumental_full"
        ],
        "keepSource": false,
        "addedSources": [],
        "adoptedSamples": []
      },
      "isShort": false,
      "canChangePlan": false,
      "isCutInFlight": false,
      "facts": {
        "videoId": "Zx3TrackA01",
        "song": "the examples - synthetic song",
        "key": "F# minor",
        "plan": {
          "presets": [
            "vocal_full",
            "instrumental_full"
          ],
          "keepSource": false,
          "addedSources": [],
          "adoptedSamples": []
        },
        "uploads": [
          "Zx3TrackA01"
        ],
        "isLibraryOnly": false,
        "hasVerdict": true,
        "hasUpload": true,
        "labels": []
      },
      "auditNote": null,
      "isAwaitingJudgment": false,
      "chipLabel": "ready to move",
      "chipStyle": "AmberFilled",
      "chipHasDot": false,
      "next": "warped — move to the library",
      "detail": "Judged F# minor, high confidence.",
      "retryNote": null
    }
  ],
  "nearMatches": false,
  "readAt": "2026-10-01T12:00:00+00:00",
  "playlistProblem": null
}
```

## `GET /api/tracks/{trackKey}`

Everything crateside knows about one track, or a 404 with a problem body when it has neither a row
nor a verdict for the video ID:

- **`row`**: the track's row, the same object `/api/tracks` returns. Null for a song the ledger
  judged that has no row.
- **`evidence`**: the evidence behind the latest verdict: its sections, sources, windows, candidates
  and every detector's readings. Track details' *Why* section draws it. A source that is a
  TheoryTab carries the tab as the lookup parsed it (`tab`: its sections in order, each section's
  keys with the beat they start at, its sync span, and the share of the video they cover).
  `lookups` holds every page the lookup handed the judge, site by site, cited or not, so what the
  judge passed over can be read beside what it used. A lookup's `candidates`, when it has any, are
  pages with the exact title under no artist the track credits: unconfirmed, shown to the judge, and
  never a source for a rule. Runs recorded before 2026-11-01 have neither. A lookup's `passed`, when
  it has any, is the search's other hits (up to 20 a site, never fetched, never sent to the judge):
  `url`, `artist`, `title` and a one-line `reason`. A site's `status` is `Found`, `NotFound`,
  `Unreachable` (with its `error`) or `NotLookedUp` (the track names no artist and title). Each
  source says who found its page in `foundBy`: `lookup`, `judge` or `person`.
  A track the Evidence stage has read and no run has judged returns the same object with
  `decidedBy` null, `center` null and no sections: the detectors' readings, the lookup, and
  `rulesOpen`, the line saying why the rules leave it open (null when they would rule).
- **`jobs`**: every line of `jobs.jsonl` for any of the track's uploads, oldest first. A stage that
  finished well says what it did in `summary` ("D major, HIGH, 2 sections; 3 turns on sonnet, 150 s,
  30k in (27k cached) · 1.6k out"); lines written before summaries existed, and every line that is
  not a success, have none. The judge, handoff and tagging lines also carry `facts`, the numbers the
  text is worded from (`kind` `judge`: key, confidence, sections, turns, model, seconds and input,
  cached and output tokens), and `summary` is worded from them when read (#197).
- **`stageNotes`**: what the two passes with no job record did to the track's samples, one line each
  in `summary`, oldest first: the warp pass (`stage` `Warp`: "Vocal - Full: auto warp at 190.00
  BPM, marker at 0.75 s", "Vocal - Full: Warp off: one tempo misses by 12 ms") and loudness (`stage`
  `Loudness`: "Vocal - Full: clip gain −3.2 dB to −14 LUFS"). The activity feed merges them in with
  the job lines.
- **`stems`**: each sample on disk, with the keywords and Collections Live holds for it (`tags`,
  null when it holds none) and its parsed sidecar (`warp`): whose warp it is (`owner.kind`), the
  markers in seconds and beats (with Live's `id` for each, null on a marker crateside made), the tempo read bar by bar, the default clip and loop in seconds,
  and whether Warp is on. Beside that, crateside's own records about the warp: the one it wrote that
  the sidecar still holds (`written`), the one it last wrote even if saved over (`lastWritten`),
  a retype to a truer tempo (`retyped`), and, on `owner` when `kind` is `yours`, the save made from the
  warp view that the sidecar still holds (`savedHere`: when, and the edits: bar shift, nudge in ms,
  tempo factor, clip start bar and the bar it was), null once Live has saved over it, and the copies of the sidecar it kept (`backups`). A
  auto warp written since 2026-11-01 says how it was made (`written.autoWarp`): the tempo written and
  beatdetect's before refining, the marker in seconds and its beat within the bar (0 the downbeat),
  beatdetect's beat and downbeat with its confidence and the gate it was held to, where the beat
  came from (`beatFrom`: `ReadingRefinedByFold`, or `FoldAlone` when beatdetect gave none), how the
  bar was numbered (`barFrom`: `Downbeat`, or `UnsureDownbeat`, `NotInFours` or `NoDownbeat`, each
  making the marker beat 0), and the beat beatdetect's own downbeat would have given it
  (`readMarkerBeat`). The warp card shows the same as one line.
- **`records`**: the track's entry in each per-song store (genres, familiarity, marks, StemForge's
  resolved names, the user's standing instructions) under **every key it is filed under**: its
  video IDs and its song. The row shows the genre, familiarity and marks filed under `row.song`
  only, so a record under any other key is one the pages do not show.

The example below is `curl http://localhost:5027/api/tracks/Zx3TrackA01` for the same synthetic
track, with its `row` cut short. Its familiarity and marks are filed under the song, so the row
shows them; its genre was filed under the video ID, so `records.genres` holds it there and the row
shows no genre.

```jsonc
{
  "videoId": "Zx3TrackA01",
  "row": { "videoId": "Zx3TrackA01", "state": "ReadyToMove" /* … the whole row, as in /api/tracks */ },
  "evidence": {
    "timestamp": "2026-10-01T12:00:00+00:00",
    "song": "the examples - synthetic song",
    "artist": "The Examples",
    "title": "Synthetic Song",
    "displayName": "The Examples - Synthetic Song",
    "key": "F# minor",
    "center": {
      "tonic": "F#",
      "mode": "Aeolian",
      "collapsed": "F# minor",
      "isModal": false,
      "name": "F# minor"
    },
    "mode": "Aeolian",
    "mixed": false,
    "sections": [],
    "windows": [],
    "direction": null,
    "readings": [],
    "tonicCheck": null,
    "reasoning": null,
    "candidates": [],
    "withheldReasoning": null,
    "firstPass": null,
    "inputKind": null,
    "sources": [
      {
        "url": "https://www.hooktheory.com/theorytab/view/the-examples/synthetic-song",
        "via": null,
        "states": null,
        "statesKey": "F# minor",
        "statesMode": null,
        "recordedKind": "authoritative",
        "note": null,
        "sections": null,
        "covers": "whole song",
        "relation": null,
        "verdictKey": "F# minor",
        "tab": {
          "contributors": ["one", "two"],
          "sections": [
            {
              "name": "Verse",
              "progression": "i VI III VII",
              "percentChord": 100,
              "percentMelody": 50,
              "keys": [{ "beat": 1, "key": "F# minor" }],
              "chords": null,
              "harmony": [],
              "videoId": null,
              "syncStart": 0.1,
              "syncEnd": 0.3
            }
          ],
          "allKeys": null,
          "syncedVideoId": null,
          "coverage": 0.2,
          "isThin": false
        },
        "link": "https://www.hooktheory.com/theorytab/view/the-examples/synthetic-song",
        "host": "www.hooktheory.com",
        "stance": "Agrees",
        "kind": "Authoritative",
        "kindFromHost": "Authoritative",
        "kindDisagreesWithHost": false
      }
    ],
    "lookups": [
      {
        "site": "Hooktheory",
        "status": "Found",
        "pages": [
          {
            "site": "Hooktheory",
            "url": "https://www.hooktheory.com/theorytab/view/the-examples/synthetic-song",
            "heading": null,
            "arrangement": null,
            "keys": [{ "key": "F# minor", "section": "Verse", "tempo": 126 }],
            "note": null,
            "tab": { /* … the same tab as the source's */ }
          },
          {
            "site": "Hooktheory",
            "url": "https://www.hooktheory.com/theorytab/view/a-cover-band/synthetic-song",
            "heading": null,
            "arrangement": null,
            "keys": [{ "key": "G minor", "section": "Chorus", "tempo": 120 }],
            "note": null,
            "tab": null
          }
        ],
        "error": null
      },
      { "site": "Musicnotes", "status": "NotFound", "pages": [], "error": null }
    ],
    "algorithms": [],
    "lateReading": null,
    "agreement": [],
    "backers": null,
    "chords": [],
    "chordStarts": [],
    "keyEvents": [],
    "bpm": null
  },
  "jobs": [
    {
      "id": "Zx3TrackA01:Download",
      "videoId": "Zx3TrackA01",
      "stage": "Download",
      "status": "Running",
      "timestamp": "2026-10-01T12:00:00+00:00",
      "processId": null,
      "processStartedAt": null,
      "error": null,
      "adopted": null,
      "expectedOutputs": null,
      "destination": null,
      "presets": null,
      "heldUntil": null,
      "summary": null
    },
    {
      "id": "Zx3TrackA01:Download",
      "videoId": "Zx3TrackA01",
      "stage": "Download",
      "status": "Succeeded",
      "timestamp": "2026-10-01T12:00:00+00:00",
      "processId": null,
      "processStartedAt": null,
      "error": null,
      "adopted": null,
      "expectedOutputs": null,
      "destination": null,
      "presets": null,
      "heldUntil": null,
      "summary": null
    }
  ],
  "stageNotes": [],
  "stems": [
    {
      "path": "C:\\Music\\Staging\\Synthetic Song (Instrumental - Full).flac",
      "label": "Instrumental - Full",
      "isInLibrary": false,
      "tags": null,
      "warp": {
        "owner": {
          "kind": "autoWarp",
          "written": "2026-10-01T07:58:00-05:00"
        },
        "hasSidecar": true,
        "isWarped": true,
        "isDefaultClipSaved": true,
        "sampleRate": 44100,
        "seconds": 10,
        "markers": [
          {
            "seconds": 0.5,
            "beat": 0,
            "id": 0
          },
          {
            "seconds": 2.5,
            "beat": 4,
            "id": 1
          }
        ],
        "tempo": {
          "bpm": 120,
          "shape": "Drifting",
          "low": 120,
          "high": 120,
          "stable": [],
          "audibleBars": 4,
          "windows": [
            {
              "start": 0.5,
              "end": 8.5,
              "bpm": 120
            }
          ],
          "grid": null
        },
        "clip": {
          "start": 0.5,
          "end": 8.5
        },
        "loop": {
          "start": 0.5,
          "end": 8.5,
          "on": true
        },
        "transientOrigin": null,
        "isAuthority": false,
        "written": {
          "from": null,
          "length": 31180,
          "written": "2026-10-01T12:58:00Z",
          "isUnwarped": false,
          "autoWarp": {
            "bpm": 120,
            "readBpm": 119.998,
            "markerSeconds": 0.5,
            "markerBeat": 0,
            "readBeatSeconds": 0.5,
            "downbeat": { "seconds": 1.5, "confidence": 0.317, "beatsPerBar": 4 },
            "barFrom": "UnsureDownbeat",
            "downbeatSureAt": 0.6,
            "beatFrom": "ReadingRefinedByFold",
            "readMarkerBeat": 2
          }
        },
        "lastWritten": { /* … the same, until Live or the user saves over it */ },
        "retyped": null,
        "backups": [
          "C:\\Users\\you\\AppData\\Roaming\\crateside\\warp-backups\\2026-10-01 115900 Synthetic Song (Instrumental - Full).flac.asd"
        ]
      }
    }
  ],
  "records": {
    "genres": {
      "Zx3TrackA01": {
        "song": "Zx3TrackA01",
        "heard": [
          "synthwave"
        ],
        "recordingMbid": null,
        "lookedUpAt": "2026-10-01T12:00:00+00:00",
        "mine": [],
        "tagged": [],
        "styles": [
          "synthwave"
        ],
        "genres": [
          "Synthpop"
        ]
      }
    },
    "familiarity": {
      "the examples - synthetic song": {
        "song": "the examples - synthetic song",
        "listeners": 1200,
        "pageviews": 50000,
        "wikidataItem": "Q42",
        "lookedUpAt": "2026-10-01T12:00:00+00:00",
        "lookupVersion": 1,
        "settled": null
      }
    },
    "marks": {
      "the examples - synthetic song": {
        "song": "the examples - synthetic song",
        "marks": [
          "OddBars"
        ]
      }
    },
    "resolvedNames": {},
    "instructions": {}
  }
}
```

## `GET /api/measuring-exclusions`

The tracks, and stretches of tracks, the maintainer marked as not fit for measuring detectors, for
the harnesses to leave out (ADR 0085). Ordered by `videoId`; a track not listed is not marked.

```json
{
  "tracks": [
    {
      "videoId": "Zx3TrackA01",
      "song": "the examples - synthetic song",
      "wholeTrack": false,
      "reason": null,
      "stretches": [
        { "startSeconds": 364.0, "endSeconds": 380.0, "typed": "183–191", "reason": "Slows down and turns to chaos" }
      ]
    }
  ]
}
```

`wholeTrack` true means leave the whole track out (`reason` says why, `stretches` is empty); false
means leave out each stretch, in seconds of the source file. `typed` is what the maintainer wrote
(Live's bars, or `m:ss` for a track with no warp) and is for display. The same record is in
`GET /api/tracks/{trackKey}` at `records.measuringExclusions`.

## `GET` and `PUT /api/premium`, and `POST /api/premium/check`

The Premium setting and the download pause
([ADR 0128](adr/0128-premium-audio-is-a-setting-and-is-required-before-the-download.md)).
All three answer with the same shape:

```json
{
  "audio": "Premium",
  "downloadsPaused": true,
  "reason": "NotSignedIn",
  "pausedSince": "2026-01-01T00:00:00+00:00",
  "lastCheckedAt": "2026-01-01T00:15:00+00:00",
  "unansweredAt": null,
  "waitingDownloads": 3
}
```

- `reason` is `AccountNotPremium`, `NotSignedIn`, `CookiesUnreadable`, `NoCookieSource`,
  `Undetermined` (it cannot be told whether the session is signed in). It, `pausedSince` and
  `lastCheckedAt` are `null` while not paused.
- `unansweredAt` is when a later check could not reach its test tracks; the pause and its `reason`
  stand. `null` when the last check answered.
- `waitingDownloads` is `null` when the playlist cannot be read.
- `PUT` takes `{"audio": "NonPremium"}` or `{"audio": "Premium"}`. `NonPremium` ends a pause. It changes
  the user's setting, so an agent sends it only on the user's word.
- `POST /api/premium/check` checks the session now, which takes about 10 seconds; `Premium` ends the
  pause. It does nothing while not paused.

A row of `/api/tracks` whose download the pause holds up has `waitsForSession: true`, and `/api/stages`
gives its reason as `DownloadsPaused`.

## `/api/premium/upgrade`: tracks below Premium, and getting Premium audio for them

`GET /api/premium/upgrade` reads it. `POST /api/premium/upgrade` starts every track below Premium,
`POST /api/tracks/{trackKey}/premium` starts one, and `POST /api/premium/upgrade/stop` drops those
whose files have not started to be replaced. **The POSTs replace real files** (the old ones go to
the Recycle Bin), so an agent sends them only on the user's word. All four answer with the same shape:

```json
{
  "available": true,
  "count": 1,
  "passes": 2,
  "estimateSeconds": 265,
  "below": [
    {
      "videoId": "x3U22KHsrqE",
      "sourceVideoId": "x3U22KHsrqE",
      "title": "Rob Dougan - Furious Angels",
      "inLibrary": true,
      "files": 2,
      "passes": 2,
      "estimateSeconds": 265
    }
  ],
  "tracks": [
    { "videoId": "x3U22KHsrqE", "trackKey": "x3U22KHsrqE", "title": "...", "step": "Cutting" }
  ],
  "total": 1,
  "done": 0,
  "running": true
}
```

- `below` lists what records a format other than 141 or 774, or a download that said it got none. A
  file that records no format, an added source, and an upload found to have no Premium are left out.
  In `below`, `videoId` is the track and `sourceVideoId` the upload, which differs after a swap. In
  `tracks` it is the other way round: `videoId` is the upload and `trackKey` the track.
- `available` is `false` with Non-premium chosen: nothing is counted and nothing can be started.
- `tracks` is the upgrade asked for. `step` is `Fetching`, `Cutting`, `Replacing`, `Done` or
  `Skipped`. A skipped one has `skip` (`OpenInLive`, `NoPremium`, `LengthDiffers`,
  `DoesNotLineUp` or `Failed`),
  `detail`, and `resumeAt` when starting again takes it up at that step. `busy` says it is being worked
  on now rather than waiting its turn. A `Done` one has `finishedAt` and `replaced`, the number of
  files it replaced.
- `stopped` is `null`, or what the last stop left, until the next start. One track is downloaded ahead of the one being cut, and the old
  download is replaced together with the stems.
- Nothing starts on its own. A started upgrade carries on after a restart. A bad session holds the
  fetching with the download pause. Cuts wait until the separation line is empty.

## `GET /api/stages`

Each worker (`Download`, `Evidence`, `Verdict`, `Separation`, `Handoff`, `Tagging`) with its state,
and for every track counted as waiting on it, whether its selector will take it and, if not, why
(#168). The selectors compute this themselves and the workers, the Tracks page's GPU line and this
endpoint all read the same decision, so they cannot disagree.

```json
{
  "stages": [
    {
      "stage": "Separation",
      "state": "Idle",
      "running": [],
      "next": { "videoId": "Zx3TrackB02", "title": "…", "picked": true, "position": 1 },
      "waiting": [
        { "videoId": "Zx3TrackA01", "title": "…", "picked": false, "reason": "AlreadyDone" },
        { "videoId": "Zx3TrackB02", "title": "…", "picked": true, "position": 1 }
      ]
    }
  ]
}
```

`state` is `Idle`, `Running` (a job is open), `Paused` (separation and judging, as the person left
them) or `Held` (judging refused by its endpoint; `heldBecause` and `heldUntil` say why and until
when). `waiting` is in the stage's order; `position` counts the picked ones. `reason` is a
`SkipCause`: `Unavailable`, `AlreadyDone`, `InFlight`, `AwaitingPerson`, `GaveUp`,
`FailedPermanently`, `WaitingOutBackoff`, `NoAudioYet`, `AlreadyHasAudio`, `NotFetchable`,
`SweptUp`, `AlreadyHasEvidence`, `Downloading`, `NoEvidence`, `AlreadyJudged`, `NoJudgeConfigured`,
`PoorSourceAwaitingSwap`, `LooksLikeJudgedSong`, `BackfillWaitsForSpendDown`,
`SeparationNotSettled`. `Download` covers the audio pass only (kept and added sources are not
listed), and `Verdict` is intake judging, not the spend-down's re-judges.

## `POST /api/tracks/{trackKey}/rejudge`

Asks for another judgment of a track, recorded under who asked (#172). It goes through the services
the song page's "Judge from these bars" uses, so the page and the API cannot diverge.

```json
{
  "requestedBy": "agent: coordination",
  "reason": "judged on the wrong stretches (ADR 0072)",
  "windows": [{ "start": "-4", "end": "17", "label": "verse" }, { "start": 95.5, "end": 130 }]
}
```

- **`requestedBy`** is required free text (`agent: coordination`, `maintainer`); blank is a 400.
  It is the source of the line in the song's activity and `actions.jsonl` (`by`). The song page's own
  buttons stay "you".
- **`reason`** is optional and shown beside it.
- **No `windows`**: the song joins the re-judge queue (`rejudge.json`) and is judged by the spend-down
  when it is idle, as a re-judge from a correction is. The answer (`mode: "Queued"`) gives the `song`,
  the `cutoff` (a run from then on settles the entry), its `position` in the queue, and `whyNot`, the
  `SkipCause` the Verdict stage would pass it over for as things stand (`/api/stages` names the
  causes). A track with no earlier judgment is a 409.
- **`windows`** judge those stretches now, as the page's form does, even while judging is paused
  or held. `start` and `end` are both bars (strings, as typed in the form: `"106"`, `"-4"`,
  `"155.1.1"`, `"start"`, `"end"`; the end is where the selection stops, so `"65"`–`"66"` is bar 65)
  or both seconds (numbers). Bars need a warp; a window that does not read is a 400 naming it. The
  answer (`mode: "Started"`) gives each window in seconds. A run already going for the track is a 409.

A judge that is not configured is a 409 and an unknown track a 404. Each is a judge session of about
37k tokens, so an agent asks only when the maintainer has OK'd re-judging that track, or the track's
earlier judging had a real flaw it can name.

## `POST /api/tracks/{trackKey}/key` and `PUT .../key/sureness`

Records a call of the user's on the track's key, as the song page's key picker does (ADR 0127): the
stems are tagged with it, and a track parked for want of a key goes on. An agent records one only when
the maintainer has asked for that key on that track.

| field | means |
|---|---|
| `requestedBy` | required: who is asking, such as `agent: coordination` |
| `key` | required for `POST`: `G minor`, `Bb major` |
| `mode` | `Dorian`, `Phrygian`, `Lydian`, `Mixolydian` or `Locrian`; `key` is then its tag |
| `sure` | `POST`: true when left out. `PUT`: required |

`PUT .../key/sureness` records the key that stands again with only the sureness changed. Both answer
`videoId`, `key`, `sure`, `confidenceBefore` (null when there was no verdict), `confidence` and
`requestedBy`. A missing or unreadable field is a 400; a `PUT` on a track with no call of the user's,
or one that is already as asked, is a 409.

## `POST /api/tracks/{trackKey}/rename`

Renames a song as the song page's rename button does (#212, ADR 0099's single-track case), through
`TrackRename`: the files in the library and Staging, Ableton's tag store, folder info, and the ledger's
song name, with the sets that use the files relinked. The body names the new `Artist - Title` and who
asked; it is recorded in the song's activity and `actions.jsonl` (`by`) as `Renamed`.

```json
{ "name": "Artist - Title", "requestedBy": "agent: coordination" }
```

- **`requestedBy`** is required free text; blank is a 400. So is a `name` that is blank or holds
  `\ / : * ? " < > |`.
- A name equal to the track's derived one reverts the rename, as the page does (`RenameReverted`).
- **`?dryRun=true`** returns the plan and changes and records nothing. It is a 200 even when the
  rename is refused: `possible` is false and `refusal` says why.
- The answer (200) gives `videoId` (a song with no upload is keyed by its name, so a rename moves it),
  `dryRun`, `name`, the page's `scope` and `detail`, `possible`, `refusal`, `renaming` (the files that
  change name), `sets`, `renamed` (files moved) and `note` (warp markers or tags that did not follow).
- What the page refuses is a 409 and nothing changes: a file already holding the new name, an open
  Ableton set that uses the files, a file Live has open. An unknown track is a 404.

## `POST /api/tracks/{trackKey}/warp` and `/warp/undo`

Applies a marker list to the track's warp as the warp view's Save does (#271), through `WarpEditor`:
the same stems, lending to copies, sidecar backups and records, and the default clip moved with the
markers. It changes real sidecars, so an agent applies one only on the maintainer's word and never
against the running app on its own.

```json
{ "markers": [[0.5, 0], [2.5, 4], [4.5, 8]] }
```

- **`markers`** are the pairs Live shows, `[seconds, beat]`: at least two, finite, both columns strictly
  increasing. The hidden last marker is derived. Anything else is a 400.
- **200** `{ "save": "<id>", "stems": [...], "lent": [...], "shifted": [...] }`: the files written.
- Nothing is written for: **422** `NoWarp` (no stem holds a warp), **409** `Disagree` (`stems` hold
  different warps), **412** `Changed` (`stem` was saved over in Live since the plan). **500** `Failed`
  puts back what it had written. An unknown track is a 404.

`POST .../warp/undo` with `{ "save": "<id>" }` puts every sidecar the save wrote back as it was: 200
`{ "undone": true }`, or 412 `Changed` (`stem`; nothing touched) when Live saved over one since. An
unknown save, or one made for another track, is a 404. A save stays undoable until the app restarts;
after a restart Undo answers 404, and the backups the save made stay in the warp backups folder.

## `POST /api/tracks/clip-starts/true-up`

Puts every library track's default clip start that sits off a bar line of Live's ruler onto the nearest
bar line (ADR 0129, #177), as Tracks' *True up* button does. Every marker and clip beat shifts by the same
`delta` and the seconds stay, so nothing plays differently. It goes through the warp save: each track's
stems together, sidecars backed up, an undo id per track. Tracks still in Staging are skipped.

- **`dryRun`** (query, **true unless `dryRun=false`**): lists the tracks and what would change, writes
  nothing.
- **200** `{ "dryRun", "changed", "wouldChange", "tracks": [...] }`; each track has `trackKey`, `title`,
  `outcome` (`WouldChange`, `Changed`, `Skipped` with `why`, or `Refused` with `why`, nothing written),
  `fromBeat`, `toBeat`, `delta`, `toBar`, and for a written track `save` (the id `POST .../warp/undo`
  takes, until the app restarts) and `stems`.

## `POST /api/drum-cuts/warp`

Gives every DrumSep cut Live has analyzed its song's saved clip and warp (ADR 0133), the ones analyzed
before crateside started watching them included, which crateside otherwise never touches.

- **`dryRun`** (query, **true unless `dryRun=false`**): lists every cut and what would happen, writes
  nothing.
- **200** `{ "dryRun", "cuts": [...] }`; each has `path`, `videoId` and `outcome`: `"outcome": "warped"`
  with `from` (the stem whose warp it takes) and `markers`, or `"left"` with `why`.

## `GET` and `POST /api/tracks/{trackKey}/merge`

The merged instrumental (ADR 0125, #39), as the song page's *Merge instrumental* panel does it. It needs
the track's source on disk (the source index) and a `Vocal - Full` and `Instrumental - Full` cut from
it; it runs on the CPU for a few seconds and spends no GPU or quota.

**`GET`** plans: it decodes the three files and answers with `outcome` (`Ready`, `NothingToMerge`,
`NothingToRestore` or `DoesNotLineUp`), `gainDb` (how far the source is lowered to meet the
instrumental), every vocal-silent stretch with `start` and `end` in seconds, `bars` on the
instrumental's warp (`6–8`, null when it is not warped), `nullDb`, `worstDb` (the residual in the
vocal band at its worst second) and `flagged`, then `flagged` again as its own list, `replaces` (a
merged file is there already), `target` (its path) and `problem` (a missing file or failed decode).
For a `Ready` plan it also writes the player's two previews, *Merge (preview)* and *What the source
adds*, under crateside's local data; nothing in Staging or the library changes.

**`POST`** writes `<artist> - <title> (Instrumental - Merged).flac` beside `Instrumental - Full`,
adopts it (ADR 0022) into the stem plan, and gives it that stem's warp where one is saved. The body
answers every flagged stretch by its `start`:

```json
{ "choices": [{ "start": 0.1, "source": false }], "replace": false, "requestedBy": "agent: coordination" }
```

- **`requestedBy`** is required free text; blank is a 400. It is recorded as `InstrumentalMerged`.
- A flagged stretch with no choice, or a plan that is not `Ready`, is a 400 and nothing is written.
- A merged file already there is a 409 unless `replace` is true; the old file and its `.asd` go to the
  recycle bin.
- The answer (200) gives `file` (its name) and `warp` (`warp copied from Instrumental - Full`, or why
  not). An unknown track is a 404.

## `PUT` and `DELETE /api/tracks/{trackKey}/marks/{mark}`

Sets or clears one of the song page's marks, `ChangesKey` or `OddBars` (any casing), through the store
the page's mark strip uses. The body names who asked, as `rejudge` does; it is recorded in the song's
activity and `actions.jsonl` (`by`) as a `MarkSet` or `MarkCleared`.

```json
{ "requestedBy": "agent: coordination" }
```

- **`requestedBy`** is required free text; blank is a 400, and so is a mark that is not one of the two.
- The answer (200) gives the track's `videoId`, its `song` and every mark it now has. Asking for the
  state it already has changes and records nothing. An unknown track is a 404.

## `POST` and `DELETE /api/tracks/{trackKey}/measuring-exclusions`

Marks a track, or one stretch of it, as not fit for measuring detectors, or lifts it, through the
store the track page's strip uses (ADR 0085). Recorded under who asked as a `MarkSet` or
`MarkCleared` ("Not fit for measuring") in the song's activity and `actions.jsonl`, so the page shows
what an agent marked. crateside's own tuning reading leaves a marked stretch out too.

```json
{
  "requestedBy": "agent: coordination",
  "startSeconds": 230.0,
  "endSeconds": 277.0,
  "reason": "Fade-out, then an answering-machine message"
}
```

- **`requestedBy`** is required free text; blank is a 400.
- **POST** takes `wholeTrack: true` (which replaces any stretches), or one stretch given as `range`,
  typed as the strip takes it (`183–191` in Live's bars when the track has a warp, `2:22–3:39` when
  it has none), or as `startSeconds` and `endSeconds` in seconds of the source file. **`reason`** is
  required for both. Marking a stretch on a whole-track mark leaves only the stretch. A stretch
  already marked is not added twice.
- **DELETE** lifts the stretch given by `range` (as it was typed) or by `startSeconds` and
  `endSeconds` (within half a second); a stretch that is not marked is a 404. With no stretch given
  it clears the whole mark.
- The answer (200) is the track's record as `GET /api/measuring-exclusions` lists it, with
  `wholeTrack` false and no stretches when nothing is marked. An unknown track is a 404.

## `POST /api/tracks/{trackKey}/pages/seen`, and `PUT .../pages/own`, `PUT` and `DELETE .../pages/related`

What is said about one of the verdict's pages (ADR 0132). `url` is the page's address as `basis` gives
it, and `requestedBy` names who asks, as for `rejudge`; both are recorded in the song's activity
(`PageSeen`, `PageRelated`, `PageUnrelated`,
`PageOwnRecording`).

```json
{ "requestedBy": "maintainer", "url": "https://www.hooktheory.com/theorytab/view/artist/song" }
```

- **`pages/seen`** keeps that the page has been seen as it stands now, so only a later change is flagged.
- **`PUT pages/related`** also takes `relation` (`sample`, `interpolation`, `speed-up` or `other`) and
  `shift` (-11 to 11 semitones from the page's recording to this one). The page then counts with its keys
  moved by the shift, and the rules rule again where the verdict was theirs.
- **`PUT pages/own`** says that a page proposed as a related recording is about the track's own, so it
  counts as any page does (`ownRecording` in `basis`); a page that is not proposed is a 409.
- **`DELETE pages/related`** takes either back.

The answer (200) gives `videoId`, `url` and a `summary` of what came of it. A missing name, `url`,
`relation` or `shift` is a 400, an unknown track or a page the verdict does not cite a 404, and a choice
the rules refuse a 409.

## `GET /art/{trackKey}`

A track's cover as an image, outside the JSON schema and the OpenAPI document. `size=small` (the
default) is 160 px square, centre-cropped; `size=full` is the embedded picture unscaled. The picture is
taken from the track's own audio on the first request and kept under `%LOCALAPPDATA%\crateside\art\`
until the file changes (length and modified time). A track with no picture, or none on disk, gets a
plain grey SVG tile with status 200, never a 404. Pictures carry an `ETag` and a week of
`Cache-Control`; the tile carries a minute.

## Investigating a track

Start here: `curl` the track, then read `row.state`, `row.next` and `jobs` for where it is and
what happened, `records` for what the stores hold and under which key, and `stems[].warp` for its
warps. Fall back to the files when the app is not running, or when the question is about a file
the API does not read: the log, `source-index.json`, the ledger's history before its latest run.
