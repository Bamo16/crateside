# Auto warps: how a steady track arrives warped

What crateside does today to give a staged stem a warp of its own making, and when it does not.
The aim: a track with one steady tempo arrives in Sample Staging already on Live's grid, its bars
on the track's downbeats. The user then drags the stems in, moves the clip start to the bar
where the first verse begins, and saves the default clip.

The clip start crateside writes is only a bar line near the start of the file. The default clip
saved for the library carries the user's clip start, which only they can choose; the
auto warp's job is to make that a matter of picking the right bar.

This page describes the current behavior and is edited in place whenever that changes. Why it
works this way is in the ADRs listed at the end.

## What the user is left with

The Collections below are written only for a meaning mapped to a number in Settings.

| crateside wrote | the stem's Collection | left to do by hand |
|---|---|---|
| an auto warp | Auto warp (orange) | check the bars fall on the downbeats, move the clip start to the first verse's bar, and save: in Live (Save Default Clip) or in crateside's warp view, which writes every stem of the group ([ADR 0107](adr/0107-a-warp-saved-in-crateside-is-the-maintainers-own.md)) |
| a clip with Warp off | Warp by hand (blue) | the whole warp and the clip start, in Live |
| a lent warp (a sibling's saved warp) | Warped (green) | nothing: the sibling's clip start comes with it |

## Settings

- **`Warps:AutoWarps`**, changed from Settings while crateside runs and kept in
  `warp-settings.json`, which wins over appsettings (`Warps:StarterWarps` and `starterWarps` are
  read as the same setting, [ADR 0114](adr/0114-the-starter-warp-is-renamed-the-auto-warp.md)):
  - *Off*: nothing is written, and Live analyzes the stem itself.
  - *On the grid* (the default): the marker on a beat, numbered within its bar, and the clip
    starting on the bar line.

  *Tempo only*, a marker at 0 s that only set the tempo, was removed on 2026-10-19 (ADR 0054).
- **`TempoFloor` and `TempoCeiling`**, in Settings → *Auto warps* → *Tempo range* and kept in
  `warp-settings.json`: 60 and 220 BPM by default, each from 20 to 999, the ceiling at least twice
  the floor. A steady reading's tempo is folded into them ([ADR 0123](adr/0123-an-auto-warps-tempo-is-folded-into-a-floor-and-ceiling.md)),
  and the same folded figure is the headline BPM everywhere, with auto warps Off too. A change
  applies at once to the BPM shown, and rewrites a staged auto warp on the next pass; saved warps
  and library files are not touched.
- **`Warps:LendAutomatically`**: whether a sibling's saved warp is copied without asking. When a
  stem has a warp to borrow, that always comes first, so no auto warp is written even with lending off.

## When it runs

- **A re-cut keeps the saved warp** (ADR 0103): a removed stem's sidecar is copied to `KeptWarps`
  first, and lent at handoff when no sibling on disk holds a warp, so a re-cut never falls back
  to an auto warp.
- **Get premium audio keeps the auto warp** ([ADR 0128](adr/0128-premium-audio-is-a-setting-and-is-required-before-the-download.md)):
  the same video is fetched again and each stem replaced where it is, its sidecar untouched. No
  auto warp is made anew: the beat reading of each replaced file is kept for the new audio
  (`BeatReader.Replaced`), so the pass over staging finds the same grid. Where a new file differs in
  sample count or rate, or a warped one's new audio is not shown to start where the old does, the
  track is skipped and the old files stay.
- **At handoff**, while the stems are still in the working set (`HandoffSidecars`). Each sidecar is
  written as its stem lands in staging, so a stem never sits there unanalyzed.
- **Over staging when Staging or the library changes, and every ten minutes besides**
  (`WarpLending`, [ADR 0060](adr/0060-the-file-workers-wake-on-a-change-and-the-timer-is-the-net.md)), for what changes later: a sibling saved, the
  setting changed, a stem put in staging by hand. Within a run, a stem is looked at again only
  when its files, its siblings' sidecars, or the tempo or downbeat it would be given changed;
  after a restart every stem is looked at again. Either way a stem that already holds the warp it
  would be lent, from the same sibling, or an auto warp with the same marker, is left as it is.
- **Never while Live is analyzing a stem** whose sidecar was recycled from the warp view
  (#97, showing each stem's warp in Track details).

**Order of precedence:** the user's own warp, which is never touched; then a lent warp; then
an auto warp; then a clip with Warp off. An auto warp and a Warp-off clip replace each other as the tempo
allows, and an auto warp replaces an older auto warp whose marker is numbered differently. Neither
replaces a lent warp or the user's own.

## The steps

1. **Pick the reference.** The stem is the upload's instrumental, else its kept source, else its
   karaoke (`WarpSiblings.TempoSources`); every stem of the upload is timed from this one stem, so
   all get the same tempo and marker, and Live can edit them together. No such stem: no auto warp.
   The beats are read on the upload's source on disk (the working set's download or the kept
   sample, from `source-index.json`) when there is one, else on that stem
   (`BeatReader.ReferenceFor`, [ADR 0065](adr/0065-the-starter-warps-beats-are-read-on-the-source.md)).
2. **Read the reference's tempo with beatdetect.** The pinned build (`builds.json`, which holds the
   built-in v1.11.0 release unless the user pinned another, [ADR 0093](adr/0093-the-filter-builds-are-fetched-by-pin-on-first-run.md)) runs `beatdetect=hpss=1` over the whole file, then over each full 30 s of it
   (`BeatReader`). Each file's reading is kept until that file changes, so a new reference (a source
   where the instrumental was) is read once, and one that falls back is read by its own. A reading from an older build than
   the pin is used until the beat worker reads the file again, which it does once every file with
   no reading has one (`BeatReader.ToRead`).
