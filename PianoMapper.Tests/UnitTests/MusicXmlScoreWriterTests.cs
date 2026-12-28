using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// <see cref="MusicXmlScoreWriter"/> is checked against <see cref="MusicXmlScoreReader"/>: a written score must read back
/// as the score it was written from, every field included, and without anything the reader has to warn about.
/// </summary>
public sealed class MusicXmlScoreWriterTests
{
    private static readonly JsonSerializerOptions DescriptionOptions = new() { WriteIndented = true };
    private static readonly TimeSignature FourFour = new(4, new NoteValue(4));
    private static readonly TimeSignature ThreeFour = new(3, new NoteValue(4));
    private static readonly TimeSignature SixEight = new(6, new NoteValue(8));

    [Theory]
    [InlineData("dotted-double-accidental.musicxml")]
    [InlineData("eighth-note-triplet.musicxml")]
    [InlineData("grand-staff-demo.musicxml")]
    [InlineData("musescore-export.musicxml")]
    [InlineData("octave-shift-8va.musicxml")]
    [InlineData("octave-shift-8vb.musicxml")]
    [InlineData("single-staff.musicxml")]
    [InlineData("ai-score-import/clean-audiveris.mxl")]
    [InlineData("ai-score-import/clean-blurred-audiveris.mxl")]
    [InlineData("ai-score-import/clean.musicxml")]
    [InlineData("ai-score-import/dense-audiveris.mxl")]
    [InlineData("ai-score-import/dense-blurred-audiveris.mxl")]
    [InlineData("ai-score-import/dense.musicxml")]
    [InlineData("ai-score-import/multipage.musicxml")]
    [InlineData("ai-score-import/synthetic-errors.musicxml")]
    [InlineData("w3c/accidental-element-multiple.musicxml")]
    [InlineData("w3c/accidentals.musicxml")]
    [InlineData("w3c/barline-multiple-coda.musicxml")]
    [InlineData("w3c/beams-ties.musicxml")]
    [InlineData("w3c/repeats-jumps.musicxml")]
    [InlineData("w3c/tutorial-chopin-prelude.musicxml")]
    [InlineData("w3c/tutorial-chord-symbols.musicxml")]
    [InlineData("w3c/tutorial-hello-world.musicxml")]
    [InlineData("w3c/voice-direction-element.musicxml")]
    public void Write_ImportedFixture_ReadsBackAsTheSameScore(string fixture)
    {
        Score original = new MusicXmlScoreReader().Read(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));

        MusicXmlReadResult result = RoundTrip(original);

        Assert.Equal(Describe(original), Describe(result.Score));
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [MemberData(nameof(FeatureScores))]
    public void Write_ScoreUsingEveryFeature_ReadsBackAsTheSameScore(string name)
    {
        Score original = CreateFeatureScore(name);

        MusicXmlReadResult result = RoundTrip(original);

        Assert.Equal(Describe(original), Describe(result.Score));
        Assert.Empty(result.Warnings);
    }

    public static TheoryData<string> FeatureScores() => new() { nameof(NoteMarks), nameof(DirectionsAndBarlines), nameof(Timing), nameof(GraceNotesAndTremolos) };

    [Fact]
    public void Write_OctaveShiftOnTrebleOverTwoMeasures_StopsOnlyOnTreble()
    {
        Score score = new("Two-staff octave shift", FourFour, new Tempo(100), 0,
            [
                new ScoreMeasure(
                    [
                        Note(NoteLetter.C, 6, new NoteValue(1), 0, 0) with { SoundingOctavesAboveNotated = 1 },
                        Note(NoteLetter.G, 2, new NoteValue(1), 0, 0, Staff.Bass),
                    ], []),
                new ScoreMeasure(
                    [
                        Note(NoteLetter.D, 6, new NoteValue(2), 1, 0) with { SoundingOctavesAboveNotated = 1 },
                        Note(NoteLetter.E, 5, new NoteValue(2), 1, 2),
                        Note(NoteLetter.C, 3, new NoteValue(1), 1, 0, Staff.Bass),
                    ], []),
            ]);

        XElement[] directions = WrittenDocument(score).Descendants("direction")
            .Where(direction => direction.Descendants("octave-shift").Any()).ToArray();

        Assert.Equal(["down", "stop"], directions.Select(direction =>
            (string?)direction.Descendants("octave-shift").Single().Attribute("type")));
        Assert.All(directions, direction => Assert.Equal("1", direction.Element("staff")?.Value));
        Assert.Equal(Describe(score), Describe(RoundTrip(score).Score));
    }

