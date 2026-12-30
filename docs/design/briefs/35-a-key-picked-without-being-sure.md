# crateside: a key the user picks without being sure

Issue: #270 (a key the user picks without being sure is recorded as not sure, and a judge's windows show
before stems)

For the pages. The ledger, the tag gate, the tags, the Tracks filter and the reasoning behind the picker
marks are built ([ADR 0127](../../adr/0127-a-call-of-the-users-opens-the-gate-and-says-how-sure-they-are.md),
a call of the user's opens the gate and says how sure they are); none of it can be reached from a page.
Read `docs/design/DESIGN.md` (*Track details*, *Warp view*, *Shared controls*, *Tracks table*) first. The
decisions below are settled; layout and style are Design's, and the controls are picked in
[the UX pass](../ux-passes/35-a-key-picked-without-being-sure.md).

## What this is

The user can set a song's key themselves, and often does so to get past the tag gate without being able
to name a key by ear. A call is **sure** or **not sure**:

- **Sure** is HIGH, as a call always was.
- **Not sure** is graded by the rest of the basis (the detectors and the counted pages), as though the user
  had said nothing. It is tagged all the same, and its stems join the *Key caveat* Collection.

The case the design has to work for: Seven Lions, OAKS – *Summer* (`tqeWraoXsd0`). Its four-chord loop sits
between G minor and C minor. keydetect says G minor (0.76, runner-up C minor 0.786), madmom A♯ major
(0.29), Essentia C minor (0.83), and no page states a key. The judge named G minor after two windows. The
user picked G minor. Today that reads HIGH, *your call*; as not sure it reads LOW, with the line
`your call, not sure, against 2 detectors (A# major, C minor)`.

## Needs

1. **Say Sure or Not sure with a pick**, Sure by default.
2. **Change only the sureness** later: *I'm sure now* on a not-sure call, *I'm not sure* on a sure one.
3. **See what the choices mean** before picking: same notes, the lean, neighbours, and the shape of the split.
4. **See that new evidence names another key**, on the song page, and act on it.
5. **Find the not-sure calls** on Tracks.
6. **See the judge's windows before the song has stems**: what was listened to, why, what each detector
   read there, and hear it.

## The song page today

Top to bottom (`Song.razor`): the header strip (cells *Key*, *Confidence* with the basis word under it, *BPM*),
the player, the findings and the stage strip, the sample list, the warp view (`WarpView`), the key picker
(`KeyPicker`), the tuning line, then *Why {key}* (`Evidence`), *Pages*, the activity log; the rail at the right.

**The key picker** shows on a track with an upload, in one of two forms:

- **Needed** (amber border, open): heading *Decide its key*, a sentence of lead text, the choices. It shows
  where the verdict is LOW or WITHHELD, or where there is none and the person may give one.
- **Optional**: a closed fold *Set the key yourself*, then `Your choice replaces G min for this song and is
  tagged as it stands.`

The choices are a grid of buttons, at least 150px wide and **4.25rem high, clipped**, each the key in mono
over who named it. **A click on one records the call at once.** Under the grid: *Any key* (a select of the
24 keys), *Mode* (*major / minor* or one of five modes) and *Use this key*. On *Summer* today the fold holds:

| button | named by |
|---|---|
| `C min` | keydetect's runner-up, Essentia |
| `G min` | keydetect |
| `A♯ maj` | madmom |

**Evidence** (*Why G minor*) has the subtitle `1 of 1 source agrees, with 3 detectors alongside. · 2 judge's
windows on the timeline ↑ · your call · …`, then in two columns *Why this key* (a list: *Basis* `your call`,
one line per detector, *your ear*), the reasoning, *Considered*, *Human sources*; and *What the detectors
reported*, the chords and the tempo. After a call of the user's the reasoning is
`You chose G minor on the song page.`; the judge's reasoning belongs to the earlier run. *Pages* (ADR 0132)
is a section of its own under Evidence, one row per page.

**Before the song has stems** the warp view is a single line: the label *Judge* and *Judge again*. There is
no timeline, no key lane and no windows, yet Evidence still links `2 judge's windows on the timeline ↑` to it.
A real case: Aiobahn, somunia – *wish* (`kqHYw3YS24g`), parked for no key, LOW, *detectors only*, with judge's
windows *Intro* 0:00–0:30 and *Outro* 3:15–3:55, a *Decide its key* box (`A maj`: keydetect's runner-up,
madmom, Essentia; `F♯ min`: keydetect), and no way to hear either window as a stretch.

**The player** above it already draws the mix (the full-mix source) as a waveform and plays it, with or
without stems.

**A window's drawer** (`WindowDrawer`), opened from a window's tag on the warp view's ruler, already shows
for one window: who asked (*judge* / *yours*), its label, its span, the why, the readings (`DetectorRows`),
*▶ Play window*, and `‹ 1 of 2 ›`.

**Tracks** has a row of filter chips with counts. The *not sure* filter exists (`?filter=notsure`, and the
API's `filter=NotSure`) but its chip is hidden unless it is the view being shown; it would read `NotSure`,
and it has no sentence beside the chips and no empty-state wording of its own. The row's *Basis* word is
`your call, not sure`, with the line as its hover.

## Data

For a track: `row.verdict.notSure`, `confidence` (the calculated one), `basis.notSure`, `basis.line`,
`basis.word`, `basis.newEvidenceAgainst`; `row.notSure` and `row.notSureEvidence` on `/api/tracks`.

**No API endpoint records a key call.** The song page is the only place a call is made
(`PersonsKey.Choose(order, key, mode, sure)`, `sure` true unless said otherwise).

### The picker's marks (`KeyChoiceMarks`)

| mark | from | text, as the code writes it |
|---|---|---|
| **same notes** | `Describe(choice, anchor)` | `G minor = B♭ major, same notes (6A/6B)` |
| **neighbour** | `Describe` | `C minor: a Camelot neighbour of G minor (5A/6A), shares 6 of 7 notes. Pairings will mostly work either way.` |
| one note apart, not adjacent on the wheel | `Describe` | the same, with `a neighbour` |
| further | `Describe` | `E minor: shares 5 of 7 notes with C minor (9A/5A).` |
| **the lean** | `Lean(choices, judged)` | a key and who leans, as a list of names; no sentence |
| **the split** | `Split(keys).Text` | `These split two ways: C minor against G minor / B♭ major, and they are neighbours.` |

- **The page passes the judge's key to `Lean`** where a judge named one. The lean is then the judge's key,
  with `judge` and whoever else named it (*Summer*: G minor, `judge, keydetect`). Otherwise the lean is the
  most-named choice; **a tie has no lean**. Without the judge's key *Summer* would lean C minor.
- The judge's key is the judge's run's. After a call of the user's that is no longer the latest run, so the
  build has to read it from the earlier one.
- `Describe` needs a key to describe against: the lean. With **no lean**, there is no neighbour sentence;
  the split line still stands. The lean itself has no sentence of its own.
- The split line orders keys as they are passed in. Lead with the lean.
- A judged key that no detector or page named has no button to mark (it is reachable under *Any key*).
- A modal choice (`D dorian`) is compared by the key it is tagged as.
- One choice, or choices naming the same notes only, give no split line or
  `These name the same notes: A minor / C major.`
- The marks spell keys as a musician does (`B♭ major`); the choice buttons spell them `A♯ maj` today.
  **On the picker, one spelling: the marks'** (ADR 0127).

## States

### Picking

Sure is selected on every visit; the choice buttons and *Use this key* both record with it. Nothing is saved
by choosing Sure or Not sure alone. While saving, the choices are disabled; a refusal is a line under them
(`The ledger refused it: …`).

### A not-sure call

- The header reads the calculated confidence (`LOW`, in red, for *Summer*) with `your call, not sure` under it.
- The key is tagged. A LOW not-sure call must **not** read as a song still waiting for a key: today the code
  would show it the amber *Decide its key* box with `The verdict gave no key to tag with.`, which is false for
  it. It gets the optional form.
- *I'm sure now* records the same key as sure.

**Another "not sure" already exists** and is not this one: a verdict that was tagged and that the
calculation now puts below the tag line reads `not sure` in the Confidence cell and `detectors only, not sure`
as its basis word (ADR 0119's amendment). It is not a call of the user's, is not in the *not sure* filter, and
gets neither button. Where both can be seen (Tracks), the design must not suggest they are one thing.

### New evidence naming another key

Only on a not-sure call. The reason is one of two sentences:

- `Hooktheory states C minor, found after your call`
- `madmom and Essentia now read C minor`

The track is then among *Needs attention*, and the Tracks row panel reads
`Your call, not sure: G minor. New evidence: madmom and Essentia now read C minor.` **The song page says
nothing about it today.** It needs the reason, and beside it the ways out: *I'm sure now* (keeps the key; a
sure call never carries a reason) or another pick. There is no dismiss. A not-sure call is never sent to the
judge on its own; *Judge again* stays where it is.

### Tracks: the *not sure* filter

A chip with its count, like *Page changed*. These rows are not among *Needs attention* unless new evidence
says so, since their stems are out. No calls are not sure today, so the empty state is what will be seen first.

### The judge's windows before stems

Both of:

1. **A list in Evidence**: each window with its span, label, the judge's why, its readings, and a ▶ that
   plays that stretch of the source.
2. **A source timeline**: the source's waveform with the key lane and the windows on it, shown **until the
   song has stems**; the stem timeline then takes its place.

*Wish*, as the list would read:

| window | span | why | keydetect | madmom | Essentia |
|---|---|---|---|---|---|
| Intro | 0:00–0:30 | Does the opening harmony establish F#m or A as the tonic before the loops start? | F♯ min 0.75 | A maj 0.93 | A maj 0.77 |
| Outro | 3:15–3:55 | Does the final section close on F#m or on A? | D maj 0.67 | A maj 0.65 | A maj 0.79 |

- With no warp, spans are in minutes and seconds. A window of the user's own reads `Given by you.`
- A track with no windows (ruled by crateside, or never judged) still has the timeline with its key lane.
- A source no longer on disk: the list stands without ▶, and says why.
- Today ▶ is wired only inside the warp view; the build has to let it play where there is no stem timeline.

## Decided, not up for design

- Sure by default; the words are *Sure* / *Not sure*, *I'm sure now*, *I'm not sure*.
- No new Ableton keyword; a not-sure call uses *Key caveat*.
- No pairing or pitch-shift history.
- The **Ear** setting is unchanged and unrelated: it weighs the user's reading in general.
- Calls made before this stay sure.

## Done when

On *Summer* the user can say *I'm not sure* and see it read LOW with its line, still tagged; see in the
picker that G minor and B♭ major are one set of notes and C minor its neighbour, leaning G minor; find it
under *not sure* on Tracks; and on *wish*, before any stem exists, play the Intro window and read why the
judge asked for it.
