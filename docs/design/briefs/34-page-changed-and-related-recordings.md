# crateside: a cited page has changed, and a related recording

Issue: #269 (notice when a cited Hooktheory page changes, and count related recordings only when confirmed)

For the pages. The calculation and the API are built (ADR 0132); nothing on screen is. Read
`docs/design/DESIGN.md` (*Track details*, *Tracks table*, *Shared controls*) first. The maintainer
settled the decisions below; layout and style are Design's, and the controls are picked in
[the UX pass](../ux-passes/34-page-changed-and-related-recordings.md).

## What this is

A verdict rests on **pages** (Hooktheory, Musicnotes, Ultimate Guitar) that state a key. A
TheoryTab can be edited by anyone after crateside read it. crateside reads cited TheoryTabs again,
counts each page's **newest reading**, and raises **Page changed** where that reading states another
key or another Camelot number than the one the verdict was recorded on. A page can also describe a
**related recording** (the original of a speed-up, a sampled song); it counts only once the user
confirms it.

## Needs

1. **See that a page changed, and what changed**, on the song page's Evidence, under the page.
2. **Say *Seen*** to clear it.
3. **See the page's earlier readings.**
4. **Find the changed tracks** on Tracks.
5. **Say that a page is about a related recording**, see that it now counts transposed, and take
   that back.
6. **See a page the judge proposed as related**, which does not count, and confirm it.

## Where pages appear today

Evidence has two places a page shows up, and the same address can be in both:

- **What the verdict rests on**, under *Why this key*: one line per detector and per page, e.g.
  `Hooktheory, 3 contributors: gold: agrees`, `Ultimate Guitar: bronze, shown, not counted: states
  D major`.
- **Pages the lookup found**: one row per page with its site, heading, stated keys, status
  (*Counted*, *Unconfirmed · not counted*, *Not this song · not counted*, …) and an action
  (*Not this song*, *Count this page*, *Undo*), then *Add a page*.

A page the judge cited itself is under *Human sources* and in the first list, not necessarily in the
second. So "under the page" must have one home that every counted page has. That home is Design's
call, and it must not leave the same page saying two things in two places.

## Data

`GET /api/tracks/{id}`, the verdict's `basis`:

| field | means |
|---|---|
| `line` | the one-line basis |
| `pageChanged` | true while a counted page has a `change` (also on each `/api/tracks` row) |
| `pages[].site`, `url`, `tier`, `stance`, `statedKey`, `contributors`, `isCounted`, `why` | the page as the calculation sees it |
| `pages[].change` | `kind`, `sections[]` (`section`, `was`, `now`), `editedAt`, `editor`; null when unchanged |
| `pages[].history[]` | every reading, oldest first: `at`, `isTimed`, `editedAt`, `editor`, `keys[]` (`key`, `section`, `tempo`); the last is the one counted |
| `pages[].related` | `relation` (`sample`, `interpolation`, `speed-up`, `other`), `shift` (-11 to 11), `confirmed`; null for the track's own recording |

Details that shape the drawing:

- `section`, `was` and `now` can each be missing: a page may state one key for the whole song, or a
  section may state none on one side.
- `editedAt` and `editor` are the site's, and can be null (only TheoryTabs have them).
- A reading with `isTimed` false was held before readings carried a time: it has an order but **no
  date to show**.
- `history` can hold one reading, which is the common case.
- `kind` is one of `mode`, `relative key`, `one note apart`, `2 steps`, `3+ steps`. It is for
  reading; no kind is graded or coloured differently.
- Comments on a TheoryTab are behind its login and are not shown.

