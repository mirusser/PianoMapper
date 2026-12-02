namespace PianoMapper.Web.Rendering;

/// <summary>
/// The shared horizontal geometry of one measure in a cached score window: its even time axis, and where its heads stand
/// beside it.
/// </summary>
/// <param name="SignatureStartX">Where a new key signature starts: the measure's barline, or past the repeat sign there.</param>
/// <param name="StartX">Where the measure's first moment is: its barline, or past the repeat sign and key signature there.</param>
/// <param name="EndX">Where the measure's time ends: the next barline, or the repeat sign there.</param>
/// <param name="HeadAreaStartX">The least X that a head may have.</param>
/// <param name="HeadAreaEndX">The greatest X that a head may have.</param>
/// <param name="Heads">Where the heads of each onset stand, in order.</param>
internal readonly record struct ScoreNotationMeasureLayout(
    double SignatureStartX,
    double StartX,
    double EndX,
    double LengthInBeats,
    double HeadAreaStartX,
    double HeadAreaEndX,
    IReadOnlyList<(double Beat, double X)> Heads)
{
    /// <summary>Maps a beat onto the measure's time axis, independently of notation placement.</summary>
    internal double GetTimeX(double beat) => double.Lerp(StartX, EndX, beat / LengthInBeats);

    /// <summary>The column of the heads at a beat; a beat between two onsets is as far between their columns.</summary>
    internal float GetHeadX(double beat)
    {
        (double Beat, double X) before = (0, HeadAreaStartX);
        foreach ((double Beat, double X) after in Heads.Append((LengthInBeats, HeadAreaEndX)))
        {
            if (beat <= after.Beat)
            {
                double progress = after.Beat <= before.Beat ? 1 : (beat - before.Beat) / (after.Beat - before.Beat);
                return (float)double.Lerp(before.X, after.X, progress);
            }

            before = after;
        }

        return (float)before.X;
    }
}
