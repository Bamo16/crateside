# 0124 - The player runs on the mix's timeline and keeps decoded files

- Status: Accepted
- Date: 2026-12-07
- Builds on [ADR 0094](0094-playback-is-one-file-at-a-time-in-the-browser-with-a-synthesized-click.md)
  (the player) and [ADR 0111](0111-an-added-source-is-warped-by-shifting-the-mixs-warp-by-its-measured-offset.md)
  (an added source's measured offset, rules 9 and 27). Issue #267. Example: Huey – *Pop, Lock & Drop It*
  (`zOmccz4mCBQ`), whose acappella starts 8.15 s into the mix.

## Decision

### One timeline

- The player runs on the mix's timeline. An added source with a usable *aligned* record is played at
  its measured offset (its time plus `d / sampleRate` is the timeline's), so the place, bar counter,
  loop and metronome hold across a switch. Usable is ADR 0111's rule 27, so this holds after the mix has
  left disk.
- An added source's own warp never sets the grid, saved or not.
- Where a file does not cover the timeline it is silent; the playhead and metronome go on. Audio a file
  has before the mix starts or after it ends is not heard. The timeline's length does not change on a
  switch.
- No audio file is padded or changed. The page lays the decoded file on a copy in memory the length of
  the timeline (silence before and after, the head or tail it does not share cut); the copy is dropped
  when another file sounds.

### The list

- Order: *Mix*, added sources in plan order, stems. An added source shows its label, with its lane's
  `shifted +…` as status. With no mix the default stays the first lined-up file named *Instrumental*,
  which in this order is an aligned official instrumental before a separated one; else the first
  lined-up file. A file that is not lined up is never the default. An added source with no file yet is
  not listed.
- Amended 2026-12-08: the drums warp guide is a stem like the others, listed last among them as
  *Drums* with `warp guide` as its status, wherever it is on disk (Staging, or `KeptWarpGuides` once
  the track is filed, ADR 0046). Its lane's speaker picks it. A speaker whose file is still loading
  shows the player's ring until the switch happens.
- A downloaded added source that cannot be placed is listed apart under *not lined up* with its
  reason: *measuring…* (no standing record, mix on disk), *not measured: the mix is not on disk*,
  *cut differently from the mix*, *runs at another speed*, *doesn't line up with the mix*. It plays as
  a loose file: from its own 0:00, its own length, no bar counter, metronome or loop, and no playhead
  in the warp view. Picking a lined-up file returns to the place left on the timeline; a click on the
  ruler or a lane's waveform while a loose file sounds returns to the last lined-up file at that place.
  The slim waveform still seeks within the loose file.

### Switching

- Decoded files, stems included, are kept up to 600 MB (`playback/cache.js`), least recently played
  dropped first and never the one sounding or picked; all go when the song's page is left. A held file
  is checked before use with a one-byte range request (its modified time and size); a changed one is
  decoded again. A rename is a new file name and so a new file.
- A switch to a held file is gapless: the new source starts on the audio clock exactly where the old
  one is stopped, 30 ms ahead, at the timeline position the old one has reached then; the click
  scheduler carries on with its queued clicks, so the metronome is unbroken.
- A first pick keeps the current file sounding while the picker shows the new one loading, then
  crosses over. The latest pick wins. A failed load keeps the current file and shows the failure.
  Picking while stopped does not start playback.

### Warp view

- Every lane, read-only added-source lanes included, has a speaker button lit on the file sounding;
  it does what picking the file in the list does. Clicking elsewhere on a lane does not change the audio.
- While the mix is on disk a slim *Mix* entry (name and speaker, no waveform, not selectable) sits above
  the first lane, whatever *Source* is.
- Amended 2026-12-08: when the track's own Source sample is kept (the mix copied, not separated, #232), that
  lane *is* the mix, so the slim *Mix* entry is not drawn and the Source lane's speaker plays the mix
  (it lights when *Mix* sounds). The player's list already holds one entry for that file. A track with no
  kept Source sample keeps the slim *Mix* entry above its stems, as before (`PlayableFiles.IsMixCopy`).
- A read-only added-source lane can be selected; its card shows the file's facts (clip times placed on
  the timeline for the bar reading) and *Shifted from the mix's warp by…*, without *Re-apply* or
  *Let Live analyze*. What the card is for is #266.

### Fix

`PlayableFiles.MixPathOf` fell back through every upload of the row and every Source sample, so an added
source's kept file, or its download in the working set, was served as *Mix* unshifted once the mix had
left disk (found by reading the code). An added source's upload is no longer one of the uploads the mix
is looked for under, and a Source sample that is an added source's is not the mix. *Mix* is only ever
the track's own mix.

## Measured (2026-12-07, headless Edge over the demo library)

- 7 files offered in the order above; the acappella laid on the 370 s timeline is 370 s long from a 1 s file.
- With the limit set to 1 byte only the sounding file stays; at 600 MB the three files picked stay held.
- Switching while playing: the position carried on (0.31 s then 0.76 s after 0.4 s) with no failure;
  a loose pick and the return to the timeline land where the mix was left plus the time elapsed.
- A held file fetched 0 times on a repeat pick; after its modified time moved, 1 fetch.
- A failed load left the previous file as the one sounding and the picker on it.
- That the switch is inaudible, and that the beat holds, is the maintainer's to hear; not measured.

## Consequences

- A timeline copy of an added source costs the timeline's length of memory while it sounds (about 85 MB
  for four minutes, stereo, 44.1 kHz).
- The timeline's length is the warp view's (the mix's); with no warp view, the first lined-up file's
  length plus its offset. Where the two differ the copy is rebuilt for the one in force.