    [Fact]
    public void Write_OctaveShiftEndsBeforeARestInNextMeasure_StopsAfterLastShiftedNote()
    {
        Score score = new("Octave shift ends before barline", FourFour, new Tempo(100), 0,
            [
                new ScoreMeasure(
                    [
                        Note(NoteLetter.C, 6, new NoteValue(1), 0, 0) with { SoundingOctavesAboveNotated = 1 },
                        Note(NoteLetter.G, 2, new NoteValue(1), 0, 0, Staff.Bass),
                    ], []),
                new ScoreMeasure([Note(NoteLetter.E, 5, new NoteValue(2), 1, 2)],
                    [new ScoreRest(new NoteValue(2), 1, 0, Staff.Treble)]),
            ]);

        XElement stop = Assert.Single(WrittenDocument(score).Descendants("octave-shift"),
            shift => (string?)shift.Attribute("type") == "stop").Parent!.Parent!;
        Assert.Equal("1", (string?)stop.Parent!.Attribute("number"));
        Assert.Equal("note", stop.ElementsBeforeSelf().Last().Name.LocalName);
        Assert.Equal("1", stop.ElementsBeforeSelf().Last().Element("staff")?.Value);
        Assert.Equal(Describe(score), Describe(RoundTrip(score).Score));
    }

    [Fact]
    public void Write_OnsetWithRoundingNoise_ReadsBackOnTheIntendedBeat()
    {
        double almostThree = Math.BitDecrement(3.0);
        Score score = SingleMeasure(
            FourFour,
            [Note(NoteLetter.C, 4, new NoteValue(4), 0, 0), Note(NoteLetter.D, 4, new NoteValue(4), 0, almostThree)]);

        Score readBack = RoundTrip(score).Score;

        Assert.Equal([0.0, 3.0], readBack.Measures[0].Notes.Select(note => note.BeatOffset));
    }

    [Fact]
    public void Write_BeamStateWithoutBeamLevels_WritesThePrimaryBeam()
    {
        Score score = SingleMeasure(
            FourFour,
            [
                Note(NoteLetter.C, 5, new NoteValue(8), 0, 0) with { BeamState = BeamState.Begin },
                Note(NoteLetter.D, 5, new NoteValue(8), 0, 0.5) with { BeamState = BeamState.End },
            ]);

        Score readBack = RoundTrip(score).Score;

        Assert.Equal([BeamState.Begin, BeamState.End], readBack.Measures[0].Notes.Select(note => note.BeamState));
        Assert.Equal(
            [new ScoreBeam(1, ScoreBeamKind.Begin), new ScoreBeam(1, ScoreBeamKind.End)],
            readBack.Measures[0].Notes.Select(note => Assert.Single(note.Beams)));
    }

    [Fact]
    public void Write_TieAcrossTheBarline_StopsTheTieOnTheNoteItReaches()
    {
        Score score = new(
            "Tie",
            FourFour,
            new Tempo(100),
            0,
            [
                new ScoreMeasure(
                    [
                        Note(NoteLetter.C, 4, new NoteValue(2), 0, 0),
                        Note(NoteLetter.G, 4, new NoteValue(2), 0, 2) with { TiesToNext = true },
                    ],
                    []),
                new ScoreMeasure([Note(NoteLetter.G, 4, new NoteValue(1), 1, 0)], []),
            ]);

        XElement[] notes = WrittenNotes(score);

        Assert.Equal(
            [[], ["start"], ["stop"]],
            notes.Select(note => note.Elements("tie").Select(tie => (string?)tie.Attribute("type")).ToArray()));
        Assert.Equal(
            [[], ["start"], ["stop"]],
            notes.Select(note => note.Descendants("tied").Select(tied => (string?)tied.Attribute("type")).ToArray()));
    }

