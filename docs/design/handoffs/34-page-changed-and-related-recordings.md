# Handoff 34: a cited page has changed, and a related recording

Brief 34, UX pass 34, issue #269 · built against `619f0565`
Canvas: `Crateside Page Changed.dc.html`, one turn. **1a** is Track details' Evidence on
*Caramelldansen*, **live**: read the change, open *Related recording…*, choose *Speed-up*, type 3,
*Count as related*, then *Not related* or *Seen*. **1b** is every state of a page row, at the 492px column.
**1c** is the narrowest column, 426px. **1d** is Tracks: the chip at rest, on, and on with nothing in it.

**The rule:** a page has one home, its row under **Pages**. What it states now, whether it counts, what
changed and every action on it are there and nowhere else. *Why this key* says only what the page did to
the grade, and *Human sources* says only what the judge read at the time.

**Real in the drawings:** the keys, sections, edit dates and editors of *Ready to Go* and
*Caramelldansen*, and *Lollipop*'s keys (from the page-history note). **Filler:** detector scores,
runner-ups, contributor counts, the judge's sentences, the 29 December read dates, the genres, *Ready to
Go*'s BPM, every filter count but *Page changed* 3, and anything in [brackets].
*Lollipop* is drawn with no edit date or editor to show that case; its real page has both.

## 1. One home for a page (1a)

- **`Pages the lookup found` becomes `Pages`**, and every page in the verdict's `basis.pages` has a row,
  the judge's own included. Match rows by normalized address, so a page the lookup found and the judge
  also cited is one row.
- **`Pages looked up` becomes `The lookup`.** Beside a heading that says *Pages*, the old one reads as
  the same list. Its content does not change.
- **The section must show without an upload.** `PageCorrections` draws nothing when `Row.HasUpload` is
  false. Draw the rows whenever there are any; keep *Add a page* behind `HasUpload`.
- **Why this key** keeps its lines as `KeyText.BasisReadings` writes them. On a changed page's line, add
  ` · changed since the verdict ↓`, a link to that page's row (`--text`, underlined, offset 3px). This is
  what makes the change visible without hovering.
- **Human sources** gets a quiet tail on its heading, `· as the judge read them, 27 Sep` (12px/400, not
  caps), so an old key there is dated and does not contradict the row. A source whose page has a row
  loses its *Remove* button and gets `As it stands now, in Pages ↓` (12px `--text-75`, underlined). A source
  with no row keeps *Remove*.
- ***Not this song* on a page only the judge cited** does what *Remove* did there (`RemoveSource`), and its
  *Undo* does `RestoreSource`. One page, one way to drop it.

## 2. The page row (1b)

Two columns: the text (`minmax(0, 1fr)`) and a fixed **136px** action column, gap 16. Buttons are
`.outline`, full width of the column, stacked with a 6px gap, so every title wraps at the same place. Row
padding 10px 0. Text lines 3px apart: site and link (13px), keys (mono 12.5, `--text-60`), status (12px,
`--text-60`). Everything else sits under both columns, 10px apart, in this order: **notice, form, result,
readings**.

| the page | status line | actions |
|---|---|---|
| this track's recording | `Counted` | *Related recording…*, *Not this song* |
| added or promoted by the user | `Added by you · counted`, `Counted at your say` | *Related recording…*, *Undo* |
| proposed by the judge | `Proposed by the judge · not counted`, then `Interpolated here, no shift` | *Confirm…*, *This recording*, *Not this song* |
| confirmed as related | `Counted · sped up here, +3 semitones` | *Change…*, *Not related* |
| unconfirmed, not this song, shown | as today | as today |

- **Proposed is amber**, as *Unconfirmed · not counted* is: both wait on the user. Its second line is
  `--text-60`.
- **The relation in words**, which also says which way round it goes: `sampled here`, `interpolated here`,
  `sped up here`, `related recording`. *A speed-up* alone could mean the page or the track.
- **The shift in words**: `+3 semitones`, `−1 semitone` (a true minus), `no shift`.
- **A confirmed page's keys**: `Eb major → F# major`, what the page states at `--text-60` and the key that
  counts at `--text`/500. With no shift there is one key and no arrow.
- A confirmed page has no *Not this song*: *Not related* first, then it is an ordinary row again.

## 3. The changed notice

A box: `--surface`, 1px `--text` 16%, radius 8, padding 10px 12px 12px. **Monochrome.** It is a note to read,
not a fault and not a turn, so neither red nor amber, and no `role="alert"`.

- **Head:** `Changed since the verdict` (12.5/500), the **kind** in the band chip's shape (mono 10.5/500,
  1px `--text` 30%, radius 4), then *Seen* (`.outline`) at the right.
- **One line per changed section**, a `<dl>`: the section (`--text-60`), then `F# major → Eb major` in mono
  12.5, the old at `--text-60` and the new at `--text`/500. A missing side reads `none`. No section name:
  the keys start at the left edge.
- **`edited 2026-09-30 by eljest`** (12px `--text-60`, the date mono). Either half drops when null; the
  line goes when both are.
- No second link to the page: the row's title is the link, directly above.
- ***Seen*** is disabled while it saves. Saved: the notice goes and the summary takes its place. Refused:
  the notice stays, with the reason in `--red` at its foot. With more than one page on the track its accessible
  name says which (`Seen: Ready to Go by Republica`).

