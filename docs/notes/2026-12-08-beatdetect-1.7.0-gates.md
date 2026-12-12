# beatdetect 1.7.0 against the four gates

*Note, 2026-12-08, frozen. Applies [ADR 0108](../adr/0108-a-new-detector-build-is-adopted-by-a-fixed-check.md)
to the 1.7.0 release of NoMercy's `beatdetect` filter ([FiLL's source](https://forgejo.phillippepelzer.me/FiLL/ffmpeg-beatdetect)),
against the pinned 1.6.0. All four gates pass, and `BuiltInBuilds` and the maintainer's pin move to 1.7.0.
Gates 1 to 3 were measured by beatdetect-harness: gate 1 in its
[report 36](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/36_1.7.0-b21e685-half-beat-and-window-tempo_2026-12-07.md),
gates 2 and 3 in its
[report 40](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/40_adr-0108-gates-for-beatdetect-1.7.0_2026-12-08.md);
the numbers here are theirs.*

## The build

Release `v1.7.0` (`4c4bd0d`), archive `ffmpeg-9.0-NoMercy-beatdetect-v1.7.0.zip`, sha256 `88bcd163...95d4` as in the
release's `SHA256SUMS.txt` (checked against the downloaded zip). Its Windows executable is `5706965c...aef5` and its
Linux one `8a72319b...efa7`, both as `SHA256SUMS.txt` lists them (the Windows one also hashed from the unpacked archive).
The filter source is the one the harness measured at `b21e685`: `git diff b21e685 4c4bd0d -- src` is empty, and the
release binary read the same as the `b21e685` build on every file that moved (12 file-arms, every key but `version`).
1.6.0 is `62c9986e...c9d1`, the pinned release.

1.7.0 changes readings: a grid half a beat off the beat moves onto it where the band above the bass says so, and `bpm`
is the tempo the 30 s windows agree on where the whole-track comb peak sits more than 0.5 % off them.

## Gate 1: the harness, no net regression (MEASURED)

Library 491 files and corpus 47 files (both arms) of `b21e685`, against a 1.6.0 re-run on the same files: 480 of 491
and 46 of 47 are identical in every key but `version`. 11 differ, **none worse** against the warp: six half-beat
tracks, *SNAP! - The Power* and *Kajioh* move from half a beat off onto the warp's beats; *C.R.E.A.M.* and *Morgan
Stop* read a tempo nearer the warp; *How Low* reads a tempo nearer but its beats sit a quarter beat off the warp's on
both builds (open, not a regression). `score.py` paired, library: grid within 10 ms 5 fixed, 0 broken (p = 0.06);
corpus 1 fixed, 0 broken.

## Gate 2: the output contract (MEASURED)

- **The changelog** has two entries since 1.6.0, both **Fixed** and both "Values move"; none is marked "Changed:", and
  none adds, removes or renames a key. The half-beat rule moves `beat_offset_ms`, `downbeat_offset_ms`,
  `downbeat_confidence` and the beat list; the window tempo moves `bpm` and `beat_interval_ms`. They touch the auto warp
  grid (`AutoWarpGrids`: tempo, beat, downbeat, `DownbeatSureAt`), `TrackTempo`'s reading (`VouchedSpread`,
  `ReadingDisagreesAt`) and the beat display. The drift flag reads each window's own `beat_interval_ms`.
- **Parser.** crateside's exact command (`beatdetect=hpss=1,ametadata=mode=print:file=-`, stdout; whole file and each
  full 30 s window) captured from both release binaries on 51 library and corpus sources: 411 captures per build, the
  same set of keys on both, 399 pairs byte-identical but `version`. A throwaway test in a scratch clone fed all of them
  to `BeatReader.Parse`, built the readings as `MeasureAsync` does and ran `AutoWarpGrid.Of` and `TrackTempo.IsVouched`:
  every capture parses, the `Crateside.Tests.Beats` namespace ran 34 of 34. The release binary's own final frame (a
  synthetic 120 BPM click track through `beatdetect=hpss=1`) is now the fixture `beatdetect-1.7.0-final-frame.txt` and
  the test `The_final_frame_printed_by_the_1_7_0_release_is_read`.

## Gate 3: calibrated consumers (MEASURED)

On the 11 tracks that moved plus 40 library sources drawn at random (seed 20261208), read with crateside's command:
47 of the 51 read identically in every figure the consumers read (all 40 random ones among them). On the other four:

| consumer | decisions that changed | |
|---|---|---|
| drift flag (`DriftsAt` 0.1 %) | 0 | 3 drifting on both builds |
| `TrackTempo` vouching (`VouchedSpread` 0.02), tempo class | 0 | 40 of 51 vouched on both |
| auto warp downbeat sure (`DownbeatSureAt` 0.6) | 1 | *Bubble*: not sure to sure, on the warp's downbeat |

Against the warp: *Bubble* the grid 181 ms off to 2 ms, its downbeat now sure and in the right place (confidence 0.28
to 0.99); *Out of Body* the grid 170 ms off to 2 ms, sure and right on both; *Kajioh* the grid 175 ms off to 4 ms and a
sure downbeat on the wrong beat of the bar (slot 3) now on the right one; *C.R.E.A.M.* `bpm` 90.96 to 90.07 (the warp
averages 90.09) and the grid 159 ms off to 8 ms, still drifting, so no auto warp and no vouching either way. **No
decision moves away from the warp.** Unchanged and already off on both builds: *Badger Badger Badger* and *SNAP! - The
Power* (half a beat, not moved by the rule under `hpss=1`), *How Low* (a quarter beat), *Man's Not Hot* (sure, wrong
beat). No threshold moves.

## Gate 4

`BuiltInBuilds` moves beatdetect to `v1.7.0` on both systems and `builds.json` gets the 1.7.0 build
(`V:\Repos\beatdetect-harness\builds\1.7.0-4c4bd0d\ffmpeg.exe`, the release's executable) and pins it, the 1.6.0
entry kept. Display outputs follow the pin and stored readings are read again in idle ticks (ADR 0066); the auto warp
grids that were written are not touched, nor are the maintainer's own warps.
