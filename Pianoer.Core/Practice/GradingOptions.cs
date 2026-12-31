using Pianoer.Music;

namespace Pianoer.Practice;

public sealed record GradingOptions
{
    /// <summary>
    /// How far a hold may stray from the written length, as a fraction of that length, in a timed run and while the score
    /// waits (<see cref="NoteReadingSession"/>). Players routinely lift a key early, so a hold is not judged as tightly as an
    /// onset.
    /// </summary>
    internal const double HoldToleranceRatio = 0.5;

    /// <summary>
    /// Ten fingers never land together, so a chord is one event: it is played when its first key goes down, in a timed run and
    /// while the score waits. A key that comes later than this after that key is not played with it and is judged by itself.
    /// </summary>
    private static readonly TimeSpan MaximumChordSpread = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// How near a note's onset a key counts for it at any tempo. Slower music gives a right key longer; see
    /// <see cref="ExpectedNotes"/>.
    /// </summary>
    public TimeSpan OnsetTolerance { get; init; } = TimeSpan.FromMilliseconds(200);

    public TimeSpan OnTimeTolerance { get; init; } = TimeSpan.FromMilliseconds(60);

    public double MinimumDurationRatio { get; init; } = 1 - HoldToleranceRatio;

    public double MaximumDurationRatio { get; init; } = 1 + HoldToleranceRatio;

    /// <summary>
    /// Whether a right key is early or late. When it isn't graded, a right key is right whenever it counts for its note.
    /// </summary>
    public bool GradeOnset { get; init; } = true;

    /// <summary>
    /// Whether a right key is held too short or too long, and whether a held key must be released before a time-driven run can
    /// finish. Modes that do not grade duration can finish at the final onset window; duration-graded modes wait for the
    /// release, up to the maximum allowed hold.
    /// </summary>
    public bool GradeDuration { get; init; } = true;

    /// <summary>
    /// Any key matches an expected note within the onset window (rhythm-only practice): a note is graded on when
    /// and for how long it was played, never on which key, so <see cref="Verdict.WrongPitch"/> is never produced.
    /// </summary>
    public bool IgnorePitch { get; init; }

    /// <summary>The beats of the meter that make one felt pulse: 3 in 6/8, else 1.</summary>
    public int BeatsPerPulse { get; init; } = 1;

    internal static bool IsPlayedWith(TimeSpan firstChordKey, TimeSpan key) => key - firstChordKey <= MaximumChordSpread;

    /// <summary>What a timed run judges in <paramref name="mode"/>; see <see cref="NoteReadingModeExtensions.GetTimedRunAxes"/>.</summary>
    public static GradingOptions ForMode(NoteReadingMode mode, TimeSpan onTimeTolerance)
    {
        GradedAxes axes = mode.GetTimedRunAxes();
        return new GradingOptions
        {
            OnTimeTolerance = onTimeTolerance,
            IgnorePitch = !axes.HasFlag(GradedAxes.Pitch),
            GradeOnset = axes.HasFlag(GradedAxes.Onset),
            GradeDuration = axes.HasFlag(GradedAxes.Duration),
        };
    }

    internal static GradingOptions ForScore(GradingOptions options, Score score) => options with
    {
        BeatsPerPulse = new MetronomeGrid(TimeSpan.Zero, score.Tempo, score.TimeSignature).BeatsPerGroup,
    };
}