    [Fact]
    public void Write_OverlappingNotesOnOneStaff_PutsThemInSeparateVoices()
    {
        Score score = SingleMeasure(
            FourFour,
            [
                Note(NoteLetter.E, 5, new NoteValue(2), 0, 0),
                Note(NoteLetter.F, 5, new NoteValue(2), 0, 2),
                Note(NoteLetter.C, 5, new NoteValue(1), 0, 0),
                Note(NoteLetter.C, 3, new NoteValue(1), 0, 0, Staff.Bass),
            ]);

        XElement[] notes = WrittenNotes(score);

        Assert.Equal(["1", "1", "2", "5"], notes.Select(note => (string?)note.Element("voice")));
    }

    [Fact]
    public void Write_TimeSymbols_ReadBackAsTheSameSigns()
    {
        var score = new Score(
            "Signs",
            FourFour,
            new Tempo(100),
            0,
            [
                new ScoreMeasure([Note(NoteLetter.C, 5, new NoteValue(1), 0, 0)], []),
                new ScoreMeasure([Note(NoteLetter.C, 5, new NoteValue(1), 1, 0)], [], TimeSignature: new TimeSignature(2, new NoteValue(2)))
                {
                    TimeSymbol = ScoreTimeSymbol.Cut,
                },
                new ScoreMeasure([Note(NoteLetter.C, 5, new NoteValue(1), 2, 0)], [], TimeSignature: FourFour),
            ])
        {
            TimeSymbol = ScoreTimeSymbol.Common,
        };

        Score read = RoundTrip(score).Score;

        Assert.Equal(Describe(score), Describe(read));
        Assert.Equal(
            ["common", "cut", null],
            WrittenDocument(score).Descendants("time").Select(time => time.Attribute("symbol")?.Value));
    }

    [Fact]
    public void Write_Score_IsACompressedMusicXmlArchiveNamingItsTitle()
    {
        Score score = SingleMeasure(FourFour, [Note(NoteLetter.C, 4, new NoteValue(1), 0, 0)]);

        using var archive = new ZipArchive(new MemoryStream(new MusicXmlScoreWriter().Write(score)), ZipArchiveMode.Read);
        ZipArchiveEntry first = archive.Entries[0];
        using var mimeType = new StreamReader(first.Open(), Encoding.ASCII);

        Assert.Equal("mimetype", first.FullName);
        Assert.Equal("application/vnd.recordare.musicxml", mimeType.ReadToEnd());
        Assert.Equal("Single", WrittenDocument(score).Root?.Element("work")?.Element("work-title")?.Value);
    }

    private static MusicXmlReadResult RoundTrip(Score score)
    {
        using var stream = new MemoryStream(new MusicXmlScoreWriter().Write(score));
        return new MusicXmlScoreReader().ReadWithWarnings(stream, score.Title + ".mxl");
    }

    private static string Describe(Score score) => JsonSerializer.Serialize(score, DescriptionOptions);

    private static XDocument WrittenDocument(Score score)
    {
        using var archive = new ZipArchive(new MemoryStream(new MusicXmlScoreWriter().Write(score)), ZipArchiveMode.Read);
        string scorePath = XDocument.Load(archive.GetEntry("META-INF/container.xml")!.Open())
            .Descendants("rootfile")
            .Single()
            .Attribute("full-path")!
            .Value;
        return XDocument.Load(archive.GetEntry(scorePath)!.Open());
    }

    private static XElement[] WrittenNotes(Score score) => WrittenDocument(score).Descendants("note").ToArray();

    private static ScoreNote Note(
        NoteLetter letter, int octave, NoteValue value, int measure, double beat, Staff staff = Staff.Treble, int alter = 0) =>
        new(new Pitch(letter, alter, octave), value, measure, beat, staff);

    private static Score SingleMeasure(TimeSignature meter, IReadOnlyList<ScoreNote> notes) =>
        new("Single", meter, new Tempo(100), 0, [new ScoreMeasure(notes, [])]);

