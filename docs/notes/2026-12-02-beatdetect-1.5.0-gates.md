# beatdetect 1.5.0 against the four gates

*Note, 2026-12-02, frozen. Applies [ADR 0108](../adr/0108-a-new-detector-build-is-adopted-by-a-fixed-check.md)
to the 1.5.0 release of NoMercy's `beatdetect` filter ([FiLL's source](https://forgejo.phillippepelzer.me/FiLL/ffmpeg-beatdetect)),
the first application to beatdetect, against the pinned 1.4.0. All four gates pass, and
`BuiltInBuilds` and the maintainer's pin move to 1.5.0.*

## The build

Release `v1.5.0` (`c2c0f01`, which is the candidate `41651aa` plus a changelog date), archive
`ffmpeg-9.0-NoMercy-beatdetect-v1.5.0.zip`, sha256 `1fa6a41b…` as in the release's `SHA256SUMS.txt`.
Its Windows executable is `44480365…` and its Linux one `c681a8c4…`, also from that file. The
candidate's binary (`1f2c8bed…`) is a local build, not this one, so the release was run itself. 1.4.0 is
`85d363d5…`, the pinned release.

## Gate 1: the harness, release against 1.4.0 (MEASURED)

Run with [beatdetect-harness](https://github.com/Bamo16/beatdetect-harness)'s runner and scoring, the corpus
of 43 on the files as named in the truth and the library on each track's full mix (480 sources),
in `results/2026-12-02-*`. Both builds ran on the same truth (corpus `5baed37b24c7`, library
`files.jsonl` `a4e4318cbf8d`). The library's 1.4.0 run is the one of 2026-11-25, which has the one arm, `beats=1`;
the release ran that arm. Fixed and broken are per file, exact McNemar.

| yardstick | corpus: fixed / broken, p | library: right 1.4.0 to 1.5.0, fixed / broken, p |
|---|---|---|
| BPM exact | 0 / 0, 1 | 313 to 313, 0 / 0, 1 |
| beat offset within 5 ms | 8 / 4, 0.39 | 126 to 163, 89 / 52, 0.002 |
| beat offset within 10 ms | 3 / 1, 0.63 | 211 to 246, 62 / 27, 0.0003 |
| beat offset within 25 ms | 0 / 0, 1 | 286 to 299, 14 / 1, 0.001 |
| beat one (the clip start in slot 0 of the filter's bar) | 0 / 0, 1 | 297 to 298, 4 / 3, 1 |

The corpus has fewer than six discordant files on every row, so it shows a direction and no more. The
library is counts only: its warps are not truth for a named file. Fixed is at least broken on every
yardstick, in both bodies, and on the library the gains are significant. Tempo, `bpm`, `confidence` and `tempo_spread` are identical on all 523 files.

## Gate 2: the output contract (MEASURED)

- **Parser.** `BeatReader.Parse` reads a final frame printed by the release binary (a synthetic
  click track through `beatdetect=hpss=1`, as crateside runs it), in the new test
  `The_final_frame_printed_by_the_1_5_0_release_is_read_and_its_new_keys_are_tolerated` and
  its fixture `beatdetect-1.5.0-final-frame.txt`: the figures and the lists come out right, and
  the new `beats_grid_ms` and `beats_grid_share` are skipped. The parser tests pass.
- **The changelog has no entry marked "Changed:" between 1.4.0 and 1.5.0.** Its entries are marked
  Fixed and Added, and each is checked, since a fix moves values:

| entry | what moves | consumer it touches |
|---|---|---|
| 1.4.1, the beats outside the locks and a tempo segment must be a tempo | `tempo_segmentN`, the beat list, `tempo_wander` | none that decides: segments and wander are not read by the auto warp gate or `TrackTempo` (ADR 0048); the beat list is only printed under `beats=1`, which crateside does not ask for |
| 1.4.1 and 1.5.0, the offset placed below the hop; a grid a quarter beat early moves; a three-three-two keeps its grid; beat one voted on the fit's grid | `beat_offset_ms`, `downbeat_offset_ms`, `downbeat_confidence` | auto warps and `beats.json` (`AutoWarpGrid`: the marker's 16th, the downbeat from 0.6) |
| 1.5.0, a beat list that runs against the grid is not held to it | the list, `tempo_wander`, `no_pulseN` | none, as above |
| 1.5.0, added `beats_grid_ms` and `beats_grid_share` | new keys | the parser skips them |

`bpm`, `beat_interval_ms`, the windows and `tempo_spread` do not move, so the drift flag
(`BeatReading.Drifts`) and `TrackTempo` follow with no change.

## Gate 3: consumers calibrated on build output

The calibrated ones, found in the code today (the ADR's `StarterGrids` is `AutoWarpGrids`, ADR 0114):

| consumer | calibrated on | reads |
|---|---|---|
| drift flag, `BeatReading.DriftsAt` 0.1 over 30 s windows | beatdetect 1.4.0 or before | each window's `beat_interval_ms` |
| `TrackTempo.VouchedSpread` 0.02 and `ReadingDisagreesAt` 0.01 | the readings of ADR 0049 (October) | the same windows |
| auto warp downbeat gate, `AutoWarpGrid.DownbeatSureAt` 0.6 | 1.4.0's scale (ADR 0054) | `downbeat_confidence` |
| the auto warp's 10 ms check, `SidecarWriter.Holds` | Live's and crateside's transients | none of the build's output but `bpm`, which seeds the tempo refinement within 0.06 BPM |

Not calibrated on a build: `BeatOffsetMs` (it picks the 16th the transients then place the marker in), and
`TempoWander` and the segments (read by one real-library test, for its selection, and by no gate).

**Output identical on a sample (MEASURED).** 30 library sources, evenly spread over the source index,
read as crateside reads them (`beatdetect=hpss=1`, the whole file and each full 30 s, 208 windows) by
both builds:

- `bpm`, `beat_interval_ms`, `confidence`, `tempo_spread`, `downbeat_confidence`, `beats_per_bar`, the
  candidates and all 208 windows: identical on 30 of 30. The drift flag, `VouchedSpread`,
  `ReadingDisagreesAt` and the 10 ms check's seed therefore do not move; nothing to do.
- `beat_offset_ms` and `downbeat_offset_ms` differ on 27 (median 5 ms); none moves by more than half
  a 16th once taken modulo the beat, and the one that differs by 488 ms differs by exactly a beat, so the
  marker's 16th is the same. `tempo_wander` differs on 18 and a tempo segment on 1, which no gate reads.

**The downbeat gate, rechecked.** The sample cannot show the downbeat gate move on the files where 1.5.0's
vote changed, so the 480 library sources and the corpus were read at the filter's plain setting. Closest
equivalent to the ADR's bar for a downbeat: the share of files over the gate (`downbeat_confidence` of
0.6 or more) whose clip start falls on the filter's beat one.

| | 1.4.0 | 1.5.0 |
|---|---|---|
| library, files over the gate | 257 | 259 |
| of them with the clip start on beat one | 237 (92.2%) | 239 (92.3%) |
| corpus, files over the gate | 21 | 21 |
| of them with the clip start on beat one | 18 (85.7%) | 18 (85.7%) |

`downbeat_confidence` differs on 13 library files and crosses 0.6 on 10; none on the corpus. The share over the
gate does not fall (+0.1 point on the library), under the ADR's 1.5 points, and the gate stays at 0.6. The
library's warps vouch for no named file, so this is an aggregate.

## Gate 4

`BuiltInBuilds` moves beatdetect to `v1.5.0` on both systems and `builds.json` gets the 1.5.0 build and
pins it, the 1.4.0 entry kept. The ADR's table is amended by one line for the renamed class.
