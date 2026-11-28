using PianoMapper.Music;
using PianoMapper.Tests.IntegrationTests;

namespace PianoMapper.Tests.UnitTests;

public sealed class AiScoreErrorComparisonTests
{
    [Fact]
    public void Compare_ReferenceAgainstItself_FindsNoErrors()
    {
        Score reference = Read("clean.musicxml");

        var report = AiScoreErrorComparison.Compare(reference, reference, reference);

        Assert.Equal(0, report.BaselineErrors);
        Assert.Equal(0, report.Introduced);
        Assert.Empty(report.Errors);
    }

    [Fact]
    public void Compare_RealAudiverisBaselineWithoutReview_FindsItsSixteenFingeringErrorsUntouched()
    {
        // Each bar of the clean image has fingerings 1/3, 1, 5, 5/1; Audiveris read absent/1, 1, 2, 2/1.
        var report = AiScoreErrorComparison.Compare(Read("clean.musicxml"), Read("clean-audiveris.mxl"), null);

        Assert.Equal(16, report.BaselineErrors);
        Assert.Equal(16, report.Untouched);
        Assert.All(report.Errors, error => Assert.Contains(" fingering: ", error, StringComparison.Ordinal));
    }

    [Fact]
    public void Compare_ImprovedVersionMatchesTheReference_CountsEveryBaselineErrorAsCorrected()
    {
        Score reference = Read("clean.musicxml");

        var report = AiScoreErrorComparison.Compare(reference, Read("synthetic-errors.musicxml"), reference);

        Assert.True(report.BaselineErrors > 0);
        Assert.Equal(report.BaselineErrors, report.Corrected);
        Assert.Equal(0, report.Introduced);
        Assert.Equal(0, report.Untouched);
    }

    [Fact]
    public void Compare_ReviewBreaksACorrectBaseline_CountsIntroducedErrors()
    {
        Score reference = Read("clean.musicxml");

        var report = AiScoreErrorComparison.Compare(reference, reference, Read("synthetic-errors.musicxml"));

        Assert.Equal(0, report.BaselineErrors);
        Assert.True(report.Introduced > 0);
        Assert.Equal(0, report.Corrected);
    }

    [Fact]
    public void Compare_WrongPitchChangedToAnotherWrongPitch_CountsItAsChangedButStillWrong()
    {
        Score reference = SavedScoreSamples.Create("Example");

        var report = AiScoreErrorComparison.Compare(reference, WithPitch(reference, NoteLetter.D), WithPitch(reference, NoteLetter.E));

        Assert.Equal(1, report.BaselineErrors);
        Assert.Equal(1, report.ChangedButStillWrong);
        Assert.Equal("changed but still wrong: measure 1, treble, beat 0, event 1 pitch: baseline D4, improved E4, reference C4",
            Assert.Single(report.Errors));
    }

    [Fact]
    public void Compare_SpuriousMarksRemovedByTheReview_CountsThemAsCorrectedMarkErrors()
    {
        Score reference = SavedScoreSamples.Create("Example");
        ScoreNote note = reference.Measures[0].Notes[0];
        Score marked = WithNotes(reference, note with { Articulation = ScoreArticulation.Staccato, Slur = new ScoreSlur(true, 1) });

        var report = AiScoreErrorComparison.Compare(reference, marked, reference);

        Assert.Equal(1, report.BaselineErrors);
        Assert.Equal(1, report.Corrected);
        Assert.Equal("corrected: measure 1, treble, beat 0, event 1 marks: baseline Staccato, slur start 1, improved none, reference none",
            Assert.Single(report.Errors));
    }

