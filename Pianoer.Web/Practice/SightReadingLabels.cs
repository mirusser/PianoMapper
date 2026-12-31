using System.Globalization;
using Pianoer.Music;
using Pianoer.Practice;

namespace Pianoer.Web.Practice;

/// <summary>
/// The learner-facing names for exercise settings, shared by the exercise panel's selects and the history list so
/// the two cannot drift. Every enum member must have a label; the tests enumerate the enums so a new member without
/// one fails. Persisted history stores enum member names as strings, so an unrecognized name falls back to itself.
/// </summary>
internal static class SightReadingLabels
{
    private const string Separator = " · ";

    private const string HandsTogether = "Hands together";

    internal static string Preset(SightReadingPresetId presetId) => presetId switch
    {
        SightReadingPresetId.FiveNote => "Five notes",
        SightReadingPresetId.OneOctave => "One octave",
        SightReadingPresetId.LedgerLines => "Ledger lines",
        SightReadingPresetId.GMajor => "G major",
        SightReadingPresetId.FMajor => "F major",
        SightReadingPresetId.Chords => "Chords",
        SightReadingPresetId.DMajor => "D major",
        SightReadingPresetId.BFlatMajor => "B♭ major",
        SightReadingPresetId.AMinor => "A minor",
        SightReadingPresetId.Accidentals => "Accidentals",
        _ => throw new ArgumentOutOfRangeException(nameof(presetId)),
    };

    /// <summary>The ranges in learning order, easiest first, as on the guided path. The enum keeps the order they shipped in.</summary>
    internal static IReadOnlyList<SightReadingPresetId> LadderPresets { get; } =
    [
        SightReadingPresetId.FiveNote,
        SightReadingPresetId.OneOctave,
        SightReadingPresetId.GMajor,
        SightReadingPresetId.FMajor,
        SightReadingPresetId.AMinor,
        SightReadingPresetId.DMajor,
        SightReadingPresetId.BFlatMajor,
        SightReadingPresetId.LedgerLines,
        SightReadingPresetId.Accidentals,
        SightReadingPresetId.Chords,
    ];

    /// <summary>A second line for the Range list, or null.</summary>
    internal static string? PresetHint(SightReadingPresetId presetId) => presetId switch
    {
        SightReadingPresetId.FiveNote => "starter",
        SightReadingPresetId.GMajor => "one sharp",
        SightReadingPresetId.FMajor => "one flat",
        SightReadingPresetId.DMajor => "two sharps",
        SightReadingPresetId.BFlatMajor => "two flats",
        SightReadingPresetId.AMinor => "natural minor",
        SightReadingPresetId.Accidentals => "sharps and flats",
        SightReadingPresetId.Chords => "I, IV, V",
        _ => null,
    };

    internal static string ScaleType(ScaleType type) => type switch
    {
        Music.ScaleType.Major => "Major",
        Music.ScaleType.NaturalMinor => "Natural minor",
        Music.ScaleType.HarmonicMinor => "Harmonic minor",
        Music.ScaleType.MelodicMinor => "Melodic minor",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    internal static string ScaleOption(Scale scale)
    {
        int count = Math.Abs(scale.KeyFifths);
        string accidental = scale.KeyFifths > 0 ? "sharp" : "flat";
        return WithHint(
            scale.Name,
            count == 0
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"{count} {accidental}{(count == 1 ? string.Empty : "s")}"));
    }

