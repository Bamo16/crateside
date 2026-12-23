# 0125 - A merged instrumental takes the source where the vocal is silent

- Status: Proposed
- Date: 2026-12-08
- Builds what [ADR 0022](0022-an-adopted-sample-is-a-file-crateside-did-not-make.md) left out
  ("Building the merged file") and amends its definition of an adopted sample. Issue
  [#39](https://github.com/Bamo16/crateside/issues/39).

## Context

A separated instrumental can lose part of the backing: on Fox Stevenson – *Bring A Coat*
(`kGpBZV9rbYs`) StemForge's `Instrumental - Full` dropped guitar and piano. Bamo built the fix by
hand in Ableton: the source wherever the vocal is silent, the instrumental, lifted to the source's
level, everywhere else. #39 asks crateside to build that file.

Everything below was measured on 2026-12-08 with a prototype outside the repo, on the hand-made
*Bring A Coat* merge and on 15 tracks that have the source, `Vocal - Full` and
`Instrumental - Full` on disk. Each claim says whether it is measured or chosen.

## Decision

### Which stretches take the source

- **A frame is vocal-silent** when the `Vocal - Full` stem, mixed to mono in 50 ms frames, is
  below -45 dBFS or 35 dB under its own 90th percentile, whichever is lower. The threshold
  landed between -48 and -54 dBFS on the 15 tracks. *Chosen* in #39's first measurement, and
  *measured* to agree with the hand merge (below).
- **A stretch is a run of 2 s or more**, trimmed by 0.1 s at each end so a join never sits on the
  vocal's first or last frame. Shorter gaps between phrases stay instrumental: the hand merge used
  two 0.35 s gaps, and there the source and the instrumental differ by only about -46 dB, so
  nothing audible is lost. *Chosen.*
- **A stretch takes the source even where the instrumental itself is silent** (a fade-out, a
  tail). The prototype first required an audible instrumental and so missed the last 3.4 s of
  *Bring A Coat*, the only real disagreement with the hand merge.

### One gain per track

- **The gain is one least-squares fit of the instrumental onto the source**, over every
  vocal-silent sample where the instrumental is audible (frames above -60 dBFS), fitted twice:
  the second fit uses only the stretches whose residual after the first is below -30 dB, so a
  stretch where the two differ (see *Flagged stretches*) does not pull it. On Delta Heavy –
  *White Flag* (`wpf8JgkOrnQ`) the single fit read +3.62 dB and the second +3.51 dB.
- **No gain curve.** Across the stretches that null, the gain varied by at most 0.01 dB within
  each of the 14 tracks with a stretch (*measured*). Between tracks it ran from +0.92 to +4.93 dB, so it is measured
  per track.
- *Measured* on six tracks: every `Instrumental - Full` peaks at exactly -0.92 dBFS, so the
  offset is most likely StemForge's peak normalisation (*guessed*, not checked in StemForge).

### Built at the instrumental's level

The source is lowered by the gain, and the instrumental is left alone. Lifting the instrumental
to the source, as the hand merge did, clips: the gained instrumental peaks 2 to 4 dB over full
scale on every track measured except one. Lowering the source keeps the merge's peak at the
instrumental's -0.92 dBFS, and the merge plays at the same level as the `Instrumental - Full`
beside it.

### Joins

**A 50 ms linear crossfade, inside the stretch.** Linear (equal gain) because both sides are the
same audio within the stretch: an equal-power fade would bump correlated signals by 3 dB. In the
hand merge the joins from instrumental to source are cuts of 2 to 6 ms. The length is not
critical: a join sits in vocal silence, where the two sides differ by -30 dB or less except on a
flagged stretch, and 50 ms is short enough not to smear a drum hit there. *Chosen.*

### Flagged stretches

A vocal-silent stretch where the source still holds something the instrumental lacks is
**flagged**. It is one of two things the numbers cannot tell apart: **bleed** (a vocal the
separator missed, so the vocal stem reads silent while the source sings) or **a dropped part**
(guitar, pad, reverb the separator lost: the reason the merge exists).

- **The sign**: the source minus the gain-matched instrumental, in 300 to 4000 Hz, over each 1 s
  window, against the source in the same band. A stretch is flagged when any window is above
  -30 dB. Windows more than 50 dB under the track's loudest are ignored, which keeps fade-out
  tails from flagging. *Chosen*, on these numbers:
  - 7 of the 15 tracks have no flagged stretch (one of them no stretch at all), and their
    stretches null to between -55 and -62 dB. On them the merge is the instrumental: it changes
    nothing audible.
  - The flags were Delta Heavy's intro (0-16 s, residual -2.5 dB at its worst second), bridge
    (-17.6 dB) and end (-6.8 dB); 1991 & TW3LVE – *Icarus* (`uBWwoEPUNW0`) at 51-55 s (-8.9 dB)
    and 75-80 s (-14.9 dB); 2 Unlimited – *Get Ready* (`q8XQRfTgaCE`) at 134-171 s (-5.8 dB);
    Adele – *Rolling in the Deep* (`x9Qv47HpEqw`) in its intro (-7.0 dB); 1991 – *If Only*
    (`1zngHiQwyLk`) in its last 2.5 s, where the instrumental is silent and the source is not;
    and five more between -18 and -30 dB on three tracks.
  - A spectral "does the residual look like the vocal stem" score was tried and did not separate
    anything (every flag within ±0.2). It is not shipped.
- **So the merge is worth building only where there is a flag, and every flag needs a human.**
  The flagged stretches are where the merge differs from the instrumental, and whether that
  difference is a voice is a listening question.

### Shape: a button on the song page, with the flags reviewed before the file is written

- **A button, not a stage.** Shown when the track has its separation source on disk (the source
  index), a `Vocal - Full` and an `Instrumental - Full`. It runs on the CPU for a few seconds,
  spends no GPU or Claude quota, and is not queued.
- **`Instrumental - Full` and `Vocal - Full` only.** Other presets are not offered until there
  is a track that needs them.
- **The button first plans**: the stretches, the gain, and the flagged stretches. Then:
  - *Nothing to merge*: no stretch of 2 s (Kreayshawn – *Gucci Gucci*, `luP5bpqhrcE`).
  - *Nothing to restore*: no flagged stretch. The merge would be the instrumental, so it is not
    built.
  - *The stems do not line up with the source*: no stretch nulls below -30 dB, which is what a
    swapped or re-downloaded source of a different master looks like. Refused.
  - Otherwise **each flagged stretch is listed** with its position (seconds, and bars when the
    instrumental is warped), its worst residual, and two things to play: the merge over that
    stretch, and *what the source adds* there (the residual, normalised so it can be heard).
    Each takes **source** or **instrumental**, and there is no default: the file is written only
    once every flag has a choice. Unflagged stretches always take the source.
- **An automatic stage is a later decision**, taken when ten merged tracks have been reviewed
  and the flag's -30 dB line has held (no unflagged stretch heard as bleed, the flagged ones
  worth asking about). Until then the review is the product.