    private static Score CreateFeatureScore(string name) => name switch
    {
        nameof(NoteMarks) => NoteMarks(),
        nameof(DirectionsAndBarlines) => DirectionsAndBarlines(),
        nameof(Timing) => Timing(),
        nameof(GraceNotesAndTremolos) => GraceNotesAndTremolos(),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    // Every mark a note can carry, chords with arpeggios, a tie into the next measure and a whole-measure rest, in a numbered work.
    private static Score NoteMarks()
    {
        var quarter = new NoteValue(4);
        var half = new NoteValue(2);
        return new Score(
            "Note marks",
            FourFour,
            new Tempo(96),
            2,
            [
                new ScoreMeasure(
                    [
                        Note(NoteLetter.C, 5, quarter, 0, 0) with
                        {
                            Fingering = new ScoreFingering(1, ScoreFingeringPlacement.Above),
                            Articulation = ScoreArticulation.Staccato | ScoreArticulation.Accent,
                            Slur = new ScoreSlur(true, 1),
                            StemDirection = ScoreStemDirection.Up,
                            StemEndYInTenths = 15.5,
                        },
                        Note(NoteLetter.D, 5, quarter, 0, 1) with
                        {
                            Ornament = ScoreOrnament.TrillMark | ScoreOrnament.Mordent,
                            Fermata = ScoreFermata.Inverted,
                            Slur = new ScoreSlur(false, 1, new ScoreSlur(true, 2)),
                            Articulation = ScoreArticulation.Tenuto | ScoreArticulation.Staccatissimo |
                                ScoreArticulation.StrongAccent | ScoreArticulation.BreathMark | ScoreArticulation.Caesura,
                        },
                        Note(NoteLetter.E, 5, quarter, 0, 2) with
                        {
                            Glissando = new ScoreGlissando(true, 1, ScoreGlissandoKind.Glissando),
                            Accidental = ScoreAccidental.Natural,
                            AccidentalMark = ScoreAccidental.Sharp,
                            Ornament = ScoreOrnament.Turn | ScoreOrnament.InvertedTurn | ScoreOrnament.InvertedMordent |
                                ScoreOrnament.Shake,
                            StemDirection = ScoreStemDirection.Down,
                        },
                        Note(NoteLetter.F, 5, quarter, 0, 3, alter: 1) with
                        {
                            Glissando = new ScoreGlissando(false, 1, ScoreGlissandoKind.Glissando),
                            Slur = new ScoreSlur(false, 2),
                            Accidental = ScoreAccidental.Sharp,
                            Fermata = ScoreFermata.Upright,
                            TiesToNext = true,
                        },
                        Note(NoteLetter.C, 3, half, 0, 0, Staff.Bass) with { Arpeggio = ScoreArpeggio.Arpeggiate },
                        Note(NoteLetter.E, 3, half, 0, 0, Staff.Bass) with
                        {
                            IsChordContinuation = true,
                            Arpeggio = ScoreArpeggio.Arpeggiate,
                        },
                        Note(NoteLetter.G, 3, half, 0, 0, Staff.Bass) with { IsChordContinuation = true },
                        Note(NoteLetter.D, 3, half, 0, 2, Staff.Bass, alter: -2) with
                        {
                            Arpeggio = ScoreArpeggio.NonArpeggiate,
                            Accidental = ScoreAccidental.DoubleFlat,
                            Glissando = new ScoreGlissando(true, 2, ScoreGlissandoKind.Slide),
                        },
                    ],
                    []),
                new ScoreMeasure(
                    [
                        Note(NoteLetter.F, 5, new NoteValue(1), 1, 0, alter: 1) with
                        {
                            Fingering = new ScoreFingering(5, ScoreFingeringPlacement.Below),
                        },
                        Note(NoteLetter.G, 2, new NoteValue(1), 1, 0, Staff.Bass, alter: 2) with
                        {
                            Glissando = new ScoreGlissando(false, 2, ScoreGlissandoKind.Slide),
                            Accidental = ScoreAccidental.DoubleSharp,
                            Fingering = new ScoreFingering(3),
                        },
                    ],
                    []),
                new ScoreMeasure(
                    [Note(NoteLetter.A, 4, new NoteValue(1), 2, 0) with { Accidental = ScoreAccidental.SharpSharp }],
                    [new ScoreRest(new NoteValue(1), 2, 0, Staff.Bass, IsMeasureRest: true)]),
            ])
        {
            WorkNumber = "Op. 100 No. 2",
        };
    }

    // A pickup, a key change, every barline mark and every kind of direction, including tempo marks and chord symbols.
    private static Score DirectionsAndBarlines()
    {
        var quarter = new NoteValue(4);
        var dottedHalf = new NoteValue(2, 1);
        return new Score(
            "Directions",
            ThreeFour,
            new Tempo(96),
            0,
            [
                new ScoreMeasure(
                    [Note(NoteLetter.G, 4, quarter, 0, 0)],
                    [],
                    Directions:
                    [
                        new ScoreDirection(ScoreDirectionKind.Metronome, 0, Staff.Treble, "\U0001D158\U0001D165 = 96"),
                        new ScoreDirection(ScoreDirectionKind.Dynamics, 0, Staff.Treble, "mf", IsBelow: true),
                        new ScoreDirection(ScoreDirectionKind.Words, 0, Staff.Treble, "dolce"),
                    ],
                    LengthInBeats: 1),
                new ScoreMeasure(
                    [
                        Note(NoteLetter.A, 4, dottedHalf, 1, 0, alter: -1),
                        Note(NoteLetter.F, 3, quarter, 1, 1, Staff.Bass),
                        Note(NoteLetter.C, 3, quarter, 1, 2, Staff.Bass),
                    ],
                    [new ScoreRest(quarter, 1, 0, Staff.Bass)],
                    KeyFifths: -1,
                    LeftBarline: new ScoreBarline(
                        Repeat: ScoreRepeatDirection.Forward,
                        Ending: new ScoreEnding("1, 2", ScoreEndingType.Start),
                        Mark: ScoreBarlineMark.Segno,
                        MarkCount: 2),
                    RightBarline: new ScoreBarline(
                        ScoreBarlineStyle.Final,
                        ScoreRepeatDirection.Backward,
                        RepeatTimes: 3,
                        Ending: new ScoreEnding("1, 2", ScoreEndingType.Stop),
                        Fermata: ScoreFermata.Upright),
                    Directions:
                    [
                        new ScoreDirection(ScoreDirectionKind.CrescendoStart, 0, Staff.Bass, IsBelow: true),
                        new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass, IsBelow: true),
                        new ScoreDirection(ScoreDirectionKind.ChordSymbol, 0, Staff.Treble, "F♯m7♭5/C♯"),
                        new ScoreDirection(ScoreDirectionKind.Rehearsal, 0, Staff.Treble, "A"),
                        new ScoreDirection(ScoreDirectionKind.ChordSymbol, 1, Staff.Treble, "N.C."),
                        new ScoreDirection(ScoreDirectionKind.DiminuendoStart, 1, Staff.Treble, IsBelow: true, Number: 2),
                        new ScoreDirection(ScoreDirectionKind.WedgeStop, 2, Staff.Bass, IsBelow: true),
                        new ScoreDirection(ScoreDirectionKind.WedgeStop, 2, Staff.Treble, IsBelow: true, Number: 2),
                        new ScoreDirection(ScoreDirectionKind.ChordSymbol, 2, Staff.Bass, "B\U0001D12B6/9"),
                        new ScoreDirection(ScoreDirectionKind.PedalChange, 2, Staff.Bass, IsBelow: true),
                        new ScoreDirection(ScoreDirectionKind.PedalStop, 2.5, Staff.Bass, IsBelow: true),
                        new ScoreDirection(ScoreDirectionKind.Dynamics, 2.5, Staff.Treble, "subito p", IsBelow: false),
                    ]),
                new ScoreMeasure(
                    [Note(NoteLetter.B, 4, dottedHalf, 2, 0, alter: -1)],
                    [],
                    LeftBarline: new ScoreBarline(Ending: new ScoreEnding("3", ScoreEndingType.Start)),
                    RightBarline: new ScoreBarline(
                        ScoreBarlineStyle.Double,
                        Ending: new ScoreEnding("3", ScoreEndingType.Discontinue),
                        Mark: ScoreBarlineMark.Coda),
                    Directions:
                    [
                        new ScoreDirection(ScoreDirectionKind.Segno, 0, Staff.Treble),
                        new ScoreDirection(ScoreDirectionKind.Coda, 2, Staff.Treble, IsBelow: true),
                        new ScoreDirection(ScoreDirectionKind.Metronome, 0, Staff.Treble, "\U0001D158\U0001D165\U0001D16E. = 66"),
                        new ScoreDirection(ScoreDirectionKind.Metronome, 0, Staff.Treble, "\U0001D157\U0001D165 = \U0001D158\U0001D165"),
                        new ScoreDirection(ScoreDirectionKind.ChordSymbol, 0, Staff.Treble, "C"),
                        new ScoreDirection(ScoreDirectionKind.PlaybackSegno, 0, Staff.Treble, "s1"),
                        new ScoreDirection(ScoreDirectionKind.PlaybackCoda, 2, Staff.Treble, "c1"),
                        new ScoreDirection(ScoreDirectionKind.PlaybackFine, 2, Staff.Treble),
                        new ScoreDirection(ScoreDirectionKind.PlaybackToCoda, 3, Staff.Treble, "c1"),
                        new ScoreDirection(ScoreDirectionKind.PlaybackDalSegno, 3, Staff.Treble, "s1"),
                        new ScoreDirection(ScoreDirectionKind.PlaybackDaCapo, 3, Staff.Treble),
                    ]),
                new ScoreMeasure(
                    [Note(NoteLetter.C, 5, dottedHalf, 3, 0)],
                    [],
                    LeftBarline: new ScoreBarline(),
                    RightBarline: new ScoreBarline(ScoreBarlineStyle.Final)),
            ]);
    }

