namespace PianoMapper.Music;

public static class ScoreTiming
{
    private const double BeatComparisonTolerance = 1e-9;
    private static readonly ScoreBarline plainBarline = new();

    public static Score Apply(Score source, TimeSignature timeSignature, Tempo tempo)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.TimeSignature == timeSignature)
        {
            return source with { Tempo = tempo };
        }

        double targetBeatsPerSourceBeat = MusicalTime.GetBeats(
            source.TimeSignature.BeatNoteValue,
            timeSignature);
        ScoreNote[] notes = source.Measures
            .SelectMany(measure => measure.Notes)
            .Select(note => MapNote(note, source, timeSignature, targetBeatsPerSourceBeat))
            .ToArray();
        ScoreRest[] rests = source.Measures
            .SelectMany(measure => measure.Rests)
            .Select(rest => MapRest(rest, source, timeSignature, targetBeatsPerSourceBeat))
            .ToArray();

        double targetBeatCount = ScoreDerivation.GetMeasureStartBeats(source, source.Measures.Count) *
            targetBeatsPerSourceBeat;
        int measureCount = source.Measures.Count == 0
            ? 0
            : Math.Max(1, (int)Math.Ceiling(
                (targetBeatCount - BeatComparisonTolerance) / timeSignature.Numerator));
        int eventMeasureCount = notes.Select(note => note.MeasureIndex)
            .Concat(rests.Select(rest => rest.MeasureIndex))
            .DefaultIfEmpty(-1)
            .Max() + 1;
        measureCount = Math.Max(measureCount, eventMeasureCount);

        var marks = MapMeasureMarks(source, timeSignature, targetBeatsPerSourceBeat, measureCount);
        int initialKeyFifths = marks[0].KeyFifths ?? source.KeyFifths;
        ScoreMeasure[] measures = Enumerable.Range(0, measureCount)
            .Select(measureIndex => new ScoreMeasure(
                notes.Where(note => note.MeasureIndex == measureIndex).ToArray(),
                rests.Where(rest => rest.MeasureIndex == measureIndex).ToArray(),
                measureIndex > 0 ? marks[measureIndex].KeyFifths : null,
                marks[measureIndex].LeftBarline,
                marks[measureIndex].RightBarline,
                marks[measureIndex].Directions.Count == 0 ? null : marks[measureIndex].Directions)
            {
                GraceNotes = marks[measureIndex].GraceNotes,
            })
            .ToArray();
        return source with
        {
            TimeSignature = timeSignature,
            TimeSymbol = null,
            Tempo = tempo,
            KeyFifths = initialKeyFifths,
            Measures = measures,
        };
    }

    /// <summary>
    /// What to save of a <paramref name="source"/> that is <paramref name="shown"/> in another meter: the shown score, unless
    /// that meter has no place for the source's repeats, endings and jumps or changes the written meter sequence.
    /// In that case save the source in its own meter, at the tempo that sounds like the shown one.
    /// </summary>
    public static Score GetScoreToSave(Score source, Score shown)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(shown);
        bool losesMeterChanges = source.Measures.Any(measure => measure.TimeSignature is not null) &&
            !shown.Measures.Any(measure => measure.TimeSignature is not null);
        if (!losesMeterChanges && (!HasRepeatsOrJumps(source) || HasRepeatsOrJumps(shown)))
        {
            return shown;
        }

        double sourceBeatsPerShownBeat = MusicalTime.GetBeats(shown.TimeSignature.BeatNoteValue, source.TimeSignature);
        return Apply(
            source,
            source.TimeSignature,
            new Tempo(shown.Tempo.BeatsPerMinute * sourceBeatsPerShownBeat));
    }

    private static bool HasRepeatsOrJumps(Score score) =>
        score.Measures.Any(measure => HasRepeatOrEnding(measure.LeftBarline) || HasRepeatOrEnding(measure.RightBarline)) ||
        ScoreJumps.Find(score).Returns.Count > 0;

    private sealed class MeasureMarks
    {
        internal int? KeyFifths { get; set; }

        internal ScoreBarline? LeftBarline { get; set; }

        internal ScoreBarline? RightBarline { get; set; }

        internal List<ScoreDirection> Directions { get; } = [];

        internal List<ScoreGraceNote> GraceNotes { get; } = [];
    }

    // Key changes, barline signs, directions and grace notes belong to where they sit in the source; under the new bar lines
    // they go to the measure that holds that musical position, which is the same measure when the meter is unchanged.
    // Repeats, endings and jumps mean something only on a barline, and only together: unless all of them still fall on one,
    // none is kept.
    private static MeasureMarks[] MapMeasureMarks(
        Score source,
        TimeSignature targetTimeSignature,
        double targetBeatsPerSourceBeat,
        int targetMeasureCount)
    {
        MeasureMarks[] marks = Enumerable.Range(0, targetMeasureCount).Select(_ => new MeasureMarks()).ToArray();
        ScoreJumps jumps = ScoreJumps.Find(source);
        bool keepsRepeats = DoRepeatsFallOnBarlines(source, jumps, targetTimeSignature, targetBeatsPerSourceBeat);
        var jumpMarks = new Dictionary<ScoreDirection, ScoreJumpMark>(
            jumps.Marks.SelectMany(mark => mark.Directions.Select(direction => KeyValuePair.Create(direction, mark))),
            ReferenceEqualityComparer.Instance);
        // A segno or coda sign on a barline goes with the jumps. In a score without them it only marks the place.
        ScoreBarline WithoutLostJump(ScoreBarline barline) => keepsRepeats || jumps.Marks.Count == 0
            ? barline
            : barline with { Mark = null, MarkCount = plainBarline.MarkCount };
        for (int sourceIndex = 0; sourceIndex < source.Measures.Count; sourceIndex++)
        {
            ScoreMeasure measure = source.Measures[sourceIndex];
            double startBeats = ScoreDerivation.GetMeasureStartBeats(source, sourceIndex);
            double endBeats = ScoreDerivation.GetMeasureStartBeats(source, sourceIndex + 1);
            (int startMeasure, _) = MapPosition(startBeats, targetTimeSignature, targetBeatsPerSourceBeat);
            (int endMeasure, _) = MapPosition(
                endBeats - BeatComparisonTolerance * 10,
                targetTimeSignature,
                targetBeatsPerSourceBeat);
            startMeasure = Math.Min(startMeasure, targetMeasureCount - 1);
            endMeasure = Math.Min(endMeasure, targetMeasureCount - 1);
            if (measure.KeyFifths is { } keyFifths)
            {
                marks[startMeasure].KeyFifths = keyFifths;
            }

            if (measure.LeftBarline is { } leftBarline)
            {
                marks[startMeasure].LeftBarline = MapBarline(WithoutLostJump(leftBarline), marks[startMeasure].LeftBarline, keepsRepeats);
            }

            if (measure.RightBarline is { } rightBarline)
            {
                marks[endMeasure].RightBarline = MapBarline(WithoutLostJump(rightBarline), marks[endMeasure].RightBarline, keepsRepeats);
            }

            foreach (ScoreDirection direction in measure.Directions ?? [])
            {
                (int directionMeasure, double directionOffset) = MapPosition(
                    startBeats + direction.BeatOffset,
                    targetTimeSignature,
                    targetBeatsPerSourceBeat);
                if (jumpMarks.TryGetValue(direction, out ScoreJumpMark? jumpMark))
                {
                    if (!keepsRepeats)
                    {
                        continue;
                    }

                    // It stays in the measure at its barline, which can start or end inside the source measure.
                    (int boundary, _) = MapPosition(
                        ScoreDerivation.GetMeasureStartBeats(source, jumpMark.Boundary),
                        targetTimeSignature,
                        targetBeatsPerSourceBeat);
                    bool endsMeasure = jumpMark.EndsMeasure || boundary == targetMeasureCount;
                    int jumpMeasure = endsMeasure ? boundary - 1 : boundary;
                    directionOffset = directionMeasure == jumpMeasure ? directionOffset
                        : endsMeasure && directionMeasure > jumpMeasure ? targetTimeSignature.Numerator
                        : 0;
                    directionMeasure = jumpMeasure;
                }

                marks[Math.Min(directionMeasure, targetMeasureCount - 1)].Directions.Add(
                    direction with { BeatOffset = directionOffset });
            }

            foreach (ScoreGraceNote graceNote in measure.GraceNotes)
            {
                double beats = startBeats + graceNote.BeatOffset;
                (int graceMeasure, double graceOffset) = MapPosition(beats, targetTimeSignature, targetBeatsPerSourceBeat);
                bool endsMeasure = beats >= endBeats - BeatComparisonTolerance && graceOffset == 0;
                marks[Math.Min(endsMeasure ? graceMeasure - 1 : graceMeasure, targetMeasureCount - 1)].GraceNotes.Add(
                    graceNote with { BeatOffset = endsMeasure ? targetTimeSignature.Numerator : graceOffset });
            }
        }

        return marks;
    }

    private static bool DoRepeatsFallOnBarlines(
        Score source,
        ScoreJumps jumps,
        TimeSignature targetTimeSignature,
        double targetBeatsPerSourceBeat)
    {
        bool IsOnBarline(int sourceMeasure) =>
            MapPosition(
                ScoreDerivation.GetMeasureStartBeats(source, sourceMeasure),
                targetTimeSignature,
                targetBeatsPerSourceBeat).BeatOffset == 0;

        return source.Measures
            .Select((measure, index) =>
                (!HasRepeatOrEnding(measure.LeftBarline) || IsOnBarline(index)) &&
                (!HasRepeatOrEnding(measure.RightBarline) || IsOnBarline(index + 1)))
            .All(isOnBarline => isOnBarline) &&
            jumps.Marks.All(mark => IsOnBarline(mark.Boundary));
    }

    private static bool HasRepeatOrEnding(ScoreBarline? barline) =>
        barline is { Repeat: not null } or { Ending: not null };

    /// <summary>
    /// What a source barline leaves on the target measure it lands in, where <paramref name="existing"/> is what an earlier
    /// source measure left there.
    /// </summary>
    private static ScoreBarline? MapBarline(ScoreBarline barline, ScoreBarline? existing, bool keepsRepeats)
    {
        if (!HasRepeatOrEnding(barline))
        {
            ScoreBarline merged = existing is not null && HasRepeatOrEnding(existing)
                ? barline with { Repeat = existing.Repeat, RepeatTimes = existing.RepeatTimes, Ending = existing.Ending }
                : barline;
            return existing?.Mark is null ? merged : merged with { Mark = existing.Mark, MarkCount = existing.MarkCount };
        }

        if (keepsRepeats)
        {
            return barline;
        }

        ScoreBarline remaining = barline with { Repeat = null, RepeatTimes = plainBarline.RepeatTimes, Ending = null };
        return remaining == plainBarline ? existing : remaining;
    }

    private static ScoreNote MapNote(
        ScoreNote note,
        Score source,
        TimeSignature targetTimeSignature,
        double targetBeatsPerSourceBeat)
    {
        (int MeasureIndex, double BeatOffset) position = MapPosition(
            ScoreDerivation.GetOnsetBeats(source, note),
            targetTimeSignature,
            targetBeatsPerSourceBeat);
        return note with
        {
            MeasureIndex = position.MeasureIndex,
            BeatOffset = position.BeatOffset,
        };
    }

    private static ScoreRest MapRest(
        ScoreRest rest,
        Score source,
        TimeSignature targetTimeSignature,
        double targetBeatsPerSourceBeat)
    {
        double sourceAbsoluteBeat =
            ScoreDerivation.GetMeasureStartBeats(source, rest.MeasureIndex) + rest.BeatOffset;
        (int MeasureIndex, double BeatOffset) position = MapPosition(
            sourceAbsoluteBeat,
            targetTimeSignature,
            targetBeatsPerSourceBeat);
        return rest with
        {
            MeasureIndex = position.MeasureIndex,
            BeatOffset = position.BeatOffset,
        };
    }

    private static (int MeasureIndex, double BeatOffset) MapPosition(
        double sourceAbsoluteBeat,
        TimeSignature targetTimeSignature,
        double targetBeatsPerSourceBeat)
    {
        double targetAbsoluteBeat = sourceAbsoluteBeat * targetBeatsPerSourceBeat;
        int measureIndex = (int)Math.Floor(targetAbsoluteBeat / targetTimeSignature.Numerator);
        double beatOffset = targetAbsoluteBeat - (measureIndex * targetTimeSignature.Numerator);
        if (Math.Abs(beatOffset) <= BeatComparisonTolerance)
        {
            beatOffset = 0;
        }
        else if (Math.Abs(targetTimeSignature.Numerator - beatOffset) <= BeatComparisonTolerance)
        {
            measureIndex++;
            beatOffset = 0;
        }

        return (measureIndex, beatOffset);
    }
}
