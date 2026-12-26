using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreDerivationTests
{
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly Pitch E4 = new(NoteLetter.E, 0, 4);

    [Fact]
    public void Flatten_SameScoreAgain_ReturnsTheEventsAlreadyDerived()
    {
        Score score = CreateScore(C4);

        IReadOnlyList<ScoreEvent> first = ScoreDerivation.Flatten(score);

        Assert.Same(first, ScoreDerivation.Flatten(score));
    }

    [Fact]
    public void Flatten_EditedCopyOfAScore_DerivesItsOwnEvents()
    {
        Score score = CreateScore(C4);
        Score edited = score with { Measures = CreateScore(E4).Measures };
        _ = ScoreDerivation.Flatten(score);

        ScoreEvent editedEvent = Assert.Single(ScoreDerivation.Flatten(edited));

        Assert.Equal(E4, editedEvent.Pitch);
    }

    [Fact]
    public void GroupByOnset_EventsOnTheSameBeat_FormOneChordGroup()
    {
        ScoreEvent[] events =
        [
            new(E4, 1, 1, Staff.Treble, []),
            new(C4, 0, 1, Staff.Treble, []),
            new(C4, 1, 1, Staff.Bass, []),
        ];

        IReadOnlyList<IReadOnlyList<ScoreEvent>> groups = ScoreDerivation.GroupByOnset(events);

        Assert.Equal(2, groups.Count);
        Assert.Equal([0.0], groups[0].Select(scoreEvent => scoreEvent.OnsetBeats));
        Assert.Equal([1.0, 1.0], groups[1].Select(scoreEvent => scoreEvent.OnsetBeats));
    }

    [Theory]
    [InlineData(1e-9, 1)]
    [InlineData(2e-9, 2)]
    public void GroupByOnset_OnsetsAroundTheBeatTolerance_JoinOrSplit(double secondOnset, int expectedGroupCount)
    {
        ScoreEvent[] events =
        [
            new(C4, 0, 1, Staff.Treble, []),
            new(E4, secondOnset, 1, Staff.Treble, []),
        ];

        Assert.Equal(expectedGroupCount, ScoreDerivation.GroupByOnset(events).Count);
    }

    [Fact]
    public void GroupByOnset_NoEvents_ReturnsNoGroups()
    {
        Assert.Empty(ScoreDerivation.GroupByOnset([]));
    }

    [Theory]
    [InlineData("grand-staff-demo.musicxml")]
    [InlineData("eighth-note-triplet.musicxml")]
    [InlineData("musescore-export.musicxml")]
    [InlineData("octave-shift-8va.musicxml")]
    [InlineData("beams-ties.musicxml")]
    [InlineData("tutorial-chopin-prelude.musicxml")]
    [InlineData("dense.musicxml")]
    public void Flatten_Fixture_EqualsTheDefinition(string fileName)
    {
        string path = Directory
            .EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), fileName, SearchOption.AllDirectories)
            .Single();

        AssertFlattensByDefinition(new MusicXmlScoreReader().Read(path));
    }

    [Fact]
    public void Flatten_PickupTiesAndChords_EqualsTheDefinition()
    {
        NoteValue quarter = new(4);
        NoteValue half = new(2);
        NoteValue whole = new(1);

        // A one-beat pickup tied into the next measure (treble C4, and the bass E4 of the same beat), a three-measure tie
        // chain, a chord with one tied note, a tie whose continuation is on the other staff, a tie inside a measure, two
        // unison voices that both tie into the one note after them, and notes stored out of order.
        Score score = CreateScore(
        [
            new ScoreMeasure(
                [
                    new ScoreNote(C4, quarter, 0, 0, Staff.Treble, TiesToNext: true),
                    new ScoreNote(E4, quarter, 0, 0, Staff.Bass, TiesToNext: true),
                ],
                [],
                LengthInBeats: 1),
            new ScoreMeasure(
                [
                    new ScoreNote(E4, half, 1, 2, Staff.Treble, TiesToNext: true),
                    new ScoreNote(E4, half, 1, 0, Staff.Bass),
                    new ScoreNote(C4, half, 1, 0, Staff.Treble, TiesToNext: true),
                    new ScoreNote(C4, quarter, 1, 2, Staff.Treble, TiesToNext: true, IsChordContinuation: true),
                    new ScoreNote(C4, quarter, 1, 3, Staff.Bass, TiesToNext: true),
                ],
                []),
            new ScoreMeasure([new ScoreNote(E4, whole, 2, 0, Staff.Treble, TiesToNext: true)], []),
            new ScoreMeasure(
                [
                    new ScoreNote(E4, quarter, 3, 0, Staff.Treble),
                    new ScoreNote(C4, quarter, 3, 1, Staff.Treble, TiesToNext: true),
                    new ScoreNote(C4, quarter, 3, 1, Staff.Treble, TiesToNext: true),
                    new ScoreNote(C4, quarter, 3, 2, Staff.Treble),
                ],
                []),
        ]);

        AssertFlattensByDefinition(score);
        Assert.Equal([0, 0, 3, 4, 10, 10], ScoreDerivation.Flatten(score).Select(scoreEvent => scoreEvent.OnsetBeats));
    }

    /// <summary>A mark on one note of a chord, or on one of a tie, holds for the whole chord and the whole tie.</summary>
    [Fact]
    public void Flatten_StaccatoAndFermata_MarksTheirWholeChordOrTie()
    {
        var quarter = new NoteValue(4);
        Score score = CreateScore(
        [
            new ScoreMeasure(
                [
                    new ScoreNote(C4, quarter, 0, 0, Staff.Treble, Articulation: ScoreArticulation.Staccato),
                    new ScoreNote(E4, quarter, 0, 0, Staff.Treble, IsChordContinuation: true),
                    new ScoreNote(C4, quarter, 0, 1, Staff.Treble, TiesToNext: true),
                    new ScoreNote(C4, quarter, 0, 2, Staff.Treble, Fermata: ScoreFermata.Upright),
                    new ScoreNote(E4, quarter, 0, 3, Staff.Treble),
                ],
                []),
        ]);

        Assert.Equal(
            [(0, true, false), (0, true, false), (1, false, true), (3, false, false)],
            ScoreDerivation.Flatten(score).Select(
                scoreEvent => ((int)scoreEvent.OnsetBeats, scoreEvent.IsStaccato, scoreEvent.HasFermata)));
    }

    [Fact]
    public void Flatten_NoteOutsideTheMeasures_Throws()
    {
        Score score = CreateScore([new ScoreMeasure([new ScoreNote(C4, new NoteValue(4), 2, 0, Staff.Treble)], [])]);

        Assert.Throws<ArgumentOutOfRangeException>(() => ScoreDerivation.Flatten(score));
    }

    // Each note and tie by its definition, without any precomputed position: what Flatten must return for every score.
    private static List<ScoreEvent> FlattenByDefinition(Score score)
    {
        double GetOnset(ScoreNote note) => ScoreDerivation.GetOnsetBeats(score, note);
        double GetLength(ScoreNote note) => MusicalTime.GetBeats(note.NoteValue, score.TimeSignature);

        List<ScoreNote> remaining = score.Measures
            .SelectMany(measure => measure.Notes)
            .OrderBy(GetOnset)
            .ThenBy(note => note.Pitch.MidiNumber)
            .ToList();
        var events = new List<ScoreEvent>();
        while (remaining.Count > 0)
        {
            ScoreNote first = remaining[0];
            var sourceNotes = new List<ScoreNote>();
            ScoreNote? next = first;
            double durationBeats = 0;
            while (next is not null)
            {
                remaining.RemoveAt(remaining.FindIndex(note => ReferenceEquals(note, next)));
                sourceNotes.Add(next);
                durationBeats += GetLength(next);
                next = next.TiesToNext
                    ? remaining.FirstOrDefault(note =>
                        note.Pitch == first.Pitch &&
                        note.Staff == first.Staff &&
                        Math.Abs(GetOnset(note) - (GetOnset(first) + durationBeats)) <= 1e-9)
                    : null;
            }

            events.Add(new ScoreEvent(first.Pitch, GetOnset(first), durationBeats, first.Staff, sourceNotes));
        }

        return events;
    }

    private static void AssertFlattensByDefinition(Score score)
    {
        List<ScoreEvent> expected = FlattenByDefinition(score);
        IReadOnlyList<ScoreEvent> actual = ScoreDerivation.Flatten(score);

        Assert.Equal(expected.Count, actual.Count);
        foreach ((ScoreEvent expectedEvent, ScoreEvent actualEvent) in expected.Zip(actual))
        {
            Assert.Equal(
                (expectedEvent.Pitch, expectedEvent.OnsetBeats, expectedEvent.DurationBeats, expectedEvent.Staff),
                (actualEvent.Pitch, actualEvent.OnsetBeats, actualEvent.DurationBeats, actualEvent.Staff));
            Assert.Equal(expectedEvent.SourceNotes.Count, actualEvent.SourceNotes.Count);
            Assert.All(
                expectedEvent.SourceNotes.Zip(actualEvent.SourceNotes),
                pair => Assert.Same(pair.First, pair.Second));
        }
    }

    private static Score CreateScore(IReadOnlyList<ScoreMeasure> measures) =>
        new("test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, measures);

    private static Score CreateScore(Pitch pitch) =>
        new(
            "test",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [new ScoreMeasure([new ScoreNote(pitch, new NoteValue(4), 0, 0, Staff.Treble)], [])]);
}
