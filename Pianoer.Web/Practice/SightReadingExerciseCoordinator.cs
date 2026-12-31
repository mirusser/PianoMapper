using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Rendering;

namespace Pianoer.Web.Practice;

internal sealed class SightReadingExerciseCoordinator(NoteReadingSession session, TimeProvider? timeProvider = null)
{
    private readonly NoteReadingSession session = session ?? throw new ArgumentNullException(nameof(session));
    private readonly TimeProvider timeProvider = timeProvider ?? TimeProvider.System;
    private bool hasConsumedCurrentCompletionSummary;
    private readonly Dictionary<PracticeExerciseKind, PracticeTimingOptions> timingByKind = [];
    private PlayAlongOutcome? playAlongOutcome;
    private TimeSpan playAlongElapsedTime;
    private int playAlongCompletedPromptCount;
    private long? autoNextStartTimestamp;
    private NoteReadingMode runMode;
    private ExercisePacing runPacing;
    private ScoreFingeringProfile fingeringProfile = ScoreFingeringProfile.Default;

    /// <summary>What the scale on screen was started with, or null while the exercise on screen is not a scale.</summary>
    private ScaleRun? scaleRun;
    private ChordExerciseOptions? chordRun;

    /// <summary>What the generated exercise on screen was composed with. A scale or chords on screen leave it as it was.</summary>
    private SightReadingExerciseOptions? noteReadingRun;

    /// <summary>
    /// The mode and pacing of a level for its retries, as they are not the ones chosen in Practice; null for an exercise chosen
    /// there, and once the learner chooses another mode or pacing.
    /// </summary>
    private PracticeTimingOptions? recommendedTiming;

    /// <summary>
    /// The tempo set at the staff for the exercise on screen, for its next run as well, or null when it was not set there. It
    /// is one of the learner's settings too, unless a guided path chose the exercise.
    /// </summary>
    private int? staffTempo;

    /// <summary>Whether the exercise on screen holds only the notes missed in an earlier run, however often it is repeated.</summary>
    private bool isMissedNotesExercise;

    /// <summary>Whether the learner has had the notes on screen before, so that playing them right no longer shows reading.</summary>
    private bool isSameNotesRetry;

    /// <summary>
    /// Whether the exercise on screen is a drill of the learner's weak notes, or holds only the notes missed in one, however
    /// often it is repeated.
    /// </summary>
    private bool isWeakNoteDrill;

    internal Staff Staff { get; private set; } = Staff.Treble;

    internal SightReadingPresetId PresetId { get; private set; } = SightReadingPresetId.FiveNote;

    internal int PromptCountOption { get; private set; } = new ExerciseSettings().PromptCount;

    internal bool IsGrandStaff { get; private set; }

    /// <summary>
    /// The learner's choice to play both hands on every prompt, a durable setting. It only takes effect where it
    /// applies, see <see cref="EffectiveHandsTogether"/>.
    /// </summary>
    internal bool HandsTogether { get; private set; }

    /// <summary>
    /// Hands together needs a grand staff and a range the composer can keep the two hands apart in, see
    /// <see cref="SightReadingExerciseComposer.SupportsHandsTogether"/>, and does not apply to rhythm only. The panel
    /// disables the option otherwise instead of the composer rejecting it.
    /// </summary>
    internal bool IsHandsTogetherAvailable =>
        IsGrandStaff && SightReadingExerciseComposer.SupportsHandsTogether(PresetId) && !IsPitchSetupIgnored;

    /// <summary>What the next exercise really uses: <see cref="HandsTogether"/>, where it applies.</summary>
    internal bool EffectiveHandsTogether => HandsTogether && IsHandsTogetherAvailable;

    internal SightReadingRhythmPreset RhythmPreset { get; private set; } = SightReadingRhythmPreset.Fixed;

    /// <summary>
    /// The tempo in pulses per minute (a quarter note, or a dotted quarter in 6/8) the next exercise will use: the
    /// learner's choice, or the beginner default for the rhythm preset's pulse unit. A durable setting.
    /// </summary>
    internal int TempoPulsesPerMinute => GetTempo(PracticeExerciseKind.NoteReading);

    internal PracticeTimingOptions GetTiming(PracticeExerciseKind kind) =>
        timingByKind.GetValueOrDefault(kind, PracticeTimingOptions.Default);

    internal int GetTempo(PracticeExerciseKind kind) => GetTiming(kind).GetTempo(
        kind == PracticeExerciseKind.NoteReading ? EffectiveRhythmPreset : SightReadingRhythmPreset.Fixed);

    /// <summary>
    /// The tempo the staff shows for the exercise on screen, in the same pulses as <see cref="GetTempo"/>: that of the run, or
    /// the one it is about to start again at, and in review that of the run that follows.
    /// </summary>
    internal int StaffTempo => Phase == SightReadingExercisePhase.Review ? NextRunTempo : staffTempo ?? RunTempo;

    /// <summary><see cref="StaffTempo"/> in beats of the exercise's meter, for the metronome.</summary>
    internal Tempo StaffMetronomeTempo => new(StaffTempo * GetBeatsPerPulse(Score!));

    /// <summary>Whether the run on screen is played at another tempo than the one set at the staff since.</summary>
    internal bool NeedsRestartForTempo => IsTempoFixed && StaffTempo != RunTempo;

    /// <summary>Whether <paramref name="kind"/>'s tempo in Practice is the one of the exercise on screen, for the staff to change with it.</summary>
    internal bool IsStaffTempo(PracticeExerciseKind kind) => kind == RunKind && TakesTempoFromSettings && !IsTempoFixed;

    /// <summary>Whether the run will be graded against its tempo from a first key that has not been played yet.</summary>
    internal bool IsWaitingForFirstBeat => HasRunningClick && !IsTempoFixed;

    /// <summary>
    /// Whether the run is graded against its tempo by now: from the first key on, and in play-along from the count-in on.
    /// </summary>
    private bool IsTempoFixed => HasRunningClick && (RunPacing == ExercisePacing.PlayAlong || HasProgressToLose);

    private int RunTempo => (int)Math.Round(Score!.Tempo.BeatsPerMinute / GetBeatsPerPulse(Score));

    private int NextRunTempo => staffTempo ?? (TakesTempoFromSettings ? GetTempo(RunKind!.Value) : RunTempo);

    /// <summary>
    /// Whether the learner's settings hold the tempo of the exercise on screen: not when a guided path chose it, nor once the
    /// setup counts another note as its pulse.
    /// </summary>
    private bool TakesTempoFromSettings =>
        RecommendedPath is null &&
        (RunKind != PracticeExerciseKind.NoteReading || UsesCompoundPulse(EffectiveRhythmPreset) == HasCompoundPulse(Score!));

    private PracticeTimingOptions NoteReadingTiming => GetTiming(PracticeExerciseKind.NoteReading);

    /// <summary>
    /// Rhythm only repeats one centre-line note per staff, so the range, key and grand-staff choices do not apply to it.
    /// The panel disables those controls and the composer would reject them, so Generate leaves them out.
    /// </summary>
    internal bool IsPitchSetupIgnored => Mode == NoteReadingMode.RhythmOnly;

