# UX pass 36: require Premium audio

Input: [brief 36](../briefs/36-require-premium-audio.md),
[#272](https://github.com/Bamo16/crateside/issues/272), ADR 0128, and the pages as built (`BareLayout`,
`Settings`, `TrackFindings`, `StemList`, the add forms). Sources fetched 2026-12-29. Made with the
`ux-pass` skill.

## Controls

| # | control | task | pattern | reuse |
|---|---|---|---|---|
| 1 | the pause banner | read-only state on every page | page-level banner | new, in the layouts |
| 2 | *Check now* | an action | refresh button after "checked … ago" | `RefreshButton` |
| 3 | *I don't have Premium* | change a setting from the notice | button | `.outline` |
| 4 | Premium / Non-premium | one of two, saved | radio group drawn as chips | `.pill` pair |
| 5 | *Get premium audio*, one track | a costly action | button, then an inline confirm | the confirm block |
| 6 | *Get premium audio*, all | count, confirm, run | the same, in a Settings row | *Download the missing ones* |
| 7 | progress | watch a long job | determinate progress with a count, *Stop* | `Downloaded N of M…` |
| 8 | skipped tracks | read a list, retry some | list with a reason per item | failure lines |
| 9 | parked upload, *Use it anyway* | decide about one track | finding with one action | `TrackFindings` |
| 10 | below-premium mark | read-only status | tag | the `not premium` pill |

## 1. The pause banner

