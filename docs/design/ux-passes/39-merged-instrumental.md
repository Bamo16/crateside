# UX pass 39: the merged instrumental's review panel

Input: issue [#39](https://github.com/Bamo16/crateside/issues/39) (its build-plan comment of
2026-12-08) and [ADR 0125](../../adr/0125-a-merged-instrumental-takes-the-source-where-the-vocal-is-silent.md),
*Shape*. Sources fetched 2026-12-08. Code read: `Song.razor`, `StemList.razor`, `SourceForms.razor`,
`ChoiceStrip.razor`, `Player.razor`, `wwwroot/playback/audio.js` (`selectFile`).

## Controls

| # | control | task | pattern | reuse |
|---|---|---|---|---|
| 1 | *Merge instrumental* opener | an action that reveals a panel | disclosure (button with `aria-expanded`) | the sample list's dashed `.opener compact` |
| 2 | The plan's outcome (nothing to merge / restore, does not line up) | read-only status | status text in the panel, Close only | `.add-note`, `.bad` |
| 3 | The flagged stretches | read-only evidence, one row per item | small table, actions inline per row | `.stem` row grid vocabulary |
| 4 | *Merge here* · *What the source adds* | an action: play a span | plain buttons (`.outline small`) that drive the existing player | `playback.js` `selectFile(id, { at, play })` |
| 5 | Source · Instrumental per flag | one of two, no default | segmented control: toggle buttons with `aria-pressed` in a named group, none pressed at first | `ChoiceStrip` |
| 6 | *Write the merge* | an action, commits once | primary button, inactive until every flag is chosen, the count beside it saying why | `.primary`, `.actions` |
| 7 (implicit) | Replace confirm | a destructive step | inline confirm under the button, `.danger` final button | Remove's confirm in the side stack |
| 8 (implicit) | Close / Cancel | hide the panel, discard choices | `.outline` button; the opener toggles too | `SourceForms` Cancel |
| 9 (implicit) | Planning, writing, failed | status while the machine works | teal text while working, red line on failure | DESIGN.md *Color means state* |

## 1. *Merge instrumental* opener