    /// <summary>
    /// Whether the exercise is graded on the beat, which is what gives it a click anchored on the first key (or, for
    /// play-along, a count-in) and lets it run play-along.
    /// </summary>
    internal bool IsOnsetGraded => NoteReadingTiming.IsOnsetGraded;

    /// <summary>
    /// A variable rhythm needs single notes on one staff, so a grand staff or chord exercise always plays fixed quarter
    /// notes. This is that fallback made explicit (the panel disables the Rhythm control and says so) instead of
    /// silently ignoring the choice. Rhythm only drops grand staff and chords itself, so it never locks the rhythm.
    /// </summary>
    internal bool IsRhythmPresetLocked =>
        !IsPitchSetupIgnored && (IsGrandStaff || PresetId == SightReadingPresetId.Chords);

    /// <summary>The rhythm the exercise really uses: <see cref="RhythmPreset"/>, unless it is locked to fixed quarter notes.</summary>
    internal SightReadingRhythmPreset EffectiveRhythmPreset =>
        IsRhythmPresetLocked ? SightReadingRhythmPreset.Fixed : RhythmPreset;

    /// <summary>What the next Generate, Retry or Retry missed will grade, a durable setting like <see cref="Staff"/>.</summary>
    internal NoteReadingMode Mode => NoteReadingTiming.Mode;

    /// <summary>
    /// The mode the exercise on screen was generated or retried with, which it keeps (running or in review) whatever
    /// <see cref="Mode"/> is changed to meanwhile. Without an exercise it is just <see cref="Mode"/>.
    /// </summary>
    internal NoteReadingMode RunMode => Score is null ? Mode : runMode;

    /// <summary>
    /// The full name of the exercise on screen, running or in review, or null without one. Like <see cref="RunMode"/> it stays
    /// what the exercise was started with while the settings for the next one change.
    /// </summary>
    internal SessionDescription? RunDescription
    {
        get
        {
            if (Score is null)
            {
                return null;
            }

            SessionDescription exercise = scaleRun is { } scale
                ? SightReadingLabels.DescribeScale(scale.Scale, scale.Hands, scale.Octaves, scale.OctavesApart, RunMode)
                : chordRun is { } chords
                    ? SightReadingLabels.DescribeChords(chords, RunMode)
                    : SightReadingLabels.DescribeExercise(noteReadingRun!, RunMode);
            return SightReadingLabels.AddDetails(
                exercise,
                RunPacing == ExercisePacing.PlayAlong ? SightReadingLabels.Pacing(RunPacing) : null,
                isMissedNotesExercise ? "Missed notes" : isWeakNoteDrill ? "Weak notes" : null);
        }
    }

    /// <summary>How the next exercise's notes follow each other: the learner's choice, a durable setting.</summary>
    internal SightReadingMotion Motion { get; private set; } = SightReadingMotion.Melodic;

    /// <summary>The interval, in diatonic steps, that intervallic motion uses. A durable setting.</summary>
    internal int IntervalSteps { get; private set; } = SightReadingExerciseOptions.DefaultIntervalSteps;

    /// <summary>
    /// Whether the chosen <see cref="Motion"/> can apply: rhythm only repeats one note, and chords and accidentals pick
    /// their own notes. The panel disables the Pattern control and says so, instead of silently ignoring the choice.
    /// </summary>
    internal bool IsMotionAvailable =>
        !IsPitchSetupIgnored && SightReadingExerciseComposer.SupportsMotion(PresetId);

    /// <summary>The motion the exercise really uses: <see cref="Motion"/>, unless it cannot apply.</summary>
    internal SightReadingMotion EffectiveMotion => IsMotionAvailable ? Motion : SightReadingMotion.Random;

    /// <summary>The guided scale <see cref="StartScale"/> plays, a durable setting of its own beside the generated range.</summary>
    internal Scale SelectedScale { get; private set; } = ScaleCatalog.Scales[0];

    /// <summary>The hands that play the scale, each on its own staff. Separate from <see cref="Staff"/> and the grand staff setting.</summary>
    internal ScaleHands ScaleHands { get; private set; } = ScaleHands.Right;

    /// <summary>How many octaves the scale runs up and back down, from 1 to <see cref="ScaleExerciseComposer.MaximumOctaves"/>.</summary>
    internal int ScaleOctaves { get; private set; } = 1;

    /// <summary>
    /// With both hands in similar motion, how many octaves the left hand plays below the right, from 1 (the ABRSM spacing) to
    /// <see cref="ScaleExerciseComposer.MaximumOctavesApart"/>.
    /// </summary>
    internal int ScaleOctavesApart { get; private set; } = 1;

    /// <summary>
    /// The guided path that chose the exercise on screen, or null for one chosen in Practice. What follows an exercise of a
    /// path is the path's next recommendation: the same level until it is passed.
    /// </summary>
    internal PracticeExerciseKind? RecommendedPath { get; private set; }

    /// <summary>
    /// What follows the scale chosen in Practice once it is in review: the next key of its type after a good run, else the
    /// same scale again, or the scale chosen meanwhile when the learner picked another scale, hand, number of octaves or
    /// spacing of the hands. Null when no such scale is on screen.
    /// </summary>
    internal Scale? NextScale
    {
        get
        {
            if (scaleRun is null || RecommendedPath is not null || Phase != SightReadingExercisePhase.Review)
            {
                return null;
            }

            return IsScaleStillChosen && IsGoodRun ? ScaleCatalog.GetNext(SelectedScale) : SelectedScale;
        }
    }

    /// <summary>Whether the whole exercise was played as well as a run that counts toward passing a level of a guided path.</summary>
    private bool IsGoodRun =>
        !isMissedNotesExercise &&
        PromptCount > 0 &&
        LevelProgressionRules.Default.ArePassedBy(
            100.0 * PitchFirstTryCorrectCount / PromptCount,
            SightReadingLabels.IsTimingGraded(RunMode) ? 100.0 * (PromptCount - TimingMistakeCount) / PromptCount : null);

    private bool IsScaleStillChosen =>
        scaleRun is not null && SelectedScale == scaleRun.Scale && ScaleHands == scaleRun.Hands &&
        ScaleOctaves == scaleRun.Octaves && ScaleOctavesApart == scaleRun.OctavesApart;

    internal ChordExerciseOptions SelectedChordExercise { get; private set; } = ChordExerciseOptions.Default;

    internal bool IsGuidedChordRun => chordRun is not null;

    /// <summary>Whether a prompt of the run is a whole chord. An arpeggio asks for its notes one by one.</summary>
    internal bool IsCountedInChords => chordRun is { IsArpeggio: false };

    internal ChordExerciseOptions? NextChordExercise
    {
        get
        {
            if (chordRun is null || RecommendedPath is not null || Phase != SightReadingExercisePhase.Review)
            {
                return null;
            }

            return SelectedChordExercise == chordRun && IsGoodRun
                ? chordRun with { Key = ScaleCatalog.GetNext(chordRun.Key) }
                : SelectedChordExercise;
        }
    }

