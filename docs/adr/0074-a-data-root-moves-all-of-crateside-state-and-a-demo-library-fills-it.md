# 0074 — A data root moves all of crateside's state, and a demo library fills it

- Status: Accepted
- Date: 2026-11-03
- Amended 2026-11-08 by [ADR 0082](0082-the-persons-decisions-live-in-the-ledger-database.md): the
  demo library writes genre, familiarity and marks into its own `ledger.db`, not into JSON files.

## Context

The README's screenshots could not be retaken after a redesign: the app reads the maintainer's own
library, Live's file index, Claude Code's login and `%APPDATA%\crateside`, so a shot shows whatever
that machine holds that day, real song names included.

## Decision

- **`Paths:DataRoot`** (environment: `Crateside__Paths__DataRoot`) rebases every path crateside
  derived from `ApplicationData` or `LocalApplicationData` to `<root>\state\`, the Live file index
  and the Claude Code credentials file included, and gives the Staging, Library and Ableton projects
  folders and the stem destinations a default under `<root>`. Unset, nothing changes. A path set by
  name still wins.
- **It is `CratesidePaths` alone.** Each store that took an optional path now takes
  `CratesidePaths` and reads its file from it; a test that wants a bare path uses the store's
  `internal` constructor. No store looks in the profile on its own.
- **`Workers:Disabled`** (environment: `Crateside__Workers__Disabled`) drops every hosted service,
  as the document build does. Nothing downloads, separates, judges, warps or looks a song up, and
  the quota reads from a credentials file under the root, which is empty, so no request is made.
  **`Queue:Offline`** (environment: `Crateside__Queue__Offline`) stops the Tracks page reporting
  that the playlist could not be read, which an instance with no playlist would otherwise say.
  A data root also reads no user-secrets or `appsettings.Secrets.json`.
- **`demo/Crateside.Demo`** writes a demo library into a folder: sixty well-known songs, most of them
  in the Library stage and some in every other, state written through crateside's own stores so it cannot drift from the
  formats, and no audio beyond a one-second file of silence for each stem a warp sidecar sits beside
  (TagLib reads its sample rate; nothing decodes it). Every other stem is an empty file, its tags
  seeded in the stem tag cache. Jobs for separation and judging are written as running, which with
  workers off stay running.
  Behind them sit about 400 finished tracks over eleven ISO weeks (a ramp, a peak near 74, a dip, a
  rebound), under synthetic IDs `DemoHistoryNNN` that only the Dashboard's job history reads: Tracks
  lists from the playlist, staging and the library, not from jobs. Their weeks end in the current
  one, and a few canceled judgings and retried separations give the stage totals some failures.
  The library songs (`library.json`) carry what a real machine recorded for the same songs: loudness,
  tempo, genre, familiarity, and how the auto warp fared (ADR 0075), which the sidecar and
  beatdetect's reading are built to reproduce. Each finishes in a week of the history, which counts it.
- **The verdicts are real, and refreshed from the ledger.** `demo/Crateside.Demo/verdicts.json` holds
  the newest run crateside recorded for each judged demo song: key, confidence, sections, sources,
  candidates, lookups, the whole evidence (detectors, chord stream, key lifts, chord starts and
  timeline) and the real judged date, which the demo uses as it stands. `readings.json` holds what
  the lookups and the person recorded for each song (ListenBrainz listeners, Wikipedia pageviews,
  the Wikidata item, the genre labels heard, the person's own genres and familiarity answers), so
  familiarity and genre read as the real app reads them. Neither file is edited by hand:
  `scripts/refresh_demo_data.py` rebuilds both, and the genre of `library.json`, from the ledger
  opened read-only, through `scripts/screenshot-keys.json` (the newest run whose source URL carries
  the song's key). **Run it before every retake of the README's screenshots**: the recorded data
  gains fields as crateside records more, and a copy left alone drifts from the real pages (one
  exported once in 2026-11 lacked the key lifts and chord starts, and had stale familiarity).
  Upload IDs, paths and anything of the maintainer's own are not in it: every `input` path is
  stripped at any depth, and the script refuses to write when its output still holds a drive path
  or a profile name. What stays the demo's own: stages, hours, loudness, auto warp fates, the
  showcase song's windows and added sources.
- **The Tracks screenshot stops after 17 rows**; the Dashboard is the full page.
- **`scripts/screenshots.py`** builds that library, starts crateside on port 5099 against it and
  takes the README's screenshots, so all of them come from one state. Relative times ("3 min ago")
  and the dates of the history follow the day the library is written, since the pages read the
  clock directly.
- **Covers and the page shots' song come from a running crateside, by key.**
  `scripts/screenshot-keys.json` maps each demo song to the key crateside holds for it, never by
  title; the script reads that app's `/art/<key>` over GET. A song that app has no picture of takes
  the cover of its own upload instead: the picture StemForge embeds in that video's download
  (`stemforge-cli download`), cropped square. The track-page shots use *Taylor Swift - Style*, in
  the ReadyToMove stage so the warp view has the mix, instrumental, vocal and drums lanes: a
  kept source, a drums guide, a sung vocal and one warp that every stem agrees on. Without such an
  app the demo falls back to made-up covers and silence.
