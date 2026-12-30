# Handoff 36: require Premium audio

Brief 36, UX pass 36, ADR 0128, issue #272 · drawn against `9b45d11`
Canvas: `Crateside Require Premium.dc.html`, one turn. **1a** is Tracks while downloads are paused, **live**: press
↻ (the first check changes nothing, the second resumes) or *I don't have Premium*. **1b** is every state of the
notice, in Bar, Flush and Pin and at 640 and 420. **1c** is Settings, **live**: *Get premium audio*, *Stop*, *Try
again*, *Non-premium*. **1d** is every state of its two rows. **1e** is one library track, **live**. **1f** is its other
states, the Tracks row and the mark. **1g** is adding a source with no Premium, **live**. **1h** is every state of the
add forms. **1i** is a parked upload, and every refusal elsewhere. In the Design artifact 1a, 1e and 1g also have
tweaks (the reason; how a run ends; what the upload has); the file here holds them at their defaults.

**One decision is newer than the brief:** an added source asks for Premium first too, and the form asks the user
each time before it takes a poorer file (section 6). It replaces the brief's *adding anyway is the acceptance*, and
the issue's *that source is fetched without the flag*.

**The rule:** the pause is said once, on every page. A track says only that it waits, in the same three words
everywhere: `waiting on YouTube`.

**Real in the drawings:** 785 tracks, about 30 in the library and 15 in Staging, and 6 minutes for 3 passes
(`75 + 95 × passes` seconds). **Filler:** the 47, 45 and 2, every result count, set names, keys, BPMs, times, which
song is in which state, and anything in [brackets].

## 1. The pause notice (1a, 1b)

- **Under the header, before the page.** `PageHeader` draws it after its `<header>`, so all five pages get it from
  one place; the not-found page has no `PageHeader`, so `MainLayout` draws it there. Not above the header: the tabs
  and the search would move down whenever it comes, and below 700px the search's open bar is fixed to the top of
  the window and would cover the notice, not the header.
- **Not sticky.** It scrolls away under the pinned header, and `--pin-nav` and the player's offset do not change. Where
  the header has a bottom margin (Bar, Pin), the margin moves below the notice.
- **Look:** `#2a2417`, 1px `--amber` 40% below, padding 12px 22px, no icon and no ×. Words left
  (`flex: 1 1 440px`), button right, gap 28; when they do not fit side by side the button goes under the words.
- **Line 1**, 14px, `role="status"`: `YouTube downloads are paused.` (an `<h2>`, 600, `--amber`, which labels the
  `<section>`), then the reason and the fix:

| the check | the words |
|---|---|
| `NotSignedIn` | The browser crateside reads its sign-in from is not signed in to YouTube. Sign in again there. |
| `AccountNotPremium` | crateside is signed in to YouTube, but that account has no Premium. Check which browser profile StemForge reads its cookies from. |
| `CookiesUnreadable` | The browser's cookies cannot be read. Fix the cookie source in StemForge. |
| `NoCookieSource` | crateside asks YouTube for Premium audio, and StemForge has no browser to read your sign-in from. Set a cookie source in StemForge, or choose *I don't have Premium*. |
| `Undetermined` | crateside cannot tell whether the browser is signed in: YouTube's page no longer says clearly. Update StemForge; until then, check the sign-in by hand. |

- **Line 2**, 12.5px `--text-75`: `4 downloads waiting · everything else goes on · checked 3:42 PM ↻`. At none, `No downloads
  waiting`. The count takes in the tracks a *Get premium audio* run still has to download.
- **The same answer:** `checked 3:44 PM, no change`. **`Unknown`:** the reason that began the pause stays, and the line
  ends `checked 3:42 PM · tried 3:57 PM, no answer`. So keep the reason apart from the last check's outcome.
- **Only line 1 is the live region.** After a press of ↻ with the same answer, announce `Checked again, no change`; the
  15-minute checks announce nothing unless the reason changes.
