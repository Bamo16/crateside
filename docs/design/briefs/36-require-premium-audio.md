# crateside: require Premium audio

Issue: #272 (require Premium audio: pause on a bad session, and bring tracks below it up to it)

Read [ADR 0128](../../adr/0128-premium-audio-is-a-setting-and-is-required-before-the-download.md)
(Premium audio is a setting, and is required before the download) and `docs/design/DESIGN.md`
(*Settings*, *Page headers*, *Track details*, *Shared controls*) first. The decisions below are settled;
layout and style are Design's, and the controls are picked in
[the UX pass](../ux-passes/36-require-premium-audio.md).

## What this is

YouTube offers Premium subscribers better audio (formats 141 and 774). crateside cuts stems from what it
downloads, so a poor download ends up in the library. With **Premium** on (the default), crateside asks
for Premium audio and gets either that or nothing. When the YouTube sign-in is at fault, YouTube downloads
**pause** and every page says so. Tracks already on disk below Premium can be brought up to it without
losing their warps.

The case: over nine days, 18 tracks in one library came down at 130 to 151 kbps because the account was
read as not Premium, and nothing stopped them. All 18 offered Premium again afterwards.

## Built and not built

| | state |
|---|---|
| `stemforge-cli download --require-premium` and `stemforge-cli session` ([StemForge #115](https://github.com/Bamo16/StemForge/issues/115), require Premium or refuse before downloading) | built, released in StemForge 0.8.0 |
| crateside reads how each download turned out, and writes a session warning into the activity feed | built |
| an upload with no Premium parks its track **after** fetching the poor file; *Use it anyway* accepts that file | built |
| a *not premium* mark on a file in the sample list | built |
| the add forms warn that an upload has no Premium | built |
| the Premium / Non-premium setting | not built |
| crateside passing `--require-premium` | not built |
| the pause, the session check, the banner | not built |
| parking with no file | not built |
| *Get premium audio*, for one track or all | not built |

## Needs

1. **On every page, while paused:** what is wrong, how many downloads wait, when it was last checked,
   *Check now*, *I don't have Premium*.
2. **In Settings:** choose Premium or Non-premium.
3. **On a track below Premium:** *Get premium audio*.
4. **In Settings, for all of them:** *Get premium audio*, with the count and the GPU estimate first, then
   progress, then what was skipped and why.
5. **On a parked upload with no Premium:** say so, with nothing downloaded, and offer *Use it anyway*.
6. **Marks** saying which files are below Premium.

## The app today

**Layouts.** Dashboard, Tracks, Track details, Tools and Settings use `BareLayout`; `MainLayout` is the
default for the rest (not found). Each renders the page body and Blazor's error bar, nothing else. **No
notice is shared by all pages.** Each page starts with `PageHeader` in one of four shapes: Tracks *Shade*
(sticky), Track details *Pin* (sticky, with the player pinned directly under it at a fixed offset),
Dashboard and Tools *Bar*, Settings *Flush*.

**Settings** has sections *Playlist*, *Work*, *Live's Collections*, *Tempo tags*, *Auto warps*, *Taking in
tracks*, *Source downloads*, *Emptying the playlist*, *Folders*, *API*. A setting is a row (name and control
on the first line, status under the control, one-sentence gist under both). A choice is a pair of `.pill`
chips that save on click. Two rows already work as *count, confirm, run*:

- *Download the missing ones*: `Not counted yet` · *Count them* → `N sources missing, about X GB` and a
  confirm block (*Download them*, *Cancel*) → `Downloaded 3 of 12…` with *Stop* → `Downloaded 11; 1
  failed.` and a line per failure.
- *True up every warp*: *Check the library* → a confirm block → a line per track that was left.

The cookie source is set in StemForge, not in crateside; crateside has no setting for it.

**A parked upload** (`TrackFindings`, on the song page and in the Tracks row panel) reads *The download did
not get premium audio.*, one of two explanations, sometimes a suggestion of a better upload (*Maybe this one
is better: YouTube Music's song upload …*), and *Use it anyway*. The two explanations:

- `This is a video upload rather than a YouTube Music track, and no premium format was offered. If a song
  version exists, swapping to it gets better audio than anything separation can recover.`
- `This source offers nothing better than its freely-available formats. The session is signed in, so that is
  a property of the upload rather than anything wrong here.`

The row's chip reads `parked · poor audio`, and its next step `check for a better upload, or use this one
anyway`. The stage strip parks at *Download*.

**The mark** (`StemList`) is an amber pill `not premium` on a file's line, hover `The upload offered no
premium audio, so this file is the best it had.` The hover is wrong where the account was at fault.

**The add forms** (*Add track* on Tracks, *Add a source* on a track) read `This upload offers no premium
format.` with the best quality on offer.

## States

### The banner

Shown on every page while the pause lasts, and on no page otherwise. It is the user's turn (amber in
`DESIGN.md`'s palette). Only YouTube downloads stop: detection, judging and separation go on, and the banner
should not suggest the app has stopped.

| check says | what is wrong | what the user does |
|---|---|---|
| `AccountNotPremium` | the sign-in works, but the account has no Premium | check which browser profile the cookies are read from |
| `NotSignedIn` | the browser session is not signed in to YouTube | sign in again in that browser |
| `CookiesUnreadable` | the browser's cookies cannot be read | fix the cookie source in StemForge |
| `NoCookieSource` | no cookie source is set | set one in StemForge |
| `Undetermined` | crateside cannot tell whether the session is signed in: YouTube's page no longer says clearly. It pauses all the same | update StemForge; until then check the browser's sign-in by hand |
| `Unknown` (a re-check only) | the last check could not reach its test tracks; the pause stands | nothing; it checks again |

- **A check that says `Premium` ends the pause**, and downloads resume by themselves.
- crateside checks every 15 minutes, at startup, and on *Check now*. A check takes about 10 seconds.
- **Waiting:** the number of YouTube downloads owed. It can be 0, after one refused action.
- **Last checked:** a time in the machine's locale.
- A **first run** of someone with no Premium, or no cookie source, meets this banner before anything else.
  *I don't have Premium* has to make sense to them.
- *I don't have Premium* chooses Non-premium and ends the pause. It is undone in Settings.
- A waiting track is not parked and not failed. Where a row or a stage strip would say `queued`, it should
  be possible to tell that it waits on the session.

### The setting

| | **Premium** (default) | **Non-premium** |
|---|---|---|
| download | Premium or nothing | the best on offer |
| upload has no Premium | the track parks | taken, nothing said |
| bad session | pause and banner | not checked |
| marks, add-form warnings | shown | hidden |

Choosing Non-premium ends a pause. Choosing Premium again changes nothing on disk; it shows how many tracks
are below Premium, with the action below.

### Get premium audio

A track is **below Premium** when its source or its stems record a format other than 141 or 774, or its
download said so. A file that records no format is not counted. An upload known to have no Premium is left
out. Measured in one library, 2026-12-29: about 50 of 785 tracks, about 30 of them in the library and 15 in
Staging.

For each track: fetch the same video; replace the old download (to the Recycle Bin); cut the stems again in
the ordinary separation line, which the user can pause; replace each stem where it is, Staging or library,
with its name, tags, warp, clip start and marks as they were. The old stems stay in use until then. The
verdict stays; nothing is detected or judged again. A track with no stems gets a new source only, and one
parked for no key stays parked.

**Before starting**, show the count and the GPU estimate (the song page and Settings already say
`N passes on the GPU, about X.`; 12 tracks is about 60 to 75 minutes).

**While running**, which may be hours and across other work: how many are done of how many, and which track
is where. A way to stop what has not started.

**Skipped**, per track, with its reason:

| reason | then |
|---|---|
| a file is open in Live | can be tried again without another cut |
| the upload has no Premium | marked so, and left out of the count from then on; the track is untouched |
| the session is at fault | the pause and banner take over; the rest waits |

On **one track** the same steps run, with the same estimate and the same skips. A library track is the case
to draw: the user's saved warp and the Live sets using the file are what they will worry about.

### A parked upload with no Premium

As today, but **nothing has been downloaded**: no player audio, no detector readings, no files. *Use it
anyway* fetches the ordinary audio; detection waits for it. The better-upload suggestion stays.

### Elsewhere a download is refused

A swap, a re-judge, judging from bars and *Download the missing ones* can each be refused. Nothing is
replaced, and the reason shows where the action was started, in the place that action already reports a
failure. An added source never parks its track: the add form's warning is the chance to accept, and adding
anyway is the acceptance. With a bad session the add forms must not blame the upload.

## Decided, not up for design

- The names *Premium* and *Non-premium*, *Check now*, *I don't have Premium*, *Get premium audio*,
  *Use it anyway*.
- One immediate retry before the pause; 15 minutes between checks. Neither is shown as a setting.
- No "download anyway" on the banner.
- Sites other than YouTube are untouched.

## Done when

With a signed-out browser, adding several tracks shows one banner on every page with the reason and the
count, and it goes by itself once signed in. A no-Premium upload parks with nothing on disk. In Settings the
user sees how many tracks are below Premium and the GPU time before anything starts, and afterwards which
were skipped and why.
