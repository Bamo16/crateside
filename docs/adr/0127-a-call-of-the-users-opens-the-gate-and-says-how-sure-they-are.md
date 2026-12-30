# 0127 - A call of the user's opens the gate, and says how sure they are

- Status: Accepted
- Date: 2026-12-15
- For [#270](https://github.com/Bamo16/crateside/issues/270) (a key the user picks without being sure is
  recorded as not sure). Amends
  [ADR 0076](0076-crateside-rules-first-and-the-person-is-the-judge-of-the-rest.md) (the person's HIGH
  is no longer the only grade of a call) and
  [ADR 0119](0119-a-verdict-shows-what-it-rests-on-and-its-confidence-is-calculated-from-that.md) (the
  grade no longer decides the tag gate for a call of the user's).

## Context

A key picked on the song page to release the stems was recorded as the user's call, HIGH, row 1 of
ADR 0119's calculation. On Seven Lions, OAKS - *Summer* (`tqeWraoXsd0`) the pick was the judge's G
minor, which the evidence alone grades LOW (keydetect only; madmom reads A♯ major, Essentia C minor,
and keydetect's runner-up is C minor). The pick added no evidence and moved the verdict from LOW to
HIGH. The user often cannot name a key by ear but can test pairings, so a pick to get past the gate is
expected to be common.

## Decision

**Sureness is part of the user's run.** A call is sure or not sure. A sure call is recorded HIGH and
is row 1, exactly as before. A not-sure call is recorded with confidence `Unknown`, as a judge's is, so
nothing in history claims HIGH. Changing the sureness or the key records a new run; the latest wins.
Calls already in the ledger stay sure and nothing is migrated or rewritten: a call is not sure only
when its run is `DecidedBy = Person` with a key and a recorded confidence of `Unknown`
(`LedgerRun.NotSure`).

**A not-sure call is graded by the rest of the basis, as though the user had said nothing.** Its
calculated confidence comes from rows 2 to 13 over the detectors and the counted pages. The user's
ear counts for nothing in it, whatever the Ear setting says, since the ear source is the pick itself.
The basis line says so: "your call, not sure, against 2 detectors (A♯ major, C minor)", and the
Tracks word is "your call, not sure". Evidence that agrees raises the calculated confidence and
nothing else.

**Any call of the user's opens the gate.** `LedgerRun.HasTaggableKey` is true for a key chosen by the
person, sure or not, and otherwise for a calculated HIGH or MEDIUM. It is the one test the tag gate,
the release of parked stems, the handoff and the Key tag already read, so a not-sure call releases
parked stems and tags them with the key as picked. The grade describes the verdict and acts only
where the user did not decide.

**A not-sure call puts every stem of the song in the Key caveat Collection**, which already means
"the Key tag may mislead a pairing". A sure call takes them out again unless another reason keeps
them there (a modal key, a LOW or withheld verdict, a confirmed second centre, the maintainer's
changes-key mark).

**New evidence naming a different key moves a not-sure call into needs attention**, with the
reason in the row's detail. Two things count as new, because both are recorded as arriving after
the call: a counted page found by a later lookup (`RefreshedPages` of origin `refresh` dated after
the run) that states another key, and a detector reading written after the verdict (the evidence's
`read_after_verdict` marker) when two or more detectors now name one other key. Evidence the call
was made against, however much it dissents, is not new, and a sure call never carries a reason.
A not-sure call is never sent to the judge on its own: a ledger run of the person's already takes
the track out of the verdict stage's queue, and Judge again stays the user's button.

**The Tracks filter** `NotSure` lists not-sure calls. They are not among the rows that need attention
unless new evidence says so, since their stems are out.

**The reasoning behind the picker marks is Core code with no page** (`KeyChoiceMarks`):

- *Same notes*: relative keys (all seven notes shared under different tonics) are joined, "G minor =
  B♭ major, same notes (6A/6B)".
- *The lean*: the judge's key when a judge named one, else the most-named choice; a tie for the most
  gives none. It returns the key and who leans.
- *Neighbours*: shared notes of seven. One note apart is a neighbour ("a Camelot neighbour" when the
  codes are adjacent on the wheel, "pairings will mostly work either way"); further keys say "shares 5
  of 7" and so on without the reassurance.
- *The split*: the choices grouped by same notes, with whether every pair of groups are neighbours:
  "These split two ways: G minor / B♭ major against C minor, and they are neighbours."
- Keys are spelled as a musician names them (B♭ major, C♯ minor, G minor).

## Consequences

- With no not-sure call in the ledger nothing changes. **Measured** on a snapshot of the real ledger of
  2026-12-15 (1,780 lines: every run and the latest run of every track): the confidence, basis word
  and line, gate, destination, Key tag and Collections of each are identical before and after, and a
  test holds the old gate and the old Key caveat rule against every run of the real ledger.
- The Key caveat Collection fills with not-sure calls, so a pairing that works on a not-sure key is a
  reason to say sure.
- `PersonsKey.Choose` takes `sure` (default true). The API has no endpoint that records a key call
  today; when one is added it carries sureness with the same default.
- The song page's control ("Sure" / "Not sure", "I'm sure now" / "I'm not sure"), the picker marks,
  the source timeline and the list of the judge's windows are page design, and follow in a design round.

## Added 2026-12-29: a not-sure pick has seen the evidence

A not-sure pick counts what is held at that moment as seen: its run drops the evidence's
`read_after_verdict` marker, and a page found earlier is older than the run. Only evidence that arrives
after the call moves it into needs attention. Without this, picking the same key again as not sure would
bring the notice straight back.

