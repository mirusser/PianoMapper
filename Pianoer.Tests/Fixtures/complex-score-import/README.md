# Complex PDF score imports

These are real piano and keyboard scores. The matching `*-audiveris.mxl` files are captured recognition output from Audiveris 5.10.2. They contain recognition mistakes and are used as regression inputs. `bach-minuet-bwv-anh120-300dpi-audiveris.mxl` is an older capture that misses the 3/4; the test of AI corrections needs it. `Mozart_K331_1st-mov-300dpi-triplets-audiveris.mxl` and `Mozart_K331_1st-mov-350dpi-audiveris.mxl` are the two other readings the app makes of Mozart and doesn't keep.

The `*-audiveris.omr` files are the project files that Audiveris wrote next to the readings the app keeps, recorded on December 20, 2026. Those readings have the same notes as the stored archives. Each project file is reduced to what `AudiverisProject` reads: the size of the page, its staves and bars, the recognized symbols and their links. Only Mozart's has the black-and-white picture of the page, because the other PDFs hold their symbols as characters. They fall under the license of their score.

The PDFs can also be imported in the app: under **Scores**, open **Import**, select **AI review for imports**, then choose the file.

| Fixture | Source and license | Features to check |
| --- | --- | --- |
| `bach-minuet-bwv-anh120.pdf` | [Mutopia edition 1612](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=1612), Steven McDougall, public domain | Opening 3/4, two pickups and complementary partial bars, repeats, five trills, dotted and very short notes. Matching LilyPond source included. |
| `chopin-prelude-9.pdf` | [Mutopia edition 2168](https://www.mutopiaproject.org/ftp/ChopinFF/O28/Chop-28-9/Chop-28-9-let.pdf), Knute Snortum, [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). The captured recognition is distributed under the same license. | Double-dotted rhythm, triplets, trills, grace notes, two bass clefs, overlapping voices, hairpins and extensive pedal marks. |
| `pathetique-page-1.pdf` | [Mutopia edition 299](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=299), Chris Sawer, public domain. Page 1 extracted from the [nine-page movement](https://www.mutopiaproject.org/ftp/BeethovenLv/O13/pathetique-1/pathetique-1-a4.pdf). | Beethoven's Grave to Allegro transition, common to cut time at bar 11, changing clefs, dense chords, fast runs, 6-, 7- and 9-note tuplets, dynamics and repeats. |
| `Mozart_K331_1st-mov.pdf` | [Vienna 4x22 Piano Corpus](https://github.com/CPJKU/vienna4x22), Werner Goebl (1999), [DOI 10.21939/4X22](https://doi.org/10.21939/4X22), with updates by CPJKU, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The matching MusicXML is from that corpus. It holds only the theme, with both repeats written out. | Scanned theme and variation in 6/8, grace notes, trills, slurs, overlapping voices and repeats. |

## Recognition accuracy

`PdfRecognitionAccuracyTests` compares the four stored recognitions with what the PDFs print and pins the number of errors, so a change in how the app reads a recognition shows up as a changed number. It needs neither Audiveris nor a network. It also does not run Audiveris: after changing its settings, read the PDFs again with `AudiverisImageScoreConverter` and replace the archives with its raw output.

| Fixture | Wrong pitch | Wrong rhythm | Missing or extra notes and rests | Wrong bars | What the wrong bars are |
| --- | ---: | ---: | ---: | ---: | --- |
| Bach | 0 | 0 | 0 | 0 of 30 | |
| Beethoven | 0 | 0 | 0 | 0 of 19 | |
| Chopin | 0 | 6 | 18 | 0 of 12 | Bars 8 and 10-12 add up but lack notes of the melody, 12 the most |
| Mozart | 10 | 14 | 24 | 1 of 31 | 17. Twelve other bars also hold wrong notes, 20 the most |

These numbers are after `AudiverisRhythmRepair`, which compares a reading with its pages and mends bars that don't add up or have a silent staff. Without the pages they are, in the same order: Bach 0, 0, 0 and 0; Beethoven 70, 9, 52 and 0; Chopin 2, 8, 32 and 1; Mozart 10, 19, 35 and 1. Without any repair they are, in the same order: Bach 0, 0, 0 and 2 wrong bars (13 and 30, two-beat bars that complete a pickup and got three beats); Beethoven 93, 14, 120 and 2 (4 and 10); Chopin 2, 10, 32 and 2 (4 and 10); Mozart 18, 36, 89 and 9 (2, 9, 13, 16, 17, 18, 25, 27 and 28). It takes Mozart's bar 27 from the 350 DPI reading. Bar 17 adds up in the reading with implied triplets, but doesn't line up there, so it stays as read.

The test also pins which bars the app tells the learner to check. Every bar with an error is among them except Mozart's 7 and 14. In bar 7 a dot too many was read. Bar 14 is the one where the reference is wrong. The scan checks also flag bar 23, where two notes are too long and a sharp was missed, and bar 3, whose alternative reading disagrees.

Recorded on December 20, 2026 from the stored archives, the readings the app keeps: 300 DPI for Mozart, 350 for Bach and Beethoven, 350 with implied triplets for Chopin, all with the English language data. One reading at 300 DPI without that data gave, in the same order: Bach 7, 0, 1 and 30 wrong bars; Beethoven 273, 28, 270 and 5; Chopin 14, 85, 300 and 11, with bar 8 lost; Mozart 27, 36, 89 and 9. A note is compared with the printed notes that start on the same beat of the same staff. When a bar's rhythm is misread, its later notes land on other beats, and each counts twice: once missing, once extra. Grace notes, ornaments, ties, fingering and other marks are not compared.

What the PDFs print comes from these sources:

- **Bach:** the LilyPond source.
- **Mozart, bars 1-18 (the theme):** the MusicXML. Its 36 measures are these 18 bars with both repeats played, so they are folded back (measures 1-8 and 17-26). In bar 14 it gives one left-hand E an eighth where the PDF prints a quarter, which counts as one rhythm error, and it leaves out the left-hand rest that ends bar 18, which counts as one extra.
- **Mozart, bars 19-31 (Variation I), Beethoven and Chopin:** the `*.facts.txt` files, transcribed from the PDFs. For Beethoven and Chopin the pitches were also checked against the notehead positions in the PDF files.

## Repeat the evaluation

The fast `ComplexPdfScoreImportTests` exercise the captured Audiveris archives without external services. The Bach regression on the 300 DPI capture also applies reference-verified corrections for the time signature, four partial measures and all five trills.

For fresh recognition and live AI review, export `AiScoreReview__Model`, an OpenRouter key as `OPENROUTER_API_KEY`, and the Audiveris and PDFBox paths. On the repo-local Linux installation provisioned by `make`, the command is:

```bash
export Omr__AudiverisExecutable="$PWD/.tools/audiveris-5.10.2/opt/audiveris/bin/Audiveris"
export TESSDATA_PREFIX="$PWD/.tools/tessdata-4.1.0"
export Omr__JavaExecutable="$PWD/.tools/audiveris-5.10.2/opt/audiveris/lib/runtime/bin/java"
export Omr__PdfRendererClassPath="$PWD/.tools/pdfbox-3.0.8/pdfbox-app-3.0.8.jar:$PWD/.tools/pdfbox-3.0.8/jbig2-imageio-3.0.5.jar"
PIANOMAPPER_LIVE_AI_EVALUATION=1 \
PIANOMAPPER_AI_EVALUATION_OUTPUT="$PWD/test-results/complex-score-import" \
dotnet test Pianoer.Tests/Pianoer.Tests.csproj --filter 'FullyQualifiedName~LiveAiComplexPdfEvaluationTests' --logger 'console;verbosity=detailed'
```

Set `PIANOMAPPER_COMPLEX_PDF_CASE` to one file's stem to run an individual case. Each live review can incur provider charges. The evaluation uses a 180-second review timeout per case and saves the recognized and normalized archives, rendered page images, validated response (when returned), improved archive (when applied) and `result.json`. A reported failure is an evaluation outcome rather than a failure of the evaluation harness.

## Observations from the December 19, 2026 run

This run used single readings at 300 DPI, before the app compared several.

The review model was `openai/gpt-6.1-sol`. The original recognition and review attempts had the following outcomes after the importer changes.

| Fixture | Recognized bars | Observed AI outcome |
| --- | ---: | --- |
| Bach | 30, including partial bars | First review applied eight operations, recovering all five trills. The subsequent review with `measureTiming` applied 12 operations and reported 12 manual fixes. It correctly restored 3/4 and the four partial bars but misplaced one of the five proposed trills on the D preceding the final B trill. |
| Chopin | 11 | Import previously failed on conflicting beam stems from separate voices. The review proposed 45 operations, but the patcher safely rejected an ambiguous slur removal. A further review returned incomplete. |
| Beethoven | 19 | Import previously failed on 128th notes. The score now imports with the 2/2 meter change. The live review timed out. |
| Mozart | 31, all that the page prints | Before the changes, the review timed out. After the changes, it returned incomplete. |

These observations describe individual model calls. Compare the archives and source PDFs before practising; a structurally valid patch can still assign a marking to the wrong note. Numeric tempo changes import and are preserved on export, while practice keeps the opening tempo. The metronome follows the written meter changes.
