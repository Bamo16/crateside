# crateside: correct genre, familiarity and Lead/Sparse on the song page, and show where each came from

Issue: #193 (a song-page correction for genre, familiarity and Lead/Sparse)

For a Claude Design session (`docs/agents/design.md`, ADR 0057), then a build agent; Bamo reviews first.
Read `docs/design/DESIGN.md` (*Side stack*, the Tags bullet) and the canvas
`docs/design/canvases/Crateside Actions Layout.dc.html` first, and `docs/design/handoffs/06-actions-layout.md` (*Tags*).
ADRs touched: 0082 (the person's decisions live in the ledger database), 0087 (the person corrects in
crateside or in Live), 0088 (genre), 0089 (familiarity), 0090 (Lead/Sparse), 0018 (the plan, recipes and presets; stems are
per preset). Related: #194 (measure Lead/Sparse on hand-tagged stems), #195 (tag every vocal stem from
the accepted cuts), #196 (re-measure familiarity cuts). #190, #191 and #192 are landed.

## Problem

Bamo can set genre and familiarity from the strips, but cannot see why a value is what it is, cannot
remove a genre or add one of his own from the page, and has no page at all for Lead/Sparse. He wants
one place on the song page, with no queue and no prompt.

## Current behavior

- **Two strips exist** and share `Components/ChoiceStrip.razor`: `GenreStrip.razor` and
  `FamiliarityStrip.razor`, both mounted in `SideStack.razor:68-69` (the `.group.tags` div), used by
  `Song.razor:235` and `Tracks.razor:521`. `GenreStrip Shape=Cell` is the Tracks column
  (`Tracks.razor:496`).
- **Origin is partly shown already.** `GenreStrip.Note(record)` yields "your call", "from your answers
  for {artist}", "you removed it", "looked up: styles ...", "not looked up yet".
  `FamiliarityStrip.Note` shows listeners, Wikipedia views and "your call".