    /// <summary>
    /// When the click of a timed exercise is heard: from the first key in beat-graded grading (that key is beat
    /// one), and from the start in Pitch + hold (as a tempo reference). On by default because a beginner needs the pulse.
    /// Generate/Retry/RetryMissed/End do not reset it.
    /// </summary>
    internal ExerciseMetronome Metronome { get; private set; } = ExerciseMetronome.On;

    /// <summary>
    /// Opt-in coaching in the status line after repeated wrong keys. A durable setting: Generate/Retry/RetryMissed/End
    /// do not reset it.
    /// </summary>
    internal bool CoachHints { get; private set; }

    /// <summary>
    /// Once an exercise is finished, the page generates the next one after <see cref="AutoNextSeconds"/>, so a learner
    /// can keep playing without reaching for the mouse. On by default (it reveals nothing, unlike the answer-giving
    /// aids) and a durable setting: Generate/Retry/RetryMissed/End do not reset it. See <see cref="AutoNextRemaining"/>
    /// for when the countdown runs.
    /// </summary>
    internal bool AutoNext { get; private set; } = true;

    /// <summary>How long a finished exercise stays on screen for review before the next one starts.</summary>
    internal int AutoNextSeconds { get; private set; } = ExerciseSettings.DefaultAutomaticStartSeconds;

    /// <summary>
    /// The other choice for that countdown: the page restarts the finished exercise with the same notes after
    /// <see cref="AutoRestartSeconds"/>, as <see cref="Retry"/> does. Only one thing can follow an exercise, so turning
    /// either on turns the other off.
    /// </summary>
    internal bool AutoRestart { get; private set; }

    internal int AutoRestartSeconds { get; private set; } = ExerciseSettings.DefaultAutomaticStartSeconds;

    /// <summary>The whole countdown of the option that is on.</summary>
    internal int AutomaticStartSeconds => AutoRestart ? AutoRestartSeconds : AutoNextSeconds;

    /// <summary>Wrong keys on one prompt before a hint says which way to move.</summary>
    internal const int DirectionHintWrongKeyCount = 2;

    /// <summary>Wrong keys on one prompt before a hint names the note.</summary>
    internal const int NameHintWrongKeyCount = 4;

    internal Score? Score { get; private set; }

    /// <summary>
    /// The keys the exercise on screen can ask for, as it was started: the piano shows them when they do not all fit. Both
    /// retries keep it, or the piano would point at the notes that were missed.
    /// </summary>
    internal PianoKeyRange? KeyRange { get; private set; }

    internal PracticeExerciseKind? RunKind => (Score, scaleRun, chordRun) switch
    {
        (null, _, _) => null,
        (_, not null, _) => PracticeExerciseKind.Scales,
        (_, _, not null) => PracticeExerciseKind.Chords,
        _ => PracticeExerciseKind.NoteReading,
    };

    internal NoteReadingSession Session => session;

    /// <summary>
    /// The learner's pacing choice, a durable setting. It only takes effect where it applies, see
    /// <see cref="EffectivePacing"/>.
    /// </summary>
    internal ExercisePacing Pacing => NoteReadingTiming.Pacing;

    /// <summary>
    /// The pacing the next exercise will really run with: play-along needs a beat to follow, so a non-onset-graded
    /// mode always waits for the learner whatever <see cref="Pacing"/> says (and goes back to play-along when an
    /// onset graded mode is chosen again). The exercise on screen keeps its own, see <see cref="RunPacing"/>.
    /// </summary>
    internal ExercisePacing EffectivePacing => NoteReadingTiming.EffectivePacing;

    /// <summary>
    /// The pacing the exercise on screen was generated or retried with, which it keeps (running or in review)
    /// whatever <see cref="Pacing"/> or <see cref="Mode"/> are changed to meanwhile. Without an exercise it is just
    /// <see cref="EffectivePacing"/>.
    /// </summary>
    internal ExercisePacing RunPacing => Score is null ? EffectivePacing : runPacing;

    internal SightReadingExercisePhase Phase => Score is null
        ? SightReadingExercisePhase.Inactive
        : IsRunComplete
            ? SightReadingExercisePhase.Review
            : SightReadingExercisePhase.Active;

    private bool IsRunComplete => RunPacing == ExercisePacing.PlayAlong
        ? playAlongOutcome is not null
        : session.IsComplete;

    /// <summary>
    /// One view of the run's results for both pacings, so review, history, retry and the counts below behave the
    /// same whichever engine graded it: the pitch-gated session's prompt results, or the mapped play-along results.
    /// </summary>
    internal IReadOnlyList<NoteReadingPromptResult> PromptResults =>
        RunPacing == ExercisePacing.PlayAlong
            ? playAlongOutcome?.PromptResults ?? []
            : session.PromptResults;

    internal int PromptCount => session.PromptCount;

    /// <summary>
    /// The coaching hint for the prompt the learner is stuck on, or null. Only while a wait-for-me exercise is in
    /// progress with hints on, and only for wrong *keys* (a late note is not a wrong key): after
    /// <see cref="DirectionHintWrongKeyCount"/> it says which way to move from the last wrong key, after
    /// <see cref="NameHintWrongKeyCount"/> it names the note. Reading it has no effect on the run, and the prompt
    /// stays a first-try miss either way.
    /// </summary>
    internal ExerciseCoachHint? GetCoachHint()
    {
        if (!CoachHints || RunPacing != ExercisePacing.WaitForMe || Phase != SightReadingExercisePhase.Active)
        {
            return null;
        }

        NoteReadingPromptResult? current = session.PromptResults.LastOrDefault(result => !result.IsComplete);
        if (current is null || current.WrongPlayedPitches.Length < DirectionHintWrongKeyCount)
        {
            return null;
        }

        Pitch pressed = current.WrongPlayedPitches[^1];
        if (current.WrongPlayedPitches.Length >= NameHintWrongKeyCount)
        {
            return new ExerciseCoachHint(ExerciseCoachHintLevel.Name, current.ExpectedPitches, pressed, null);
        }

        Pitch nearest = current.ExpectedPitches.MinBy(expected => Math.Abs(expected.DiatonicIndex - pressed.DiatonicIndex));
        return new ExerciseCoachHint(
            ExerciseCoachHintLevel.Direction,
            current.ExpectedPitches,
            pressed,
            PitchDistance.Measure(pressed, nearest));
    }

    /// <summary>
    /// The mistakes to look at, once the exercise has reached review. Null before that on purpose: the list names
    /// the expected notes, which an exercise in progress keeps hidden.
    /// </summary>
    internal ExerciseReview? ReviewMistakes =>
        Phase == SightReadingExercisePhase.Review && Score is { } score
            ? ExerciseReviewBuilder.Build(PromptResults, score.TimeSignature)
            : null;

    /// <summary>
    /// Per-verdict counts (including notes that matched nothing) of a finished play-along run, or null for a
    /// pitch-gated run and until a play-along run finishes. The exercise summary lists them.
    /// </summary>
    internal IReadOnlyDictionary<Verdict, int>? PlayAlongVerdictCounts =>
        RunPacing == ExercisePacing.PlayAlong ? playAlongOutcome?.VerdictCounts : null;

