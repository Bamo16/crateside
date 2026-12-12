# UX pass 260: song-page header redesign

Input: issue #260 (song header: redesign from fixed geometry) and
[the header inventory](../briefs/2026-12-06-song-header-inventory.md), whose section 6 (Answers) is
the brief. Sources fetched 2026-12-06. Code read: `Song.razor`, `Song.razor.css`, `KeyText.cs`,
`VerdictBasis.cs`, `Evidence.razor`, `StageFlowStrip.razor`, `InfoTip.razor`, `TempoFormat.cs`,
`TrackRow.cs`.

Where confidence is shown today: **nowhere on the song page as a word.** The Basis cell's value is
the *basis* word (`KeyText.Headline`), coloured by `KeyText.ConfidenceTone`. The CSS only styles two
tones: `.weak` (LOW, WITHHELD) red and `.none` dim; HIGH and MEDIUM draw in the default colour, so a
reader cannot tell them apart from the header. The word itself (`KeyText.Confidence`: HIGH, MEDIUM,
LOW, WITHHELD) reaches the page only in the Warp view's "Recorded ...: E major, HIGH." line, the
share card, and the copied text. The Tracks table also colours its basis word by confidence.

## Complaints answered

| what was hit | answered by (control #) |
|---|---|
| Section keys list adds rows and height to the Key cell (#105, f9c16772) | 1 |
| Long basis words overprint the BPM at full width | 2 |
| Basis line, toggle and note overflow the cell's rows (#250, #253) | 2, 3 |
| The Where it is cell repeats what the stage strip below it shows | 4 |
| The tempo explanation is long and hard to parse | 5 |

## Controls

| # | control | task | pattern | reuse |
|---|---|---|---|---|
| 1 | "More than one key" indicator beside the key | read-only evidence, one step away (show, then go) | link with a tooltip (summary on hover and focus, click goes to Evidence) | extend `InfoTip`; reuse the `_section` binding and Evidence's Centers list |
| 2 | Confidence word and basis word | read-only status | status text: word as the value, basis word as its caption | `.value.conf` and `.note`, `KeyText` |
| 3 | Basis details at the top of Evidence's "why" | read-only evidence | summary list, reached by an in-page link | Evidence's `basis-readings` list; the header caption as the link |
| 4 | Library / Staging callout on the stage strip | read-only status | read-only tag (a status label, not a stage) | `StageFlowStrip` |
| 5 | Tempo note | read-only explanation | caption of a fixed length, longer text in the Warp view | `.note`, `TempoFormat.Explanation`, Warp view headline |
| 6 (implicit) | Evidence link "Why <key> ↓" | navigation | link to an in-page anchor | moves into control 2's caption (see 3) |
| 7 (implicit) | "Judge from these bars ↓", "Judge these bars ↓", judging chip | action, and running state | button-link in Evidence; running state as the strip's Judging chip | existing `.invite`, stage chips (Decisions, 2) |

## 1. "More than one key" indicator

**Task.** Read-only evidence, in two steps: see at a glance that the reading is more than one key,
then (on hover) which sections and keys, then (on click) the detail.
**Pattern:** link with a tooltip ([WAI-ARIA APG, Tooltip](https://www.w3.org/WAI/ARIA/apg/patterns/tooltip/),
[WCAG 2.1, Content on Hover or Focus](https://www.w3.org/WAI/WCAG21/Understanding/content-on-hover-or-focus.html)).

**Fit.** APG: a tooltip is "a popup that displays information related to an element", shown on
focus or hover, dismissed with Escape, and it stays open while the pointer is over the trigger or
the tip. Carbon limits a tooltip to "brief, supplemental information that is not interactive"
([Carbon, Tooltip usage](https://carbondesignsystem.com/components/tooltip/usage/)). NN/g adds that
tooltips are hard to discover without a visual cue and are not available on touch
([NN/g, Tooltip guidelines](https://www.nngroup.com/articles/tooltip-guidelines/)). Here the hover
text is supplementary (section name, key, "possible", all repeated in Evidence); the click is the
real path to the detail, and it works on touch; the indicator needs a visible label at rest, not an
icon alone.
**Candidates:**
- *Toggletip* ([Inclusive Components](https://inclusive-components.design/tooltips-toggletips/);
  Carbon): opens on click, so the click could no longer jump to Evidence. Lost.
- *Disclosure* ([APG, Disclosure](https://www.w3.org/WAI/ARIA/apg/patterns/disclosure/)):
  expanding in place is the height growth the redesign removes. Lost.
- *Popover with a link per section*: the most precise jump, but a hover that holds focusable items
  needs a non-modal dialog (APG's own note), more machinery than one jump target needs, since
  Evidence's Centers list already picks a section. Lost.
- *Operational tag* ([Carbon, Tag](https://carbondesignsystem.com/components/tag/usage/)): reveals
  more, but Carbon and [GOV.UK](https://design-system.service.gov.uk/components/tag/) say not to
  make tags navigate or act. Lost as the container; the indicator is a link.

**Built in / ours.** The `<a>` gives focus, Enter and the link role. Ours: the visible label, the
tip content, `aria-describedby`, Escape to dismiss, and a tip the pointer can enter. `InfoTip`
today is CSS-only with `pointer-events: none` on the tip, so it fails the "hoverable" and
"dismissible" requirements of WCAG 1.4.13; extending it needs a keydown handler for Escape and
pointer events on the tip.

**Must set.**
- *Label at rest* (12.5px, in the Key cell's caption slot, at most 11 characters): `+N keys` when
  any other section is confirmed; `key change?` when the only other sections are unconfirmed. If
  both, `+N keys`, and the tip marks the unconfirmed rows "possible".
- *Absent* with 0 or 1 section (as today), and when the verdict is withheld (Decisions, 4).
- *Tip content*: one row per section, `Chorus · B min`, the primary marked `· tag`, an unconfirmed
  row marked `· possible`. No timings, detector names or scores, no paragraph; at most 4 rows and
  40 characters a row (the inventory saw 2 to 4 sections); a fifth collapses into "+N more".
- *Commits*: hover or focus shows; click navigates. Nothing is stored.
- *Click target*: the link goes to `#evidence` and sets `_section` to the one non-primary section
  when there is exactly one (a section key and an unconfirmed change both have a row in Evidence's
  Centers list, which picks it). With two or more it sets none and lands on the Centers list, where
  the reader picks. `Evidence.PickAsync` already runs from `@bind-SelectedSection`.
- *Second click*: lands on the same place; harmless. No selected state to undo.
- *Disabled, saving, error*: none; it reads the verdict already loaded.

**Cost.** One instance on the page. Hover and focus are CSS, no round-trip. A click is one Blazor
event (the existing `_section` assignment) plus a hash navigation, the same as today's section rows.
No JS beyond the Escape handler. No effect on the virtualised Tracks table.

**Places.**
| place | now or later | adapts how |
|---|---|---|
| Song header, Key cell caption slot | now | label in the fixed slot; tip opens below, up to 360px, wraps |
| Below 56rem (two by two cells) | now | same label; the tip is limited to 80vw |
| Tracks table row | later, if wanted | a bare `+N` with the same tip, rendered on hover only |
| Share card | later | none; no hover there |

**Reuse.** `InfoTip.razor` (trigger, `.tip`, theme tokens): add a `ChildContent` for the rows, an
optional `Href`, and the Escape and hover fixes. Evidence's Centers list and `PickAsync`: unchanged.

## 2. Confidence word and basis word

**Task.** Read-only status: how sure is the verdict, and what rests on it.
**Pattern:** status text, a labelled value with its qualifier as a caption
([GOV.UK, Summary list](https://design-system.service.gov.uk/components/summary-list/) for the
key/value reading; [NN/g, Progressive disclosure](https://www.nngroup.com/articles/progressive-disclosure/)
for what stays on the first level).

**Bounded set (from the code).**
- Confidence word, `KeyText.Confidence`: `HIGH`, `MEDIUM`, `LOW`, `WITHHELD` (and `—` for Unknown).
  Longest: `WITHHELD`, 8 characters.
- Basis word, `VerdictBasis.Word`: `your call`, `over a dissent`, `page-backed`, `detectors only`;
  null when withheld, where `KeyText.Headline` substitutes `no single key`. Longest: `over a dissent`
  and `detectors only`, 14 characters. The set is a closed `switch`, so it stays bounded unless a
  case is added there.

**Fit.** Both as one 28px mono value would be at most `MEDIUM · over a dissent`, 23 characters,
about 390px, while the cell caps at `min(19rem, 28%)`: the overprint seen in the inventory. They fit
only in different slots: the **confidence word as the value** (8 characters, about 135px at 28px
mono) and the **basis word as the caption** (14 characters at 12.5px, about 90px). Recommendation:
both stay in the header, in those two slots.
**Candidates:**
- Basis word alone as the value (today): loses the confidence band, which today is only a colour.
  Lost.
- Confidence alone, basis word in Evidence only: acceptable if the header runs short of room, since
  the basis detail is in Evidence anyway. Kept as the fallback.
- Both on one line at a smaller size: still a variable-width value in a fixed slot. Lost.

**Built in / ours.** Plain text: nothing built in. Ours: colour must not be the only carrier
(WCAG 1.4.1, which GOV.UK's tag page cites), which is why the word appears; and HIGH and MEDIUM
either look different from each other or the same on purpose. State the choice in DESIGN.md ("color
means state": LOW and WITHHELD are the states that colour).

**Must set.** Value: the confidence word; dim `—` when none. A person's call: the value stays the
confidence word and the caption reads `your call` (the smaller `.call` size is no longer needed,
since the length is bounded). Caption: the basis word, one line, no clamp needed. Withheld: value
`WITHHELD`, caption `no single key`. Never judged: `—` and `not judged`. Both slots are single-line
and `nowrap`, with ellipsis as the last resort. The confidence note (`judged yyyy-MM-dd`, "waiting
for you", the judge's refusal text) and the basis line leave the header (Decisions, 3). The caption
is the link to Evidence (control 3). No commit, no state.

**Cost.** None; static text from the loaded verdict.

**Places.**
| place | now or later | adapts how |
|---|---|---|
| Song header Basis cell | now | value plus caption, fixed slots |
| Tracks table, Basis column | now | shows the basis word coloured by confidence; add the confidence word, or leave |
| Share card, copied text | now | already carry the confidence band |

**Reuse.** `.value.conf`, `.note`, `KeyText.Confidence`, `KeyText.Headline` (rename: it returns the
caption).

## 3. Basis details at the top of Evidence's "why" section

**Task.** Read-only evidence: what the verdict rests on, one reading per line.
**Pattern:** summary list ([GOV.UK, Summary list](https://design-system.service.gov.uk/components/summary-list/):
a `<dl>` of key and value rows for "a list of key facts"), reached by an in-page link
([NN/g, Progressive disclosure](https://www.nngroup.com/articles/progressive-disclosure/): two
levels at most, with a visible trigger).

**Fit.** Detector name, stance and confidence are key/value facts, and the list is short (3
detectors plus pages, ear and corpus rank). Not a table: one value per key. Not a disclosure: the
reader came to Evidence to read it, and a click inside a place already behind a click is a third
level.
**Candidates:** a collapsed fold in Evidence (lost: third level); the hover text on the basis line
(today; lost: hover is not where a long list is read).

**Built in / ours.** `<dl>` gives the key/value semantics. Ours: the in-page jump. Evidence's
`basis-readings` list sits under the panel heading and above the `Why this key` subheading today; it
moves under that subheading as a `dl`, with the basis word as its first row ("Basis: over a
dissent"), so the word seen in the header is the first thing read there.

**Must set.** Anchor: `id="evidence-why"` on the "Why this key" heading, so the link lands on it and
not on the panel title and share menu. Header link: the Basis caption is
`<a href="song/<key>#evidence-why">over a dissent ↓</a>`, and replaces the old `Why <key> ↓` link.
A held-for-review verdict's sentence ("the calculation puts it below the tag line ...") becomes a
row at the top of the same list, not header text. Empty: no `Basis`, as today; the caption is plain
text. Pending run: the heading reads "Why the rules gave no ruling" and has no basis; the caption
links to `#evidence`.

**Cost.** None; same page, hash navigation.

**Places.**
| place | now or later | adapts how |
|---|---|---|
| Evidence, under "Why this key" | now | `dl`, label column about 10rem; stacks below 56rem |
| Tracks row detail | later | the same `dl` through `KeyText.BasisReadings` |
| Share card | now | unchanged |

**Reuse.** `KeyText.BasisReadings` (rows already produced), the Evidence `basis-readings` list.

## 4. Library / Staging callout on the stage strip

**Task.** Read-only status: where the track's files are. The strip is the pipeline; this says where
its output sits.
**Pattern:** read-only tag ([Carbon, Tag](https://carbondesignsystem.com/components/tag/usage/):
read-only tags "are not clickable and can not be interacted with", titles "under 20 characters";
[GOV.UK, Tag](https://design-system.service.gov.uk/components/tag/): shows "the status of
something", not for navigation or actions).

**Fit.** One of a few states of one thing, which is what a tag is for. It is not a stage, so it must
not look like one: the strip's chips are rounded pills with a state glyph, and a callout drawn the
same would read as another step.
**Candidates:** another step chip (lost: reads as a stage); a plain text caption (acceptable; the
strip has spare width and a tag gives a stable shape); a link to the sample list (lost: tags do not
navigate, and the list is on the same page).

**Built in / ours.** Nothing built in; a styled `<span>`, no role. Ours: a shape unlike the chips
(square corners, no glyph, a caps prefix `FILES` then the value), and the same colour wherever it
appears (GOV.UK).

**Must set.** Values, from the samples' `IsInLibrary` and `HasWarpGuide` (the logic
`TrackRow.Folders` already has): `Staging` (some files in Staging, none in the library); `Library`
(all in the library); `Staging + Library` (both, while moving); absent (no files yet: queued,
downloading, before separation). Library-only tracks read `Library`. Right-aligned on the strip
(`margin-left: auto` after the steps), on its own line below 56rem. At most 17 characters of value.
No second click, no commit.

**Cost.** None; the row already holds the samples.

**Places.**
| place | now or later | adapts how |
|---|---|---|
| Stage strip, song page | now | right edge; its own line at narrow widths |
| Tracks row (state chip area) | later | the value only, without the prefix |

**Reuse.** `StageFlowStrip.razor` (add the tag beside `.steps`); the `TrackRow.Folders` logic made
public as a small enum.

## 5. Tempo note

**Task.** Read-only explanation of the figure: why the pennant is there, what the reader does.
**Pattern:** a fixed-length caption with the long form elsewhere
([Carbon, Inline notification usage](https://carbondesignsystem.com/components/notification/usage/):
height "should not exceed two lines of text", longer messages go behind a "view more" link;
[NN/g, Progressive disclosure](https://www.nngroup.com/articles/progressive-disclosure/): the first
level holds what is needed most).

**Where it goes.** Out of the header. The five explanation strings in `TempoFormat.Explanation` run
53 to 120 characters (measured 2026-12-06: 98, 91, 53, 120, 109). A header caption slot of two
lines at 12.5px in a column of about 16rem holds about 70 characters; only one string fits, after
shortening. So the BPM cell keeps the figure, the off-tempo pennant (its hover text from the same
string) and the existing caption; the explanation moves to the Warp view beside the headline tempo
(`WarpView.razor`, near the `headline.Brief` span), where the `True up in Warp ↓` link already
lands.

**Cap.** Header caption: 70 characters, two lines; anything longer is a Warp-view explanation. Warp
view: two sentences, at most 120 characters each.

**Proposed copy** for the "one tempo, beat jumps" note, as a short and a long form:
- Short (header caption, 62 characters): `Your warp holds one tempo, but the beat shifts partway through.`
- Long (Warp view): `Your warp holds one tempo, but the beat shifts partway through. Add a warp marker in Live where it shifts.`

"jumps" and "retype" are the hard words; "shifts" is plain, and the second sentence now says the
action in the reader's own terms ("warp marker") and drops "retype". The other strings keep their
meaning; the first two shorten to `Typed at 125.00; the audio holds 125.017, 127 ms off by the end.`
(64) and `Typed at 125.00; the audio holds 125.017, too little to hear.` (59) if they stay in the header.

**Must set.** Empty: a null explanation renders nothing. No click. The caption clamps to two lines
with the full text on hover (`title`), as the other notes do.
**Cost.** None.

**Places.**
| place | now or later | adapts how |
|---|---|---|
| Song header BPM caption | now | short form, 70 characters |
| Warp view headline tempo | now | long form, below the figure |
| Tracks row | later | not shown; the pennant's hover text carries the short form |

**Reuse.** `TempoFormat.Explanation` returns a short and a long form; `FormattedTempo.Explanation`
gains the pair.

## Decisions

All six recommendations accepted as written (2026-12-06); the rebuild follows them.

1. **Confidence returns to the header as a word, and the basis word drops to a caption.** Section
   6.1 lets the confidence word leave and 6.3 keeps the basis word beside it. The code shows the
   header has never shown the band as a word, and only LOW and WITHHELD are coloured. *Recommend:*
   value = the confidence word, caption = the basis word (control 2); both fit (8 and 14
   characters). If the cell must shrink, drop the basis word, not the confidence.
2. **Removing "Where it is" removes more than the chip.** The cell also carries the `Next` line
   ("your turn: warp, then move to the library"), the `Why <key> ↓` link, the elapsed time and
   progress bar of a running stage, and (in the Basis foot) the judging chip and the "Judge from
   these bars ↓" invitation. Section 6.9 replaces the cell with the callout and says nothing about
   these. *Recommend:* `Why` becomes the Basis caption link (control 3); the invitation moves to the
   top of Evidence's "why" section; the judging state is the strip's Judging chip, which already
   has a note; elapsed and progress go onto the running chip as its note, and the `Next` line
   becomes one caption on the strip beside the Library / Staging tag, so "who acts" stays next to
   the stage it concerns. Without this the page loses "what happens next".
3. **The confidence note and basis line leave the header.** Section 6.2 allows it. *Recommend:*
   the note (`judged yyyy-MM-dd`) goes to the Evidence panel's subtitle, where the summary already
   is; the refusal text and "waiting for you" change what the reader does next, so they stay as the
   strip's `Next` line (decision 2).
4. **The indicator is absent on a withheld verdict.** The header lists sections only when the
   verdict has a center (`ListedSections` is empty otherwise) and Evidence's Centers list needs a
   primary. *Recommend:* keep it absent; Evidence's "Considered keys" is a withheld reading's home.
   Revisit if a withheld run can carry confirmed sections.
5. **The tempo note moves out of the header, which extends 6.5 ("likely moves out").** The measured
   lengths (53 to 120 characters) do not fit a 70-character slot. *Recommend:* the explanation goes
   to the Warp view, with the 70-character header cap and the two-form copy in control 5.
6. **Hover is a convenience, never the only path.** Section 6.2 allows "hover, click, or both".
   *Recommend:* both: hover and focus for the section keys, click for the detail. The click path is
   what works on touch and for a keyboard reader; the tip adds Escape and a hoverable body to meet
   WCAG 1.4.13, which `InfoTip` does not do today.

## Hand to Design

- Key indicator: link with a tooltip; label `+N keys` or `key change?` in the Key cell's caption
  slot; the tip lists sections as `Chorus · B min`, primary marked, unconfirmed marked "possible",
  at most 4 rows; must keep the visible label, keyboard focus, Escape, and a tip the pointer can
  enter. Design lays out and styles; push back with a reason.
- Confidence and basis: the confidence word (up to 8 characters) as the 28px value and the basis
  word (up to 14 characters) as a one-line caption that links to Evidence; LOW and WITHHELD may
  stay red, but the word is the signal, not the colour. Design lays out and styles; push back with
  a reason.
- Basis details in Evidence: a summary list under "Why this key", first row the basis word, with
  its anchor. Design styles the label column; push back with a reason.
- Library / Staging callout: a read-only tag, not clickable, drawn unlike the stage chips, at the
  strip's right edge, with the values `Staging`, `Library`, `Staging + Library`, or none. Push back
  with a reason.
- Tempo note: a caption of at most 70 characters, two lines clamped, full text on hover; the long
  form in the Warp view. Design lays out and styles; push back with a reason.
