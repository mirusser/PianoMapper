using System.Collections.Immutable;
using PianoMapper.Music;

namespace PianoMapper.Practice;

public sealed class NoteReadingSession
{
    private const double BeatComparisonTolerance = 1e-9;
    private static readonly TimeSpan DefaultTimingTolerance = TimeSpan.FromMilliseconds(60);

    /// <summary>
    /// How far a release may stray from the written duration, as a fraction of that duration. Players routinely lift
    /// a key slightly early, so judging a release as tightly as an onset (a fixed +/-60 ms) flags normal playing.
    /// The release window is <c>max(onset tolerance, 25% of the written duration)</c>: long notes get a
    /// proportionally forgiving window, and very short notes never get less than the onset tolerance.
    /// </summary>
    private const double ReleaseToleranceRatio = 0.25;

    private readonly TimeProvider timeProvider;
    private readonly HashSet<int> matchedMidiNumbers = [];
    private readonly Dictionary<int, HoldAttempt> activeHolds = [];
    private readonly Dictionary<int, int> matchedEventMidiByPressedKey = [];
    private readonly List<(int KeyMidiNumber, NoteReadingPress Press)> recentPresses = [];
    private IReadOnlyList<Step> steps = [];
    private readonly Dictionary<ScoreNote, Verdict> mutableVerdicts = [];
    private IReadOnlyDictionary<ScoreNote, Verdict> verdicts = new Dictionary<ScoreNote, Verdict>();
    private IReadOnlySet<ScoreNote> expectedNotes = new HashSet<ScoreNote>();
    private IReadOnlyList<NoteReadingPromptResult> promptResults = [];
    private Tempo? tempo;
    private int beatsPerPulse = 1;
    private NoteReadingMode mode = NoteReadingMode.PitchAndOrder;
    private GradedAxes gradedAxes = GradedAxes.Pitch;
    private TimeSpan timingTolerance = DefaultTimingTolerance;
    private TimeSpan? rhythmAnchor;
    private long runningBeatOffset;
    private long startTimestamp;
    private long? firstAttemptTimestamp;
    private TimeSpan completedElapsedTime;
    private int stepIndex;
    private double? heldOnsetBeats;
    private int completedPromptCount;
    private TimeSpan? lastAttackCompletedAt;
    private double lastNoteEndBeats;

    public NoteReadingSession(TimeProvider? timeProvider = null)
    {
        this.timeProvider = timeProvider ?? TimeProvider.System;
    }

    public IReadOnlyDictionary<ScoreNote, Verdict> Verdicts => verdicts;

    public IReadOnlySet<ScoreNote> ExpectedNotes => expectedNotes;

    public IReadOnlyList<NoteReadingPromptResult> PromptResults => promptResults;

    /// <summary>
    /// The audio-clock time beat zero of the score is graded against: the explicit anchor given to <c>Reset</c>, or,
    /// without one, the moment the first correct attack of an onset-graded mode fixed it (that note's own time minus
    /// its onset). Null until then, and for modes that do not grade onset unless an explicit anchor was given. It never
    /// moves afterwards: a key is graded against the pulse of this grid nearest to where its note belongs, so a click
    /// started on the anchor and the grading stay one grid however far off the beat the learner plays.
    /// </summary>
    public TimeSpan? RhythmAnchor => rhythmAnchor;

    public double? CurrentOnsetBeats => stepIndex < steps.Count
        ? steps[stepIndex].OnsetBeats
        : null;

    public NoteReadingCursor? PracticeCursor
    {
        get
        {
            if (mode != NoteReadingMode.PitchAndHoldWithCursor || IsComplete)
            {
                return null;
            }

            if (stepIndex == 0)
            {
                double firstOnset = steps[0].OnsetBeats;
                return new NoteReadingCursor(firstOnset, firstOnset, StartedAt: null);
            }

            return new NoteReadingCursor(
                steps[stepIndex - 1].OnsetBeats,
                CurrentOnsetBeats ?? lastNoteEndBeats,
                lastAttackCompletedAt);
        }
    }

