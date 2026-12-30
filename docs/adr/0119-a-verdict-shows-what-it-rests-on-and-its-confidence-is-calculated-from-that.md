# 0119 — A verdict shows what it rests on, and its confidence is calculated from that

- Status: Accepted; amended by [ADR 0127](0127-a-call-of-the-users-opens-the-gate-and-says-how-sure-they-are.md) on
  2026-12-15: row 1 is a sure call only, a not-sure call is graded by the rows below it, and a call of the
  user's opens the tag gate whatever its confidence; amended 2026-12-28: the switch-over no longer waits
  on a review list (see the end)
- Date: 2026-12-04
- For [#214](https://github.com/Bamo16/crateside/issues/214) (a verdict shows what it rests on, and its
  confidence is calculated from that). Design: `docs/design/briefs/31-verdict-basis.md`, whose three calls
  the maintainer settled on 2026-12-03. Amends
  [ADR 0069](0069-a-verdict-is-checked-against-its-evidence-before-it-is-recorded.md) (the HIGH check goes),
  [ADR 0076](0076-crateside-rules-first-and-the-person-is-the-judge-of-the-rest.md) (one confidence for the
  rules, the judge and the person) and
  [ADR 0095](0095-a-second-key-centre-counts-only-when-something-independent-of-the-judge-places-it.md)
  (the "leans on a hypothesis" cap goes).

## Context

HIGH, MEDIUM and LOW meant three things: the rules' HIGH was a recipe from evidence, the judge's was its
own reasoning held to a check, the person's was a decree. The judge wrote its own grade and ADR 0069 and
ADR 0095 added caps after the fact to hold it to the evidence. keydetect-harness already ranks pages
(gold, silver, bronze) and computes a confidence from them. **Measured** on a copy of the ledger of
2026-11-23, 696 latest verdicts: the calculation below changes the level of 207, and 113 fall below the tag
line, 102 of them with no page recorded at all.

## Decision

**Every verdict has a basis**, derived when the verdict is read from what the ledger holds, never stored (as
`Section.Support` is, ADR 0095). A rule change re-grades every old verdict with no re-judge.

- **Readings**: each of keydetect, madmom and Essentia *agrees*, *dissents* (with its key and confidence) or
  is *unread*. A missing reading is never a dissent. A **confident dissent** is madmom at 0.80 or more.
- **Pages**: each human page that states a key, ranked by keydetect-harness's tiers and compared to the
  verdict's key (collapsed to major or minor). A page that states the key for one section and another key
  for another agrees. Pages come from the run's sources, its kept lookups, the pages a later lookup found
  (`RefreshedPages`) and the person's counted and added pages, less what the person rejected or removed
  (ADR 0078, 0081).
- **The person**: *your call* (`DecidedBy = Person`), and *your ear*, shown. The ear counts nothing at `Hint`
  and as a silver page at `HumanSource`, and as bronze in the corpus confidence.
- **The judge's part**, named only where the judge did something the evidence could not: *over a dissent*
  (fewer than two detectors name its key, a confident madmom dissent stands against it, or a counted page
  states another key), or *placed a second centre* that a human source, a window the maintainer gave or a key
  lift confirmed (ADR 0095, 0100).

**Page tiers**, from what crateside stores:

| page | tier |
|---|---|
| Hooktheory, 3 or more contributors | gold |
| Hooktheory, 1–2 contributors, or contributors not stored | silver |
| Musicnotes, Original Published Key (authoritative) | gold |
| Musicnotes arrangement (corroborating) | bronze |
| Ultimate Guitar | bronze |
| other authoritative | silver |
| other corroborating | bronze |
| algorithmic sites, chord recognizers | not a page |

Only gold and silver pages count; bronze pages are shown as "shown, not counted". A Hooktheory page's
contributors are read from its TheoryTab, or from `PageContributors`, where a one-off fetch keeps each
cited page's count once (a run is never rewritten).

**The calculation.** The first row that matches gives the confidence. A page is a gold or silver page.

| # | basis | confidence |
|---|---|---|
| 1 | your call | HIGH |
| 2 | two gold pages agree, none states another key | HIGH |
| 3 | a page agrees, none states another key, two or three detectors agree | HIGH |
| 4 | a page agrees, none states another key, one detector agrees | MEDIUM |
| 5 | one gold page or two silver agree, none states another key, no detector | MEDIUM |
| 6 | one silver page agrees, no detector | LOW |
| 7 | a page states another key; two detectors agree, or more gold pages agree than dissent | MEDIUM |
| 8 | a page states another key, otherwise | LOW |
| 9 | no page; all three detectors | MEDIUM |
| 10 | no page; keydetect and one backer, no confident madmom dissent, keydetect's `r` 0.80 or more | MEDIUM |
| 11 | no page; keydetect and one backer, and madmom dissents at 0.80 or more or keydetect's `r` is below 0.80 | LOW |
| 12 | no page; madmom and Essentia against keydetect | LOW |
| 13 | no page; one detector or none | LOW |
| — | the run withheld | WITHHELD, an outcome, not a confidence |

Row 11's second condition is the maintainer's call 3: **measured** 2026-12-03 on the 244 tracks with a
trusted key, keydetect and one backer below `r` 0.80 with no page were right 17 of 27 (63%), against 16 of 21
at 0.80 or more; the earlier 93.3% was agreement with a judge that saw the same detectors. A second centre
never changes the confidence. The rules' own thresholds for ruling without a judge are about who decides,
not about confidence, and stay as they are.

