# 0128 - Premium audio is a setting, and is required before the download

- Status: Accepted. Built: decisions 1 to 15, the pages included. Amended 2026-12-30: decision 7
  measured nothing first; decisions 14 and 15 now do. Later the same day decision 14 came to adjust a
  length that differs by less than an AAC frame.
- Date: 2026-12-20
- For [#272](https://github.com/Bamo16/crateside/issues/272) (require Premium audio, pause on a bad
  session, and bring tracks below it up to it). Needs
  [StemForge #115](https://github.com/Bamo16/StemForge/issues/115) (require Premium or refuse before
  downloading, and check the session against a known track).
- Amends [ADR 0016](0016-the-download-reports-its-own-quality-and-parking-gained-a-reason.md) (the
  download reports its own quality): the two session outcomes now stop downloads, and detection no
  longer runs on a parked download. Leaves
  [ADR 0126](0126-a-swap-to-another-version-of-the-mix-carries-what-the-user-made.md) (a swap carries
  what the user made) to swaps between different videos.

## Context

ADR 0016 did nothing on `NotSignedIn` and `AccountNotPremium`, reasoning that they are "true of every
download at once", and left open whether they deserve a surface of their own.

Measured on Bamo's machine, 2026-12-20:

- 18 tracks fetched between 2026-12-10 and 2026-12-18 are recorded `AccountNotPremium`, at 130 to
  151 kbps. All 18 offer formats 141 and 774 now.
- It was not true of every download at once. On 2026-12-10 two tracks got format 141 within the same
  minute as others that did not, and three more did an hour and a half later. Why is not known.
- StemForge reads the two session outcomes from the upload's `artist` metadata. They are reliable
  when reported (326 of 326 such uploads in its corpus had Premium). The two upload outcomes are not
  reliable while the session is bad: 94 of the 226 corpus uploads without that metadata had Premium.
- For two songs, `FrsOnNxIrg8` and `VlNktqr9cYk`, formats 140, 251 and 774 each line up with 141 at a
  lag of 0 samples at three points in the song, correlation 0.997 or better.

## Decision

1. **Premium or Non-premium is one setting.** Premium is the default. Non-premium is opted into, takes
   the best audio on offer, and shows no check, pause, park or mark about quality.
2. **With Premium on, the download is asked for Premium and refuses otherwise**
   (`--require-premium`), before anything is fetched. crateside names no format and checks no file
   afterwards. Only an upload the user has accepted is fetched without it.
3. **The session is tested, not inferred.** On a shortfall StemForge resolves a known track. A bad
   session is never blamed on the upload.
4. **A bad session pauses YouTube downloads**, after one immediate retry, with a banner on every page.
   The track stays owed its download. crateside checks the session every 15 minutes, a chosen figure,
   and resumes by itself.
5. **A track refused while the session is good is a failed download**, retried under the usual strikes.
   It neither pauses nor parks.
6. **An upload with no Premium parks its track with nothing fetched**, after one more immediate try
   (the shortfall can be intermittent), so detection waits for the
   user's answer.
7. **A track below Premium is brought up to it by fetching the same video again**, when the user asks,
   for one track or all. Its stems are cut again and replaced where they are, library included, with
   warps (auto warps too), clip starts, marks and tags unchanged, once decisions 14 and 15 hold for
   every file.
8. **Its verdict stays.** Nothing is detected or judged again.
9. **A run downloads one track ahead of the one being cut**, and the old download is replaced together
   with the new stems, never before. *Stop* lets the one being cut finish and drops the one ahead. A
   track that is skipped, stopped or fails holds no new download beside old stems. A track's files
   are replaced all together or not at all: with one open in Live, none is, and *Try again* replaces
   them without another cut.
10. **A new track goes ahead of a run on the GPU.**
11. **A re-judge refused because the upload has no Premium, with the mix gone, offers *Use it anyway***
    beside the reason. Only parking offered it, and such a track is not parked.