    /// <summary>
    /// Where the learner is: the prompt just played while a right key is still held, until the next key goes down, right or
    /// wrong; otherwise the prompt to play (<see cref="CurrentOnsetBeats"/>).
    /// </summary>
    public double? ActiveOnsetBeats => heldOnsetBeats ?? CurrentOnsetBeats;

    /// <summary>The pitches still to be attacked in the current prompt, excluding notes held from earlier prompts.</summary>
    public IReadOnlyList<Pitch> CurrentPromptPitches => stepIndex < steps.Count
        ? [.. steps[stepIndex].Events
            .Where(scoreEvent => !matchedMidiNumbers.Contains(scoreEvent.Pitch.MidiNumber))
            .Select(scoreEvent => scoreEvent.Pitch).Distinct()]
        : [];

    /// <summary>
    /// The right keys held now, and those released since the latest right key went down, oldest first. Every mode records
    /// them, graded holds or not, so the learner can be shown how long a key was held against its written length.
    /// </summary>
    public IReadOnlyList<NoteReadingPress> RecentPresses => [.. recentPresses.Select(item => item.Press)];

    public int PromptCount => steps.Count;

    public int CompletedPromptCount => completedPromptCount;

    public int FirstTryCorrectCount { get; private set; }

    public int WrongAttemptCount { get; private set; }

    /// <summary>Wrong-key attempts. Together with <see cref="TimingMistakeCount"/> this partitions <see cref="WrongAttemptCount"/>.</summary>
    public int PitchMistakeCount { get; private set; }

    /// <summary>Right-key attempts graded early, late, too short or too long.</summary>
    public int TimingMistakeCount { get; private set; }

    public double FirstTryAccuracyPercent => CompletedPromptCount == 0
        ? 0
        : 100.0 * FirstTryCorrectCount / CompletedPromptCount;

    public bool IsComplete => stepIndex >= PromptCount && completedPromptCount >= PromptCount;

    public TimeSpan ElapsedTime => PromptCount == 0
        ? TimeSpan.Zero
        : IsComplete
            ? completedElapsedTime
            : GetFairElapsedTime();

    public void Reset(Score? score) =>
        Reset(score, NoteReadingMode.PitchAndOrder, DefaultTimingTolerance);

    /// <param name="explicitRhythmAnchor">
    /// The audio-clock time, in the same time domain as the <c>eventTime</c> passed to <see cref="Check(Pitch, TimeSpan)"/>,
    /// that beat zero of the score should be graded against (e.g. a clock that something else owns). When supplied, the
    /// very first prompt's onset is graded as early/on-time/late against it, exactly like every later prompt. When
    /// omitted (the default), the existing lazy behavior is unchanged: the anchor is derived from the first played
    /// event's own time, so that first prompt always grades as on-time.
    /// </param>
    public void Reset(
        Score? score,
        NoteReadingMode noteReadingMode,
        TimeSpan noteTimingTolerance,
        TimeSpan? explicitRhythmAnchor = null)
    {
        if (noteTimingTolerance < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(noteTimingTolerance));
        }

        if (!Enum.IsDefined(noteReadingMode))
        {
            throw new ArgumentOutOfRangeException(nameof(noteReadingMode));
        }

