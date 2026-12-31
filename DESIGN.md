---
name: Pianoer
description: A local-first piano practice studio in a deep violet room, where the keys and the grades light up.
colors:
  spotlight-magenta: "#bd338f"
  spotlight-magenta-glow: "#ff7bd5"
  cue-cyan: "#65e8f0"
  cue-cyan-live: "#22d3ee"
  cue-cyan-pale: "#86e8f3"
  pressed-violet: "#8b5cf6"
  footlight-amber: "#fbc86d"
  footlight-amber-deep: "#f5a524"
  midnight-violet: "#100c21"
  midnight-well: "#0d0a1c"
  curtain-violet: "#1d1638"
  riser-violet: "#251c42"
  riser-violet-hover: "#463264"
  plum: "#43326b"
  plum-hover: "#695b89"
  spotlight-magenta-hover: "#ca5ca5"
  options-veil: "rgb(27 21 52 / 65%)"
  box-veil: "rgb(20 15 42 / 62%)"
  chosen-tint: "rgb(189 51 143 / 30%)"
  ticked-tint: "rgb(189 51 143 / 16%)"
  hairline-violet: "#51436c"
  edge-violet: "#65547e"
  edge-violet-hover: "#8d79ad"
  house-white: "#fff8ff"
  lilac-text: "#ded1eb"
  muted-lilac: "#b9accf"
  dim-lilac: "#9d8cb6"
  alarm-red: "#c92a2a"
  staff-paper: "#ffffff"
  staff-paper-dark: "#030712"
  staff-ink: "#111827"
  verdict-correct: "#5ed99e"
  verdict-correct-light: "#007650"
  verdict-wrong-pitch: "#ea6a64"
  verdict-wrong-pitch-light: "#a21a1e"
  verdict-timing: "#f2994e"
  verdict-timing-light: "#ca6719"
  verdict-hold: "#f2d76c"
  verdict-hold-light: "#816500"
  verdict-missed: "#878c96"
  verdict-missed-light: "#6f757e"
  verdict-extra: "#ed8ec0"
  verdict-extra-light: "#911b6a"
  alert-tint: "rgb(234 106 100 / 14%)"
  dialog-backdrop: "rgb(13 10 28 / 62%)"
  playback-violet: "#a78bfa"
  playback-violet-light: "#6c3faf"
  cursor-rose: "#fb7185"
  cursor-rose-light: "#dc2626"
typography:
  wordmark:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1.25rem"
    fontWeight: 800
    letterSpacing: "0.18em"
  headline:
    fontFamily: "'PianoER Piece', Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1.35rem"
    fontWeight: 600
    lineHeight: "1.55rem"
  title:
    fontFamily: "'PianoER Title', Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1rem"
    fontWeight: 500
    lineHeight: "1.375rem"
  control:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 700
  label:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.82rem"
    fontWeight: 700
  note:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.78rem"
    fontWeight: 400
    lineHeight: 1.45
  hint:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.72rem"
    fontWeight: 500
  kicker:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.82rem"
    fontWeight: 700
  notation:
    fontFamily: "'PianoER Notation', 'PianoER Music', 'PianoER Symbols', 'Noto Serif', Georgia, 'DejaVu Serif', 'Noto Music', serif"
rounded:
  key: "0.18rem"
  check: "0.35rem"
  option: "0.45rem"
  control: "0.6rem"
  tile: "0.65rem"
  box: "0.7rem"
  card: "0.75rem"
  pill: "999px"
spacing:
  tight: "0.4rem"
  snug: "0.5rem"
  card-gap: "0.1rem"
  card-gap-open: "0.8rem"
  card: "0.75rem"
  card-narrow: "0.5rem"
  box: "0.75rem"
  group: "1.5rem 2rem"
  page: "clamp(0.25rem, 0.75vw, 0.75rem)"
  page-narrow: "0.25rem"
components:
  button:
    backgroundColor: "{colors.plum}"
    textColor: "{colors.house-white}"
    typography: "{typography.control}"
    rounded: "{rounded.control}"
    padding: "0.62rem 0.85rem"
    height: "2.55rem"
  button-hover:
    backgroundColor: "{colors.plum-hover}"
  button-primary:
    backgroundColor: "{colors.spotlight-magenta}"
    textColor: "{colors.house-white}"
    typography: "{typography.control}"
    rounded: "{rounded.control}"
    padding: "0.62rem 0.85rem"
    height: "2.55rem"
  button-primary-hover:
    backgroundColor: "{colors.spotlight-magenta-hover}"
  button-quiet:
    backgroundColor: "transparent"
    textColor: "{colors.lilac-text}"
    typography: "{typography.control}"
    rounded: "{rounded.control}"
    padding: "0.62rem 0.85rem"
  button-danger:
    backgroundColor: "{colors.alarm-red}"
    textColor: "{colors.house-white}"
    rounded: "{rounded.control}"
  checkbox-tile:
    backgroundColor: "{colors.curtain-violet}"
    textColor: "{colors.lilac-text}"
    typography: "{typography.label}"
    rounded: "{rounded.tile}"
    padding: "0.55rem 0.85rem"
    height: "2.55rem"
  checkbox-tile-checked:
    backgroundColor: "{colors.ticked-tint}"
    textColor: "{colors.house-white}"
  drop-zone:
    backgroundColor: "{colors.box-veil}"
    textColor: "{colors.muted-lilac}"
    typography: "{typography.note}"
    rounded: "{rounded.box}"
    padding: "0.7rem 0.85rem"
  drop-zone-over:
    backgroundColor: "{colors.ticked-tint}"
  segmented-picker:
    backgroundColor: "{colors.riser-violet}"
    textColor: "{colors.lilac-text}"
    rounded: "{rounded.control}"
    padding: "0.4rem 0.55rem"
    height: "2.45rem"
  segmented-picker-chosen:
    backgroundColor: "{colors.chosen-tint}"
    textColor: "{colors.house-white}"
  labelled-picker:
    backgroundColor: "{colors.riser-violet}"
    textColor: "{colors.lilac-text}"
    rounded: "{rounded.control}"
    padding: "0.125rem"
    height: "2.55rem"
  labelled-picker-chosen:
    backgroundColor: "{colors.riser-violet}"
    textColor: "{colors.house-white}"
    rounded: "0.4rem"
  practice-tab-chosen:
    backgroundColor: "{colors.riser-violet}"
    textColor: "{colors.house-white}"
  dropdown-select:
    backgroundColor: "{colors.riser-violet}"
    textColor: "{colors.house-white}"
    rounded: "{rounded.control}"
    padding: "0.55rem 2.4rem 0.55rem 0.85rem"
    height: "2.55rem"
  popover:
    backgroundColor: "{colors.curtain-violet}"
    textColor: "{colors.house-white}"
    rounded: "{rounded.card}"
    padding: "0.85rem"
  card:
    backgroundColor: "transparent"
    rounded: "{rounded.card}"
    padding: "{spacing.card}"
  options-box:
    backgroundColor: "{colors.options-veil}"
    rounded: "{rounded.box}"
    padding: "0.65rem 0.75rem"
  status-chip:
    backgroundColor: "{colors.riser-violet}"
    textColor: "{colors.house-white}"
    rounded: "{rounded.box}"
    padding: "0.2rem 0.25rem 0.2rem 0.75rem"
  run-bar:
    textColor: "{colors.lilac-text}"
    typography: "{typography.label}"
  confirm-dialog:
    backgroundColor: "{colors.curtain-violet}"
    textColor: "{colors.house-white}"
    rounded: "{rounded.card}"
    padding: "1.1rem 1.2rem"
  inline-alert:
    backgroundColor: "{colors.alert-tint}"
    textColor: "{colors.house-white}"
    rounded: "{rounded.control}"
    padding: "0.55rem 0.8rem"
  staff-canvas-light:
    backgroundColor: "{colors.staff-paper}"
    textColor: "{colors.staff-ink}"
    rounded: "{rounded.tile}"
  staff-canvas-dark:
    backgroundColor: "{colors.staff-paper-dark}"
    rounded: "{rounded.tile}"