- ***I don't have Premium*** is `.outline`, with `Use the best audio on offer instead. Undo it in Settings.` under it
  (`aria-describedby`). Disabled while it saves.
- **When it ends**, one quiet line on `--surface` takes its place for 20 seconds, the toasts' time: `YouTube downloads
  resumed. The sign-in has Premium again. 4 downloads to go.` or `Non-premium. Downloads go on with the best audio on
  offer. Undo it in Settings` (a link).

## 2. A track that waits (1a, 1i)

- **Chip:** `waiting on YouTube`, the dashed style, which already means a deliberate hold. Not amber: the notice is
  the user's turn, not each of the rows. **Stage strip:** `○ Download · waiting on YouTube`, dashed.
- **Next:** `YouTube downloads are paused: not signed in to YouTube. This one downloads by itself once that is fixed.`
- **Dashboard**, *Background work*: the Download line reads `paused · 4 waiting` in `--amber`, not *idle*.

## 3. Settings, *Source downloads* (1c, 1d)

Two rows, first in the section.

**YouTube audio:** `Premium` · `Non-premium`, the `.pill` pair, in a labelled `role="group"` with `aria-pressed`. Gist:
`Premium takes Premium audio or nothing: an upload without it waits for your say. Non-premium takes the best on offer
and says nothing about it.` While paused, the status line is `Downloads are paused: not signed in to YouTube.` in `--amber`.

**Tracks below premium:** drawn under Premium only. The name says what is counted, so the button can keep its
decided name.

| state | shows |
|---|---|
| at rest | `47 tracks · about 4 h 30 min on the GPU`, *Get premium audio* |
| none | `Every track is at premium.`, no button |
| confirm | the `.confirm` block, `.primary` *Get premium audio* and *Cancel*: both numbers, the tracks that need no GPU, library and Staging apart, what stays, the Recycle Bin, and `A file that is open in Live is skipped, so close Live's sets first.` |
| running | `12 of 47 done`, *Stop*, a 4px teal `<progress>`, then *Cutting* (track, elapsed, estimate) and *Next* |
| held | the bar goes `--text-50`, and an amber line says why: `Waiting on YouTube: downloads are paused. It goes on by itself.`, or `Separation is paused.` with a link to the Dashboard |
| another track has the GPU | *Waiting* `for Whitney Houston – I Wanna Dance with Somebody, a new track` |
| stopped | `Stopped at 12 of 47. The one being cut finishes; the rest are as they were.` |
| done | `41 of 47 are at premium now.`, then the skipped, by reason |

- **The first line counts what is left**, during a run too, and is right again as soon as it ends.
- **Skipped, a group for each reason**, each with one sentence and linked track names, until the next run:
  - `Open in Live · 2` (`--amber`, with the file names): `Their new stems are cut and waiting. Close the sets in Live,
    then try again; the GPU is not needed.`
  - `No Premium on the upload · 3` (`--text`): `Left as they were, and out of the count from now on.`
  - `Failed · 1` (`--red`): `Left as it was, and still in the count.`, and the reason. The brief's table has no row
    for a download or a cut that fails; there has to be one.
- **Non-premium during a run** ends it as *Stop* does. So does *I don't have Premium*.

## 4. One track (1e, 1f)

**At the top of the sample list, in the line that offers *Switch to Instrumental*** (`.near-silent`), above the marks it is
about. `StemList` is on the song page and in the Tracks row, so both get it; in the row it spans both columns.

- **At rest:** `3 files are below premium: format 140, 130 kbps.` *Get premium audio*. `2 of 4 files …` where some are not;
  `The download is below premium: …` for a track with no stems.
