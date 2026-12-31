using System.Globalization;
using Pianoer.Music;
using Pianoer.Practice;
using static System.FormattableString;

namespace Pianoer.Web.Practice;

/// <summary>
/// Works out the Progress card from the history. A figure the runs cannot give is left out rather than shown as zero,
/// and no run is ever compared with itself.
/// </summary>
internal sealed class ProgressCardBuilder
{
    internal const int MaximumWeakNotes = 5;

    private const int MaximumComparedRuns = 10;
    private const int LatelyRunCount = 5;
    private const int PracticeWeekDays = 7;
    private const string Separator = " · ";

    private readonly IReadOnlyList<SightReadingSessionSummary> runs;
    private readonly IReadOnlyList<SightReadingSessionSummary> noteReadingRuns;
    private readonly TimeZoneInfo learnerTimeZone;
    private readonly DateOnly today;

    private ProgressCardBuilder(SightReadingHistory history, TimeProvider timeProvider)
    {
        runs = history.Entries;
        noteReadingRuns = history.NoteReadingRuns;
        learnerTimeZone = timeProvider.LocalTimeZone;
        today = GetDay(timeProvider.GetUtcNow());
    }

    internal static ProgressCardView Build(
        SightReadingHistory history,
        IReadOnlyDictionary<PracticeExerciseKind, LevelProgressionReport> paths,
        IReadOnlyList<NoteMastery> rankedNotes,
        IReadOnlyList<NoteMastery> weakNotes,
        TimeProvider timeProvider) =>
        new ProgressCardBuilder(history, timeProvider).Build(paths, rankedNotes, weakNotes, history.GetTypicalResponseTime());

    private ProgressCardView Build(
        IReadOnlyDictionary<PracticeExerciseKind, LevelProgressionReport> paths,
        IReadOnlyList<NoteMastery> rankedNotes,
        IReadOnlyList<NoteMastery> weakNotes,
        TimeSpan? typicalResponseTime)
    {
        DateOnly[] practiceDays = runs.Select(run => GetDay(run.CompletedAt)).Distinct().Order().ToArray();
        return new ProgressCardView(
            DescribeSummary(practiceDays),
            paths.ToDictionary(path => path.Key, path => BuildNextStep(path.Value)),
            weakNotes.Take(MaximumWeakNotes).Select(note => BuildWeakNote(note, typicalResponseTime)).ToArray(),
            rankedNotes.Count > 0,
            BuildThenAndNow(),
            CountBeatMisses(),
            SightReadingInsights.FindCommonestHabit(runs),
            BuildRuns(),
            BuildCharts(practiceDays),
            practiceDays.Length == 0 ? null : DescribeAxisDay(practiceDays[0]),
            practiceDays.Length < 2 ? null : DescribeAxisDay(practiceDays[^1]));
    }

    private string DescribeSummary(DateOnly[] practiceDays)
    {
        if (runs.Count == 0)
        {
            return "No runs yet";
        }

        int recentDayCount = practiceDays.Count(day => day > today.AddDays(-PracticeWeekDays));
        return Invariant($"Practised on {recentDayCount} of the last {PracticeWeekDays} days");
    }

    private NextStepView BuildNextStep(LevelProgressionReport path)
    {
        (ExerciseLevel level, int? tempo) = path.Recommended;
        string place = Invariant($"Level {level.Number} of {path.Levels.Count}");
        string detail = level switch
        {
            NoteReadingLevel reading when tempo is { } pulses => $"{place}{Separator}{SightReadingLabels.Tempo(pulses, reading.RhythmPreset)}",
            ScaleLevel => $"{place}{Separator}{SightReadingLabels.ScaleOctavesOption(1)}",
            _ => place,
        };
        GradedAxes axes = (level as NoteReadingLevel)?.Mode.GetGradedAxes() ?? GradedAxes.Pitch;
        string timing = axes.HasFlag(GradedAxes.Duration) ? "on time and held" : "on time";
        LevelProgress progress = path.Levels.First(candidate => candidate.Level == level);
        return new NextStepView(
            level,
            detail,
            $"passes at {DescribePassRule(level, axes, timing)} in all three",
            progress.LastRuns.Reverse().Select(run => BuildNextStepRun(run, timing)).ToArray());
    }

