# Handoff 29: the Tags group says where each value came from

Brief 29, issue #193 · ADRs 0082, 0087, 0088, 0089, 0090 · brief written against `95067ff1`
Canvas: `Crateside Song Page Corrections.dc.html`. **1a** is the whole group at 304px and 326px, and
a track with three vocal stems. **1b** is genre: folded, open, Change, a removal, two origins. **1c**
is no genre, the add input and the refusal. **1d** is familiarity. **1e** is Lead/Sparse. **1f** is the
other origins and a list of every second line. The Design artifact keeps one file per artboard; here
they are stacked in one file. The folds in it open and close; nothing else is wired.

**Invented or assumed on the canvas:**

- Huey's familiarity numbers (5,210 listeners, no article) and *Waterfall*'s (41,902, 8,310).
- *9mm*'s genre name (`Hip Hop`); *Oh Boy*'s styles.
- `Meme` and `Nightcore`; the three-vocal-stem track; the long artist name; every row labelled
  *(invented)*.
- The `Vocal - Full` stem on Huey, and the marks lines' values, are filler for height.

**The rule:** every value says where it came from in one quiet line you see without opening
anything; numbers, styles, remove and add wait behind a fold closed by default. Nothing is colored,
the refusal line included.

## Read first: where this differs from the brief, or needs a call in the build

1. **Restoring a removed genre must not call `Choose`.** `Choose` of one of the 29 replaces the rest,
   so picking the removed `Pop` on *Oh Boy* would drop `Hip Hop`. The brief says picking it restores
   it. Design: the pill in the *Removed* list takes the genre off `Rejected` and leaves the others;
   only if that does not bring it back (it was his own pick, or the sources no longer give it) does it
   then `Choose` it. This needs a store method. The 29 pills under **Change** still replace.
2. **One `Origin` column per genre row cannot name an origin per genre.** A song can hold one genre of
   his set on the page and another set in Live. *looked up* and *learned* can be derived, but *your
   call* against *set in Live* needs the origin kept per genre in `Mine`. The design assumes per genre.
3. **State 3 cannot show two origins.** *9mm* is already *your call*, so adding `Meme` still reads
   *your call* once. Two origins are drawn on Huey with `Meme` added.
4. **Mixed origins may take two lines.** `Hip Hop looked up · Meme your call` fits at 304px (203 of
   206px). `Drum & Bass looked up · Nightcore your call` does not; it breaks between the pairs.
5. **Added: a Close button** on an open Change/Set strip. A song with no genre no longer opens the 29
   unasked, so there has to be a way back that does not pick.
6. **Added: `No familiarity` · *you removed it*** for a familiarity taken off in Live (today the strip
   opens its pills).
7. **Typing one of the 29 should match without case** (`hip hop` picks `Hip Hop`). `IsGenre` is
   case-sensitive today, so it would otherwise become a genre of his own.
8. **Only one Change strip open at a time** needs shared state: each `ChoiceStrip` holds its own
   `_changing` today.

## 1. The group and the origin line (1a, 1f)

Order: Genre, Familiarity, one line per vocal stem, then the marks lines, unchanged. Group gap 6px,
as built. The tag line is as built (88px label, 10px gap, value 13/500, `.outline` at the right, min
height 28px).