3. **Gate on the reading** (`TrackTempo.AutoWarpBpm`), as read: steps 3 to 7 work at the reading's
   own tempo, and the fold in step 8 comes after. No auto warp when:
   - **it drifts**: the 30 s windows in their majority octave spread 0.1% or more (interquartile range
     over median); or
   - there is no reading.

   Fewer than three windows in one octave cannot show drift, so they pass this gate. The check in
   step 6 still applies. beatdetect's own `tempo_wander` and tempo segments are not used: on the
   library they refused steady tracks the check in step 6 passes, and caught nothing it misses
   (ADR 0048).
4. **Get the reference stem's transients.** Live's, when that stem has a Live analysis, else
   crateside's own onset detector (`SidecarWriter.TransientsFor`), whose list is kept for the file
   until it or the detector's version changes (`DetectedTransients`), and which marks nothing whose
   attack never reaches −50 dBFS, so a silent stem has none and gets no beat. It places each transient halfway up its attack's rise in decibels, with the floor of the
   rise no lower than 40 dB under the peak (`onsets 3`, [note](notes/2026-12-16-onsets-3-floor-cap.md)).
5. **Refine the tempo** on the louder half of those transients: the tempo within ±0.06 BPM of the
   reading, in steps of 0.0005, that best fits them to a 16th-note grid (`GridCheck.Refine`). This
   needs 32 or more transients; with fewer, the reading's tempo is used.
6. **Check that one tempo holds** (`SidecarWriter.Holds`). Lay the louder transients against the
   refined tempo in 10 s windows (`GridCheck.Against`). All three must be true:
   - at least 6 windows;
   - no step, where the offset jumps 15 ms or more and stays there;
   - every 30 s block's average offset within **10 ms** of every other's.

   A stem that fails gets a clip with Warp off.
7. **Place the marker.** Fold the transients onto one beat at the refined tempo, louder ones
   weighted to the fourth power, and take the peak within half a 16th of the reading's beat
   (`beat_offset_ms`, carried in `AutoWarpGrid.BeatSeconds`; `GridCheck.FirstBeat`). The reading
   picks which 16th is the beat, and the transients place the marker precisely within it. A reading
   with no beat leaves the whole fold to choose. That is the first beat in the file, at most one beat
   from its start. With fewer than 32 transients no beat is placed, and the stem gets a clip with
   Warp off.