- **Confirm**, in its place, 640px at most: the estimate (`3 passes on the GPU, about 6 minutes`); that the new files take
  the place of the old ones in the library; `Your warp, the clip starts, names, tags and marks stay as they are.`; the
  Recycle Bin; and, as `StemConfirm` does, the sets that use them: `Close them in Live first; a file that is open is
  skipped.` In Staging there is no line about sets. With no stems: `No GPU. The track stays parked for no key:
  nothing is detected or judged again.` Focus goes to the block, and back to the button on *Cancel*.
- **Running** (`role="status"`): `● Downloading the Premium audio.`, `● Cutting the stems again.`, `● Replacing the files.` in
  `--teal`, then `The files below stay in use until the new ones are ready.`
- **Stage strip:** a new pass, *Get premium audio*: Download · Detect and Judge skipped · Separate · **Replace** (in place of
  *Stage & tag*) · `✓ Warp · kept`.
- **Done:** `At premium since 4:12 PM. 3 files were replaced; your warp, clip starts, names and tags are as they were. The
  old files are in the Recycle Bin.` Until the end of the visit.
- **A file open in Live:** the others are replaced, and the line names it, with *Try again*. Its mark stays, and *Replace*
  is amber in the strip.
- **No Premium on the upload:** `This upload has no Premium audio, so nothing was changed. To get better audio, swap to
  another upload.` The button does not come back.
- **In Tracks**, the row keeps its own chip while it waits its turn, and reads `premium · downloading` or `premium ·
  separating` (teal) only while it is worked on. Otherwise a run would put 30 finished tracks back among *Unfinished*.

## 5. The mark (1f)

`below premium`, in the neutral flag's shape: 11/500 `--text-75`, 1px white 24%, radius 4. **No longer amber:** the user may
leave the file as it is, and three amber pills on each of 47 tracks would drown the color. Its hover:

- `Format 140, 130 kbps. Premium is 141 or 774.` (no kbps where none is recorded). It names no cause.
- `This upload has no Premium audio; this is the best it had. Format 251, 128 kbps.`, only where that is known.

No mark where no format is recorded, or under Non-premium.

## 6. Adding a source (1g, 1h)

*Add source* asks for Premium. If the upload has it, the form closes and the source downloads, as today. If not, nothing
is downloaded and **the form asks**:

> **This upload has no Premium audio. Add it anyway?**
> The best it has is AAC at 130 kbps, and that is what would be kept beside your stems. Nothing has been downloaded.
> *Add it anyway* · *Cancel*

- It takes the place of the note and the buttons, in a `--surface` box with a 1px `--amber` 50% border: a question for
  the user, not a fault, so neither red nor `.danger`. *Add it anyway* is `.primary`.
- **It asks every time the form is used.** An earlier *Add it anyway*, for this upload or another, does not count.
- The fields stay as they were typed. **Editing one takes the question away**, and *Add source* asks YouTube again.
- **Focus goes to the question** (`tabindex="-1"`), not to a button, and **Enter in a field never accepts.**
- While it asks YouTube: `Checking…`, disabled, and `Asking YouTube for its Premium audio. Nothing is downloaded yet.`
  *Cancel* works. Where the best format cannot be read: `crateside could not read what it has instead.`
- **With the session at fault the form does not blame the upload.** Already paused, the note says so before the
  press; failing at the press, the pause begins and the form stays filled in. Either way the source can be added, and
  waits with the others.
- **A source that waited is asked about later, in the sample list.** Its line under *Other sources* reads `waiting on
  YouTube`. If the upload then turns out to have no Premium, the same question opens under that line, with *Add it
  anyway* and *Don't add it* (which takes the source off the plan). The track is not parked. An amber flag in the
  Tracks notes, `source: your call`, leads there; `FlagTone` has no amber yet.
- **Add track** asks the same way (`… and every stem would be cut from it.`), and *Add it anyway* there is *Use it
  anyway*. While paused: `YouTube downloads are paused, so this waits with the others. If the upload has no Premium
  audio, the track parks and asks you.`
- Under Non-premium, for other sites, and for a file already on disk, nothing is asked.

## 7. A parked upload (1i)