## 4. The form

*Related recording…*, *Confirm…* and *Change…* open the same form under the row, in the same box as the
notice; the button carries `aria-expanded` and a `--text-60` border on `--raised` while it is open. One form
is open at a time on the page. The form, and after it the result line, sit directly under the row, above the
notice: below the notice the form opened off the bottom of the window and the press seemed to do nothing
(#269). Opening scrolls only as far as needed to show the whole form clear of the pinned player.

- **Legend:** `How this track uses the page's recording`. **Radios** in one wrapping row, 28px tall, gap 18:
  *Sample*, *Interpolation*, *Speed-up*, *Other*. Nothing chosen for a new one; a proposal or a confirmed
  page starts on what it holds.
- **Shift, semitones:** 68px, mono 13/500, starting at 0. Help under it, 12px: `From the page's recording
  to this one. Match the pitch or the tempo; 0 if the music is used as it is.`
- **Both tempos beside the box**, when the counted reading has one: `page ~138 BPM · this track 164.00`,
  through `TempoFormat`. They are the two figures needed to match by tempo. No ratio, no suggested shift,
  and only inside a form the user opened, so it is not the tempo hint the brief rules out.
- **Out of range:** the box's border goes `--red`, and `The shift is -11 to 11 semitones.` shows under it on
  the keystroke. *Count as related* is disabled until a relation is picked and the shift is a whole number
  in range.
- **Refused (409):** the form stays open with the API's reason, as written, above the buttons.
- **Buttons:** *Count as related*, then *Cancel*. Enter submits.
- **Focus:** the first radio (or the chosen one) on open; back to the opening button on *Cancel*; the
  result line (`tabindex="-1"`) after a save, since the button that was pressed may be gone.

**One departure from the UX pass:** *Count as related* is `.primary`, not `.outline`. *Judge from these
bars*, the other form on this page, pairs `.primary` with an outlined *Cancel*, and two outlined buttons
side by side do not say which one saves.

## 5. What came of it

The API's `summary` shows **under the row acted on**, 12px `--text-75`, `role="status"`, and stays until the
next action or the end of the visit. The page-wide message line stays for *Add a page*.

**When the confidence or the key moved, the page adds it:** ` Confidence MEDIUM → HIGH.` The header strip is
out of sight from here, and `The judged verdict stands` alone would read as if nothing changed. The page
compares the row before and after its refresh; the API does not change.

*Not related* can bring the notice back: the confirmation was the baseline, and without it the page has
changed since the verdict again. That is right, and 1a does it.

## 6. Readings

A closed `<details>` in the panel's own fold style, `▸ 3 readings`, last under the row, on changed and unchanged pages
alike. **Not drawn for one reading.** A table, newest first:

| column | holds |
|---|---|
| Read (22%) | the date, or `no date` where `isTimed` is false; `counted` under the first when the page counts |
| Last edit (34%) | the date, the editor under it; `not given` when both are null |
| Keys the page states (44%) | each key once, its sections under it: `Eb major` / `Intro, Verse, Chorus` |

- On a confirmed page the table keeps the page's own keys, with `Keys as the page states them, before the
  shift.` under it.
- **The reading the verdict rested on is not marked.** The API gives no index, and matching
  `sections[].was` against the readings guesses wrong when a page goes back and forth, as 41% of key
  changes on TheoryTabs do. The notice's *was* column already says it.

## 7. Tracks (1d)

- **One chip, `Page changed`, with its count**, after *Clip off a bar line* and before *All*. It shows at 0,
  like the others. `?filter=pagechanged`, tone `plain`.
- **On:** the gist reads `a page the verdict cites states another key now`. Columns and rows are unchanged; the
  basis hover already ends `… changed since the verdict`.
- **In this view only, a song's title links to its Pages** (`/song/{key}#pages`), which is what the
  user came for.
- **Empty:** `No cited page has changed since its verdict.`

## 8. Found in the code while drawing

For the build to settle; none of them blocks it.

1. **A new section borrows another section's old key.** `PageChange.Between` falls back to `was[0]` when the
   baseline has no such section, so *Caramelldansen*'s new Intro would read `F# major → Eb major`, though the
   page had no Intro. The canvas draws `none → Eb major`, as the brief describes. The fallback is right only when
   the baseline states one key for the whole song (`was[0].Section` is null).
2. **A 409 can come after the mark is saved.** `PageChoices.RelateAsync` writes the relation, then rules; when
   the ledger refuses the ruling, the answer is a refusal but the page is already related. Undo the mark
   there, or refresh the row and show the reason as the result. The form must not say *Not saved*, and the
   canvas does not.
3. **One key, two spellings.** The row shows the page's `Eb major`; the line in *Why this key* shows the ledger's
   `D♯ maj`. The basis lines are drawn as they are written, as asked. Spelling `StatedKey` the way the page does
   would end it.
4. **`over a dissent, not sure`** takes three lines in the 100px Basis column and overfills a 46px row.
   *Ready to Go* will show it at the top of this filter.
5. ***This recording*** has no API yet, as the UX pass says. It needs one that marks a proposal as the track's
   own recording and answers with a `summary` like the others.
