using PianoMapper.Music;

namespace PianoMapper.Practice;

public sealed class PracticeSession
{
    private const double BeatComparisonTolerance = 1e-9;

    private readonly Score score;
    private readonly TimeProvider timeProvider;
    private readonly GradingOptions gradingOptions;
    private readonly IReadOnlyList<ScoreEvent> expectedEvents;
    private readonly TimeSpan countInDuration;
    private readonly TimeSpan performanceDuration;
    private readonly TimeSpan maximumPerformanceDuration;
    // How long after the anchor each expected note's verdict is due, in the order of expectedEvents. That order is by onset,
    // so these only grow, and the verdicts due at any time are the ones at the start.
    private readonly TimeSpan[] verdictDueOffsets;

    private long startTimestamp;
    private TimeSpan clockOrigin;

    public PracticeSession(Score score, TimeProvider timeProvider, GradingOptions? gradingOptions = null)
    {
        this.score = score;
        this.timeProvider = timeProvider;
        this.gradingOptions = gradingOptions ?? new GradingOptions();
        expectedEvents = ScoreDerivation.Flatten(score);
        countInDuration = MusicalTime.BeatsToDuration(score.TimeSignature.Numerator, score.Tempo);
        double totalBeats = expectedEvents.Count == 0
            ? 0
            : expectedEvents.Max(scoreEvent => scoreEvent.OnsetBeats + scoreEvent.DurationBeats);
        performanceDuration = MusicalTime.BeatsToDuration(totalBeats, score.Tempo);
        double maximumDurationBeats = expectedEvents.Count == 0
            ? 0
            : expectedEvents.Max(scoreEvent => scoreEvent.OnsetBeats +
                (scoreEvent.DurationBeats * this.gradingOptions.MaximumDurationRatio));
        maximumPerformanceDuration = MusicalTime.BeatsToDuration(maximumDurationBeats, score.Tempo);
        verdictDueOffsets = [.. expectedEvents.Select(GetVerdictDueOffset)];
        PromptCount = ScoreDerivation.GroupByOnset(expectedEvents).Count();
    }

    public PracticeSessionState State { get; private set; } = PracticeSessionState.Idle;

    public TimeSpan PracticeAnchor { get; private set; }

    /// <summary>The audio-clock instant at which the score's last expected note finishes.</summary>
    public TimeSpan PerformanceCompletionTime => PracticeAnchor + performanceDuration;

    public int CountInTicksDue
    {
        get
        {
            if (State == PracticeSessionState.Idle)
            {
                return 0;
            }

            double elapsedBeats = MusicalTime.DurationToBeats(GetElapsedTime(), score.Tempo);
            return Math.Clamp((int)Math.Floor(elapsedBeats) + 1, 0, score.TimeSignature.Numerator);
        }
    }

    public double CursorBeats => State switch
    {
        PracticeSessionState.Running or PracticeSessionState.Finished => Math.Clamp(
            MusicalTime.DurationToBeats(CurrentTime - PracticeAnchor, score.Tempo),
            0,
            MusicalTime.DurationToBeats(performanceDuration, score.Tempo)),
        _ => 0,
    };

    public TimeSpan CurrentTime => clockOrigin + GetElapsedTime();

    public void Start(TimeSpan currentClockTime)
    {
        clockOrigin = currentClockTime;
        startTimestamp = timeProvider.GetTimestamp();
        PracticeAnchor = currentClockTime + countInDuration;
        State = PracticeSessionState.CountingIn;
    }

    public void Update(IReadOnlyList<PerformedNote>? performedNotes = null)
    {
        if (State == PracticeSessionState.Idle || State == PracticeSessionState.Finished)
        {
            return;
        }

        TimeSpan elapsed = GetElapsedTime();
        if (elapsed >= countInDuration + performanceDuration + gradingOptions.OnsetTolerance &&
            CanFinish(performedNotes ?? []))
        {
            State = PracticeSessionState.Finished;
        }
        else if (elapsed >= countInDuration)
        {
            State = PracticeSessionState.Running;
        }
    }

    public GradingResult Grade(IReadOnlyList<PerformedNote> performedNotes)
    {
        var sessionNotes = GetSessionNotes(performedNotes);
        return Grader.Grade(
            expectedEvents,
            score.Tempo,
            sessionNotes,
            PracticeAnchor,
            CurrentTime,
            gradingOptions);
    }

    /// <summary>When a key held in <paramref name="result"/> next changes its verdict; see <see cref="Grader.GetNextHoldVerdictChange"/>.</summary>
    public TimeSpan? GetNextHoldVerdictChange(GradingResult result) =>
        Grader.GetNextHoldVerdictChange(result, score.Tempo, CurrentTime, gradingOptions);

    public IReadOnlyList<PerformedNote> GetSessionNotes(IReadOnlyList<PerformedNote> performedNotes)
    {
        ArgumentNullException.ThrowIfNull(performedNotes);
        TimeSpan earliestIncludedOnset = PracticeAnchor - gradingOptions.OnsetTolerance;
        return performedNotes
            .Where(note => note.StartTime >= earliestIncludedOnset && note.StartTime <= CurrentTime)
            .ToArray();
    }

    public bool IsVerdictDue(ScoreEvent expected) =>
        State == PracticeSessionState.Finished || CurrentTime >= PracticeAnchor + GetVerdictDueOffset(expected);

