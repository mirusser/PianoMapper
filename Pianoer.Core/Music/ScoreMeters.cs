namespace Pianoer.Music;

public static class ScoreMeters
{
    private const double BeatComparisonTolerance = 1e-9;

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

    /// <summary>
    /// How long a run of the score is counted in, in beats of <see cref="Score.TimeSignature"/>: a full measure, and before a
    /// pickup also the beats that come before it in its measure, so that beat 1 of the count is always beat 1 of the music.
    /// </summary>
    public static double GetCountInBeats(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);
        return score.TimeSignature.Numerator + GetBeatsBeforePickup(score);
    }

    /// <summary>How many beats of the count-in click: a pickup can start between two.</summary>
    public static int GetCountInClickCount(Score score) =>
        (int)Math.Ceiling(GetCountInBeats(score) - BeatComparisonTolerance);

    /// <summary>The beats a metronome clicks for a run that is counted in from <paramref name="countInStart"/>, then the score's own.</summary>
    public static IReadOnlyList<MetronomeSection> GetRunMetronomeSections(Score score, TimeSpan countInStart)
    {
        TimeSpan scoreStart = countInStart + MusicalTime.BeatsToDuration(GetCountInBeats(score), score.Tempo);
        var countIn = new MetronomeSection(countInStart, new MetronomeGrid(countInStart, score.Tempo, score.TimeSignature));
        return GetMetronomeSections(score, scoreStart, countIn);
    }

    /// <summary>
    /// The beats a metronome clicks along with a score whose first measure starts at <paramref name="scoreStart"/>: those of
    /// every measure in its written meter, with beat 1 on the barlines. A pickup is the end of a measure, and a measure that is
    /// short is completed by the next one if that fits, as the last measure before a repeat is by the pickup the repeat starts
    /// with. A <paramref name="countIn"/> comes first and goes on into the score if their beats agree.
    /// </summary>
    public static IReadOnlyList<MetronomeSection> GetMetronomeSections(
        Score score,
        TimeSpan scoreStart,
        MetronomeSection? countIn = null)
    {
        TimeSignature[] meters = GetMetersByMeasure(score);
        double[] startBeats = ScoreDerivation.GetMeasureStartBeats(score);
        List<MetronomeSection> sections = countIn is null ? [] : [countIn];
        MetronomeGrid? grid = countIn?.Grid;
        double filledBeats = 0;
        for (int index = 0; index < meters.Length; index++)
        {
            TimeSignature meter = meters[index];
            double beatLength = MusicalTime.GetBeats(meter.BeatNoteValue, score.TimeSignature);
            double fullLength = meter.Numerator * beatLength;
            double length = startBeats[index + 1] - startBeats[index];
            if (index == 0)
            {
                filledBeats = GetBeatsBeforePickup(score);
            }
            else if (meter != meters[index - 1] || filledBeats + length > fullLength + BeatComparisonTolerance)
            {
                filledBeats = 0;
            }

            TimeSpan beatOne = GetTime(startBeats[index] - filledBeats);
            if (grid is null || meter != grid.TimeSignature || !IsBeatOne(grid, beatOne))
            {
                grid = new MetronomeGrid(beatOne, new Tempo(score.Tempo.BeatsPerMinute / beatLength), meter);
                sections.Add(new MetronomeSection(GetTime(startBeats[index]), grid));
            }

            filledBeats += length;
            if (filledBeats > fullLength - BeatComparisonTolerance)
            {
                filledBeats = 0;
            }
        }

        return sections;

        TimeSpan GetTime(double beats) => scoreStart + MusicalTime.BeatsToDuration(beats, score.Tempo);

        static bool IsBeatOne(MetronomeGrid grid, TimeSpan time) =>
            grid.GetNearestBeatIndex(time) % grid.TimeSignature.Numerator == 0 &&
            grid.GetDeviation(time).Duration() < TimeSpan.FromMilliseconds(1);
    }

    // A short first measure that a barline of its own closes, as before a repeat, is no pickup: its end is what is missing.
    private static double GetBeatsBeforePickup(Score score)
    {
        if (score.Measures is not [{ LengthInBeats: { } length, RightBarline: null } first, ..])
        {
            return 0;
        }

        TimeSignature meter = first.TimeSignature ?? score.TimeSignature;
        double fullLength = meter.Numerator * MusicalTime.GetBeats(meter.BeatNoteValue, score.TimeSignature);
        return Math.Max(0, fullLength - length);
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
