using Pianoer.Music;

namespace Pianoer.Practice;

/// <summary>
/// What a stored <see cref="SightReadingSessionSummary"/> can honestly say. Entries written by older versions lack
/// members or fused outcomes that later versions keep apart, so every reader (mastery, the guided ladder, the Progress
/// card) asks here instead of re-deriving what it may trust from the schema version, the mode and the
/// nullable members. Each answer is null or false when the entry cannot say.
/// </summary>
public static class SightReadingSessionSummaryExtensions
{
    /// <summary>Whether the entry was recorded before schema version 2, so it lacks the layout, rhythm and separated outcomes.</summary>
    public static bool IsLegacy(this SightReadingSessionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return summary.SchemaVersion < SightReadingSessionSummary.DetailedSchemaVersion;
    }

    /// <summary>A guided chord run stores the exercise's title where a guided scale stores its id and note reading its range.</summary>
    public static PracticeExerciseKind GetKind(this SightReadingSessionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return Enum.TryParse(summary.PresetId, out SightReadingPresetId presetId) && Enum.IsDefined(presetId)
            ? PracticeExerciseKind.NoteReading
            : ScaleCatalog.Find(summary.PresetId) is not null
                ? PracticeExerciseKind.Scales
                : PracticeExerciseKind.Chords;
    }

    /// <summary>
    /// Whether the per-pitch counts can be read as pitch accuracy. A legacy entry recorded in a timed mode fused
    /// wrong-key and early/late/short/long outcomes into one first-try flag, so its counts cannot be trusted. A
    /// rhythm-only entry accepts any key for every note, so it says nothing about reading one. A pitch-only legacy entry
    /// and every other current-schema entry are fine.
    /// </summary>
    public static bool HasReliablePitchCounts(this SightReadingSessionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return summary.Mode != NoteReadingMode.RhythmOnly &&
            (!summary.IsLegacy() || summary.Mode == NoteReadingMode.PitchAndOrder);
    }

    /// <summary>
    /// Whether the run shows which notes the learner can read. Someone who plays a scale or a chord pattern knows which
    /// keys come next, so those runs say nothing about reading the notes they pass.
    /// </summary>
    public static bool ShowsNoteReading(this SightReadingSessionSummary summary) =>
        summary.GetKind() == PracticeExerciseKind.NoteReading && summary.HasReliablePitchCounts();

    /// <summary>
    /// Whether the entry was recorded with the details needed to tell ladder levels apart: schema version 2 or later
    /// (layout and rhythm known, pitch outcome separated) and at least one prompt. Older entries cannot be matched
    /// safely (a grand-staff session stored an arbitrary staff), so they are ignored rather than guessed at. A retry of
    /// only the missed notes, a second run at the notes just read and a drill of the weak ones are no attempt at a level; an
    /// entry that cannot say whether it is one counts.
    /// </summary>
    public static bool CanBeMatchedToLevel(this SightReadingSessionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return summary is { PromptCount: > 0, IsGrandStaff: not null, RhythmPreset: not null, PitchFirstTryCorrectCount: not null } &&
            summary.IsMissedNotesRetry != true &&
            summary.IsSameNotesRetry != true &&
            summary.IsWeakNoteDrill != true &&
            !summary.IsLegacy();
    }

    /// <summary>
    /// The share of prompts whose pitches were found without a wrong key, or null when the entry has no prompts or
    /// cannot say (a legacy timed entry's first-try flag mixed pitch with timing).
    /// </summary>
    public static double? PitchFirstTryPercent(this SightReadingSessionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        int? correct = summary.PitchFirstTryCorrectCount ??
            (summary.Mode == NoteReadingMode.PitchAndOrder ? summary.FirstTryCorrectCount : null);
        return summary.PromptCount > 0 && correct is { } count ? 100.0 * count / summary.PromptCount : null;
    }

    /// <summary>The share of prompts whose timing was fine, or null as in <see cref="GetTimingCleanScore"/>.</summary>
    public static double? TimingCleanPercent(this SightReadingSessionSummary summary) => summary.GetTimingCleanScore()?.Percent;

    /// <summary>
    /// The prompts whose timing was fine, or null when the mode does not grade timing, the entry has no prompts, or it
    /// never recorded the timing mistakes. Rhythm only has no pitch to get wrong, so there every prompt that was not
    /// clean counts, including notes never played (which are not "timing mistakes" in the stored counts).
    /// </summary>
    public static SessionScore? GetTimingCleanScore(this SightReadingSessionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        if (!summary.Mode.IsTimingGraded())
        {
            return null;
        }

        return CreateScore(
            summary,
            summary.Mode == NoteReadingMode.RhythmOnly
                ? summary.FirstTryCorrectCount
                : summary.PromptCount - summary.TimingMistakeCount);
    }

    /// <summary>
    /// The prompts whose pitches were found without a wrong key, or null when the entry cannot say (see
    /// <see cref="PitchFirstTryPercent"/>) or the mode takes any key.
    /// </summary>
    public static SessionScore? GetPitchScore(this SightReadingSessionSummary summary) =>
        Grades(summary, GradedAxes.Pitch)
            ? CreateScore(
                summary,
                summary.PitchFirstTryCorrectCount ??
                    (summary.Mode == NoteReadingMode.PitchAndOrder ? summary.FirstTryCorrectCount : null))
            : null;

    /// <summary>The prompts played on the beat, or null when the mode does not grade that or the entry never recorded it.</summary>
    public static SessionScore? GetOnTimeScore(this SightReadingSessionSummary summary) =>
        Grades(summary, GradedAxes.Onset)
            ? CreateScore(
                summary,
                summary.Mode == NoteReadingMode.RhythmOnly
                    ? summary.FirstTryCorrectCount
                    : summary.PromptCount - summary.EarlyCount - summary.LateCount)
            : null;

    /// <summary>The prompts held for their written length, or null when the mode does not grade that or the entry never recorded it.</summary>
    public static SessionScore? GetHeldScore(this SightReadingSessionSummary summary) =>
        Grades(summary, GradedAxes.Duration)
            ? CreateScore(summary, summary.PromptCount - summary.TooShortCount - summary.TooLongCount)
            : null;

    /// <summary>False for a mode this version does not know, which stored history can hold.</summary>
    private static bool Grades(SightReadingSessionSummary summary, GradedAxes axis)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return Enum.IsDefined(summary.Mode) && summary.Mode.GetGradedAxes().HasFlag(axis);
    }

    private static SessionScore? CreateScore(SightReadingSessionSummary summary, int? correct) =>
        summary.PromptCount > 0 && correct is { } count ? new SessionScore(count, summary.PromptCount) : null;
}
