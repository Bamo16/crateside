# beatdetect 1.8.0 against the four gates

*Note, 2026-12-11, frozen. Applies [ADR 0108](../adr/0108-a-new-detector-build-is-adopted-by-a-fixed-check.md)
to the 1.8.0 release of NoMercy's `beatdetect` filter ([FiLL's source](https://forgejo.phillippepelzer.me/FiLL/ffmpeg-beatdetect)),
against the pinned 1.7.0. All four gates pass, and `BuiltInBuilds` and the maintainer's pin move to 1.8.0.
Gates 1 to 3 were measured by beatdetect-harness: gate 1 in its reports
[41](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/41_1.8.0-ecf6d76-how-low-grid-to-list-window-tempo_2026-12-08.md),
[42](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/42_1.8.0-f160ebd-get-low-half-move-grid-on-list_2026-12-10.md)
and [43](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/43_1.8.0-55180df-half-move-reverted_2026-12-11.md),
gates 1 to 3 together in its
[report 44](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/44_adr-0108-gates-for-beatdetect-1.8.0_2026-12-11.md);
the numbers here are theirs.*

## The build

Release `v1.8.0` (`9df5637`), archive `ffmpeg-9.0-NoMercy-beatdetect-v1.8.0.zip`, sha256 `e7e7f594...8e5e` as in the
release's `SHA256SUMS.txt` (checked against the downloaded zip). Its Windows executable is `0607c108...22c6f2` and its
Linux one `b3054512...29d7`, both as `SHA256SUMS.txt` lists them (the Windows one also hashed from the unpacked archive).
The filter source is the one the harness measured at `55180df`: `git diff 55180df 9df5637 -- src` is empty, and the
release binary read the same as the `55180df` build on every file that moved (255 file-arms, every key). 1.7.0 is
`5706965c...aef5`, the pinned release.

1.8.0 changes readings: a beat list a third or two thirds of a beat off the grid goes onto it; the grid goes to a beat
list that holds another beat, or a tight one 5 ms to an eighth of a beat from it; `bpm` is the windows' tempo only where
it fits the track, and is read again at the windows' raw peaks where it is no octave or third of them.

## Gate 1: the harness, no net regression (MEASURED)

Library 491 files and corpus 47 files (both arms), `55180df` against the 1.7.0 run of the same files, paired
`score.py`: BPM exact 2 fixed, 0 broken (*Or What*, *As the World Caves In*); **grid within 10 ms, library 24 fixed, 3
broken (p = 4.9e-05)**, corpus 2 fixed, 0 broken. The three broken moved by a few ms (*Good Vibrations* -0.1 to -7.9,
*Bring A Coat* 5.2 to 12.8, *Try* -0.8 to 13.3). Of 161 library files that differ, the grid is nearer the warp on 97 and
further on 16 (14 ms at most), the beat list nearer on 19 and further on 2 (*Queendom*, and *Get Low*, 49.8 to 9.6 %, the
exception FiLL named); no file reads a worse tempo. The release binary, run on the 161 library files and the corpus,
equals the `55180df` run in every key.

## Gate 2: the output contract (MEASURED)

- **The changelog** has five entries since 1.7.0, four **Fixed** and one **Changed:** ("the grid also goes to a tight
  beat list 5 ms to an eighth of a beat from it": `beat_offset_ms`, `downbeat_offset_ms`, `beats_grid_ms`). None adds,
  removes or renames a key: the key sets are identical on both builds across every capture. The consumers they touch:
  the auto warp grid (`AutoWarpGrids`: `BeatSeconds`, the downbeat, `DownbeatSureAt`) through `beat_offset_ms`,
  `downbeat_offset_ms`, `downbeat_confidence` and `bpm`; `TrackTempo` (`VouchedSpread`, `ReadingDisagreesAt`) through
  `bpm`; the drift flag (`DriftsAt`) through each window's `beat_interval_ms`. The beat list, `bars` and `beats_grid_*`
  are read by no consumer.
- **Parser.** crateside's exact command (`beatdetect=hpss=1,ametadata=mode=print:file=-`, stdout; whole file and each
  full 30 s window) captured from both release binaries on 201 library sources (the 161 that moved and 40 drawn at
  random from the rest, seed 20261210): 1692 captures per build. A throwaway test in a scratch clone fed all 3384 to
  `BeatReader.Parse`, built the readings as `MeasureAsync` does and ran `Drifts`, `TrackTempo.IsVouched` and
  `AutoWarpGrid.Of`: every capture parses, the `Crateside.Tests.Beats` namespace ran 35 of 35. No whole file's `bpm`
  differs and no window's `beat_interval_ms` (0 of 1491); what differs is the beat offset and downbeat offset (97 of 201
  files), `beats_grid_*`, `tempo_wander` and, on two files, `downbeat_confidence`. The release binary's own final frame
  (a synthetic 120 BPM click track through `beatdetect=hpss=1`) is now the fixture `beatdetect-1.8.0-final-frame.txt` and
  the test `The_final_frame_printed_by_the_1_8_0_release_is_read`.

## Gate 3: calibrated consumers (MEASURED)

On those 201 readings, from the real code, **no decision changes**: the drift flag (`DriftsAt` 0.1 %: 13 drifting on
both builds), `TrackTempo` vouching (`VouchedSpread` 0.02: 165 vouched on both), the tempo class against the warp, the
auto warp's existence (188 on both) and its downbeat sure (`DownbeatSureAt` 0.6: 137 on both, `downbeat_slot`
unchanged on every one). The beat that picks the auto warp's 16th moves by 2 to 20 ms on 94 of the 97 files that
move, and the nearest 16th of the warp's changes on three: *Iko Iko* (grid -81 to +46 ms) and *Blue Monday* (-97 to
-16) toward the warp, *SNAP! - The Power* (-266 to +272, half a beat off before and after, known open) across it. None of the
three has a sure downbeat on either build, and *Blue Monday* drifts, so it has no auto warp. *Eminence Front*'s grid
moves from -119 to -158 ms from the warp, still the same nearest 16th and drifting: no auto warp. *Get Low*'s beat list,
which falls from 49.8 to 9.6 %, is read by no consumer. **No decision moves away from the warp.** No threshold moves.

## Gate 4

`BuiltInBuilds` moves beatdetect to `v1.8.0` on both systems and `builds.json` gets the 1.8.0 build
(`V:\Repos\beatdetect-harness\builds\1.8.0-9df5637\ffmpeg.exe`, the release's executable) and pins it, the 1.7.0
entry kept. Display outputs follow the pin and stored readings are read again in idle ticks (ADR 0066); the auto warp
grids that were written are not touched, nor are the maintainer's own warps.
