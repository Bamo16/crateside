# 0076 - crateside rules on a key first, and the person is the judge of the rest

- Status: Accepted; amended by [ADR 0119](0119-a-verdict-shows-what-it-rests-on-and-its-confidence-is-calculated-from-that.md) on 2026-12-04: one calculated confidence for the rules, the judge and the person; and by
  [ADR 0127](0127-a-call-of-the-users-opens-the-gate-and-says-how-sure-they-are.md) on 2026-12-15: the person's call is
  HIGH only when the user is sure of it, and opens the tag gate whatever its confidence; and on 2026-12-16 (below): keydetect's
  trust in tier B is its two agreement counts, not `r`; and by
  [ADR 0134](0134-ultimate-guitar-is-not-read.md) on 2026-12-30: Ultimate Guitar is no longer looked up
- Date: 2026-11-03
- For [#164](https://github.com/Bamo16/crateside/issues/164). Amends
  [ADR 0055](0055-crateside-owns-the-key-judge-and-its-ledger.md) (the judge is no longer the only
  writer of verdicts) and [ADR 0069](0069-a-verdict-is-checked-against-its-evidence-before-it-is-recorded.md)
  (a rule's HIGH stands on a page, not a tonic check).

## Context

Judging is the only stage that needs an account, so a first-run user has no judge, and a judge that
is down (as one was for days from 2026-11-03) stops every new track at "waiting to be judged". #164
first asked for a `none` judge giving "the detectors' agreed key". The maintainer reframed it: the
person using crateside is the judge. crateside shows the evidence and rules on what it can rule on
confidently by itself, and the rest waits for the person.

**Measured** in [the note of 2026-11-03](../notes/2026-11-03-what-rules-can-rule-on-without-a-judge.md),
over the 582 HIGH and MEDIUM verdicts with readings from all three detectors on keydetect 1.3.0:

- the two tiers below rule on 60–67% of songs (60% on a fresh lookup of 120 songs, 67% with the
  pages the judge cited) and agree with the judge on 387 of 389 and 70 of 72;
- tier A agreed on all 185 of the HIGH verdicts it covered;
- on the 447 runs whose readings were taken after the verdict, so the judge never saw them, both
  tiers agreed on all 317;
- where no page exists, the judge's key was one of the three detector readings 116 times in 118.

## Decision

### Who decides

Every verdict records who decided it, in a new ledger column `DecidedBy`:

| value | who | shown as |
|---|---|---|
| `Judge` | an agent session (`claude -p`, on whatever endpoint) | judged |
| `Rules` | crateside's rules, below | ruled by crateside |
| `Person` | the person, on the song page | your call |

A migration sets `Judge` on every existing run, the imported keytag history included, since an
agent decided those too. The ledger's own copy before a migration (`before-<migration>.db`) is the
backup. No existing verdict is re-ruled or re-judged.

### The rules

`VerdictRules`, a pure function of a track's evidence and its looked-up pages, returns a ruling or
nothing. It reads keydetect, madmom and Essentia's whole-track keys, keydetect's `r`, and the keys
stated by the Hooktheory and Musicnotes pages `SourcePages` found. Ultimate Guitar is shown but
never counted: it moved songs from tier B to the person without catching a miss.

- **Tier A, recorded HIGH:** at least two of the three detectors name one key, and every key the
  Hooktheory and Musicnotes pages state is that key, at least one page stating it.
- **Tier B, recorded MEDIUM:** no Hooktheory or Musicnotes page states a key, and either all three
  detectors agree, or keydetect and one backer agree with `r` ≥ 0.80 (from 2026-12-16 the second
  way rests on keydetect's agreement counts instead, for evidence that has them: see the end).
- **Anything else, no ruling:** a page names another key, pages disagree with each other, or the
  detectors do not meet tier B.

Keys are compared collapsed to major or minor, as the ledger does (a page's `B dorian` is B minor).
A ruling records a center on the agreed key's tonic with mode Ionian or Aeolian, no sections, the
agreeing pages as sources (Hooktheory and Musicnotes' Original Published Key `Authoritative`, other
Musicnotes arrangements `Corroborating`), the readings that disagree as candidates, the evidence,
the lookups, and one plain reasoning line naming what agreed (`keydetect, madmom and Essentia name
D# minor; Hooktheory's page agrees.`). It has no tonic check.

ADR 0069's record-time check is for a judge's verdict file and does not run on a ruling: the
ruling's key comes from the evidence by construction, and its HIGH stands on two detectors and an
agreeing page in place of a tonic check, as measured.

A rule never records a second key centre, so sections stay the judge's or the person's, and
[#171](https://github.com/Bamo16/crateside/issues/171) (a second key centre needs independent
support) is untouched.

### The verdict stage, in order

For a new track or a Library backfill track, once its evidence is complete (ADR 0068):

1. **Look up the pages** (`SourcePages`, kept as `sources.json` in the working set as now). This
   moves out of the judge session's preparation and runs whatever judge is configured.
2. **Rules.** A ruling is recorded and the track goes on to separation like any judged track. No
   judge session runs, whatever judge is configured: the maintainer chose rules first always
   (2026-11-03), since they agreed with the judge on 97–99% of what they ruled on and spare about
   37k tokens a track. The rules run whether judging is paused, held by a refusing endpoint, or
   held by the quota guard: those hold only the judge. Each new track gets one try per start of
   crateside, so a track they leave open never keeps the next from its turn.
3. **The judge**, if one is configured, gets what the rules left.
4. **The person**, if there is no judge: the track's Verdict job records the new status
   `AwaitingPerson`. It is not a strike and not a hold. The selector skips it, separation goes on,
   and its stems park as "no key", as a WITHHELD verdict's do, until a key is decided.

A re-judge, judging from bars, and the re-judge queue always go to the judge: the person asked
for a judge's reading. With no judge configured they are not offered.

Configuring a judge later sends it the `AwaitingPerson` tracks, which count as queued for
judging. Verdicts by rules or by the person are never re-judged on their own.

### The seam

`IVerdictJudge` has one method, `JudgeAsync(WorkOrder, JudgeDirection?, onStep, ct)`, returning
`VerdictResult` as `VerdictRunner.RunAsync` does now, and `VerdictRunner` becomes its Claude Code
implementation, unchanged otherwise. The setting `Judge:Kind` is `ClaudeCode` or `None`.
Unset, it is `ClaudeCode` when a `claude` executable is on PATH and `None` otherwise. `None`
registers no judge, and the drainer goes from rules straight to the person. There is no plugin
framework; another kind is added when someone needs it.

### The person's verdict

On the song page, a track with no taggable key (`AwaitingPerson`, WITHHELD, LOW) shows the
evidence and a choice: each distinct key among the three readings, keydetect's runner-up and the
pages' keys, each with who named it, plus any of the 24 keys. Any other song can be overridden the
same way ("Set the key yourself"). The choice is recorded as a ledger run with `DecidedBy =
Person`, confidence HIGH, the center on that tonic with mode Ionian or Aeolian, a source of kind
`Ear` stating the key, and the evidence and lookups the page showed. The latest run wins, so it
supersedes whatever was there, and parked stems are released by the existing `ReleaseParked`.

It is HIGH because the person is the judge of their own library and the key tag follows it; the
screen shows "your call", not a confidence band, for a `Person` run.

### Where it shows

- **Song page:** the verdict block names who decided (judged, ruled by crateside, your call); a
  ruling shows its reasoning line and the pages it stood on.
- **Tracks:** a track waiting for the person reads `waiting for you`, its detail line "decide its
  key on its page", and its verdict column marks a ruling or the person's call the way the song
  page does.
- **API:** `/api/tracks` and `/api/tracks/{id}` carry `decidedBy`, and `waitingForPerson` on a
  track's state.
- [#179](https://github.com/Bamo16/crateside/issues/179) (detector results on the song page before
  judging) is the natural home of the evidence the person decides from; this ADR needs only the
  choice and its sources.

## Consequences

- crateside works from download to tagged stems with no account, as #164 asks, with about two
  fifths of tracks waiting on one click from the person.
- With a judge configured, the judge sees only the third or so that the rules cannot settle, so
  judging costs about a third of what it does now.
- A wrong page with two detectors agreeing gives a wrong HIGH (*C.R.E.A.M.* in the sample, where the
  verdict itself looks wrong). A Hooktheory page for another recording is the risk; the person can
  override on the song page.
- Tier B carries the detectors' shared weakness, the relative and parallel key, where no page
  exists to catch it: right 92% against human pages in the measurement, the same footing as the
  judge's own MEDIUM for a song nobody has transcribed.
- The thresholds are fixed in code from one measurement. A detector build change does not re-rule
  anything, and the next measurement is read from `DecidedBy = Rules` runs the person overrides.

## Choices made in building it

Where the decision above was silent:

- **`Judge:Kind` is resolved, not registered.** `IVerdictJudge` is always registered as the Claude
  Code judge; an unset kind becomes `ClaudeCode` or `None` once at start (`DefaultJudgeKind`, from a
  `claude` executable on PATH), so `None` is what the drainer, the selector and the quota guard read
  from `JudgeOptions.IsConfigured`, and no registration holds a condition.
- **A ruling needs a name.** The rules record only for a song that has an artist and a title, from
  the ledger when it was judged before or else the row's `Artist - Title`; a row without either goes
  on to the judge or the person, as the page lookup could not run for it either.
- **A page the lookup could not reach is not an absence.** When Hooktheory or Musicnotes could not
  be reached, tier B does not rule (the page that disagrees may be there), and the lookup is not
  kept as `sources.json`, so the next attempt asks again. Ultimate Guitar's failure changes nothing.
- **Only the keys a page lists count**: each Hooktheory section's key and Musicnotes' Original
  Published Key. A key change inside a section, which the parsed tab shows, is the judge's to weigh.
- **A Musicnotes page whose note says "user arrangement" is `Corroborating`**; every other
  Hooktheory or Musicnotes page is `Authoritative`.
- **Separation did not wait for a verdict's absence to be settled, it waited for a verdict.** A
  track enters the GPU line only once the ledger has a run for it, so an `AwaitingPerson` track
  would have sat there. It now joins the line like a judged track, and its stems park as "no key".
- **The working set of an `AwaitingPerson` track is kept** by the janitor: its evidence and pages
  are what the person decides from.
- **A Library backfill track the rules leave open, with no judge, is `AwaitingPerson` too**, which
  is what stops the selector picking it again every pass. With no judge the ordinary verdict stage
  works the backfill whenever backfill is switched on, since a ruling costs nothing.
- **The Tracks list puts a track waiting for the person among the rows that need attention**, with
  the other things the user resolves, and its separation chip reads `waiting for you` whether it is
  queued, in the GPU line or already cut and parked.
- **With no judge, what only a judge does is not shown**: Judge again, and the form for judging
  from bars. The Library backfill and Settings counts of songs "to re-judge first" read zero.
- **The song page's list of choices is the keys the detectors, keydetect's runner-up and the
  Hooktheory and Musicnotes pages name**, most-named first. Ultimate Guitar names no choice. The
  person's run keeps the evidence and lookups of the run it replaces (or the working set's, for a
  track that has none), the windows of the run it replaces, and no sections.
- **Recording the person's call wakes the handoff and tagging stages.** `ReleaseParked` already
  runs at the start of every handoff pass, so no new wiring was needed for the stems to leave
  `Unresolved Key`; a test chooses a key and then releases a parked stem on the recorded run.

## The person's mode, 2026-11-07

The key picker records a mode when the person has one in mind, which in practice is when an evidence
page states it. A counted page that states a mode other than major or minor (Hooktheory's "D dorian")
is offered as a choice of its own beside the collapsed one, labelled by the page. The "Any key" list
has a Mode choice beside it: major or minor by default, or Dorian, Phrygian, Lydian, Mixolydian or
Locrian on the key's tonic. A choice with a mode is recorded as a judge's verdict with a mode is: the
center is the tonic with that mode, the Ear source states the collapsed key and the mode, and the tag
follows the center's major or minor (`TonalCenter.Collapsed`).

## A confident madmom dissent stops a tier B ruling, 2026-11-20

Tier B (keydetect at r of at least 0.80 plus one backer, no page) does not rule when **madmom names a
different key at a confidence of at least 0.80**. The track goes to the judge, as a track the rules
cannot decide does, and the reason shows where the other reasons do: "Keydetect (r 0.82) and Essentia
name C major, but madmom dissents: C minor at 0.81, so the judge decides." Tier A (a page agrees) is
unchanged, and so are Essentia's and keydetect's dissents. Verdicts already recorded are not
re-decided; only new rulings use the rule.

It rests on a measurement of the rules against 179 tracks with a trusted key:

- Tier B was right 98% of the time with no confident dissenter, but on 2 of 6 tracks with one.
- A confident madmom dissent was right 4 of 4 times on the trusted set and 4 of 6 on the wider set.
- A confident Essentia dissent was right 0 of 2 and 2 of 10, so it earns no stop.
- The rule sends about 1-2% of tier B rulings to the judge, at about 37k tokens each.

The cells are small, most under 5. The 0.80 threshold and the choice of madmom alone are to be
revisited when the trusted set grows.

## Tier B's keydetect trust is the two agreement counts, 2026-12-16

keydetect 1.9.0 prints `key_agree_profiles` (how many of its four key profiles name its key) and
`key_agree_thirds` (how many of three readings agree on its third). Tier B's second way now needs both at
their maximum, 4 and 3, **in place of** `r` ≥ 0.80: keydetect and one backer name one key, both counts are at
their maximum, and madmom does not name another key at 0.80 or more (the dissent above is unchanged). All three
detectors agreeing is unchanged. When the counts are present `r` plays no part in the rule.

Evidence read by a build before 1.9.0 holds neither count, and for it alone the test stays `r` ≥ 0.80, so no song
changes until it is read again on 1.9.0 (evidence with only one of the two counts counts as having neither).

It rests on [keydetect-harness report 25](https://github.com/Bamo16/keydetect-harness/blob/main/docs/25_keydetect_1.9.0_agreement_counts_2026-12-16.md)
(variant B, against the judge's verdict, which saw keydetect's reading, so every precision there is flattered). On
the 570 songs of the rules check, with the madmom dissent on both sides, the rule as coded went from 392 settled at
97.4% (10 wrong) to 375 at 98.7% (5 wrong); outside the harness's two sets, 236 at 97.5% to 225 at 98.7%. It stops
settling 25 right songs and gains 13. A song not yet decided that the rules no longer settle goes to the judge, as
any song they leave open does. The counts are measured at their maximum values only, and the thirds count moves on about one song in
seven under small cuts, so a song or two will flip between builds. The 0.80 madmom threshold is as before.

A verdict already decided by this rule keeps what ADR 0108's amendment of 2026-12-05 says: when a re-read on 1.9.0
means the rules no longer settle it, the earlier ruling stands, and nothing sends it to the judge.