---

# Design System: Pianoer

## Overview

**Creative North Star: "Neon Night Session"**

A late-night practice session in a dark violet room. The page itself is near-black violet (#100c21), lit from the top corners by two soft washes of magenta and cyan, which come back at the page's end, and the panels on it are open: a thin lilac line runs over the top of each and fades away down its sides, so the room itself is their background. Light comes only from what is happening at the piano: the key under your finger glows violet, the next key to play glows amber, a run's grades appear in their own colors on the staff, and the wordmark and chosen tab carry the magenta-to-cyan gradient that the room is lit by. Color is live feedback, not decoration.

The staff is the music on the stand. It spans almost the full width of the page, on white paper with near-black ink, or, if the learner picks it, on a darker well than the page. Ordinary notes are drawn in plain ink, so only the notes that mean something (pressed, playing, graded) are colored. The controls around it are dense and compact: small bold labels, groups under small cyan headings, tiles and segmented switches. It reads like a well-labelled practice console in a dim room, made for a learner who glances away from the keys and needs to find their place at once.

Rejected on purpose, by the user's own decisions: solid pink on every chosen option (it made the primary action, chosen options and tabs look the same), black beams (beams stay gray), a band painted behind note names, a legend that is always on screen, the browser's native select lists, and braces or flags drawn as approximate curves.

**Key Characteristics:**
- Deep violet room with open panels, each under one fine line; space instead of boxes inside them, and no shadows.
- Three strings in the two lower corners of an open card show where it ends.
- One gradient (Spotlight Magenta Glow to Cue Cyan Pale) for the wordmark and the chosen tab only.
- Glow is earned: only piano keys, the metronome's weight and live grades light up.
- Compact, bold type: nearly every label is 0.68 to 1.1rem, at weight 700 or more.
- The staff spans nearly the full page width, with engraved shapes traced from references.
- Every grade has its own hue at one lightness per mode, never shown by color alone.

## Colors

A night palette: violet neutrals with a faint red-purple cast, three stage-light accents (magenta, cyan, amber), and a separate set of grade colors that belongs to the staff.

### Primary
- **Spotlight Magenta** (#bd338f): the one solid fill for the action that starts something (Enable audio, Start exercise), the ticked checkbox square, and, at 30% (`chosen-tint`), the fill under a chosen option. On hover it mixes 80% with white (#ca5ca5).
- **Spotlight Magenta Glow** (#ff7bd5): the light magenta of rings and marks. It draws the 1px inset ring of a chosen option, a ticked tile's border, the tick in dropdown lists, every disclosure chevron and dropdown arrow, and the play surface's focus outline. It starts the brand gradient.

### Secondary
- **Cue Cyan** (#65e8f0): the small headings of the groups in a card (Notes, Playback, Time grid).
- **Cue Cyan Live** (#22d3ee): what the learner is pressing right now, on the staff. It draws the active note, played bars and live ties on the dark staff (#0369a1 on the light staff). It is also the piano keys' focus ring.
- **Cue Cyan Pale** (#86e8f3): the cyan end of the brand gradient.
- **Pressed Violet** (#8b5cf6, from #ddd6fe at the top to #5b21b6 at the bottom): the piano key that sounds right now, white or black.

### Tertiary
- **Footlight Amber** (#fbc86d): keyboard focus everywhere (a 3px outline) and the glow of a next-key hint on the piano.
- **Footlight Amber Deep** (#f5a524): the solid lower edge of a next-key hint.

### Neutral
- **Midnight Violet** (#100c21): the page, under a magenta wash at the top left and a cyan one at the top right. At the page's end the two are mirrored, cyan at the left and magenta at the right.
- **Midnight Well** (#0d0a1c): the countdown pill and the tint behind a dialog. The canvases paint their own, darker paper over it (#030712).
- **Curtain Violet** (#1d1638): popovers (panel menu, dropdown lists) and checkbox tiles.
- **Riser Violet** (#251c42), hover #463264: segmented pickers, the closed dropdown, the chosen tab.
- **Plum** (#43326b), hover #695b89: the default button fill.
- **Options Veil** (rgb(27 21 52 / 65%)) and **Box Veil** (rgb(20 15 42 / 62%)): see-through fills of the options that open under a panel's heading, and of the drop zone. Panels and the groups in them have no fill.
- **Hairline Violet** (#51436c), **Edge Violet** (#65547e), hover **#8d79ad**: the line of a panel, control borders, and either of them under the pointer.
- **Strings**: muted magenta, violet and blue (#a64e9a, #7c50a8, #5073b5) in a card's lower left corner, and blue, violet and purple (#2e84ab, #5162ad, #9055a9) in the lower right one, from the edge inwards. They repeat the two lights at the page's end in quiet tones and are used nowhere else.
- **House White** (#fff8ff), **Lilac Text** (#ded1eb), **Muted Lilac** (#b9accf), **Dim Lilac** (#9d8cb6): text from primary down to small counters.
- **Alarm Red** (#c92a2a): the delete button only.

### Staff and grades
The staff has its own palette in `Pianoer.Web/wwwroot/js/canvas.js` (dark and light versions, chosen with the staff's Light mode option). Paper is #ffffff with ink #111827; dark paper is #030712 with ink #e2e8f0 and staff lines #94a3b8. Barlines are dark and beat lines gray. The playback cursor is Cursor Rose (#fb7185, light #dc2626), and the note playing now is Playback Violet (#a78bfa, light #6c3faf). Note-length bars use one hue per pitch class, in a rainbow from C round to B (`pitch-class-colors.js`). The 88-key piano uses a saturated palette with the same hue order.

Grades, as dark/light pairs: correct #5ed99e / #007650 (a bluish green), wrong pitch #ea6a64 / #a21a1e, early or late #f2994e / #ca6719, too short or too long #f2d76c / #816500, missed #878c96 / #6f757e, extra #ed8ec0 / #911b6a. Review rings reuse these colors and add line weight and dashes: 3px for pitch, dashed for missed.

### Named Rules
**The One Solid Pink Rule.** A solid Spotlight Magenta fill means "this starts something" and appears only on `.button-primary`. A chosen tile is tinted (`chosen-tint`) and ringed with Spotlight Magenta Glow. A labelled segmented option uses Riser Violet with a magenta outline, and a chosen tab gets the gradient underline. To test: if two magenta fills sit side by side and only one of them is an action, one is wrong.

**The Meaningful Ink Rule.** On the staff, ordinary notes stay in plain ink. Color is reserved for notes that carry a meaning: pressed, playing, or graded.

**The One Lightness Rule.** Each grade color has one hue, and all grades share one lightness and chroma per mode (chosen in OKLCH). Different meanings stay at least 0.10 apart in Oklab, each grade reaches 3:1 against its canvas, and correct and wrong pitch also differ in lightness, so they stay apart for red-green color blindness. `canvas.test.mjs` enforces these checks.

## Typography

**UI Font:** Inter, then ui-sans-serif, system-ui, sans-serif. It is not shipped, so the app renders in the system sans wherever Inter is not installed (Noto Sans on the developer's machine).
**Title Font:** PianoER Title, shipped with the app (`Pianoer.Web/wwwroot/fonts/pianoer-title.woff2`, 7 KB), for the panels' titles and nothing else. `Pianoer.Web/wwwroot/js/start.js` loads it as the page starts, so it is there when the page first shows a title. It is Lexend at weight 500 under a name of its own, as its license asks of a changed copy; the license stands next to it. It holds the printable ASCII characters, the middle dot, two dashes and the apostrophe, so a title with any other letter needs a new cut. It is drawn at 98%, on the baseline of the other text, and at one weight whatever weight is asked for; without it a title falls back to the UI font in bold. The titles' line heights are fixed, so their rows are as tall in either font.
**Piece Font:** PianoER Piece, shipped with the app (`Pianoer.Web/wwwroot/fonts/pianoer-piece.woff2`, 12 KB), for the title of the score or exercise over the grand staff and nothing else. `start.js` loads it with the title font. It is Figtree Italic at weight 600 under a name of its own, with its license next to it. It holds the Latin letters of the European languages, and the flat, natural and sharp of the notation font, which exercise names use; other letters come from the UI font. The title's line height is fixed, so the staff stands at the same height in either font.
**Notation Font:** The app ships PianoER Notation (Noto Serif in regular, bold, italic and bold italic), PianoER Music (Noto Music) and PianoER Symbols (Noto Sans Symbols 2) for tempo marks, expressions such as "cresc.", chord symbols, tuplet and octave numerals. `Pianoer.Web/wwwroot/js/staff-fonts.js` loads the faces before the canvas measures or draws the score. Musical characters inside text, including the combining notes of tempo indications, use the bundled music font. Clefs, accidentals beside noteheads, time signatures, rests and the other engraved marks use their existing outlines (see Shapes).

Bold, small and compact: the whole UI uses 0.58 to 1.25rem, controls are bold by default (700), and headings differ in weight, font or color instead of size. Only the wordmark is in capitals with wide letter spacing.

### Hierarchy
- **Wordmark** (800, 1.25rem, 0.18em tracking, uppercase): "PianoER" in the page header, filled with the magenta-to-cyan gradient.
- **Headline** (Piece Font, italic, 600, 1.35rem, or 1.15rem up to 32rem): the title of the score or exercise over the grand staff.
- **Title** (Title Font, 1rem): card headings (Scores, Free play), each followed by a muted 0.78rem context span ("4/4 · 90 BPM").
- **Control** (700, 0.875rem): buttons. Status notices use 0.875rem regular text with 1.4 line height.
- **Label** (700, 0.8 to 0.82rem): tiles, segmented options, dropdown items, field labels.
- **Note** (400, 0.78rem, line-height 1.45, Muted Lilac): helper text under controls. It is used sparingly; PRODUCT.md keeps page copy minimal.
- **Hint** (500, 0.72rem): second lines in dropdown options.
- **Kicker** (700, 0.82rem, sentence case): the headings of the groups in a card, in Cue Cyan.
- **Staff labels**: note names are 16px text set on the canvas, shrunk to fit their row using `measureText`, never sized in scene units. Where a measure is too dense for one row, its names take turns in as few rows as keep them at 10px or more, each still under its own note (`note-name-rows.js`).

## Layout

The page uses the full browser width (`max-width: none`) and keeps the space around the content small, so the staff, the keys and the text get the width. Three custom properties in `app.css` hold those insets, and every panel uses them: `--page-inset` (`clamp(0.25rem, 0.75vw, 0.75rem)`, the page's padding), `--card-inset` (0.75rem, the padding of a card and of the staff panel) and `--box-inset` (0.75rem, the side padding of the options that open under a heading). The panels stack in one column, 0.1rem apart, with 0.7rem more under an open card: the grand staff first, the 88-key piano right under it, then the others in the ☰ menu's order. Only the two sound views stand side by side. Inside a card, content splits into `section-pair` groups side by side (two equal columns) or a 2×2 grid. Tiles flow in rows with a 12rem flexible basis; button rows divide their width equally. Each grand staff row has a base canvas height of `clamp(15rem, 22vw, 19rem)` (16rem up to 48rem, and `clamp(13.5rem, calc((100svh - 21rem) / 2), 15rem)` up to 32rem). Free play uses adaptive height by default, expanding the rows when extreme notation requires more space. The Fixed staff height switch reserves the entire playable MIDI range from initialization, with the same pixel staff-space size. The 88-key piano is at least 64rem wide (112rem with octave names). In a narrower card it shows the keys around middle C, or those of the exercise or score, and its arrows move it by an octave.

The page ends in three quarters of a window of empty space (`PageFooter`, `--page-footer-height`: 75vh, not dvh, which would change with a phone's address bar), so the last panels can be scrolled up to the middle of the window. It is not a card: no border and no fill, only the two mirrored lights, which reach no higher than the footer, and a faint Edge Violet staff that fades in from the left and closes with a whole-bar rest and the final barline. Its only text is **Back to top**, centred, in Muted Lilac (House White under the pointer). The staff and the lights are still, plain CSS and hidden from screen readers. A press anywhere on the footer leaves the focus where it is, because a timed run stops when the play surface loses it.

Spacing is set by hand, not from a scale. The values that recur are 0.4 and 0.5rem between controls, and 1.5rem between groups, or 2rem when they stand side by side.

Breakpoints: **56rem** (section pairs stack to one column), **48rem** (the insets shrink to 0.25rem for the page and 0.5rem for a card, the strings in a card's corners get shorter, the header stacks, segmented pickers wrap two to a row, the 12 key buttons reflow), **32rem** (button rows stack, card headings wrap, the staff header's buttons fill its width, and the timing gauge drops its Early and Late ends to fit beside the row's label). The Loaded score card has a shared Passage range and repeat-sign option above the flat Playback and Practice groups. On a computer, Unload score sits quietly in the card heading, and on a phone, upright or on its side, it fills the last row. From and To measure share a row, with the repeat-sign tile beside them where space permits. The two practice staff and note-checking fields share a row at wider sizes, and the metronome, repeat-passage, accompaniment and volume controls take whole rows. Accompaniment appears for a single practice staff, and its volume appears when enabled. The info icon opens the practice guidance, and the results disclosure appears when there is a grading summary. The score playback and timed practice controls live in the grand staff header. Scores and Fingering tools fill their rows the same way: upright, the page arrows take the row above the full-width Save score button; on its side, they stand at the end of the same row; the five fingers share a row over Remove and Lock fingering, and each other group of fingering buttons takes one row. Practice's buttons for a run do too: upright, the two Retry buttons share a row, with the next exercise and End exercise on a row each; on its side, the Retry buttons and End exercise share one row or, with the next exercise, stand two to a row. Stay here has the last row to itself, because it comes and goes with the countdown and must not move the others. In Device storage a button that stands alone is as wide as its box, and Confirm restore and Cancel share a row, where the progress of a restore takes the place of Cancel. Buttons in these cards leave out their keyboard shortcut on a phone. There is no phone layout beyond this.

**The One Border Rule.** A panel's own line is the only line around anything but a control. The groups inside a card (section groups, disclosures, the exercise in progress, the fingering editor, the metronome controls, the saved-score list, Device storage's rows) have no border, fill or side padding in any window, so their text and controls stand in line with the card's title, about 13px from the edge of a phone's screen. Their cyan headings and 1.5rem of space, almost twice the space inside a group, keep them apart. Hairlines only divide the rows of a list or table. Two things keep a box of their own: messages (the inline alert, the amber note that an exercise or playback controls the clock, the amber **Not saved yet**), and the options that open under a panel's heading, which lose theirs up to 48rem.

## Elevation & Depth

Flat. Panels lie on the lit page without a fill and are told apart by their line, their strings and space. Controls stand out by their violet fills and 1px lilac borders. Only things that float or glow get a shadow.

**Shadow Vocabulary:**
- **Popover** (`0 0.75rem 2rem rgb(0 0 0 / 45%)`): the panel menu and dropdown lists, which open in the top layer.
- **Keyboard bed** (`inset 0 0 0 1px #65547e`): the 88-key piano's frame, a line without a shadow under it.
- **Black key** (`0 0.35rem 0.3rem rgb(0 0 0 / 50%)`): black keys stand above the white keys.
- **Active key glow** (`inset 0 0 0.55rem #fff, 0 0 0.9rem rgb(167 139 250 / 95%)`): a pressed key, white or black.
- **Next key glow** (`inset 0 -0.7rem 0 #f5a524, 0 0 0.85rem rgb(251 200 109 / 85%)`): a next-key hint.
- **Light-mode mark rim** (`0 0 0 2px #fff`): the color key's swatches when the staff is in light mode.

**The Earned Glow Rule.** A glow means "this is happening now": a pressed key, the next key, the beat on the metronome. Buttons and messages never glow, and neither does a panel, but for the trace of color under its strings: 20% at the corner and gone within 22px, inside the card. It never moves or lights up.

## Shapes

Gently rounded and consistent. Controls use 0.6rem corners, tiles and canvases 0.65rem, the drop zone, status notices and the options under a heading 0.7rem, cards and popovers 0.75rem, so each container is a little rounder than what it holds. Counters are pills (999px). Piano keys are square at the top with tiny 0.18rem corners at the bottom, like real keys. Inside a joined row (segmented pickers, the sound source picker), only the end segments are rounded, at `calc(0.6rem - 1px)`, so a chosen end segment's ring follows the corner.

Marks are drawn by hand in CSS or SVG: chevrons are rotated 2px Spotlight Magenta Glow corners, the tick is an SVG path with round caps, and the ☰ icon is three 2px gradient bars. On the staff, the brace and the note flags are filled outlines traced from the user's reference engravings (`grand-staff-brace.js`, `grand-staff-flag.js`). The clefs, the accidentals, the digits of a time signature and the C and cut-time signs are filled outlines from an openly licensed engraving font (`grand-staff-signs.js`), at the sizes of the music-theory book; the small staff pictures draw the same ones. Rests, articulations, ornaments, pedal marks, segno, coda and the letters of dynamics (f, mf, sfz) come from the same font (`grand-staff-marks.js`). Spacing on the staff is measured in staff spaces, not in canvas units.

Staff lines, ledger lines, barlines, stems and brackets are ruled at one thickness, 0.08 staff space and at least 1px. A stem's outer edge is flush with its notehead's, and a beam is 0.5 staff space thick with upright ends flush with its outer stems.

## Components

### Buttons
Solid and flat; you press them, they don't lift.
- **Default** (Plum #43326b, House White, 0.6rem corners, 0.62rem × 0.85rem padding, 2.55rem minimum height, 700 at 0.875rem): a transparent 1px border keeps every button the same size. Hover mixes the fill 80% with white, only where there is a pointer, because a touch screen would keep that look after a tap; a press moves the button down 1px, and on a touch screen also brightens it; transitions run 140ms ease.
- **Primary** (Spotlight Magenta): only for the action that starts something.
- **Quiet** (transparent, Lilac Text, Hairline Violet border): secondary actions such as End exercise and the staff header's toggles. Hover brightens the border to #8d79ad and adds a 9% white tint.
- **Danger** (Alarm Red): delete only. In a score's actions menu, Delete uses the existing rose accent.
- **File button** (`.file-button`): a label drawn as a default button over its file input, for a file that is read as soon as it is chosen (Restore backup). The input stays focusable under the label, so the button takes its focus ring and disabled look.
- **Focus**: a 3px Footlight Amber outline at a 0.2rem offset; on a field for a whole number (`data-positive-integer`) it is Spotlight Magenta Glow. **Disabled**: 45% opacity and a not-allowed cursor.
- **Action icons** (`ActionIcon`): small 1.05rem line icons in the button's text color, with round caps, a 0.4rem gap and visible text labels. Use them for playback and practice transport, audio, MIDI connection and saving. The icon is decorative and the text names the action for assistive technology. After a save that worked, the save button shows a check in place of its save icon for two seconds. It is the same size and color and comes without motion, so nothing moves.
- **Icon-only buttons**: Each score has one quiet ellipsis button (2.2rem square, 44px on touch screens) beside its title. The button opens a violet popover with labeled Download .mxl, Rename and Delete actions, which closes on selection, Escape or an outside press. Its `data-tooltip` names the action on hover, keyboard focus or a long press, and `aria-label` names the score. A card's Hide button (`PanelHideButton`) is a crossed-out eye in Lilac Text without a border, 3.25rem wide and as tall as the heading's other buttons, with the "Hide" tooltip and "Hide" plus the panel's name as its accessible name. The eye keeps it apart from the magenta chevron, which folds the card. The popover uses the browser's top layer to keep it clear of the scrolling list. The saved-score list's previous and next page arrows are quiet 3rem × 2.55rem rectangles on either side of "Page 1 of 3", named by `aria-label` and `title`, and so are the 88-key piano's arrows, beside the keys-in-view range. They only show while the piano is wider than its card. Everywhere else, keep the text label.

- **Staff size** (`StaffSizePicker`): one Riser Violet field with an Edge Violet border and 0.6rem corners, like the tempo's stepper. The percentage stands in the middle (House White, 700) between two Plum buttons, a minus and a plus. A 3px see-through border keeps each button's fill inside the field, so no border sits in a border and a press on the edge still counts. In Staff view on a computer, the border is 1px to give the signs more visual height. The words "Staff size" stand before the field. In Staff view on a phone, upright or on its side, it has a row of its own and the field stands at the right, at most 20rem wide. On touch screens its buttons are 44px tall.

### Checkbox tiles
The whole label is the target, and the checkbox sits on the left. A Curtain Violet tile with a Hairline Violet border, 0.65rem corners, at least 2.55rem tall, holds a 1.25rem square (2px #7a679b border, 0.35rem corners). Ticked: the tile's border turns Spotlight Magenta Glow and its fill becomes `ticked-tint`, while the square fills Spotlight Magenta with a white SVG tick. Every checkbox in the app uses this tile (`.control-checkbox`).

### Drop zone
Scores loads a file through one zone (`.score-drop-zone`), not a bare file input: Box Veil, a 1px dashed Edge Violet border, 0.7rem corners and 0.7rem × 0.85rem padding around a centered row with a Muted Lilac upload icon, "Import your score" and a smaller "MusicXML, image or PDF, up to 10 MiB" line. The file input fills the zone unseen, so a click anywhere opens the file chooser and a dropped file is read the same way. The visible line names the input and the note describes it, so voice control can use the words on screen. A file dropped anywhere else on the page is refused (`Pianoer.Web/wwwroot/js/file-drop-guard.js`), so a near miss never opens the file in place of the app. Hover brightens the border to #8d79ad, and a dragged file turns it solid Spotlight Magenta Glow over `ticked-tint`. It takes the amber focus ring. It is a control, like a tile, so it keeps its border on phones.

While a score loads, its progress stands in the zone in place of the prompt, which keeps its room, so nothing moves: the loading spinner at the icon's size, "Importing score…" and, as a note, the file's name or why it can take long. An import that waits for the server says "Waiting in line…" and "2 ahead of you", or "You're next". One that runs on the server has a quiet Cancel button over the zone's right end (`.score-import-cancel`), beside the label and not in it, where a press would also reach the file input. The progress makes room for it. The zone's border fades to Hairline Violet and its text keeps full strength, while the AI tile, the key and their buttons take the disabled look. The result has a row of its own below the saved scores: a #5ed99e check, a bold line with the title and length, and a note for what was simplified. If the learner is playing when a server import ends, the row says "… is ready" instead, with an Open score button under it, and the message in the header says so too: a score never ends an exercise, a run or playback by itself. The result goes once the score is saved or another one is opened. The changes an AI review leaves to make by hand are listed under it; they stay after a save and go when another score is opened. A failed import is an inline alert instead. When the server stopped it, the alert says what to import instead, and no second attempt is offered under it.

### Not saved yet
An imported score is not in the library until it is saved. Until then an amber box (`.unsaved-import`, with the notice's border and fill, rgb(251 200 109 / 45%) over rgb(105 75 23 / 20%), as when an exercise controls the clock) fills the free space beside Save score and says **Not saved yet** in Footlight Amber with the score's title. It is no taller than the button, so nothing moves. On a phone, and in any window up to 48rem, it takes a row above the buttons. It goes when the score is saved, unloaded or replaced.

### Search field
The saved-score list's search (`.saved-score-search`) is a filled field like the closed dropdown, with 0.5rem corners. An `ActionIcon` magnifying glass stands in it before the text, and a press on it lands in the field. There is no label above it: the placeholder "Search by title" is also its `aria-label`, and icon and placeholder are Muted Lilac, which is 7:1 on the field.

### List grip
The saved-score list ends in a grip (`.saved-score-resizer`): a centred 2.75rem × 0.2rem #7a679b pill that turns Spotlight Magenta Glow under the pointer and takes the amber focus ring. It fills the gap above the save bar. On touch screens it is 1.75rem tall and only 6rem wide, so a swipe beside the pill scrolls the page. The list has no `overscroll-behavior`: when it cannot scroll further, the page does.

### Segmented pickers
The labelled segmented picker matches the other input fields: its caption stands above the frame, with the same label typography and 0.4rem gap. Right under a title that says the same, it has no caption, only an accessible name. The frame uses Riser Violet, an Edge Violet border, 0.6rem outer corners and the standard 2.55rem single-row input height. The frame has 0.125rem inset spacing. The chosen option keeps the Riser Violet fill with a 1px Spotlight Magenta Glow border and 0.4rem corners. Longer groups can wrap into additional compact rows. Radio inputs keep their native keyboard and screen-reader behavior; focus is an inset amber outline. Sound source and fingering choices use the same frame and pressed-button state. The 12-key scale picker uses separate key tiles with `chosen-tint` and a Spotlight Magenta Glow border on the chosen key.

### Practice tabs
The Practice card's activity picker (note reading, scales, chords) is drawn as tabs, not as another row of options. They sit on a bottom hairline, unselected tabs are Muted Lilac, and the chosen tab is Riser Violet with a 3px gradient underline. The Progress card's path and chart choices use the labelled segmented picker.

### Dropdown select
`DropdownSelect` replaces every native select. Closed, it looks like a filled field: Riser Violet with an Edge Violet border, 0.6rem corners, and a Spotlight Magenta Glow chevron. Open, its list is a popover like the panel menu (Curtain Violet, 0.75rem corners, popover shadow). Options are 0.45rem rounded rows; the current choice gets a magenta tick and a 22% magenta fill, and the option under the arrow keys gets a 2px Spotlight Magenta Glow outline. A muted hint can sit on a second line.

The Range list also has a picture beside each option (`OptionPicture`): the name and hint on the left, a `LevelPicture` on the right, in rows of about 5rem. Above 75rem it is 46rem wide with two columns, read down the left one first, so all ten ranges show at once. Below that it is one column, 24rem wide or, up to 32rem, as wide as its control. It takes the room under its control and scrolls when that is short; with hardly any room there it opens above.

The **One beat is a** list has a small picture beside each name (`NoteValuePicture` with `HasSmallPictures`): the note itself, drawn as on the grand staff, on a 2.5rem piece of white paper with 0.45rem corners. The list stays as narrow as its text and pictures, scrolls when a short window has no room for all five, and the closed control shows only the text.

### Cards and the groups in them
Cards are `<details>` panels without a fill, with `--card-inset` padding (0.75rem, or 0.5rem up to 48rem), 1.5rem of room at an open card's end and 0.75rem at a folded one's. Like the grand staff panel, a card has one crisp 1px Hairline Violet line (`::before`) over its top with 0.75rem corners. It is weakest in the middle (35%) and fades away down both sides, within 3.75rem on an open panel and 2rem on a folded one. Only on a card, a trace of it (`::after`, 50%) goes on down the left side, so that a tall card still reads as one: down to the strings, or to the bottom of a folded card. The line turns #8d79ad while a pointer is on the heading, which folds the card.

An open card ends in **strings**: three 1px lines that follow each lower corner, 3px apart, each fading out along both arms. On the left they lie along the bottom, on the right they stand up the side, like strings running past the edge. A folded card has none, and neither has the grand staff. The outermost string reaches this far, and the two inner ones are shorter in proportion:

| Window | Left, along the bottom | Left, up the side | Right, along the bottom | Right, up the side |
| --- | --- | --- | --- | --- |
| over 48rem | 112px | 22px | 44px | 80px |
| up to 48rem | 84px | 22px | 44px | 60px |

They are four small drawings in `app.css`, in the background of an open card, so they load with the stylesheet, take no presses and cost nothing while a score plays. The `scale()` of each string's gradient is its length. Nothing in a card may stand on them: its content ends 1.5rem above its bottom edge and `--card-inset` beside it. `panel-outline.mjs` checks the line, the strings and the title font in a browser.

A card's summary row holds the title, a muted context span, and on the right the Hide icon and then, in the corner, a magenta chevron. Both stand in line from card to card: Hide always ends 0.6rem before the chevron, whatever the gap of its heading (`--heading-gap`). On a touch screen the space right of the chevron folds the card too. The grand staff has its own visualization panel. Every other dashboard panel is such a card, the 88-key piano, Waveform and Frequency spectrum included. A card with options (`.card-options-toolbar`) has a second button left of Hide, with quiet violet toolbar styling. On the 88-key piano it is Options with the Staff view sliders icon. In Scores it is Import with an upload icon. It has no fill until it is open, and opens a box (Options Veil, Hairline Violet border) right under the heading. On Waveform and Frequency spectrum (`PanelInfoButton`) that button is an info icon with the same chevron and no word, named after its card, and its box explains the graph. In Scores that box holds the full-width import zone and AI review tile above the OpenRouter key. The tile leads to the key when there is none. On a phone in either orientation, the import section fills the card width and ends with a Hairline Violet divider before the saved scores. Closing Import hides the import controls while keeping the file input mounted; import results and recovery actions appear below the saved scores. The piano's range and keyboard arrows share its heading on wide screens. On a phone, upright or on its side, they take a row under the keys, the range at the left and the arrows at the right. Collapsing the card hides all of these. Waveform and Frequency spectrum show the graph with its axis labels right under it. The description waits in the info box at 0.75rem, with the key to the plot's line on its right, or under it up to 32rem. A closed Waveform or Frequency spectrum is not drawn until it opens. Inside a card, `.section-box` and `.timing-section` group related controls under a cyan heading, 0.8rem apart, without a box (see The One Border Rule).

### Navigation
The ☰ panel menu (three bare lines at the left of the header, on a square button whose 9% white fill shows only under the pointer and while the menu is open) opens a popover anchored beneath it, listing every page section as a checkbox tile in three groups: Play & scores, Practice tools, and Analysis & storage (with Device storage last). The title is House White, group headings are Cue Cyan, unchecked tiles use Riser Violet, and the checked tiles keep the magenta tick and tint. The menu scrolls within the viewport on short screens. The header holds the gradient wordmark on the left, a link that loads the page again but looks like plain text (no underline, hover or pressed look; only the keyboard's amber focus outline shows it, and its touch area is 44px high), and the MIDI connection button and Audio disclosure on the right of that same row. The plug and speaker icons, Muted Lilac 0.8rem labels and connection dot form a quiet control group, told apart by space alone. The Audio popover contains Enable audio, the sound-source picker, and the MIDI input and output details. It fits within the header in portrait; up to 28rem the MIDI label is shortened and up to 22rem the plug and status dot suffice. A compact status card (`StatusNotice`, `role="status"`) floats over the right end of the header staff below the controls, up to 26rem wide. It has a Riser Violet background, an Edge Violet border, a circular cyan information icon or an amber warning triangle, and a 44px × button. Up to 48rem the card fills the header with an 8px gap below its controls, and the decorative staff is hidden while the notice is visible. It never moves the page: the grand staff comes right under the header and must stay still during a run. It closes with its × button or after 10 seconds, counted only while the app has the focus, and the next message brings it back. The × never takes the focus, because losing it stops a timed run.

The staff under the button and the wordmark (`HeaderStaff`) is the counterpart of the footer's, in the same two violets: five Edge Violet lines that come in from nothing in a bend below the ☰ button, reach their full strength in front of the clef, and fade out at about two thirds of a wide window. It carries the opening of "Für Elise". Nothing of it comes nearer to the button than about 12px, so it never looks attached. It moves the page down by 55px. Up to 40rem it is as wide as the header, engraved closer, stops at the third measure's first note and takes 49px. It is a still SVG, hidden from screen readers, and a press on it leaves the focus where it is, as in the footer.

### Piece heading
Over the grand staff panel, on the page itself and in line with the panel's text, stands what is on the staff (`PieceHeading`): the title in House White, in the italic Piece Font at 1.35rem, and under it what is known of the piece in Muted Lilac at 0.82rem, joined by middle dots ("Op. 100 No. 2 · 33 measures · A minor"). An exercise puts its name and its details there. A detail that the score doesn't have is left out. Its height is fixed at 2.7rem, or 3.05rem with a 1.15rem title up to 32rem, and stays when free play leaves it empty, so the staff never moves. Each line stays on one row and ends in "…" when it is too long, with the full text on hover.

### Signature: the grand staff panel
The panel with the widest canvas on the page. It shows no title: "Grand staff" is a heading for screen readers only (`.grand-staff-header h2`). Its header holds the run controls at the left edge, a muted context ("Free play"), and a quiet violet toolbar on the right. Staff view uses a sliders icon, Color key a four-dot icon, each with its label and a muted disclosure chevron. Reset highlights is an icon-only circular arrow with a hover label and a fine divider. The toggles share one surface with a violet tint and highlight when open. On phones the two disclosures share the available row and the reset keeps a 44px touch target at its end. The Color key opens in place below the header, pushing the staff down; it is closed by default, not remembered between visits, and stays the app's purple even when the staff is light. The toggles stand at the panel's right edge and never move during a run. Above 77rem the run controls, feedback, context and staff toggles share a row, in that order. In a narrower window the context and the feedback take a 1.2rem line of their own, over one row with the run controls and the staff toggles. Between 32rem and 56rem the staff toggles have their own row at the right. A phone on its side (40rem to 60rem) has all the buttons on one row, 44px tall: the run and Play buttons share what Stop and the staff toggles leave. Up to 32rem the feedback stands at the right end of the context's line, with the run and playback controls below it, followed by the staff toggles. On short portrait screens the score rows are between 13.5rem and 15rem tall, leaving room for the transport above them. Measure navigation is a pair of compact, quiet violet chevrons at the right under the staff, with Previous measure and Next measure as the hover and accessible names. The full screen button ends their row. On a phone, upright or on its side, the arrows share the width it leaves and are 2.75rem tall.

Staff view on a phone, upright or on its side, is a flat settings list. Note names, Simple note names, Fingering, Simple fingering, Note lengths, Beat lines and Metronome each take a 44px row, with the label at the left, a violet or magenta switch at the right and a Hairline Violet divider underneath. Simple note names and Simple fingering are inset below their parent switches. Free play adds Fixed staff height after Metronome. It is off by default and the learner’s choice is remembered between visits. Staff theme has a joined Light/Dark field with sun and moon icons and a Plum fill on the chosen side. Staff size, Measures per page for scores and exercises, and Tempo have a row each. The fields have one width, height and place. Tempo is a field like Staff size there, with the number and BPM between its minus and plus. In full screen an exercise has this field in the header instead. The computer retains its compact icon and checkbox tiles. The 88-key piano's options share this layout (`.staff-view-options`): the two switches, then Key width and Show note names as fields.

### Full screen
Four corners pointing outward, inward while it is on, in the action icons' line style (`FullScreenButton`). The button has no border or fill until it is pointed at, like Hide, in the size of the arrows beside it, and its icon stands in line with the sheet's right edge. It is under the sheet, not on it, so it never covers a note.

In full screen the panel lies over the page without its outline, on #100c21. The sheet has all the room above one line: run and playback buttons, tempo, metronome, latest grade, Staff view, Color key, Reset highlights, the arrows, and the way out in the bottom right corner. The context and the piece's name are left out. The latest grade keeps 7rem, so that no button moves during a run. Up to 70rem Staff view and Color key are icons. Up to 39rem, an upright phone, there are two lines of 44px in every state: the run command, Play score, Stop and the metronome over Staff view, Color key, Reset highlights, the grade, the arrows and the way out. The grade or count-in stands in the middle in two short lines of 0.72rem, and under 22.5rem, where it has no room, it is left out and Play score is only its icon. While an exercise is on the staff, a phone in either orientation shows the tempo field of Staff view in the place of Play score and Stop, which only scores and free play use. It is as wide as they are, and under 22.5rem it holds the number without its unit. A phone on its side keeps 46px free for Reset highlights in free play, so that no button moves when an exercise starts. It has no room for "score" beside Start practice, so there the playback button shows Play, Pause or Resume. Its accessible name and hover label keep both words. Open options stand between the sheet and the line. The rows share the height equally and are drawn at one scale, at most 47.5vw (19rem on an upright phone) high. Under 36rem of height, as on a phone on its side, one row shows at a time, the current one, and open options cover it. Messages stand in the top left corner over the sheet. `js/full-screen.js` uses the browser's full screen for the whole page, not for the panel, so that messages, questions and hover labels still show, and the same layout fills the window where a browser has no full screen. `full-screen.mjs` checks it in a browser.

The play surface takes the focus on the way in from a panel that full screen hides, because losing it stops a timed run. The staff is no Tab stop, and it has no focus ring on the way out (`data-quiet-focus`). The ring shows only when a button that a keyboard user pressed is disabled and the staff takes its focus.

### Staff size
50, 75, 100, 125 and 150%, on the page and in full screen. The staff is drawn for its own size and zoomed, so the notes, their spacing, names and fingering keep their proportions and stay sharp; only the lines never get thinner than a pixel, and a note never gets harder to hit with a finger. The labels of the rows and the buttons keep their size. In full screen the size multiplies the height a row has at 100%, up to the whole sheet: larger rows that leave no room for two show one at a time, as does a window under 36rem except at 50%, where both rows fit on a phone on its side. Below 50% names and fingering are too small to read, and above 150% a phone shows fewer than two measures. `staff-size.mjs` checks it in a browser.

### Signature: the staff's sheet
The two rows of a score, an exercise or free play stand on one sheet of paper (`.score-sheet`), as in a printed score: one shape with 0.65rem corners and one 1px edge (Hairline Violet, #64748b in light mode, Cue Cyan while fingerings are edited). The sheet's paper and ink are the canvas's own, so no seam shows, and only a 1px line in 16% ink separates the rows. Each row of a score or exercise has a 24px label strip in 0.75rem, weight 500, sentence case: its measures on the left, its status on the right. The current row's label is in full ink with a dot before "Current". Look ahead and Previous are in 78% ink without a dot. The mark follows the status, because during a run the lower row can be the current one. The strips stay one line high when the timing gauge joins the first one, so the staff never moves. One pill button can stand in the first row's status place, and up to 60rem, where the strip has no room beside the timing gauge, smaller on the sheet's upper edge (`.score-sheet-pill`): the countdown to the next exercise with **Stay here**, or **Practice measures 3–4** after a score went wrong there. On a phone the whole sheet, at least 40rem wide, scrolls sideways in one piece and keeps its edge. A single row has the same sheet. Free play has no labels. The two live rows share one vertical fit. With Fixed staff height enabled, both canvases reserve space for MIDI pitches 0–127, including ledger lines, stems, accidentals and ties, before the first note is played. The staves retain their pixel spacing and stay in place as notes enter or leave either row. The option appears only in Free play, where disabling it restores the adaptive fit.

The sheet must cost nothing while a score plays. It doesn't clip, because that would put the playback cursor's layer behind a mask, and its edge is a border, because an inset shadow that large dropped frames in Firefox. `score-sheet.mjs` checks the sheet in a browser.

### Staff run bar and grade marks
`GrandStaffRunBar` brings the start or end button and `GrandStaffTransport` together at the left edge of the header. The practice command uses a filled violet button with an Edge Violet border. Play score is a quiet button with a play or pause icon and a separate stop button, whose icon is a filled square with slightly rounded corners, wherever the app stops something. The tempo uses House White tabular numerals, a muted BPM label ("♩. BPM" in a 6/8 exercise, which counts dotted quarters) and a joined minus/plus stepper. Its numeric field has a Spotlight Magenta Glow focus outline and violet focus fill. A Hairline Violet divider separates playback and tempo on wider screens. During a run the latest grade stands beside the context, always starting at the same place, or on an upright phone always ending there, so the staff and buttons stay steady. The count-in and a finished run's result are the only texts beside it: the header doesn't count the notes while they are played. The result is an accuracy for a score, and "7 of 8 right" for an exercise, with "Level 1 passed" when it completes one. Under 24rem the accuracy takes the grade's place, and an exercise's result always does. The Practice card does so for an exercise. On a phone the start button and playback group fill their own rows at the narrowest widths. When a score or run is on the staff and the screen is at least 22.5rem wide, the short run command shares a row with playback. The command never wraps: up to 44rem, from 56rem to 64rem, and on a phone on its side, it says Start exercise, since its full name can be longer than the row. A phone, upright or on its side, has the tempo in Staff view instead of the header: labelled, last among the fields, with the stepper at the right and its buttons 44px tall. `StaffTempo` is drawn in both places and `app.css` shows one. `StaffMetronome` is the metronome icon with a swinging arm, 2rem tall in a bare button 1.5rem after the stepper. `metronome-pendulum.js` places it on the audio clock: the arm reaches a side on every beat (every dotted beat in 6/8), and the weight lights up in Footlight Amber on beat 1, in #a5f3fc at the start of a beat group and in Cue Cyan on the others. It stands higher at slow tempos. Stopped, the arm rests at the right in quiet ink. While a score plays, the button is disabled and keeps its full strength. With reduced motion only the light marks the beats. On a phone, and in windows up to 37.5rem, it stands in the header's top right corner, on the line of the context and as tall as capitals of the title font at 1.1rem, with a 44px touch target. The Color key and run bar both use `GradeMark`. In light mode the mark sits on a small patch of staff paper. A correct note has a check, a wrong pitch a cross, early and late have wedges pointing left and right, short and long holds have end ticks at different distances, a missed note has a dashed hollow head, and an extra note has a plus. The same marks are drawn in staff spaces beside graded notation. A wrong key in note checking appears as a ghost head with its accidental beside the target note until the next key.

### Run confirmation
`ConfirmDialog` asks before something is lost: a run, unsaved fingering, the practice history, or the saved OpenRouter key. It opens in the top layer over a Midnight Well tint. Its 26rem maximum width, Curtain Violet fill, Edge Violet border, 0.75rem corners and popover shadow match the existing controls. The answer that keeps what is there (Keep playing, Cancel) receives focus. The confirm action uses the primary button when it starts something (Restart, Load score) and the danger button when it deletes something (Forget key, Clear history, Unload score with unsaved fingering; `ConfirmQuestion.IsDestructive`). Escape closes the dialog, keeps what is there and restores focus; after Forget key, focus moves to the key field that replaces the Forget button, and after Clear history to Start recommended. A link in the dialog's text (openrouter.ai) uses the learning links' #8fe8f5 with a 0.18em underline offset and opens in a new tab.

### Inline alert
An import failure appears below its input in a full Wrong Pitch border and a 14% tint of that color, with House White 0.82rem text and 0.6rem corners. It is announced as an alert and describes how to recover.

### Crash bar
`#blazor-error-ui` in `index.html`, which Blazor shows when the app has crashed. A Curtain Violet strip along the window's bottom edge (up to 48rem a card, 0.75rem clear of the edges) holds a piece of the header's staff with one Wrong Pitch note falling off its lines, "Something went wrong.", Reload and ×. It is plain HTML and CSS, because the app no longer runs, and it is announced as an alert.

### Progress charts and staff pictures
A chart (`ProgressChartPlot`) shows one skill by practice day: a 2px Cue Cyan line over a 10% fill, with a dot on the latest day, or on every day when there are fewer than five. Hairline Violet grid lines and Muted Lilac labels stay behind it, and a dashed Muted Lilac line marks the score that passes. A single series needs no legend: the kicker names it. Pointing at a day, tapping it, or using the left and right arrow keys shows its figures in a small Riser Violet popover. A skill without runs says so in the middle of its empty plot. A staff picture (`StaffPicture`) shows notes in plain ink on white paper with 0.65rem corners, with the note's name in text beside or below it.

On the guided paths each level has a picture of its own (`LevelPicture`), engraved in a fixed 64px height from an example that the exercise composer makes for the level. A wider picture spreads its notes out instead of enlarging them, and on paper up to 134px the whole picture shrinks to five sixths. White paper marks a level that has been played or is the next step. A level still ahead has see-through violet paper with Muted Lilac notes and #7a679b staff lines, which must keep a contrast of 3:1. Paper never says it alone: a tick, three run dots or the words "Next step" stand beside the name, and the next step also has a 2px Cue Cyan ring.

Practice uses the same picture, always on white paper: in the Range list, and above Start for the exercise it would start, as wide as the Notes group and close to the button. Both show the range with the chosen staff, mode and rhythm, so the picture chosen in the list is the one that appears. These pictures have 5px more paper above and below, for ledger lines on a grand staff, and are never narrower than 148px. They all have one height, so a new picture never moves Start.

### Signature: the 88-key piano
Keys are buttons on a near-black bed (#0b0819). White keys have a soft lilac-to-white side gradient; black keys are violet-black with a drop shadow. Pressed keys, white and black alike, glow Pressed Violet with their names in white, also when they are the next key, and next-key hints glow Footlight Amber with a solid amber lower edge. Hovering a key gives it a #463264 fill, a pink edge and a 1px lift, but never over the pressed color, and never on a touch screen, where it would stay on the key after a tap. **Color keys by note** (off by default) uses a saturated 12-color pitch-class palette at 98% opacity over the resting keys. Each note color has a dark or white label chosen for contrast. Hovered, pressed and next keys replace that tint, so it never competes with them. **Key width** (1×, 1.5×, 2×, 2.5×) multiplies the width the keys have by themselves and leaves their height alone, so the staff and the keys still fit a phone together. At 2.5× a white key is 49px wide on a phone. The key in the middle stays there when the width changes. The arrows move the piano by an octave, or by the whole keys in view when there are fewer, because a swipe plays the keys instead of moving them.

### Signature: the timing gauge
Printed on the score's sheet in the first row's label strip, without a box of its own, in the sheet's ink (0.75rem bold). It has a column of its own, so it stays in place when the row's status goes. It holds a 0.55rem track in 16% ink with a green on-time band, a 2px ink line for the beat, faded dots for earlier key presses, and a larger dot for the latest press, ringed in the paper's color. The latest dot and the words beside it have the verdict's color; on white paper early and late are #b05914, darker than the canvas's marks, because words need 4.5:1.

## Do's and Don'ts

### Do:
- **Do** keep solid Spotlight Magenta (#bd338f) for the primary action only, and show a chosen tile with `rgb(189 51 143 / 30%)` plus a 1px inset #ff7bd5 ring. Labelled segmented options use Riser Violet with a 1px #ff7bd5 border.
- **Do** show keyboard focus as a 3px Footlight Amber (#fbc86d) outline everywhere except the piano keys, which use an inset Cue Cyan Live (#22d3ee) ring, and the whole-number fields, which use Spotlight Magenta Glow (#ff7bd5).
- **Do** keep the groups in a card apart with their cyan headings and 1.5rem of space, not with boxes, lines or shadows.
- **Do** give every new panel the class of a card, which brings its line, strings and title font, and check that nothing in it stands on its strings.
- **Do** take the space around a panel's content from `--page-inset`, `--card-inset` and `--box-inset`, and check the result at 320 and 390px.
- **Do** make every checkbox a `.control-checkbox` tile with the checkbox on the left, and every select a `DropdownSelect`.
- **Do** keep beams and beat lines gray in both staff modes, so barlines stand out.
- **Do** measure staff marks in staff spaces and fit staff text from `measureText` in `canvas.js`, and check them on both the 240px and 304px canvases.
- **Do** keep each grade's color at the shared lightness for its mode and show it with a shape or line style as well, never by color alone.

### Don't:
- **Don't** fill tabs, chosen options and the start button with the same solid pink.
- **Don't** use black beams, a background band behind note names, or a legend that is always on screen.
- **Don't** use the native `<select>`, or put a bordered box inside another bordered box (the staff size's two buttons have a fill but no border for this reason).
- **Don't** add explanatory notes to the page or the menu; keep labels short and put detail in the docs.
- **Don't** draw braces, flags or ties as approximate curves; use the traced outlines and conventional engraving placement.
- **Don't** give a group inside a card a border, a fill or side padding of its own; every nested layer takes width from the controls.
- **Don't** make buttons or messages glow, or add to the trace of color under a card's strings; glows belong to keys and live feedback. Don't blur or smudge a panel's line either; the user tried it and went back to the crisp line. Don't animate the strings, draw them past the card's edge, or give them to a folded card or the grand staff.
- **Don't** use the title font for anything but the titles of panels, or the piece font for anything but the title over the grand staff.
- **Don't** put a visible title in the grand staff panel.
- **Don't** add a second gradient between two colors. Spotlight Magenta Glow to Cue Cyan Pale (#ff7bd5 → #86e8f3) is the only one, for the wordmark and the chosen tab. The lines and strings of panels only fade out, each in one color.