    internal int CompletedPromptCount => RunPacing == ExercisePacing.PlayAlong
        ? playAlongOutcome?.PromptResults.Count(result => result.IsComplete) ?? playAlongCompletedPromptCount
        : session.CompletedPromptCount;

    internal int FirstTryCorrectCount => RunPacing == ExercisePacing.PlayAlong
        ? PromptResults.Count(result => result.IsComplete && result.IsFirstTryCorrect)
        : session.FirstTryCorrectCount;

    internal int WrongAttemptCount => RunPacing == ExercisePacing.PlayAlong
        ? PromptResults.Sum(result => result.WrongAttemptCount)
        : session.WrongAttemptCount;

    internal double FirstTryAccuracyPercent => CompletedPromptCount == 0
        ? 0
        : 100.0 * FirstTryCorrectCount / CompletedPromptCount;

    internal TimeSpan ElapsedTime => RunPacing == ExercisePacing.PlayAlong
        ? playAlongElapsedTime
        : session.ElapsedTime;

    internal bool IsActive => Phase != SightReadingExercisePhase.Inactive;

    /// <summary>
    /// Whether a running exercise has something to lose: a key was played, or the play-along cursor has passed a note.
    /// Starting another exercise then asks first. A finished run has nothing to lose: it is already saved.
    /// </summary>
    internal bool HasProgressToLose =>
        Phase == SightReadingExercisePhase.Active &&
        (CompletedPromptCount > 0 || WrongAttemptCount > 0 || session.RecentPresses.Count > 0);

    /// <summary>The persisted name of play-along pacing in history; wait-for-me is stored as no pacing at all.</summary>
    internal const string PlayAlongPacingName = "playAlong";

    /// <summary>
    /// Whether the exercise's click should be running, heard or not (see <see cref="Metronome"/>): only while a
    /// timing-graded exercise is in progress. False once it reaches review or ends. A wait-for-me run has no clock yet, so
    /// its click only starts once <see cref="RhythmAnchor"/> is set.
    /// </summary>
    internal bool HasRunningClick =>
        Phase == SightReadingExercisePhase.Active &&
        SightReadingLabels.IsTimingGraded(RunMode);

    /// <summary>
    /// How far off the beat the learner's latest <paramref name="count"/> notes were, oldest first (positive is late),
    /// for the timing gauge on the staff; null where there is no gauge: no exercise, a mode that does not grade the
    /// beat, or play-along, whose moving cursor already shows it. Stays available in review so the gauge does not
    /// vanish the moment the last note is played.
    /// </summary>
    internal IReadOnlyList<TimeSpan>? GetRecentOnsetDeviations(int count) =>
        Phase != SightReadingExercisePhase.Inactive &&
        RunPacing == ExercisePacing.WaitForMe &&
        RunMode.GetGradedAxes().HasFlag(GradedAxes.Onset)
            ? session.PromptResults
                .Where(result => result.OnsetDeviation.HasValue)
                .Select(result => result.OnsetDeviation!.Value)
                .TakeLast(count)
                .ToArray()
            : null;

    /// <summary>
    /// The audio-clock time of beat zero of the running wait-for-me exercise, where its click belongs and what a mode that
    /// grades the beat is graded against: the learner's first correct key fixes it (that key is beat one, so reading time
    /// before it never counts as lateness). It never moves afterwards, so a click started on it stays on the grid the session
    /// grades against. Null until then, for modes that do not grade timing, and for play-along, whose practice engine owns
    /// its own clock.
    /// </summary>
    internal TimeSpan? RhythmAnchor =>
        Phase == SightReadingExercisePhase.Active && RunPacing == ExercisePacing.WaitForMe
            ? session.RhythmAnchor
            : null;

    /// <summary>
    /// The wrong beat of the learner's latest graded note (see <see cref="NoteReadingPromptResult.BeatShift"/>), zero
    /// where there is none or no gauge, matching <see cref="GetRecentOnsetDeviations"/>.
    /// </summary>
    internal int GetLatestBeatShift() =>
        GetRecentOnsetDeviations(count: 1) is { Count: > 0 }
            ? session.PromptResults.Last(result => result.OnsetDeviation.HasValue).BeatShift
            : 0;

    /// <summary>The learner's choices, for the page to keep in the browser. The exercise on screen is not part of them.</summary>
    internal ExerciseSettings Settings => new()
    {
        Staff = Staff,
        PresetId = PresetId,
        PromptCount = PromptCountOption,
        IsGrandStaff = IsGrandStaff,
        IsHandsTogether = HandsTogether,
        RhythmPreset = RhythmPreset,
        Motion = Motion,
        IntervalSteps = IntervalSteps,
        Scale = SelectedScale,
        ScaleHands = ScaleHands,
        ScaleOctaves = ScaleOctaves,
        ScaleOctavesApart = ScaleOctavesApart,
        Chords = SelectedChordExercise,
        NoteReadingTiming = NoteReadingTiming,
        ScaleTiming = GetTiming(PracticeExerciseKind.Scales),
        ChordTiming = GetTiming(PracticeExerciseKind.Chords),
        Metronome = Metronome,
        CoachHints = CoachHints,
        AutoNext = AutoNext,
        AutoNextSeconds = AutoNextSeconds,
        AutoRestart = AutoRestart,
        AutoRestartSeconds = AutoRestartSeconds,
    };

    /// <summary>Takes over choices the browser kept. An exercise on screen goes on with those it was started with.</summary>
    internal void ApplySettings(ExerciseSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ApplySetup(settings);
        SetMetronome(settings.Metronome);
        SetCoachHints(settings.CoachHints);
        SetAutoNextSeconds(settings.AutoNextSeconds);
        SetAutoRestartSeconds(settings.AutoRestartSeconds);
        SetAutomaticStart(settings.AutoNext, settings.AutoRestart);
    }

    /// <summary>Takes over the choices that a level of a guided path can decide instead: what is played, and how it is timed.</summary>
    private void ApplySetup(ExerciseSettings settings)
    {
        SetStaff(settings.Staff);
        SetPresetId(settings.PresetId);
        SetPromptCountOption(settings.PromptCount);
        SetIsGrandStaff(settings.IsGrandStaff);
        SetHandsTogether(settings.IsHandsTogether);
        SetRhythmPreset(settings.RhythmPreset);
        SetMotion(settings.Motion);
        SetIntervalSteps(settings.IntervalSteps);
        SetScale(settings.Scale);
        SetScaleHands(settings.ScaleHands);
        SetScaleOctaves(settings.ScaleOctaves);
        SetScaleOctavesApart(settings.ScaleOctavesApart);
        SetChordExercise(settings.Chords);
        // After the rhythm, which can drop the chosen tempo.
        timingByKind[PracticeExerciseKind.NoteReading] = settings.NoteReadingTiming;
        timingByKind[PracticeExerciseKind.Scales] = settings.ScaleTiming;
        timingByKind[PracticeExerciseKind.Chords] = settings.ChordTiming;
    }

    internal void SetStaff(Staff staff) => Staff = staff;

    internal void SetFingeringProfile(ScoreFingeringProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        fingeringProfile = profile;
    }