### The file

- **Named `<artist> - <title> (Instrumental - Merged).flac`**, label `Instrumental - Merged`,
  type Instrumental. Not the hand merge's "Instrumental - Mix": "mix" already names the source in
  this repo (the mix's timeline,
  [ADR 0124](0124-the-player-runs-on-the-mixs-timeline-and-keeps-decoded-files.md)). The hand
  merge keeps its name.
- **Written beside the `Instrumental - Full` it was built from**, in Staging or the library,
  as [ADR 0022](0022-an-adopted-sample-is-a-file-crateside-did-not-make.md) adopts a file where
  it is. It shares that stem's timeline sample for sample, so it takes that stem's warp at a zero
  offset, through [ADR 0111](0111-an-added-source-is-warped-by-shifting-the-mixs-warp-by-its-measured-offset.md)'s
  shifted-warp path. With no warp there, it waits in Staging like any sample.
- **It is an adopted sample.** It carries the `crateside/` comment of ADR 0022 and joins the stem
  plan under its label, so a re-cut never removes it. This amends ADR 0022's definition: an
  adopted sample is a file crateside took in **or built from choices only the maintainer made**.
  The property that matters is the same: once the source has left the working set and the
  choices are gone, nothing can make the file again. The choices are not stored.
- **Building again replaces it** after a confirm, the old file going to the recycle bin
  (ADR 0022, *A re-cut recycles*). `Instrumental - Full` is never removed by the merge; dropping
  it from the plan is the maintainer's own edit.

## Checked against the hand merge

*Bring A Coat* has no `Instrumental - Full` on disk any more (its plan kept the vocal and the
hand merge), so the null test used the source minus `Vocal - Full` as a stand-in instrumental.
The hand merge also drops a sample about every half second (276 drops, ending 38 samples behind
the source: Ableton's export), so it was compared block by block at the measured lag, leaving out
the blocks with a drop.

- **Stretch choice: 98.4 % of frames agree.** Where both chose the source, the merge and the
  hand merge are identical (residual -132 dB). The only disagreements are the two 0.35 s gaps
  above, about -46 dB apart. Edges agree to within 0.25 s.
- **Overall null: -30 dB**, set by the stand-in. Where the hand merge used the instrumental, the
  stand-in fits it at +0.03 dB but only to -24 dB, which is how far source-minus-vocal is from a
  real separated instrumental. The gain itself (0.81 dB by hand) cannot be checked without the
  stem.
- **The joins are not the difference**: on the instrumental-to-source side the hand merge cuts in
  2 to 6 ms, and either way a join sits in vocal silence.

## Consequences

- About half of tracks get nothing from this. On 7 of 15 the instrumental already holds
  everything the source holds in the vocal gaps, and the button will say so.
- The flag line (-30 dB) and the run length are first readings. The maintainer's verdicts on the
  listening set of 2026-12-08 and on the first reviewed merges are what move them.
- A fixture can prove the arithmetic, but only a listener can prove a flag. The tests check the
  first; the review panel exists for the second.

## The flag line against three hand merges (2026-12-23)

The line stays at -30 dB. The plan was compared, without writing a merge, with three hand-made
merges: which parts of each came from the source was read off the audio, 50 ms at a time
(*measured*). The worst value is the flag's own reading for that stretch.

| Track | Plan stretches the hand merge took from the source (worst, dB) | Plan stretches it left instrumental (worst, dB) |
|---|---|---|
| Fox Stevenson – *Bring A Coat* | three, not readable: `Instrumental - Full` is gone | -36.8, -42.7 |
| High Contrast – *Questions* | none | -46.0, -43.2, -0.1 |
| Rob Zombie – *Superbeast* | -56.6, -24.9, -37.4, -49.0, -55.8, -44.7 | none |

- **No value separates the two columns.** *Superbeast* takes the source where it cannot be heard
  to differ (-56.6 dB), and *Questions* leaves out a tail the instrumental lacks altogether
  (-0.1 dB). A hand choice of the source is not evidence that the stretch needed it.
- -30 dB flags *Superbeast*'s one outlying stretch (-24.9 dB) and nothing on the other two that
  was taken from the source.
- *Bring A Coat*'s two values come from the instrumental the hand merge holds there, with its
  dropped samples undone. The source minus the vocal stem cannot stand in for it in this check:
  it reads the vocal stem, not what the separator lost, and flags the first of the two at -29.9 dB.
- The listening set of 2026-12-08 was never answered and has been deleted.
