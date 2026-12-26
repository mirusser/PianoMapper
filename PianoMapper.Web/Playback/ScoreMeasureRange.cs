using PianoMapper.Music;

namespace PianoMapper.Web.Playback;

internal static class ScoreMeasureRange
{
    /// <summary>
    /// The selection to keep when the piece gets another number of measures (another meter): the whole piece if it was the
    /// whole piece, otherwise the same measures as far as they still exist.
    /// </summary>
    internal static (int First, int Last) Fit(
        int firstMeasureIndex,
        int lastMeasureIndex,
        int previousMeasureCount,
        int measureCount)
    {
        int lastIndex = Math.Max(0, measureCount - 1);
        bool isWholePiece = firstMeasureIndex == 0 && lastMeasureIndex == previousMeasureCount - 1;
        return isWholePiece
            ? (0, lastIndex)
            : (Math.Min(firstMeasureIndex, lastIndex), Math.Min(lastMeasureIndex, lastIndex));
    }

    internal static Score Create(Score score, int firstMeasureIndex, int lastMeasureIndex)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentOutOfRangeException.ThrowIfNegative(firstMeasureIndex);
        if (firstMeasureIndex >= score.Measures.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(firstMeasureIndex));
        }

        if (lastMeasureIndex < firstMeasureIndex || lastMeasureIndex >= score.Measures.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(lastMeasureIndex));
        }

        int[] keyFifthsByMeasure = ScoreKeys.GetKeyFifthsByMeasure(score);
        TimeSignature openingMeter = ScoreMeters.GetMetersByMeasure(score)[firstMeasureIndex];
        ScoreTimeSymbol? openingSymbol = ScoreMeters.GetSymbolsByMeasure(score)[firstMeasureIndex];
        var measures = score.Measures
            .Skip(firstMeasureIndex)
            .Take(lastMeasureIndex - firstMeasureIndex + 1)
            .Select((measure, index) => measure with
            {
                Notes = measure.Notes
                    .Select(note => note with { MeasureIndex = index })
                    .ToArray(),
                Rests = measure.Rests
                    .Select(rest => rest with { MeasureIndex = index })
                    .ToArray(),
                // The range opens in whatever key was in effect there, so its first measure states no change.
                KeyFifths = index == 0 ? null : measure.KeyFifths,
                // Its meter is stated there instead: the score's own one stays the unit that all its beats are counted in.
                TimeSignature = index > 0 ? measure.TimeSignature
                    : openingMeter == score.TimeSignature ? null
                    : openingMeter,
                TimeSymbol = index > 0 ? measure.TimeSymbol
                    : openingMeter == score.TimeSignature ? null
                    : openingSymbol,
            })
            .ToArray();

        return score with
        {
            KeyFifths = keyFifthsByMeasure[firstMeasureIndex],
            TimeSymbol = openingMeter == score.TimeSignature ? openingSymbol : score.TimeSymbol,
            Measures = measures,
        };
    }
}