    internal void SetPresetId(SightReadingPresetId presetId) => PresetId = presetId;

    internal void SetScale(Scale scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        SelectedScale = scale;
    }

    internal void SetScaleHands(ScaleHands hands) => ScaleHands = hands;

    internal void SetScaleOctaves(int octaves) => ScaleOctaves = octaves;

    internal void SetScaleOctavesApart(int octavesApart) => ScaleOctavesApart = octavesApart;

    internal void SetChordExercise(ChordExerciseOptions options) => SelectedChordExercise = options;

    internal void SetPromptCountOption(int promptCount) => PromptCountOption = promptCount;

    internal void SetIsGrandStaff(bool isGrandStaff) => IsGrandStaff = isGrandStaff;

    internal void SetHandsTogether(bool handsTogether) => HandsTogether = handsTogether;

    /// <summary>
    /// Switching between a quarter-note and a dotted-quarter pulse makes a chosen number mean something else (60
    /// quarters is not 60 dotted quarters), so a chosen tempo is dropped in favor of the new default then.
    /// </summary>
    internal void SetRhythmPreset(SightReadingRhythmPreset rhythmPreset)
    {
        if (UsesCompoundPulse(rhythmPreset) != UsesCompoundPulse(RhythmPreset))
        {
            timingByKind[PracticeExerciseKind.NoteReading] = NoteReadingTiming with { ChosenTempo = null };
        }

        RhythmPreset = rhythmPreset;
    }

