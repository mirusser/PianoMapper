using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Playback;

namespace PianoMapper.Web.Practice;

internal sealed class BrowserPracticeCoordinator(IBrowserScoreAudio audio, NoteTimeline timeline)
{
    private static readonly IReadOnlyDictionary<ScoreNote, Verdict> NoVerdicts =
        new Dictionary<ScoreNote, Verdict>();
    private static readonly TimeSpan SchedulingLead = TimeSpan.FromMilliseconds(50);

    private readonly BrowserPracticeTimeProvider timeProvider = new();
    private readonly List<PerformedNote> capturedPerformedNotes = [];
    private readonly HashSet<PerformedNote> capturedPerformedNoteIdentities = new(ReferenceEqualityComparer.Instance);
    private PracticeSession? session;
    private int gradedNoteCount;
    private TimeSpan? gradeAgainAt;

    internal PracticeSessionState State => session?.State ?? PracticeSessionState.Idle;

    internal TimeSpan PracticeAnchor => session?.PracticeAnchor ?? TimeSpan.Zero;

    internal TimeSpan PerformanceCompletionTime => session?.PerformanceCompletionTime ?? TimeSpan.Zero;

    internal GradingResult? Result { get; private set; }

    internal bool IsActive => State is PracticeSessionState.CountingIn or PracticeSessionState.Running;

    internal double CursorBeats => session?.CursorBeats ?? 0;

    internal int CountInTicksDue => session?.CountInTicksDue ?? 0;

    internal TimeSpan CurrentTime { get; private set; }

    internal ValueTask StartAsync(Score score, CancellationToken cancellationToken = default) =>
        StartAsync(score, new GradingOptions(), cancellationToken);

    internal async ValueTask StartAsync(
        Score score,
        GradingOptions gradingOptions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(gradingOptions);
        await audio.StopScoreAsync(cancellationToken);
        capturedPerformedNotes.Clear();
        capturedPerformedNoteIdentities.Clear();
        TimeSpan startTime = await audio.GetCurrentTimeAsync(cancellationToken) + SchedulingLead;
        CurrentTime = startTime;
        timeProvider.SetTime(startTime);
        session = new PracticeSession(score, timeProvider, gradingOptions);
        session.Start(startTime);
        Result = null;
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
        if (State is PracticeSessionState.Running or PracticeSessionState.Finished &&
            (Result is null || previousState != State || gradedNoteCount != capturedPerformedNotes.Count ||
                currentTime >= gradeAgainAt))
        {
            Result = session.Grade(capturedPerformedNotes);
            gradedNoteCount = capturedPerformedNotes.Count;
            gradeAgainAt = null;
            foreach (PerformedNote note in capturedPerformedNotes)
            {
                if (note.StartTime > currentTime)
                {
                    if (gradeAgainAt is null || note.StartTime < gradeAgainAt)
                    {
                        gradeAgainAt = note.StartTime;
                    }
                }
                else if (note.ReleaseTime is null)
                {
                    // A held note's grade can change when its duration crosses a threshold or it is released.
                    gradeAgainAt = currentTime;
                    break;
                }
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

    internal IReadOnlyDictionary<ScoreNote, Verdict> GetVisibleVerdicts(NoteReadingMode? mode = null) =>
        session is not null && Result is not null
            ? MapVisibleVerdicts(session.BuildVisibleVerdicts(Result), mode)
            : NoVerdicts;

    internal IReadOnlyList<Pitch> GetNextPitches() => session?.GetNextPitches() ?? [];

    internal async ValueTask AbortAsync(CancellationToken cancellationToken = default)
    {
        session?.Abort();
        Result = null;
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
