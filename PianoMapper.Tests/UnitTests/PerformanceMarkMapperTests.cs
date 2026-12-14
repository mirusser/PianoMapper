using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class PerformanceMarkMapperTests
{
    private const int BeatsPerMeasure = RepeatTestScores.BeatsPerMeasure;

    // Written measures 0-4. Played: 0 1 2 | 0 1 | 3 4, in three runs.
    private static readonly ScorePerformance endings = Create("|:m m [1 m:|] [2 m] m");

    // Written measures 0-2. Played: 0 1 | 0 1 2, in two runs.
    private static readonly ScorePerformance repeated = Create("m m:| m");

    [Theory]
    [InlineData(null)]
    [InlineData(5.0)]
    public void MapVerdicts_LinearPerformance_ReturnsTheInputItself(double? playedBeats)
    {
        ScorePerformance linear = Create("m m m");
        var verdicts = new Dictionary<ScoreNote, Verdict> { [linear.Played.Measures[0].Notes[0]] = Verdict.Late };

        Assert.Same(verdicts, PerformanceMarkMapper.MapVerdicts(linear, verdicts, playedBeats));
    }

    [Fact]
    public void MapNotes_LinearPerformance_ReturnsTheInputItself()
    {
        ScorePerformance linear = Create("m m m");
        IReadOnlySet<ScoreNote> notes = new HashSet<ScoreNote> { linear.Played.Measures[0].Notes[0] };

        Assert.Same(notes, PerformanceMarkMapper.MapNotes(linear, notes));
    }

    // Every played measure has its own verdict on its first note, as if all of them were known already; what is shown on the
    // written measures 0 to 4 at each played measure is the number of the pass it comes from ("-" for none).
    [Theory]
    [InlineData(0, "1 1 1 - -")]
    [InlineData(2, "1 1 1 - -")]
    [InlineData(3, "2 2 1 - -")] // entering the second pass clears what is repeated, and the first ending keeps its colors
    [InlineData(4, "2 2 1 - -")]
    [InlineData(5, "2 2 1 1 1")]
    [InlineData(6, "2 2 1 1 1")]
    public void MapVerdicts_Running_ShowsTheCurrentRunAndOtherwiseTheLatestPassBeforeIt(int playedMeasure, string expected) =>
        Assert.Equal(expected, ShowPasses(endings, (playedMeasure * BeatsPerMeasure) + 1.5));

    [Theory]
    [InlineData(-1, "1 1 -")]
    [InlineData(0, "1 1 -")]
    [InlineData(7.999, "1 1 -")]
    [InlineData(8, "2 2 1")]
    [InlineData(19.9, "2 2 1")]
    [InlineData(25, "2 2 1")] // past the end, while the last verdicts are still due
    public void MapVerdicts_RunningAroundAJump_ChangesWithIt(double playedBeats, string expected) =>
        Assert.Equal(expected, ShowPasses(repeated, playedBeats));

    [Fact]
    public void MapVerdicts_EnteringTheNextPass_ShowsNoVerdictOfThePassBefore()
    {
        Dictionary<ScoreNote, Verdict> verdicts = new()
        {
            [GetPlayed(endings, 0, 0)] = Verdict.Correct,
            [GetPlayed(endings, 1, 3)] = Verdict.WrongPitch,
            [GetPlayed(endings, 2, 0)] = Verdict.Late,
        };

        IReadOnlyDictionary<ScoreNote, Verdict> shown =
            PerformanceMarkMapper.MapVerdicts(endings, verdicts, 3 * BeatsPerMeasure);

        KeyValuePair<ScoreNote, Verdict> only = Assert.Single(shown);
        Assert.Same(endings.Written.Measures[2].Notes[0], only.Key);
        Assert.Equal(Verdict.Late, only.Value);
    }

    [Fact]
    public void MapVerdicts_Running_KeysAreTheWrittenNotesByReference()
    {
        Dictionary<ScoreNote, Verdict> verdicts = new() { [GetPlayed(repeated, 2, 1)] = Verdict.Early };

        IReadOnlyDictionary<ScoreNote, Verdict> shown = PerformanceMarkMapper.MapVerdicts(repeated, verdicts, 8);

        ScoreNote written = repeated.Written.Measures[0].Notes[1];
        Assert.Equal(Verdict.Early, shown[written]);
        Assert.False(shown.ContainsKey(written with { }));
    }

    [Theory]
    [InlineData(Verdict.Correct, Verdict.Correct, Verdict.Correct)]
    [InlineData(Verdict.WrongPitch, Verdict.Correct, Verdict.WrongPitch)]
    [InlineData(Verdict.Correct, Verdict.Late, Verdict.Late)]
    [InlineData(Verdict.Missed, Verdict.TooShort, Verdict.TooShort)] // the last mistake
    [InlineData(Verdict.Early, Verdict.Missed, Verdict.Missed)]
    [InlineData(null, Verdict.Correct, Verdict.Correct)]
    [InlineData(Verdict.Correct, null, Verdict.Correct)]
    [InlineData(Verdict.Missed, null, Verdict.Missed)]
    [InlineData(null, null, null)]
    public void MapVerdicts_Finished_ShowsTheLastMistakeOfAnyPass(Verdict? first, Verdict? second, Verdict? expected)
    {
        ScoreNote firstPass = GetPlayed(repeated, 1, 2);
        ScoreNote secondPass = GetPlayed(repeated, 3, 2);
        ScoreNote written = repeated.Written.Measures[1].Notes[2];
        (ScoreNote Note, Verdict? Verdict)[] passes = [(firstPass, first), (secondPass, second)];
        foreach (var order in new[] { passes, [.. passes.Reverse()] })
        {
            var verdicts = new Dictionary<ScoreNote, Verdict>();
            foreach ((ScoreNote note, Verdict? verdict) in order.Where(pass => pass.Verdict.HasValue))
            {
                verdicts[note] = verdict!.Value;
            }

            IReadOnlyDictionary<ScoreNote, Verdict> shown =
                PerformanceMarkMapper.MapVerdicts(repeated, verdicts, playedBeats: null);

            Assert.Equal(expected, shown.TryGetValue(written, out Verdict value) ? value : null);
            Assert.False(shown.ContainsKey(written with { }));
        }
    }

    [Fact]
    public void MapVerdicts_NotesOfAnotherPerformance_AreLeftOut()
    {
        ScorePerformance other = Create("m m m m m m m:|");
        Dictionary<ScoreNote, Verdict> verdicts = new()
        {
            [GetPlayed(other, 0, 0)] = Verdict.Correct,
            [GetPlayed(other, 13, 0)] = Verdict.Correct,
        };

        Assert.Empty(PerformanceMarkMapper.MapVerdicts(repeated, verdicts, 0));
        Assert.Empty(PerformanceMarkMapper.MapVerdicts(repeated, verdicts, playedBeats: null));
        Assert.Empty(PerformanceMarkMapper.MapNotes(repeated, new HashSet<ScoreNote>(verdicts.Keys)));
    }

    [Fact]
    public void MapVerdicts_TwoVoicesInUnison_ColorsBothHeads()
    {
        Score score = RepeatTestScores.Parse("m m:|");
        ScoreMeasure first = score.Measures[0];
        score = score with { Measures = [first with { Notes = [.. first.Notes, first.Notes[2] with { }] }, score.Measures[1]] };
        ScorePerformance performance = ScorePerformance.Create(score, score, 0, 1);
        // Keyed by equality, as the engines do: the two notes are one key.
        Dictionary<ScoreNote, Verdict> verdicts = new() { [GetPlayed(performance, 0, 2)] = Verdict.Late };

        foreach (double? playedBeats in new double?[] { 3, null })
        {
            IReadOnlyDictionary<ScoreNote, Verdict> shown =
                PerformanceMarkMapper.MapVerdicts(performance, verdicts, playedBeats);

            Assert.Equal(Verdict.Late, shown[score.Measures[0].Notes[2]]);
            Assert.Equal(Verdict.Late, shown[score.Measures[0].Notes[4]]);
        }
    }

    [Fact]
    public void MapNotes_ExpectedInOnePassAndHeldFromAnother_AppearsOnce()
    {
        HashSet<ScoreNote> notes =
        [
            GetPlayed(repeated, 1, 3), // held across the jump
            GetPlayed(repeated, 2, 0), // expected next
            GetPlayed(repeated, 0, 0), // the same written note in the first pass
        ];

        IReadOnlySet<ScoreNote> mapped = PerformanceMarkMapper.MapNotes(repeated, notes);

        Assert.Equal(2, mapped.Count);
        Assert.Contains(repeated.Written.Measures[1].Notes[3], mapped);
        Assert.Contains(repeated.Written.Measures[0].Notes[0], mapped);
        Assert.DoesNotContain(repeated.Written.Measures[0].Notes[0] with { }, mapped);
    }

    [Fact]
    public void MapPresses_LinearPerformance_ReturnsTheInputItself()
    {
        ScorePerformance linear = Create("m m m");
        IReadOnlyList<NoteReadingPress> presses =
            [new NoteReadingPress([linear.Played.Measures[0].Notes[0]], TimeSpan.FromSeconds(1))];

        Assert.Same(presses, PerformanceMarkMapper.MapPresses(linear, presses));
    }

    [Fact]
    public void MapPresses_SecondPass_HoldsTheWrittenNoteForAsLong()
    {
        var press = new NoteReadingPress(
            [GetPlayed(repeated, 2, 1)], TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));

        NoteReadingPress mapped = Assert.Single(PerformanceMarkMapper.MapPresses(repeated, [press]));

        Assert.Same(repeated.Written.Measures[0].Notes[1], Assert.Single(mapped.Notes));
        Assert.Equal((press.PressedAt, press.ReleasedAt), (mapped.PressedAt, mapped.ReleasedAt));
    }

    private static string ShowPasses(ScorePerformance performance, double playedBeats)
    {
        // The n-th time a written measure is played gets the n-th of these.
        Verdict[] byPass = [Verdict.Early, Verdict.Late];
        var passCounts = new int[performance.Written.Measures.Count];
        var verdicts = new Dictionary<ScoreNote, Verdict>();
        for (int played = 0; played < performance.WrittenMeasures.Count; played++)
        {
            verdicts[GetPlayed(performance, played, 0)] = byPass[passCounts[performance.WrittenMeasures[played]]++];
        }

        IReadOnlyDictionary<ScoreNote, Verdict> shown =
            PerformanceMarkMapper.MapVerdicts(performance, verdicts, playedBeats);
        return string.Join(' ', performance.Written.Measures.Select(measure =>
            shown.TryGetValue(measure.Notes[0], out Verdict verdict) ? (Array.IndexOf(byPass, verdict) + 1).ToString() : "-"));
    }

    private static ScoreNote GetPlayed(ScorePerformance performance, int playedMeasure, int note) =>
        performance.Played.Measures[playedMeasure].Notes[note];

    private static ScorePerformance Create(string notation)
    {
        Score score = RepeatTestScores.Parse(notation);
        return ScorePerformance.Create(score, score, 0, score.Measures.Count - 1);
    }
}
