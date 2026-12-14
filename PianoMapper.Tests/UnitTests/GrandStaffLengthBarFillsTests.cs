using System.Globalization;
using System.Text.Json;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class GrandStaffLengthBarFillsTests
{
    private static readonly ScoreBarline backward = new(Repeat: ScoreRepeatDirection.Backward, RepeatTimes: 2);

    [Fact]
    public void BuildScoreOverlay_ChordWithOneKeyPressed_FillsOnlyThatKeysBarOverItsWrittenLength()
    {
        ScoreNote lower = Note(0, 1, 2);
        ScoreNote upper = Note(0, 1, 2, octave: 5) with { IsChordContinuation = true };
        Score score = Create(new ScoreMeasure([Note(0, 0, 4), lower, upper], []));
        GrandStaffStaticScoreParts parts = BuildParts(score);

        var overlay = BuildOverlay(parts, score, [new NoteReadingPress([upper], TimeSpan.FromSeconds(10))]);

        // A half note at 120 beats a minute lasts a second, wherever on the clock its key went down.
        GrandStaffLengthBarFill fill = Assert.Single(overlay.LengthBarFills);
        Assert.Equal(parts.Notes.Single(note => note.Label == "C5").Y, parts.LengthBars[fill.LengthBarIndex].Y);
        Assert.Equal((10, 11, null), (fill.StartSeconds, fill.EndSeconds, fill.ReleasedSeconds));
    }

    [Fact]
    public void BuildScoreOverlay_ReleasedKey_SaysWhenItWasReleased()
    {
        ScoreNote note = Note(0, 0, 4);
        Score score = Create(new ScoreMeasure([note], []));

        var overlay = BuildOverlay(
            BuildParts(score),
            score,
            [new NoteReadingPress([note], TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10.25))]);

        Assert.Equal(new GrandStaffLengthBarFill(0, 10, 10.5, 10.25), Assert.Single(overlay.LengthBarFills));
    }

    [Fact]
    public void BuildScoreOverlay_PressTiedWithinAndAcrossMeasures_FillsItsPartsOneAfterTheOther()
    {
        ScoreNote first = Note(0, 2, 4) with { TiesToNext = true };
        ScoreNote second = Note(0, 3, 4) with { TiesToNext = true };
        ScoreNote third = Note(1, 0, 4);
        Score score = Create(
            new ScoreMeasure([Note(0, 0, 2), first, second], []),
            new ScoreMeasure([third, Note(1, 1, 4)], []));
        GrandStaffStaticScoreParts parts = BuildParts(score);

        var overlay = BuildOverlay(parts, score, [new NoteReadingPress([first, second, third], TimeSpan.FromSeconds(10))]);

        Assert.Equal(
            [new GrandStaffLengthBarFill(1, 10, 11, null), new GrandStaffLengthBarFill(2, 11, 11.5, null)],
            overlay.LengthBarFills);
        Assert.True(parts.LengthBars[1].HasStart);
        Assert.True(parts.LengthBars[2].HasEnd);
    }

    [Fact]
    public void BuildScoreOverlay_PressContinuesOnTheNextRow_FillsItThereAfterTheFirstPart()
    {
        ScoreNote first = Note(0, 3, 4) with { TiesToNext = true };
        ScoreNote second = Note(1, 0, 2);
        Score score = Create(new ScoreMeasure([first], []), new ScoreMeasure([second], []));
        GrandStaffStaticScoreParts parts = BuildParts(score, firstVisibleMeasure: 1, visibleMeasureCount: 1);

        var overlay = BuildOverlay(
            parts,
            score,
            [new NoteReadingPress([first, second], TimeSpan.FromSeconds(10))],
            firstVisibleMeasure: 1,
            visibleMeasureCount: 1);

        Assert.Equal([new GrandStaffLengthBarFill(0, 10.5, 11.5, null)], overlay.LengthBarFills);
    }

    // Note checking follows the repeats of a score, so a key plays a note of one pass; its bar is the written note's.
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void BuildScoreOverlay_NoteInARepeat_FillsItsWrittenBarOnEveryPass(int playedMeasure)
    {
        Score score = Create(new ScoreMeasure([Note(0, 0, 4)], []), new ScoreMeasure([Note(1, 0, 4)], [], RightBarline: backward));

        Assert.Equal(["0: 10-10.5"], BuildPlayedFills(score, playedMeasure, beat: 0));
    }

    [Theory]
    [InlineData(1, "1: 10-10.5")] // the first pass jumps back, so the tie's second note is not held
    [InlineData(3, "1: 10-10.5", "2: 10.5-11")]
    public void BuildScoreOverlay_TieOutOfARepeat_FillsItsSecondBarOnlyOnThePassThatLeadsThere(
        int playedMeasure, params string[] expected)
    {
        Score score = Create(
            new ScoreMeasure([Note(0, 0, 4)], []),
            new ScoreMeasure([Note(1, 3, 4) with { TiesToNext = true }], [], RightBarline: backward),
            new ScoreMeasure([Note(2, 0, 4)], []));

        Assert.Equal(expected, BuildPlayedFills(score, playedMeasure, beat: 3));
    }

    [Fact]
    public void BuildScoreOverlay_TieIntoARepeat_FillsOnlyItsSecondBarOnTheSecondPass()
    {
        Score score = Create(
            new ScoreMeasure([Note(0, 3, 4) with { TiesToNext = true }], []),
            new ScoreMeasure(
                [Note(1, 0, 4)],
                [],
                LeftBarline: new ScoreBarline(Repeat: ScoreRepeatDirection.Forward),
                RightBarline: backward));

        Assert.Equal(["0: 10-10.5", "1: 10.5-11"], BuildPlayedFills(score, playedMeasure: 0, beat: 3));
        Assert.Equal(["1: 10-10.5"], BuildPlayedFills(score, playedMeasure: 2, beat: 0));
    }

    [Theory]
    [InlineData(0, "0: 10-10.5", "1: 10.5-11")]
    [InlineData(2, "0: 10-10.5", "2: 10.5-11.5")]
    public void BuildScoreOverlay_TieIntoTwoEndings_FillsTheBarOfTheEndingThatIsPlayed(
        int playedMeasure, params string[] expected)
    {
        Score score = Create(
            new ScoreMeasure([Note(0, 3, 4) with { TiesToNext = true }], []),
            new ScoreMeasure(
                [Note(1, 0, 4)],
                [],
                LeftBarline: new ScoreBarline(Ending: new ScoreEnding("1", ScoreEndingType.Start)),
                RightBarline: backward with { Ending = new ScoreEnding("1", ScoreEndingType.Stop) }),
            new ScoreMeasure(
                [Note(2, 0, 2)],
                [],
                LeftBarline: new ScoreBarline(Ending: new ScoreEnding("2", ScoreEndingType.Start))));

        Assert.Equal(expected, BuildPlayedFills(score, playedMeasure, beat: 3));
    }

    [Fact]
    public void BuildScoreOverlay_LengthBarsNotShown_FillsNothing()
    {
        ScoreNote note = Note(0, 0, 4);
        Score score = Create(new ScoreMeasure([note], []));

        var overlay = BuildOverlay(
            BuildParts(score, showLengthBars: false), score, [new NoteReadingPress([note], TimeSpan.FromSeconds(10))]);

        Assert.Same(GrandStaffScoreOverlay.Empty, overlay);
    }

    [Fact]
    public void Serialize_LengthBar_SendsTheBrowserOnlyWhatItDraws()
    {
        Score score = Create(new ScoreMeasure([Note(0, 0, 4)], []));

        using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(BuildParts(score).LengthBars[0]));

        Assert.Equal(
            ["X0", "X1", "Y", "HasStart", "HasEnd", "PitchClass", "UsesAlternateFill", "ScoreOnsetBeats", "ScoreEndBeats"],
            json.RootElement.EnumerateObject().Select(property => property.Name));
    }

    /// <summary>
    /// The fills, as "written measure: start-end", of a key pressed at 10 seconds for the note at a beat of a played measure.
    /// </summary>
    private static string[] BuildPlayedFills(Score score, int playedMeasure, double beat)
    {
        ScorePerformance performance = ScorePerformance.Create(score, score, 0, score.Measures.Count - 1);
        ScoreEvent played = ScoreDerivation.Flatten(performance.Played).Single(
            item => item.SourceNotes[0].MeasureIndex == playedMeasure && item.SourceNotes[0].BeatOffset == beat);
        GrandStaffStaticScoreParts parts = BuildParts(score);

        var overlay = BuildOverlay(
            parts,
            score,
            PerformanceMarkMapper.MapPresses(
                performance, [new NoteReadingPress(played.SourceNotes, TimeSpan.FromSeconds(10))]));

        return [.. overlay.LengthBarFills.Select(fill => string.Create(
            CultureInfo.InvariantCulture,
            $"{parts.LengthBars[fill.LengthBarIndex].FirstNote!.MeasureIndex}: {fill.StartSeconds}-{fill.EndSeconds}"))];
    }

    private static GrandStaffStaticScoreParts BuildParts(
        Score score,
        int firstVisibleMeasure = 0,
        int visibleMeasureCount = 5,
        bool showLengthBars = true) =>
        GrandStaffSceneBuilder.BuildStaticScoreParts(
            score, firstVisibleMeasure, visibleMeasureCount: visibleMeasureCount, showLengthBars: showLengthBars);

    private static GrandStaffScoreOverlay BuildOverlay(
        GrandStaffStaticScoreParts parts,
        Score score,
        IReadOnlyList<NoteReadingPress> presses,
        int firstVisibleMeasure = 0,
        int visibleMeasureCount = 5) =>
        GrandStaffSceneBuilder.BuildScoreOverlay(
            parts,
            score,
            firstVisibleMeasure,
            cursorBeats: null,
            visibleMeasureCount: visibleMeasureCount,
            presses: presses);

    private static Score Create(params ScoreMeasure[] measures) =>
        new("length bar fills", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, measures);

    private static ScoreNote Note(int measure, double beat, int denominator, int octave = 4) =>
        new(new Pitch(NoteLetter.C, 0, octave), new NoteValue(denominator), measure, beat, Staff.Treble);
}