**Task.** Learn, wherever one is, that downloads are stopped and why.
**Pattern:** page-level banner
([GOV.UK Notification banner](https://design-system.service.gov.uk/components/notification-banner/),
[Primer Banner](https://primer.style/product/components/banner/)).
**Fit.** GOV.UK: for information the user needs that is not about the task on the page, with a service-wide
problem as its example; before the page's heading; never more than one. That is this case. Its advice to use
banners sparingly holds: it exists only while paused. Primer gives a banner a primary and a secondary action.
**Candidates:** a toast lost: the state persists. A modal lost: the rest of the app works, and a dialog would
stop it. [Carbon's inline notification](https://carbondesignsystem.com/components/notification/usage/) lost:
it is for one item or flow, not every page. A badge in the header's brand row lost: easy to miss, and there
is no room for the reason. [GOV.UK Warning text](https://design-system.service.gov.uk/components/warning-text/)
lost: it warns of consequences such as legal ones.
**Built in / ours.** A `region` labelled by its heading (GOV.UK). Ours: `role="status"` on the message so a
change of reason or a resume is announced; not `role="alert"`, which
[APG](https://www.w3.org/WAI/ARIA/apg/patterns/alert/) says is not reliably read when present at load and
must not take focus.
**Must set.** Heading: that YouTube downloads are paused. One sentence for the reason and one for the fix,
from the brief's table. `N downloads waiting`. `checked 3:42 PM` with 2. Then 3. **No close ×**: only a good
check or Non-premium removes it (Carbon: leave it out when the user must act). Amber; the words carry it.
On *Premium* it goes; a short `status` line saying downloads resumed is enough.
**Cost.** One shared state the layout listens to; no JS.
**Places.** | place | now or later | adapts how |
|---|---|---|
| all five pages | now | same text; one line where width allows |
| Track details (*Pin*) | now | scrolls away with the page: the player's pinned offset is fixed, so the banner is not sticky |
| Tracks (*Shade*) | now | the same, under the header's sticky part, not inside it |
| narrow windows | now | stacks, actions under the text |
**Reuse.** `BareLayout` and `MainLayout` render only the body, so this is one new component placed in both,
or under `PageHeader`. Design says which side of the header.

## 2. *Check now*

**Task.** Re-test the session after fixing it.
**Pattern:** refresh button ([GOV.UK Button](https://design-system.service.gov.uk/components/button/),
[APG Button](https://www.w3.org/WAI/ARIA/apg/patterns/button/)).
**Fit.** `DESIGN.md` (*Shared controls*) already settles it: every "check now" is `RefreshButton`, after the
"checked … ago" text, never a text link. **Candidates:** a labelled `.outline` button lost to that rule.
**Built in / ours.** Native button; accessible name `Check now` (its title).
**Must set.** Teal and spinning while it runs (about 10 s); not pressable meanwhile; the time and the reason
update; if the answer is the same the time still moves, which is the only sign the check happened.
**Cost.** One `stemforge-cli session`. **Places.** The banner. **Reuse.** `RefreshButton`.

## 3. *I don't have Premium*

**Task.** Say the requirement does not apply.
**Pattern:** button ([GOV.UK Button](https://design-system.service.gov.uk/components/button/)), secondary.
**Fit.** It saves a setting and ends the pause. It is reversible, so
[NN/g](https://www.nngroup.com/articles/confirmation-dialog/) says to prefer undo over a confirmation.
**Candidates:** a link to Settings lost: two steps for the person it is meant for. A checkbox lost: nothing
else in the banner is a form.
**Must set.** Commits on click; disabled while saving; a line under it or the banner's last words say what
it does: `Downloads take the best audio on offer. Change this in Settings.` Secondary weight, so it is not
pressed by someone who does have Premium and only needs to sign in.
**Cost.** One write. **Places.** The banner. **Reuse.** `.outline`.

## 4. Premium / Non-premium

**Task.** One of two, standing.
**Pattern:** radio group ([GOV.UK Radios](https://design-system.service.gov.uk/components/radios/),
[APG Radio Group](https://www.w3.org/WAI/ARIA/apg/patterns/radio/)), drawn as the page's chips.
**Fit.** Two named options, exactly one chosen. **Candidates:** an *On / Off* switch for "require Premium"
lost: the decision names two modes. A select lost: two options.
**Built in / ours.** The Settings `.pill` pairs are plain buttons today: they give focus and Enter, not
radio semantics or arrow keys. Ours at least `aria-pressed` or a `radiogroup` with a label. APG moves the
choice with the arrows; this one saves on each pick, which is harmless here as nothing starts from it.
**Must set.** Labels `Premium`, `Non-premium`; Premium chosen by default; saves on click like the rest of the
page; gist: what each does with an upload that has no Premium; status under it while paused (the banner's
reason). Choosing Premium shows the row of 6 with its count.
**Cost.** One write. **Places.** Settings; the banner sets it through 3. **Reuse.** `.pill.on.plain`.

## 5. *Get premium audio*, one track

**Task.** Replace one track's audio, at the price of a separation.
**Pattern:** action button, then an inline confirmation
([GOV.UK Button](https://design-system.service.gov.uk/components/button/),
[NN/g Confirmation dialogs](https://www.nngroup.com/articles/confirmation-dialog/)).
**Fit.** It spends GPU time and replaces files in the library, so confirming is warranted; NN/g: restate what
will happen and label the buttons with the outcome. **Candidates:** a modal dialog lost: the page confirms
inline everywhere else. One click with *Undo* lost: there is no undo but the Recycle Bin.
**Built in / ours.** Native buttons; ours: focus to the confirm block, and back on *Cancel*.
**Must set.** Offered only on a track below Premium. The confirm says: the GPU estimate; that the old files
go to the Recycle Bin; that names, tags, warps, clip starts and marks stay. Buttons `Get premium audio` and
`Cancel`. A track with no stems has no GPU line. While running, the button is gone and the track shows its
stage. A file open in Live: the reason and `Try again`.
**Cost.** One download and one separation. **Places.** | place | adapts how |
|---|---|
| song page, by the file list or the rail's track actions | full |
| Tracks row panel | the same component, narrower |
**Reuse.** The confirm block (`.confirm`, `.actions`).

## 6. *Get premium audio*, all

**Task.** See the size of the job, then start it.
**Pattern:** the same, as a Settings row
([GOV.UK Button](https://design-system.service.gov.uk/components/button/),
[NN/g](https://www.nngroup.com/articles/confirmation-dialog/)).
**Fit.** *Download the missing ones* is this shape already: count, confirm block, progress, failures.
**Candidates:** a checklist of tracks to tick lost: not asked for, and about 50 rows. A Tracks filter with a
bulk action lost: the issue puts it in Settings.
**Must set.** Row in *Source downloads*, drawn under Premium only. The count is cheap to know, so show it
without a *Count* press: `N tracks below premium · about X on the GPU`; at 0, `Every track is at premium.`
and no button. Confirm block repeats both numbers. While running, the row shows 7.
**Cost.** A read over the rows. **Places.** Settings. **Reuse.** The row.

## 7. Progress

**Task.** Know how far a job of hours has got, and stop it.
**Pattern:** determinate progress
([MDN progress](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/progress),
[Carbon Progress bar](https://carbondesignsystem.com/components/progress-bar/usage/)) with a count.
**Fit.** Carbon: determinate when measured against a known goal, with `42/256` helper text. The page's own
`Downloaded 3 of 12…` is the count form, and is enough with or without a bar. **Candidates:** a spinner lost:
no sense of hours. A step indicator lost: the steps are the system's.
**Built in / ours.** `<progress value max>` with a label. **Must set.** `3 of 12 done`, the label steady; the
current track and its stage (each track's own row shows it too); *Stop*: what has started finishes, the rest
stays below premium and is counted again. Survives leaving the page. While paused: `waiting on the session`;
while separation is paused: says so.
**Cost.** None new. **Places.** The Settings row; each track's stage strip. **Reuse.** `_filling` row.

## 8. Skipped tracks

**Task.** See what did not happen and retry what can be.
**Pattern:** list with a reason per item
([GOV.UK Details](https://design-system.service.gov.uk/components/details/) if long;
[Carbon Progress bar](https://carbondesignsystem.com/components/progress-bar/usage/) asks an error to say
what went wrong beside it).
**Fit.** A few items, different reasons. **Candidates:** a toast lost: gone before read. A count alone lost:
the user cannot close the right set in Live.
**Must set.** Track name linked to its page, the reason, and `Try again` only where it helps (open in Live);
`no premium upload` reads as final; a session skip is not listed per track, the banner says it. Stays until
the next run.
**Cost.** None. **Places.** The Settings row; one line on the track. **Reuse.** The `status problem` lines.

## 9. Parked upload with no Premium

**Task.** Decide: accept the ordinary audio, or find a better upload.
**Pattern:** the existing finding with one button
([GOV.UK Button](https://design-system.service.gov.uk/components/button/),
[Carbon actionable notification](https://carbondesignsystem.com/components/notification/usage/): one action).
**Fit.** Built and understood. **Candidates:** nothing new.
**Must set.** Says that nothing was downloaded; *Use it anyway* commits on click, disabled while saving, and
the track then reads queued for download. No confirmation: *Swap source* and *Get premium audio* are the way
back. Under Non-premium no track is parked this way.
**Cost.** One write. **Places.** Song page and Tracks row. **Reuse.** `TrackFindings`.

## 10. Below-premium mark

**Task.** Tell which files are below Premium.
**Pattern:** tag ([GOV.UK Tag](https://design-system.service.gov.uk/components/tag/),
[Carbon Tag](https://carbondesignsystem.com/components/tag/usage/), read-only).
**Fit.** A status, not a control. **Candidates:** an icon alone lost: needs its meaning learned.
**Must set.** `below premium`, one wording for both causes; hover or line says the format and kbps where
known, and never blames the upload unless that is known. Hidden under Non-premium. Not a button: the action
is 5. The pill is amber today, which means "your turn"; whether that still holds for a file the user may
leave as it is, is Design's call.
**Cost.** None. **Places.** The sample list (both mounts). A Tracks filter is not asked for.
**Reuse.** `.premium-badge`.

## Decisions for the maintainer

- **A count without a *Count* press** in the Settings row, unlike its neighbour: it only reads what is
  already loaded. Recommendation: yes.
- **The banner is not sticky.** On a long Tracks page it scrolls away. Recommendation: accept; the waiting
  rows still say why.
- **No first-run exception.** Someone with no cookie source meets the banner at the first download, by the
  settled default. Recommendation: keep, and let the `NoCookieSource` words mention *I don't have Premium*.

## Hand to Design

- **Banner:** page-level, on all pages, heading, reason, fix, waiting count, `checked … ↻`, *I don't have
  Premium*; no ×, not sticky.
- **Setting:** two chips, saves on click.
- **One track:** button, inline confirm with estimate and what is kept.
- **All:** a Settings row: count and estimate, confirm, count of done, *Stop*, skipped list.
- **Parked:** today's finding, saying nothing was downloaded.
- **Mark:** read-only `below premium`. Push back with a reason.
