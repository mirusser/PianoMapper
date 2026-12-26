using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// Immutable score timing lookups shared by all geometry in one cached score window.
/// </summary>
internal sealed class ScoreTimingIndex
{
    private readonly double[] measureStartBeats;

    private ScoreTimingIndex(
        double[] measureStartBeats,
        int[] keyFifthsByMeasure,
        TimeSignature[] metersByMeasure,
        ScoreTimeSymbol?[] timeSymbolsByMeasure)
    {
        this.measureStartBeats = measureStartBeats;
        KeyFifthsByMeasure = keyFifthsByMeasure;
        MetersByMeasure = metersByMeasure;
        TimeSymbolsByMeasure = timeSymbolsByMeasure;
    }

    internal IReadOnlyList<int> KeyFifthsByMeasure { get; }

    /// <summary>The written meter in effect in every measure.</summary>
    internal IReadOnlyList<TimeSignature> MetersByMeasure { get; }

    /// <summary>The sign that meter is printed as, or null for numbers.</summary>
    internal IReadOnlyList<ScoreTimeSymbol?> TimeSymbolsByMeasure { get; }

    internal static ScoreTimingIndex Create(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);

        var measureStarts = new double[score.Measures.Count + 1];
        for (int measureIndex = 0; measureIndex < score.Measures.Count; measureIndex++)
        {
            measureStarts[measureIndex + 1] = measureStarts[measureIndex] +
                (score.Measures[measureIndex].LengthInBeats ?? score.TimeSignature.Numerator);
        }

        return new ScoreTimingIndex(
            measureStarts,
            ScoreKeys.GetKeyFifthsByMeasure(score),
            ScoreMeters.GetMetersByMeasure(score),
            ScoreMeters.GetSymbolsByMeasure(score));
    }

    internal double GetMeasureStartBeats(int measureIndex) => measureStartBeats[measureIndex];

    internal int FindMeasureIndex(double absoluteBeats)
    {
        int index = Array.BinarySearch(measureStartBeats, absoluteBeats);
        if (index >= 0)
        {
            return Math.Min(index, measureStartBeats.Length - 2);
        }

        return (~index) - 1;
    }
}
