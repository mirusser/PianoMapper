# AI score import evaluation material

The pieces here were composed for this repository and their original
music and source MusicXML are dedicated to the public domain under CC0-1.0.
`generate.py` writes `clean.musicxml`, `dense.musicxml` and
`synthetic-errors.musicxml`, engraves `clean.png` and `dense.png` with Verovio
6.4.1 and CairoSVG 2.9.1, and derives `clean-blurred.png` and `dense-blurred.png`
from them with Pillow (downscaled to 35% and 55%, then scaled back). It needs
Verovio 6.4.1, CairoSVG 2.9.1, Pillow 13.0.0 and pypdf 6.4.2. The
`-audiveris.mxl` files are not generated: they
come from the hosted conversion endpoint, as described below. Verovio's default [Leipzig music font](https://github.com/rism-digital/leipzig)
is distributed under the SIL Open Font License 1.1; this dedication does not
claim ownership of that font. The output images are redistributable.

| File | Role |
| --- | --- |
| `clean.png`, `clean.musicxml` | Four-bar reference with a chord, repeated C4, quarter rest, both staves and fingerings. The reference XML itself is the zero-difference control. |
| `dense.png`, `dense.musicxml` | Eight bars over four systems, with eight upper-staff eighth notes against four lower-staff quarter notes per bar. |
| `clean-audiveris.mxl`, `dense-audiveris.mxl` | Actual normalized results returned by the existing hosted conversion endpoint for those PNGs, using Audiveris 5.10.2. |
| `clean-blurred.png`, `dense-blurred.png` and matching `-audiveris.mxl` files | The same scores after resolution loss and their actual normalized Audiveris results. |
| `synthetic-errors.musicxml` | A deliberately altered version of `clean.musicxml`, **not** Audiveris output. It gives deterministic pitch, rhythm, note/rest, chord and bass-staff regression cases. |
| `clean.pdf` | A vector PDF of the clean score. |
| `multipage.musicxml`, `multipage.pdf` | An 18-bar reference and its three-page vector engraving, with chords, eighth notes, a rest and fingerings. |
| `multipage-scanned.pdf` | The same pages as slightly rotated, blurred and noisy raster images. |
| `blank-page.pdf` | A music page, a blank page and another music page. |
| `two-pieces.pdf` | Two separately engraved, indented music pages. |
| `encrypted.pdf` | The clean page protected by user password `piano`. |

The archives were produced through the app's preprocessor and normalizer, and
the endpoint accepted them after parsing them with `MusicXmlScoreReader`.
The Audiveris installation reported no OCR language data. In each bar of the
clean image, the visible upper fingerings are 1 and 3 on the C4/E4 chord, 1 on
the repeated C4, and 5 on G4; the lower fingerings are 5 on C3 and 1 on G2.
The normalized Audiveris output respectively has absent/1, 1, 2, and 2/1:
missing or incorrect values are actual recognition errors. The dense archive
also misses several of the visible fingerings in its first bar. These are
examples to verify, not a complete catalogue of all OCR errors.

In `clean-blurred-audiveris.mxl`, measure 1's quarter rest is read as a G4
half note; measures 3 and 4 have a spurious B3 in a bass chord with C3. In
`dense-blurred-audiveris.mxl`, measure 7 has D4 and E4 quarter notes where the
image has eighth notes, and the final upper notes have the wrong order. Contract
version 2 can express most of these errors (false tuplets, a rest read as a note,
extra chord members, notes in the wrong voice), but not the spurious slurs,
accents and staccato marks, nor measure 7's slurred notes, which cannot be
deleted safely: those must be listed as changes for the learner. Compare the
complete score, not only these examples, before recording a model result.

In the synthetic file's first measure, the second chord member E4 is F4, the
following C4 is D4, and the chord has eighth-note durations while the next note
is dotted-quarter duration. The quarter rest is an A4 and the following G4 is
a rest, which also drops that note's fingering 5; bass C3 is D3. All remaining measures match the reference. These
mutations are useful for detecting regressions and unsupported changes but do
not establish that the recognizer makes those mistakes on real images.

For evaluation, compare every event in both staves against the image and the
reference: pitch spelling, onset, duration, rest versus note, chord membership,
and fingering. Count corrected, still-wrong and newly wrong fields separately;
also record missing or extra events, unsupported edits, invalid responses,
elapsed time and cost. A no-change result on the reference is correct; an edit
that changes any reference event is a regression. Structural readability alone
is not a measure of recognition accuracy. Review image-to-reference alignment
and any output manually, including the dense score's system breaks. The current
set is synthetic engraving and needs additional representative source images
before it is a sufficient quality benchmark for release.