    private static string DescribePassRule(ExerciseLevel level, GradedAxes axes, string timing)
    {
        LevelProgressionRules rules = LevelProgressionRules.Default;
        string pitch = Percent(rules.MinimumPitchFirstTryPercent);
        if (level is ChordLevel { Exercise.IsArpeggio: false } chords)
        {
            // Of so few chords, the percentage leaves room for no miss.
            int needed = (int)Math.Ceiling(chords.PromptCount * rules.MinimumPitchFirstTryPercent / 100);
            return $"{Describe(new SessionScore(needed, chords.PromptCount))} chords";
        }

        return !level.IsTimed
            ? pitch
            : axes.HasFlag(GradedAxes.Pitch)
                ? $"{pitch} pitch and {Percent(rules.MinimumTimingCleanPercent)} {timing}"
                : $"{Percent(rules.MinimumTimingCleanPercent)} {timing}";
    }

    private NextStepRun BuildNextStepRun(LevelRun run, string timing)
    {
        string day = DescribeDay(GetDay(run.Session.CompletedAt));
        SessionScore? timingScore = run.Session.GetTimingCleanScore();
        if (run.Session.GetPitchScore() is not { } pitch)
        {
            return new NextStepRun(run.IsPassed, Describe(timingScore) ?? string.Empty, $"{timing}{Separator}{day}");
        }

        return new NextStepRun(
            run.IsPassed,
            Describe(pitch),
            timingScore is { } score ? $"{Describe(score)} {timing}{Separator}{day}" : day);
    }

    /// <summary>
    /// A note is shown by whatever makes it weak: how often it was missed, or how long it takes when that weighs more and
    /// the misses alone would not have made it weak.
    /// </summary>
    private WeakNoteView BuildWeakNote(NoteMastery note, TimeSpan? typicalResponseTime)
    {
        double missedShare = (100 - note.AccuracyPercent) / 100;
        bool isMissed = missedShare >= Math.Min(SightReadingInsights.WeakNoteThreshold, note.WeaknessScore / 2);
        return new WeakNoteView(
            note.Pitch,
            note.Staff ?? (note.Pitch.Octave < 4 ? Staff.Bass : Staff.Treble),
            note.Staff is not null,
            SightReadingLabels.PitchName(note.Pitch),
            isMissed
                ? $"{Describe(new SessionScore(note.CorrectFirstTryCount, note.AttemptCount))} right"
                : $"{Seconds(note.MedianResponseTime!.Value.TotalMilliseconds)} to find",
            isMissed
                ? GetLatelyScore(note) is { } lately ? $"lately {Describe(lately)}" : null
                : $"usually {Seconds(typicalResponseTime!.Value.TotalMilliseconds)}");
    }

    /// <summary>The latest few runs that asked for the note, or null when those are all the runs that did.</summary>
    private SessionScore? GetLatelyScore(NoteMastery note)
    {
        SessionScore[] scores = noteReadingRuns
            .Select(run => GetNoteScore(run, note))
            .Where(score => score.Total > 0)
            .ToArray();
        return scores.Length > LatelyRunCount ? Pool(scores.Take(LatelyRunCount)) : null;
    }

    /// <summary>Counts as <see cref="SightReadingHistory.ComputeNoteMastery"/> does: a run without staves counts for either staff.</summary>
    private static SessionScore GetNoteScore(SightReadingSessionSummary run, NoteMastery note) =>
        run.NoteAttempts is { } attempts
            ? Pool(attempts
                .Where(attempt => attempt.Pitch == note.Pitch && attempt.Staff == note.Staff)
                .Select(attempt => new SessionScore(attempt.PitchFirstTryCorrectCount, attempt.AttemptCount)))
            : Pool(run.PitchAttempts
                .Where(attempt => attempt.Pitch == note.Pitch)
                .Select(attempt => new SessionScore(attempt.CorrectFirstTryCount, attempt.AttemptCount)));

    private ThenAndNowRow[] BuildThenAndNow()
    {
        SightReadingSessionSummary[] reading = runs.Where(run => run.GetKind() == PracticeExerciseKind.NoteReading).ToArray();
        return
        [
            CompareScores("Pitch", reading, run => run.GetPitchScore()),
            CompareScores("On time", reading, run => run.GetOnTimeScore()),
            CompareScores("Held", reading, run => run.GetHeldScore()),
            CompareTimes("Finding a note", reading),
        ];
    }

    private static ThenAndNowRow CompareScores(
        string name,
        IEnumerable<SightReadingSessionSummary> newestFirst,
        Func<SightReadingSessionSummary, SessionScore?> getScore)
    {
        (SessionScore[] first, SessionScore[] latest) = TakeEnds(newestFirst.Select(getScore).OfType<SessionScore>().ToArray());
        if (first.Length == 0)
        {
            return new ThenAndNowRow(name, 0, null, null, null, null);
        }

        double firstPercent = Pool(first).Percent;
        double latestPercent = Pool(latest).Percent;
        return new ThenAndNowRow(name, first.Length, Percent(firstPercent), Percent(latestPercent), firstPercent, latestPercent);
    }

