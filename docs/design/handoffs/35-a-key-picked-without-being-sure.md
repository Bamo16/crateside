# Handoff 35: a key picked without being sure, and the judge's windows before stems

Brief 35, UX pass 35, issue #270 · drawn against `d7d413a`
Canvas:`Crateside Not Sure.dc.html`, one turn. **1a** is the song page on Seven Lions, OAKS – *Summer*
(`tqeWraoXsd0`), **live**: press *I'm not sure*, choose *Not sure* and a key, use *Any key*. **1b** is every
state of the key picker. **1c** is the song page on Aiobahn, somunia – *wish* (`kqHYw3YS24g`), before stems,
**live**: play a window, open a tag, click the ruler or the waveform (nothing sounds). **1d** is every state
of the windows list and the source timeline. **1e** is sureness and new evidence, with the narrowest column.
**1f** is Tracks. In the Design artifact 1a also has a tweak, *evidence* (`none`, `detectors`, `page`), that
shows new evidence arriving; the file here holds it at `none`.

**The rule:** a call of the user's is graded in one place and doubted in one place. *Basis* says what the
call rests on and holds the button; the picker is for another key.

**Real in the drawings:** *Summer*'s whole-track keys and scores, its windows' names and times, *wish*'s
choices, and *wish*'s windows with their whys and readings (all from the brief and the issue).
**Filler:** *Summer*'s window readings, other than Essentia's C minor on both and G minor from keydetect and
madmom on the Intro; both BPMs, genres, judging dates and *wish*'s length (3:58), waveform and whole-track
scores; every filter count; the re-read madmom score; and anything in [brackets]. The three-way and
one-choice pickers and the judged F minor are invented cases. That the judge named A major on *wish* is
**inferred**: its word is *detectors only*, and F♯ minor, which keydetect alone names, would read *over a dissent*.

## 1. Sure and not sure, at Basis (1a, 1e)

- **On a call of the user's, *Basis* shows `basis.line`**, not `basis.word`, sure or not:
  `your call, not sure, against 2 detectors (A♯ major, C minor)`. It is the one line that says what the
  sureness is weighed against, and today it is only a hover on Tracks. Run it through `ProseText` for the
  `♯`, and keep each key on one line. Every other verdict keeps the word.
- **One button at the right of that line**, `.outline small`: *I'm not sure* on a sure call, *I'm sure now*
  on a not-sure one. Drawn only where the run is `DecidedBy.Person` with a key. Disabled while it saves.
- **What came of it**, `role="status"`, 12.5px `--text-75`, under the list, until the next action or the end of
  the visit: `Not sure, recorded. Confidence HIGH → LOW. The stems are tagged G minor and in Key caveat.`
  and `Sure, recorded. Confidence LOW → HIGH.` The confidence half is left out when it did not move. The
  sure line says nothing of Key caveat, since another reason may keep the stems there.
- **Refused:** `The ledger refused it: …` in `--red` in the same place, `role="alert"`; nothing else changes.
- **The header** needs no new markup: the calculated word (red for LOW) and `your call, not sure ↓`.
- **ADR 0119's *not sure*** is unchanged and gets no button. Its caption opens with its grounds
  (`detectors only, not sure`); a call of the user's always opens with `your call`.

## 2. The key picker (1a, 1b)

In this order: the lead, *How sure are you?*, the split line, the choices, *Any key*.

- **The radios:** a `<fieldset>` with the legend *How sure are you?*, *Sure* and *Not sure* inline, 30px tall,
  gap 18. Under them (beside them where there is room), 12.5px `--text-60`: `Either way the stems are tagged. Not sure
  leaves the confidence to the evidence and puts them in the Key caveat Collection.` *Sure* is checked on
  every visit and after every save. **A refused save keeps what was chosen.**
