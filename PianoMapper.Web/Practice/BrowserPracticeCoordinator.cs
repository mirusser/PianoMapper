using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Playback;

namespace PianoMapper.Web.Practice;

internal sealed class BrowserPracticeCoordinator(IBrowserScoreAudio audio, NoteTimeline timeline)
{
    private static readonly IReadOnlyDictionary<ScoreNote, Verdict> NoVerdicts =
        new Dictionary<ScoreNote, Verdict>();

    private readonly BrowserPracticeTimeProvider timeProvider = new();
    private readonly List<PerformedNote> capturedPerformedNotes = [];
    private readonly HashSet<PerformedNote> capturedPerformedNoteIdentities = new(ReferenceEqualityComparer.Instance);
    private PracticeSession? session;
    private Tempo? tempo;
    private int gradedNoteCount;
    private int gradedHeldNoteCount;
    private TimeSpan? gradeAgainAt;
    private IReadOnlyDictionary<ScoreNote, Verdict>? visibleVerdicts;
    private GradingResult? visibleVerdictsResult;
    private NoteReadingMode? visibleVerdictsMode;
    private PracticeSessionState visibleVerdictsState;
    private TimeSpan visibleVerdictsUntil;
    private IReadOnlyList<PlayedBarSpan> playedBarSpans = [];
    private ScorePerformance? playedBarSpansPerformance;
    private GradingResult? playedBarSpansResult;
    private int playedBarSpansNoteCount;
    private int playedBarSpansHeldNoteCount;
    private int playedBarSpansMeasure;
    private GradingResult? summaryResult;
    private TimeSpan summaryUntil;

    internal PracticeSessionState State => session?.State ?? PracticeSessionState.Idle;

    internal TimeSpan PracticeAnchor => session?.PracticeAnchor ?? TimeSpan.Zero;

    internal TimeSpan PerformanceCompletionTime => session?.PerformanceCompletionTime ?? TimeSpan.Zero;

    internal GradingResult? Result { get; private set; }

    /// <summary>
    /// The counts and accuracy of the notes due so far and the extra keys, for the Practice panel; the notes still ahead
    /// are left out, which <see cref="Result"/> counts as missed. Kept until the result changes or the next note is due.
    /// </summary>
    internal GradingSummary? Summary { get; private set; }

    internal bool IsActive => State is PracticeSessionState.CountingIn or PracticeSessionState.Running;

    internal double CursorBeats => session?.CursorBeats ?? 0;

    internal int CountInTicksDue => session?.CountInTicksDue ?? 0;

    internal TimeSpan CurrentTime { get; private set; }

    /// <summary>
    /// Starts a run of <paramref name="score"/> one measure after the audio-clock time <paramref name="startCountIn"/>
    /// returns: the first count-in click, which it starts. It is asked for last, as preparing a long score takes longer
    /// than the click is scheduled ahead.
    /// </summary>
    internal async ValueTask StartAsync(
        Score score,
        GradingOptions gradingOptions,
        Func<CancellationToken, ValueTask<TimeSpan>> startCountIn,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(gradingOptions);
        ArgumentNullException.ThrowIfNull(startCountIn);
        await audio.StopScoreAsync(cancellationToken);
        capturedPerformedNotes.Clear();
        capturedPerformedNoteIdentities.Clear();
        var newSession = new PracticeSession(score, timeProvider, gradingOptions);
        TimeSpan startTime = await startCountIn(cancellationToken);
        CurrentTime = startTime;
        timeProvider.SetTime(startTime);
        session = newSession;
        tempo = score.Tempo;
        session.Start(startTime);
        Result = null;
        Summary = null;
    }

    /// <summary>
    /// Plays the notes of <paramref name="staff"/> in <paramref name="score"/> along with the run started last, from its
    /// first beat on the run's clock and as score playback sounds them, at <paramref name="volume"/> from 0 to 1. They are
    /// not graded, and they stop when the run is aborted or started again.
    /// </summary>
    internal ValueTask PlayAccompanimentAsync(
        Score score,
        Staff staff,
        double volume = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        // The learner can abort while the run's click is still being started, before this is asked for.
        if (!IsActive)
        {
            return ValueTask.CompletedTask;
        }

        BrowserScoreAudioEvent[] events =
        [
            .. ScorePlayback.CreateSchedule(score, PracticeAnchor)
                .Where(scheduledEvent => scheduledEvent.Event.Staff == staff)
                .Select((scheduledEvent, index) => new BrowserScoreAudioEvent(
                    $"accompaniment-{index}",
                    scheduledEvent.Event.Pitch.Frequency,
                    scheduledEvent.DueTime,
                    scheduledEvent.Duration)),
        ];
        return audio.ScheduleScoreAsync(events, volume, cancellationToken);
    }

    internal async ValueTask UpdateAsync(CancellationToken cancellationToken = default)
    {
        if (session is null || State == PracticeSessionState.Idle)
        {
            return;
        }

        TimeSpan currentTime = await audio.GetCurrentTimeAsync(cancellationToken);
        CurrentTime = currentTime;
        timeProvider.SetTime(currentTime);
        CapturePerformedNotes(currentTime);
        PracticeSessionState previousState = State;
        session.Update(capturedPerformedNotes);
        if (State is not (PracticeSessionState.Running or PracticeSessionState.Finished))
        {
            return;
        }

        // Grading the whole score is too costly for every tick, and a result only changes when a key is pressed or a held
        // key crosses a hold limit. A release changes nothing graded so far; it only stops its key reaching the next limit.
        int heldNoteCount = capturedPerformedNotes.Count(note => note.ReleaseTime is null);
        if (Result is null || previousState != State || gradedNoteCount != capturedPerformedNotes.Count ||
            currentTime >= gradeAgainAt)
        {
            Result = session.Grade(capturedPerformedNotes);
            gradedNoteCount = capturedPerformedNotes.Count;
            ScheduleNextGrade(session, Result, currentTime);
        }
        else if (heldNoteCount != gradedHeldNoteCount)
        {
            ScheduleNextGrade(session, Result, currentTime);
        }

        gradedHeldNoteCount = heldNoteCount;
        if (!ReferenceEquals(summaryResult, Result) || currentTime >= summaryUntil)
        {
            Summary = session.SummarizeDueVerdicts(Result);
            summaryResult = Result;
            summaryUntil = session.GetNextVerdictDueTime() ?? TimeSpan.MaxValue;
        }
    }

