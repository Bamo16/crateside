# Song header inventory (before the redesign)

Read-only inventory of `<header class="hs">` on the song page, `/song/<videoId>`: what each element
is for, where it came from, how it behaves, and how the layout holds it together. Sources:
`src/Crateside/Components/Pages/Song.razor` (markup, lines 36-180), `Song.razor.css`,
`src/Crateside/wwwroot/header-cover.js`, `git log` for those three files, and screenshots of the
running app taken 2026-12-06 (section 4). Style follows [`docs/design/ux-passes`](../ux-passes/).

## 1. Elements

Every cell is label, value, caption, and (when any cell has one) a foot row. `HasFoot` (Song.razor)
switches the whole strip from three to four rows.

| element | the question it answers | added by | interactive? | states |
|---|---|---|---|---|
| Cover (`.hs-cover`, `Cover` at Song.razor:37) | Which release is this? | #159 (2c85a522, cover art from the audio); sized to the strip by #105 (35a98fe1, 5088c461) | No. Static `<img>`, uncropped (`object-fit: contain`). | Real art; no art (the app serves a 134-byte placeholder, so the box shows its `#2b2820` background); art with non-square edges letterboxed (Bohemian Rhapsody DVD-audio cover) |
| Title (`h1`, :39) | Which track? | 31eaf4d0 (song page first slice) | No | Single line; long names wrap and grow the strip; a renamed track shows the new name |
| Meta line (`.meta`, :40-42) | What release, and where did the audio come from? | Genre #190 (856f9e1e); release line, label, "imported file" #182 (3f247501); MusicBrainz fill #185 (95067ff1, ADR 0118) | Only the YouTube link | Genre only; genre plus year and label with "(from MusicBrainz)"; disc/track/artist list (imported file, Mario RPG); "N uploads"; empty (then no separator) |
| YouTube link (`.meta a`, :41) | Where is the source video? | 87e386ef (header strip, #105) | Link, new tab, `rel=noopener` | Present for a YouTube upload; absent for an imported file or a track with no upload |
| Key cell: label (`.label`, :47) | What is this cell? | 31eaf4d0 | No | "Key"; "Key · tagged in Ableton" when library-only (brighter label, `.library-only`) |
| Key cell: value (`.value.key`, :55) and mode lead (`.lead`, :52) | What key will the tag carry? | 31eaf4d0; mode lead from brief 17 (mode beside its tag) | No | Key; dash when none (dim); modal lead ("B Dorian -> B min") |
| Key cell: section keys (`ul.sections`, :56-81) | Does the key change within the song, and which section names the tag? | Sections #180 (f147e4d2); inside the cell f9c16772 (2026-11-13); a second center needs independent evidence #171 (c9655e3b) | Each row is a link to `#evidence` and selects that section there (`_section`), title "What was found for this section" | Absent for 0 or 1 section; 2 to 4 rows seen; primary row carries the naming source ("named by hooktheory.com"); non-primary rows say "possible key change (the judge's reading, unconfirmed)" with optional "from m:ss" |
| "Judge these bars ↓" (`.invite`, :75) | Can I settle an unconfirmed section? | #116 (36899765) | Button-like link to the warp view, proposes the stretch (`Suggest`) | Only on a hypothesis section and while the judge is not running |
| Key note (`.note`, :84-91) | Why does the tag follow this key? | 01b8a919, 5919aecb ("The Chorus, the primary center: the tag follows it.") | Hover shows the full text (`title`) | "No samples yet."; "Tagged in Ableton on N of M samples."; primary-section sentence; clamps at 2 lines (c2bd824f) |
| Basis cell: value (`.value.conf`, :98) | How sure is the verdict? | Confidence word alone, verdict-source panel becd1215 (2026-11-17) | No | High, Medium, Low, Withheld ("no single key", dim or red), "over a dissent", "page-backed"; a person's own call is smaller (`.call`) |
| Basis line (`a.basis-line`, :104) | What is the verdict resting on? | #214 (292a3fd4); link and hover readings #253 (2686befe, 2026-12-06) | Link to `#evidence`; hover (`title`) lists each detector's reading | Absent when no `Basis`; 2-line clamp; held-for-review adds a long parenthetical |
| Confidence note (`.note`, :106) | When and by whom? | 31eaf4d0, reshaped by 8d65bd51 (#164) | No | "judged yyyy-MM-dd"; "judged from <bars> · ago"; "<person> · date"; "waiting for you"; the judge's refusal text; "waiting for the judge or you"; "no ruling yet"; "never judged" |
| Basis foot (`.judging-chip`, `.invitation`, :109-122) | Is something running, or what could I do about a weak verdict? | #116 (36899765) | "Judge from these bars ↓" links to the warp view and bumps `_openRequests` | Judging (dot, bars, started time); invitation with text and button (verdict withheld or split); empty |
| BPM cell: figure (`.value.bpm`, :128) | What is the tempo? | #92 (6c0ee619) precision; #243 and #244 (2ba79661) figure and chip | No | "~206" approximate (lighter); amber when it is the reader's turn; dim; dash with "not measured"; off-tempo pennant glyph (#96, b5daee25); trailing zeros dimmed |
| BPM caption (`.note`, :132) | Where does the figure come from? | df293b00 (tempo before judging) | No | "crateside's reading · steady, but not to the hundredth"; "ledger's estimate · not read yet"; "from the full mix · until the stems are cut"; "drifts 281-293 · 5%"; "2 tempos · ..." |
| BPM foot: explanation (`.explain`, :137) | Is the warp off its tempo, and what do I do? | #96 (b5daee25) | "True up in Warp ↓" link to `#warp-view` | Only for a marked warp |
| BPM foot: tempo strip (`TempoStrip`, :142) | How does the tempo move across the track? | 87e386ef, whole times 83b81f07 | No (a drawing with labels) | Absent when `HasStrip` is false; drift (two labels); two tempos (three labels) |
| Where it is: chip (`StateChip`, :153) | What stage is the track in? | 31eaf4d0 | No | ready to warp, ready to move, parked ("parked · no key"), separating and the other stages |
| Where it is: next line (`.next`, :158) | What should happen next, and who acts? | 31eaf4d0 | No | "your turn — warp, then move to the library"; "needs a better verdict — nothing automatic will move it"; "warped — move to the library" |
| "Why <key> ↓" (`a.why`, :163) | Where is the reasoning? | 31eaf4d0 (as "Why <verdict>"); named by key since c9655e3b (#171) | Link to `#evidence` | Label from `Verdicted`: the key name, "this verdict", "no ruling"; hidden when there is no Evidence section |
| Where foot: elapsed and progress bar (`.elapsed`, `.progress`, :167-177) | How long has the running stage gone? | 386794e0 | No | Only while a stage runs; "of about N" and the bar only for separation |

Not in the header, but directly below it: Player, TrackFindings, StageFlowStrip, WarpView, KeyPicker, Evidence.

States I could not capture live (none in the current library): library-only (`.library-only`),
judging in progress, a stage running (elapsed and progress).

## 2. Layout mechanics

- **Outer grid** `.hs` (Song.razor.css:15-26): two columns `var(--cover, 152px) minmax(0, 1fr)`,
  areas `cover title / cover cells`, rows `auto 1fr`, `overflow: hidden`. The cover spans both rows.
- **Cover** `.hs-cover` (:29-34, :36-44): `min-height: 152px`, image absolutely fills its box,
  `object-fit: contain`. Its width is not its own: `--cover` is set by script (below).
- **Title** `.hs-title` (:46-50): `min-width: 0`, padding 15/22/12. `h1` 24/30 (:52-57); `.meta` 13.5px, no clamp.
- **Cells grid** `.cells` (:82-87): four columns
  `fit-content(min(22rem,30%)) fit-content(min(19rem,28%)) minmax(0,1fr) fit-content(min(14rem,20%))`
  (Key, Basis, BPM, Where). Rows `auto auto 1fr` (label, value, note); `has-foot` makes it `auto auto auto auto` (:89).
  Percentages are of the cells box, which is itself narrowed by the cover column.
- **Subgrid**: `.cell` (:92-97) is `display: grid; grid-template-rows: subgrid; grid-row: span 3`
  (span 4 with a foot, :99-101), so label, value, note and foot align across the four cells.
  `.cell-head` is `display: contents` (:108-110), so its children become subgrid rows directly. A cell
  that puts more than one item in a row slot (the `.key-lines` wrapper, `.basis-notes`, :194-204)
  must wrap them in one element, or items spill into the next row (#250).
- **Foot rows** `.cell-foot` (:112-128): `display: none` unless `.has-foot`; an empty foot draws no padding or rule.
- **Line clamps**: `.note` is `-webkit-box` with `-webkit-line-clamp: 2` and `overflow: hidden` (:214-225).
  It is the class of the key note, basis line, confidence note, BPM caption and the where-note (which
  holds `.next` and the "Why" link). `.value` is `white-space: nowrap` at 28px (:153-158), so a long
  Basis word cannot wrap or clamp: it overflows its column.
- **Cover feedback loop** (`header-cover.js:1-31`): a `ResizeObserver` on each `header.hs` runs `fit` in
  `requestAnimationFrame`. `fit` (:9-21) reads the header's height, writes it into `--cover` (the cover
  column becomes as wide as the header is tall), and repeats up to 6 rounds until the height differs
  from `--cover` by less than 1px. The comment at :10 assumes "a wider cover narrows the cells, which can
  only make the strip taller". Narrower cells wrap more, the strip grows, the cover widens again; it ends
  only when the numbers meet or the 6 rounds run out, and each resize event starts it again from the last
  `--cover`. `watch` (:23-29) and a `MutationObserver` on the document (:31) attach it to headers Blazor adds later.
- **Media queries**: `max-width: 60rem` (:374) collapses the page's `.columns`, not the header.
  `max-width: 56rem` (:381-415) switches the header to a 96px cover beside the title, cells two by two
  under both, `grid-template-rows: none`, cover fixed at 96x96 (the script's `--cover` is overridden by
  the `96px` column). Between 56rem (896px) and about 1100px wide nothing adapts the cell columns to the
  width the cover leaves behind (section 4).

## 3. Side-effect fixes in history

All on `Song.razor`, `Song.razor.css`, `header-cover.js`, 2026-11-13 to 2026-12-06.

| commit | what broke | what the fix did |
|---|---|---|
| 35a98fe1 (#105, 2026-11-13) | The header's cover and cells did not share rows | Cover fills the strip height; every cell becomes label, value, caption on shared (sub)grid rows |
| f9c16772 (2026-11-13) | Section keys had their own row, adding height to every cell | Section keys moved inside the Key cell |
| 83b81f07 (2026-11-15) | A cover width taken from the strip's height narrowed cells after their rows were sized: text wrapped and the foot ran under the strip's edge, cutting off the sparkline's times | Cover fixed at 216px; empty feet draw no rule |
| 5088c461 (2026-11-16) | The fixed 216px cover did not follow the strip's height | Cover square at the header's height, uncropped, via `header-cover.js`; cells sized to content, spare width to BPM |
| c2bd824f (2026-11-16) | Bottom padding on the key note let a third line show | Note clamps to whole lines; full text in a tooltip |
| 815bd050 (#250, 2026-12-04) | Basis line, toggle and note were more items than the cell's three rows: the toggle landed on the line | One `.basis-notes` grid item holds everything under the headline |
| f8f06832 (#253, 2026-12-05) | Opening the basis list moved other header tiles | The cover is measured with the lists closed |
| 8cca1df0 (2026-12-06) | An open basis list still grew the header; the Basis column cap cut "detectors only" | The list runs on beside the tempo strip; the column cap widened |
| 2686befe (#253, 2026-12-06) | The basis unfold was the source of the previous three fixes | The unfold is removed: the line links to Evidence and carries the readings as hover text |

## 4. Screenshots (live app, headless Edge, header region only)

Taken 2026-12-06 against `http://localhost:5027`. Files in `docs/design/images/song-header-2026-12-06/`.

| file | track (videoId) | width | what it shows |
|---|---|---|---|
| [four-sections-hypothesis.png](../images/song-header-2026-12-06/four-sections-hypothesis.png) | Queen, Bohemian Rhapsody (`BSTsnWoslP4`) | 1300 | 4 section keys, 3 unconfirmed, tempo drift, long basis. Header 614px tall; "over a dissent" overprints the BPM figure; "Why A♯ maj" cut off |
| [four-sections-1000.png](../images/song-header-2026-12-06/four-sections-1000.png) | same | 1000 | Header 752px; cells squeezed to about 35-50px each |
| [four-sections-900.png](../images/song-header-2026-12-06/four-sections-900.png) | same | 900 | Runaway cover: 958px square, cells 0-1px wide, no text visible |
| [two-sections.png](../images/song-header-2026-12-06/two-sections.png) | Pink Floyd, Money (`q9NtWkikVAE`) | 1300 | Two section keys, modal lead, "2 tempos" strip with three labels, ready to move |
| [two-sections-900.png](../images/song-header-2026-12-06/two-sections-900.png) | same | 900 | Cover 423px, cells 80-120px wide |
| [parked-hypothesis-file.png](../images/song-header-2026-12-06/parked-hypothesis-file.png) | Super Mario RPG, Our Paradise (`file~f4c28087365a7032`) | 1300 | Imported file, long meta line, no key, parked, "over a dissent" with a long basis line |
| [withheld-parked.png](../images/song-header-2026-12-06/withheld-parked.png) | 50 Cent, Just A Lil Bit (`JlR6Isnf6Z8`) | 1300 | No cover, no key, withheld, parked, ledger's estimate; shortest header (203px) |
| [no-cover-900.png](../images/song-header-2026-12-06/no-cover-900.png) | same | 900 | No cover at 900px, 235px header |
| [withheld-ready.png](../images/song-header-2026-12-06/withheld-ready.png) | Soulja Boy, Crank That (`OZzNLjlsWn4`) | 1300 | Withheld but ready to warp, with the "Judge from these bars" invitation foot |
| [tempo-drift.png](../images/song-header-2026-12-06/tempo-drift.png) | Earth, Wind & Fire, September (`3cKtSlsYVEU`) | 1300 | No cover, tempo drift with strip, tag-count key note |
| [hypothesis-two.png](../images/song-header-2026-12-06/hypothesis-two.png) | Michael Jackson, Beat It (`kOn-HdEg6AQ`) | 1300 | Hypothesis section with "Judge these bars", primary section, steady tempo |
| [simple-high.png](../images/song-header-2026-12-06/simple-high.png) | Harry Styles, As It Was (`nujn6wbr-e8`) | 1300 | Short and simple: one key, "over a dissent", steady tempo, 207px |

Measured header heights at 1300 wide: 203 to 614px for the same markup.

## 5. Open questions

Stated neutrally; none are answered here.

1. Which elements must be visible at a glance without a click: title, key, mode, BPM, state, confidence word, cover?
2. Which of these may sit one click away in the Evidence section: section keys, the "possible key change" notes, the basis line and its readings, the confidence note, the key note, the "Judge these bars" invitations?
3. Is the Basis headline word ("over a dissent", "page-backed") needed in the header, or only the confidence band?
4. Should the key note ("Tagged in Ableton on 2 of 2 samples") be in the header at all, or beside the samples?
5. Should the tempo strip and its caption (drift, two tempos) stay in the header or sit with the warp view?
6. Are the meta line's release facts (genre, year, label, disc and track numbers, "imported file") a header concern or a details concern?
7. Should the cover stay square at the strip's height, or be a fixed size independent of content?
8. What is the narrowest width the header must support in the four-column layout before it falls back to the two-by-two layout?
9. Does the "Where it is" cell belong in the header, given the stage flow strip and Player sit directly below it?
10. Should unconfirmed key changes (hypotheses) appear in the header's Key cell, or only where they can be judged?

## 6. Answers (2026-12-06)

1. **At a glance:** title, key, BPM, state, cover. The confidence word may leave the header, but it
   must appear somewhere on the page; if the basis word leaves too, confidence becomes the more
   useful of the two to keep.
2. **To Evidence:** all of it may go, on one condition: the header must show at a glance that the
   reading is more than the one key (sections in different keys, a key change). The listed key plus
   an indicator is enough if the indicator reveals the detail on hover, jumps to it on click, or
   both, so the reader can tell which section (verse, chorus…) the key belongs to and which part
   needs care in a mashup.
3. **Basis word:** keep it beside confidence if the set of basis words is known and short (a
   bounded length); its details go to Evidence, likely at the top of the "why" section.
4. **Ableton tag note:** drop it from the header. Tagging is near universal, and the samples table
   already has an Ableton key column.
5. **Tempo note:** likely moves out of the header. Whatever stays must be short: "Your warp holds one
   tempo, but the beat jumps partway through. That takes a marker in Live where it jumps, not a
   retype." loses its second sentence, which is hard to parse ("jumps", "retype"). The expected
   maximum length decides where it can live.
6. **Release facts:** further down the page; the year may stay in the meta line.
7. **Cover:** a fixed size, independent of the content (decided with the rebuild;
   `header-cover.js` goes).
8. **Breakpoint:** set during the rebuild from the screenshots in §4.
9. **Where it is:** remove the cell. The stage strip has spare width for a short Library / Staging
   callout, which replaces it.
10. **Unconfirmed key changes:** a flag or indicator only, as in answer 2, never a paragraph of
    timings, detector names and scores in the header.
