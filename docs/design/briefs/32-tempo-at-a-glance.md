# crateside: tempo at a glance, the BPM figure and the tempo labels

Issue: #243 (the BPM figure: decimals, `~` and colour readable at a glance), #244 (tempo labels: how many
tempos, and played or steady)

For Bamo to review, then a Claude Design round (the text under *Handoff for Claude Design* is what goes
in), then one build agent. Related: the Tracks row chips [#226] (the 150 px notes column this fills),
the tempo tags' label [#245] (`≈87 · 174`; not designed here). Files: `Crateside.Core/Tempo/TempoFormat.cs`
(the figure, the note, the flag), `Tempo/TrackTempo.cs` (`IsVouched`, `Drifts`, `ChangesTempo`,
`PartChanges`), `Ableton/WarpTempo.cs` (bars, runs, `TempoShape`), `Components/TempoFigure.razor`,
`Pages/Tracks.razor(.css)`, `Pages/Song.razor`, `Components/TempoStrip.razor`.

All counts are the library as of 2026-12-02 17:04 (711 rows, 627 of them with Bamo's warp), from the
running app's `/api/tracks?filter=All` and every warp's sidecar read bar by bar. How they were made is at
the end.

## Problem

The figure carries five signals: two decimals or none, a `~`, weight, colour, and a pennant. After weeks
of use Bamo reads the colour and not the rest. The tempo chips have three texts, two of which
(`changes tempo`, `part changes tempo`) only mean something to someone who has read `TrackTempo`, and the
measurements below show they are also wrong on a third of the rows that carry them.

## The figure today (#243)

| look in the cell | what it means | rows |
|---|---|---|
| `128`, bold | your warp, exact; or crateside's reading, exact | 342 warps, 20 readings |
| `121.29`, bold | the same, not a whole number | 184 warps, 15 readings |
| `~72`, regular | approximate, for any of seven reasons: the warp drifts (45), its grid steps (30), it is off its tempo (22, with a pennant), too few transients to check (4), the reading is not tight (18), the reading drifts (6), read from the full mix (15) | 140 |
| grey `~97` | the ledger's estimate | 10 |
| amber, any of the above | the row is ready to warp | 48 |

Why it does not read: **`128` and `~128` are one character apart and `128` and `128.02` mean the same
thing**, so the decimals and the tilde split one fact (exact or not) across three looks. The tilde then
covers seven causes, and the colour is not quite "warped or not": 26 rows with no warp of Bamo's (15 parked
rows read from the full mix, 11 ready to move with only a reading) are drawn like warped ones.

## Decided: the figure

1. **Exact always has two decimals, as Live's tempo field does: `128.00`, `121.29`.** Not exact is `~`
   and a whole number: `~128`. One fact, two shapes that cannot be confused. This reverses ADR 0049's
   "`128`, never `128.00`" (see *For Bamo to confirm*). The column already reserves the `.00` slot.
2. **The colour says where the figure comes from**: normal text is your warp; amber is not warped and
   your turn (ready to warp); dim is not warped and not your turn (parked, ready to move on a reading, from
   the full mix, or the ledger's estimate).
3. **Why a figure is not exact is said by the thing next to it, not by the figure**: the tempo chip
   (drifts), the pennant (off its tempo), and the hover (the rest). The hover is today's note, one line.
4. **A drifting track is never exact**, including the 9 that are labelled Mostly steady today and shown
   as exact (below).
5. **A track with two or more tempos shows the tempo of the section holding the most bars**: exact for a
   steady one, `~` for a drifting one. This changes the figure of the two drifting ones: *Pink Floyd -
   Money* goes from `~130` (the median bar, which is neither section) to `~136`.

### Each case as it shows, one line each (ask 1)

| cell | means | do | rows after |
|---|---|---|---|
| `128.00`, `119.50` | your warp, exact | type it into Live as it is | 516 |
| `~72` | your warp, steady, but crateside can't vouch for the hundredths: the grid steps partway, or too little to check against | hover says which; a step wants a marker where it jumps | 34 |
| `~126` ⚑ | your warp runs off the audio's tempo (⚑ filled: 10 ms or more by the end) | true it up from Off its tempo | 22 |
| `120.00`, no mark | your warp holds against the transients, but crateside's reading differs by 0.01 or more (*Mr. Oizo - Being Flat*, read 119.99); the hover says so | nothing; the grid is the check that counts | 1 |
| `~81` + `drifts 5%` | your warp of a track played without a click | nothing to type; it is warped through | 54 |
| amber `177.97` | not warped, your turn; crateside's reading is exact | type it, one marker | 33 |
| amber `~84` | not warped, your turn; the reading is rough or drifts | warp by ear | 15 |
| dim `~97`, dim `145.32` | not warped, not your turn | nothing from this row | 36 |

## Tempo labels today (#244)

`drifts N%` on 51 rows, `changes tempo` on 14 (two or more straight runs at different tempos),
`part changes tempo` on 18 (one straight run and anything else). Measured against the warps:

- **9 of the 32 "changes" rows are tracks played without a click**, which got a straight 8-bar run by
  chance: *Culture Club - Karma Chameleon* (8 straight bars of 183), *Madonna - Material Girl* (8 of 120),
  *The Who - Eminence Front* (8 of 90), *Spiderbait - Black Betty*, *Faith No More - Epic*, *SEGA SOUND
  TEAM - Let's Go Away*, *Sublime - What I Got*, *JVKE - golden hour*, *Yellowcard - Ocean Avenue*. They
  also show an exact figure.
- **4 "changes tempo" rows are one tempo with splices**: *New Order - Blue Monday* (130.41 / 130.57 /
  130.83, 0.3% apart; harness docs/25), *Harry Styles - Watermelon Sugar* (95.00 / 95.50), *D12 - Purple
  Pills*, *Sophie Ellis-Bextor - Murder On The Dancefloor* (0.1%).
- **8 "part changes tempo" rows are one steady tempo with a short intro, outro or break**: *Adele - Someone
  Like You* (4 bars), *Andromedik - Oblivion* (a 14-bar intro ramping up), *GYARI - Channel Touroku*,
  *Lil Jon - Get Low*, and four with a few loose bars.
- **The drift % counts endings**: *Billy Joel - Piano Man* says `drifts 51%` because its last four bars
  slow to half; it wanders 5%. Likewise *Steve Perry - Oh Sherrie* 48%, *The Hives* 34%.

## Measured: where drift ends and a tempo change starts

A warp's bar lines are tested as ADR 0038 does: a **straight run** is 8 or more audible bars whose bar
lines sit within 3 ms of one line. Bars outside a straight run are **drifting** bars.

- **Played or steady separates cleanly on the share of straight bars.** Every warp has 54% or more of its
  bars straight, or 28% or fewer. 45 Drifting warps have 0%; the 9 above have 7 to 28%; the next is
  *M.Sasuke - GG EZ* at 54%, then *Muse - Time is Running Out* 65%. Looser lines do not help: at 10 ms,
  four Drifting warps (*Eddy Grant - Electric Avenue* 76%, *Technotronic - Pump Up The Jam* 81%) pass as
  steady. The harness agrees from the audio: on the nine corpus tracks Bamo marked beat by beat, drum hits
  sit p90 16.4 ms off a line through nine neighbours, against 7.4 ms on 25 steady tracks (docs/26); all
  nine are "drifts" under this rule.
- **How far a drifting track wanders**, slowest against fastest 16-bar stretch (median of its bars):
  *Led Zeppelin - Fool in the Rain* 8.9%, *The Cranberries - Zombie* 6.6% (it speeds up from ~83 to ~88
  and stays there), *Billy Joel - Piano Man* 5.4%, *The Hives* 5.3%, 48 others under 5.2%. **The
  smallest real change in a drifting track is 14.2%**: *Pink Floyd - Money*, its 7/4 verses at ~125 and
  the faster solo at ~136. *Group X - Jonny Poopoopants* 26.7%.
- **Steady sections either differ by under 1% (splices) or by 9% or more (real changes)**: *Snail's House
  - Warp Star* 174 → 158 (9.2%), *Travis Scott - SICKO MODE* 139 → 155 (10.2%), *Billie Eilish - bad guy*
  135 → 120, *Beck - Dreams* 114 → 101, *Jamie Paige - BIRDBRAIN* 160 → 129, *Laur - Sound Chimera* and
  *ReeK - Deity Mode* (27%). Nothing falls between 0.6% and 9%.
- **How long a different tempo holds**: real sections 17 to 98 bars (*Beck* 17, *bad guy* and *SICKO MODE*
  19, *BIRDBRAIN* 22, *Deity Mode* 28, *Laur* 43); intros, outros and breaks 4 to 14 (*Andromedik* 14,
  *Deity Mode*'s outro 8, *Adele* 4, and 4-bar endings on *Piano Man*, *Van Halen - Jump*, *The Hives*).

## Decided: the rules

Bars are Live's four-beat bars as WarpTempo counts them; silent bars are left out.

- **A tempo section** is a stretch of **16 bars or more** whose tempo stays within a band: **2%** between
  its slowest and fastest level where its bars are straight, **10%** where they drift. A straight bar's
  level is its run's tempo; a drifting bar's is the median of the 16 bars around it. A new section starts
  where the band would be broken. A section that returns to an earlier one's tempo (the chorus after a
  bridge) is the same tempo again.
- **Under 16 bars is a minor part** (an intro, outro, break, or the ramp between two sections). It gets no
  label on the row; Track details names it.
- **Drift against a tempo change, how far**: a drifting track changes tempo only when two 16-bar sections
  sit 10% or more apart (the widest one-tempo drift in the library is *Fool in the Rain*'s 8.9%, the
  smallest real change *Money*'s 14.2%). A steady one changes tempo at 2%; under that is one tempo with splices.
- **A long drift in one direction is still drift** while its slowest and fastest 16 bars stay within 10%
  (*Zombie*, 6.6%). Past that it is an accelerando, which is a tempo change. None in the library.
- **Played or steady**: a track **drifts** when under half its bars are straight. It **partly drifts**
  when half or more are straight but one stretch of 16 bars or more is not, and that stretch's own 4-bar
  tempos stay within 10% (a wider one is a ramp between sections, not drift). Otherwise it is **steady**.
  *Glossary*: this is the user's *played without a click*; a looped break counts (*T & Sugah*'s first 40
  bars, the average tempo holds while the hits sit off a straight grid).
- **The drift %** is the spread of the 4-bar windows from the 5th to the 95th percentile, over the figure;
  under 1% shows `<1%`. That drops endings and breaks (*Piano Man* 51% → 5%).
- **Before a warp**, a row has only the reading: `drifts` where the reading drifts, else nothing. Tempo
  sections need a warp. docs/26's hit jitter is not used: crateside reads drum transients only for
  steady warps, and the warp's own lines already separate the two.

## Decided: the labels

One chip at most, in the notes column; the number of tempos first, because it is the rarer and bigger
fact.

| chip | when | rows | real tracks |
|---|---|---|---|
| none | steady, one tempo (minor parts and splices included); or not warped and not drifting | 640 | *Flo Rida - Low* 128.00, *New Order - Blue Monday* 130.57, *Andromedik - Oblivion* 174.00 |
| `drifts 5%` | drifts, one tempo | 58 (52 warps, 6 readings) | *John Denver - Take Me Home, Country Roads* ~81 (79–84, 5%), *Eddy Grant - Electric Avenue* ~122 (`<1%`), *The Cranberries - Zombie* ~84 (7%) |
| `2 tempos` | steady, two or more sections | 6 | *Travis Scott - SICKO MODE* 155.00 (163 bars; 139.16 for 19), *Billie Eilish - bad guy* 135.00 (120.00 for 19), *Beck - Dreams* 114.00 (101.01 for 17), *Laur - Sound Chimera* 190.00 (138.00 for 43), *ReeK - Deity Mode* 180.00 (132.01 for 28), *Jamie Paige - BIRDBRAIN* 160.00 (~129 for 22) |
| `2 tempos · drifts` | drifts, two or more sections | 2 | *Pink Floyd - Money* ~136 (98 bars; ~125 for 87), *Group X - Jonny Poopoopants* ~172 (44; ~132 for 20) |
| `part drifts` | steady, one stretch of 16+ bars drifts | 5 | *T & Sugah - TumDaDaDum* 174.00 (first 40 bars), *Muse - Time is Running Out* 118.01 (24), *Rosa Walton - I Really Want to Stay at Your House* 125.01 (24), *M.Sasuke - GG EZ* 128.16 (27), *Snail's House - Warp Star* 174.00 (20) |
| `2 tempos · part drifts` | both | 0 | needed: one programmed and one performed section at different tempos |

`3 tempos` and up are the same chip with the count; none today. The chip's hover lists the sections:
`155.00 for 163 bars · 139.16 for 19 bars`. The `·` is the separator TempoFormat already uses and the
tempo tags use [#245]; "tempos" says what a tag band says, so the words agree.

**Track details**: the BPM's note says the shape in words (`2 tempos · 155.00 for 163 bars, 139.16 for 19 ·
from your warp`; `steady · a 14-bar intro ramps up from ~151 · from your warp`; `steady · splices at
130.41 and 130.83 · from your warp`). The tempo strip, today shown only when the track drifts, shows for
every row with a chip or a minor part, with each section marked on it.

## Borderline cases

- *Beck - Dreams*: a 17-bar interlude at 101, one bar over the line: `2 tempos`.
- *Andromedik - Oblivion*: a 14-bar intro ramping 134 → 157, two under: no chip.
- *Snail's House - Warp Star*: the outro at 158 holds 15 to 17 bars depending on where the ramp into it
  is cut; the rule cuts at 11, so it is `part drifts` (its 20 loose bars) rather than `2 tempos`.
- *M.Sasuke - GG EZ*: 54% straight, the lowest steady share: `part drifts`, not `drifts`.
- *Yellowcard - Ocean Avenue* (28%) and *JVKE - golden hour* (24%): the highest drifting shares.
- *Led Zeppelin - Fool in the Rain*: 8.9% between its slowest and fastest 16 bars, the widest drift that
  stays one tempo. *Pink Floyd - Money* (14.2%) is the narrowest change.

## Build notes

For the build agent, after the design round. `WarpTempo` keeps run positions (it groups runs by tempo
today, losing where they are) and gains the sections; `TrackTempo` gets the tempo count and the three-way
drift; `IsVouched` turns false for a drifting track; the drift % moves to the 5–95 spread; the headline of
a multi-tempo track is its longest section. One ADR records the rules here, superseding ADR 0049's bare
whole number and refining ADR 0038's *Mostly steady*; `CONTEXT.md`'s *Warp class*, *Tempo change* and
*Vouched* change with it. Bump `WarpTempoReader.Version`. Tests: the six cases above as fixtures, and the
counts in this brief reproduced on the library.

## Done when

- **agent:** on the library, the chips count 640 / 58 / 6 / 2 / 5 (±2 for warps saved since); every
  exact figure has two decimals; no drifting track shows an exact figure; *Billy Joel - Piano Man* shows
  `drifts 5%`; *Pink Floyd - Money* shows `~136` and `2 tempos · drifts`; the hover of `2 tempos` on
  *Travis Scott - SICKO MODE* lists both sections.
- **Bamo:** the Tracks page tells him on sight which rows have two tempos and which drift (check on: *Travis
  Scott - SICKO MODE*, *Pink Floyd - Money*, *T & Sugah - TumDaDaDum*, *John Denver - Take Me Home,
  Country Roads*, *Faith No More - Epic*).

## How the numbers were made

`32-tempo-at-a-glance/`: `prep.py` turns a saved `/api/tracks?filter=All` into `tempo.json` and
`paths.json`; `bars/` (AbleKit, run from a scratch copy) reads each warp's sidecar read-only into every
bar's tempo, silence and straight run; `classify.py bars.json tempo.json 2 10 16 0.5 out.json` applies the
rules above and prints the counts. The three thresholds and the share are its arguments, so a different
line can be counted in one run.

## Handoff for Claude Design

> **crateside: tempo at a glance**
>
> crateside is a dark desktop web app Bamo keeps open beside Ableton Live while he prepares songs for
> mashups. Its Tracks page is a dense table of about 700 songs. Two things about each song's tempo must
> read on sight, and today they don't. Design how they look on two surfaces. The rules are decided; the
> look is yours.
>
> **1. The BPM figure.** Today it mixes five signals (two decimals or none, a `~`, weight, colour, a
> pennant), and after weeks of use he reads only the colour. Decided:
> - **Exact** always shows two decimals, as Live's tempo field does: `128.00`, `121.29`. **Not exact**
>   is `~` plus a whole number: `~128`. About two-thirds of exact figures end in `.00`; how much weight
>   `.00` gets is your call, but exact and not exact must be told apart at arm's length.
> - **Colour = where it comes from**: normal text = his own warp; amber `#e8b45a` = not warped yet and
>   it's his turn; dim (`rgba(236,231,220,.5)`) = not warped and not his turn.
> - **Why a figure isn't exact is said beside it**, not in it: a tempo chip (below), a pennant after the
>   figure when his warp runs off the audio's tempo (hollow under 10 ms of drift by the end, filled from
>   10 ms), and a one-line hover for the rest.
>
> Cases, with real figures: `128.00` *Flo Rida - Low*; `119.50` *Mr Oizo - Jo*; `~72` *Huey - Pop, Lock
> & Drop It* (his warp, but its grid steps partway); `~126` + filled pennant *Aiobahn - fade into blue*
> (17 ms off by the end); `~81` *John Denver - Take Me Home, Country Roads* (drifts); amber `177.97`
> *Big Tymers - Still Fly*; amber `~84` *Beastie Boys - Sabotage*; dim `~97` *50 Cent - Just A Lil Bit*
> (an old estimate); dim `145.32` *Donkey Kong Country 2 - Hot-Head Bop* (ready to move on an exact
> reading, no warp of his).
>
> **2. Tempo labels.** Two questions per song: one tempo, or two or more sections at different tempos?
> And played without a click (**drifts**: it needs warp markers all through it) or **steady**
> (programmed or played to a click: one marker per section)? Decided rules: a section is 16 bars or
> more; a steady song changes tempo when two sections are 2% or more apart, a drifting one at 10%;
> anything under 16 bars (intro, outro, break) is not labelled. A song drifts when fewer than half its
> bars hold a straight tempo; it *partly* drifts when it is mostly straight but one stretch of 16+ bars
> isn't. One chip at most:
>
> | chip | rows | real cases |
> |---|---|---|
> | none (steady, one tempo) | 640 | *Flo Rida - Low* 128.00 |
> | `drifts 5%` (how far it wanders; `<1%` when the average holds but the hits sit off a straight grid) | 58 | *John Denver* ~81 `drifts 5%`; *Eddy Grant - Electric Avenue* ~122 `drifts <1%`; *The Cranberries - Zombie* ~84 `drifts 7%` |
> | `2 tempos` | 6 | *Travis Scott - SICKO MODE* 155.00 (163 bars) and 139.16 (19); *Billie Eilish - bad guy* 135.00 and 120.00 (19 bars); *Beck - Dreams* 114.00 and 101.01 (17 bars) |
> | `2 tempos · drifts` | 2 | *Pink Floyd - Money* ~136 (98 bars) and ~125 (87) |
> | `part drifts` | 5 | *T & Sugah - TumDaDaDum* 174.00, first 40 bars drift; *Muse - Time is Running Out* 118.01 |
> | `2 tempos · part drifts` | 0 today, must exist | made-up |
>
> The chip's hover lists the sections: `155.00 for 163 bars · 139.16 for 19 bars`. `3 tempos` uses the
> same chip. A song with a short intro at another tempo gets no chip, e.g. *Andromedik - Oblivion*
> 174.00, a 14-bar intro ramping up from ~151.
>
> **Surfaces.**
> - **Tracks row** (46 px tall): columns `chevron | title (elastic) | notes 150px | key 112px |
>   confidence 100px | BPM 84px | genre 150px | state 190px`. The BPM cell is IBM Plex Mono 14px,
>   weight 600 (400 when not exact), right-aligned on the decimal point; the pennant sits where the
>   decimals would be. The **notes column** shows a row's first flag plus a `+N` chip for the rest, red
>   flags first, then *Auto warp*, then the tempo chip. Every chip starts at the same x on every row.
> - **Track details**: a BPM cell with a small "BPM" label, the figure large, and one grey note line
>   beneath (`2 tempos · 155.00 for 163 bars, 139.16 for 19 · from your warp`;
>   `drifts 79–84 · 5% · from your warp`; `steady · a 14-bar intro ramps up from ~151 · from your
>   warp`). Below it, a **tempo strip**: a short plot with a tick per four bars at that stretch's tempo,
>   its high and low at the left, times beneath, a line at the shown tempo. Today it appears only for
>   drifting songs; it now appears for every song with a chip or a short part, with the sections marked.
>
> **Style, as built.** Background `#141310`, surfaces `#1b1a15` and `#23211a`, text `#ece7dc`, dim tiers
> as that colour at .75/.6/.5 alpha. Colours mean things and nothing else is coloured: teal `#6fc7d6` the
> machine is working, amber `#e8b45a` the user's turn, red `#e07a6d` needs attention, green `#7fcf9a`
> done, lilac `#b9a3e3` only for *Auto warp*. Chips: IBM Plex Sans 10.5px weight 500, 1px border,
> radius 4px, padding 1px 6px. A neutral chip (the tempo chips) is text at .6 alpha with a
> `rgba(255,255,255,.2)` border; red chips (`vocals near-silent`, `2 files not renamed`) are red text with
> a red border at .5 alpha. A number inside a chip is mono, 0.4em after the words. No new colour unless
> the cases can't be told apart without one.
>
> **Deliver**: a mock of the Tracks rows and of Track details covering every case above with its real
> figures and chips, plus the worst cases: `2 tempos · part drifts` as the only flag (the widest chip,
> about 135 px, in 150); a red flag plus a tempo chip (`vocals near-silent` `+1`); a 97-character title;
> an amber `~84` and an amber `177.97` beside a plain `128.00`, a dim `~97` and a `~126` with a filled
> pennant in one column; `3 tempos`. Show the hover text for one chip and one figure. Then the states as
> a small reference: each figure look and each chip, with its meaning in one line.

## For Bamo to confirm

1. **Exact figures always show two decimals (`128.00`)**, reversing ADR 0049's bare `128`, so a whole
   number only ever means "about". Recommended: yes. Alternative: keep `128` and drop the `~`, which
   makes `128` mean both.
2. **Colour says the source**: 26 rows with no warp of yours (15 parked full-mix readings, 11 ready to move
   on a reading) go from normal to dim. Recommended: yes.
3. **The lines: 16 bars for a section; 2% (steady) and 10% (drifting) for a different tempo.** 10%, as first recommended: the build set 12% on 2026-12-02 (the middle of the measured gap), and Bamo chose 10% on 2026-12-03 after seeing *Money* at 12%. It labels
   *Beck - Dreams*' 17-bar interlude `2 tempos` and leaves *Andromedik - Oblivion*'s 14-bar intro and
   every 4-to-8-bar ending unlabelled (8 rows lose `part changes tempo`). Recommended: yes.