- **Genre writes** go through `GenreStore` (`Genres/GenreStore.cs`): `Choose` (:44; one of the 29
  replaces the person's previous one, a name of his own is added), `Reject(song, genre, removal)`
  (:75; **requires a Live removal id**), `Learn` (#61). `GenreRecord` (:269) holds Heard, Mine, Learned,
  LearnedFrom, Tagged, Rejected, RemovalsSeen; `GenreVocabulary.IsGenre` (:49) and `IsName` (:53) check
  a name.
- **Familiarity** is `FamiliarityStore` (`Familiarity/FamiliarityStore.cs`): `Measure`, `Settle`,
  `Reject`; `FamiliarityRecord` (:216) holds Listeners, Pageviews, WikidataItem, Settled, Suggested.
- **Lead/Sparse** is `VocalAnswerStore` (`Vocals/VocalAnswerStore.cs`): `Read`, `Settle(stem, value)`,
  `Clear(stem)`, keyed by stem identity (track plus preset). Nothing on the song page shows it.
- **Page and Live answers are indistinguishable.** `LiveAnswers.Record`
  (`Orchestration/Handoff/LiveAnswers.cs:44`) calls the same `Choose`, `Settle` and `Reject`, and no
  row says who set it. "Set in Live" therefore needs a marker the stores do not have.
- **Measured has no source yet.** #194 and #195 produce the Lead/Sparse measurement; until then
  there is none to show. Familiarity's measured side (listeners, pageviews) exists.

## What the page needs

1. **Genre:** crateside's one or two of the 29, the person's own, styles read-only; replace one of
   the 29, add a name of his own (`GenreVocabulary.IsName`), remove any.
2. **Familiarity:** the value with ListenBrainz listeners and Wikipedia yearly views (or "no article")
   as structured numbers, and a way to set another value.
3. **Lead/Sparse per vocal stem**, once measured: the value and an override, one line per vocal stem.
4. **Origin on every value**, one of: *looked up*, *learned from your answers for {artist}*, *measured*,
   *your call*, *you removed it*, *set in Live*.

## Proposal

- **Place:** extend the existing `.group.tags` in `SideStack` (not a new page or modal). The strips
  keep their shape; each gains a one-line origin and a details row (`<details>`, closed by default,
  as the page already uses) holding the numbers, styles and the remove/add controls. The Design
  session decides the visuals; the constraints are one group, no queue, nothing that appears unasked.
- **Origin marker:** a nullable `Origin` column (`Page` or `Live`) on the genre, familiarity and
  vocal answer rows, one EF migration after `20261203191219_ReleaseFills` (done as it was: the generated `Up`
  and `Down`, its `Designer`, the updated `LedgerContextModelSnapshot`, and the newest-migration
  constant in the three ledger migration tests bumped), set by the caller
  (`LiveAnswers.Record` writes `Live`; the page writes `Page`); existing rows read as unknown and
  show as "your call". `ActionLog` already has `GenreSettled` and `FamiliaritySettled` (`ActionLog.cs:130-131`).
- **Remove from the page:** `Reject` takes its Live removal id; add a page path that records the
  removal without one (the removal then waits for Live to write it, the same way a page-chosen genre
  does).
- **Lead/Sparse** is built as an empty row now (value, override via `Settle`/`Clear`) and shows
  "not measured" until #195 lands; the *measured* origin joins it then. Nothing here waits on #194.
- **Order:** design round trip, then one build agent for genre and familiarity plus the origin
  column, then Lead/Sparse when #195 lands.

## Cost

A Design session (one round, no GPU), then a medium build: about 150 lines of strips and details
markup, 60 for the page remove/add paths, 40 for the origin column and migration, tests per store
(origin written by page and by Live; remove without a Live id; name check), and a Playwright pass
over the song page. Lead/Sparse is a further small step after #195.

## Test plan

- Store tests: a page `Choose`, `Settle` and `Reject` write origin `Page`; `LiveAnswers.Record` writes
  `Live`; an old row reads as unknown.
- A page removal with no removal id is kept and not shown again; a name of his own passes
  `IsName`; one of the 29 replaces his previous pick.
- Song page: each origin string appears for a track in each state; numbers show for familiarity;
  nothing appears for a track with no answers except "not looked up yet".

## Out of scope

Prompts and queues; the Lead/Sparse measurement and cuts (#194, #195); re-measuring familiarity cuts
(#196); changing how genre is learned; writing tags into files.

## Handoff for Claude Design

Paste everything in this section into the Claude Design session. Its result goes to `docs/design/handoffs/29-song-page-corrections.md`.

Brief 29, issue #193 · ADRs 0082, 0087, 0088, 0089, 0090 · written against `95067ff1`

You are designing one group of crateside's side stack: **Tags**, on Track details (`/song/<videoId>`)
and in an open Tracks row, which mount the same component. Bamo decides a song's genre, familiarity
and, per vocal stem, Lead or Sparse. crateside fills all three on its own and he only corrects
(ADR 0087: no queue, no prompt). Today he can change genre and familiarity, but cannot see why a value
is what it is, cannot remove a genre or add one of his own, and has nowhere to see or set Lead/Sparse.
Read `docs/design/DESIGN.md` (*Side stack*, lines 536-573, and *Tracks table*, 597-603) and
`docs/design/handoffs/06-actions-layout.md` (*Tags*) first; the canvas that drew Tags last is
`Crateside Actions Layout.dc.html` (1b, 1d, 1e). The Track Page canvas's rail tags are superseded.

**The rule:** every value says where it came from in one quiet line you see without opening
anything; everything else (numbers, styles, remove and add) waits behind a fold closed by default.
Nothing new is colored.

## The page today

Measured on the running app, 1440px wide. The Tags group is **304px wide** in Track details' rail
and **326px** in an open Tracks row (the row's left column). It holds these lines, in order:

| line | today | component |
|---|---|---|
| Genre | `GENRE` · `Hip Hop` · **Change**, then a note under it | `GenreStrip` over `ChoiceStrip` |
| Familiarity | `FAMILIARITY` · `Niche` · **Change**, then a note | `FamiliarityStrip` over `ChoiceStrip` |
| Changes key | `Not marked` · **Mark** | `TrackMarkStrip` |
| Odd bars | `Not marked` · **Mark** (or the Meter tags set in Live) | `MeterStrip` |
| Auto warp | `Kept as written`, `No auto warp written` (only when known) | `MeterStrip` |
| Not fit for measuring | `Not marked` · **Mark** | `MeasuringExclusionStrip` |

The tag line: caps label 11/500, `letter-spacing .08em`, `--text-50`, in an 88px column, gap 10px;
value 13/500; button `.outline` at the right; min height 28px. The note under a value is 12/1.5
`--text-50`, indented 98px to the value. **Change** opens the strip: the label on its own line, every
choice as a pill (12px, 1px `rgba(255,255,255,.12)`, radius 999, padding 3px 10px; the chosen one
filled `--text` on `--ink`), the note below. A pick folds it again.

The notes, as the library shows them on 3 Dec (46 tracks in the working set, 723 songs in the ledger):

- **Genre, 35 tracks:** `looked up · styles: crunk, dirty south, doom metal, hip hop` (Huey –
  *Pop, Lock & Drop It*; the sources' finer labels, first four, are its *styles*).
- **Genre, 9 tracks:** `the sources know nothing of it` (the game-music tracks, Donkey Kong Country 2
  – *Funky the Main Monkey*). With no genre, **the strip opens all 29 pills unasked**, about 230px tall.
- **Genre, 1:** `no genre for: Soundtrack` (Super Mario RPG – *Geno Awakens*: a style that maps to
  none of the 29), also all 29 open.
- **Genre, 1:** `your call` (Memphis Cult, Groove Dealers, SPLYXER – *9mm*).
- **Familiarity, all 46:** `24,567 listeners · no Wikipedia article · from these numbers`
  (50 Cent – *Just A Lil Bit*, Niche) or `46,053 listeners · 117,469 Wikipedia views a year · from
  these numbers` (Dr. Dre, Snoop Dogg – *Still D.R.E.*, Mainstream). 106 songs carry a familiarity
  of Bamo's (Disclosure, RAYE – *Waterfall*, Mainstream); the page shows them as *your call*.
- **Lead/Sparse:** not on the page. Two stems have one, both set in Live: Princess Superstar –
  *Perfect*, `Vocal - Full`, **Lead**; Friction – *Me & You*, `Vocal - Full`, **Sparse**.
- Not in the library today, but code paths exist: *from your answers for {artist}*, *you removed it*,
  *not looked up yet* (6 songs, none in the working set), a genre of his own.

The page's heading meta line repeats the genres (`Hip Hop · 3 uploads`); it follows whatever Tags
shows and is not designed here.

## 1. The origin line

One line per value, where the note is now: 12/1.5 `--text-50`, indented to the value. It starts with
the origin, one of six, words exactly as here:

| origin | when | replaces today's |
|---|---|---|
| *looked up* | crateside's genre from the sources; familiarity from its two numbers | `looked up · styles: …`, `from these numbers` |
| *from your answers for {artist}* | a genre learned from his answers for the artist (ADR 0033) | same |
| *measured* | Lead/Sparse from the stem's audio, once #195 lands | (new) |
| *your call* | he set it on this page, or before the origin was recorded | same |
| *set in Live* | he tagged it in Live and the backing pass read it | (new; shows today as *your call*) |
| *you removed it* | he took crateside's value off, here or in Live | same |

- Styles leave the origin line and go in the fold (section 2). The line stays one line at 304px.
- **No value** is not an origin. It is a quiet value: `No genre` with `the sources know nothing of
  it`, or `none of the 29 fits Soundtrack`; `Not looked up yet` with no button; `Not measured`.
- **Two genres from two origins** (crateside's `Hip Hop` and his own `Meme`): the line names each,
  `Hip Hop looked up · Meme your call`. When all agree, the origin once.

## 2. Genre

Folded, the line is as today: `GENRE` · the genres, comma-joined · **Change**. Under it the origin
line, which is also the fold's opener (its summary); opening it shows:

- **Each genre on its own row** with its origin and a **Remove** (an `×` button or a text button,
  your call; `.outline` sizing). Removing crateside's leaves the rest; a song with every genre removed
  reads `No genre · you removed it`.
- **Removed genres**, quieter, each `you removed it`. Picking one again restores it; no separate
  undo.
- **Styles**, read-only: every label the sources gave, not only four, in the body face at
  `--text-60`, comma-joined. They are not tags and never become pills.
- **Add a genre of his own**: a text input with one `.outline` button, offering as he types his own
  names already in use on other songs (none today; draw `Meme` and `Nightcore`, marked invented). A
  name with `|` or a control character, or with leading or trailing spaces, is refused with a line
  under the input. Typing one of the 29 is the same as picking it.

**Change** keeps today's 29 pills, now for **replacing**: one of the 29 picked here replaces
crateside's genre or genres and his previous pick (only one of the 29 is his at a time; his own names
stay). The pills do not open unasked: **a song with no genre folds to one line**, `No genre` and its
reason, with **Change** to open the 29.

## 3. Familiarity

Folded: `FAMILIARITY` · `Niche` · **Change**, then the origin line. **Change** keeps the three pills
(Mainstream, Niche, Obscure). The fold holds the two numbers as structured figures, each with the cut
it is measured against and whether it counts:

- **ListenBrainz listeners** of the recording: `24,567`, against `3,500`; or `no match`.
- **Wikipedia views a year** of the song's own article: `117,469`, against `20,000`; or
  `no article`.
- Both count → Mainstream, one → Niche, neither → Obscure (ADR 0089). Show it so the value reads as
  a result of the two rows without a sentence explaining it. A met cut is not colored: weight, a
  glyph or the comparison sign carries it.

Numbers in IBM Plex Mono, tabular. When his value differs from the numbers' (*Waterfall*: Mainstream
by his call, Niche by its numbers), the fold says what the numbers alone would give.

## 4. Lead/Sparse

One line per vocal stem on the track (a separated vocal like `Vocal - Full` or `Vocal - Balanced`,
or an uploaded acappella), after Familiarity and before the marks. A track with no vocal stem draws
none.

- Value `Lead` or `Sparse`, or quiet `Not measured`. Until #195 lands every unanswered stem reads
  `Not measured`, with a button to set one (**Set**, like **Mark**). Answered: the value, its origin
  (*set in Live*, *your call*, later *measured*) and **Change**.
- **Change** shows the two pills and a way back to the measurement (**Clear**), which removes his
  answer.
- **Which stem**: the 88px label cannot hold `Vocal - Balanced`. Decide how a line names its stem,
  for one vocal stem and for three; the caps label wrapping onto two lines, as `NOT FIT FOR
  MEASURING` already does, is acceptable.

## 5. Both mounts

- The same group in the rail (304px) and the Tracks row (326px). Draw both widths at least once.
- An open fold pushes the groups below down; it does not overlay. Only one tag's Change strip is
  open at a time, as today.
- The Tracks **Genre** column (150px, `GenreStrip Shape=Cell`) is unchanged; its hover title becomes
  the origin line's words.
- The marks lines (Changes key, Odd bars, Auto warp, Not fit for measuring) are unchanged. Draw them
  under the new lines for context, so the group's total height shows.

## Decided (Bamo, 3 Dec, yes to each)

1. Extend the existing Tags group; no new section, page or modal.
2. Record where an answer came from, so *set in Live* can be shown; answers from before read as
   *your call*.
3. Removing a genre on the page is recorded at once and reaches the files when Live is next written,
   as a picked genre does today. No pending marker.
4. Lead/Sparse is built now, reading `Not measured` until #195; the override works without a
   measurement.
5. Designed here first, built from your result.

## Decided for the build (Bamo, 4 Dec: take all of the design's corrections and additions)

Where the handoff (`handoffs/29-song-page-corrections.md`) differs from this brief, the handoff wins.

1. Restoring a removed genre has its own store method (`GenreStore.Restore`), never `Choose`: the pill
   takes the genre off `Rejected` and leaves the others; only if that does not bring it back does it
   `Choose` it.
2. Origin is stored per genre (a JSON object by genre on the Genres row), not as one `Origin` column per
   row. Familiarity and a vocal answer have one value each, so each has one nullable column.
3. The two-origin case is drawn on Huey with `Meme` added, since *9mm* is already *your call*.
4. A long mixed origin line wraps between its genre-and-origin pairs, to two lines at 304 px.
5. Close buttons on the Change and Set strips.
6. A `No familiarity` state, *you removed it*, for a familiarity taken off in Live.
7. Typing `hip hop` picks the existing `Hip Hop` instead of making a genre of his own.

## Constraints

- DESIGN.md's palette and tiers only. Color means state (teal working, amber his turn, red attention,
  green done); none of these values is a state, so **all of it is monochrome**. Buttons `.outline`;
  pills as built; IBM Plex Sans for text, Plex Mono for every number and count.
- No queue, no prompt, nothing that appears unasked (ADR 0087). A value is never drawn as a
  suggestion to accept: what crateside assigned is already written.
- His answer always wins and survives later lookups (ADR 0087); Lead/Sparse is a property of the
  stem file, genre and familiarity of the song (ADR 0090, 0087).
- Ableton's 29 genres are the list; crateside never adds to it, and his own names are his alone
  (ADR 0088).
- A `<details>` fold, closed by default, as the page already uses.

## States to draw

On these tracks (all real unless marked):

1. Huey – *Pop, Lock & Drop It*: genre looked up, folded and open (styles include `doom metal`, the
   reason he would correct it); familiarity Niche, open.
2. Cam'Ron, Juelz Santana – *Oh Boy*: two genres (`Hip Hop, Pop`), Pop removed on the page.
3. Memphis Cult, Groove Dealers, SPLYXER – *9mm*: *your call*; then the same with `Meme` added
   (invented) to show two origins.
4. Donkey Kong Country 2 – *Funky the Main Monkey*: no genre, folded, then Change open.
5. Super Mario RPG – *Geno Awakens*: no genre because `Soundtrack` maps to none of the 29.
6. Disclosure, RAYE – *Waterfall*: familiarity his call against numbers that say otherwise
   (numbers invented).
7. Princess Superstar – *Perfect*: `Vocal - Full`, Lead, *set in Live*.
8. 50 Cent – *Just A Lil Bit*: `Vocal - Full`, `Not measured`, then Set open.
9. A track with three vocal stems, all `Not measured` (invented).
10. *from your answers for {artist}* and *not looked up yet*, once each (invented).
11. The add input refusing `Rap | Hip Hop`.

## Not designed here

- The Lead/Sparse measurement and cut points (#194, #195); re-measuring familiarity (#196).
- How genre is learned; the Library page's unmapped labels; writing tags into files.
- The heading's meta line, the marks lines, the rest of the side stack.

## What to hand back

As `docs/agents/design.md` says, in one commit on `master`, then a comment on #193 with the commit,
this path and the artifact link:

- **`docs/design/handoffs/29-song-page-corrections.md`**, a new file: your handoff in the shape of `handoffs/32-tempo-at-a-glance.md`:
  `Handoff 29: …`, the canvas and its turns, which rows are invented, the rule, then one section per
  part above with exact sizes, words and states.
- **`docs/design/canvases/Crateside Song Page Corrections.dc.html`**, the artifact's snapshot.
- **`docs/design/ARCHIVE.md`**: index lines for both; mark the Actions Layout canvas's Tags (1b, 1d,
  1e) superseded by this one.
- Touch nothing else: DESIGN.md, the brief and the code are the build's.

## For Bamo to confirm

**Answered 2026-12-03: yes to every recommendation.** Design prompt: `docs/design/handoffs/29-song-page-corrections.md`.

1. **Extend the existing Tags group rather than a new section or page.** Recommended: yes, the
   strips are already there and the Tracks page shares them.
2. **Add an `Origin` column so "set in Live" can be shown.** Recommended: yes; without it Live
   answers read as "your call". Alternative: drop "set in Live" from the list.
3. **Removing a genre from the page is recorded without a Live removal id** and waits for Live.
   Recommended: yes. Alternative: remove from Live only.
4. **Build Lead/Sparse now as an override row that reads "not measured"** until #195. Recommended:
   yes; it is small and the override works without a measurement. Alternative: wait for #195.
5. **Send this to a Claude Design session first**, as `docs/agents/design.md` asks, with this brief
   as its input. Recommended: yes; label #193 `needs-design`. Alternative: a build agent follows
   the existing strips directly.
