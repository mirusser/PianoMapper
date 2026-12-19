# Complex PDF score imports

These are real piano and keyboard scores. The matching `*-audiveris.mxl` files are captured recognition output from Audiveris 5.10.2. They contain recognition mistakes and are used as regression inputs. The PDFs can also be uploaded directly through Load score with Improve with AI selected.

| Fixture | Source and license | Features to check |
| --- | --- | --- |
| `bach-minuet-bwv-anh120.pdf` | [Mutopia edition 1612](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=1612), Steven McDougall, public domain | Opening 3/4, two pickups and complementary partial bars, repeats, five trills, dotted and very short notes. Matching LilyPond source included. |
| `chopin-prelude-9.pdf` | [Mutopia edition 2168](https://www.mutopiaproject.org/ftp/ChopinFF/O28/Chop-28-9/Chop-28-9-let.pdf), Knute Snortum, [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). The captured recognition is distributed under the same license. | Double-dotted rhythm, triplets, trills, grace notes, two bass clefs, overlapping voices, hairpins and extensive pedal marks. |
| `pathetique-page-1.pdf` | [Mutopia edition 299](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=299), Chris Sawer, public domain. Page 1 extracted from the [nine-page movement](https://www.mutopiaproject.org/ftp/BeethovenLv/O13/pathetique-1/pathetique-1-a4.pdf). | Beethoven's Grave to Allegro transition, common to cut time at bar 11, changing clefs, dense chords, fast runs, 6-, 7- and 9-note tuplets, dynamics and repeats. |
| `Mozart_K331_1st-mov.pdf` | [Vienna 4x22 Piano Corpus](https://github.com/CPJKU/vienna4x22), Werner Goebl (1999), [DOI 10.21939/4X22](https://doi.org/10.21939/4X22), with updates by CPJKU, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The matching MusicXML is from that corpus. | Scanned theme and variation in 6/8, grace notes, trills, slurs, overlapping voices and repeats. |

## Repeat the evaluation

The fast `ComplexPdfScoreImportTests` exercise the four captured Audiveris archives without external services. The Bach regression also applies reference-verified corrections for the time signature, four partial measures and all five trills.

For fresh recognition and live AI review, configure the same OpenRouter credentials used by the app and the Audiveris and PDFBox paths. On the repo-local Linux installation provisioned by `make`, the command is:

```bash
export Omr__AudiverisExecutable="$PWD/.tools/audiveris-5.10.2/opt/audiveris/bin/Audiveris"
export Omr__JavaExecutable="$PWD/.tools/audiveris-5.10.2/opt/audiveris/lib/runtime/bin/java"
export Omr__PdfRendererClassPath="$PWD/.tools/pdfbox-3.0.8/pdfbox-app-3.0.8.jar:$PWD/.tools/pdfbox-3.0.8/jbig2-imageio-3.0.5.jar"
PIANOMAPPER_LIVE_AI_EVALUATION=1 \
PIANOMAPPER_AI_EVALUATION_OUTPUT="$PWD/test-results/complex-score-import" \
dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter 'FullyQualifiedName~LiveAiComplexPdfEvaluationTests' --logger 'console;verbosity=detailed'
```

Set `PIANOMAPPER_COMPLEX_PDF_CASE` to one file's stem to run an individual case. Each live review can incur provider charges. The evaluation uses a 180-second review timeout per case and saves the recognized and normalized archives, rendered page images, validated response (when returned), improved archive (when applied) and `result.json`. A reported failure is an evaluation outcome rather than a failure of the evaluation harness.

## Observations from the December 19, 2026 run

The review model was `openai/gpt-6.1-sol`. The original recognition and review attempts had the following outcomes after the importer changes.

| Fixture | Recognized bars | Observed AI outcome |
| --- | ---: | --- |
| Bach | 30, including partial bars | First review applied eight operations, recovering all five trills. The subsequent review with `measureTiming` applied 12 operations and reported 12 manual fixes. It correctly restored 3/4 and the four partial bars but misplaced one of the five proposed trills on the D preceding the final B trill. |
| Chopin | 11 | Import previously failed on conflicting beam stems from separate voices. The review proposed 45 operations, but the patcher safely rejected an ambiguous slur removal. A further review returned incomplete. |
| Beethoven | 19 | Import previously failed on 128th notes. The score now imports with the 2/2 meter change. The live review timed out. |
| Mozart | 31 of 36 reference bars | Before the changes, the review timed out. After the changes, it returned incomplete. The paired MusicXML includes grace notes, which the reader still rejects, so a full event-level error comparison is unavailable. |

These observations describe individual model calls. Compare the archives and source PDFs before practising; a structurally valid patch can still assign a marking to the wrong note. In particular, Bach's opening key signature and associated pitches still need correction. Numeric tempo changes import and are preserved on export, while the practice clock and metronome use the opening settings.