    private static ThenAndNowRow CompareTimes(string name, IEnumerable<SightReadingSessionSummary> newestFirst)
    {
        (ResponseTimes[] first, ResponseTimes[] latest) = TakeEnds(newestFirst.Select(GetResponseTimes).OfType<ResponseTimes>().ToArray());
        return first.Length == 0
            ? new ThenAndNowRow(name, 0, null, null, null, null)
            : new ThenAndNowRow(name, first.Length, Seconds(Pool(first).Average), Seconds(Pool(latest).Average), null, null);
    }

    /// <summary>The oldest and the newest runs, as many of each as there are without using one twice.</summary>
    private static (T[] First, T[] Latest) TakeEnds<T>(T[] newestFirst)
    {
        int count = Math.Min(MaximumComparedRuns, newestFirst.Length / 2);
        return (newestFirst[^count..], newestFirst[..count]);
    }

    private BeatMisses? CountBeatMisses()
    {
        SightReadingSessionSummary[] onTheBeat = runs
            .Where(run => run.GetOnTimeScore() is not null && run is { EarlyCount: not null, LateCount: not null })
            .ToArray();
        return onTheBeat.Length == 0
            ? null
            : new BeatMisses(onTheBeat.Sum(run => run.EarlyCount!.Value), onTheBeat.Sum(run => run.LateCount!.Value));
    }

    private RunView[] BuildRuns()
    {
        var rows = new RunView[runs.Count];
        DateOnly? previousDay = null;
        for (int index = 0; index < rows.Length; index++)
        {
            SightReadingSessionSummary run = runs[index];
            DateTimeOffset completedAt = ToLearnerTime(run.CompletedAt);
            DateOnly day = GetDay(run.CompletedAt);
            SessionDescription description = SightReadingLabels.DescribeSession(run);
            rows[index] = new RunView(
                day == previousDay ? null : DescribeDay(day),
                completedAt.ToString("HH:mm", CultureInfo.InvariantCulture),
                description.Name,
                SightReadingLabels.RunLabel(run),
                description.Details,
                run.GetPitchScore(),
                run.GetOnTimeScore(),
                run.GetHeldScore(),
                Invariant($"{(int)run.ElapsedTime.TotalMinutes}:{run.ElapsedTime.Seconds:00}"));
            previousDay = day;
        }

        return rows;
    }

    private Dictionary<PracticeExerciseKind, IReadOnlyList<ProgressChart>> BuildCharts(DateOnly[] practiceDays)
    {
        double maximumSeconds = GetMaximumSeconds();
        return Enum.GetValues<PracticeExerciseKind>().ToDictionary(
            kind => kind,
            kind => BuildCharts(kind, runs.Where(run => run.GetKind() == kind).ToArray(), practiceDays, maximumSeconds));
    }

    private IReadOnlyList<ProgressChart> BuildCharts(
        PracticeExerciseKind kind,
        SightReadingSessionSummary[] kindRuns,
        DateOnly[] practiceDays,
        double maximumSeconds)
    {
        LevelProgressionRules rules = LevelProgressionRules.Default;
        double? pitchGoal = kind == PracticeExerciseKind.NoteReading ? rules.MinimumPitchFirstTryPercent : null;
        double? timingGoal = kind == PracticeExerciseKind.NoteReading ? rules.MinimumTimingCleanPercent : null;
        bool hasRuns = kindRuns.Length > 0;
        bool hasTimedRuns = kindRuns.Any(run => run.GetOnTimeScore() is not null);
        return
        [
            BuildScoreChart("Pitch", pitchGoal, run => run.GetPitchScore(), hasRuns ? "No pitch runs" : "No runs"),
            BuildScoreChart("On time", timingGoal, run => run.GetOnTimeScore(), "No timed runs"),
            BuildScoreChart("Held", timingGoal, run => run.GetHeldScore(), hasTimedRuns ? "No runs with hold" : "No timed runs"),
            new ProgressChart(
                "Finding a note",
                null,
                [FormatSeconds(maximumSeconds), FormatSeconds(maximumSeconds / 2), FormatSeconds(0)],
                BuildPoints(GetResponseTimes, times =>
                {
                    ResponseTimes day = Pool(times);
                    return (day.Average / 1000 / maximumSeconds, Seconds(day.Average), day.Count == 1 ? "1 note" : Invariant($"{day.Count} notes"));
                }),
                hasRuns ? "No self-paced runs" : "No runs"),
        ];

        ProgressChart BuildScoreChart(
            string name,
            double? goal,
            Func<SightReadingSessionSummary, SessionScore?> getScore,
            string emptyText) =>
            new(
                name,
                goal,
                [Percent(100), Percent(50), Percent(0)],
                BuildPoints(getScore, scores =>
                {
                    SessionScore day = Pool(scores);
                    return (day.Percent / 100, Percent(day.Percent), Describe(day));
                }),
                emptyText);

        ProgressChartPoint[] BuildPoints<T>(
            Func<SightReadingSessionSummary, T?> read,
            Func<IEnumerable<T>, (double Height, string Value, string Detail)> pool)
            where T : struct =>
            kindRuns
                .Select(run => (Day: GetDay(run.CompletedAt), Value: read(run)))
                .Where(run => run.Value is not null)
                .GroupBy(run => run.Day, run => run.Value!.Value)
                .OrderBy(day => day.Key)
                .Select(day =>
                {
                    (double height, string value, string detail) = pool(day);
                    return new ProgressChartPoint(
                        GetPosition(day.Key, practiceDays[0], practiceDays[^1]),
                        height,
                        value,
                        $"{DescribeDay(day.Key)}{Separator}{detail}");
                })
                .ToArray();
    }

