namespace PianoMapper.Music;

/// <summary>Where a score's pedal marks have the sustain pedal down.</summary>
internal static class ScorePedal
{
    private const double BeatComparisonTolerance = 1e-9;

    /// <summary>
    /// The beats the pedal is down for, in order and without overlaps. A change ends one span and starts the next. A "Ped."
    /// without a release lasts until the next one, but not past its own measure: a longer guess would blur the harmonies of a
    /// piece that prints one "Ped." for all of it (see <see cref="ScorePedalThroughout"/>), or whose release was lost in
    /// recognition. For the same reason a release that opens the score, as where a range starts under the pedal, holds it from
    /// the start of its own measure.
    /// </summary>
    internal static IReadOnlyList<ScorePedalSpan> GetSpans(Score score)
    {
        double[] measureStartBeats = ScoreDerivation.GetMeasureStartBeats(score);
        var marks = score.Measures
            .SelectMany((measure, index) => (measure.Directions ?? [])
                .Where(direction => IsPedalMark(direction.Kind))
                .Select(direction => (direction.Kind, Measure: index, Beat: measureStartBeats[index] + direction.BeatOffset)))
            // Where one pedal ends and the next one starts, the release comes first.
            .OrderBy(mark => mark.Beat)
            .ThenByDescending(mark => mark.Kind == ScoreDirectionKind.PedalStop)
            .ToArray();
        var spans = new List<ScorePedalSpan>();
        double? downBeat = marks is [{ Kind: not ScoreDirectionKind.PedalStart } first, ..]
            ? measureStartBeats[first.Measure]
            : null;
        double downMeasureEnd = 0;
        foreach ((ScoreDirectionKind kind, int measure, double beat) in marks)
        {
            if (downBeat is { } start)
            {
                AddSpan(start, kind == ScoreDirectionKind.PedalStart ? Math.Min(beat, downMeasureEnd) : beat);
            }

            downBeat = kind == ScoreDirectionKind.PedalStop ? null : beat;
            downMeasureEnd = measureStartBeats[measure + 1];
        }

        if (downBeat is { } lastStart)
        {
            AddSpan(lastStart, downMeasureEnd);
        }

        return spans;

        void AddSpan(double start, double end)
        {
            if (end > start + BeatComparisonTolerance)
            {
                spans.Add(new ScorePedalSpan(start, end));
            }
        }
    }

    internal static bool IsPedalMark(ScoreDirectionKind kind) =>
        kind is ScoreDirectionKind.PedalStart or ScoreDirectionKind.PedalStop or ScoreDirectionKind.PedalChange;
}
