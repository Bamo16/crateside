# 0132 — A page's newest reading counts, and a related recording counts only when confirmed

- Status: Accepted
- Date: 2026-12-28
- For [#269](https://github.com/Bamo16/crateside/issues/269). The maintainer settled the points on
  2026-12-10 (the issue's *Decided*, its point 11 dropped on 2026-12-16); this records them and settles
  what they left open.
- Amends [ADR 0119](0119-a-verdict-shows-what-it-rests-on-and-its-confidence-is-calculated-from-that.md)
  (which keys a page states, and what a judge's cited page counts for) and
  [ADR 0078](0078-the-person-corrects-which-pages-count-for-a-song.md) (a chosen page's frozen copy). Section support
  ([ADR 0095](0095-a-second-key-centre-counts-only-when-something-independent-of-the-judge-places-it.md))
  is still read from each run.

## Context

**Measured** ([page history](../notes/2026-12-09-hooktheory-page-history.md)): 36 of 245 cited Hooktheory
pages got a new version after the ledger first cited them, and 41% of all key changes there return a
section to a key it had before. A page counted as agreeing if any reading it ever had named the key, so
reading it again changed nothing. The judge also counted pages about other recordings (a sampled song,
the original of a speed-up) as if they were the track's
([related recordings](../notes/2026-12-15-related-recordings-measured.md)).

## Page readings

- **A reading** is what a page stated when it was read: the page as fetched, with the time, and for a
  TheoryTab its last editor and last edit date. Readings are only ever added.
- **One per address counts: the newest.** Every verdict's basis, the pages the rules and the judge are
  handed included, takes a page's keys from its newest reading. The calculation of ADR 0119 is unchanged.
  Where a page has no reading (the judge cited it and nothing has fetched it), or its newest reading
  states nothing crateside reads as a key, what the judge stated counts. A newest reading that says what
  the run itself read changes nothing. Otherwise a harmonic minor or phrygian dominant counts as its
  collapsed key, as a run's statement does.
- **Where readings are.** Page checks add them to `PageReadings`. The copies crateside already held are
  readings too, and none is moved or removed: the runs' lookups, `RefreshedPages` and the pages the user
  chose. Those made before this change carry no read time. They count as older than any timed reading,
  ordered by the time of what holds them, and a run's copy identical to an earlier run's is that earlier
  reading, since a later run may carry a kept lookup.

## Page checks

- A check fetches the TheoryTab. Only when `contributors.lastEditor.date` differs from the stored date are
  its sections' scores fetched, and a reading added. `PageChecks` keeps each address's date and when it was
  last checked. No login.
- **Checked:** every Hooktheory page counted in any latest verdict's basis. Due 30 days after the last
  check. A background worker starts two minutes after crateside does, looks every hour, and asks at one
  request a second per host (`HostSpacing`). Also before every judge session, each Hooktheory page the
  judge is about to be handed, whenever it was last checked. Opening the song page never checks.
- **A refusal stops the pass**: a 403, a 429, a server error or no connection. Nothing partly read is kept.
  The worker waits a day before asking again; a judge session goes on with the readings held.
- A page that is gone, or that reads with no key at all, adds no reading, so a change in the site's markup
  cannot empty every basis.
- An instance with its workers off (`Workers:Disabled`, a demo or test instance) makes neither check.

## Page changed

- **Raised** when the newest reading of a counted page differs from the **baseline** in its set of
  collapsed keys or its set of Camelot numbers. A mode takes its collection's number; a scale with no
  diatonic collection takes the collapsed key's.
- **The baseline** is the newest reading no later than the latest of: the verdict's run, a *Seen* on that
  page, and its confirmation as a related recording. A page with none that old takes, in order, what the
  judge stated for it, else its earliest reading (a page found or added after the verdict).
- **Against a judge's statement** (a key and perhaps a mode, not the whole page), the flag is raised when
  the reading states a key or number the statement does not.
- A reading whose page was last edited before the baseline's time raises nothing: the page has not changed
  since.
- The flag names a kind: *mode* (same collapsed keys), *relative key*, *one note apart*, *2 steps*,
  *3+ steps*. No kind is graded differently.
- It is crateside's, not a track mark, and derived: nothing is stored for it. It clears on *Seen* (kept
  with its time, so a later change raises it again), on a new run after the reading, on a confirmed
  related recording, or when a later reading returns to the baseline. The basis line ends
  `Hooktheory changed since the verdict`.

### Amendment, 2026-12-29: a later reading can be the baseline

A reading taken after the baseline's time, of a page last edited at or before it, is the page as it stood
then. It is taken as the baseline ahead of an older reading and of the judge's statement, for the verdict's
run, a *Seen* and a confirmation alike. Without this, such a page edited later for chords only was compared
with the one key the judge stated and flagged.

**Measured** on a copy of the ledger the day the first check finished: nine tagged tracks flagged, the same
nine with this rule, since each of their pages was edited after its verdict and first read after that edit.
No verdict or confidence differs. Several of the nine come from an older verdict that stated one key for a
page that states one per section; the comparison against a judge's statement stays as written above.

A section new to the page has no old key (`was` is null), unless the baseline states one key for the whole
song.

## A tagged track keeps its tags

Point 8 of the issue (a page change never touches the files) and ADR 0119's amendment of the same day
(a tagged verdict stays tagged and reads as not sure) fit as one rule. A verdict already tagged stays
tagged for good, flag or no flag, so there is no separate hold to lift when the flag clears. A verdict
crateside had not yet tagged is graded on the newest reading at once. So that no verdict tagged minutes
ago is missed, crateside records which verdicts' keys the stems carry before it adds any reading.

A flag left standing does nothing but show: no grade, tag, Collection, park or judge session reads it.

## Related recordings

- A **related recording** is a choice per track and page: the relation (`sample`, `interpolation`,
  `speed-up`, `other`) and a shift from -11 to +11 semitones, default 0. The user confirms it; it can be
  taken back. Confirmed, the page counts at its own tier with its keys moved by the shift, for the basis,
  the rules and the judge alike. The stored readings are not changed.
- **The judge proposes, it does not count.** A source in its verdict file may carry `relation` and
  `shift`. Such a page is shown as *proposed by the judge* and left out of the calculation until the user
  confirms it.
- **Verdicts from before 2026-12-29** carry no such fields. A page one of them cites counts as proposed
  when the lookup did not find it, its address files it under none of the track's artists, and the judge's
  own note says the track samples or interpolates it, or is a sped-up version. The rule is narrow on
  purpose: an address under another artist is as often a composer, a game or an arranger. A related page it
  misses keeps counting until the user marks it. A cover is the same song and is not taken for one.

### Amendment, 2026-12-29: a proposed page can be the track's own

A proposal can be wrong the other way: the page is about this recording. On a page proposed by the judge
the user says so (*This recording*, `PUT pages/own`), and it then counts as any page does: its own keys, no
shift, and no relation (`ownRecording` in the basis). It is kept beside the confirmations, taken back the
same way (`DELETE pages/related`, which leaves the page proposed again), and like a confirmation it sets the
page-changed baseline. It holds when the page is read again, and when a later judge run proposes the same
page again. A tagged verdict it puts below the tag line stays tagged, as above.

## The basis line under the user's call

The line names the pages: `your call, with Hooktheory; against 2 detectors (C major)`, or
`your call; Hooktheory states D minor`. Row 1 still sets the confidence.

## A refused ruling changes nothing

Confirming a related recording, saying a page is the track's own or taking either back rules again. Where
the ledger refuses that ruling, the change to the page is taken back too (2026-12-29).

## Consequences

- One migration adds `PageReadings`, `PageChecks`, `PageSeen`, `RelatedRecordings` and two columns on
  `Sources`.
- The first pass after this reads each counted page whole, about 880 requests once (**measured**, the
  issue).
- Nothing is re-judged.