    /// <summary>A key signature in short, as the key buttons show it under their tonic: "none", "2♯" or "6♭".</summary>
    internal static string KeySignature(int keyFifths) => keyFifths switch
    {
        0 => "none",
        > 0 => string.Create(CultureInfo.InvariantCulture, $"{keyFifths}♯"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{-keyFifths}♭"),
    };

    internal static string ScaleOctavesOption(int octaves) => octaves == 1 ? "1 octave" : $"{octaves} octaves";

    internal static string ScaleHands(ScaleHands hands) => hands switch
    {
        Music.ScaleHands.Right => "Right hand",
        Music.ScaleHands.Left => "Left hand",
        Music.ScaleHands.Together => "Both hands",
        Music.ScaleHands.Divergent => "Both hands, divergent",
        Music.ScaleHands.Convergent => "Both hands, convergent",
        _ => throw new ArgumentOutOfRangeException(nameof(hands)),
    };

    internal static string ChordHands(ChordExerciseHands hands) => hands switch
    {
        ChordExerciseHands.Right => "Right hand",
        ChordExerciseHands.Left => "Left hand",
        ChordExerciseHands.Both => "Both hands",
        _ => throw new ArgumentOutOfRangeException(nameof(hands)),
    };

    internal static string PracticeKind(PracticeExerciseKind kind) => kind switch
    {
        PracticeExerciseKind.NoteReading => "Note reading",
        PracticeExerciseKind.Scales => "Scales",
        PracticeExerciseKind.Chords => "Chords",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    internal static string Mode(NoteReadingMode mode) => mode switch
    {
        NoteReadingMode.Off => "Off",
        NoteReadingMode.PitchAndOrder => "Pitch only",
        NoteReadingMode.PitchAndHold => "Pitch + hold",
        NoteReadingMode.PitchAndHoldWithCursor => "Pitch + hold with cursor",
        NoteReadingMode.PitchHoldAndRhythm => "Pitch + hold + rhythm",
        NoteReadingMode.PitchAndRhythm => "Pitch + rhythm",
        NoteReadingMode.RhythmOnly => "Rhythm only",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>A second line for the Mode list, or null.</summary>
    internal static string? ModeHint(NoteReadingMode mode) => mode switch
    {
        NoteReadingMode.PitchAndOrder => "any timing",
        NoteReadingMode.PitchAndHold => "written duration",
        NoteReadingMode.PitchAndHoldWithCursor => "written duration, moving cursor",
        NoteReadingMode.PitchHoldAndRhythm => "on the beat, held",
        NoteReadingMode.PitchAndRhythm => "on the beat",
        NoteReadingMode.RhythmOnly => "tap on any key",
        _ => null,
    };

    internal static string Motion(SightReadingMotion motion) => motion switch
    {
        SightReadingMotion.Random => "Random notes",
        SightReadingMotion.Melodic => "Melodic",
        SightReadingMotion.Intervallic => "Same interval",
        _ => throw new ArgumentOutOfRangeException(nameof(motion)),
    };

    /// <summary>The motion with the size of its jumps, e.g. "Same interval (Thirds)".</summary>
    internal static string MotionWithInterval(SightReadingMotion motion, int intervalSteps) =>
        WithHint(Motion(motion), motion == SightReadingMotion.Intervallic ? IntervalSize(intervalSteps) : null);

    /// <summary>A second line for the Pattern list, or null.</summary>
    internal static string? MotionHint(SightReadingMotion motion) => motion switch
    {
        SightReadingMotion.Random => "every note of the range",
        SightReadingMotion.Melodic => "steps and repeats",
        SightReadingMotion.Intervallic => "jumps of one size",
        _ => null,
    };

    /// <summary>The name of an interval of <paramref name="diatonicSteps"/> steps, for the intervallic pattern.</summary>
    internal static string IntervalSize(int diatonicSteps) => diatonicSteps switch
    {
        1 => "Seconds",
        2 => "Thirds",
        3 => "Fourths",
        4 => "Fifths",
        _ => throw new ArgumentOutOfRangeException(nameof(diatonicSteps)),
    };

    /// <summary>
    /// The exercise lengths the Length select offers, shortest first. Each is a multiple of the 4-beat measure, which a
    /// fixed-rhythm exercise needs. The longer ones run past one page of measures, so the exercise pages as it goes.
    /// </summary>
    internal static IReadOnlyList<int> PromptCountChoices { get; } = [8, 16, 32, 64];

    internal static string PromptCountOption(int promptCount) => $"{promptCount} notes";

    /// <summary>The selectable modes in learning order, easiest first. <see cref="NoteReadingMode.Off"/> is not one of them.</summary>
    internal static IReadOnlyList<NoteReadingMode> LadderModes { get; } =
    [
        NoteReadingMode.PitchAndOrder,
        NoteReadingMode.RhythmOnly,
        NoteReadingMode.PitchAndRhythm,
        NoteReadingMode.PitchAndHold,
        NoteReadingMode.PitchHoldAndRhythm,
    ];

    /// <summary>
    /// The wording of a grading verdict, shared by the practice panel and the exercise summary so they cannot drift.
    /// Every <see cref="Pianoer.Practice.Verdict"/> member needs a label (a test enumerates them).
    /// </summary>
    internal static string Verdict(Verdict verdict) => verdict switch
    {
        Pianoer.Practice.Verdict.Correct => "Correct",
        Pianoer.Practice.Verdict.WrongPitch => "Wrong pitch",
        Pianoer.Practice.Verdict.Early => "Early",
        Pianoer.Practice.Verdict.Late => "Late",
        Pianoer.Practice.Verdict.TooShort => "Too short",
        Pianoer.Practice.Verdict.TooLong => "Too long",
        Pianoer.Practice.Verdict.Missed => "Missed",
        Pianoer.Practice.Verdict.Extra => "Extra",
        _ => throw new ArgumentOutOfRangeException(nameof(verdict)),
    };

    /// <summary>The non-zero verdict counts of a run, in verdict order, e.g. "Correct 6 · Late 1 · Missed 1".</summary>
    internal static string DescribeVerdictCounts(IReadOnlyDictionary<Verdict, int> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        return string.Join(
            Separator,
            Enum.GetValues<Verdict>()
                .Where(verdict => counts.GetValueOrDefault(verdict) > 0)
                .Select(verdict => string.Create(CultureInfo.InvariantCulture, $"{Verdict(verdict)} {counts[verdict]}")));
    }

    /// <summary>Where the learner stands on a ladder level. Never "locked": every level stays playable.</summary>
    internal static string LevelStatus(LevelStatus status) => status switch
    {
        Pianoer.Practice.LevelStatus.NotTried => "Not tried yet",
        Pianoer.Practice.LevelStatus.InProgress => "In progress",
        Pianoer.Practice.LevelStatus.Recommended => "Next step",
        Pianoer.Practice.LevelStatus.Passed => "Passed",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    /// <summary>
    /// A level's name in two parts for the guided path, e.g. "Five notes" and "Treble". Pitch only goes without saying there: a
    /// level that is more than that names its mode, and its picture has a time signature.
    /// </summary>
    internal static SessionDescription DescribeLevel(ExerciseLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        string[] parts = level.Name.Split(Separator);
        string details = string.Join(Separator, parts.Skip(1).Where(part => part != Mode(NoteReadingMode.PitchAndOrder)));
        // In a narrow column the line breaks before "Right hand", not inside it.
        return new SessionDescription(parts[0], details.Replace(" hand", "\u00a0hand", StringComparison.Ordinal));
    }

    /// <summary>A guided path in the switch between them, e.g. "Reading".</summary>
    internal static string GuidedPath(PracticeExerciseKind path) => path switch
    {
        PracticeExerciseKind.NoteReading => "Reading",
        PracticeExerciseKind.Scales => "Scales",
        PracticeExerciseKind.Chords => "Chords",
        _ => throw new ArgumentOutOfRangeException(nameof(path)),
    };

    /// <summary>A level's name away from its path, where only the word tells a scale from a range, e.g. "C major scale · Left hand".</summary>
    internal static string LevelExercise(ExerciseLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return level is ScaleLevel
            ? level.Name.Replace(Separator, $" scale{Separator}", StringComparison.Ordinal)
            : level.Name;
    }

    /// <summary>
    /// A level's status on the guided path, e.g. "Passed" or "In progress · 1 of 3 runs passed". Three runs in a row pass a
    /// level, so the last three are the ones counted.
    /// </summary>
    internal static string DescribeLevelStatus(LevelProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        string status = LevelStatus(progress.Status);
        int runCount = progress.LastRuns.Count;
        return progress.Status == Pianoer.Practice.LevelStatus.Passed || runCount == 0
            ? status
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{status}{Separator}{progress.LastRuns.Count(run => run.IsPassed)} of {runCount} {(runCount == 1 ? "run" : "runs")} passed");
    }

    /// <summary>
    /// The reason line under a ladder level, e.g. "Passed: Five notes · Treble · Pitch only · 94% over your last 3 sessions". A
    /// level stays passed, so its last sessions need not be good ones.
    /// </summary>
    internal static string DescribeLevelProgress(LevelProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        string name = progress.Level.Name;
        string sessions = progress.WindowSessionCount == 1 ? "session" : $"{progress.WindowSessionCount} sessions";
        string percent = progress.AveragePitchPercent is { } average
            ? string.Create(CultureInfo.InvariantCulture, $"{average:F0}%")
            : string.Empty;
        string tempo = progress.RecommendedTempoPulsesPerMinute is { } pulses
            ? $"{Separator}try {Tempo(pulses, progress.Level)}"
            : string.Empty;
        return progress.Status switch
        {
            Pianoer.Practice.LevelStatus.Passed => $"Passed: {name}{Separator}{percent} over your last {sessions}",
            Pianoer.Practice.LevelStatus.Recommended when progress.WindowSessionCount > 0 =>
                $"Next: {name}{Separator}{percent} over your last {sessions}{tempo}",
            Pianoer.Practice.LevelStatus.Recommended => $"Next: {name}{tempo}",
            Pianoer.Practice.LevelStatus.InProgress =>
                $"In progress: {name}{Separator}{percent} over your last {sessions}",
            Pianoer.Practice.LevelStatus.NotTried => $"{name}{Separator}not tried yet",
            _ => throw new ArgumentOutOfRangeException(nameof(progress)),
        };
    }

    internal static string Pacing(ExercisePacing pacing) => pacing switch
    {
        ExercisePacing.WaitForMe => "Wait for me",
        ExercisePacing.PlayAlong => "Play along",
        _ => throw new ArgumentOutOfRangeException(nameof(pacing)),
    };

    /// <summary>A second line for the Pacing list, or null.</summary>
    internal static string? PacingHint(ExercisePacing pacing) => pacing switch
    {
        ExercisePacing.WaitForMe => "waits for you to play",
        ExercisePacing.PlayAlong => "keeps going, grades missed and extra notes",
        _ => null,
    };

    /// <summary>The offer to practice the measures that went wrong, e.g. "Practice measures 3–4".</summary>
    internal static string PracticeMeasures(int first, int last) => first == last
        ? string.Create(CultureInfo.InvariantCulture, $"Practice measure {first}")
        : string.Create(CultureInfo.InvariantCulture, $"Practice measures {first}–{last}");

    internal static string Metronome(ExerciseMetronome metronome) => metronome switch
    {
        ExerciseMetronome.On => "On",
        ExerciseMetronome.CountInOnly => "Count-in only",
        ExerciseMetronome.Off => "Off",
        _ => throw new ArgumentOutOfRangeException(nameof(metronome)),
    };

    internal static string MetronomeHint(ExerciseMetronome metronome) => metronome switch
    {
        ExerciseMetronome.On => "clicks through the whole exercise",
        ExerciseMetronome.CountInOnly => "clicks one measure before you play",
        ExerciseMetronome.Off => "no click, and your timing is still checked",
        _ => throw new ArgumentOutOfRangeException(nameof(metronome)),
    };

    /// <summary>The rhythms in learning order, easiest first, as on the guided path. The enum keeps the order they shipped in.</summary>
    internal static IReadOnlyList<SightReadingRhythmPreset> LadderRhythms { get; } =
    [
        SightReadingRhythmPreset.Fixed,
        SightReadingRhythmPreset.Basic,
        SightReadingRhythmPreset.TwoFour,
        SightReadingRhythmPreset.ThreeFour,
        SightReadingRhythmPreset.Extended,
        SightReadingRhythmPreset.Compound,
        SightReadingRhythmPreset.Syncopated,
    ];

    internal static string RhythmPreset(SightReadingRhythmPreset rhythmPreset) => rhythmPreset switch
    {
        SightReadingRhythmPreset.Fixed => "Fixed quarter notes",
        SightReadingRhythmPreset.Basic => "Basic 4/4",
        SightReadingRhythmPreset.Compound => "Compound 6/8",
        SightReadingRhythmPreset.Extended => "Extended 4/4",
        SightReadingRhythmPreset.ThreeFour => "3/4 time",
        SightReadingRhythmPreset.TwoFour => "2/4 time",
        SightReadingRhythmPreset.Syncopated => "Syncopated 4/4",
        _ => throw new ArgumentOutOfRangeException(nameof(rhythmPreset)),
    };

    /// <summary>A second line for the Rhythm list, or null.</summary>
    internal static string? RhythmPresetHint(SightReadingRhythmPreset rhythmPreset) => rhythmPreset switch
    {
        SightReadingRhythmPreset.Basic => "half, quarter, eighths",
        SightReadingRhythmPreset.Extended => "dotted notes, whole note, eighth rest",
        SightReadingRhythmPreset.ThreeFour => "dotted half, quarter rest",
        SightReadingRhythmPreset.TwoFour => "short bars",
        SightReadingRhythmPreset.Syncopated => "off-beats and ties",
        _ => null,
    };

    internal static string StaffName(Staff staff) => staff switch
    {
        Staff.Treble => "Treble",
        Staff.Bass => "Bass",
        _ => throw new ArgumentOutOfRangeException(nameof(staff)),
    };

    /// <summary>Whether the mode judges onset or release timing, not just pitch.</summary>
    internal static bool IsTimingGraded(NoteReadingMode mode) => mode.IsTimingGraded();

    /// <summary>A wrong beat in words, e.g. "a beat late" or "3 beats early" (positive is late).</summary>
    internal static string DescribeBeatShift(int beatShift)
    {
        int beats = Math.Abs(beatShift);
        string amount = beats == 1 ? "a beat" : $"{beats} beats";
        return $"{amount} {(beatShift > 0 ? "late" : "early")}";
    }

    /// <summary>A timing offset with its sign, e.g. "+120 ms" (late) or "−85 ms" (early), rounded to whole milliseconds.</summary>
    internal static string SignedMilliseconds(TimeSpan deviation)
    {
        long milliseconds = (long)Math.Round(deviation.TotalMilliseconds, MidpointRounding.AwayFromZero);
        return milliseconds switch
        {
            > 0 => $"+{milliseconds} ms",
            < 0 => $"−{Math.Abs(milliseconds)} ms",
            _ => "0 ms",
        };
    }

    /// <summary>The note that counts as one pulse: a quarter note, or a dotted quarter in 6/8.</summary>
    internal static string TempoUnit(SightReadingRhythmPreset rhythmPreset) =>
        rhythmPreset == SightReadingRhythmPreset.Compound ? "♩." : "♩";

    /// <summary>A tempo in the rhythm preset's pulse unit, e.g. "♩ = 60" or "♩. = 40".</summary>
    internal static string Tempo(int pulsesPerMinute, ExerciseLevel level) =>
        Tempo(pulsesPerMinute, (level as NoteReadingLevel)?.RhythmPreset ?? SightReadingRhythmPreset.Fixed);

    internal static string Tempo(int pulsesPerMinute, SightReadingRhythmPreset rhythmPreset) =>
        string.Create(CultureInfo.InvariantCulture, $"{TempoUnit(rhythmPreset)} = {pulsesPerMinute}");

    /// <summary>A note as musicians write it, e.g. "F♯4" or "B♭3".</summary>
    internal static string PitchName(Pitch pitch)
    {
        string accidental = pitch.Alter switch
        {
            2 => "𝄪",
            1 => "♯",
            -1 => "♭",
            -2 => "♭♭",
            _ => string.Empty,
        };
        return string.Create(CultureInfo.InvariantCulture, $"{pitch.Letter}{accidental}{pitch.Octave}");
    }

    /// <summary>
    /// A generated exercise, run in <paramref name="mode"/>: "Five notes · Treble" and "Pitch only · Melodic". What a mode or
    /// range decides by itself is left out, as in the history.
    /// </summary>
    internal static SessionDescription DescribeExercise(SightReadingExerciseOptions options, NoteReadingMode mode)
    {
        ArgumentNullException.ThrowIfNull(options);
        string staff = options.IsGrandStaff ? "Grand staff" : StaffName(options.Staff);
        bool isRhythmOnly = mode == NoteReadingMode.RhythmOnly;
        string how = isRhythmOnly ? staff : Mode(mode);
        return AddDetails(
            new SessionDescription(
                isRhythmOnly ? Mode(mode) : $"{Preset(options.PresetId)}{Separator}{staff}",
                options.IsHandsTogether ? $"{HandsTogether}{Separator}{how}" : how),
            options.RhythmPreset == SightReadingRhythmPreset.Fixed ? null : RhythmPreset(options.RhythmPreset),
            options.Motion == SightReadingMotion.Random ? null : MotionWithInterval(options.Motion, options.IntervalSteps));
    }

    /// <summary>A guided scale, e.g. "F♯ natural minor scale" and "Both hands · 2 octaves · Pitch only".</summary>
    internal static SessionDescription DescribeScale(
        Scale scale, ScaleHands hands, int octaves, int octavesApart, NoteReadingMode mode)
    {
        ArgumentNullException.ThrowIfNull(scale);
        return AddDetails(
            new SessionDescription($"{scale.Name} scale", ScaleHands(hands)),
            ScaleOctavesOption(octaves),
            // An octave apart is the usual spacing, and hands moving in opposite directions have none.
            hands == Music.ScaleHands.Together && octavesApart > 1 ? $"Hands {ScaleOctavesOption(octavesApart)} apart" : null,
            Mode(mode));
    }

    /// <summary>Guided chords, e.g. "C major · I–IV–V–I" and "Right hand · Pitch only".</summary>
    internal static SessionDescription DescribeChords(ChordExerciseOptions options, NoteReadingMode mode) => AddDetails(
        new SessionDescription(ChordExerciseComposer.GetTitle(options), ChordHands(options.Hands)),
        Mode(mode));

    /// <summary>Adds the <paramref name="details"/> that are there to those of the <paramref name="description"/>.</summary>
    internal static SessionDescription AddDetails(SessionDescription description, params string?[] details)
    {
        ArgumentNullException.ThrowIfNull(description);
        return description with
        {
            Details = string.Join(Separator, details.Where(detail => detail is not null).Prepend(description.Details)),
        };
    }

    /// <summary>
    /// What one run in the history was and how it was played, e.g. "Five notes · Treble" and "Pitch only". Entries
    /// recorded before schema version 2 lack rhythm, layout and tempo, so they are marked "older session" instead of
    /// guessing.
    /// </summary>
    internal static SessionDescription DescribeSession(SightReadingSessionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        string mode = OrRaw(summary.Mode, Mode);
        string staff = summary.IsGrandStaff == true ? "Grand staff" : OrRaw(summary.Staff, StaffName);
        // Rhythm only repeats one note on the middle line, so a stored pitch range would be misleading: the mode names it.
        bool isRhythmOnly = summary.Mode == NoteReadingMode.RhythmOnly;
        string name = isRhythmOnly ? mode : $"{DescribeNotes(summary.PresetId)}{Separator}{staff}";
        var details = new List<string>();
        if (summary.IsHandsTogether == true)
        {
            details.Add(HandsTogether);
        }

        details.Add(isRhythmOnly ? staff : mode);

        SightReadingRhythmPreset? rhythmPreset = null;
        if (summary.RhythmPreset is { } rhythmName)
        {
            if (Enum.TryParse(rhythmName, out SightReadingRhythmPreset parsed) && Enum.IsDefined(parsed))
            {
                rhythmPreset = parsed;
                if (parsed != SightReadingRhythmPreset.Fixed)
                {
                    details.Add(RhythmPreset(parsed));
                }
            }
            else
            {
                details.Add(rhythmName);
            }
        }

        if (summary.Motion is { } motionName && motionName != nameof(SightReadingMotion.Random))
        {
            details.Add(Enum.TryParse(motionName, out SightReadingMotion motion) && Enum.IsDefined(motion)
                ? Motion(motion)
                : motionName);
        }

        if (summary.Pacing == SightReadingExerciseCoordinator.PlayAlongPacingName)
        {
            details.Add(Pacing(ExercisePacing.PlayAlong));
        }

        if (summary.TempoBeatsPerMinute is { } pulses)
        {
            details.Add(Tempo(pulses, rhythmPreset ?? SightReadingRhythmPreset.Fixed));
        }

        if (summary.IsLegacy())
        {
            details.Add("older session");
        }

        return new SessionDescription(name, string.Join(Separator, details));
    }

    /// <summary>
    /// Tells a drill or a retry of notes, which counts toward no level, from an ordinary run, which has no label. A retry of a
    /// drill's notes is both, and is named after what the learner chose last.
    /// </summary>
    internal static string? RunLabel(SightReadingSessionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return summary.IsMissedNotesRetry == true || summary.IsSameNotesRetry == true ? "Retry" : summary.IsWeakNoteDrill == true ? "Drill" : null;
    }

    private static string DescribeNotes(string storedPresetId) =>
        Enum.TryParse(storedPresetId, out SightReadingPresetId presetId) && Enum.IsDefined(presetId)
            ? Preset(presetId)
            : ScaleCatalog.Find(storedPresetId) is { } scale ? $"{scale.Name} scale" : storedPresetId;

    internal static string DescribeTimingBreakdown(
        NoteReadingMode mode,
        int pitchFirstTryCorrectCount,
        int promptCount,
        int timingMistakeCount)
    {
        GradedAxes axes = mode.GetGradedAxes();
        string timing = Count(timingMistakeCount, "timing mistake");
        return axes.HasFlag(GradedAxes.Pitch)
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"pitch {pitchFirstTryCorrectCount} of {promptCount} first-try{Separator}{timing}")
            : timing;
    }

    /// <summary>A number of things in words, e.g. "1 mistake" or "3 mistakes".</summary>
    internal static string Count(int count, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");

    private static string WithHint(string label, string? hint) =>
        hint is null ? label : $"{label} ({hint})";

    private static string OrRaw<TEnum>(TEnum value, Func<TEnum, string> label)
        where TEnum : struct, Enum =>
        Enum.IsDefined(value) ? label(value) : value.ToString();
}
