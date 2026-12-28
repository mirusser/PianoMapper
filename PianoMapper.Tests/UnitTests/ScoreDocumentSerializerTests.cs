using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreDocumentSerializerTests
{
    [Fact]
    public void SerializeDeserialize_AllSupportedFields_PreservesScore()
    {
        var expected = new Score(
            "Round trip",
            new TimeSignature(6, new NoteValue(8)),
            new Tempo(92.5),
            -3,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(
                            new Pitch(NoteLetter.C, 1, 4),
                            new NoteValue(8, 1),
                            0,
                            0.5,
                            Staff.Treble,
                            TiesToNext: true,
                            IsChordContinuation: true,
                            BeamState: BeamState.Begin,
                            StemDirection: ScoreStemDirection.Up,
                            Fingering: new ScoreFingering(3, ScoreFingeringPlacement.Above),
                            Accidental: ScoreAccidental.Sharp,
                            Fermata: ScoreFermata.Upright,
                            Articulation: ScoreArticulation.Staccato,
                            Ornament: ScoreOrnament.TrillMark,
                            AccidentalMark: ScoreAccidental.Flat,
                            Slur: new ScoreSlur(IsStart: true, Number: 2),
                            Arpeggio: ScoreArpeggio.Arpeggiate,
                            Glissando: new ScoreGlissando(IsStart: false, Number: 3, ScoreGlissandoKind.Slide),
                            SoundingOctavesAboveNotated: 1)
                        {
                            Beams =
                            [
                                new ScoreBeam(1, ScoreBeamKind.Begin),
                                new ScoreBeam(2, ScoreBeamKind.ForwardHook),
                            ],
                            StemEndYInTenths = 18.5,
                            Voice = "2",
                        },
                        new ScoreNote(
                            new Pitch(NoteLetter.B, -1, 2),
                            new NoteValue(16),
                            0,
                            1.25,
                            Staff.Bass,
                            BeamState: BeamState.End),
                        new ScoreNote(
                            new Pitch(NoteLetter.D, 0, 4),
                            new NoteValue(8, tupletActualNotes: 3, tupletNormalNotes: 2),
                            0,
                            2.0,
                            Staff.Treble),
                    ],
                    [new ScoreRest(new NoteValue(4, 1), 0, 2.0, Staff.Bass) { Voice = "5" }],
                    LengthInBeats: 1.5),
                new ScoreMeasure([], [], Directions: [new ScoreDirection(ScoreDirectionKind.Metronome, 0, Staff.Treble, "♩ = 90", QuarterNotesPerMinute: 90)],
                    TimeSignature: new TimeSignature(3, new NoteValue(4))),
            ])
        {
            KeepsWrittenStaves = true,
        };

        string json = ScoreDocumentSerializer.Serialize(expected);
        Score actual = ScoreDocumentSerializer.Deserialize(
            expected.Title,
            json,
            ScoreDocumentSerializer.CurrentVersion);

        Assert.Equal(expected.Title, actual.Title);
        Assert.Equal(expected.TimeSignature, actual.TimeSignature);
        Assert.Equal(expected.Tempo, actual.Tempo);
        Assert.Equal(expected.KeyFifths, actual.KeyFifths);
        Assert.True(actual.KeepsWrittenStaves);
        Assert.Equal(expected.Measures[0].Notes, actual.Measures[0].Notes);
        Assert.Equal(expected.Measures[0].Rests, actual.Measures[0].Rests);
        Assert.Equal(1.5, actual.Measures[0].LengthInBeats);
        Assert.Equal(1, actual.Measures[0].Notes[0].SoundingOctavesAboveNotated);
        Assert.Equal(expected.Measures[0].Notes[0].Beams, actual.Measures[0].Notes[0].Beams);
        Assert.Equal(18.5, actual.Measures[0].Notes[0].StemEndYInTenths);
        Assert.Equal(expected.Measures[1].TimeSignature, actual.Measures[1].TimeSignature);
        Assert.Equal(expected.Measures[1].Directions, actual.Measures[1].Directions);
        Assert.DoesNotContain("midiNumber", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("frequency", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deserialize_VersionOneWithoutNotationFields_DefaultsToAbsent()
    {
        const string json = """
            {
              "timeSignatureNumerator": 4,
              "beatNoteValue": { "denominator": 4, "dots": 0 },
              "tempoBeatsPerMinute": 120,
              "keyFifths": 0,
              "measures": [
                {
                  "notes": [
                    {
                      "pitch": { "letter": "c", "alter": 0, "octave": 4 },
                      "noteValue": { "denominator": 4, "dots": 0 },
                      "measureIndex": 0,
                      "beatOffset": 0,
                      "staff": "treble",
                      "tiesToNext": false,
                      "beamState": "none",
                      "stemDirection": null,
                      "fingering": null
                    }
                  ],
                  "rests": []
                }
              ]
            }
            """;

        Score score = ScoreDocumentSerializer.Deserialize(
            "Version one",
            json,
            ScoreDocumentSerializer.CurrentVersion);

        Assert.False(score.KeepsWrittenStaves);
        var note = Assert.Single(Assert.Single(score.Measures).Notes);
        Assert.Null(note.Accidental);
        Assert.Null(note.Fermata);
        Assert.False(note.IsChordContinuation);
        Assert.Equal(1, note.NoteValue.TupletActualNotes);
        Assert.Equal(1, note.NoteValue.TupletNormalNotes);
        Assert.Null(note.Articulation);
        Assert.Null(note.Ornament);
        Assert.Null(note.AccidentalMark);
        Assert.Null(note.Slur);
        Assert.Null(note.Arpeggio);
        Assert.Null(note.Glissando);
        Assert.Equal(0, note.SoundingOctavesAboveNotated);
        Assert.Empty(note.Beams);
        Assert.Null(note.StemEndYInTenths);
        Assert.Null(Assert.Single(score.Measures).LengthInBeats);
    }

    [Fact]
    public void Deserialize_UnknownDocumentVersion_Throws()
    {
        var exception = Assert.Throws<NotSupportedException>(() =>
            ScoreDocumentSerializer.Deserialize("Title", "{}", ScoreDocumentSerializer.CurrentVersion + 1));

        Assert.Contains("document version", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SerializeDeserialize_SeveralMarksOnOneNote_PreservesThemAndNoteEquality()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Articulation: ScoreArticulation.Staccato | ScoreArticulation.Accent,
            Ornament: ScoreOrnament.TrillMark | ScoreOrnament.Mordent,
            Slur: new ScoreSlur(false, 1, new ScoreSlur(true, 1, new ScoreSlur(true, 2))));
        var expected = new Score(
            "Marks",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(100),
            0,
            [new ScoreMeasure([note], [])]);

        Score actual = ScoreDocumentSerializer.Deserialize(
            expected.Title,
            ScoreDocumentSerializer.Serialize(expected),
            ScoreDocumentSerializer.CurrentVersion);

        Assert.Equal(note, Assert.Single(Assert.Single(actual.Measures).Notes));
    }

    [Fact]
    public void Deserialize_VersionOneDocumentWithSingleMarkNames_ReadsThemAsFlagsAndChains()
    {
        const string json = """
            {
              "timeSignatureNumerator": 4,
              "beatNoteValue": { "denominator": 4, "dots": 0 },
              "tempoBeatsPerMinute": 120,
              "keyFifths": 0,
              "measures": [
                {
                  "notes": [
                    {
                      "pitch": { "letter": "c", "alter": 0, "octave": 4 },
                      "noteValue": { "denominator": 4, "dots": 0 },
                      "measureIndex": 0,
                      "beatOffset": 0,
                      "staff": "treble",
                      "tiesToNext": false,
                      "beamState": "none",
                      "articulation": "staccatissimo",
                      "ornament": "trillMark",
                      "slur": { "isStart": true, "number": 1 }
                    }
                  ],
                  "rests": []
                }
              ]
            }
            """;

        Score score = ScoreDocumentSerializer.Deserialize(
            "Old marks",
            json,
            ScoreDocumentSerializer.CurrentVersion);

        var note = Assert.Single(Assert.Single(score.Measures).Notes);
        Assert.Equal(ScoreArticulation.Staccatissimo, note.Articulation);
        Assert.Equal(ScoreOrnament.TrillMark, note.Ornament);
        Assert.Equal(new ScoreSlur(true, 1), note.Slur);
    }

    [Fact]
    public void SerializeDeserialize_MeasureRest_PreservesTheFlagAndOlderRestsDefaultToFalse()
    {
        var expected = new Score(
            "Rests",
            new TimeSignature(3, new NoteValue(4)),
            new Tempo(100),
            0,
            [new ScoreMeasure([], [new ScoreRest(new NoteValue(2, 1), 0, 0, Staff.Treble, IsMeasureRest: true)])]);

        string json = ScoreDocumentSerializer.Serialize(expected);
        Score actual = ScoreDocumentSerializer.Deserialize("Rests", json, ScoreDocumentSerializer.CurrentVersion);
        Score older = ScoreDocumentSerializer.Deserialize(
            "Older rests",
            json.Replace(",\"isMeasureRest\":true", string.Empty, StringComparison.Ordinal),
            ScoreDocumentSerializer.CurrentVersion);

        Assert.Equal(expected.Measures[0].Rests, actual.Measures[0].Rests);
        Assert.False(Assert.Single(Assert.Single(older.Measures).Rests).IsMeasureRest);
    }

    [Fact]
    public void SerializeDeserialize_WorkNumber_PreservesItAndOlderScoresHaveNone()
    {
        var expected = new Score("Arabesque", new TimeSignature(2, new NoteValue(4)), new Tempo(100), 0, [new ScoreMeasure([], [])])
        {
            WorkNumber = "Op. 100 No. 2",
        };

        string json = ScoreDocumentSerializer.Serialize(expected);
        Score actual = ScoreDocumentSerializer.Deserialize("Arabesque", json, ScoreDocumentSerializer.CurrentVersion);
        Score older = ScoreDocumentSerializer.Deserialize(
            "Arabesque",
            json.Replace(",\"workNumber\":\"Op. 100 No. 2\"", string.Empty, StringComparison.Ordinal),
            ScoreDocumentSerializer.CurrentVersion);

        Assert.Equal("Op. 100 No. 2", actual.WorkNumber);
        Assert.Null(older.WorkNumber);
    }

    [Fact]
    public void SerializeDeserialize_TimeSymbols_PreservesThemAndOlderScoresHaveNone()
    {
        var expected = new Score(
            "Signs",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(100),
            0,
            [
                new ScoreMeasure([], []),
                new ScoreMeasure([], [], TimeSignature: new TimeSignature(2, new NoteValue(2))) { TimeSymbol = ScoreTimeSymbol.Cut },
            ])
        {
            TimeSymbol = ScoreTimeSymbol.Common,
        };

        string json = ScoreDocumentSerializer.Serialize(expected);
        Score actual = ScoreDocumentSerializer.Deserialize("Signs", json, ScoreDocumentSerializer.CurrentVersion);
        Score older = ScoreDocumentSerializer.Deserialize(
            "Signs", json.Replace("\"timeSymbol\"", "\"unrelated\"", StringComparison.Ordinal), ScoreDocumentSerializer.CurrentVersion);

        Assert.Equal(ScoreTimeSymbol.Common, actual.TimeSymbol);
        Assert.Equal([null, ScoreTimeSymbol.Cut], actual.Measures.Select(measure => measure.TimeSymbol));
        Assert.Null(older.TimeSymbol);
        Assert.All(older.Measures, measure => Assert.Null(measure.TimeSymbol));
    }

    [Fact]
    public void SerializeDeserialize_GraceNotesAndTremolos_PreservesThemAndOlderScoresHaveNone()
    {
        var grace = new ScoreGraceNote(
            new Pitch(NoteLetter.F, 1, 5),
            new NoteValue(16),
            1.5,
            Staff.Treble,
            HasSlash: true,
            IsChordContinuation: true,
            ScoreStemDirection.Down,
            ScoreAccidental.Sharp,
            new ScoreSlur(true, 2),
            SoundingOctavesAboveNotated: 1)
        {
            Beams = [new ScoreBeam(1, ScoreBeamKind.Begin), new ScoreBeam(2, ScoreBeamKind.ForwardHook)],
            Voice = "2",
        };
        var note = new ScoreNote(new Pitch(NoteLetter.G, 0, 5), new NoteValue(4), 0, 1.5, Staff.Treble)
        {
            Tremolo = new ScoreTremolo(3, ScoreTremoloKind.Start),
        };
        var expected = new Score(
            "Small notes", new TimeSignature(4, new NoteValue(4)), new Tempo(100), 0, [new ScoreMeasure([note], []) { GraceNotes = [grace] }]);

        string json = ScoreDocumentSerializer.Serialize(expected);
        ScoreMeasure actual = Assert.Single(ScoreDocumentSerializer.Deserialize(
            "Small notes", json, ScoreDocumentSerializer.CurrentVersion).Measures);
        ScoreMeasure older = Assert.Single(ScoreDocumentSerializer.Deserialize(
            "Small notes",
            json.Replace("\"graceNotes\"", "\"unrelated\"", StringComparison.Ordinal)
                .Replace("\"tremolo\"", "\"unknown\"", StringComparison.Ordinal),
            ScoreDocumentSerializer.CurrentVersion).Measures);

        Assert.Equal(note, Assert.Single(actual.Notes));
        ScoreGraceNote actualGrace = Assert.Single(actual.GraceNotes);
        Assert.Equal(grace.Beams, actualGrace.Beams);
        Assert.Equal(grace, actualGrace with { Beams = grace.Beams });
        Assert.Null(Assert.Single(older.Notes).Tremolo);
        Assert.Empty(older.GraceNotes);
    }

    [Fact]
    public void SerializeDeserialize_MeasureKeyChange_PreservesItAndOlderMeasuresHaveNone()
    {
        var expected = new Score(
            "Keys",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(100),
            1,
            [new ScoreMeasure([], []), new ScoreMeasure([], [], KeyFifths: -3)]);

        string json = ScoreDocumentSerializer.Serialize(expected);
        Score actual = ScoreDocumentSerializer.Deserialize("Keys", json, ScoreDocumentSerializer.CurrentVersion);
        Score older = ScoreDocumentSerializer.Deserialize(
            "Older keys",
            json.Replace("\"keyFifths\":-3", "\"unrelated\":0", StringComparison.Ordinal),
            ScoreDocumentSerializer.CurrentVersion);

        Assert.Equal([null, -3], actual.Measures.Select(measure => measure.KeyFifths));
        Assert.All(older.Measures, measure => Assert.Null(measure.KeyFifths));
    }

    [Fact]
    public void SerializeDeserialize_MeasureBarlines_PreserveRepeatsEndingsAndMarks()
    {
        var left = new ScoreBarline(Repeat: ScoreRepeatDirection.Forward, Ending: new ScoreEnding("1, 2", ScoreEndingType.Start));
        var right = new ScoreBarline(
            ScoreBarlineStyle.Final,
            ScoreRepeatDirection.Backward,
            3,
            new ScoreEnding("1, 2", ScoreEndingType.Stop),
            ScoreFermata.Inverted,
            ScoreBarlineMark.Coda,
            2);
        var expected = new Score(
            "Barlines",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(100),
            0,
            [new ScoreMeasure([], [], LeftBarline: left, RightBarline: right), new ScoreMeasure([], [])]);

        string json = ScoreDocumentSerializer.Serialize(expected);
        Score actual = ScoreDocumentSerializer.Deserialize("Barlines", json, ScoreDocumentSerializer.CurrentVersion);

        Assert.Equal(left, actual.Measures[0].LeftBarline);
        Assert.Equal(right, actual.Measures[0].RightBarline);
        Assert.Null(actual.Measures[1].LeftBarline);
        Assert.Null(actual.Measures[1].RightBarline);
    }

    [Fact]
    public void SerializeDeserialize_MeasureDirections_PreserveEveryField()
    {
        ScoreDirection[] directions =
        [
            new(ScoreDirectionKind.Dynamics, 1.5, Staff.Bass, "mf", IsBelow: true),
            new(ScoreDirectionKind.CrescendoStart, 0, Staff.Treble, IsBelow: true, Number: 2),
            new(ScoreDirectionKind.ChordSymbol, 2, Staff.Treble, "Cmaj7/E"),
            new(ScoreDirectionKind.Words, 4, Staff.Treble, "D.S. al Fine"),
            new(ScoreDirectionKind.PlaybackDalSegno, 4, Staff.Treble, "s1"),
        ];
        var expected = new Score(
            "Directions",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(100),
            0,
            [new ScoreMeasure([], [], Directions: directions), new ScoreMeasure([], [])]);

        string json = ScoreDocumentSerializer.Serialize(expected);
        Score actual = ScoreDocumentSerializer.Deserialize("Directions", json, ScoreDocumentSerializer.CurrentVersion);

        Assert.Equal(directions, actual.Measures[0].Directions);
        Assert.Null(actual.Measures[1].Directions);
    }
}