    // Grace notes of every kind: slashed, beamed, in a chord, of a second voice, under an octave line and before the barline.
    private static Score GraceNotesAndTremolos()
    {
        var quarter = new NoteValue(4);
        var half = new NoteValue(2);
        ScoreGraceNote Grace(NoteLetter letter, int octave, double beat, Staff staff = Staff.Treble) =>
            new(new Pitch(letter, 0, octave), new NoteValue(16), beat, staff);
        ScoreBeam[] Beam(ScoreBeamKind kind) => [new ScoreBeam(1, kind), new ScoreBeam(2, kind)];
        return new Score(
            "Grace notes and tremolos",
            FourFour,
            new Tempo(96),
            0,
            [
                new ScoreMeasure(
                    [
                        Note(NoteLetter.C, 5, quarter, 0, 0) with { Tremolo = new ScoreTremolo(2, ScoreTremoloKind.Single), Voice = "1" },
                        Note(NoteLetter.G, 5, quarter, 0, 1) with { Slur = new ScoreSlur(false, 1), Voice = "1" },
                        Note(NoteLetter.B, 5, quarter, 0, 1) with { IsChordContinuation = true, Voice = "1" },
                        Note(NoteLetter.C, 6, half, 0, 2) with { Voice = "1", SoundingOctavesAboveNotated = 1 },
                        Note(NoteLetter.E, 4, new NoteValue(1), 0, 0) with { Voice = "2" },
                        Note(NoteLetter.C, 3, new NoteValue(2, 0, 2, 1), 0, 0, Staff.Bass) with
                        {
                            Tremolo = new ScoreTremolo(3, ScoreTremoloKind.Start),
                        },
                        Note(NoteLetter.G, 3, new NoteValue(2, 0, 2, 1), 0, 1, Staff.Bass) with
                        {
                            Tremolo = new ScoreTremolo(3, ScoreTremoloKind.Stop),
                        },
                    ],
                    [new ScoreRest(half, 0, 2, Staff.Bass)])
                {
                    GraceNotes =
                    [
                        Grace(NoteLetter.D, 5, 0) with
                        {
                            Voice = "1",
                            HasSlash = true,
                            Accidental = ScoreAccidental.Natural,
                            StemDirection = ScoreStemDirection.Up,
                        },
                        Grace(NoteLetter.D, 5, 1) with { Voice = "1", Beams = Beam(ScoreBeamKind.Begin), Slur = new ScoreSlur(true, 1) },
                        Grace(NoteLetter.F, 5, 1) with { Voice = "1", IsChordContinuation = true },
                        Grace(NoteLetter.E, 5, 1) with { Voice = "1", Beams = Beam(ScoreBeamKind.End) },
                        Grace(NoteLetter.B, 5, 2) with { Voice = "1", SoundingOctavesAboveNotated = 1 },
                        Grace(NoteLetter.F, 4, 0) with { Voice = "2", StemDirection = ScoreStemDirection.Down },
                        Grace(NoteLetter.B, 2, 2, Staff.Bass),
                        Grace(NoteLetter.A, 2, 4, Staff.Bass),
                    ],
                },
                new ScoreMeasure([Note(NoteLetter.C, 5, new NoteValue(1), 1, 0)], []),
            ]);
    }

