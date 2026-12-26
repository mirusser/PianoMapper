namespace PianoMapper.Music;

public static class ScoreMeters
{
    /// <summary>
    /// The written meter in effect in every measure: <see cref="Score.TimeSignature"/> until a measure's own
    /// <see cref="ScoreMeasure.TimeSignature"/> changes it, then that meter until the next change. Lengths and onsets stay in
    /// beats of <see cref="Score.TimeSignature"/> throughout.
    /// </summary>
    public static TimeSignature[] GetMetersByMeasure(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);

        var meters = new TimeSignature[score.Measures.Count];
        TimeSignature current = score.TimeSignature;
        for (int index = 0; index < meters.Length; index++)
        {
            current = score.Measures[index].TimeSignature ?? current;
            meters[index] = current;
        }

        return meters;
    }

    /// <summary>The sign that the meter in effect in every measure is printed as, or null for numbers.</summary>
    public static ScoreTimeSymbol?[] GetSymbolsByMeasure(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);

        var symbols = new ScoreTimeSymbol?[score.Measures.Count];
        ScoreTimeSymbol? current = score.TimeSymbol;
        for (int index = 0; index < symbols.Length; index++)
        {
            ScoreMeasure measure = score.Measures[index];
            current = measure.TimeSignature is null ? current : measure.TimeSymbol;
            symbols[index] = current;
        }

        return symbols;
    }
}
