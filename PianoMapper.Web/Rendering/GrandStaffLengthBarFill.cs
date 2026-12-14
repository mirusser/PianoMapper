namespace PianoMapper.Web.Rendering;

/// <summary>
/// How far the learner's key has filled one length bar in an exercise that waits for them. There is no cursor to fill it
/// behind, so each press runs on its own clock: the browser fills the bar from its left edge at
/// <paramref name="StartSeconds"/> to its right edge at <paramref name="EndSeconds"/>, both on the audio clock, and stops at
/// <paramref name="ReleasedSeconds"/>.
/// </summary>
/// <param name="LengthBarIndex">The bar's index in <see cref="GrandStaffScene.LengthBars"/>.</param>
/// <param name="ReleasedSeconds">When the key came up, null while it is held.</param>
public readonly record struct GrandStaffLengthBarFill(
    int LengthBarIndex,
    double StartSeconds,
    double EndSeconds,
    double? ReleasedSeconds);
