using PianoMapper.Music;

namespace PianoMapper.Practice;

public sealed class PracticeSession
{
    private const double BeatComparisonTolerance = 1e-9;

    private readonly Score score;
    private readonly TimeProvider timeProvider;
    private readonly GradingOptions gradingOptions;
    private readonly IReadOnlyList<ScoreEvent> expectedEvents;
    private readonly ExpectedNotes expectedNotes;
    private readonly TimeSpan countInDuration;
    private readonly TimeSpan performanceDuration;
    private readonly TimeSpan maximumPerformanceDuration;

    private long startTimestamp;
    private TimeSpan clockOrigin;

    public PracticeSession(Score score, TimeProvider timeProvider, GradingOptions? gradingOptions = null)
    {
        this.score = score;
        this.timeProvider = timeProvider;
        this.gradingOptions = GradingOptions.ForScore(gradingOptions ?? new GradingOptions(), score);
        expectedEvents = ScoreDerivation.Flatten(score);
        expectedNotes = new ExpectedNotes(
            expectedEvents, score.Tempo, this.gradingOptions, ScoreDerivation.GetGraceNotes(score));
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
        // Until the last note has closed, a key may still be a late one of the piece.
        if (elapsed >= countInDuration + performanceDuration + gradingOptions.OnsetTolerance &&
            elapsed >= countInDuration + expectedNotes.LastClosing &&
            CanFinish(performedNotes ?? []))
        {
            State = PracticeSessionState.Finished;
        }
        else if (elapsed >= countInDuration)
        {
            State = PracticeSessionState.Running;
        }
    }

    /// <summary>
    /// The beats a metronome clicks for this run: those of the count-in, then the score's own (see
    /// <see cref="ScoreMeters.GetMetronomeSections"/>).
    /// </summary>
    public IReadOnlyList<MetronomeSection> GetMetronomeSections()
    {
        TimeSpan countInStart = PracticeAnchor - countInDuration;
        var countIn = new MetronomeSection(countInStart, new MetronomeGrid(countInStart, score.Tempo, score.TimeSignature));
        return ScoreMeters.GetMetronomeSections(score, PracticeAnchor, countIn);
    }

    public GradingResult Grade(IReadOnlyList<PerformedNote> performedNotes)
    {
        var sessionNotes = GetSessionNotes(performedNotes);
        return Grader.Grade(expectedNotes, sessionNotes, PracticeAnchor, CurrentTime, gradingOptions);
    }

    /// <summary>When a key held in <paramref name="result"/> next changes its verdict; see <see cref="Grader.GetNextHoldVerdictChange"/>.</summary>
    public TimeSpan? GetNextHoldVerdictChange(GradingResult result) =>
        Grader.GetNextHoldVerdictChange(result, score.Tempo, CurrentTime, gradingOptions);

    public IReadOnlyList<PerformedNote> GetSessionNotes(IReadOnlyList<PerformedNote> performedNotes)
    {
        ArgumentNullException.ThrowIfNull(performedNotes);
        TimeSpan earliestIncludedOnset = PracticeAnchor + expectedNotes.EarliestKey;
        return performedNotes
            .Where(note => note.StartTime >= earliestIncludedOnset && note.StartTime <= CurrentTime)
            .ToArray();
    }

    /// <summary>Whether the cursor has moved past the onset of <paramref name="expected"/>, so the notes to play next are later ones.</summary>
    public bool HasPassed(ScoreEvent expected) =>
        State == PracticeSessionState.Finished ||
        CurrentTime >= PracticeAnchor + MusicalTime.BeatsToDuration(expected.OnsetBeats, score.Tempo) + gradingOptions.OnsetTolerance;

    /// <summary>
    /// When the next verdict in <paramref name="result"/> that is not shown yet is due, so the verdicts to show stay the same
    /// until then; null when none is left.
    /// </summary>
    public TimeSpan? GetNextVerdictDueTime(GradingResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (State == PracticeSessionState.Finished)
        {
            return null;
        }

        TimeSpan? next = null;
        for (int index = 0; index < expectedEvents.Count; index++)
        {
            TimeSpan dueTime = PracticeAnchor + GetVerdictDueOffset(index, result.Events[index].Verdict);
            if (dueTime > CurrentTime && (next is null || dueTime < next))
            {
                next = dueTime;
            }
        }

        return next;
    }

    /// <summary>The number of score entrances (a chord is one) the cursor has passed, for live play-along progress.</summary>
    public int DuePromptCount => ScoreDerivation.GroupByOnset(expectedEvents)
        .Count(prompt => prompt.All(HasPassed));

    /// <summary>
    /// The pitches of the chord to play next: the earliest onset the cursor has not passed yet (see <see cref="HasPassed"/>).
    /// Empty while idle, once finished, or when it has passed them all.
    /// </summary>
    public IReadOnlyList<Pitch> GetNextPitches()
    {
        if (State is PracticeSessionState.Idle or PracticeSessionState.Finished)
        {
            return [];
        }

        ScoreEvent[] upcomingEvents = expectedEvents.Where(expected => !HasPassed(expected)).ToArray();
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

    /// <summary>
    /// The verdicts to show so far: a right key's as soon as it is pressed, a wrong key's once its note's onset has passed,
    /// and a missed note's when the note closes (see <see cref="ExpectedNotes"/>).
    /// </summary>
    public IReadOnlyDictionary<ScoreNote, Verdict> BuildVisibleVerdicts(GradingResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var verdicts = new Dictionary<ScoreNote, Verdict>();
        for (int index = 0; index < expectedEvents.Count; index++)
        {
            Verdict verdict = result.Events[index].Verdict;
            if (!IsVerdictDue(index, verdict))
            {
                continue;
            }

            foreach (var sourceNote in expectedEvents[index].SourceNotes)
            {
                verdicts.TryAdd(sourceNote, verdict);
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
        int dueExpectedCount = 0;
        for (int index = 0; index < result.Events.Count; index++)
        {
            Verdict verdict = result.Events[index].Verdict;
            if (index < expectedEvents.Count)
            {
                if (!IsVerdictDue(index, verdict))
                {
                    continue;
                }

                dueExpectedCount++;
            }

            counts[verdict]++;
        }

        double accuracy = dueExpectedCount == 0 ? 100.0 : 100.0 * counts[Verdict.Correct] / dueExpectedCount;
        return new GradingSummary(accuracy, counts);
    }

    public void Abort()
    {
        State = PracticeSessionState.Idle;
    }

    // Grade lists the expected notes first, in the order of expectedEvents, so index is a note's place in both.
    private bool IsVerdictDue(int index, Verdict verdict) =>
        State == PracticeSessionState.Finished || CurrentTime >= PracticeAnchor + GetVerdictDueOffset(index, verdict);

    private TimeSpan GetVerdictDueOffset(int index, Verdict verdict) => verdict switch
    {
        Verdict.Missed => expectedNotes.GetClosing(index),
        // The right key may still come, which makes the wrong one an extra.
        Verdict.WrongPitch => expectedNotes.GetOnset(index) + gradingOptions.OnsetTolerance,
        _ => expectedNotes.EarliestKey,
    };

    private TimeSpan GetElapsedTime() =>
        State == PracticeSessionState.Idle ? TimeSpan.Zero : timeProvider.GetElapsedTime(startTimestamp);

    private bool CanFinish(IReadOnlyList<PerformedNote> performedNotes) =>
        !gradingOptions.GradeDuration ||
        GetElapsedTime() >= countInDuration + maximumPerformanceDuration + gradingOptions.OnsetTolerance ||
        !GetSessionNotes(performedNotes).Any(note => note.ReleaseTime is null);
}