    /// <summary>The slowest day of any kind of practice, up to the next even number of seconds so half of it is whole too.</summary>
    private double GetMaximumSeconds()
    {
        double slowest = runs
            .GroupBy(run => (Kind: run.GetKind(), Day: GetDay(run.CompletedAt)), GetResponseTimes)
            .Select(day => day.OfType<ResponseTimes>().ToArray())
            .Where(times => times.Length > 0)
            .Select(times => Pool(times).Average / 1000)
            .DefaultIfEmpty(0)
            .Max();
        return Math.Max(2, 2 * Math.Ceiling(slowest / 2));
    }

    private static double GetPosition(DateOnly day, DateOnly first, DateOnly last) =>
        first == last ? 0.5 : (double)(day.DayNumber - first.DayNumber) / (last.DayNumber - first.DayNumber);

    /// <summary>Null when the run timed no note: one graded on the beat is paced by the clock, and an old one never recorded it.</summary>
    private static ResponseTimes? GetResponseTimes(SightReadingSessionSummary run)
    {
        NoteAttemptSummary[] timed = (run.NoteAttempts ?? [])
            .Where(attempt => attempt is { ResponseSampleCount: > 0, TotalResponseMilliseconds: not null })
            .ToArray();
        return timed.Length == 0
            ? null
            : new ResponseTimes(
                timed.Sum(attempt => attempt.TotalResponseMilliseconds!.Value),
                timed.Sum(attempt => attempt.ResponseSampleCount));
    }

    private static SessionScore Pool(IEnumerable<SessionScore> scores) =>
        scores.Aggregate(new SessionScore(0, 0), (sum, score) => new SessionScore(sum.Correct + score.Correct, sum.Total + score.Total));

    private static ResponseTimes Pool(IEnumerable<ResponseTimes> times) =>
        times.Aggregate(new ResponseTimes(0, 0), (sum, time) => new ResponseTimes(sum.Milliseconds + time.Milliseconds, sum.Count + time.Count));

    private DateTimeOffset ToLearnerTime(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, learnerTimeZone);

    private DateOnly GetDay(DateTimeOffset at) => DateOnly.FromDateTime(ToLearnerTime(at).DateTime);

    private string DescribeDay(DateOnly day) => (today.DayNumber - day.DayNumber) switch
    {
        0 => "Today",
        1 => "Yesterday",
        _ => day.ToString(day.Year == today.Year ? "ddd d MMM" : "ddd d MMM yyyy", CultureInfo.InvariantCulture),
    };

    private static string DescribeAxisDay(DateOnly day) => day.ToString("d MMM", CultureInfo.InvariantCulture);

    private static string Describe(SessionScore score) => Invariant($"{score.Correct} of {score.Total}");

    private static string? Describe(SessionScore? score) => score is { } known ? Describe(known) : null;

    private static string Percent(double percent) =>
        Invariant($"{Math.Round(percent, MidpointRounding.AwayFromZero)}%");

    private static string Seconds(double milliseconds) => Invariant($"{milliseconds / 1000:F1} s");

    private static string FormatSeconds(double seconds) => Invariant($"{seconds} s");

    private readonly record struct ResponseTimes(long Milliseconds, int Count)
    {
        internal double Average => (double)Milliseconds / Count;
    }
}