    private void ScheduleNextGrade(PracticeSession practiceSession, GradingResult result, TimeSpan currentTime)
    {
        gradeAgainAt = practiceSession.GetNextHoldVerdictChange(result);
        foreach (PerformedNote note in capturedPerformedNotes)
        {
            if (note.StartTime > currentTime && (gradeAgainAt is null || note.StartTime < gradeAgainAt))
            {
                gradeAgainAt = note.StartTime;
            }
        }
    }

    private void CapturePerformedNotes(TimeSpan currentTime)
    {
        IReadOnlyList<PerformedNote> snapshot = timeline.Snapshot(currentTime);
        foreach (PerformedNote note in snapshot)
        {
            if (capturedPerformedNoteIdentities.Add(note))
            {
                capturedPerformedNotes.Add(note);
            }
        }
    }

    internal int DuePromptCount => session?.DuePromptCount ?? 0;

    /// <summary>The run's entrances (a chord is one), which <see cref="DuePromptCount"/> counts up to.</summary>
    internal int PromptCount => session?.PromptCount ?? 0;

    /// <summary>
    /// The verdicts due to be shown. They are kept until the result, the mode or the state changes or the next note becomes
    /// due, as building them goes through the whole score and the page asks for them on every tick.
    /// </summary>
    internal IReadOnlyDictionary<ScoreNote, Verdict> GetVisibleVerdicts(NoteReadingMode? mode = null)
    {
        if (session is null || Result is null)
        {
            return NoVerdicts;
        }

        if (visibleVerdicts is null || !ReferenceEquals(visibleVerdictsResult, Result) || visibleVerdictsMode != mode ||
            visibleVerdictsState != State || CurrentTime >= visibleVerdictsUntil)
        {
            visibleVerdicts = MapVisibleVerdicts(session.BuildVisibleVerdicts(Result), mode);
            visibleVerdictsResult = Result;
            visibleVerdictsMode = mode;
            visibleVerdictsState = State;
            visibleVerdictsUntil = session.GetNextVerdictDueTime() ?? TimeSpan.MaxValue;
        }

        return visibleVerdicts;
    }

    internal IReadOnlyList<Pitch> GetNextPitches() => session?.GetNextPitches() ?? [];

    /// <summary>
    /// The keys pressed so far in a running or finished run, as played bars on the measures of <paramref name="performance"/>.
    /// They are kept until a key is pressed or released, the grading changes or the cursor enters another measure (where a
    /// held key's bar goes on), as building them goes through every key and the page asks for them on every tick.
    /// </summary>
    internal IReadOnlyList<PlayedBarSpan> GetPlayedBarSpans(ScorePerformance performance)
    {
        if (tempo is not { } runTempo || State is not (PracticeSessionState.Running or PracticeSessionState.Finished))
        {
            return [];
        }

        int playedMeasure = FindPlayedMeasure(performance, MusicalTime.DurationToBeats(CurrentTime - PracticeAnchor, runTempo));
        if (!ReferenceEquals(playedBarSpansPerformance, performance) || !ReferenceEquals(playedBarSpansResult, Result) ||
            playedBarSpansNoteCount != capturedPerformedNotes.Count || playedBarSpansHeldNoteCount != gradedHeldNoteCount ||
            playedBarSpansMeasure != playedMeasure)
        {
            playedBarSpans = PlayedBarSpans.Create(
                performance, runTempo, PracticeAnchor, CurrentTime, capturedPerformedNotes, Result);
            playedBarSpansPerformance = performance;
            playedBarSpansResult = Result;
            playedBarSpansNoteCount = capturedPerformedNotes.Count;
            playedBarSpansHeldNoteCount = gradedHeldNoteCount;
            playedBarSpansMeasure = playedMeasure;
        }

        return playedBarSpans;
    }

    // The played measure the clock is in; a barline itself still belongs to the measure it ends, as a held key's bar does.
    // Found by halving, as the page asks on every tick.
    private static int FindPlayedMeasure(ScorePerformance performance, double playedBeats)
    {
        IReadOnlyList<double> measureStarts = performance.PlayedMeasureStartBeats;
        int low = 0;
        int high = measureStarts.Count - 1;
        while (low < high)
        {
            int middle = low + ((high - low + 1) / 2);
            if (measureStarts[middle] < playedBeats)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    internal async ValueTask AbortAsync(CancellationToken cancellationToken = default)
    {
        session?.Abort();
        Result = null;
        Summary = null;
        capturedPerformedNotes.Clear();
        capturedPerformedNoteIdentities.Clear();
        await audio.StopScoreAsync(cancellationToken);
    }

    private static IReadOnlyDictionary<ScoreNote, Verdict> MapVisibleVerdicts(
        IReadOnlyDictionary<ScoreNote, Verdict> verdicts,
        NoteReadingMode? mode) =>
        mode is { } runMode
            ? verdicts.ToDictionary(pair => pair.Key, pair => PlayAlongResultMapper.MapVerdict(pair.Value, runMode))
            : verdicts;
}
