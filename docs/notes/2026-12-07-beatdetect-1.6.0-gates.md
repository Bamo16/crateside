# beatdetect 1.6.0 against the four gates

*Note, 2026-12-07, frozen. Applies [ADR 0108](../adr/0108-a-new-detector-build-is-adopted-by-a-fixed-check.md)
to the 1.6.0 release of NoMercy's `beatdetect` filter ([FiLL's source](https://forgejo.phillippepelzer.me/FiLL/ffmpeg-beatdetect)),
against the pinned 1.5.0. All four gates pass, and `BuiltInBuilds` and the maintainer's pin move to 1.6.0.
Gates 1 to 3 were measured by beatdetect-harness, in its
[report 38](https://github.com/Bamo16/beatdetect-harness/blob/main/docs/38_adr-0108-gates-for-beatdetect-1.6.0_2026-12-07.md);
the numbers here are its.*

## The build

Release `v1.6.0` (`ecc09e7`), archive `ffmpeg-9.0-NoMercy-beatdetect-v1.6.0.zip`, sha256 `61e1a333…` as in the
release's `SHA256SUMS.txt` (checked against the downloaded zip). Its Windows executable is `62c9986e…` and its
Linux one `dc8d6ea8…`, both hashed from the unpacked archive. The harness measured its own build of the same
source (`builds/1.6.0-0f9852a`, `cdbe1f1b…`; `git diff 0f9852a ecc09e7 -- src` is empty), so the release binary's
hash differs. 1.5.0 is `44480365…`, the pinned release.

1.6.0 adds `barsN` and `bars_confidence`, written only with `beats=1`, and changes nothing else.

## Gate 1: the harness, no net regression (MEASURED)

Nothing moves, so there is no file fixed or broken:

| check | files | 1.5.0 key that differs (`version` aside) | fixed / broken |
|---|---|---|---|
| library, `0f9852a` against the 12-02 1.5.0 run | 479, plus La Mer by hand | 0 of 254 | 0 / 0 |
| library, the 12-05 export, paired scoring | 491 | 0; only `barsN`/`bars_confidence` added | 0 / 0 |
| corpus, 2 arms | 43 x 2 | 0; the new keys only on the `beats=1` arm | 0 / 0 |
| corpus tracks added since (Mushrooms, Kajioh, Sona, Weapons Factory) | 4 | 0 | 0 / 0 |

## Gate 2: the output contract (MEASURED)

- **The changelog** has one entry since 1.5.0, **Added** (`barsN`, `bars_confidence`, with `beats=1`), and no
  "Changed:" entry. crateside runs `beatdetect=hpss=1` without `beats=1` (`BeatReader.cs`), so it never
  receives the new keys.
- **Parser.** Captured with crateside's exact command from both builds on four corpus sources, whole file and the
  windows at 0 s and 60 s (12 captures per build): byte-identical but the `version` line. A throwaway test fed
  every capture to `BeatReader.Parse` and found 1.6.0's parse equal to 1.5.0's field for field (the
  `Crateside.Tests.Beats` namespace, 33 of 33). The release binary's own final frame (a synthetic click track
  through `beatdetect=hpss=1`) is now the fixture `beatdetect-1.6.0-final-frame.txt` and the test
  `The_final_frame_printed_by_the_1_6_0_release_is_read_and_its_new_keys_are_tolerated`.

## Gate 3: calibrated consumers (MEASURED)

The drift flag (`BeatReading.DriftsAt` 0.1 % over 30 s windows) and the auto warp grid
(`AutoWarpGrids`, `DownbeatSureAt` 0.6), with `TrackTempo`'s `VouchedSpread` 0.02 and `ReadingDisagreesAt` 0.01.
Every figure they read (`bpm`, `beat_interval_ms`, `beat_offset_ms`, `downbeat_offset_ms`, `downbeat_confidence`,
`beats_per_bar`, `tempo_spread`, `tempo_wander`, candidates, segments) is identical between the builds: on the 12
window and whole-file captures, on 24 library sources drawn at random (seed 20261207) read whole with `hpss=1`
(stdout byte-identical but `version`), and on every library file of the gate 1 runs. Nothing to re-check.

## Gate 4

`BuiltInBuilds` moves beatdetect to `v1.6.0` on both systems and `builds.json` gets the 1.6.0 build
(`V:\Repos\beatdetect-harness\builds\1.6.0-ecc09e7\ffmpeg.exe`, the release's executable) and pins it, the 1.5.0
entry kept. Adopting it changes no reading crateside keeps; 1.7.0 is the build that would.
