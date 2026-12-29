using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PianoMapper.Music;
using PianoMapper.Web.Components;

namespace PianoMapper.Web.Practice;

/// <summary>
/// The thumb-to-little-finger reach the learner chose for each hand, in white-key centre spacings. The browser
/// storage format lives in <see cref="FingeringProfileSettingsJson"/>.
/// </summary>
internal sealed record FingeringProfileSettings(
    double RightComfortable,
    double RightMaximum,
    double LeftComfortable,
    double LeftMaximum)
{
    internal const double MinimumReach = 0;
    internal const double MaximumReach = 12;

    internal static FingeringProfileSettings Default { get; } = new(
        ScoreFingeringProfile.DefaultThumbToLittleFingerReach.ComfortableWhiteKeySpan,
        ScoreFingeringProfile.DefaultThumbToLittleFingerReach.MaximumWhiteKeySpan,
        ScoreFingeringProfile.DefaultThumbToLittleFingerReach.ComfortableWhiteKeySpan,
        ScoreFingeringProfile.DefaultThumbToLittleFingerReach.MaximumWhiteKeySpan);

    private static readonly string[] IntervalNames =
    [
        "Unison", "2nd", "3rd", "4th", "5th", "6th", "7th", "8th", "9th", "10th", "11th", "12th", "13th",
    ];

    internal static IReadOnlyList<DropdownOption> GetReachOptions(double currentReach) =>
        Enumerable.Range((int)MinimumReach, (int)MaximumReach + 1)
            .Select(span => (double)span)
            .Append(currentReach)
            .Distinct()
            .Order()
            .Select(span => new DropdownOption(
                span.ToString(CultureInfo.InvariantCulture),
                GetReachLabel(span),
                GetReachHint(span)))
            .ToArray();

    private static string GetReachLabel(double span)
    {
        if (span == 7)
        {
            return "Octave";
        }

        int wholeSteps = (int)span;
        return span == wholeSteps ? IntervalNames[wholeSteps] : $"{IntervalNames[wholeSteps]}–{IntervalNames[wholeSteps + 1]}";
    }

    private static string GetReachHint(double span)
    {
        int steps = (int)span;
        string endpoint = $"{"CDEFGAB"[steps % 7]}{4 + (steps / 7)}";
        return span == steps ? $"C4–{endpoint}" :
            string.Create(CultureInfo.InvariantCulture, $"C4–{endpoint} + {span - steps:0.##} key widths");
    }

    /// <summary>Whether both hands have a supported reach whose comfortable span does not exceed its maximum.</summary>
    internal bool IsValid => IsValidHand(RightComfortable, RightMaximum) && IsValidHand(LeftComfortable, LeftMaximum);

    internal static bool TryParseReach(string? text, out double reach) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out reach) && IsSupportedReach(reach);

    /// <summary>
    /// Applies a selected reach. A rejected edit returns the current settings unchanged with the reason,
    /// so the caller keeps showing the last accepted values.
    /// </summary>
    internal bool TryEditReach(
        Staff hand,
        bool isMaximum,
        string? text,
        out FingeringProfileSettings edited,
        [NotNullWhen(false)] out string? rejection)
    {
        edited = this;
        if (!TryParseReach(text, out double reach))
        {
            rejection = "Choose a fingering reach between unison and a 13th.";
            return false;
        }

        FingeringProfileSettings candidate = WithReach(hand, isMaximum, reach);
        if (!candidate.IsValid)
        {
            rejection = "A comfortable reach cannot be wider than its maximum reach.";
            return false;
        }

        edited = candidate;
        rejection = null;
        return true;
    }

    internal FingeringProfileSettings WithReach(Staff hand, bool isMaximum, double reach) => (hand, isMaximum) switch
    {
        (Staff.Treble, false) => this with { RightComfortable = reach },
        (Staff.Treble, true) => this with { RightMaximum = reach },
        (Staff.Bass, false) => this with { LeftComfortable = reach },
        (Staff.Bass, true) => this with { LeftMaximum = reach },
        _ => throw new ArgumentOutOfRangeException(nameof(hand)),
    };

    internal ScoreFingeringProfile ToProfile() => ScoreFingeringProfile.CreateWithThumbToLittleFingerReach(
        new FingeringReach(RightComfortable, RightMaximum),
        new FingeringReach(LeftComfortable, LeftMaximum));

    internal static bool IsValidHand(double comfortable, double maximum) =>
        IsSupportedReach(comfortable) && IsSupportedReach(maximum) && comfortable <= maximum;

    private static bool IsSupportedReach(double reach) =>
        double.IsFinite(reach) && reach is >= MinimumReach and <= MaximumReach;
}
