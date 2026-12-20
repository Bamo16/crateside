# beatdetect 1.10.0 against the four gates

*Note, 2026-12-20, frozen. Applies [ADR 0108](../adr/0108-a-new-detector-build-is-adopted-by-a-fixed-check.md)
to the 1.10.0 release of NoMercy's `beatdetect` filter ([FiLL's source](https://forgejo.phillippepelzer.me/FiLL/ffmpeg-beatdetect)),
against the pinned 1.9.0. All four gates pass **with `tempo_prior=none`**, which crateside now passes on every run.
Gates 1, 2b and 3 were measured by beatdetect-harness, in its
[report 55](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/55_1.10.0-cfc8d31-grid-kept-and-the-octave-keys_2026-12-16.md)
and its addendum for the release (harness commit `f7e058e`); the numbers here are theirs.*

## The build

Release `v1.10.0` (`4449380`), archive `ffmpeg-9.0-NoMercy-beatdetect-v1.10.0.zip`, sha256 `4824eead...c0b0` as in the
release's `SHA256SUMS.txt` (checked against the downloaded zip). Its Windows executable is `a58310c2...a09b` and its
Linux one `2b549d85...53bf`, both as `SHA256SUMS.txt` lists them (the Windows one
also hashed from the unpacked archive). The harness measured its own build of `4449380`
(`builds/1.10.0-4449380`, `402ad204...9236`), which is not the release binary byte for byte; so crateside's command was
run on both over 4 library sources: the readings are **identical in every line**. 1.9.0 is `282b61d4...8148`, the pinned
release.

1.10.0 changes two things: a new default `tempo_prior=range`, which adds a range prior to the tempo choice, and the
`octave_half` and `octave_double` keys (`bpm:fit:offset_ms:share`, 39.9 to 200.5 BPM). `tempo_prior=none` reads as
1.9.0 did.

## The command (the change in crateside)

crateside ran `beatdetect=hpss=1`, which on 1.10.0 gets the new default prior, a behaviour no consumer was calibrated on.
`BeatReader.Filter` is now `beatdetect=hpss=1:tempo_prior=none`, the only place crateside names the filter. **1.9.0
accepts the option** (run on a library source: exit 0, no option error, output identical to the same run without it),
so no gating on the pinned version is needed, and the older builds in `builds.json` are not asked something they
cannot answer. The stored readings need no new `BeatReader` version: the output is the same as 1.9.0's, and readings
from a pin before this one are read again by the idle tick as always (ADR 0066).

## Gate 1: the harness, no net regression (MEASURED)

With `tempo_prior=none`, 1.10.0 against 1.9.0, library 491 files and corpus 47 files, both `hpss` modes and both
corpus arms: **0 of 491 library files and 0 of 47 corpus files differ in any key but `version`, `octave_half` and
`octave_double`** (report 55, section 3 and its addendum). Nothing is better and nothing is worse, as the prior is off.

## Gate 2: the output contract

**2a, the parser (MEASURED here).** The release binary (`a58310c2...`), crateside's exact command (`beatdetect=hpss=1:tempo_prior=none,ametadata=mode=print:file=-`,
stdout), on 20 library sources drawn at random from `source-index.json` (seed 20261220): the whole file and a 30 s window
from 30 s each, 40 captures, all exit 0. A throwaway test (since removed) fed all 40 to `BeatReader.Parse`: every capture
reads the version `1.10.0`, a tempo and its candidates, and all 40 carry the new octave keys. The new keys are matched by the parser's pattern and ignored (it
switches on the keys it knows), and a test says so with an invented key as well. The release's own final frame (a
synthetic 120 BPM click track, 40 s, through the same command) is now the fixture `beatdetect-1.10.0-final-frame.txt`
and the test `The_final_frame_printed_by_the_1_10_0_release_is_read_and_its_new_key_ignored`.

**2b, the changelog (MEASURED by the harness).** The one change that is not additive is the default prior, which
crateside turns off; the two keys are the only additions, and no key is removed or renamed.

## Gate 3: calibrated consumers (MEASURED)

With the prior off the readings differ from 1.9.0 in no key a consumer reads, on the whole library and corpus (gate 1), so
**no decision changes**: the drift flag, whether an auto warp exists, the downbeat sure, `bpm` and the window tempos all
read the same. No threshold moves. `octave_half` and `octave_double` are read by no consumer; using them is its own issue.

## Gate 4

`BuiltInBuilds` moves beatdetect to `v1.10.0` on both systems. `builds.json` gets the 1.10.0 build and pins it (the
coordinator's step), the 1.9.0 entry kept. Display outputs follow the pin and stored readings are read again in idle
ticks (ADR 0066); the auto warp grids that were written are not touched, nor are the maintainer's own warps.