- **The finding:** `This upload has no Premium audio, so nothing was downloaded.` Then, for `NoPremiumLadder`: `It is a video
  upload rather than a YouTube Music track. If a song version exists, swapping to it gets better audio than anything
  separation can recover.` For `SourceHasNoPremiumAudio`: `It offers nothing better than its freely available formats.
  Your sign-in has Premium, so nothing is wrong there.`
- The better-upload suggestion goes under it, in the same column, 13px; the button stays at the top right. Its last
  words become `open it, and swap to it if it is`.
- **Chip:** `parked · no Premium`, in place of *poor audio*: there is no audio. *Next* is unchanged.
- **After *Use it anyway*** the finding goes and the strip reads `○ Download · queued`, or `waiting on YouTube`.

## 8. Refused elsewhere (1i)

Nothing is replaced. The reason shows where that action already reports a problem.

| from | the upload has no Premium | the sign-in is at fault |
|---|---|---|
| *Swap source*, under its box | That upload has no Premium audio, so it was not measured against the mix. The swap below starts the track over, and asks you about the audio there. | YouTube downloads are paused: not signed in to YouTube. Nothing was swapped. |
| *Judge from these bars*, and the whole track, in the form, which keeps its ranges | The full mix is not on disk, and this upload has no Premium audio, so it was not downloaded. Nothing was judged. | YouTube downloads are paused: not signed in to YouTube. The full mix is not on disk, so nothing was judged. |
| *Get the mix again*, on its row | couldn't download it: this upload has no Premium audio | couldn't download it: YouTube downloads are paused |
| *Download the missing ones* | one line: `No Premium on the upload, 3:` and the names | Stopped after 12: YouTube downloads are paused. The other 9 were not tried. |

## Where this leaves the UX pass

1. **One *Try again* for the tracks open in Live, not one each.** Closing one set can free several; what is still open is
   skipped again.
2. **The mark is not amber**, which the pass left open.
3. **The notice is under the header**, which the pass left open.
4. **A failed group** joins the skipped list.

## For the maintainer

1. **Stop, and downloads made ahead.** Nothing says how far downloads may run ahead of the cuts, so a run could have
   dozens waiting for the GPU when *Stop* is pressed. The drawings have one track downloaded ahead of the one being cut, and *Stop* drops it.
   For that, the old source is replaced together with the stems, not before the cut as step 2 of the issue has it.
2. **Who goes first on the GPU.** Not decided anywhere. The drawings put a new track ahead of a run.
3. **A re-judge that can never run.** A track whose upload has no Premium and whose mix is gone is refused for good:
   only parking offers *Use it anyway*. I would put that button beside the reason. Not drawn.
4. **An added source fetched again later** (*Download the missing ones*). I read *each time* as each use of the form, so
   that download would use the answer already given for that source.
5. **`Undetermined` ends only with a StemForge update** or Non-premium, as I read the brief. The fix it names,
   checking the sign-in by hand, does not end the pause, and the notice cannot say so without sounding broken.

## Found in the code while drawing

1. ***Use it anyway* may report a problem that is not one.** `TrackFindings.UseAnyway` says *There is no downloaded audio for
   this track any more* when `AcceptAcquisition` finds no acquisition record. That record is kept beside the audio, and
   here there is no audio, so it depends on where the refusal is recorded.
2. **Enter twice accepts a poor upload.** In *Add track*, `OnAddTrackKey` passes `anyway` once the shortfall shows.
3. **`PlaylistUrlAdd` skips a video with *offers no premium format*.** With a bad session that can blame uploads that
   have it. While paused it should add them all, to wait.
4. **No bitrate is kept with a file.** `StemProvenance` has the format only, so a mark has no kbps unless the build starts
   keeping it.
5. **`.finding-maybe` has no style**, so the suggestion is a third column between the text and the button.
6. ***Download the missing ones* lists failures by track key.** 1i uses names.
