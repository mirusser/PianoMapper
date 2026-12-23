using PianoMapper.Practice;

namespace PianoMapper.Music;

public static partial class SightReadingExerciseComposer
{
    /// <summary>The diatonic steps from the lowest to the highest note of a triad in root position: two thirds.</summary>
    private const int RootPositionSpan = 4;

    /// <summary>
    /// A short sample of what an exercise with these options asks for, always the same one. For a mode that grades timing it
    /// is one measure of the rhythm, on the lowest notes of the range or, for one octave, on its highest. At the learner's own
    /// pace lengths and barlines mean nothing, so it is the notes themselves, low to high, as one row of quarter notes on each
    /// staff.
    /// </summary>
    public static Score ComposeExample(SightReadingExerciseOptions options)
    {
        Score exercise = Compose(options, new Random(0));
        Staff[] staves = options.IsGrandStaff ? [Staff.Treble, Staff.Bass] : [options.Staff];
        Pitch[][][] promptsByStaff = staves.Select(staff => GetExamplePrompts(options, staff)).ToArray();
        IReadOnlyList<RhythmEvent> rhythm = options.Mode.IsTimingGraded()
            ? GetExampleRhythm(options)
            : Enumerable.Repeat(new RhythmEvent(false, QuarterNote), promptsByStaff.Max(prompts => prompts.Length)).ToArray();

        var notes = new List<ScoreNote>();
        double beatOffset = 0;
        for (int index = 0; index < rhythm.Count; index++)
        {
            foreach ((Staff staff, Pitch[][] prompts) in staves.Zip(promptsByStaff))
            {
                notes.AddRange(prompts[index % prompts.Length].Select(pitch => new ScoreNote(
                    pitch,
                    rhythm[index].Value,
                    MeasureIndex: 0,
                    beatOffset,
                    staff,
                    BeamState: rhythm[index].Beam,
                    Accidental: GetPrintedAccidental(pitch, exercise.KeyFifths))));
            }

            beatOffset += MusicalTime.GetBeats(rhythm[index].Value, exercise.TimeSignature);
        }

        return exercise with { Measures = [new ScoreMeasure(notes, [])] };
    }

    /// <summary>
    /// The notes, or chords, of the sample on one staff. At the learner's own pace a range that is about something shows just
    /// that: the notes on ledger lines, the altered notes, or the three chords in root position.
    /// </summary>
    private static Pitch[][] GetExamplePrompts(SightReadingExerciseOptions options, Staff staff)
    {
        if (options.Mode == NoteReadingMode.RhythmOnly)
        {
            return [[GetCentreLinePitch(staff)]];
        }

        bool isTimed = options.Mode.IsTimingGraded();
        if (options.PresetId == SightReadingPresetId.Chords)
        {
            return BuildChordVoicings(staff)
                .Where(chord => isTimed || chord[^1].DiatonicIndex - chord[0].DiatonicIndex == RootPositionSpan)
                .ToArray();
        }

        PresetPalette palette = BuildPresetPalette(staff, options.PresetId);
        IEnumerable<Pitch> pitches = options.PresetId switch
        {
            SightReadingPresetId.LedgerLines when !isTimed =>
                palette.Pitches.Where(pitch => IsOnLine(pitch) && CountLedgerLines(pitch, staff) > 0),
            SightReadingPresetId.Accidentals when !isTimed => palette.Pitches.Where(pitch => pitch.Alter != 0),
            // From the bottom, one measure of it would be the five notes.
            SightReadingPresetId.OneOctave when isTimed => palette.Pitches.Reverse(),
            _ => palette.Pitches,
        };
        return pitches.Select(pitch => new[] { pitch }).ToArray();
    }

    /// <summary>Every line of either staff, ledger lines included, has an even diatonic index: G2 is 18 and E4 is 30.</summary>
    private static bool IsOnLine(Pitch pitch) => pitch.DiatonicIndex % 2 == 0;

    /// <summary>
    /// The measure of the rhythm that tells it best from the others: one that mixes note lengths, with as many notes as it can
    /// have, or with the longest note when holding is graded. Rests and ties are left to the exercise.
    /// </summary>
    private static IReadOnlyList<RhythmEvent> GetExampleRhythm(SightReadingExerciseOptions options)
    {
        if (!UsesVariableRhythm(options))
        {
            return Enumerable.Repeat(new RhythmEvent(false, QuarterNote), BeatsPerMeasure).ToArray();
        }

        RhythmCatalog catalog = GetRhythmCatalog(options.RhythmPreset);
        bool isHoldGraded = options.Mode.GetGradedAxes().HasFlag(GradedAxes.Duration);
        return catalog.Patterns
            .Where(pattern => pattern.All(rhythmEvent => rhythmEvent is { IsRest: false, TiesToNext: false, IsTiedContinuation: false }))
            .OrderByDescending(pattern => pattern.DistinctBy(rhythmEvent => rhythmEvent.Value).Count() > 1)
            .ThenByDescending(pattern => isHoldGraded
                ? pattern.Max(rhythmEvent => MusicalTime.GetBeats(rhythmEvent.Value, catalog.TimeSignature))
                : 0)
            .ThenByDescending(pattern => pattern.Count)
            .First();
    }
}
