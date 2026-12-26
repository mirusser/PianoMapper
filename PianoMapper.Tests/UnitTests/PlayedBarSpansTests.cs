using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class PlayedBarSpansTests
{
    private static readonly TimeSpan Anchor = TimeSpan.FromSeconds(10);
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);

    [Fact]
    public void Create_ReleasedKeyInsideAMeasure_SpansItsPressOnTheMeasureBeats()
    {
        Score score = CreateQuarterNoteScore(measureCount: 1);
        PerformedNote performed = Play(C4, startSeconds: 1.1, releaseSeconds: 1.8);

        PlayedBarSpan span = Assert.Single(Create(score, [performed], currentSeconds: 3));

        Assert.Equal(0, span.WrittenMeasureIndex);
        Assert.Equal(1.1, span.StartBeat, precision: 9);
        Assert.Equal(1.8, span.EndBeat, precision: 9);
        Assert.True(span.HasStart);
        Assert.True(span.HasEnd);
        Assert.False(span.IsHeld);
        Assert.Equal(C4, span.Pitch);
        Assert.Same(score.Measures[0].Notes[1], span.WrittenNote);
    }

    [Fact]
    public void Create_KeyHeldOverABarline_SplitsItThereAndKeepsItsNote()
    {
        Score score = CreateQuarterNoteScore(measureCount: 2);
        PerformedNote performed = Play(C4, startSeconds: 3.05, releaseSeconds: 4.5);

        IReadOnlyList<PlayedBarSpan> spans = Create(score, [performed], currentSeconds: 6);

        Assert.Collection(
            spans,
            first =>
            {
                Assert.Equal((0, 3.05, 4.0), (first.WrittenMeasureIndex, Math.Round(first.StartBeat, 9), first.EndBeat));
                Assert.Equal((true, false), (first.HasStart, first.HasEnd));
            },
            second =>
            {
                Assert.Equal((1, 0.0, 0.5), (second.WrittenMeasureIndex, second.StartBeat, Math.Round(second.EndBeat, 9)));
                Assert.Equal((false, true), (second.HasStart, second.HasEnd));
            });
        Assert.All(spans, span => Assert.Same(score.Measures[0].Notes[3], span.WrittenNote));
    }

    [Theory]
    [InlineData(4.0, 1, 0.0)]
    [InlineData(7.9, 1, 3.9)]
    [InlineData(8.0, 2, 0.0)]
    [InlineData(11.5, 2, 3.5)]
    public void Create_KeyPressedOnOrAfterABarline_StartsInTheMeasureThatBarlineOpens(
        double startSeconds,
        int expectedMeasure,
        double expectedStartBeat)
    {
        Score score = CreateQuarterNoteScore(measureCount: 3);
        PerformedNote performed = Play(C4, startSeconds, releaseSeconds: startSeconds + 0.1);

        PlayedBarSpan span = Assert.Single(Create(score, [performed], currentSeconds: 12));

        Assert.Equal((expectedMeasure, expectedStartBeat), (span.WrittenMeasureIndex, Math.Round(span.StartBeat, 9)));
        Assert.True(span.HasStart);
    }

    [Fact]
    public void Create_HeldKey_ReachesTheEndOfTheMeasureItIsHeldInto()
    {
        Score score = CreateQuarterNoteScore(measureCount: 2);
        PerformedNote performed = Play(C4, startSeconds: 3, releaseSeconds: null);

        IReadOnlyList<PlayedBarSpan> spans = Create(score, [performed], currentSeconds: 4.5);

        Assert.Collection(
            spans,
            first => Assert.Equal((0, 3.0, 4.0, false), (first.WrittenMeasureIndex, first.StartBeat, first.EndBeat, first.IsHeld)),
            second =>
            {
                Assert.Equal((1, 0.0, 4.0), (second.WrittenMeasureIndex, second.StartBeat, second.EndBeat));
                Assert.Equal((false, true), (second.HasEnd, second.IsHeld));
            });
    }

    [Fact]
    public void Create_KeysOfTheCountIn_StartAtTheFirstBeatOrAreLeftOut()
    {
        Score score = CreateQuarterNoteScore(measureCount: 1);
        PerformedNote released = Play(C4, startSeconds: -1, releaseSeconds: -0.5);
        PerformedNote early = Play(C4, startSeconds: -0.1, releaseSeconds: 0.6);

        PlayedBarSpan span = Assert.Single(Create(score, [released, early], currentSeconds: 2));

        Assert.Equal((0.0, 0.6), (span.StartBeat, Math.Round(span.EndBeat, 9)));
        Assert.False(span.HasStart);
        Assert.True(span.HasEnd);
    }

    [Fact]
    public void Create_WrongKeyForAWrittenNote_KeepsTheNoteItWasGradedAgainst()
    {
        Score score = CreateQuarterNoteScore(measureCount: 1);
        var d4 = new Pitch(NoteLetter.D, 0, 4);

        PlayedBarSpan span = Assert.Single(Create(score, [Play(d4, startSeconds: 1, releaseSeconds: 1.5)], currentSeconds: 2));

        Assert.Equal(d4, span.Pitch);
        Assert.Same(score.Measures[0].Notes[1], span.WrittenNote);
    }

    [Fact]
    public void Create_ExtraKeyNearNoWrittenNote_HasNoWrittenNote()
    {
        Score score = CreateQuarterNoteScore(measureCount: 1);
        var d4 = new Pitch(NoteLetter.D, 0, 4);

        PlayedBarSpan span = Assert.Single(Create(score, [Play(d4, startSeconds: 1.5, releaseSeconds: 1.8)], currentSeconds: 2));

        Assert.Null(span.WrittenNote);
    }

    /// <summary>A grace note's key has no written note to be graded against, and is no extra one either.</summary>
    [Fact]
    public void Create_GraceNotesKey_KnowsItsGraceNote()
    {
        Score score = CreateQuarterNoteScore(measureCount: 1);
        var graceNote = new ScoreGraceNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 2, Staff.Treble, HasSlash: true);
        score = score with { Measures = [score.Measures[0] with { GraceNotes = [graceNote] }] };

        PlayedBarSpan span = Assert.Single(Create(
            score, [Play(graceNote.Pitch, startSeconds: 1.9, releaseSeconds: 2)], currentSeconds: 2.5));

        Assert.Equal((null, graceNote), (span.WrittenNote, span.GraceNote));
    }

    [Fact]
    public void Create_SecondPassOfARepeat_ShowsOnlyThatPassOnItsMeasures()
    {
        // Played as written measures 0, 1, 0, 1, 2; at 120 BPM a measure lasts two seconds.
        Score written = RepeatTestScores.Parse("|:m m:| m");
        ScorePerformance performance = ScorePerformance.Create(written, written, 0, 2);
        PerformedNote firstPass = Play(RepeatTestScores.GetPitch(0), startSeconds: 0, releaseSeconds: 0.4);
        PerformedNote firstPassSecondMeasure = Play(RepeatTestScores.GetPitch(1), startSeconds: 2, releaseSeconds: 2.4);
        PerformedNote secondPass = Play(RepeatTestScores.GetPitch(0), startSeconds: 4.05, releaseSeconds: 4.4);

        PlayedBarSpan span = Assert.Single(Create(
            written, [firstPass, firstPassSecondMeasure, secondPass], currentSeconds: 4.6, performance));

        Assert.Equal((0, 0.1), (span.WrittenMeasureIndex, Math.Round(span.StartBeat, 9)));
        Assert.Same(written.Measures[0].Notes[0], span.WrittenNote);
    }

    private static IReadOnlyList<PlayedBarSpan> Create(
        Score score,
        IReadOnlyList<PerformedNote> performedNotes,
        double currentSeconds,
        ScorePerformance? performance = null)
    {
        performance ??= ScorePerformance.CreateLinear(score);
        TimeSpan currentTime = Anchor + TimeSpan.FromSeconds(currentSeconds);
        GradingResult result = Grader.Grade(
            ScoreDerivation.Flatten(performance.Played),
            score.Tempo,
            performedNotes,
            Anchor,
            currentTime,
            graceNotes: ScoreDerivation.GetGraceNotes(performance.Played));
        return PlayedBarSpans.Create(performance, score.Tempo, Anchor, currentTime, performedNotes, result);
    }

    private static PerformedNote Play(Pitch pitch, double startSeconds, double? releaseSeconds) =>
        releaseSeconds is { } release
            ? PerformedNote.Completed(pitch, Anchor + TimeSpan.FromSeconds(startSeconds), Anchor + TimeSpan.FromSeconds(release))
            : new PerformedNote { Pitch = pitch, StartTime = Anchor + TimeSpan.FromSeconds(startSeconds) };

    // One quarter-note C4 on every beat, at 60 BPM, so a second is a beat.
    private static Score CreateQuarterNoteScore(int measureCount) =>
        new(
            "played bars",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [.. Enumerable.Range(0, measureCount).Select(measureIndex => new ScoreMeasure(
                [.. Enumerable.Range(0, 4).Select(beat =>
                    new ScoreNote(C4, new NoteValue(4), measureIndex, beat, Staff.Treble))],
                []))]);
}