Actions (each records who asked, and is in the song's activity):

| action | API | answers with |
|---|---|---|
| *Seen* | `POST /api/tracks/{trackKey}/pages/seen` (`url`) | `summary` |
| confirm a related recording | `PUT …/pages/related` (`url`, `relation`, `shift`) | `summary`; 409 with a reason when refused |
| *This recording*, on a proposed page | `PUT …/pages/own` (`url`); the page then has `ownRecording` true and no `related` | `summary`; 409 when the page is not proposed |
| take either back | `DELETE …/pages/related` (`url`) | `summary` |

## States

### A counted page that changed

Say what changed by section, when it was edited and by whom, the kind, a link to the page, and
*Seen*. Real cases:

- Republica – *Ready to Go* (`qp8fzSh1cRs`): `Chorus D mixolydian → D minor · edited 2026-08-16 by
  saverofthewo`, kind `2 steps`. The page went back to D minor after the run that read mixolydian.
  The grade moves.
- Caramella Girls – *Caramelldansen (Speedy Mix)* (`UwTt2Ox_0AE`): the page was rewritten from the
  speedy mix (F# major) to the original (Eb major), kind `3+ steps`. The grade moves.
- Lil Wayne – *Lollipop* (`D-GVWI2_XOA`): one chorus of four from D minor to D dorian, kind
  `one note apart`. The grade does not move; only the Camelot number would.

**The page's change clears** on *Seen* (a later change raises it again), on a new verdict
(*Judge again* or a confirmed related recording), or when the page goes back. A track can have more
than one changed page; *Seen* is per page.

The change never touches files by itself, and a tagged track stays tagged. Nothing to warn about
there, and nothing re-judges: *Judge again* stays the user's own step, where it is today.

### Reading history

Each reading: when crateside read it (if timed), the site's last edit and editor, and the keys by
section. It is reference material, read when a change needs explaining, not on every visit. Which
reading the verdict rested on is worth marking if it can be read off; the API gives the change from
it (`change.sections[].was`), not an index.

### Related recording

On any **counted** page (and on a proposed one), *Related recording…* records:

- the **relation**: sample, interpolation, speed-up or other;
- the **shift** in semitones, from the page's recording to this track's, -11 to +11, default 0.

The user finds the shift by **matching pitch or tempo** against the other recording. The page never
asks them to name a key, and no step may depend on naming one.

| state | what the page shows | counts | actions |
|---|---|---|---|
| the track's own recording | as today | yes | *Related recording…* |
| **proposed by the judge** (`confirmed` false) | that the judge proposes it, the relation and shift it gave | **no** | confirm (relation and shift can be changed first) |
| confirmed (`confirmed` true) | the relation, the shift, and the keys moved by it: `Hooktheory, Caramelldansen (original), +3: Eb → F# major` | yes, at its own tier | change, take back |

A confirmed page's `change` clears. Paul Russell – *Lil Boo Thang* (`ER8z-iLK91Y`) is the proposal
case: the judge cited The Emotions – *Best of My Love*'s TheoryTab
(`theorytab/view/the-emotions/best-of-my-love`) as the interpolated source, so it does not count
until confirmed, and the Musicnotes page beside it still does.

After an action the rules may rule again, and the key, confidence and basis line change under the
user's hand. `summary` says what came of it; show it where they acted.

## Basis lines, as the code writes them today

Shown as they are; do not reword them in the design.

| case | line |
|---|---|
| pages and detectors | `Hooktheory + 3 detectors` |
| a detector against | `Hooktheory + madmom + Essentia, keydetect dissents (D major, 0.80)` |
| a page changed | the line, then `, Hooktheory changed since the verdict` (sites joined with ` + `) |
| the user's call with a page | `your call, with Hooktheory; against 2 detectors (C major)` |
| the user's call against a page | `your call; Hooktheory states D minor` |
| tagged, now below the tag line | `not sure, ` before the line |

The line is the hover of the basis word on a Tracks row; the song page shows the basis word and the
list above. *Changed since the verdict* must be visible on the song page without hovering.

## Tracks

A **Page changed** filter with its count, among the existing filter chips. It is not a track mark and
maps to no Ableton Collection. The first check flagged nine tracks of about 790 (measured 2026-12-29),
several because an older verdict stated one key for a page that states one per section. A day's new
changes are expected to be few. The API has it (`filter=PageChanged`); the page shows no chip for it yet.

## Decided, not up for design

- *Seen* is the only way to dismiss a change by hand. No "dismiss all".
- No hint from tempo that a page might be a related recording; *Related recording…* is always the
  user's own step.
- No control re-judges from here.
- Opening the song page never checks a page, so there is no "check now" and no spinner for one.

## Done when

The maintainer can, on *Caramelldansen*, read what changed, confirm +3 as a speed-up and read the
line as true; and on *Crank That* see the Hooktheory page named in the basis.