    // A compound meter with triplets, dots, beams with hooks, two voices on one staff, rests and octave shifts.
    private static Score Timing()
    {
        var triplet = new NoteValue(8, 0, 3, 2);
        var dottedQuarter = new NoteValue(4, 1);
        var eighth = new NoteValue(8);
        ScoreBeam[] Beam(params (int Number, ScoreBeamKind Kind)[] beams) =>
            beams.Select(beam => new ScoreBeam(beam.Number, beam.Kind)).ToArray();
        return new Score(
            "Timing",
            SixEight,
            new Tempo(180),
            1,
            [
                new ScoreMeasure(
                    [
                        Note(NoteLetter.G, 5, triplet, 0, 0) with
                        {
                            Voice = "1",
                            BeamState = BeamState.Begin,
                            Beams = Beam((1, ScoreBeamKind.Begin)),
                            StemDirection = ScoreStemDirection.Up,
                        },
                        Note(NoteLetter.A, 5, triplet, 0, 2.0 / 3) with
                        {
                            Voice = "1",
                            BeamState = BeamState.Continue,
                            Beams = Beam((1, ScoreBeamKind.Continue)),
                            StemDirection = ScoreStemDirection.Up,
                        },
                        Note(NoteLetter.B, 5, triplet, 0, 4.0 / 3) with
                        {
                            Voice = "1",
                            BeamState = BeamState.End,
                            Beams = Beam((1, ScoreBeamKind.End)),
                            StemDirection = ScoreStemDirection.Up,
                        },
                        Note(NoteLetter.C, 6, dottedQuarter, 0, 2) with { Voice = "1" },
                        Note(NoteLetter.D, 6, eighth, 0, 5) with { Voice = "1" },
                        Note(NoteLetter.C, 5, new NoteValue(2, 1), 0, 0) with { StemDirection = ScoreStemDirection.Down, Voice = "2" },
                        Note(NoteLetter.G, 2, new NoteValue(8, 1), 0, 0, Staff.Bass) with
                        {
                            BeamState = BeamState.Begin,
                            Beams = Beam((1, ScoreBeamKind.Begin)),
                        },
                        Note(NoteLetter.B, 2, new NoteValue(16), 0, 1.5, Staff.Bass) with
                        {
                            BeamState = BeamState.End,
                            Beams = Beam((1, ScoreBeamKind.End), (2, ScoreBeamKind.BackwardHook)),
                        },
                        Note(NoteLetter.D, 3, new NoteValue(16), 0, 5, Staff.Bass) with
                        {
                            Beams = Beam((1, ScoreBeamKind.ForwardHook)),
                        },
                    ],
                    [
                        new ScoreRest(new NoteValue(4), 0, 2, Staff.Bass),
                        new ScoreRest(eighth, 0, 4, Staff.Bass),
                        new ScoreRest(new NoteValue(16), 0, 5.5, Staff.Bass),
                    ]),
                new ScoreMeasure(
                    [
                        Note(NoteLetter.C, 7, new NoteValue(2, 1), 1, 0) with { SoundingOctavesAboveNotated = 1 },
                        Note(NoteLetter.C, 1, new NoteValue(2, 1), 1, 0, Staff.Bass) with { SoundingOctavesAboveNotated = -1 },
                    ],
                    []),
                new ScoreMeasure(
                    [
                        Note(NoteLetter.E, 6, dottedQuarter, 2, 0) with { SoundingOctavesAboveNotated = 2 },
                        Note(NoteLetter.E, 5, dottedQuarter, 2, 3),
                    ],
                    [new ScoreRest(new NoteValue(2, 1), 2, 0, Staff.Bass, IsMeasureRest: true)]),
            ]);
    }
}
