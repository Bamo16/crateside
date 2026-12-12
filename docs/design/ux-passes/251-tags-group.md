# UX pass 251: the Tags group (genre, familiarity, vocal)

Input: [#251](https://github.com/Bamo16/crateside/issues/251) (Bamo's #193 checks, 4 Dec) and
[brief 29](../briefs/29-song-page-corrections.md) sections 2–5, against the group as built
(`ChoiceStrip`, `GenreStrip`, `FamiliarityStrip`, `VocalStrips`, `TagChanges`). Sources fetched
2026-12-04. Made with the `ux-pass` skill; its first run.

**What the pass found in the brief.** Most of what confused Bamo was prescribed, not invented:
brief 29 asked for the folds that hide Remove and the numbers, for "picking one again restores it"
(the unlabelled restore pill), and kept Change as a mode that swaps the value for pills. The
patterns below replace those three choices; Design styles them.

## Complaints answered

| what Bamo hit (#251) | answered by |
|---|---|
| No visible Remove; clicking the selected pill closed the strip and looked like it worked | 1 (removable tags), 7 (no Change mode) |
| Restore is an unlabelled pill | 2 |
| `none of the 29 fits …` cut off, chevron alone on a line | 4, 5 |
| Change hides the numbers you choose from | 6, 8 (evidence always shown), 7 |
| `By the numbers · 0 of 2` says nothing | 8 (the numbers' value marked on its segment) |
| Squares after the cuts read as checkboxes | 8 (words, not a control shape) |
| Vocal: same as familiarity | 9 |
| Must work in the Tracks row | *Places* in each section |

## Controls

| # | control | task | pattern | reuse |
|---|---|---|---|---|
| 1 | the song's genres, each removable | many of many, remove one | removable tag (dismissible tag) | new markup in `GenreStrip`; `.outline` sizing |
| 2 | restore a removed genre | undo | labelled undo action ("Restore Pop") | `GenreStore.Restore` as built |
| 3 | add a genre (the 29 or his own) | free text with suggestions | editable combobox, list autocomplete | extend `GenreStrip`'s own-genre input |
| 4 | no genre, and its reason | empty state | quiet value + reason text, wrapping | `ChoiceStrip` `EmptyText` |
| 5 | styles (the sources' labels) | read-only evidence | quiet text line; disclosure only for overflow | `<details>` as the page uses |
| 6 | familiarity value | one of three, ordered | segmented control (toggle-button group) | `ChoiceStrip`'s pill buttons, without the Change mode |
| 7 | Change / Close, one strip open at a time | (mode switch) | retired: controls 3, 6, 9 are always shown | `TagChanges` goes |
| 8 | the two numbers and their cuts | read-only evidence | summary list (key, value, result in words) | `FamiliarityStrip`'s `.nums` grid |
| 9 | Lead/Sparse per vocal stem | one of two, or unset | segmented control (toggle-button group) in a labelled group | `VocalStrips` over the same control as 6 |
| 10 | back to crateside's value | reset | text button, shown only when his answer stands | `ChoiceStrip` `CanClear` |

## 1. Genres, each removable

**Task.** See the song's genres and take one off. A song has one to three; most have one.
**Pattern:** removable tag, a.k.a. dismissible tag / input chip / token
([Carbon Tag](https://carbondesignsystem.com/components/tag/usage/), [component.gallery Badge, aliases
Tag, Chip](https://component.gallery/components/badge/), Polaris Tag with `onRemove`: the
polaris.shopify.com page now redirects to shopify.dev, so its guidance was not read this run).
**Fit.** Carbon: use tags "when content is mapped to multiple categories"; a dismissible tag is one
that can be "dismissed, closed, or removed"; don't make it dismissible if it must stay, and don't
give a tag several functions. Genres are exactly categories, removal is the only action on them:
fits. **Candidates:** a summary-list row per genre with a *Remove* text button (GOV.UK summary list)
also fits and lost only on height (one line per genre at 304px); keep it as Design's fallback if
tags with origins get too dense. The built fold with *Remove* inside lost: GOV.UK Details says
"do not use the details component to hide information that the majority of your users will need",
and the remove action is the thing he looked for.
**Built in / ours.** The × is a native `<button>`: focus, Enter and Space for free (Carbon's keyboard
note: Tab to the close icon, Enter or Space dismisses). Ours: `aria-label="Remove Hip Hop"` (built
already), a `title`, keeping focus sensible after the tag goes (move it to the next tag, or to the
add input).
**Must set.** The tag's text is the genre; its origin stays on the origin line (`Hip Hop looked up ·
Meme your call`). Disabled while a write runs (`_working`). Removing the last genre leaves
`No genre · you removed it` (control 4). Removal undoes through control 2, so no confirm
([NN/g](https://www.nngroup.com/articles/confirmation-dialog/): confirm only what cannot be undone).
**Cost.** One round-trip per removal, as today. No JS.
**Places.**

| place | now or later | adapts how |
|---|---|---|
| song page rail, Tags (304px) | now | tags wrap in the value column |
| Tracks open row, Tags (326px) | now | same; only one row is open at a time (`_expanded`), so one instance |
| Tracks Genre column (150px, `GenreStrip Shape=Cell`) | now | read-only text, no ×, title = origin line; unchanged |
| song heading meta line, Dashboard *By genre*, Tools partner line | now | read-only text; unchanged |
| a Tracks filter by genre | plausible later | a filter is a different task (many of many, show/hide rows): filter pills as in Activity, not these tags |

**Reuse.** No tag component exists; `.pill` is the shared shape. Build the tag in `GenreStrip` from
`.pill` plus a × button; it is not `ChoiceStrip`'s choice pill (that one means "pick me").

## 2. Restore a removed genre

**Task.** Undo a removal, possibly much later or after removing it in Live.
**Pattern:** undo, as a labelled action on the item ([NN/g confirmation
dialogs](https://www.nngroup.com/articles/confirmation-dialog/): "try your best to offer undo";
[GOV.UK summary list](https://design-system.service.gov.uk/components/summary-list/): a row action
whose visible word says what it does, with hidden text naming the row, "Change name").
**Fit.** Fits. **Candidates:** an undo toast lost (transient; a removal made in Live never had one);
the unfilled pill that restores on click (built) lost: an action labelled only by the thing it acts
on is the "tag with several functions" Carbon warns against, and Bamo found it by trying.
**Built in / ours.** Native button. Ours: the word *Restore* visible, `aria-label="Restore Pop"`.
**Must set.** A quiet line under the tags, `Removed: Pop · Restore`, shown without opening anything
(one line; two or more removed wrap). It restores through `GenreStore.Restore`, never replacing.
**Cost.** One round-trip. **Places.** Song page and Tracks row only; no read-only form.
**Reuse.** `.outline` small or a text button, Design's call.

## 3. Add a genre

**Task.** Put a genre on the song: one of Ableton's 29, or his own name. Typing is faster than
scanning 29 pills, and the input already exists.
**Pattern:** editable combobox with list autocomplete ([APG
Combobox](https://www.w3.org/WAI/ARIA/apg/patterns/combobox/): "the popup shows suggestions that
complete or relate to the typed text", the typed text stays the value unless a suggestion is
picked; [component.gallery Combobox](https://component.gallery/components/combobox/), aka
autocomplete, autosuggest, 35 systems).
**Fit.** Free text that should usually match a known list: fits, and APG allows "any arbitrary
value", which his own names need. **Candidates:** the 29 pills behind Change (built) lost: 230px of
pills for a one-word answer, and a mode that hides the value. A native `<select>` lost: it cannot
take his own names, and GOV.UK calls select a "last resort" (it would also need a second control for
own names). `<datalist>` lost narrowly: zero JS and no per-keystroke round-trip, but [MDN](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/datalist)
says its options cannot be styled, don't scale with zoom, and some screen readers don't announce the
popup; we need the 29 and his own names told apart in the list.
**Built in / ours.** Ours, all of it: `role="combobox"`, `aria-expanded`, `aria-controls` the
listbox, `aria-activedescendant` for the highlighted option, Up/Down (built), Enter accepts (built),
Escape closes (add). Suggestions: the 29 and his own names in use elsewhere, filtered by what is
typed, his own marked as his.
**Must set.** Label `Add a genre` (visible or `aria-label`), the refusal line as built, `hip hop`
picks `Hip Hop` (built), what adding one of the 29 does to crateside's genres (see *Decisions*),
disabled while saving.
**Cost.** `@oninput` is one SignalR round-trip per keystroke today. Acceptable: one instance per
page, local server. Switch to `@onchange` plus a client filter only if typing lags.
**Places.** Song page and Tracks row (one instance each). Later: the Dashboard's unmapped source
labels, if mapping a label to one of the 29 gets a control, is the same combobox restricted to the
29 (select-only).
**Reuse.** `GenreStrip`'s own-genre input and suggestion list are already most of this; add the ARIA
and the 29.

## 4. No genre, and why

**Task.** Read that there is none and why. **Pattern:** empty state as a quiet value with its reason
([GOV.UK summary list](https://design-system.service.gov.uk/components/summary-list/): a row with
missing information shows what to do in the value column; [GOV.UK Details](https://design-system.service.gov.uk/components/details/)
for what only some need). **Fit.** Fits. **Must set.** The reason wraps (`none of the 29 fits
Films/Games, …` was cut off); it is text, not a `<summary>`, so no chevron can strand on its own
line. The add input (3) sits under it, so no Change is needed to fix it. `Not looked up yet`: no
input, no fold, as built. **Cost.** None. **Places.** Song page, Tracks row; the Tracks column stays
empty. **Reuse.** `ChoiceStrip` `EmptyText`.

## 5. Styles

**Task.** See what the sources called the song, as the reason to correct its genre (Huey's
`doom metal`). **Pattern:** read-only text; a disclosure only for overflow ([GOV.UK
Details](https://design-system.service.gov.uk/components/details/): only for "information that only
some users will need"; [APG Disclosure](https://www.w3.org/WAI/ARIA/apg/patterns/disclosure/):
button, `aria-expanded`, Enter/Space, all of which native `<details>` gives).
**Fit.** The first labels are what he corrects from, so they show: one quiet line `styles: crunk,
dirty south, doom metal, hip hop`, and `+3 more` as a `<details>` only when there are more.
**Candidates:** the whole origin line as the fold's summary (built) lost: the origin line became a
control and the chevron wrapped alone. **Must set.** Never pills (brief 29, still right).
**Cost.** None. **Places.** Song page, Tracks row. **Reuse.** native `<details>`.

## 6. Familiarity

**Task.** Pick one of three ordered levels, with the evidence beside it.
**Pattern:** segmented control built as a toggle-button group ([component.gallery Segmented
control](https://component.gallery/components/segmented-control/): "a hybrid somewhere between a
button group, radio buttons, and tabs", aka toggle button group, 28 systems; [APG
Button](https://www.w3.org/WAI/ARIA/apg/patterns/button/), toggle button with `aria-pressed`; [GOV.UK
Radios](https://design-system.service.gov.uk/components/radios/) for the one-of-several rule).
**Fit.** One of a few short options, always visible: fits. Carbon's *content switcher* (its
segmented control) is for switching views, and "should not be used as a binary input control"
([Carbon](https://carbondesignsystem.com/components/content-switcher/usage/)), so Carbon's own
version is the wrong source for a value; the toggle-button group is the version that sets a value.
**Candidates:** native radios (`<input type=radio>` in a `<fieldset>`) lost on one point: per [APG
Radio Group](https://www.w3.org/WAI/ARIA/apg/patterns/radio/), arrow keys move *and check*, and
here every check is saved at once and logged in Activity, so arrowing from Obscure to Mainstream
would write Niche on the way. Toggle buttons commit only on Enter, Space or a click; each is a Tab
stop, which is cheap for three. A `<select>` lost: hides the options. A toggle switch lost: not an
on/off state ([open-ui switch](https://open-ui.org/components/switch.explainer/), [NN/g
toggles](https://www.nngroup.com/articles/toggle-switch-guidelines/)).
**Built in / ours.** Native buttons: focus ring, Enter/Space. Ours: `aria-pressed` on the chosen
one (built), a group with an accessible name (`role="group"` + `aria-labelledby` the `FAMILIARITY`
label), labels that never change with state (APG).
**Must set.**
- Order low to high: Obscure · Niche · Mainstream (#251's direction; today's strip is Mainstream
  first).
- The value is the pressed segment, always shown; there is no Change.
- **The numbers' value marked on its segment** (a small caption `numbers` under it, or a dot), so
  `By the numbers · 0 of 2` can go. When his call differs, his segment is pressed and the numbers'
  segment still carries the mark; the origin line says `your call`.
- Clicking the pressed segment does nothing (it stays pressed). Today it closes the strip, which
  read as success.
- Reset to the numbers: control 10.
- `No familiarity · you removed it` (Live): no segment pressed, the mark still shown.
- `Not looked up yet`: no segments, as built. Disabled while saving.
**Cost.** One round-trip per pick, one fewer than today (no open-strip click). No JS.
**Places.**

| place | now or later | adapts how |
|---|---|---|
| song page rail (304px) | now | three segments need ~220px: put them on their own line under the label, full width |
| Tracks open row (326px) | now | same; one instance |
| a Tracks familiarity filter or column | plausible later | read-only word in a cell; a filter is filter pills, not this control |

**Reuse.** `ChoiceStrip`'s `.choice` buttons with `aria-pressed` are this pattern already; drop its
Change/Close mode (control 7) and add the group name and the numbers' mark.

## 7. Change / Close (retired)

**Task.** None of its own: it existed to make room for 29 pills. With the add combobox (3) and
inline segments (6, 9), nothing needs a mode. **Pattern:** none; GOV.UK's summary-list *Change*
returns the user to the question, a separate form, which this is not.
**Why it goes.** It hid the value and the evidence while choosing (NN/g [progressive
disclosure](https://www.nngroup.com/articles/progressive-disclosure/): deferring is "problematic
when the steps are interdependent and users must alternate between them"), and its pills closed on
any click. **Cost.** Removes `TagChanges` and a round-trip per edit. **Reuse.** `TagChanges` and
its tests go.

## 8. The numbers

**Task.** Read why the value is what it is, while choosing. **Pattern:** summary list, key and
value ([GOV.UK summary list](https://design-system.service.gov.uk/components/summary-list/): "a list
of key facts"; [MDN `<dl>`](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/dl)
as its element). **Fit.** Two keyed facts: fits; not a table (two rows).
**Must set.** Each row: `ListenBrainz listeners` · `24,567` · `needs 3,500 · counts` (or `below`,
`no match`); `Wikipedia views a year` · `117,469` · `needs 20,000 · counts` (or `no article`).
The result is said in words. The filled/empty squares go: they read as checkboxes, and a thing that
looks like a control must be one ([NN/g](https://www.nngroup.com/articles/toggle-switch-guidelines/):
controls that look alike but behave differently make people "slow down"). Always visible, not in a
fold (GOV.UK Details: not for what most users need; it is needed at every pick).
**Cost.** None; two lines more height in the one open row. **Places.** Song page, Tracks row.
**Reuse.** `FamiliarityStrip`'s `.nums` grid, minus the squares.

## 9. Lead/Sparse per vocal stem

**Task.** Per stem, one of two, or no answer. **Pattern:** the same segmented control as 6, one
group per stem ([GOV.UK Radios](https://design-system.service.gov.uk/components/radios/): side by
side only when "the question only has two options" and "both options are short", which holds;
[APG Button](https://www.w3.org/WAI/ARIA/apg/patterns/button/)).
**Fit.** Fits. **Candidates:** a single *Lead* checkbox lost: unchecked would mean Sparse, but no
answer is a third state (`Not measured`). A switch lost: Lead/Sparse is not on/off. Native radios
lost for the reason in 6.
**Must set.** Group named `Vocal, Full` (the two-line label as built). `Not measured`: no segment
pressed, the words beside; no **Set** button (it only opened the strip). Answered: pressed segment,
origin line. Reset: control 10. When #195 lands, the measured value gets the same mark as
familiarity's numbers.
**Cost.** One round-trip per pick; one group per vocal stem (one to three). **Places.** Song page,
Tracks row. **Reuse.** The control from 6.

## 10. Back to crateside's value

**Task.** Withdraw his answer. A toggle-button group, like a radio group, has no way to unpress
(APG Radio: nothing returns a group to empty), so it needs its own action. **Pattern:** a reset
action, text button ([GOV.UK summary list](https://design-system.service.gov.uk/components/summary-list/)
row action; [NN/g](https://www.nngroup.com/articles/confirmation-dialog/): reversible, no confirm).
**Must set.** Shown only when his answer stands. Words: `Use the numbers` for familiarity,
`Clear` for a vocal until #195 (then `Use the measurement`). **Cost.** One round-trip.
**Reuse.** `ChoiceStrip` `CanClear` / `OnClear`.

## Decisions

Bamo took all three as recommended on 2026-12-05.

1. **Adding one of the 29 puts it beside crateside's genres, and the newest pick teaches the artist
   learner** (ADR 0033). Before, a pick of the 29 replaced crateside's genres and his previous pick
   (`GenreStore.Choose`, brief 29 section 2); with Remove visible, replacing is Remove then Add, and
   an add that silently removes others is the kind of surprise #251 is about. Now `Choose` adds,
   keeps his earlier picks and a genre learned from the artist, and `GenreRecord.Teaches` (his newest
   pick of the 29 still on the song) is what the learner reads. A genre added in Live goes beside the
   others the same way.
2. **Change and Close go, and the one-strip rule with them** (brief 29 decision for the build 5):
   every control is shown in place. `TagChanges` is gone.
3. **Familiarity reads Obscure · Niche · Mainstream** (#251).

## Hand to Design

Design lays out and styles these; it may push back on a pattern with a reason.
- **Genres:** removable tags, × named `Remove {genre}`; origin line as built; `Removed: Pop ·
  Restore` as a visible line.
- **Add a genre:** one combobox input with the 29 and his own names, his marked; refusal line.
- **No genre:** quiet value and its full reason, wrapping; the add input under it.
- **Styles:** one quiet line, `+N more` disclosure only past it; never pills.
- **Familiarity:** segmented toggle buttons Obscure · Niche · Mainstream on their own line; the
  numbers' value marked on its segment; the two numbers always shown as key-value rows with the
  result in words, no squares; `Use the numbers` when his call stands.
- **Vocal:** the same segmented control, Lead · Sparse, per stem; none pressed for `Not measured`;
  `Clear` when answered.
- **No Change, no Close**, at both widths (304 and 326px).

## Notes on the skill (first run)

- The checklist had no item for **when a control commits**. Here every pick saves at once and is
  logged, which is what rules out native radios (arrow keys check as they move). Added to the
  skill's "must set" item.
- The inventory missed **read-only things that look interactive** (the squares) until the
  complaints were mapped one by one. The skill now names them in step 1 and asks for a
  *Complaints answered* table when the input is a rework.
- Polaris's component pages redirect off polaris.shopify.com, so Polaris was not read this run;
  `sources.md` already says to search shopify.dev.