    internal void SetTempoPulsesPerMinute(int pulsesPerMinute, PracticeExerciseKind kind = PracticeExerciseKind.NoteReading)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(
            pulsesPerMinute,
            SightReadingExerciseOptions.MinimumTempoPulsesPerMinute);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            pulsesPerMinute,
            SightReadingExerciseOptions.MaximumTempoPulsesPerMinute);
        timingByKind[kind] = GetTiming(kind) with { ChosenTempo = pulsesPerMinute };
        if (kind == RunKind && TakesTempoFromSettings)
        {
            staffTempo = null;
        }
    }

    /// <summary>
    /// Sets the tempo of the exercise on screen. A run that is not graded against a tempo yet, or not at all, takes it at once,
    /// and one in review leaves it to the run that follows. A run being played keeps its own until <see cref="Retry"/>, see
    /// <see cref="NeedsRestartForTempo"/>.
    /// </summary>
    internal void SetStaffTempo(int pulsesPerMinute, TimeSpan timingTolerance)
    {
        PracticeExerciseKind kind = RunKind ?? throw new InvalidOperationException("There is no exercise on the staff.");
        if (TakesTempoFromSettings)
        {
            SetTempoPulsesPerMinute(pulsesPerMinute, kind);
        }

        staffTempo = pulsesPerMinute;
        if (Phase != SightReadingExercisePhase.Active || IsTempoFixed)
        {
            return;
        }

        TakeStaffTempo();
        if (HasRunningClick)
        {
            session.Reset(Score, runMode, timingTolerance);
        }
    }

    private void TakeStaffTempo()
    {
        if (NextRunTempo != RunTempo)
        {
            Score = Score! with { Tempo = new Tempo(NextRunTempo * GetBeatsPerPulse(Score!)) };
        }
    }

    private static bool UsesCompoundPulse(SightReadingRhythmPreset rhythmPreset) =>
        rhythmPreset == SightReadingRhythmPreset.Compound;

    private static bool HasCompoundPulse(Score score) => GetBeatsPerPulse(score) > 1;

    private static int GetBeatsPerPulse(Score score) =>
        new MetronomeGrid(TimeSpan.Zero, score.Tempo, score.TimeSignature).BeatsPerGroup;

    internal void SetMode(NoteReadingMode mode, PracticeExerciseKind kind = PracticeExerciseKind.NoteReading)
    {
        if (kind != PracticeExerciseKind.NoteReading && mode == NoteReadingMode.RhythmOnly)
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Guided exercises require pitch checking.");
        }

        timingByKind[kind] = GetTiming(kind) with { Mode = mode };
        ForgetRecommendedTiming(kind);
    }

    internal void SetMotion(SightReadingMotion motion) => Motion = motion;

    internal void SetIntervalSteps(int steps)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(steps, SightReadingExerciseOptions.MinimumIntervalSteps);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(steps, SightReadingExerciseOptions.MaximumIntervalSteps);
        IntervalSteps = steps;
    }

    internal void SetMetronome(ExerciseMetronome metronome) => Metronome = metronome;

    internal void SetPacing(ExercisePacing pacing, PracticeExerciseKind kind = PracticeExerciseKind.NoteReading)
    {
        timingByKind[kind] = GetTiming(kind) with { Pacing = pacing };
        ForgetRecommendedTiming(kind);
    }

    private void ForgetRecommendedTiming(PracticeExerciseKind kind)
    {
        if (kind == RunKind)
        {
            recommendedTiming = null;
        }
    }

    internal void SetCoachHints(bool enabled) => CoachHints = enabled;

    /// <summary>
    /// Turning it on while an exercise is in review starts the countdown from now, so a review that has been open for
    /// minutes does not jump to the next exercise the moment the box is ticked. Turning it off clears the countdown.
    /// </summary>
    internal void SetAutoNext(bool enabled) => SetAutomaticStart(enabled, AutoRestart && !enabled);

    /// <summary>Starts and clears the countdown as <see cref="SetAutoNext"/> does.</summary>
    internal void SetAutoRestart(bool enabled) => SetAutomaticStart(AutoNext && !enabled, enabled);

    /// <summary>
    /// Starts the countdown over when it is this one that is running, so that a shorter wait never starts the next
    /// exercise the moment it is chosen.
    /// </summary>
    internal void SetAutoNextSeconds(int seconds)
    {
        ValidateAutomaticStartSeconds(seconds);
        AutoNextSeconds = seconds;
        if (AutoNext)
        {
            RestartAutoNext();
        }
    }

    /// <summary>Starts its countdown over as <see cref="SetAutoNextSeconds"/> does.</summary>
    internal void SetAutoRestartSeconds(int seconds)
    {
        ValidateAutomaticStartSeconds(seconds);
        AutoRestartSeconds = seconds;
        if (AutoRestart)
        {
            RestartAutoNext();
        }
    }

    private static void ValidateAutomaticStartSeconds(int seconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(seconds, ExerciseSettings.MinimumAutomaticStartSeconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(seconds, ExerciseSettings.MaximumAutomaticStartSeconds);
    }

    private void SetAutomaticStart(bool autoNext, bool autoRestart)
    {
        AutoNext = autoNext;
        AutoRestart = autoRestart;
        autoNextStartTimestamp = CanCountDownToNext ? timeProvider.GetTimestamp() : null;
    }

    /// <summary>
    /// How long until the next exercise, or with <see cref="AutoRestart"/> the same one, starts by itself, or null when no
    /// countdown is running: both settings are off, the exercise is not finished, the learner cancelled it for this
    /// review, or a play-along run ended without a single prompt played (nobody was there, and starting run after run
    /// would only fill the history with empty runs).
    /// Counts down to <see cref="TimeSpan.Zero"/> and stays there until the page starts the next run, which clears it.
    /// </summary>
    internal TimeSpan? AutoNextRemaining
    {
        get
        {
            if (autoNextStartTimestamp is not { } started)
            {
                return null;
            }

            TimeSpan remaining = TimeSpan.FromSeconds(AutomaticStartSeconds) - timeProvider.GetElapsedTime(started);
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }
    }

    /// <summary>Whether the countdown has run out, so the page should start the next or the same exercise now.</summary>
    internal bool IsAutoNextDue => AutoNextRemaining == TimeSpan.Zero;

    /// <summary>Stops the countdown for the exercise in review. The setting stays on for the next exercise.</summary>
    internal void CancelAutoNext() => autoNextStartTimestamp = null;

    /// <summary>Starts a running countdown over, for a learner who is still studying the review. No effect without one.</summary>
    internal void RestartAutoNext()
    {
        if (autoNextStartTimestamp is not null)
        {
            autoNextStartTimestamp = timeProvider.GetTimestamp();
        }
    }

    private bool CanCountDownToNext =>
        (AutoNext || AutoRestart) &&
        Phase == SightReadingExercisePhase.Review &&
        PromptResults.Any(result => !result.WasMissed);

    /// <summary>
    /// Generates a new exercise. <paramref name="mastery"/> is optional local mastery history — typically
    /// <c>SightReadingHistory.ComputeNoteMasteryWeakestFirst()</c>'s result, so callers get the same
    /// "enough attempts to be meaningful" threshold already used for review UI — read fresh on every call (nothing
    /// here is cached across Generate calls), so the very next Generate after a session completes and is saved
    /// already reflects it. Converted to the composer's neutral-note-weight-by-default scheme, keyed by staff, internally;
    /// Core itself never sees <see cref="NoteMastery"/> or any history type. Null or empty reproduces the exact same
    /// balanced generation as before this parameter existed.
    /// </summary>
    internal void Generate(Random random, TimeSpan timingTolerance, IReadOnlyList<NoteMastery>? mastery = null) =>
        Generate(random, timingTolerance, mastery, SightReadingGenerationStrategy.CoverageFirst);

    /// <summary>
    /// Starts the exercise of a guided path's recommendation. The level decides what defines it, and the learner's settings
    /// the rest, such as pacing and the click. The settings themselves stay as they are.
    /// </summary>
    internal void GenerateRecommended(
        Random random,
        TimeSpan timingTolerance,
        LevelRecommendation recommendation,
        IReadOnlyList<NoteMastery>? mastery = null)
    {
        ArgumentNullException.ThrowIfNull(recommendation);
        ExerciseSettings chosen = Settings;
        int? keptTempo = KeepsStaffTempo(recommendation.Level) ? staffTempo : null;
        try
        {
            StartLevel(
                random,
                timingTolerance,
                recommendation with { TempoPulsesPerMinute = keptTempo ?? recommendation.TempoPulsesPerMinute },
                mastery);
            recommendedTiming = GetTiming(RunKind!.Value);
            RecommendedPath = RunKind;
            // The path takes the tempo of a timed run into account from the next one on.
            staffTempo = recommendation.Level.IsTimed ? null : keptTempo;
        }
        finally
        {
            ApplySetup(chosen);
        }
    }

    /// <summary>
    /// Whether <paramref name="level"/> follows an exercise of a guided path in which the tempo means the same: it counts the
    /// same note, and is graded against it or, in pitch only, leaves it to the metronome. An exercise that was ended is gone.
    /// </summary>
    private bool KeepsStaffTempo(ExerciseLevel level) =>
        Score is { } score &&
        RecommendedPath is not null &&
        level.IsTimed == SightReadingLabels.IsTimingGraded(RunMode) &&
        HasCompoundPulse(score) == level is NoteReadingLevel { RhythmPreset: SightReadingRhythmPreset.Compound };

    private void StartLevel(
        Random random,
        TimeSpan timingTolerance,
        LevelRecommendation recommendation,
        IReadOnlyList<NoteMastery>? mastery)
    {
        switch (recommendation.Level)
        {
            case NoteReadingLevel level:
                SetStaff(level.Staff);
                SetIsGrandStaff(level.IsGrandStaff);
                if (level.IsGrandStaff)
                {
                    SetHandsTogether(level.IsHandsTogether);
                }

                SetPresetId(level.PresetId);
                SetPromptCountOption(level.PromptCount);
                SetMode(level.Mode);
                SetRhythmPreset(level.RhythmPreset);
                if ((recommendation.TempoPulsesPerMinute ?? level.StartTempoPulsesPerMinute) is { } tempo)
                {
                    SetTempoPulsesPerMinute(tempo);
                }

                Generate(random, timingTolerance, mastery);
                break;
            case ScaleLevel level:
                SetScale(level.Scale);
                SetScaleHands(level.Hands);
                SetScaleOctaves(1);
                SetScaleOctavesApart(1);
                SetGuidedTiming(PracticeExerciseKind.Scales);
                StartSelectedScale(timingTolerance);
                break;
            case ChordLevel level:
                SetChordExercise(level.Exercise);
                SetGuidedTiming(PracticeExerciseKind.Chords);
                StartSelectedChords(timingTolerance);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(recommendation), recommendation.Level, "Unsupported level.");
        }

        void SetGuidedTiming(PracticeExerciseKind kind)
        {
            SetMode(recommendation.Level.Mode, kind);
            if ((recommendation.TempoPulsesPerMinute ?? recommendation.Level.StartTempoPulsesPerMinute) is { } tempo)
            {
                SetTempoPulsesPerMinute(tempo, kind);
            }
        }
    }

    /// <summary>
    /// Generates a drill on the learner's weak notes, worst first in <paramref name="weakNotes"/>, which drive the picks
    /// from the first prompt on. An explicit action, never the default, and the next ordinary <see cref="Generate"/> is
    /// coverage-first again. It plays the learner's own settings and changes only those it cannot run with: rhythm only
    /// becomes pitch only, the pattern becomes random, and <see cref="WeakNoteDrill.Choose"/> decides on the staff and range.
    /// </summary>
    internal void GenerateWeaknessDrill(Random random, TimeSpan timingTolerance, IReadOnlyList<NoteMastery> weakNotes)
    {
        ArgumentNullException.ThrowIfNull(weakNotes);
        if (WeakNoteDrill.Choose(weakNotes, Staff, IsGrandStaff, PresetId) is not { } drill)
        {
            throw new ArgumentException("No exercise range has any of these notes.", nameof(weakNotes));
        }

        SetStaff(drill.Staff);
        SetPresetId(drill.PresetId);
        if (IsPitchSetupIgnored)
        {
            SetMode(NoteReadingMode.PitchAndOrder);
        }

        if (IsMotionAvailable)
        {
            SetMotion(SightReadingMotion.Random);
        }

        Generate(random, timingTolerance, weakNotes, SightReadingGenerationStrategy.WeaknessFirst);
    }

    /// <summary>
    /// Starts the <see cref="NextScale"/> if a scale was just finished, else the <see cref="SelectedScale"/>. It plays in
    /// quarter notes at the chosen tempo and carries its own conventional fingering, so the rhythm choice and the reach
    /// profile do not apply.
    /// </summary>
    internal void StartScale(TimeSpan timingTolerance)
    {
        SelectedScale = NextScale ?? SelectedScale;
        StartSelectedScale(timingTolerance);
    }

    private void StartSelectedScale(TimeSpan timingTolerance)
    {
        Score = ScaleExerciseComposer.Compose(
            SelectedScale, ScaleHands, GetTempo(PracticeExerciseKind.Scales), ScaleOctaves, ScaleOctavesApart);
        KeyRange = PianoKeyRange.ForScore(Score);
        scaleRun = new ScaleRun(SelectedScale, ScaleHands, ScaleOctaves, ScaleOctavesApart);
        chordRun = null;
        StartNewRun(timingTolerance);
    }

    /// <summary>
    /// Starts the <see cref="NextChordExercise"/> if a chord exercise was just finished, else the
    /// <see cref="SelectedChordExercise"/>.
    /// </summary>
    internal void StartChords(TimeSpan timingTolerance)
    {
        SelectedChordExercise = NextChordExercise ?? SelectedChordExercise;
        StartSelectedChords(timingTolerance);
    }

    private void StartSelectedChords(TimeSpan timingTolerance)
    {
        Score = ChordExerciseComposer.Compose(SelectedChordExercise, GetTempo(PracticeExerciseKind.Chords));
        KeyRange = PianoKeyRange.ForScore(Score);
        chordRun = SelectedChordExercise;
        scaleRun = null;
        StartNewRun(timingTolerance);
    }

    private void Generate(
        Random random,
        TimeSpan timingTolerance,
        IReadOnlyList<NoteMastery>? mastery,
        SightReadingGenerationStrategy strategy)
    {
        ArgumentNullException.ThrowIfNull(random);
        var options = new SightReadingExerciseOptions(
            Staff,
            IsPitchSetupIgnored ? SightReadingPresetId.FiveNote : PresetId,
            PromptCountOption,
            Mode,
            IsGrandStaff && !IsPitchSetupIgnored,
            EffectiveRhythmPreset,
            NoteReadingTiming.ChosenTempo,
            strategy,
            EffectiveMotion,
            IntervalSteps,
            EffectiveHandsTogether);
        Score composed = SightReadingExerciseComposer.Compose(options, random, BuildNoteWeights(mastery));
        Score = ScoreFingeringGenerator.Generate(
            composed,
            new ScoreFingeringGenerationOptions(fingeringProfile));
        KeyRange = PianoKeyRange.ForExercise(options);
        noteReadingRun = options;
        scaleRun = null;
        chordRun = null;
        StartNewRun(timingTolerance);
        isWeakNoteDrill = strategy == SightReadingGenerationStrategy.WeaknessFirst;
    }

    /// <summary>
    /// A note's weight scales linearly from 1.0 (neutral — no data, or a perfect, fast note) with its
    /// <see cref="NoteMastery.WeaknessScore"/>: a note that was never right first time (weakness 1.0) gets 5.0, so
    /// it is favored five times as strongly as a mastered one once <see cref="SightReadingExerciseComposer"/>'s
    /// initial full-palette-coverage pass is done (or from the start, in a weak-note drill).
    /// </summary>
    private const double MaxAdaptiveWeightBonus = 4.0;

    /// <summary>
    /// Weights keyed by (pitch, staff), so a note that is weak on one clef is not boosted on the other. Mastery
    /// recorded without a staff (older history) applies to both staves, but a staff-specific entry wins.
    /// </summary>
    private static IReadOnlyDictionary<(Pitch Pitch, Staff Staff), double>? BuildNoteWeights(
        IReadOnlyList<NoteMastery>? mastery)
    {
        if (mastery is null || mastery.Count == 0)
        {
            return null;
        }

        var weights = new Dictionary<(Pitch Pitch, Staff Staff), double>();
        foreach (NoteMastery agnostic in mastery.Where(note => note.Staff is null))
        {
            foreach (Staff staff in new[] { Staff.Treble, Staff.Bass })
            {
                weights[(agnostic.Pitch, staff)] = ToWeight(agnostic);
            }
        }

        foreach (NoteMastery specific in mastery.Where(note => note.Staff is not null))
        {
            weights[(specific.Pitch, specific.Staff!.Value)] = ToWeight(specific);
        }

        return weights;
    }

    private static double ToWeight(NoteMastery note) => 1.0 + (note.WeaknessScore * MaxAdaptiveWeightBonus);

    internal bool Retry(TimeSpan timingTolerance)
    {
        if (Score is null)
        {
            return false;
        }

        isSameNotesRetry = true;
        TakeStaffTempo();
        StartRun(timingTolerance);
        return true;
    }

    internal bool End()
    {
        if (Score is null)
        {
            return false;
        }

        Score = null;
        KeyRange = null;
        scaleRun = null;
        chordRun = null;
        staffTempo = null;
        session.Reset(null);
        ResetRunOutcome();
        return true;
    }

    /// <summary>Completed prompts whose pitches were found without a wrong key, whatever their timing.</summary>
    internal int PitchFirstTryCorrectCount =>
        PromptResults.Count(result => result.IsComplete && result.IsPitchFirstTryCorrect);

    /// <summary>Completed prompts with a timing error, including a missed entrance when onset is graded.</summary>
    internal int TimingMistakeCount =>
        PromptResults.Count(result => result.IsComplete &&
            (result.HasTimingMistake ||
                (RunMode.GetGradedAxes().HasFlag(GradedAxes.Onset) && result.WasMissed)));

    internal bool HasMissedPrompts =>
        Phase == SightReadingExercisePhase.Review &&
        PromptResults.Any(result => !result.IsFirstTryCorrect);

    internal bool RetryMissed(TimeSpan timingTolerance)
    {
        if (!HasMissedPrompts)
        {
            return false;
        }

        IReadOnlyList<ScoreNote>[] missedPromptGroups = PromptResults
            .Where(result => !result.IsFirstTryCorrect)
            .Select(result => (IReadOnlyList<ScoreNote>)result.ExpectedSourceNotes)
            .ToArray();
        // Onset-graded runs keep their rhythm. Guided chords keep each chord's measure in every mode.
        Score missedScore = RunMode.GetGradedAxes().HasFlag(GradedAxes.Onset) || IsGuidedChordRun
            ? SightReadingExerciseComposer.ComposeFromMissedMeasures(
                Score!,
                missedPromptGroups.SelectMany(group => group).ToArray())
            : SightReadingExerciseComposer.ComposeFromMissedPrompts(Score!, missedPromptGroups);
        // Guided exercises keep their own notation. Generated exercises can fit fingering to the shorter retry.
        Score = scaleRun is null && !IsGuidedChordRun
            ? ScoreFingeringGenerator.Generate(missedScore, new ScoreFingeringGenerationOptions(fingeringProfile))
            : missedScore;
        isMissedNotesExercise = true;
        TakeStaffTempo();
        StartRun(timingTolerance);
        return true;
    }

    /// <summary>
    /// Finishes a play-along run: the exercise moves to review with the run's mapped results, exactly as a
    /// pitch-gated run does when its last prompt completes. Only valid while a play-along exercise is in progress.
    /// </summary>
    internal void CompletePlayAlong(PlayAlongOutcome outcome, TimeSpan elapsedTime)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (Score is null || RunPacing != ExercisePacing.PlayAlong || Phase != SightReadingExercisePhase.Active)
        {
            throw new InvalidOperationException(
                "Play-along can only be completed while a play-along exercise (an onset-graded mode) is in progress.");
        }

        playAlongOutcome = outcome;
        playAlongElapsedTime = elapsedTime;
        playAlongCompletedPromptCount = outcome.PromptResults.Count;
        hasConsumedCurrentCompletionSummary = false;
    }

    /// <summary>Updates the count shown while a play-along run is still scoring future entrances.</summary>
    internal void UpdatePlayAlongProgress(int completedPromptCount)
    {
        if (RunPacing == ExercisePacing.PlayAlong && Phase == SightReadingExercisePhase.Active)
        {
            playAlongCompletedPromptCount = Math.Clamp(completedPromptCount, 0, PromptCount);
        }
    }

    /// <summary>Starts the first run of an exercise, which says nothing yet about where it comes from.</summary>
    private void StartNewRun(TimeSpan timingTolerance)
    {
        RecommendedPath = null;
        recommendedTiming = null;
        staffTempo = null;
        isMissedNotesExercise = false;
        isSameNotesRetry = false;
        isWeakNoteDrill = false;
        StartRun(timingTolerance);
    }

    /// <summary>
    /// Starts a run of <see cref="Score"/> with the mode and pacing the settings choose right now, or those of its level. The
    /// run keeps both until the next Generate, Retry or Retry missed, so changing the Mode or Pacing select while it is
    /// running or in review changes nothing about it.
    /// </summary>
    private void StartRun(TimeSpan timingTolerance)
    {
        PracticeTimingOptions timing = recommendedTiming ?? GetTiming(RunKind!.Value);
        runMode = timing.Mode;
        runPacing = timing.EffectivePacing;
        session.Reset(Score, runMode, timingTolerance);
        ResetRunOutcome();
    }

    private void ResetRunOutcome()
    {
        playAlongOutcome = null;
        playAlongElapsedTime = TimeSpan.Zero;
        playAlongCompletedPromptCount = 0;
        hasConsumedCurrentCompletionSummary = false;
        autoNextStartTimestamp = null;
    }

    /// <summary>
    /// Returns a serializable summary of the just-completed exercise exactly once per completion — the first call
    /// after the session reaches <see cref="SightReadingExercisePhase.Review"/> returns it; every call after that,
    /// until the next Generate/Retry/RetryMissed, returns <see langword="null"/>. Callers (the browser history
    /// store) use this to save a completed session exactly once even if rendering runs the check repeatedly. That
    /// first call is also the moment the exercise is known to be finished, so it starts the
    /// <see cref="AutoNextRemaining"/> countdown.
    /// </summary>
    internal SightReadingSessionSummary? ConsumeCompletionSummary()
    {
        if (Phase != SightReadingExercisePhase.Review || hasConsumedCurrentCompletionSummary)
        {
            return null;
        }

        hasConsumedCurrentCompletionSummary = true;
        if (CanCountDownToNext)
        {
            autoNextStartTimestamp = timeProvider.GetTimestamp();
        }

        // The setup may have changed since the run started, so the run is recorded as what was played. Rhythm only ignores
        // the range and the grand staff, also when it retries an exercise that had them: it counts as the five-note range
        // of the ladder's rhythm levels.
        SightReadingExerciseOptions? run = scaleRun is null && chordRun is null ? noteReadingRun : null;
        bool ranRhythmOnly = RunMode == NoteReadingMode.RhythmOnly;
        string presetId = chordRun is { } chords
            ? ChordExerciseComposer.GetTitle(chords)
            : scaleRun?.Scale.Id ?? run!.PresetId.ToString();
        Staff runStaff = chordRun?.TriadStaff ??
            (scaleRun is null ? run!.Staff : scaleRun.Hands == ScaleHands.Left ? Staff.Bass : Staff.Treble);
        return SightReadingSessionSummary.Create(
            Guid.NewGuid(),
            timeProvider.GetUtcNow(),
            ranRhythmOnly ? nameof(SightReadingPresetId.FiveNote) : presetId,
            runStaff,
            RunMode,
            ElapsedTime,
            PromptResults) with
        {
            RhythmPreset = (run?.RhythmPreset ?? SightReadingRhythmPreset.Fixed).ToString(),
            IsGrandStaff = !ranRhythmOnly && (chordRun?.IsGrandStaff ??
                (scaleRun is null ? run!.IsGrandStaff : scaleRun.Hands is not (ScaleHands.Right or ScaleHands.Left))),
            IsHandsTogether = run is null ? null : !ranRhythmOnly && run.IsHandsTogether,
            TempoBeatsPerMinute = SightReadingLabels.IsTimingGraded(RunMode) ? RunTempo : null,
            Pacing = RunPacing == ExercisePacing.PlayAlong ? PlayAlongPacingName : null,
            Motion = run?.Motion.ToString(),
            IsMissedNotesRetry = isMissedNotesExercise,
            IsSameNotesRetry = run is null ? null : isSameNotesRetry,
            IsWeakNoteDrill = isWeakNoteDrill,
        };
    }

    /// <summary>
    /// The review mark of every source note of every finished prompt, for drawing on the staff, or null while the
    /// exercise is not in <see cref="SightReadingExercisePhase.Review"/>. Null before review on purpose: a mark says
    /// which notes were wrong, which an exercise in progress keeps hidden. Both pacings read the same
    /// <see cref="PromptResults"/>, and the marks are a channel of their own, separate from the live verdict colors.
    /// </summary>
    internal IReadOnlyDictionary<ScoreNote, ReviewMark>? BuildReviewMarks() =>
        Phase == SightReadingExercisePhase.Review
            ? ExerciseReviewMarks.Build(PromptResults)
            : null;

    /// <summary>
    /// Maps every source note of every attempted prompt to whether that prompt was completed on the first try.
    /// Chord members share their prompt's outcome. Intended for review rendering once the exercise reaches the
    /// <see cref="SightReadingExercisePhase.Review"/> phase, but also reflects the currently in-progress prompt.
    /// </summary>
    internal IReadOnlyDictionary<ScoreNote, bool> BuildReviewFirstTryMap()
    {
        var map = new Dictionary<ScoreNote, bool>();
        foreach (NoteReadingPromptResult result in PromptResults)
        {
            foreach (ScoreNote note in result.ExpectedSourceNotes)
            {
                map[note] = result.IsFirstTryCorrect;
            }
        }

        return map;
    }

    /// <summary>The choices a scale run was started with, which its history entry records whatever the settings say later.</summary>
    private sealed record ScaleRun(Scale Scale, ScaleHands Hands, int Octaves, int OctavesApart);
}
