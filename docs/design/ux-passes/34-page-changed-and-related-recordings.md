# UX pass 34: a cited page has changed, and a related recording

Input: [brief 34](../briefs/34-page-changed-and-related-recordings.md), [#269](https://github.com/Bamo16/crateside/issues/269),
ADR 0132, and the song page as built (`Evidence`, `PageCorrections`, the Tracks filter chips). Sources
fetched 2026-12-28. Made with the `ux-pass` skill.

## Controls

| # | control | task | pattern | reuse |
|---|---|---|---|---|
| 1 | the changed notice, under the page | read-only evidence | inline notification holding a summary of was → now | new, inside `PageCorrections`' page row |
| 2 | *Seen* | an action | the notification's one action button | `.outline` |
| 3 | link to the page | navigation | link | as the page rows already link |
| 4 | reading history | show/hide, then compare | disclosure holding a table | `<details>` as Evidence uses |
| 5 | *Page changed* on Tracks | show a subset | toggle button (filter chip) with a count | the filter chips |
| 6 | *Related recording…* | open a small form | disclosure button | the page row's action cell |
| 7 | relation | one of four | radio group | native radios |
| 8 | shift | a small whole number | number input (spinbutton) | native `input type="number"` |
| 9 | confirm | an action that commits | submit button | `.outline` |
| 10 | proposed by the judge | read-only state, then 6 to 9 | status text; the same form, filled in | the row's status cell |
| 11 | take back | undo | labelled action button | the *Undo* button pages have |

## 1. The changed notice

**Task.** Learn that the page no longer says what the verdict rested on, and what it says now.
**Pattern:** inline notification ([Carbon Notification](https://carbondesignsystem.com/components/notification/usage/),
[GOV.UK Warning text](https://design-system.service.gov.uk/components/warning-text/)).
**Fit.** Carbon: inline notifications report a status "close to the item that needs attention", and the
actionable one is for when "the user needs to act on the message". Here the item is one page and the act
is *Seen*. **Candidates:** GOV.UK notification banner lost: it is for information "not directly related to
the task on the page", and directly relevant content belongs in the main content. GOV.UK warning text lost:
it warns of consequences such as legal ones, and a changed page has none (no file is touched). A toast lost:
the state persists until seen.
**Built in / ours.** Plain text and a list; no `role="alert"`, since it is there on load and nothing
happened while the user watched. Ours: the kind as a word, never a colour alone.
**Must set.** One line per changed section (`section: was → now`; no section name when the page states one
key); a side that states nothing reads *none*; `edited <date> by <editor>`, each part dropped when null;
the kind. No close ×: *Seen* is the only dismissal (Carbon: leave it out when the user must act on it).
**Cost.** At most a few per page; no JS.
**Places.** | place | now or later | adapts how |
|---|---|---|
| Evidence, under the page | now | full |
| Tracks row panel | later, if asked | not designed |
**Reuse.** None as built; the page row in `PageCorrections` is where it hangs.

## 2. *Seen*

**Task.** Acknowledge one page's change.
**Pattern:** action button ([GOV.UK Button](https://design-system.service.gov.uk/components/button/),
[Carbon actionable notification](https://carbondesignsystem.com/components/notification/usage/)).
**Fit.** Carbon gives an actionable notification exactly one action with a label of one or two words.
*Seen* is that. **Candidates:** a checkbox "seen" lost: it reads as a setting that can be unticked, and
there is no un-see. A close × lost: it reads as "hide for now", while this is kept with its time.
**Built in / ours.** Native `<button>`: focus, Enter, Space. Ours: an accessible name that says which page
(`Seen: Hooktheory change`) when there is more than one.
**Must set.** Commits on click; disabled while saving; the notice goes when it succeeds; a failure leaves
it with the reason. No confirmation and no undo: a later change raises the flag again, and the reading
history still shows this one. GOV.UK advises against disabled buttons as a resting state; this one is
disabled only while its own save runs.
**Cost.** One write and a re-read of the track's basis.
**Places.** With 1 only. **Reuse.** `.outline`.

## 3. Link to the page

**Task.** Go and look. **Pattern:** link, new tab, as every page row has today
([GOV.UK Button](https://design-system.service.gov.uk/components/button/) keeps buttons for actions;
[Carbon Notification](https://carbondesignsystem.com/components/notification/usage/) allows links for next
steps). **Must set.** One link per page row: the notice does not repeat it where the row's heading already
is the link directly above. **Reuse.** The row's `<a>`.

## 4. Reading history

**Task.** Rarely: see what the page said before, to judge whether the change is real.
**Pattern:** disclosure ([APG Disclosure](https://www.w3.org/WAI/ARIA/apg/patterns/disclosure/),
[GOV.UK Details](https://design-system.service.gov.uk/components/details/)) holding a table
([GOV.UK Table](https://design-system.service.gov.uk/components/table/)).
**Fit.** Details is for "information that only some users will need" and must not hide what most need: the
change itself (1) stays outside it. A table is for comparing rows. **Candidates:** a timeline lost: no
catalog case for it here, and most pages have one or two readings. Always open lost on height.
**Built in / ours.** `<details>`/`<summary>`: button role, expanded state, Enter and Space.
**Must set.** Summary says how many (`3 readings`); **not shown for one reading**. Newest first, the first
marked *counted*. Columns: read (date, or *no date* where `isTimed` is false), edited (date and editor),
keys (by section). Closed on every visit.
**Cost.** The readings are already in the track's detail; no round-trip.
**Places.** Under the page row, wherever 1 is, and on unchanged pages too. **Reuse.** Evidence's folds.

## 5. *Page changed* on Tracks

**Task.** Show only the tracks with a changed page.
**Pattern:** toggle button used as a filter ([APG Button](https://www.w3.org/WAI/ARIA/apg/patterns/button/),
[Carbon Filtering](https://carbondesignsystem.com/patterns/filtering/)).
**Fit.** The page's filters are one row of chips, one selected at a time, with instant update (Carbon:
single selection behaves like radios; instant updates change results on each pick). A new filter is a new
chip, not a new control. **Candidates:** folding it into *Needs attention* alone lost: the issue asks for
its own filter. A changed page is not also *Needs attention* (settled below).
**Built in / ours.** As the chips are built. The label stays `Page changed` in both states (APG).
**Must set.** Count beside it; its own `?filter=` value; the empty state says nothing has changed. Rows
keep the Tracks columns; the row's basis hover already ends `… changed since the verdict`.
**Cost.** One more count over about 700 rows.
**Places.** Tracks, and the API's `filter`. **Reuse.** The chips.

## 6. *Related recording…*

**Task.** Open the two questions about one page.
**Pattern:** disclosure button revealing a short inline form
([APG Disclosure](https://www.w3.org/WAI/ARIA/apg/patterns/disclosure/),
[GOV.UK Details](https://design-system.service.gov.uk/components/details/)).
**Fit.** Few pages are related recordings (7 of 236 verdicts), so the fields must not sit open on every
row. **Candidates:** a modal dialog lost: the user compares against the row's keys and the track's player,
which a dialog covers. A separate page lost: two fields.
**Built in / ours.** `aria-expanded` and the button's keys. Ours: the ellipsis in the label, focus to the
first field on open, back to the button on close.
**Must set.** One open at a time. Offered on counted and proposed pages only. On a confirmed page the
button reads *Change…* and the form opens with its values.
**Cost.** None until confirm. **Places.** The page row's action cell, beside *Not this song*.
**Reuse.** The action cell.

## 7. Relation

**Task.** One of four.
**Pattern:** radio group ([GOV.UK Radios](https://design-system.service.gov.uk/components/radios/),
[MDN radio](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/input/radio)).
**Fit.** GOV.UK: use radios when only one option can be chosen; do not preselect one. **Candidates:**
select lost: four short options fit in sight. Segmented control lost: it commits on a pick, and this
commits with the shift on a button.
**Built in / ours.** Native: arrows move within the group, one tab stop. Ours: a legend.
**Must set.** None preselected for a new one; a proposal or a confirmed page preselects what it holds.
Labels: *Sample*, *Interpolation*, *Speed-up*, *Other*. Picking commits nothing.
**Cost.** None. **Places.** The form. **Reuse.** None.

## 8. Shift

**Task.** A whole number from -11 to +11, found by matching pitch or tempo.
**Pattern:** number input ([APG Spinbutton](https://www.w3.org/WAI/ARIA/apg/patterns/spinbutton/),
[MDN number input](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/input/number)).
**Fit.** A small ordered range with a usual value of 0. **Candidates:** the `ShiftRange` slider lost: it is
two handles for a range. A select of 23 entries lost: longer to reach +3 and no typing. A slider lost:
imprecise for one step.
**Built in / ours.** `min`, `max`, `step=1`; steppers and arrows. Out-of-range typing is only marked
invalid (MDN), so confirm must refuse it with a sentence.
**Must set.** Default 0; label *Shift, semitones*; help text: *From the page's recording to this one. Match
the pitch or the tempo; 0 if the music is used as it is.* Never a key to pick. An empty field disables
confirm. Show the result (`Eb → F# major`) after confirming, not as a thing to type.
**Cost.** None. **Places.** The form. **Reuse.** The number boxes in Settings for styling.

## 9. Confirm

**Task.** Commit both fields at once.
**Pattern:** submit button ([GOV.UK Button](https://design-system.service.gov.uk/components/button/),
[GOV.UK Radios](https://design-system.service.gov.uk/components/radios/) pair a group with a submit).
**Must set.** Label *Count as related*. Active as soon as a relation is picked and the shift is valid (on
the keystroke, not on blur). Disabled while saving. On success the form closes and the answer's `summary`
shows under the row; a 409 keeps the form open with its reason. *Cancel* closes without saving.
**Built in / ours.** A `<form>`: Enter submits. **Cost.** One write; the rules may rule again.
**Places.** The form. **Reuse.** `PageCorrections`' message line.

## 10. Proposed by the judge

**Task.** Notice that a page is held out, and decide.
**Pattern:** status text in the row, then the same disclosure form with the judge's values
([Carbon Notification](https://carbondesignsystem.com/components/notification/usage/) for status near its
item; [GOV.UK Radios](https://design-system.service.gov.uk/components/radios/)).
**Fit.** It is a state of the page, like *Unconfirmed · not counted*, not an alert.
**Must set.** Status *Proposed by the judge · not counted*, with its relation and shift in words; the
button reads *Confirm…*. **Reject is not a new control**: *Not this song* stays for a wrong page. A
proposal the user thinks is the track's own recording gets *This recording*, an action of its own (settled below).
**Reuse.** The status cell.

## 11. Take back

**Task.** Undo a confirmation.
**Pattern:** labelled action button, an undo
([GOV.UK Button](https://design-system.service.gov.uk/components/button/),
[Carbon Notification](https://carbondesignsystem.com/components/notification/usage/) one action per item).
**Must set.** Label *Not related*, on confirmed pages only; commits on click (it is its own undo: confirm
again); shows the `summary`. Not labelled *Undo*, which pages already use for *Not this song*.
**Reuse.** The row's action button.

## Settled for this design (2026-12-28)

- **Where "under the page" is:** the *Pages the lookup found* row, with that list renamed *Pages* and every
  counted page given a row there, the judge's own included. Today a judge-cited page has no row, so it
  could show no change, *Seen* or *Related recording…*.
- **A proposal that is wrong the other way** (the page is this recording): a *This recording* action on a
  proposed page confirms it as the track's own. The API has it: `PUT pages/own`.
- **Needs attention** leaves a changed page out. It is a note to read, and nothing is wrong with the
  track's files.

## Hand to Design

- **Notice:** inline, under its page row; was → now per section, edited date and editor, kind; one action,
  no close ×.
- **History:** closed disclosure with a count, hidden for a single reading; table newest first; undated
  readings say so.
- **Filter:** one more chip with a count.
- **Related form:** inline directly under the row, above the changed notice (below it, the form opened out
  of sight, #269), not a dialog; radios with nothing preselected; number input
  -11 to +11 defaulting to 0 with the pitch-or-tempo help; *Count as related* and *Cancel*.
- **States:** proposed (not counted), confirmed (with the moved key), own recording. Push back with a
  reason.