8. **Fold the tempo into the range** (`TempoFold`, `AutoWarpGrid.Factor`). The refined tempo is
   doubled while it is under the floor and halved while it is over the ceiling; a tempo on a limit
   stays. This is the tempo the marker is written at. Doubling keeps every beat of the reading on a
   beat, so the marker stays where step 7 put it. Halving drops every other beat: when the
   downbeat is sure (below) the marker moves to the nearest later beat that keeps it, and
   otherwise stays on the beat step 7 placed, which may be the off-beat. A drifting reading is
   never folded, and the range never decides whether a track gets an auto warp.
9. **Number the marker's beat in its bar** (`AutoWarpGrid`, `SidecarWriter.AutoWarp`). Bar lines
   are every fourth beat from beat 0. When the reading's `downbeat_confidence` is 0.6 or more (1.4.0's scale, the same on 1.5.0; 0.03 on 1.3.x), in
   bars of four, the marker is the beat it falls on counting from beatdetect's downbeat: 0 to 3, so
   a pickup makes it 1, 2 or 3 (counted in the folded tempo's beats). Otherwise the marker is beat
   0, a downbeat. On the library this puts
   the bar right on 66% of steady tracks, against 52% for the marker always as a downbeat (ADR 0054).
10. **Write the sidecar** for each stem (`SidecarWriter.AutoWarp`):
   - the marker, plus Live's hidden marker 1/32 of a beat later;
   - the clip from beat 0, the bar line at or before the marker, to the end of the file, looping
     off. That bar line is usually before the audio starts;
   - the stem's own waveform and transients;
   - its clip gain to the loudness target (ADR 0059);
   - its color by kind.

   The stem goes in its Collection (table above). `written-warps.json` records, beside the sidecar,
   how the auto warp was made (`WrittenAutoWarp`): the tempo written and the reading's, the fold
   (doubled or halved, and the floor or ceiling in force), the marker in
   seconds and its beat, the reading's beat and downbeat with its confidence and the gate in force,
   where the beat came from (the reading's 16th placed by the fold, or the fold alone), and how the
   bar was numbered (the reading's downbeat, or beat 0 and why). The stem's warp card on the song
   page shows it as one line, its beats numbered from 1 as Live's ruler numbers them: "marker on
   beat 1: downbeat confidence 0.32 under 0.6, so beat 1 (beatdetect said beat 3)". A folded warp's
   line leads with the fold: "read 53.35, doubled to 106.70 (below the 60 BPM floor); marker on beat
   1: …", and a halved one without a sure downbeat ends "so beat 1, which may be the off-beat". The API returns
   it under the stem's `warp.written.autoWarp`. Auto warps written before 2026-11-01 have none.

## When it does not apply

| situation | what the stem gets |
|---|---|
| `AutoWarps` is *Off* | nothing; Live analyzes it |
| a sibling holds a saved warp | the lent warp, or nothing if lending is off |
| no instrumental, kept source or karaoke stem | Warp off |
| no reading yet | Warp off, until a reading arrives |
| the windows drift | Warp off |
| one tempo does not hold within 10 ms, or has a step | Warp off |
| too few transients to place a beat (under 32) | Warp off |
| the user already saved a warp | untouched |

Every Warp-off clip records which row of this table sent it there (`warpOffBecause` in
`written-warps.json`, shown on the stem's warp card and under `warp.written` in the API), so a
clip written since [ADR 0110](adr/0110-a-warp-off-clip-says-why-and-a-later-stage-clears-an-earlier-parking.md)
never leaves the question open. No gate reads beatdetect's confidence.

About one steady track in eight fails the 10 ms check. On the library, 345 of 394 steady warps
pass it (MEASURED, ADR 0048).

## Known issues

- **The marker lands a 16th or half a beat off on about one steady track in thirty** (13 of 303 on
  the library, 9 of the 233 where one tempo holds; ADR 0054, 2026-10-30), where beatdetect's own
  beat is off. The 10 ms check cannot see it, since it measures phase within a 16th. The marker is
  moved by hand.

- **The bar line falls on the downbeat on about two thirds of steady tracks** (251 of the 382 read
  at the right tempo, ADR 0054). On the rest the beats are right but the bar starts on another
  beat: the downbeat is a guess under the gate (measured on 1.3.x at 0.03), and misplaced on one in five above it. The
  marker's beat is then renumbered in Live, a quick fix.
- **The downbeat comes from the source, else the instrumental.** The drum stem gave a surer one on GYARI –
  *アカリがやってきたぞっ* (*Akari ga Yattekita zo*) (0.078 against 0.002), but over 42 kept drum
  stems it was less sure and no more often right (ADR 0054).
- **A clip that starts before the audio** has not yet been opened in Live from an auto warp. The first
  one written is to be checked there. The warp view has no place on its ruler for that clip start;
  edit mode draws the grip anyway, dimmed, at the marker's bar (DESIGN.md, Editing the warp).

## A swap to another version of the mix carries the clip start

*Swap source* measures the new file against the current mix first and asks. The measurement
runs on its own, shown as downloading and then measuring, so the user can leave the page and come
back to find it, or its result, waiting. On **Align and carry**
(and when the user's saved warp is the auto warp it was saved over, to within one sample, with only
the clip start moved), the new file's auto warp is made from the new file as always, and the clip
start is carried onto it. While the swap waits for the answer, the new file is a read-only lane
in the warp view ("New file (swap)") at its measured offset, as an aligned added source is, with
its own entry in the player, so it can be heard against the mix. It goes when the prompt closes
(*Align and carry*, *Swap without carrying*, *Cancel*, or a changed URL), and a new file that does not line up
is offered in the player but has no lane. The measured file is deleted then, and the separation
downloads the new upload again. The clip start is carried like this:

- The clip start's old moment is moved by the offset of the **run** of the measurement that covers
  it (the new file's time is the old time less that run's offset). A moment no run covers is not
  carried, and the track says so.
- The carried moment then takes the **bar line of the new auto warp nearest it**, written as the
  clip start of every new stem's auto warp when the stems are handed off. When no bar line lies
  within a quarter of a beat, the clip start stays at beat 0 and the track says why: the new grid
  disagrees about where the bars are.
- A saved warp with markers the user moved is carried marker by marker instead, and only when every
  marker lies inside a run; that warp is lent to the new stems as a sibling's would be. See
  [ADR 0126](adr/0126-a-swap-to-another-version-of-the-mix-carries-what-the-user-made.md).

## History

- [ADR 0126](adr/0126-a-swap-to-another-version-of-the-mix-carries-what-the-user-made.md): a swap
  carries the clip start (and a hand warp) onto the new file's stems
- [ADR 0047](adr/0047-a-starter-warp-and-where-transients-came-from.md): the auto warp
- [ADR 0048](adr/0048-stems-arrive-in-staging-already-warped.md): written at handoff, at
  crateside's own tempo; the 10 ms check; beatdetect's moving flag dropped
- [ADR 0050](adr/0050-a-warp-shows-as-itself-and-is-vouched-for-by-its-grid.md): the refined tempo
- [ADR 0054](adr/0054-a-starter-warps-marker-sits-on-a-beat-the-loud-transients-place.md): the
  marker on a beat, numbered from the downbeat; beatdetect's beat picks the 16th (2026-10-30)
- [ADR 0058](adr/0058-a-staged-stem-shows-its-state-in-live.md): Collections
- [ADR 0059](adr/0059-a-sample-arrives-at-one-loudness.md): clip gain, and Warp off when there is
  no auto warp
- [ADR 0091](adr/0091-a-saved-clip-with-warp-off-carries-the-marker-pair-live-writes.md): the Warp
  off clip carries Live's marker pair, or Live crashes (2026-11-10)
- [ADR 0110](adr/0110-a-warp-off-clip-says-why-and-a-later-stage-clears-an-earlier-parking.md): a
  Warp-off clip records its reason (2026-11-20)
- [ADR 0065](adr/0065-the-starter-warps-beats-are-read-on-the-source.md): beatdetect reads the
  source, else the instrumental
- [ADR 0123](adr/0123-an-auto-warps-tempo-is-folded-into-a-floor-and-ceiling.md): the tempo folded
  into a floor and ceiling (2026-12-07)