- **One row per choice**, `168px minmax(0, 1fr)`, gap 16, padding 8px 0, a `--line` rule above each. Under
  a 40rem container the row stacks, button first (1e).
  - The button is `.outline`, 32px at least, left-aligned, and reads **`Use G minor`**: *Use* at `--text-60`, the
    key mono 13.5/500. Its text goes in `aria-describedby`.
  - Beside it, who named it (13px `--text-75`), then `Describe`'s sentence as written (12.5px `--text-60`),
    in full and never clipped.
- **The lean:** a tag, `Evidence leans here`, before `Lean.Because`, which already holds everyone who named
  the key, so the names are not listed twice. 11.5/500 on `--text` 12%, radius 3, **no border**, so it does
  not read as a button. No sentence. None on a tie, and none where there is only one choice.
- **Order:** the lean, then the keys with its notes, then the rest as `ChoicesFor` has them. Pass the same
  order to `Split`, so the line and the rows run the same way.
- **A judged key that nothing else names** leads the split line, since the sentences are then about a
  key with no row: `The judge named F minor, which no detector or page names: it is under Any key.`
- **A modal choice** reads `Use D Dorian`; where its tag is the lean's own key, `Describe` returns nothing and
  the row says `Tagged as D minor.` (not drawn).
- **Spelling:** `KeyChoiceMarks.Say` for everything in the box: buttons, both leads, the *Any key* options and the
  result line.
- **After a pick:** `C minor, not sure, recorded. Confidence HIGH → LOW. The stems are tagged C minor and in
  Key caveat.`, at the foot of the box and **outside the fold**. Before stems: `The stems will be tagged A
  major and put in Key caveat.` A needed box turns into the closed optional one, so move focus to
  this line (`tabindex="-1"`).
- **`Needs` must leave out the user's calls.** LOW with `DecidedBy.Person` takes the optional form.
- **One change of words** in the needed leads: `Pick the key you hear, or the one you want to try; …`.
  *The key you hear* alone tells a user who cannot name a key that they may not pick.

## 3. New evidence (1a's tweak, 1e)

- **It is a finding**, in `TrackFindings` under the player, with `.finding`'s red border. That slot already
  holds what stops a track, with its buttons, and red matches the *Needs attention* chip that
  led the user here. On the song page only: the Tracks row panel already says it in its sentence.
- `**New evidence names another key.** madmom and Essentia now read C minor. You were not sure of G minor.`
  The middle sentence is `newEvidenceAgainst` as written.
