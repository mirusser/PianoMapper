using System.Collections.Frozen;

namespace PianoMapper.Music;

/// <summary>
/// A score as it is performed: <see cref="Played"/> has the measures of <see cref="Written"/> in the order they are played,
/// each pass with notes of its own, so playback, practice and note checking run on it without knowing about repeats. The maps
/// translate back to the notation on screen. <see cref="Played"/> is never shown, edited, addressed or saved.
/// </summary>
public sealed class ScorePerformance
{
    private const double BeatComparisonTolerance = 1e-9;
    private static readonly ScoreDirection[] NoDirections = [];

    // By reference: a note's equality compares some twenty members, and this is looked up for every verdict.
    private readonly IReadOnlyDictionary<ScoreNote, ScoreNote[]> writtenNotes;

    private ScorePerformance(
        Score written,
        Score played,
        IReadOnlyList<int> writtenMeasures,
        IReadOnlyList<ScorePerformanceSegment> segments,
        IReadOnlyDictionary<ScoreNote, ScoreNote[]> writtenNotes)
    {
        Written = written;
        Played = played;
        WrittenMeasures = writtenMeasures;
        Segments = segments;
        PlayedMeasureStartBeats = ScoreDerivation.GetMeasureStartBeats(played);
        this.writtenNotes = writtenNotes;
    }

    /// <summary>The score on screen.</summary>
    public Score Written { get; }

    /// <summary>The score that sounds and is graded; <see cref="Written"/> itself when nothing repeats.</summary>
    public Score Played { get; }

    /// <summary>True when the measures are played as they are written, so played and written beats are the same.</summary>
    public bool IsLinear => ReferenceEquals(Played, Written);

    /// <summary>The written measure index of each played measure.</summary>
    public IReadOnlyList<int> WrittenMeasures { get; }

    /// <summary>The played beat each played measure starts at, and the end of the last one.</summary>
    public IReadOnlyList<double> PlayedMeasureStartBeats { get; }

    /// <summary>
    /// One segment for every run, none when the performance is linear. When the performance ends before the notation does, a
    /// last one maps everything after its end to after the notation's end.
    /// </summary>
    public IReadOnlyList<ScorePerformanceSegment> Segments { get; }