**What goes.** The judge's confidence field (the prompt asks for a key or WITHHELD, a verdict file may carry
no `confidence`, and `RunRecord.Confidence` is then stored as `Unknown`); the HIGH check of ADR 0069
(`MissingForHigh`) with its resume and cap; the cap of ADR 0095 for leaning on an unconfirmed section
(`LeansOnHypothesis`); the thin-page exemption of the judge's fixed rule 1 (a thin Hooktheory page is a
silver page and counts); and the person's HIGH *by decree*: it is row 1, owned, and the line shows when the
detectors dissent. The ledger's `Confidence` column keeps what the decider wrote and nothing acts on it; the
API carries it as `recordedConfidence`.

**Where it shows.** The song page's confidence tile becomes a basis tile (one of four words and one line:
"Hooktheory + 2 detectors; judge, over a madmom dissent (F major, 0.84)"), with the readings and pages folded
under it. Tracks shows the word in place of the grade: *page-backed*, *detectors only*, *over a dissent* or
*your call*. `/api/tracks/{id}` carries `basis`, `/api/tracks` carries `basisWord` and `basisLine`. The grade
stays where something acts on it: tag or park, the Key caveat Collection, research selection.

**The switch-over** (calls 1 to 3; superseded 2026-12-28, see the amendment at the end). Verdicts recorded before 2026-12-04 that were tagged and that the
calculation puts below the tag line **stay tagged until the maintainer has seen the review list**
(`basis-review-list.md` beside the ledger; `basis-review.json` beside it records that he did). Until then
their basis says so. A first start after this change (`BasisSwitchOverWorker`) reads the lookups made again
and those the working set kept into `RefreshedPages`, fetches each cited TheoryTab's contributors once, one
request every 1.2 seconds and stopping at the first refusal, and rewrites the list every ten minutes as the
evidence stage reads missing detectors. After the maintainer has seen the list the calculation acts on its
own. Nothing is re-judged.

## Consequences

- Confidence is a calculation, so a verdict's grade changes when its pages, readings or choices do, and the
  ledger store drops its read ledger when they change.
- Ledger migration `PageFacts` adds `PageContributors` and `RefreshedPages`.
- The thresholds in row 10 and 11 are small measurements (27 tracks); a better count is a reason to move them.
- keydetect-harness keeps its words; its `docs/adding-tracks.md` §1a may add that crateside's API carries each
  page's tier and the corpus confidence as leads. That is its maintainer's to add.
- **Amended 2026-12-06 (#253):** the song page's header no longer unfolds the readings. The basis line
  links down to the Evidence section (`#evidence`) and carries the readings as its hover text, one per
  line; the Evidence section lists the same readings under its heading. An unfold grew the header, whose
  tiles are sized from the cover.

## Amendment 2026-12-28: a tagged verdict stays tagged, and reads as not sure (#214)

The maintainer's decision. **A verdict that was already tagged, and that the calculation puts below the
tag line, stays tagged for good and reads as not sure.** It is never parked and its Key tag is never
removed because of the calculation. The review list (`basis-review-list.md`), its record of having been
seen (`basis-review.json`) and the hold that waited on them are gone; crateside reads and writes neither
file, and deletes neither.

**Already tagged, or new.** A verdict (one run) was already tagged when either holds:

1. it was recorded before 2026-12-04 with a recorded confidence of HIGH or MEDIUM, which tagged it then;
2. crateside has seen its key on one of its track's stems in Staging or the library, while the
   calculation cleared the tag line or the run's own recorded confidence was HIGH or MEDIUM (a verdict of
   the rules that a later rule change put below the line after it was tagged). This is kept in the ledger
   (`TaggedRuns`, by run) and never removed.

Both are facts about the past, so no later reading, page or rule change can park a verdict that is
tagged and out. Any other verdict is new: below the line it parks, as before. A re-judge is a new run and
a new verdict, whatever the run before it was. `VerdictBasisWorker` records the second fact at start,
after a file changes and every ten minutes, from the tags the stems carry, so it covers every way a key
was written. A verdict whose evidence moves it below the line before crateside has looked is new.

**What such a verdict is.** It stays the judge's or the rules': `DecidedBy` and the recorded confidence
are unchanged and it is not a call of the user's. It is shown as not sure (and, since 2026-12-29 below, is in *Key caveat*). Its grade stays the one it
was tagged under (the recorded HIGH or MEDIUM, MEDIUM where the judge wrote none), so the tag gate, the Key
caveat Collection and everything else that acts on a grade treat it as before. The basis word reads the
word it would have had plus `, not sure` (`detectors only, not sure`), the basis line starts `not sure, `,
the song page's confidence reads `not sure`, and `basis.keptTagged` says so in the API, where `basis.row`
is still the row that put it below the line.

**Amended 2026-12-29 (#270): a kept-tagged verdict is in *Key caveat*.** Whatever reads as not sure on
screen puts its stems in that Collection, a kept-tagged verdict included, so the page and Live cannot
disagree. Both ask `VerdictBasis.ReadsNotSure`, which covers this and a not-sure call of the user's
([ADR 0127](0127-a-call-of-the-users-opens-the-gate-and-says-how-sure-they-are.md)). Its grade, the tag
gate and the Key tag are still as above.

**Amended 2026-12-29 (#214): plainer words.** The basis word *over a dissent* is now **mixed evidence**,
and the lines it is read in say what each detector says instead of that it dissents (`madmom says E major
(0.91)`; `the judge chose this key over madmom's E major`). Every word has one explanation, shown with it
on Track details and the Tracks page. The calculation, the code's names and the API's fields are unchanged.
