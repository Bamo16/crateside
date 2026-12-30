# UX pass 35: a key picked without being sure

Input: [brief 35](../briefs/35-a-key-picked-without-being-sure.md),
[#270](https://github.com/Bamo16/crateside/issues/270), ADR 0127, and the song page and Tracks as built
(`KeyPicker`, `Evidence`, `WarpView`, `WindowDrawer`, `Player`, the filter chips). Sources fetched
2026-12-29. Made with the `ux-pass` skill.

## Controls

| # | control | task | pattern | reuse |
|---|---|---|---|---|
| 1 | Sure / Not sure | one of two, set before a pick | radio group, inline | native radios |
| 2 | *I'm sure now* / *I'm not sure* | an action | button | `.outline` |
| 3 | same notes, neighbour | read-only explanation of a choice | hint text on the choice | the choice button |
| 4 | the lean | read-only mark on one choice | tag (status text) with its reason | none |
| 5 | the split line | read-only summary | plain text above the choices | `.lead` |
| 6 | new evidence | read-only notice, then 2 or a pick | inline notification | the Pages changed notice |
| 7 | *not sure* on Tracks | show a subset | filter chip with a count | the filter chips |
| 8 | the judge's windows | compare rows, play one | table with a play toggle per row | `DetectorRows`, `WindowDrawer`'s parts |
| 9 | ▶ on a window | play / pause a stretch | button whose label follows state | *Play window* |
| 10 | the source timeline | see where the windows are, seek | the warp view's timeline, read-only | `KeyLane`, the ruler's window tags |

## 1. Sure / Not sure

**Task.** One of two, with a default, taken along by the next pick.
**Pattern:** radio group ([GOV.UK Radios](https://design-system.service.gov.uk/components/radios/),
[APG Radio Group](https://www.w3.org/WAI/ARIA/apg/patterns/radio/)).
**Fit.** GOV.UK: radios for one of a list, inline when there are two short options. It also says not to
preselect one; this case departs from that on purpose, since ADR 0127 makes Sure the default and most
picks are a single click. **Candidates:** one checkbox *Not sure* avoids a preselected radio and is the
nearest alternative, but the decision names both words and a lone unchecked box hides the first. A content
switcher lost: [Carbon](https://carbondesignsystem.com/components/content-switcher/usage/) keeps it for
switching views, not binary input. A second set of buttons (*Sure G minor* / *Not sure G minor*) doubles the
grid. A question after the click lost: a dialog on every pick.
**Built in / ours.** Native: one tab stop, arrows move and check. Ours: a legend (`How sure are you?`).
**Must set.** Sure checked on every visit and after every save. Commits nothing by itself. Sits **above**
the choices, since a choice button records on click. Applies to *Use this key* too. Disabled while saving.
**Cost.** None; no round-trip on change.
**Places.** | place | now or later | adapts how |
|---|---|---|
| key picker, both forms | now | the same |
| a later API endpoint | later | a `sure` field, default true |
**Reuse.** None. The Settings `.pill` choices save on click, which this must not.

## 2. *I'm sure now* / *I'm not sure*

**Task.** Change the sureness of the call that stands.
**Pattern:** button ([GOV.UK Button](https://design-system.service.gov.uk/components/button/),
[APG Button](https://www.w3.org/WAI/ARIA/apg/patterns/button/)).
**Fit.** It records a new run, so it is an action. **Candidates:** a toggle button or switch lost: it would
read as a view setting, and APG requires a toggle's label to stay the same, while these are two sentences
the user says. The radios of 1 showing the current value lost: picking would save at once, unlike the same
control a moment earlier.
**Built in / ours.** Native `<button>`. Ours: a `role="status"` line saying what moved (`Confidence HIGH →
LOW.`), as the Pages actions do.
**Must set.** Only the one that applies is drawn: on a sure call of the user's *I'm not sure*, on a not-sure
call *I'm sure now*; neither on a judge's or rules' verdict, including one that reads `not sure` under ADR
0119. Commits on click; disabled while saving; the other button is its undo. No confirmation.
**Cost.** One write; tags and Collections follow.
**Places.** The issue says *the verdict block*. Recommended: in Evidence, beside the *Basis* line, where the
grounds are. The header strip is fixed in height with a two-line caption slot, so it is a poor home.
**Reuse.** `.outline small`.

## 3. Same notes and neighbours

**Task.** Understand how one choice relates to the lean before picking it.
**Pattern:** hint text belonging to an option
([GOV.UK Radios](https://design-system.service.gov.uk/components/radios/) item hints,
[APG Radio Group](https://www.w3.org/WAI/ARIA/apg/patterns/radio/) `aria-describedby`).
**Fit.** It explains one option and is needed to choose. **Candidates:** a tooltip lost: hidden at the
moment of choosing and absent on touch. A tag lost: it is a sentence, and
[GOV.UK Tag](https://design-system.service.gov.uk/components/tag/) is for short statuses. Text inside today's
button lost: the button is 4.25rem high and clipped, about 150px wide, and the neighbour sentence is over 100
characters.
**Built in / ours.** Text linked with `aria-describedby`, so the button's name stays the key.
**Must set.** The sentence in full, wrapped, never clipped. None on the lean itself, and none at all without
a lean. This means **the grid changes shape**: recommended is one choice per row (button, who named it, the
sentence), which holds two to five choices comfortably. GOV.UK keeps item hints to one short sentence; the
code's text is longer, so keep it outside the control's label.
**Cost.** Computed from the run already loaded.
**Places.** The key picker, both forms. **Reuse.** The choice button.

## 4. The lean

**Task.** See which choice the evidence favours, and what favours it.
**Pattern:** tag ([Carbon Tag](https://carbondesignsystem.com/components/tag/usage/), read-only;
[GOV.UK Tag](https://design-system.service.gov.uk/components/tag/)) followed by the names.
**Fit.** A status on one of several items, not interactive. Both sources say a read-only tag must not look
or act like a control. **Candidates:** preselecting the lean lost: it reads as the user's pick, and there is
no selection here, only buttons that save. Sorting it first alone lost: order says nothing about why. A
highlighted or `.primary` button lost: color means state (DESIGN.md), and a lean is not one.
**Built in / ours.** Text. **Must set.** `Evidence leans here: judge, keydetect`; monochrome; the word
carries it, never the color; one at most; none on a tie (say nothing). Lead the list with it.
**Cost.** One read of the judge's run. **Places.** The picker. **Reuse.** The band chip's shape (a fact, not a state).

## 5. The split line

**Task.** Get the shape of the disagreement at once.
**Pattern:** plain body text before the options
([GOV.UK Radios](https://design-system.service.gov.uk/components/radios/) group hint;
[GOV.UK Notification banner](https://design-system.service.gov.uk/components/notification-banner/) says
information that bears on the task goes in the main content, not a banner).
**Fit.** It applies to the whole group. **Candidates:** a box or banner lost: nothing is wrong.
**Built in / ours.** A `<p>`; make it the group's description. **Must set.** `Split(...).Text` as written;
nothing where it is empty. **Cost.** None. **Places.** Under the lead, both forms. **Reuse.** `.lead`.

## 6. New evidence naming another key

**Task.** Learn that something has turned up against a key the user was not sure of, and decide.
**Pattern:** inline notification
([Carbon Notification](https://carbondesignsystem.com/components/notification/usage/),
[GOV.UK Notification banner](https://design-system.service.gov.uk/components/notification-banner/) by its
don't-use rule).
**Fit.** Carbon: inline, near the item that needs attention, persisting until the state changes, without a
close button when the user must act. **Candidates:** a page banner lost: it is about this verdict. A toast
lost: the state persists.
**Built in / ours.** Text; no `role="alert"` on load. **Must set.** The reason as the code writes it; one
action, *I'm sure now* (control 2, moved here while the notice stands; not drawn twice); a link to the key
picker for another key, or to the Pages row for a page's reason. No ×. Amber or red as DESIGN.md has it for
*Needs attention* rows is Design's call.
**Cost.** None. **Places.** | place | now or later | adapts how |
|---|---|---|
| song page, by the verdict | now | full |
| Tracks row panel | built as a sentence | unchanged |
**Reuse.** The changed notice's box (ADR 0132, `PageEntry`).

## 7. *Not sure* on Tracks

**Task.** Show only the not-sure calls.
**Pattern:** toggle filter chip, one selected at a time
([APG Button](https://www.w3.org/WAI/ARIA/apg/patterns/button/),
[Carbon Filtering](https://carbondesignsystem.com/patterns/filtering/)).
**Fit.** The same as *Page changed*. **Candidates:** a sub-filter of *Your call* lost: that filter is hidden
too and is reached elsewhere.
**Must set.** Label `Not sure` (not `NotSure`); count; `plain` tone; a sentence beside the chips (`keys you
picked without being sure`); empty state `No call of yours is marked not sure.` A count of 0 keeps the chip,
as other chips do.
**Cost.** One more count. **Places.** Tracks, the API. **Reuse.** The chips; it only has to stop being hidden.

## 8. The judge's windows

**Task.** Read-only evidence, compared across windows, with one action each.
**Pattern:** table ([GOV.UK Table](https://design-system.service.gov.uk/components/table/)): a row per window
(span, label, why, ▶) with its readings.
**Fit.** Two to a handful of windows with the same columns; comparing detectors across windows is the point.
**Candidates:** an accordion per window lost: it hides the comparison. The drawer alone lost: one window at a
time, and it opens from a timeline tag. Cards lost: no comparison down a column.
**Built in / ours.** Native table and caption. Ours: a narrow-width stacking.
**Must set.** Heading `Judge's windows` (`Your windows` for the user's); why in full; readings via
`DetectorRows`; the subtitle's `… on the timeline ↑` link points at whatever is on screen, this list
included. The list may stay after stems exist or give way to the drawer: Design's call; the brief requires it
before stems.
**Cost.** Already in the run. **Places.** Evidence, under *What the detectors reported* or across both
columns. **Reuse.** `DetectorRows`, the drawer's who / label / span / why.

## 9. ▶ on a window

**Task.** Hear one stretch.
**Pattern:** button whose label follows state ([APG Button](https://www.w3.org/WAI/ARIA/apg/patterns/button/):
a changing label replaces `aria-pressed`; [GOV.UK Button](https://design-system.service.gov.uk/components/button/)).
**Must set.** `Play` / `Pause` with an accessible name naming the window (`Play Intro`); plays through the
page's one player and stops at the window's end as *Play window* does now; only one window plays at a time;
disabled with a reason when the source is not on disk.
**Cost.** JS, in the player. **Places.** The list, the timeline's drawer. **Reuse.** `WindowDrawer`'s
*Play window*.

## 10. The source timeline

**Task.** See where the windows and keys fall in the song, and go there.
**Pattern:** media seek timeline ([MDN slider role](https://developer.mozilla.org/en-US/docs/Web/Accessibility/ARIA/Reference/Roles/slider_role),
[APG Button](https://www.w3.org/WAI/ARIA/apg/patterns/button/) for the tags that open a window).
**Fit.** It is the warp view's View row, ruler tags and key lane without the warp. **Candidates:** a second,
new drawing lost: two timelines to keep alike. Adding lanes to the player lost: the player is sticky and
fixed in height.
**Built in / ours.** A range input gives arrows, Home and End for seeking (MDN); the existing view already
has its own keys, which should be kept.
**Must set.** In the warp view's place (`#warp-view`), so *Judge again* and the existing links keep their
target; minutes and seconds, no bars, no grid, no edit controls; window tags open the drawer; replaced by the
stem timeline as soon as there is a stem.
**Cost.** Peaks of one more file, drawn as the view draws a stem's. **Places.** Song page only.
**Reuse.** `KeyLane`, `WindowDrawer`, the ruler's tags, the overview's waveform.

## Decisions for the maintainer

- **Sure / Not sure as radios with Sure preselected**, against GOV.UK's advice, because the default is
  decided. Recommendation: keep.
- **The picker stops being a grid of tiles.** The marks do not fit them. Recommendation: one row per choice.
- **Spelling.** ADR 0127 spells the marks `B♭ major`; the rest of the page says `A♯ maj`. The brief asks for
  one spelling on the picker. Whether the whole page follows is open; recommendation: the picker only, for now.
- **The lean names no window.** The issue's example has `keydetect + madmom on the Intro window`; the built
  `Lean` returns the judge and whoever named the key on the whole track. Recommendation: accept what is built.
- **Seen, still not sure.** A detector's reason stays on a not-sure call even if the same key is picked again
  as not sure, because the new run keeps the evidence and its late-read stamp (read from the code, not run).
  Recommendation: the build lets *not sure* on a newer run count the evidence as seen, or leave it until the
  call is sure, as the issue has it.

## Hand to Design

- **Sureness:** inline radios above the choices, Sure checked, saves nothing alone.
- **Choices:** one per row with room for a sentence; lean as a read-only tag with its reasons; split line above.
- **Change of sureness:** one `.outline` button in Evidence by the basis; a status line after.
- **New evidence:** inline notice with *I'm sure now*, no ×.
- **Filter:** one more chip, `Not sure`, with count, sentence and empty state.
- **Before stems:** the windows as a table in Evidence with play buttons; a read-only source timeline where
  the warp view goes. Push back with a reason.