**The origin line**: 12/1.5 `--text-50`, `padding-left: 98px`, directly under the tag line (it cancels
the group's 6px gap). For genre and familiarity it **is the `<summary>`** of that tag's `<details>`:

- the default marker hidden; a 6px chevron (two 1.5px borders in `currentColor`) 6px after the words,
  pointing right when closed and down when open;
- the whole line is the click target; hover raises it to `--text-75`;
- one line, ellipsis, the full words as its `title`.

For Lead/Sparse it is a plain line: nothing to fold, no chevron.

| origin | when |
|---|---|
| *looked up* | genre from the sources; familiarity from its two numbers |
| *from your answers for {artist}* | genre learned from his answers for the artist |
| *measured* | Lead/Sparse from the stem's audio, once #195 lands |
| *your call* | set on this page, or before the origin was recorded |
| *set in Live* | tagged in Live and read by the backing pass |
| *you removed it* | crateside's value taken off, here or in Live |

**Two origins among a song's genres**: `{genre} {origin} · {genre} {origin}`, the genre names in
`--text-75`, the rest `--text-50`. Each pair is `nowrap`; the line wraps only between pairs, and the
chevron follows the last pair. When all agree, the origin once.

| no value | value (13/400 `--text-50`) | second line | button |
|---|---|---|---|
| genre, nothing heard | `No genre` | `the sources know nothing of it` | Change |
| genre, none maps | `No genre` | `none of the 29 fits Soundtrack` (the labels as the sources wrote them, comma-joined, ellipsis) | Change |
| genre, all removed | `No genre` | `you removed it` | Change |
| familiarity taken off | `No familiarity` | `you removed it` | Change |
| not looked up | `Not looked up yet` | none, so no fold | none |
| stem unanswered | `Not measured` | none | Set |

## 2. Genre (1b, 1c)

**Folded**: `GENRE` · genres comma-joined · **Change**. The value wraps between genres, never inside
one and never truncated.

**The fold** (shared with familiarity): full group width, margin `8px 0 6px`, padding 10px,
`--surface`, 1px `--line-strong`, radius 8. Sections are 10px apart with a `--line` rule between.
Section labels are 10.5/500 caps, `.08em`, `--text-40`. It pushes what is below down; it never
overlays. In order, each section drawn only when it has something:

1. **The genres**, no label: a row each (min height 28px, gap 8px): name 13/500, origin 12 `--text-50`
   (ellipsis, `title`), **Remove** (`.outline`, `aria-label="Remove Hip Hop"`) at the right.
2. **Removed**: a row each: the name as an unfilled pill with `--text-50` text (a button,
   `aria-label="Restore Pop"`), then `you removed it`. Picking it restores (call 1). No undo.
3. **Styles**: every label heard, comma-joined, 12/1.5 `--text-60`, body face. Not pills.
4. **Your own genre**: input (13px, placeholder `Name`, fill `rgba(255,255,255,.04)`, 1px
   `rgba(255,255,255,.18)`, radius 6, padding 4px 9px) and an `.outline` **Add**, 6px apart. Enter adds.

**Offering his names**: while the input has text, his own genres on other songs that contain it
(case ignored), minus any this song has, in a list **under the input, in flow** (it pushes down):
`--raised`, 1px `rgba(255,255,255,.14)`, radius 6, rows 13px, padding 4px 9px, the active row
`rgba(255,255,255,.07)`. Arrows move, Enter or a click adds. No match, no list.

**Refused** (Add or Enter on a name `IsName` rejects): the input keeps its text, its border goes to
`--text` at 75%, and under it, 12/1.5 `--text`:
`Not a genre name: no |, no control characters, no space at either end.`
The line goes on the next keystroke. Do not trim for him.

**Change**: the label line becomes `GENRE` … **Close**, then the 29 pills as built (current genres
among the 29 filled), then the origin or reason as a plain 12 `--text-50` line at the left edge. A pick
replaces crateside's genre or genres and his previous pick of the 29, keeps his own names, and folds.
It never opens unasked.

**After a removal** the fold stays open. Note for the build's test: removing **his own** pick of the
29 lets crateside's genre show again (`GenreRecord.Genres`), which is correct to draw as *looked up*.

## 3. Familiarity (1d)

**Folded**: `FAMILIARITY` · value · **Change**, then the origin line. **Change** is the three pills
under a label line with **Close**. There is no way back to the numbers once he has set a value, as
today.

**The fold** is a four-column grid (`minmax(0,1fr) auto auto 8px`, column gap 8px, row gap 6px):

| column | content |
|---|---|
| label | `ListenBrainz listeners`, `Wikipedia views a year`: 11.5 `--text-60`, one line |
| figure | Plex Mono 13, right-aligned. Met: 600 `--text`. Not met: 400 `--text-60`. Missing: `no match` / `no article` in Plex Sans 12 `--text-60` |
| cut | Plex Mono 11.5 `--text-50`: `≥ 3,500`, `< 20,000`; with no figure, the cut alone |
| mark | 8×8 square: filled `--text` when it counts, 1px `--text-40` outline when not. `aria-label` *counted* / *not counted* |

Under a 1px `rgba(255,255,255,.14)` rule: `By the numbers · 1 of 2` (11.5 `--text-60`, counts mono)
and, at the right, what the numbers give (13/600). When his value differs from it, a second line with
no rule: `Your call` and his value, the same way. When they agree, one line only. Cuts and rule come
from `FamiliarityVocabulary`, not literals.

## 4. Lead/Sparse (1e)

One line per vocal stem. **The label is two lines**: `VOCAL` as the caps label, then the stem's own
name in 11.5/400 `--text-75`, not caps. Always both, with one stem or several:

- a separated vocal: the preset's name without `Vocal - ` (`Full`, `Balanced`);
- an uploaded acappella: `Acappella`, then `Acappella 2` if there are more.

The line's `title` is the full stem name. Plan order, acappellas last. No vocal stem, no line.

- **Unanswered**: `Not measured`, quiet, **Set**.
- **Answered**: `Lead` / `Sparse`, **Change**, then *set in Live*, *your call* or later *measured*.
- **Strip open**: `VOCAL  Full` on one line … **Close**; pills **Lead**, **Sparse**; **Clear**
  (`.outline`, at the right of the pill row) only when there is an answer of his to remove; below, the
  origin, or `Not measured`.

Check in the build: whether **Clear** on a *set in Live* answer holds, or the next backing pass reads
the file's tag and restores it.

## 5. Both mounts

The same markup at 304px (rail) and 326px (Tracks row); only the value column and fold widen. Measured
on the canvas, the group with its 14px padding: Huey folded at 304px, **311px** tall (today's lines
plus one origin line each and one vocal line); both folds open at 326px, **619px**; three vocal stems
at 304px with no Auto warp line, **352px**. Folds open independently of each other; Change strips are
one at a time.

The Tracks **Genre** column is unchanged; its hover title is the origin line's words, in full.

## Not designed here

The Lead/Sparse measurement and cuts (#194, #195); re-measuring familiarity (#196); how genre is
learned; the heading's meta line; the marks lines; the rest of the side stack.
