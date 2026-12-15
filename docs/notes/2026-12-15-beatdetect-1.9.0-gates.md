# beatdetect 1.9.0 against the four gates

*Note, 2026-12-15, frozen. Applies [ADR 0108](../adr/0108-a-new-detector-build-is-adopted-by-a-fixed-check.md)
to the 1.9.0 release of NoMercy's `beatdetect` filter ([FiLL's source](https://forgejo.phillippepelzer.me/FiLL/ffmpeg-beatdetect)),
against the pinned 1.8.0. All four gates pass, and `BuiltInBuilds` and the maintainer's pin move to 1.9.0.
Gates 1 to 3 were measured by beatdetect-harness, in its
[report 45](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/45_1.9.0-a2ff916-high-band-shift-above-the-bass_2026-12-15.md)
(the filter source, run on the whole library and corpus in both `hpss` modes) and its closing section (the release
binary reads the same); the numbers here are theirs.*

## The build

Release `v1.9.0` (`894fc09`), archive `ffmpeg-9.0-NoMercy-beatdetect-v1.9.0.zip`, sha256 `175fee1d...81b7` as in the
release's `SHA256SUMS.txt` (checked against the downloaded zip). Its Windows executable is `282b61d4...8148` and its
Linux one `2bd0ed3f...be861`, both as `SHA256SUMS.txt` lists them (the Windows one also hashed from the unpacked
archive). The filter source is the one the harness measured at `a2ff916`: `git diff a2ff916 894fc09` is `CHANGELOG.md`
only. The release binary is not the `a2ff916` build byte for byte, so the four runs were repeated with it: **0 of 491
library files and 0 of 47 corpus files differ from the `a2ff916` run in any key but `version`**, in both modes. 1.8.0 is
`0607c108...22c6f2`, the pinned release.

1.9.0 changes one reading: the high band no longer moves a grid half a beat where the band above the bass is against
it (under 0.88 of the grid's own there, the grid stays). On the library it moves one file in 491 (*Badger Badger
Badger* with `hpss=1`); it also adds two debug log lines, which no consumer reads.

## Gate 1: the harness, no net regression (MEASURED)

Library 491 files and corpus 47 files (both arms), the release against 1.8.0, both `hpss` modes, paired `score.py`:
BPM exact 0 fixed, 0 broken; **grid within 10 ms 1 fixed, 0 broken (p = 1)**, the one being *Badger Badger Badger*
(`hpss=1`: grid 183.9 ms from the warp on 1.8.0, **1.5 ms** on 1.9.0, its beat list 0.0 to 99.7 % of the warp's beats).
Without `hpss` the library reads identically to 1.8.0 on all 491 files, and the corpus on all 47 in each arm and mode.
Of the 491 files with `hpss=1`, 490 are identical to 1.8.0 in every key but `version`. Nothing is worse.

## Gate 2: the output contract (MEASURED)

- **The changelog** has one entry since 1.8.0, **Fixed** (the high band's half-beat move), and a debug-log note. No
  entry is marked **Changed:**, and none adds, removes or renames a key: the key sets are identical on both builds
  across every capture. The consumers the fix touches are the ones `beat_offset_ms`, `downbeat_offset_ms`,
  `downbeat_confidence` and the beat list feed (the auto warp grid through `AutoWarpGrids`); the beat list, `bars` and
  `beats_grid_*` are read by no consumer.
- **Parser.** crateside's exact command (`beatdetect=hpss=1,ametadata=mode=print:file=-`, stdout; whole file and each
  full 30 s window) captured from the 1.8.0 and 1.9.0 release binaries on 41 library sources (*Badger* and 40 drawn at
  random from the sources, seed 20261210): 656 captures, 328 per build. A throwaway test in a scratch clone of
  crateside (`89e5b132`, built outside the repo, `Crateside__Paths__DataRoot` in scratch) fed all 656 to
  `BeatReader.Parse`, built each reading as `MeasureAsync` does and ran the real `Drifts` and `AutoWarpGrid.Of`: every
  capture parses, and the `Crateside.Tests.Beats` namespace ran 36 of 36 (the 35 existing parser tests and the
  throwaway one). The release binary's own final frame (a synthetic 120 BPM click track, 40 s, through
  `beatdetect=hpss=1`) is now the fixture `beatdetect-1.9.0-final-frame.txt` and the test
  `The_final_frame_printed_by_the_1_9_0_release_is_read`.

## Gate 3: calibrated consumers (MEASURED)

On those 41 readings, from the real code, **no decision changes**: the drift flag (`DriftsAt` 0.1 %) on 0 of 41, whether
an auto warp exists (`AutoWarpGrid.Of`) on 0, the downbeat sure (`DownbeatSureAt` 0.6) on 0, `bpm` on 0, and no window's
tempo differs (0 of 41 files). The one reading that moves is *Badger Badger Badger*: `beat_offset_ms` 180.61 to 368.12
and `downbeat_offset_ms` 180.61 to 1493.15, the grid from 183.9 ms off the warp to 1.5 ms, toward the warp, and now the
beat the mode without `hpss` reads (370.28; the crateside command uses `hpss=1`). `TrackTempo` reads `bpm` and the
windows' intervals only, and neither moves on any of the 41 (and `bpm` is equal on all 491 library files in both
modes, harness report 45). **No decision moves away from the warp.** No threshold moves.

## Gate 4

`BuiltInBuilds` moves beatdetect to `v1.9.0` on both systems and `builds.json` gets the 1.9.0 build
(`V:\Repos\beatdetect-harness\builds\1.9.0-894fc09\ffmpeg.exe`, the release's executable) and pins it, the 1.8.0
entry kept. Display outputs follow the pin and stored readings are read again in idle ticks (ADR 0066); the auto warp
grids that were written are not touched, nor are the maintainer's own warps.