    /// <summary>The performance of a score whose repeats are not followed.</summary>
    public static ScorePerformance CreateLinear(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);
        return new ScorePerformance(
            score,
            score,
            [.. Enumerable.Range(0, score.Measures.Count)],
            [],
            FrozenDictionary<ScoreNote, ScoreNote[]>.Empty);
    }

    /// <summary>
    /// The performance of the measures <paramref name="firstMeasure"/> to <paramref name="lastMeasure"/> of
    /// <paramref name="loadedScore"/>, following its repeats, endings and jumps (see <see cref="ScorePlayOrder"/>).
    /// </summary>
    /// <param name="selectedScore">Those measures as a score of their own, as they are shown.</param>
    public static ScorePerformance Create(Score loadedScore, Score selectedScore, int firstMeasure, int lastMeasure)
    {
        ArgumentNullException.ThrowIfNull(loadedScore);
        ArgumentNullException.ThrowIfNull(selectedScore);
        if (loadedScore.Measures.Count == 0)
        {
            return CreateLinear(selectedScore);
        }

        int[] order =
            [.. ScorePlayOrder.Create(loadedScore, firstMeasure, lastMeasure).Select(measure => measure - firstMeasure)];
        if (order.SequenceEqual(Enumerable.Range(0, selectedScore.Measures.Count)))
        {
            return CreateLinear(selectedScore);
        }

        var writtenNotes = new Dictionary<ScoreNote, ScoreNote[]>(ReferenceEqualityComparer.Instance);
        ScoreNote[][][] notesByMeasure = [.. selectedScore.Measures.Select(measure => GetEqualNotes(measure.Notes))];
        TimeSignature[] meters = ScoreMeters.GetMetersByMeasure(selectedScore);
        IReadOnlyList<ScorePedalSpan> pedalSpans = ScorePedal.GetSpans(selectedScore);
        double[] writtenStartBeats = ScoreDerivation.GetMeasureStartBeats(selectedScore);
        var measures = new ScoreMeasure[order.Length];
        for (int playedMeasure = 0; playedMeasure < order.Length; playedMeasure++)
        {
            ScoreMeasure measure = selectedScore.Measures[order[playedMeasure]];
            bool jumpsBack = playedMeasure + 1 < order.Length && order[playedMeasure + 1] <= order[playedMeasure];
            bool startsRun = playedMeasure > 0 && order[playedMeasure] != order[playedMeasure - 1] + 1;
            bool endsRun = playedMeasure + 1 < order.Length && order[playedMeasure + 1] != order[playedMeasure] + 1;
            var notes = new ScoreNote[measure.Notes.Count];
            for (int index = 0; index < notes.Length; index++)
            {
                ScoreNote note = measure.Notes[index];
                notes[index] = note with
                {
                    MeasureIndex = playedMeasure,
                    TiesToNext = note.TiesToNext && !(jumpsBack && ReachesMeasureEnd(selectedScore, measure, note)),
                };
                writtenNotes.Add(notes[index], notesByMeasure[order[playedMeasure]][index]);
            }

            measures[playedMeasure] = measure with
            {
                Notes = notes,
                Rests = [.. measure.Rests.Select(rest => rest with { MeasureIndex = playedMeasure })],
                // The measure played before this one can be in another meter than the one written before it.
                TimeSignature = startsRun ? meters[order[playedMeasure]] : measure.TimeSignature,
                Directions = GetDirectionsWithPedal(measure, order[playedMeasure], startsRun, endsRun),
            };
        }

        Score played = selectedScore with { Measures = measures };
        return new ScorePerformance(selectedScore, played, order, CreateSegments(selectedScore, played, order), writtenNotes);

        // A pedal written across a jump comes up there, and goes down again where the piece goes on under it.
        IReadOnlyList<ScoreDirection>? GetDirectionsWithPedal(ScoreMeasure measure, int index, bool startsRun, bool endsRun)
        {
            double start = writtenStartBeats[index];
            double end = writtenStartBeats[index + 1];
            bool startsUnderPedal = startsRun && pedalSpans.Any(span =>
                span.StartBeat <= start + BeatComparisonTolerance && span.EndBeat > start + BeatComparisonTolerance);
            bool endsUnderPedal = endsRun && pedalSpans.Any(span =>
                span.StartBeat < end - BeatComparisonTolerance && span.EndBeat >= end - BeatComparisonTolerance);
            return !startsUnderPedal && !endsUnderPedal ? measure.Directions :
            [
                .. startsUnderPedal ? [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass)] : NoDirections,
                .. measure.Directions ?? [],
                .. endsUnderPedal ? [new ScoreDirection(ScoreDirectionKind.PedalStop, end - start, Staff.Bass)] : NoDirections,
            ];
        }
    }

    /// <summary>
    /// <see cref="Played"/> with the pedal kept going from the only "Ped." of <paramref name="loadedScore"/> on, to sound in its
    /// place (see <see cref="ScorePedalThroughout"/>). Null when that score has other pedal signs or none, or when these
    /// measures end before the sign.
    /// </summary>
    /// <param name="firstMeasure">The measure of <paramref name="loadedScore"/> that <see cref="Written"/> starts with.</param>
    public Score? PedalThroughout(Score loadedScore, int firstMeasure)
    {
        ArgumentNullException.ThrowIfNull(loadedScore);
        if (ScorePedalThroughout.GetPresses(loadedScore) is not { } presses ||
            presses[firstMeasure + Written.Measures.Count - 1].Count == 0)
        {
            return null;
        }

        // A "Ped." without a release lasts until the next one or its measure's end, so these alone hold the pedal through.
        return Played with
        {
            Measures =
            [
                .. Played.Measures.Select((measure, index) => measure with
                {
                    Directions =
                    [
                        .. measure.Directions ?? [],
                        .. presses[firstMeasure + WrittenMeasures[index]]
                            .Select(beat => new ScoreDirection(ScoreDirectionKind.PedalStart, beat, Staff.Bass)),
                    ],
                }),
            ],
        };
    }

    /// <summary>The written beat at a played beat.</summary>
    public double ToWrittenBeats(double playedBeats)
    {
        if (Segments.Count == 0)
        {
            return playedBeats;
        }

        int index = 0;
        while (index + 1 < Segments.Count && playedBeats >= Segments[index + 1].PlayedStartBeat)
        {
            index++;
        }

        return playedBeats - Segments[index].PlayedStartBeat + Segments[index].WrittenStartBeat;
    }

    /// <summary>The played measure the run at a played beat ends with.</summary>
    public int FindLastMeasureOfRun(double playedBeats)
    {
        int measure = 0;
        while (measure + 1 < WrittenMeasures.Count &&
            (playedBeats >= PlayedMeasureStartBeats[measure + 1] || WrittenMeasures[measure + 1] == WrittenMeasures[measure] + 1))
        {
            measure++;
        }

        return measure;
    }

    /// <summary>
    /// The written note of a played one, then any note equal to it (two voices in unison), which the engines cannot tell from
    /// it; none for a note that is not of this performance.
    /// </summary>
    public IReadOnlyList<ScoreNote> GetWrittenNotes(ScoreNote playedNote)
    {
        ArgumentNullException.ThrowIfNull(playedNote);
        return IsLinear ? [playedNote] : writtenNotes.GetValueOrDefault(playedNote) ?? [];
    }

    // A tie out of a measure that jumps back would join an unrelated note at the jump's target. Over a skipped ending it leads
    // on to the next one.
    private static bool ReachesMeasureEnd(Score score, ScoreMeasure measure, ScoreNote note) =>
        note.BeatOffset + MusicalTime.GetBeats(note.NoteValue, score.TimeSignature) >=
            (measure.LengthInBeats ?? score.TimeSignature.Numerator) - BeatComparisonTolerance;

    /// <summary>For each note of a measure, the note itself and then the ones equal to it.</summary>
    private static ScoreNote[][] GetEqualNotes(IReadOnlyList<ScoreNote> notes) =>
        [.. notes.Select(note => (ScoreNote[])
        [
            note,
            .. notes.Where(other =>
                !ReferenceEquals(other, note) && other.BeatOffset == note.BeatOffset && other.Pitch == note.Pitch && other == note),
        ])];

    private static List<ScorePerformanceSegment> CreateSegments(Score written, Score played, int[] order)
    {
        double[] playedStartBeats = ScoreDerivation.GetMeasureStartBeats(played);
        double[] writtenStartBeats = ScoreDerivation.GetMeasureStartBeats(written);
        var segments = new List<ScorePerformanceSegment>();
        for (int index = 0; index < order.Length; index++)
        {
            if (index == 0 || order[index] != order[index - 1] + 1)
            {
                segments.Add(new ScorePerformanceSegment(playedStartBeats[index], writtenStartBeats[order[index]]));
            }
        }

        if (order[^1] != written.Measures.Count - 1)
        {
            segments.Add(new ScorePerformanceSegment(playedStartBeats[^1], writtenStartBeats[^1]));
        }

        return segments;
    }
}
