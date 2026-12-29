namespace PianoMapper.Music;

/// <summary>
/// Where to press the pedal in a piece that prints one "Ped." and nothing else. That usually asks for pedal throughout and
/// leaves it to the player to press it anew before the sound blurs: at every measure, and when the left hand moves to a new
/// chord. The second is a guess from the notes of that hand.
/// </summary>
internal static class ScorePedalThroughout
{
    private const double BeatComparisonTolerance = 1e-9;
    private const int SemitonesPerOctave = 12;

    // Half steps from the root, with the fifth last (Hutchinson, p. 32-39).
    private static readonly int[][] triads = [[0, 4, 7], [0, 3, 7], [0, 3, 6], [0, 4, 8]];
    // Hutchinson, p. 56-57.
    private static readonly int[][] seventhChords = [[0, 4, 7, 11], [0, 4, 7, 10], [0, 3, 7, 10], [0, 3, 6, 10], [0, 3, 6, 9]];

    /// <summary>
    /// The beats of each measure to press the pedal at, from the sign on. Null when the score has no pedal sign, more than
    /// one, or one that isn't a "Ped.": then the signs say it all.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<double>>? GetPresses(Score score)
    {
        (ScoreDirection Mark, int Measure)[] signs =
        [
            .. score.Measures.SelectMany((measure, index) => (measure.Directions ?? [])
                .Where(direction => ScorePedal.IsPedalMark(direction.Kind))
                .Select(direction => (direction, index))),
        ];
        if (signs is not [({ Kind: ScoreDirectionKind.PedalStart } sign, int signMeasure)])
        {
            return null;
        }

        TimeSignature[] meters = ScoreMeters.GetMetersByMeasure(score);
        IEnumerable<LeftHandBeat> beats = score.Measures.SelectMany((measure, index) => GetLeftHandBeats(
            measure.Notes.Where(note => index > signMeasure ||
                (index == signMeasure && note.BeatOffset >= sign.BeatOffset - BeatComparisonTolerance)),
            index,
            GetPulseBeats(meters[index], score),
            score.TimeSignature));
        ILookup<int, double> newChords = FindNewChords(beats).ToLookup(beat => beat.Measure, beat => beat.Offset);
        return
        [
            .. score.Measures.Select((_, index) => (IReadOnlyList<double>)(index < signMeasure
                ? []
                : [index == signMeasure ? sign.BeatOffset : 0, .. newChords[index]])),
        ];
    }

    /// <summary>
    /// The beats whose notes make no chord with those since the last press. When in doubt it is a new chord, because a press
    /// too many only shortens some notes, and one too few blurs two harmonies.
    /// </summary>
    private static IEnumerable<LeftHandBeat> FindNewChords(IEnumerable<LeftHandBeat> beats)
    {
        HashSet<int> chord = [];
        int bass = 0;
        int? measure = null;
        bool isAfterPressedNote = false;
        bool isAfterPassedNote = false;
        foreach (LeftHandBeat beat in beats)
        {
            bool startsMeasure = beat.Measure != measure;
            bool isSameChord = !startsMeasure &&
                (IsOneChord(chord, bass, beat) || (!isAfterPassedNote && beat.NoteNames.IsSubsetOf(chord)));
            // In a line of single notes every one would press, so of two in a row only the first does.
            isAfterPassedNote = !startsMeasure && !isSameChord && isAfterPressedNote && beat.IsShortSingleNote;
            bool isPress = !isSameChord && !isAfterPassedNote;
            if (isPress)
            {
                if (!startsMeasure)
                {
                    yield return beat;
                }

                chord = [];
                bass = beat.LowestKey;
            }

            chord.UnionWith(beat.NoteNames);
            bass = Math.Min(bass, beat.LowestKey);
            measure = beat.Measure;
            isAfterPressedNote = isPress && beat.IsShortSingleNote;
        }
    }

    /// <summary>
    /// One triad, or a seventh chord on its root in the bass, such as a waltz's G and then B-D-F. A triad that is complete takes
    /// no seventh: C-E-G and then A is C and A minor, not one A minor seventh.
    /// </summary>
    private static bool IsOneChord(HashSet<int> chord, int bass, LeftHandBeat beat)
    {
        HashSet<int> names = [.. chord, .. beat.NoteNames];
        return IsInTriad(names, bass)
            || (beat.LowestKey >= bass
                && !(chord.Count == 3 && IsInTriad(chord, bass))
                && seventhChords.Any(seventh => IsWithin(names, seventh, bass % SemitonesPerOctave)));
    }

    // Two notes don't make a chord over its fifth: a bass that goes from C to F alone has moved to the next root.
    private static bool IsInTriad(HashSet<int> names, int bass) =>
        Enumerable.Range(0, SemitonesPerOctave).Any(root => triads.Any(triad =>
            IsWithin(names, triad, root) && (names.Count == triad.Length || GetInterval(root, bass) != triad[^1])));

    private static bool IsWithin(HashSet<int> names, int[] chord, int root) =>
        names.All(name => chord.Contains(GetInterval(root, name)));

    private static int GetInterval(int root, int note) =>
        (note - root + SemitonesPerOctave) % SemitonesPerOctave;

    // A quarter note at most, for in cut time the chords can change twice a beat, or a dotted quarter in 6/8 and its like.
    private static double GetPulseBeats(TimeSignature meter, Score score) =>
        new MetronomeGrid(TimeSpan.Zero, score.Tempo, meter).BeatsPerGroup * Math.Min(
            MusicalTime.GetBeats(meter.BeatNoteValue, score.TimeSignature),
            MusicalTime.GetBeats(new NoteValue(4), score.TimeSignature));

    private static IEnumerable<LeftHandBeat> GetLeftHandBeats(
        IEnumerable<ScoreNote> notes,
        int measure,
        double pulseBeats,
        TimeSignature openingMeter) =>
        notes
            .Where(note => note.Staff == Staff.Bass)
            .GroupBy(note => (int)((note.BeatOffset + BeatComparisonTolerance) / pulseBeats))
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                ScoreNote[] struck = [.. group];
                return new LeftHandBeat(
                    measure,
                    struck.Min(note => note.BeatOffset),
                    [.. struck.Select(note => note.Pitch.MidiNumber % SemitonesPerOctave)],
                    struck.Min(note => note.Pitch.MidiNumber),
                    struck.Length == 1 &&
                        MusicalTime.GetBeats(struck[0].NoteValue, openingMeter) <= pulseBeats + BeatComparisonTolerance);
            });

    /// <summary>What the left hand strikes in one beat.</summary>
    /// <param name="Offset">Where its first note is in the measure.</param>
    /// <param name="NoteNames">The notes without their octaves, from 0 for C to 11 for B.</param>
    private sealed record LeftHandBeat(
        int Measure,
        double Offset,
        HashSet<int> NoteNames,
        int LowestKey,
        bool IsShortSingleNote);
}