12. **An added source fetched again later** (*Download the missing ones*) uses the answer already given
    for that source. Each use of the add form asks again.
13. **A session that cannot be told signed in from signed out** pauses until a StemForge update or
    Non-premium. A sign-in checked by hand does not end the pause.
14. **A file is replaced only by audio of the same sample rate and, once adjusted, the same sample
    count**, with a warp or without. New audio that differs by fewer than 1,024 samples (one AAC
    frame) has its end trimmed, or padded with digital silence, to the old count, losslessly and
    before it is tagged. A difference of 1,024 or more, another rate, or a lossy file of another
    length skips the track, before the cut where the new download already shows it. An adjusted file
    is checked as in decision 15, with a warp or without, so that a shift at the start cannot pass for
    a difference at the end; without a warp, one too quiet to compare is accepted when another file
    of the track was compared and fits. The held download of a track is exempt: it is crateside's own
    copy and nothing the user made stands on it.
15. **A file with a warp is replaced only by audio shown to start where the old does, to within
    0.5 ms.** Equal length does not prove it. Every 5 s window of the new file is correlated against
    the second either side of the same moment of the old one, by ADR 0111's correlation and its
    threshold (a peak 12 times the noise). The track is skipped when:
    - two confident windows in a row sit on another offset, or more than a tenth of them do;
    - fewer than three windows, or a quarter of those that are not silent, are confident (all of them
      in a file with fewer than three). An offset that cannot be measured is never taken for zero, so
      a silent stem with a warp keeps its old audio.

## Alternatives

- **Download, then check.** This is what crateside did. It leaves a poor file to be noticed and
  cleaned up.
- **Pin format 141.** It refuses an upload that offers only 774, and puts YouTube's format numbers in
  crateside.
- **Park each track on a session problem.** It asks the user the same question once per track.
- **Send the new stems to Staging, as a swap does.** A user who subscribes later would have to move
  their whole library again, for no change in any warp.

## Consequences

- An outage costs one notice instead of GPU time and judging on poor audio.
- Nothing is replaced where the old file would not reach the Recycle Bin (a network folder, a drive
  with no bin or with it turned off, a file larger than the bin): Windows deletes it there for good and
  reports success (measured on a network path, 2026-12-30).
- A replacement stopped partway is undone at the next start and then made again. One whose files were
  all in is not: a record beside each file, written before the first old copy is removed, keeps a copy
  that could not be deleted from being put back.
- The 0.5 ms is the step ADR 0111 groups windows by, not a bound on what is audible. The margin
  around it is wide (measured 2026-12-30): three uploads against their Premium downloads (two from
  format 251, one from 140) and one drum stem cut from 251 against the same from 774 sat at 0 samples
  in all 167 windows; 41 library stems (vocals, instrumentals, drums) encoded to 128 kbps AAC or Opus
  and back all fitted, 1,770 of 1,779 windows at 0 and the rest on a repeat up to a second away. Five
  stems moved by 1 ms and four pairs of different songs were all refused, with no window at 0. The
  weakest window peaked at 26 times the noise, against the threshold of 12.
- A song whose formats do not line up is left below Premium, and the page says which file and by how
  much.
- YouTube's Opus formats are trimmed to the sample and its AAC ones are padded to a whole frame, so a
  file from format 251 is a few hundred samples shorter than one from 141: 380 on `FrsOnNxIrg8`, 948
  on `nI6GP8wKJ6o`, with both starting at 0. Adjusting the end brings such a track up (measured
  2026-12-30 on both downloads: the adjusted file has the old count, the same samples up to it, and
  passes decision 15's check). Format 140 pads as 141 does (`VlNktqr9cYk`, no difference).
- Comparing takes about 20 s of CPU for each warped file, after the cut.
- Rule 8 assumes the detectors read both formats alike. The correlation suggests it; no detector was
  run to confirm it.