    [Fact]
    public void Compare_MarkAddedByTheReview_CountsItAsIntroduced()
    {
        Score reference = SavedScoreSamples.Create("Example");
        ScoreNote note = reference.Measures[0].Notes[0];
        Score marked = WithNotes(reference, note with { Articulation = ScoreArticulation.Accent });

        var report = AiScoreErrorComparison.Compare(reference, reference, marked);

        Assert.Equal(1, report.Introduced);
        Assert.Contains(" marks: baseline none, improved Accent, reference none", Assert.Single(report.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_ExtraChordMember_CountsOneEventErrorNotOnePerField()
    {
        Score reference = SavedScoreSamples.Create("Example");
        ScoreNote note = reference.Measures[0].Notes[0];
        Score extra = reference with
        {
            Measures = [reference.Measures[0] with { Notes = [note, note with { Pitch = new Pitch(NoteLetter.G, 0, 4) }] }],
        };

        var report = AiScoreErrorComparison.Compare(reference, extra, reference);

        Assert.Equal(1, report.BaselineErrors);
        Assert.Equal(1, report.Corrected);
        Assert.Contains(" event: baseline present, improved absent", Assert.Single(report.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_NoteWhereTheReferenceHasARest_CountsOnlyTheKindEvenWhenTheNoteChanges()
    {
        Score reference = SavedScoreSamples.Create("Example");
        ScoreNote note = reference.Measures[0].Notes[0];
        Score rest = reference with
        {
            Measures = [reference.Measures[0] with { Notes = [], Rests = [new ScoreRest(note.NoteValue, 0, 0, Staff.Treble)] }],
        };

        var report = AiScoreErrorComparison.Compare(rest, WithPitch(reference, NoteLetter.A), WithPitch(reference, NoteLetter.G));

        Assert.Equal(1, report.BaselineErrors);
        Assert.Equal(1, report.Untouched);
        Assert.Contains(" kind: baseline note, improved note, reference rest", Assert.Single(report.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_ExtraChordMemberBelowTheRealNote_CountsOneEventErrorAndItsDeletionAsACorrection()
    {
        Score reference = SavedScoreSamples.Create("Example");
        Score extra = WithNotes(reference, Note(reference, NoteLetter.A, 3), Note(reference, NoteLetter.C, 4));

        var report = AiScoreErrorComparison.Compare(reference, extra, reference);

        Assert.Equal(1, report.BaselineErrors);
        Assert.Equal(1, report.Corrected);
        Assert.Contains(" event: baseline present, improved absent", Assert.Single(report.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_RestSwappedForANoteBesideALowerNoteOfAnotherVoice_CountsOnlyTheKind()
    {
        // Matched by order alone, the rest would meet C4 and C4 would meet G4: two errors for one swap.
        Score score = SavedScoreSamples.Create("Example");
        ScoreNote low = Note(score, NoteLetter.C, 4);
        var rest = new ScoreRest(low.NoteValue, 0, 0, Staff.Treble);
        Score reference = score with { Measures = [score.Measures[0] with { Notes = [low], Rests = [rest] }] };
        Score baseline = WithNotes(score, low, Note(score, NoteLetter.G, 4));

        var report = AiScoreErrorComparison.Compare(reference, baseline, reference);

        Assert.Equal(1, report.BaselineErrors);
        Assert.Equal(1, report.Corrected);
        Assert.Contains(" kind: baseline note, improved rest, reference rest", Assert.Single(report.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_RestSwappedForANoteWithoutItsFingering_CountsTheFingeringAsStillWrongNotIntroduced()
    {
        Score score = SavedScoreSamples.Create("Example");
        ScoreNote note = score.Measures[0].Notes[0];
        Score reference = WithNotes(score, note with { Fingering = new ScoreFingering(5) });
        Score baseline = score with
        {
            Measures = [score.Measures[0] with { Notes = [], Rests = [new ScoreRest(note.NoteValue, 0, 0, Staff.Treble)] }],
        };

        var report = AiScoreErrorComparison.Compare(reference, baseline, score);

        Assert.Equal(0, report.Introduced);
        Assert.Equal(1, report.Corrected);
        Assert.Equal(1, report.ChangedButStillWrong);
        Assert.Contains(report.Errors, error => error.StartsWith("changed but still wrong: measure 1, treble, beat 0, event 1 fingering: " +
            "baseline absent, improved none, reference 5", StringComparison.Ordinal));
    }

    [Fact]
    public void Compare_InsertedNoteWithTheWrongPitch_CorrectsTheEventAndLeavesThePitchStillWrong()
    {
        Score reference = SavedScoreSamples.Create("Example");
        Score empty = WithNotes(reference);

        var report = AiScoreErrorComparison.Compare(reference, empty, WithPitch(reference, NoteLetter.D));

        Assert.Equal(2, report.BaselineErrors);
        Assert.Equal(1, report.Corrected);
        Assert.Equal(1, report.ChangedButStillWrong);
        Assert.Equal(0, report.Introduced);
    }

    [Theory]
    [InlineData(NoteLetter.C, 0, 1, 0)]
    [InlineData(NoteLetter.D, 1, 1, 1)]
    public void Compare_DeletedNote_CountsTheMissingEventAsIntroducedAndAWrongPitchAsStillWrong(
        NoteLetter baselineLetter, int baselineErrors, int introduced, int changed)
    {
        Score reference = SavedScoreSamples.Create("Example");

        var report = AiScoreErrorComparison.Compare(reference, WithPitch(reference, baselineLetter), WithNotes(reference));

        Assert.Equal(baselineErrors, report.BaselineErrors);
        Assert.Equal(introduced, report.Introduced);
        Assert.Equal(changed, report.ChangedButStillWrong);
    }

    private static ScoreNote Note(Score score, NoteLetter letter, int octave) =>
        score.Measures[0].Notes[0] with { Pitch = new Pitch(letter, 0, octave) };

    private static Score WithNotes(Score score, params ScoreNote[] notes) => score with
    {
        Measures = [score.Measures[0] with { Notes = notes }],
    };

    private static Score WithPitch(Score score, NoteLetter letter) => score with
    {
        Measures = [score.Measures[0] with { Notes = [score.Measures[0].Notes[0] with { Pitch = new Pitch(letter, 0, 4) }] }],
    };

    private static Score Read(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", name);
        byte[] bytes = File.ReadAllBytes(path);
        using var stream = new MemoryStream(bytes);
        return new MusicXmlScoreReader().Read(stream, name);
    }
}