**Task.** An action the person takes rarely, on a few tracks, that reveals a review panel.
**Pattern:** disclosure ([APG disclosure](https://www.w3.org/WAI/ARIA/apg/patterns/disclosure/),
[NN/g progressive disclosure](https://www.nngroup.com/articles/progressive-disclosure/)).
**Fit.** NN/g: show the core options first and defer what most people rarely need behind "a clearly
labeled control". A merge is wanted on about half of tracks, once each. **Candidates:** a dialog lost
(the panel plays audio on the page's player, which a modal would cover); a side-stack action lost
(the rail is 19rem, too narrow for a row per flag with two play buttons and a choice).
**Built in / ours.** A `<button>` gives Enter and Space; we set `aria-expanded`. Opening plans at
once (one round trip, seconds of CPU).
**Must set.** Shown only when the track has its source on disk, a `Vocal - Full` and an
`Instrumental - Full` from the same upload; hidden while *Change what is cut* is open. Label
*Merge instrumental*, hint `the source where the vocal is silent · CPU, seconds`. Open, it reads
*Merging the instrumental →* (amber, the user's turn) like *Adding a source →*. A second click closes.
**Cost.** None until clicked.
**Places.** | Track details, under the sample list | now | full width of the main column |
| Tracks row | not offered | the row's side is 340px; the opener stays on Track details |
**Reuse.** `.opener compact` from `StemList.razor.css`.

## 2. The plan's outcome

**Task.** Read-only status. **Pattern:** status text (GOV.UK's plain message over an error page;
[GOV.UK radios](https://design-system.service.gov.uk/components/radios/) for the "nothing to choose"
case reads the same way). Three sentences, each with what it means:
- *Nothing to merge*: "The vocal is never silent for 2 s or more, so the merge would be the instrumental."
- *Nothing to restore*: "In every vocal-silent stretch the instrumental already holds what the source does, so the merge would change nothing audible."
- *Does not line up*: red, "No vocal-silent stretch of the source matches the instrumental: the source on disk is not the one the stems were cut from."
**Must set.** Only Close. No Write.

## 3. The flagged stretches

**Task.** Read each flag and act on it. **Pattern:** a small data table with inline row actions
([Carbon data table](https://carbondesignsystem.com/components/data-table/usage/): with fewer than
three actions, keep them inline, which "makes available actions visible at a glance").
**Fit.** A handful of rows (seven flags across four tracks in the listening set). **Candidates:** a
summary list lost because each row carries three controls.
**Must set.** Columns: *Where* (mono `0:00.1–0:15.9`, then `bars 1–6` when the instrumental is
warped), *Worst* (mono `−2.5 dB`, the residual's worst second under the source), *Listen*, *Keep*.
Above the table one line: the gain (`source lowered by 3.51 dB`), the stretch count and how many
unflagged stretches take the source without asking.

## 4. *Merge here* · *What the source adds*

**Task.** Play a span. **Pattern:** button ([APG button](https://www.w3.org/WAI/ARIA/apg/patterns/button/),
[GOV.UK button](https://design-system.service.gov.uk/components/button/)). Not toggle buttons: a
second click plays again from the start; pausing is the player's.
**Built in / ours.** The preview files (the merge with every flag on source; the residual, each
flagged stretch set to peak at −6 dBFS, silence elsewhere) are added to the player's picker while
the panel is open, and the button calls `selectFile(id, { at: start − 2 s, play: true })`, so the
player's position, waveform and Space work as for any file.
**Must set.** Disabled while the previews are written (teal *preparing previews…*).

## 5. Source · Instrumental

**Task.** One of two, and the person must choose. **Pattern:** segmented control of toggle buttons
(`aria-pressed`, [APG button](https://www.w3.org/WAI/ARIA/apg/patterns/button/)) acting as a radio
group with no default ([GOV.UK radios](https://design-system.service.gov.uk/components/radios/):
avoid preselecting, people "may miss a question"; [APG radio](https://www.w3.org/WAI/ARIA/apg/patterns/radio/)).
**Fit.** Exactly the Vocal tag line's case (Lead · Sparse, none pressed until answered).
**Candidates:** native radios lost only on consistency: the page already answers "one of two, none
yet" with `ChoiceStrip`. A checkbox lost: it has a default by nature.
**Must set.** Group name `Keep for 0:00.1–0:15.9`. None pressed at first. A click commits the
choice to the panel's state only (nothing on disk). Clicking the pressed segment does nothing; a
choice is changed by pressing the other. Disabled while writing.

## 6. *Write the merge*

**Task.** Commit. **Pattern:** primary button. GOV.UK warns that disabled buttons "can confuse some
users"; the plan prescribes one, so the reason is always beside it: `choose 2 more` in
`--text-50`, then `all chosen`. Active on the click that makes the last choice.
**Must set.** Label *Write the merge*; *Writing…* (teal) while it runs; on success the panel closes
to one line: `Written: … (Instrumental - Merged).flac · warp copied from Instrumental - Full`, or
`· waits in Staging for a warp`.

## 7. Replace confirm

**Pattern:** a confirmation step ([NN/g confirmation dialog](https://www.nngroup.com/articles/confirmation-dialog/):
be specific, label the button with its outcome; GOV.UK button: warning button only for the final
step). **Must set.** When a merged file is there, the button reads *Replace the merge…*; the
confirm opens under it: "The current (Instrumental - Merged) goes to the Recycle Bin." with
*Replace it* (`.danger`) and *Keep it* (`.outline`).

## Decisions for Bamo

None that change ADR 0125. The disabled Write button is kept as the plan says, with the count beside
it as the reason.

## Hand to Design

- Opener: disclosure, dashed compact opener under the sample list; amber while open.
- Flags: table with inline Listen buttons and a `ChoiceStrip` per row, none pressed.
- Write: primary, inactive until all chosen, reason beside it; replace goes through an inline
  `.danger` confirm.
