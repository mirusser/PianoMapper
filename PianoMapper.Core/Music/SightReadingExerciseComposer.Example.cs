using PianoMapper.Practice;

namespace PianoMapper.Music;

public static partial class SightReadingExerciseComposer
{
    /// <summary>
    /// A deterministic sample of the range and the way the hands play it. Timed modes show one measure of the rhythm,
    /// choosing pitches that illustrate the range. At the learner's own pace the lengths and barlines do not matter, so
    /// the sample shows the pitches or characteristic chords themselves.
    /// </summary>
    public static Score ComposeExample(SightReadingExerciseOptions options)
    {
        Score exercise = Compose(options, new Random(0));
        bool isGrandStaff = options.IsGrandStaff && options.PresetId != SightReadingPresetId.Chords;
        bool alternatesHands = isGrandStaff && !options.IsHandsTogether;
        Staff[] staves = isGrandStaff ? [Staff.Treble, Staff.Bass] : [options.Staff];
        IReadOnlyList<RhythmEvent>? rhythm = options.Mode.IsTimingGraded() ? GetExampleRhythm(options) : null;
        int? promptsPerStaff = rhythm?.Count / (alternatesHands ? 2 : 1);
        Pitch[][][] promptsByStaff = staves.Select(staff => GetExamplePrompts(options, staff, promptsPerStaff)).ToArray();
        rhythm ??= Enumerable.Repeat(
            new RhythmEvent(false, QuarterNote),
            promptsByStaff.Max(prompts => prompts.Length) * (alternatesHands ? 2 : 1)).ToArray();

        var notes = new List<ScoreNote>();
        double beatOffset = 0;
        for (int index = 0; index < rhythm.Count; index++)
        {
            for (int staffIndex = 0; staffIndex < staves.Length; staffIndex++)
            {
                if (alternatesHands && staffIndex != index % staves.Length)
                {
                    continue;
                }

                Staff staff = staves[staffIndex];
                Pitch[][] prompts = promptsByStaff[staffIndex];
                int promptIndex = alternatesHands ? index / staves.Length : index;
                notes.AddRange(prompts[promptIndex % prompts.Length].Select(pitch => new ScoreNote(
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
    /// The notes or chords of the sample on one staff. A range that introduces a particular reading skill shows the
    /// ledger lines, altered notes or chord inversions that make it recognizable.
    /// </summary>
    private static Pitch[][] GetExamplePrompts(SightReadingExerciseOptions options, Staff staff, int? timedPromptCount)
    {
        if (options.Mode == NoteReadingMode.RhythmOnly)
        {
            return [[GetCentreLinePitch(staff)]];
        }

        if (options.PresetId == SightReadingPresetId.Chords)
        {
            Pitch[][] voicings = BuildChordVoicings(staff);
            // I in root position, IV in first inversion and V in second inversion; a fourth beat revisits I in first inversion.
            return timedPromptCount is null
                ? [voicings[0], voicings[4], voicings[8]]
                : [voicings[0], voicings[4], voicings[8], voicings[1]];
        }

        PresetPalette palette = BuildPresetPalette(staff, options.PresetId);
        IEnumerable<Pitch> pitches = options.PresetId switch
        {
            SightReadingPresetId.LedgerLines when timedPromptCount is int count => GetTimedLedgerPitches(palette, staff, count),
            SightReadingPresetId.LedgerLines =>
                palette.Pitches.Where(pitch => IsOnLine(pitch) && CountLedgerLines(pitch, staff) > 0),
            SightReadingPresetId.Accidentals when timedPromptCount is not null =>
                // A plain G after the altered pitches can be read unambiguously in the same measure.
                [.. palette.Pitches.Where(pitch => pitch.Alter != 0), new Pitch(NoteLetter.G, 0, GetStaffBaseOctave(staff))],
            SightReadingPresetId.Accidentals => palette.Pitches.Where(pitch => pitch.Alter != 0),
            // From the bottom, one measure of it would be the five notes.
            SightReadingPresetId.OneOctave when timedPromptCount is not null => palette.Pitches.Reverse(),
            _ => palette.Pitches,
        };
        return pitches.Select(pitch => new[] { pitch }).ToArray();
    }

    /// <summary>
    /// Spreads a measure across the ledger-line range without exceeding its leap limit. With only two notes per hand
    /// on the alternating grand staff, the treble shows its outer high ledger lines and the bass its outer low ones.
    /// </summary>
    private static IEnumerable<Pitch> GetTimedLedgerPitches(PresetPalette palette, Staff staff, int count)
    {
        if (count == 2)
        {
            IEnumerable<Pitch> ledgerPitches = palette.Pitches.Where(pitch => IsOnLine(pitch) && CountLedgerLines(pitch, staff) > 0);
            return staff == Staff.Treble ? ledgerPitches.TakeLast(2) : ledgerPitches.Take(2);
        }

        int span = Math.Min(palette.Pitches.Count - 1, (count - 1) * palette.MaxDiatonicLeap);
        int start = (palette.Pitches.Count - 1 - span) / 2;
        return Enumerable.Range(0, count).Select(index => palette.Pitches[start + index * span / (count - 1)]);
    }

    /// <summary>Every line of either staff, ledger lines included, has an even diatonic index: G2 is 18 and E4 is 30.</summary>
    private static bool IsOnLine(Pitch pitch) => pitch.DiatonicIndex % 2 == 0;

    /// <summary>
    /// The measure of the rhythm that tells it best from the others: one that mixes note lengths, with as many notes as it can
    /// have, or with the longest note when holding is graded. Ledger lines need enough notes to show both ends of the range.
    /// Rests and ties are left to the exercise.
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
            // Three notes allow a ledger-line sample to reach both sides of the staff within the leap limit.
            .OrderByDescending(pattern => options.PresetId == SightReadingPresetId.LedgerLines && pattern.Count >= 3)
            .ThenByDescending(pattern => pattern.DistinctBy(rhythmEvent => rhythmEvent.Value).Count() > 1)
            .ThenByDescending(pattern => isHoldGraded
                ? pattern.Max(rhythmEvent => MusicalTime.GetBeats(rhythmEvent.Value, catalog.TimeSignature))
                : 0)
            .ThenByDescending(pattern => pattern.Count)
            .First();
    }
}