    /// <summary>
    /// When the next expected note that is not due yet becomes due (see <see cref="IsVerdictDue"/>), so the verdicts to show
    /// stay the same until then; null when none is left.
    /// </summary>
    public TimeSpan? GetNextVerdictDueTime()
    {
        if (State == PracticeSessionState.Finished)
        {
            return null;
        }

        int index = GetDueVerdictCount();
        return index < verdictDueOffsets.Length ? PracticeAnchor + verdictDueOffsets[index] : null;
    }

    /// <summary>The number of score entrances (a chord is one), the total <see cref="DuePromptCount"/> counts up to.</summary>
    public int PromptCount { get; }

    /// <summary>The number of score entrances whose onset window has closed, for live play-along progress.</summary>
    public int DuePromptCount => ScoreDerivation.GroupByOnset(expectedEvents)
        .Count(prompt => prompt.All(IsVerdictDue));

    /// <summary>
    /// The pitches of the chord to play next: the earliest onset whose grading window has not closed yet (the same
    /// window <see cref="IsVerdictDue"/> uses). Empty while idle, once finished, or when every window has closed.
    /// </summary>
    public IReadOnlyList<Pitch> GetNextPitches()
    {
        if (State is PracticeSessionState.Idle or PracticeSessionState.Finished)
        {
            return [];
        }

        ScoreEvent[] upcomingEvents = expectedEvents.Where(expected => !IsVerdictDue(expected)).ToArray();
        if (upcomingEvents.Length == 0)
        {
            return [];
        }

        double nextOnsetBeats = upcomingEvents.Min(expected => expected.OnsetBeats);
        return upcomingEvents
            .Where(expected => expected.OnsetBeats - nextOnsetBeats <= BeatComparisonTolerance)
            .Select(expected => expected.Pitch)
            .Distinct()
            .OrderBy(pitch => pitch.MidiNumber)
            .ToArray();
    }

    public IReadOnlyDictionary<ScoreNote, Verdict> BuildVisibleVerdicts(GradingResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var verdicts = new Dictionary<ScoreNote, Verdict>();
        int dueVerdictCount = State == PracticeSessionState.Finished ? expectedEvents.Count : GetDueVerdictCount();
        for (int index = 0; index < result.Events.Count; index++)
        {
            GradedEvent gradedEvent = result.Events[index];
            if (gradedEvent.Expected is not { } expected)
            {
                continue;
            }

            if (!IsDue(index, expected, dueVerdictCount))
            {
                continue;
            }

            foreach (var sourceNote in expected.SourceNotes)
            {
                verdicts.TryAdd(sourceNote, gradedEvent.Verdict);
            }
        }

        return verdicts;
    }

    /// <summary>
    /// The verdict counts and accuracy of the expected notes whose verdicts are due (the ones <see cref="BuildVisibleVerdicts"/>
    /// shows) and of every extra key, so the notes still ahead in a running practice do not count as missed.
    /// </summary>
    public GradingSummary SummarizeDueVerdicts(GradingResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var counts = Enum.GetValues<Verdict>().ToDictionary(verdict => verdict, _ => 0);
        int dueVerdictCount = State == PracticeSessionState.Finished ? expectedEvents.Count : GetDueVerdictCount();
        int dueExpectedCount = 0;
        for (int index = 0; index < result.Events.Count; index++)
        {
            GradedEvent gradedEvent = result.Events[index];
            if (gradedEvent.Expected is { } expected)
            {
                if (!IsDue(index, expected, dueVerdictCount))
                {
                    continue;
                }

                dueExpectedCount++;
            }

            counts[gradedEvent.Verdict]++;
        }

        double accuracy = dueExpectedCount == 0 ? 100.0 : 100.0 * counts[Verdict.Correct] / dueExpectedCount;
        return new GradingSummary(accuracy, counts);
    }

    public void Abort()
    {
        State = PracticeSessionState.Idle;
    }

    // Grade lists the expected notes first, in their order, so a note's place tells whether it is due.
    private bool IsDue(int resultIndex, ScoreEvent expected, int dueVerdictCount) =>
        resultIndex < expectedEvents.Count && ReferenceEquals(expected, expectedEvents[resultIndex])
            ? resultIndex < dueVerdictCount
            : IsVerdictDue(expected);

    private TimeSpan GetVerdictDueOffset(ScoreEvent expected) =>
        MusicalTime.BeatsToDuration(expected.OnsetBeats, score.Tempo) + gradingOptions.OnsetTolerance;

    // The number of expected notes, from the first, whose verdicts are due: the first offset not reached yet.
    private int GetDueVerdictCount()
    {
        TimeSpan elapsed = CurrentTime - PracticeAnchor;
        int low = 0;
        int high = verdictDueOffsets.Length;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (verdictDueOffsets[middle] <= elapsed)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private TimeSpan GetElapsedTime() =>
        State == PracticeSessionState.Idle ? TimeSpan.Zero : timeProvider.GetElapsedTime(startTimestamp);

    private bool CanFinish(IReadOnlyList<PerformedNote> performedNotes) =>
        !gradingOptions.GradeDuration ||
        GetElapsedTime() >= countInDuration + maximumPerformanceDuration + gradingOptions.OnsetTolerance ||
        !GetSessionNotes(performedNotes).Any(note => note.ReleaseTime is null);
}
