# beatdetect 1.11.0 against the four gates

*Note, 2026-12-24, frozen. Applies [ADR 0108](../adr/0108-a-new-detector-build-is-adopted-by-a-fixed-check.md)
to the 1.11.0 release of NoMercy's `beatdetect` filter ([FiLL's source](https://forgejo.phillippepelzer.me/FiLL/ffmpeg-beatdetect)),
against the pinned 1.10.0. All four gates pass **with `tempo_prior=none`**, which crateside passes on every run.
Gate 1 was measured by beatdetect-harness, in its reports 56 to 61 under `docs/` and the
[addendum to report 61](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/61_1.11.0-b53aeac-read-at-a-third_2026-12-23.md)
for the release (harness commit `33308a7`); gates 2 and 3 were measured here.*

## The build

Release `v1.11.0` (`2bb461a`), archive `ffmpeg-9.0-NoMercy-beatdetect-v1.11.0.zip`, sha256 `81886065...7a5d` as in the
release's `SHA256SUMS.txt` (checked against the downloaded zip). Its Windows executable is `735ee5d7...765f` and its
Linux one `248dca3c...9074`, both as `SHA256SUMS.txt` lists them (both also hashed from the unpacked archive). The
filter source is `b53aeac`; only the changelog differs after it. The harness measured its own build of `b53aeac`
(`builds/1.11.0-b53aeac`, `de4e7396...c8f6`), which is not the release binary byte for byte; so crateside's command was
run on both over 4 library sources: the output is **identical**. 1.10.0 is the pinned harness build of `4449380`
(`402ad204...9236`).

1.11.0 changes how the tempo is chosen (six rules), moves a grid a quarter late a quarter earlier, and adds the
`tempo_min` and `tempo_max` options, which are unset by default. No output key is added, removed or renamed. FiLL's
two last commits (`900ac7d`, `b53aeac`, a read at a third) do not act under `tempo_prior=none`.

## Gate 1: the harness, no net regression (MEASURED)

With `tempo_prior=none`, 1.11.0 against 1.10.0, both `hpss` modes. Corpus: **0 of 61 files differ** in any key but
`version`. Library, 491 files, scored against the warps:

| mode | files differing (of which in the octave keys only) | BPM exact: fixed / broken | exact McNemar p |
|---|---|---|---|
| no `hpss` | 15 (3) | 6 / 0 | 0.031 |
| `hpss=1` (crateside's) | 10 (2) | **3 / 0** | 0.25 |

Nothing that was right is wrong. The reads of *Lollipop*, *How Low* and *Morgan Stop* go from a triplet to half the
warp's tempo, and *Apple Shampoo*'s grid goes from -276 ms to +7 ms.

## Gate 2: the output contract

**2a, the parser (MEASURED here).** The release binary (`735ee5d7...`), crateside's exact command
(`beatdetect=hpss=1:tempo_prior=none,ametadata=mode=print:file=-`, stdout), on 20 library sources drawn at random from
`source-index.json` (seed 20261224): the whole file and a 30 s window from 30 s each, 40 captures, all exit 0 and all
reading version `1.11.0`. The real `BeatReader` then read those 20 sources whole and by window with the release binary
(gate 3). The release's own final frame (a synthetic 120 BPM click track, 40 s, through the same command) is now the
fixture `beatdetect-1.11.0-final-frame.txt` and the test `The_final_frame_printed_by_the_1_11_0_release_is_read`.

**2b, the changelog (MEASURED).** One entry is marked "Changed:" since 1.10.0, the six tempo rules. It changes `bpm`,
the grid, the beat list and the bars of the tracks it moves. It touches the auto warps and `beats.json`
(`AutoWarpGrid`, `BeatReader`: grid, downbeat, the drift flag) and the tempo shown (`TrackTempo`). The octave range it
reads in now starts at 74 BPM rather than 69.

## Gate 3: calibrated consumers (MEASURED)

The output is not identical, so the consumers were run: `BeatReader.MeasureAsync` with 1.10.0 and with 1.11.0 on the 20
random sources and the 8 sources whose `hpss=1` reading moves in gate 1, compared through `AutoWarpGrid.Of`.

- **The 20 random sources: no decision changes.** `bpm`, the drift flag (`DriftsAt` 0.1 %) and its spread, whether an
  auto warp exists, the downbeat sure (`DownbeatSureAt` 0.6), `beat_offset_ms` and `downbeat_offset_ms` are the same on
  all 20. One 30 s window's tempo differs on each of two (*Rollout*, *Being Flat*), with the spread unchanged.
- **The 8 moved sources:** the drift flag changes on none, and an auto warp exists for all 8 before and after. The
  downbeat becomes sure on four (*Lollipop*, *How Low*, *Lose Control*, *Queendom*: 0.14 to 0.33, now 1.0), and **each
  of the four is on a bar line of its warp**. No sure downbeat becomes unsure.

No decision moves away from a warp. No threshold moves.

## Gate 4

`BuiltInBuilds` moves beatdetect to `v1.11.0` on both systems. `builds.json` gets the 1.11.0 build
(`V:\Repos\beatdetect-harness\builds\1.11.0-2bb461a\ffmpeg.exe`, the release's executable) and pins it (the coordinator's step), the 1.10.0 entry
kept. Display outputs follow the pin and stored readings are read again in idle ticks (ADR 0066); the auto warp grids
that were written are not touched, nor are the maintainer's own warps.
