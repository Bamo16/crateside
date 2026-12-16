# Onsets 3: the attack's floor counts no lower than 40 dB under its peak

*Note, 2026-12-16, frozen. Amends the placement rule of
[the 2026-10-02 note](2026-10-02-transients-against-lives.md) (halfway up the rise in decibels), which was
`onsets 2`; refs [ADR 0047](../adr/0047-a-starter-warp-and-where-transients-came-from.md), where the detector
and its version are recorded with each list crateside writes.*

## Decision

`OnsetDetector.Version` is `onsets 3`. The transient is still placed halfway up its attack's rise in
decibels, but the floor of that rise is taken no lower than 40 dB under the peak
(`OnsetSettings.FloorCapDb`, 40; `null` is `onsets 2`).

## Why

A stem split from a mix is near-silent before a hit, so the floor of the rise sat far below the peak and
the halfway point landed early: on the 44 drum splits that have Live's own list, crateside's picks moved 4.35
ms (snare) and 1.45 ms (kick) between a split stem and the full stem, where Live's did not move. With the cap
the picks of one drum agree between split and full stem (0.00 ms), and sit 0 to 1 ms after Live's on snare and
kick. Instrumental and vocal stems are unchanged where their floor is within 40 dB of the peak. Hi-hats on a
split stay about 2 ms early; this rule does not fix that. Measured against Live's lists with the
beatdetect-harness study (docs 51 and 52 there).

## What it changes

- Only transient lists crateside detects itself change. Where a stem has Live's own list, Live's is read
  as before.
- A list already stored keeps its `onsets 2` stamp in `transients.json` and is not re-detected because of the
  version; it is still known as crateside's. A new list is stamped `onsets 3`.
- An auto warp crateside wrote is written again when its markers come out different, as the warp worker does
  after any change to a stem's files or siblings; a warp the user saved, or lent from a saved one, is never
  replaced.
- Measured over the 219 tempo stems with no Live list: no Warp on/off decision flips, the median marker shift is
  0 ms (p95 4 ms in the library), and the tempo moves by 0.012 BPM at most.