- **The ways out, left to right:** *See the page ↓* (only for a page's reason; its row in Pages), *Pick another
  key ↓* (opens the fold and puts focus on the checked radio), *I'm sure now* (`.outline`). No ×.
- While it stands, *Basis* has no button; its line ends ` · new evidence ↑`, a link to the finding.
- After *I'm sure now* the box goes and `Sure, recorded. Confidence LOW → HIGH.` takes its place.

## 4. The judge's windows, in Evidence (1a, 1c, 1d)

- **Where:** the right column, under *What the detectors reported*. **It stays after the stems exist.** The
  drawer shows one window at a time; this is where two are compared. So the subtitle's link always reads
  `2 judge's windows ↓` and points here, and nothing links to a timeline that may not be drawn.
- **Heading:** *Judge's windows*, *Your windows*, or *Windows* where both asked; only then does each row carry
  the drawer's *yours* / *judge* chip. Under it, 12.5px `--text-60`: `In bold, the readings that name A major.`
- **A table, a column per detector**, one `<tbody>` per window. First a header cell across the three: the label
  (500), the span (mono 12, `--text-60`), the ▶ at the right, then the why in full through `ProseText`. Then the
  three readings, mono 13: the verdict's key 600 `--text`, any other key 400 `--text-60`, the score after it.
- **The span** is `0:00–0:30`, and `bars 57–72 · 1:45–2:15` with a warp. **The why** is the drawer's, with its two stand-ins
  (`Given by you.`, `The judge asked for it, and crateside ran it unattended.`). A detector with nothing
  reads `never read it`.
- **The mix gone:** no buttons, and one line under the heading: `The mix is not on disk any more, so the
  windows cannot be played. Get the mix again from the player.` The link goes to the player's picker.

## 5. ▶ on a window

- `▶ Play` / `❚❚ Pause`, `.outline small`, 82px at least so it does not change width; named `Play Intro` / `Pause
  Intro`. The drawer's own says `▶ Play window`. Both show the same state.
- **It always starts at the window's start and stops at its end**, through the page's one player, which
  shows its position. *Pause* stops there; the player's own play goes on from that spot and past the end.
- Playing one window stops another. A seek while one plays leaves the window: the music goes on from the
  new spot and the button reads *Play* again.

## 6. The source timeline (1c, 1d)

In `WarpView`'s place and under its id (`#warp-view`), wherever the track has an upload and no stem. The
stem timeline replaces it at the first stem.

- **Head line:** `SOURCE`, `the full mix · 2 judge's windows`, *Judge again*. Its form opens as it does
  today, in minutes and seconds, and a drag on this ruler adds a range as on the warp view.
- **Always the whole track:** no View row, zoom, Grid, Follow, Loop, Snap or edit controls. Nothing here is finer
  than a window, and the player's slim waveform is already the overview.
- **Rows** on the warp view's grid (200px, 12, the plot): the ruler (49px: window tags at the top, a tick and time every
  30 s, each label to the right of its tick), **Mix** (one 64px lane, `what the stems will be cut from`), **Key**
  (`KeyLane`'s strip). No axis row: without bars, the ruler is the axis. No chord lane: at the
  whole track a two-second chord is about 7px, too narrow for its name.
- **Tags** hold the label alone; the title adds the span. Bands, dashes, the open tag and the drawer are the
  warp view's. The ruler seeks and plays, the lane seeks, as there.
- **No verdict yet:** the Key row stays, empty, with `no key yet`. **Peaks not read yet:** a teal `● reading the mix…`
  in the lane; ruler, tags and Key are drawn without waiting.
- **The mix gone and no stem:** the head line alone, `the mix is not on disk any more · its 2 windows are in
  Evidence ↓`.

## 7. Tracks (1f)

- **The chip reads `Your call, not sure`**, after *Page changed* and before *All*, tone `plain`, shown at 0.
- **On:** `keys you picked without being sure`. **Empty:** `No call of yours is marked not sure.` In this view a title
  links to `/song/{key}#evidence-why`, where the button is.
- **The Basis word of a not-sure call is `--text`, not red**, whatever its grade, and red only with
  `notSureEvidence`. Its stems are out and it is not among *Needs attention*. A kept verdict (`over a
  dissent, not sure`) stays red, which with its first words keeps the two apart.

## Where this leaves the UX pass

1. **The chip is `Your call, not sure`, not `Not sure`.** The Basis column says `…, not sure` on kept verdicts
   too. A chip *Not sure* reading 0 above such a row would say the two are one thing. This is the row's own word.
2. **New evidence is a finding under the player**, not a notice in Evidence, which on a song with stems
   is below the sample list, the warp view and the picker.
3. **A column per detector, not `DetectorRows`.** Three rows of five columns per window put the same
   detector's readings far apart. `DetectorRows`, with band and runner-up, stays in the drawer.
4. **`Use G minor`, not `G minor`.** Under two radios, a row of key names looks like the next thing to choose,
   with a button to follow. These save at once, and *Use this key* below already says it that way.

## Found while drawing

1. **`B♭ major` on the picker becomes `A♯ maj` in the header** as soon as it is picked. The brief settles
   the picker only; this is the case for the rest of the page to follow.
2. **`Choose` carries the run's `Windows`, but the whys and the judge's key belong to the judge's run.**
   The list and the lean both have to read them from there after a call of the user's.
3. **The timeline needs the track's length before the peaks are read**, for the ruler, the bands and
   the Key row. I did not check whether a source's length is kept anywhere.
4. **A not-sure pick on seen evidence** can bring the finding straight back, as the UX pass says. In 1a's
   tweak it does: *Not sure* and *Use G minor* leave the box standing. Its first recommendation, a newer
   run counting the evidence as seen, reads better on the page.