        mode = noteReadingMode;
        gradedAxes = noteReadingMode.GetGradedAxes();
        timingTolerance = noteTimingTolerance;
        tempo = score?.Tempo;
        beatsPerPulse = score is null
            ? 1
            : new MetronomeGrid(TimeSpan.Zero, score.Tempo, score.TimeSignature).BeatsPerGroup;
        rhythmAnchor = explicitRhythmAnchor;
        runningBeatOffset = 0;
        steps = BuildSteps(score);
        lastNoteEndBeats = mode == NoteReadingMode.PitchAndHoldWithCursor && steps.Count > 0
            ? steps.SelectMany(step => step.Events).Max(scoreEvent => scoreEvent.OnsetBeats + scoreEvent.DurationBeats)
            : 0;
        mutableVerdicts.Clear();
        PublishVerdicts();
        matchedMidiNumbers.Clear();
        matchedEventMidiByPressedKey.Clear();
        recentPresses.Clear();
        heldOnsetBeats = null;
        activeHolds.Clear();
        stepIndex = 0;
        completedPromptCount = 0;
        FirstTryCorrectCount = 0;
        WrongAttemptCount = 0;
        PitchMistakeCount = 0;
        TimingMistakeCount = 0;
        lastAttackCompletedAt = null;
        startTimestamp = timeProvider.GetTimestamp();
        firstAttemptTimestamp = null;
        completedElapsedTime = TimeSpan.Zero;
        UpdateExpectedNotes();
        PublishPromptResults();
    }

    public CheckResult Check(Pitch pitch) =>
        Check(pitch, GetSessionElapsedTime());

    public CheckResult Check(Pitch pitch, TimeSpan eventTime)
    {
        firstAttemptTimestamp ??= timeProvider.GetTimestamp();
        heldOnsetBeats = null;

        if (stepIndex >= steps.Count)
        {
            if (IsGraceNote(pitch))
            {
                return new CheckResult(IsCorrect: false, DidAdvance: false, IsComplete: IsComplete) { IsGraceNote = true };
            }

            if (RequiresHoldValidation && activeHolds.Count > 0)
            {
                Step latestPendingStep = activeHolds.Values
                    .MaxBy(hold => hold.Step.OnsetBeats)!
                    .Step;
                RecordPitchMistake(latestPendingStep, pitch);
                PublishPromptResults();
                return new CheckResult(IsCorrect: false, DidAdvance: false, IsComplete: false)
                {
                    Verdict = PianoMapper.Practice.Verdict.WrongPitch,
                };
            }

            return new CheckResult(IsCorrect: false, DidAdvance: false, IsComplete: IsComplete);
        }

        Step step = steps[stepIndex];
        ScoreEvent[] pendingEvents = step.Events
            .Where(scoreEvent => !matchedMidiNumbers.Contains(scoreEvent.Pitch.MidiNumber))
            .ToArray();
        // Without a pitch axis (rhythm only) any key matches the next pending event of the step.
        ScoreEvent[] matchingEvents = GradesPitch
            ? pendingEvents.Where(scoreEvent => scoreEvent.Pitch.MidiNumber == pitch.MidiNumber).ToArray()
            : pendingEvents.Take(1).ToArray();
        if (matchingEvents.Length == 0 && IsGraceNote(pitch))
        {
            return new CheckResult(IsCorrect: false, DidAdvance: false, IsComplete: IsComplete) { IsGraceNote = true };
        }

        if (matchingEvents.Length == 0 ||
            RequiresHoldValidation && activeHolds.ContainsKey(pitch.MidiNumber))
        {
            RecordPitchMistake(step, pitch);
            PublishPromptResults();
            return new CheckResult(IsCorrect: false, DidAdvance: false, IsComplete: IsComplete)
            {
                Verdict = PianoMapper.Practice.Verdict.WrongPitch,
            };
        }

        step.IsAttempted = true;
        RecordPress(pitch, matchingEvents, eventTime);
        RecordFirstCorrectAttack(step, eventTime);
        int matchedEventMidi = matchingEvents[0].Pitch.MidiNumber;
        matchedMidiNumbers.Add(matchedEventMidi);
        if (!GradesPitch)
        {
            matchedEventMidiByPressedKey[pitch.MidiNumber] = matchedEventMidi;
        }
        foreach (ScoreNote matchedNote in GetSourceNotes(matchingEvents))
        {
            mutableVerdicts.Remove(matchedNote);
        }

        (Verdict onsetVerdict, TimeSpan onsetDeviation, int beatShift) = ClassifyOnset(step, eventTime);
        if (GradesOnset)
        {
            step.RecordOnset(onsetVerdict, onsetDeviation, beatShift);
        }

        if (onsetVerdict != Verdict.Correct)
        {
            RecordTimingMistake(step);
            SetVerdict(matchingEvents, onsetVerdict);
        }

        if (RequiresHoldValidation)
        {
            activeHolds.Add(
                pitch.MidiNumber,
                new HoldAttempt(
                    step,
                    matchingEvents,
                    eventTime,
                    onsetVerdict,
                    onsetVerdict != Verdict.Correct));
            step.PendingHoldCount++;
        }
        else
        {
            SetVerdict(matchingEvents, onsetVerdict);
        }

        bool didAdvance = step.Events
            .Select(scoreEvent => scoreEvent.Pitch.MidiNumber)
            .Distinct()
            .All(matchedMidiNumbers.Contains);
        if (didAdvance)
        {
            step.AttackComplete = true;
            lastAttackCompletedAt = eventTime;
            heldOnsetBeats = step.OnsetBeats;
            stepIndex++;
            matchedMidiNumbers.Clear();
            matchedEventMidiByPressedKey.Clear();
            TryFinalizeStep(step);
        }

        PublishVerdicts();
        UpdateExpectedNotes();
        PublishPromptResults();
        return new CheckResult(
            IsCorrect: true,
            DidAdvance: didAdvance,
            IsComplete: IsComplete)
        {
            Verdict = onsetVerdict,
            BeatShift = beatShift,
        };
    }

    public void Release(Pitch pitch) =>
        _ = Release(pitch, GetSessionElapsedTime());

    public ReleaseResult Release(Pitch pitch, TimeSpan eventTime)
    {
        RecordRelease(pitch, eventTime);
        if (!RequiresHoldValidation)
        {
            return ReleasePitchAndOrder(pitch);
        }

        if (!activeHolds.Remove(pitch.MidiNumber, out HoldAttempt? hold))
        {
            return new ReleaseResult(WasTracked: false, Verdict: null, IsComplete: IsComplete);
        }

        hold.Step.PendingHoldCount--;
        Verdict releaseVerdict = Verdict.Correct;
        Verdict durationVerdict = Verdict.Correct;
        bool hasDurationMistake = false;
        foreach (ScoreEvent scoreEvent in hold.Events)
        {
            Verdict eventDurationVerdict = ClassifyDuration(hold, scoreEvent, eventTime);
            hold.Step.RecordDuration(eventDurationVerdict);
            Verdict eventVerdict = eventDurationVerdict != Verdict.Correct
                ? eventDurationVerdict
                : hold.OnsetVerdict;
            SetVerdict(scoreEvent.SourceNotes, eventVerdict);
            if (eventVerdict != Verdict.Correct)
            {
                releaseVerdict = eventVerdict;
            }

            if (eventDurationVerdict is Verdict.TooShort or Verdict.TooLong)
            {
                durationVerdict = eventDurationVerdict;
                hasDurationMistake = true;
            }
        }

        if (hasDurationMistake && !hold.WrongAttemptRecorded)
        {
            RecordTimingMistake(hold.Step);
        }

        if (!hold.Step.AttackComplete)
        {
            matchedMidiNumbers.Remove(pitch.MidiNumber);
            foreach (ScoreNote sourceNote in GetSourceNotes(hold.Events))
            {
                mutableVerdicts.Remove(sourceNote);
            }
        }

        TryFinalizeStep(hold.Step);
        PublishVerdicts();
        UpdateExpectedNotes();
        PublishPromptResults();
        return new ReleaseResult(WasTracked: true, releaseVerdict, IsComplete)
        {
            OnsetVerdict = hold.OnsetVerdict,
            DurationVerdict = durationVerdict,
        };
    }

    public void ReleaseAll() =>
        ReleaseAll(GetSessionElapsedTime());

    public void ReleaseAll(TimeSpan eventTime)
    {
        RecordRelease(pitch: null, eventTime);
        if (!RequiresHoldValidation)
        {
            ReleaseAllPitchAndOrder();
            return;
        }

        foreach (int midiNumber in activeHolds.Keys.ToArray())
        {
            ReleaseByMidiNumber(midiNumber, eventTime);
        }
    }

    private void UpdateExpectedNotes()
    {
        HashSet<ScoreNote> updatedExpectedNotes = stepIndex >= steps.Count
            ? []
            : steps[stepIndex].Events
                .Where(scoreEvent => !matchedMidiNumbers.Contains(scoreEvent.Pitch.MidiNumber))
                .Select(scoreEvent => scoreEvent.SourceNotes[0])
                .ToHashSet();
        if (RequiresHoldValidation)
        {
            updatedExpectedNotes.UnionWith(activeHolds.Values.SelectMany(hold => GetSourceNotes(hold.Events)));
        }

        expectedNotes = updatedExpectedNotes;
    }

    private bool RequiresHoldValidation => gradedAxes.HasFlag(GradedAxes.Duration);

    private bool GradesOnset => gradedAxes.HasFlag(GradedAxes.Onset);

    private bool GradesPitch => gradedAxes.HasFlag(GradedAxes.Pitch);

    private TimeSpan GetSessionElapsedTime() => timeProvider.GetElapsedTime(startTimestamp);

    private TimeSpan GetFairElapsedTime() =>
        firstAttemptTimestamp is null ? TimeSpan.Zero : timeProvider.GetElapsedTime(firstAttemptTimestamp.Value);

    private (Verdict Verdict, TimeSpan Deviation, int BeatShift) ClassifyOnset(Step step, TimeSpan eventTime)
    {
        if (!GradesOnset || tempo is not { } scoreTempo)
        {
            return (Verdict.Correct, TimeSpan.Zero, 0);
        }

        TimeSpan onsetOffset = MusicalTime.BeatsToDuration(step.OnsetBeats, scoreTempo);
        rhythmAnchor ??= eventTime - onsetOffset;
        // The key is read against the pulse nearest to where its note belongs, not against its place in the whole
        // score: a learner a beat or three behind is "200 ms after a click", not "3.2 s late", and the grid the click
        // was started on never has to move. In compound meter, equivalent positions repeat every dotted-quarter
        // pulse, not every eighth-note click: a note must keep its written subdivision within that pulse.
        TimeSpan pulseDuration = MusicalTime.BeatsToDuration(beatsPerPulse, scoreTempo);
        TimeSpan deviation = eventTime - (rhythmAnchor.Value + onsetOffset);
        long wholeBeats = (long)Math.Round((double)deviation.Ticks / pulseDuration.Ticks, MidpointRounding.AwayFromZero);
        deviation -= TimeSpan.FromTicks(wholeBeats * pulseDuration.Ticks);

        // A wrong beat: the key landed a different whole number of beats from its written place than the key before it
        // did (a held note cut short, a skipped beat, a pause). A learner who simply stays a beat behind is marked once,
        // where they slipped, not on every note after it.
        int beatShift = checked((int)(wholeBeats - runningBeatOffset));
        runningBeatOffset = wholeBeats;
        if (beatShift != 0)
        {
            return (beatShift < 0 ? Verdict.Early : Verdict.Late, deviation, beatShift);
        }

        if (deviation < -timingTolerance)
        {
            return (Verdict.Early, deviation, 0);
        }

        return (deviation > timingTolerance ? Verdict.Late : Verdict.Correct, deviation, 0);
    }

    // Grace notes are optional, so the key of one that leads into the prompt to play, or into the one just played, is no mistake.
    private bool IsGraceNote(Pitch key) =>
        GradesPitch &&
        ((stepIndex < steps.Count && steps[stepIndex].GraceKeys.Contains(key.MidiNumber)) ||
            (stepIndex > 0 && steps[stepIndex - 1].GraceKeys.Contains(key.MidiNumber)));

    private void RecordPress(Pitch key, IReadOnlyList<ScoreEvent> matchedEvents, TimeSpan eventTime)
    {
        recentPresses.RemoveAll(item => item.Press.ReleasedAt.HasValue || item.KeyMidiNumber == key.MidiNumber);
        // Voices that share a key are one press, held for the longest of them.
        IReadOnlyList<ScoreNote> notes = matchedEvents.MaxBy(scoreEvent => scoreEvent.DurationBeats)!.SourceNotes;
        recentPresses.Add((key.MidiNumber, new NoteReadingPress(notes, eventTime)));
    }

    /// <param name="pitch">The released key, or null for every key.</param>
    private void RecordRelease(Pitch? pitch, TimeSpan eventTime)
    {
        for (int index = 0; index < recentPresses.Count; index++)
        {
            (int keyMidiNumber, NoteReadingPress press) = recentPresses[index];
            if (press.ReleasedAt is null && (pitch is null || pitch.Value.MidiNumber == keyMidiNumber))
            {
                recentPresses[index] = (keyMidiNumber, press with { ReleasedAt = eventTime });
            }
        }

        if (recentPresses.TrueForAll(item => item.Press.ReleasedAt.HasValue))
        {
            heldOnsetBeats = null;
        }
    }

    private void RecordFirstCorrectAttack(Step step, TimeSpan eventTime)
    {
        if (step.FirstCorrectAttackAt is not null)
        {
            return;
        }

        step.FirstCorrectAttackAt = eventTime;
        if (!GradesOnset && lastAttackCompletedAt is { } previousAttackCompletedAt)
        {
            step.ResponseTime = eventTime - previousAttackCompletedAt;
        }
    }

    private Verdict ClassifyDuration(HoldAttempt hold, ScoreEvent scoreEvent, TimeSpan eventTime)
    {
        if (tempo is not { } scoreTempo)
        {
            return Verdict.Correct;
        }

        TimeSpan performedDuration = eventTime - hold.StartTime;
        TimeSpan expectedDuration = MusicalTime.BeatsToDuration(scoreEvent.DurationBeats, scoreTempo);
        TimeSpan releaseTolerance = TimeSpan.FromTicks(Math.Max(
            timingTolerance.Ticks,
            (long)(expectedDuration.Ticks * ReleaseToleranceRatio)));
        if (!scoreEvent.IsStaccato && performedDuration + releaseTolerance < expectedDuration)
        {
            return Verdict.TooShort;
        }

        return !scoreEvent.HasFermata && performedDuration - releaseTolerance > expectedDuration
            ? Verdict.TooLong
            : Verdict.Correct;
    }

    private ReleaseResult ReleasePitchAndOrder(Pitch pitch)
    {
        int releasedEventMidi = pitch.MidiNumber;
        if (!GradesPitch && !matchedEventMidiByPressedKey.Remove(pitch.MidiNumber, out releasedEventMidi))
        {
            return new ReleaseResult(WasTracked: false, Verdict: null, IsComplete: IsComplete);
        }

        if (!matchedMidiNumbers.Remove(releasedEventMidi) || stepIndex >= steps.Count)
        {
            return new ReleaseResult(WasTracked: false, Verdict: null, IsComplete: IsComplete);
        }

        foreach (ScoreNote releasedNote in GetSourceNotes(
            steps[stepIndex].Events.Where(scoreEvent => scoreEvent.Pitch.MidiNumber == releasedEventMidi)))
        {
            mutableVerdicts.Remove(releasedNote);
        }

        PublishVerdicts();
        UpdateExpectedNotes();
        PublishPromptResults();
        return new ReleaseResult(WasTracked: true, Verdict: null, IsComplete: IsComplete);
    }

    private void ReleaseAllPitchAndOrder()
    {
        if (matchedMidiNumbers.Count == 0 || stepIndex >= steps.Count)
        {
            return;
        }

        foreach (ScoreNote releasedNote in GetSourceNotes(
            steps[stepIndex].Events.Where(scoreEvent => matchedMidiNumbers.Contains(scoreEvent.Pitch.MidiNumber))))
        {
            mutableVerdicts.Remove(releasedNote);
        }

        matchedMidiNumbers.Clear();
        matchedEventMidiByPressedKey.Clear();
        PublishVerdicts();
        UpdateExpectedNotes();
        PublishPromptResults();
    }

    private void ReleaseByMidiNumber(int midiNumber, TimeSpan eventTime)
    {
        if (activeHolds.TryGetValue(midiNumber, out HoldAttempt? hold))
        {
            Release(hold.Events[0].Pitch, eventTime);
        }
    }

    private void TryFinalizeStep(Step step)
    {
        if (step.IsFinalized || !step.AttackComplete || step.PendingHoldCount > 0)
        {
            return;
        }

        step.IsFinalized = true;
        step.CompletedAt = GetFairElapsedTime();
        completedPromptCount++;
        if (!step.HasWrongAttempt)
        {
            FirstTryCorrectCount++;
        }

        if (IsComplete)
        {
            completedElapsedTime = GetFairElapsedTime();
        }
    }

    private void RecordPitchMistake(Step step, Pitch wrongPitch)
    {
        PitchMistakeCount++;
        step.HasPitchMistake = true;
        step.WrongPlayedPitches.Add(wrongPitch);
        RecordWrongAttempt(step);
    }

    private void RecordTimingMistake(Step step)
    {
        TimingMistakeCount++;
        RecordWrongAttempt(step);
    }

    private void RecordWrongAttempt(Step step)
    {
        WrongAttemptCount++;
        step.HasWrongAttempt = true;
        step.IsAttempted = true;
        step.WrongAttemptCount++;
    }

    private void SetVerdict(IEnumerable<ScoreEvent> scoreEvents, Verdict verdict) =>
        SetVerdict(GetSourceNotes(scoreEvents), verdict);

    private void SetVerdict(IEnumerable<ScoreNote> sourceNotes, Verdict verdict)
    {
        foreach (ScoreNote sourceNote in sourceNotes)
        {
            mutableVerdicts[sourceNote] = verdict;
        }
    }

    private void PublishVerdicts() =>
        verdicts = mutableVerdicts.ToDictionary();

    private void PublishPromptResults() =>
        promptResults = BuildPromptResults();

    private IReadOnlyList<NoteReadingPromptResult> BuildPromptResults()
    {
        var results = new List<NoteReadingPromptResult>();
        for (int index = 0; index < steps.Count; index++)
        {
            Step step = steps[index];
            if (!step.IsAttempted)
            {
                continue;
            }

            results.Add(new NoteReadingPromptResult(
                PromptIndex: index,
                OnsetBeats: step.OnsetBeats,
                ExpectedSourceNotes: GetSourceNotes(step.Events).ToImmutableArray(),
                ExpectedPitches: step.Events.Select(scoreEvent => scoreEvent.Pitch).ToImmutableArray(),
                WrongPlayedPitches: step.WrongPlayedPitches.ToImmutableArray(),
                WrongAttemptCount: step.WrongAttemptCount,
                IsFirstTryCorrect: !step.HasWrongAttempt,
                IsComplete: step.IsFinalized,
                CompletedAt: step.CompletedAt)
            {
                IsPitchFirstTryCorrect = !step.HasPitchMistake,
                OnsetVerdict = step.OnsetVerdict,
                DurationVerdict = step.DurationVerdict,
                OnsetDeviation = step.OnsetDeviation,
                BeatShift = step.BeatShift,
                ResponseTime = step.ResponseTime,
            });
        }

        return results;
    }

    private IReadOnlyList<Step> BuildSteps(Score? score)
    {
        if (score is null || mode == NoteReadingMode.Off)
        {
            return [];
        }

        IReadOnlyList<ScoreEvent> scoreEvents = ScoreDerivation.Flatten(score);
        if (RequiresHoldValidation)
        {
            scoreEvents = CollapseOverlappingPitches(scoreEvents);
        }

        Step[] result = ScoreDerivation.GroupByOnset(scoreEvents)
            .Select(group => new Step(group[0].OnsetBeats, group))
            .ToArray();
        if (result.Length > 0)
        {
            foreach (ScoreGraceEvent graceNote in ScoreDerivation.GetGraceNotes(score))
            {
                // The prompt on its main note's beat, or else the next one; those before the last barline end the last prompt.
                Step step = Array.Find(
                    result, step => step.OnsetBeats >= graceNote.MainOnsetBeats - BeatComparisonTolerance) ?? result[^1];
                step.GraceKeys.Add(graceNote.Note.Pitch.MidiNumber);
            }
        }

        return result;
    }

    private static IReadOnlyList<ScoreEvent> CollapseOverlappingPitches(
        IReadOnlyList<ScoreEvent> scoreEvents) =>
        scoreEvents
            .GroupBy(scoreEvent => scoreEvent.Pitch.MidiNumber)
            .SelectMany(MergeOverlappingPitchEvents)
            .OrderBy(scoreEvent => scoreEvent.OnsetBeats)
            .ThenBy(scoreEvent => scoreEvent.Pitch.MidiNumber)
            .ToArray();

    private static IEnumerable<ScoreEvent> MergeOverlappingPitchEvents(
        IEnumerable<ScoreEvent> pitchEvents)
    {
        ScoreEvent? current = null;
        foreach (ScoreEvent next in pitchEvents.OrderBy(scoreEvent => scoreEvent.OnsetBeats))
        {
            if (current is null)
            {
                current = next;
                continue;
            }

            double currentEnd = current.OnsetBeats + current.DurationBeats;
            if (next.OnsetBeats < currentEnd - BeatComparisonTolerance)
            {
                double mergedEnd = Math.Max(
                    currentEnd,
                    next.OnsetBeats + next.DurationBeats);
                current = new ScoreEvent(
                    current.Pitch,
                    current.OnsetBeats,
                    mergedEnd - current.OnsetBeats,
                    current.Staff,
                    current.SourceNotes.Concat(next.SourceNotes).ToArray())
                {
                    IsStaccato = current.IsStaccato && next.IsStaccato,
                    HasFermata = current.HasFermata || next.HasFermata,
                };
                continue;
            }

            yield return current;
            current = next;
        }

        if (current is not null)
        {
            yield return current;
        }
    }

    private static IEnumerable<ScoreNote> GetSourceNotes(IEnumerable<ScoreEvent> scoreEvents) =>
        scoreEvents.SelectMany(scoreEvent => scoreEvent.SourceNotes);

    public readonly record struct CheckResult(
        bool IsCorrect,
        bool DidAdvance,
        bool IsComplete)
    {
        public Verdict? Verdict { get; init; }

        /// <summary>
        /// How many whole beats this key moved against the previous key's distance from its written place (positive is
        /// late): non-zero is a wrong beat. Beats are felt pulses (dotted quarters in compound eighth-note meter),
        /// not the score's denominator units. Zero when onset is not graded.
        /// </summary>
        public int BeatShift { get; init; }

        /// <summary>The key was a grace note's: it changed nothing, and it is not a wrong one.</summary>
        public bool IsGraceNote { get; init; }
    }

    public readonly record struct ReleaseResult(bool WasTracked, Verdict? Verdict, bool IsComplete)
    {
        public Verdict? OnsetVerdict { get; init; }

        public Verdict? DurationVerdict { get; init; }
    }

    private sealed class Step(double onsetBeats, IReadOnlyList<ScoreEvent> events)
    {
        public double OnsetBeats { get; } = onsetBeats;

        public IReadOnlyList<ScoreEvent> Events { get; } = events;

        /// <summary>The keys of the grace notes that lead into it.</summary>
        public HashSet<int> GraceKeys { get; } = [];

        public bool AttackComplete { get; set; }

        public bool HasWrongAttempt { get; set; }

        public bool HasPitchMistake { get; set; }

        public Verdict? OnsetVerdict { get; private set; }

        public TimeSpan? OnsetDeviation { get; private set; }

        public int BeatShift { get; private set; }

        public Verdict? DurationVerdict { get; private set; }

        public TimeSpan? FirstCorrectAttackAt { get; set; }

        public TimeSpan? ResponseTime { get; set; }

        /// <summary>
        /// Keeps the onset with the largest beat shift, then the largest deviation, so a chord reports its worst key.
        /// </summary>
        public void RecordOnset(Verdict verdict, TimeSpan deviation, int beatShift)
        {
            if (OnsetDeviation is { } current)
            {
                int currentShift = Math.Abs(BeatShift);
                int shift = Math.Abs(beatShift);
                if (currentShift > shift || (currentShift == shift && current.Duration() >= deviation.Duration()))
                {
                    return;
                }
            }

            OnsetVerdict = verdict;
            OnsetDeviation = deviation;
            BeatShift = beatShift;
        }

        /// <summary>Keeps the first duration mistake, otherwise <see cref="Verdict.Correct"/>.</summary>
        public void RecordDuration(Verdict verdict)
        {
            if (DurationVerdict is null or Verdict.Correct)
            {
                DurationVerdict = verdict;
            }
        }

        public int PendingHoldCount { get; set; }

        public bool IsFinalized { get; set; }

        public bool IsAttempted { get; set; }

        public int WrongAttemptCount { get; set; }

        public List<Pitch> WrongPlayedPitches { get; } = [];

        public TimeSpan? CompletedAt { get; set; }
    }

    private sealed record HoldAttempt(
        Step Step,
        IReadOnlyList<ScoreEvent> Events,
        TimeSpan StartTime,
        Verdict OnsetVerdict,
        bool WrongAttemptRecorded);
}
