using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

/// <summary>Drill my weak notes starts whatever is set up, and changes only the settings that stand in its way.</summary>
public sealed class WeakNoteDrillTests
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(60);

    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly Pitch CSharp4 = new(NoteLetter.C, 1, 4);
    private static readonly Pitch E4 = new(NoteLetter.E, 0, 4);
    private static readonly Pitch FSharp4 = new(NoteLetter.F, 1, 4);
    private static readonly Pitch G4 = new(NoteLetter.G, 0, 4);
    private static readonly Pitch A5 = new(NoteLetter.A, 0, 5);
    private static readonly Pitch C6 = new(NoteLetter.C, 0, 6);
    private static readonly Pitch E3 = new(NoteLetter.E, 0, 3);
    private static readonly Pitch A2 = new(NoteLetter.A, 0, 2);

    [Theory]
    [InlineData(SightReadingMotion.Melodic)]
    [InlineData(SightReadingMotion.Intervallic)]
    public void Drill_AnotherPattern_ChoosesRandomAndStarts(SightReadingMotion motion)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetMotion(motion);

        Drill(coordinator, Weak(G4, Staff.Treble));

        Assert.Equal(SightReadingMotion.Random, coordinator.Motion);
        Assert.Equal(SightReadingExercisePhase.Active, coordinator.Phase);
        Assert.InRange(CountOnStaff(coordinator, G4, Staff.Treble), 2, int.MaxValue);
    }

    [Fact]
    public void Drill_RhythmOnly_ChecksPitchesAndKeepsTheTempo()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetMode(NoteReadingMode.RhythmOnly);
        coordinator.SetTempoPulsesPerMinute(72);

        Drill(coordinator, Weak(G4, Staff.Treble));

        Assert.Equal(NoteReadingMode.PitchAndOrder, coordinator.Mode);
        Assert.Equal(NoteReadingMode.PitchAndOrder, coordinator.RunMode);
        Assert.Equal(72, coordinator.TempoPulsesPerMinute);
        Assert.InRange(CountOnStaff(coordinator, G4, Staff.Treble), 2, int.MaxValue);
    }

    /// <summary>Chords and accidentals pick their own notes, so a drill needs another range, on the staff that was chosen.</summary>
    [Theory]
    [InlineData(SightReadingPresetId.Chords)]
    [InlineData(SightReadingPresetId.Accidentals)]
    public void Drill_RangeThatPicksItsOwnNotes_ChoosesTheEasiestRangeWithTheWeakNote(SightReadingPresetId presetId)
    {
        SightReadingExerciseCoordinator natural = CreateCoordinator();
        natural.SetPresetId(presetId);
        SightReadingExerciseCoordinator sharp = CreateCoordinator();
        sharp.SetPresetId(presetId);

        Drill(natural, Weak(G4, Staff.Treble));
        Drill(sharp, Weak(FSharp4, Staff.Treble));

        Assert.Equal((Staff.Treble, SightReadingPresetId.FiveNote), (natural.Staff, natural.PresetId));
        Assert.Equal((Staff.Treble, SightReadingPresetId.DMajor), (sharp.Staff, sharp.PresetId));
        Assert.InRange(CountOnStaff(sharp, FSharp4, Staff.Treble), 2, int.MaxValue);
    }

    [Fact]
    public void Drill_WeakNoteOutsideTheRange_ChoosesTheEasiestRangeWithIt()
    {
        SightReadingExerciseCoordinator high = CreateCoordinator();
        SightReadingExerciseCoordinator higher = CreateCoordinator();

        Drill(high, Weak(A5, Staff.Treble));
        Drill(higher, Weak(C6, Staff.Treble));

        Assert.Equal((Staff.Treble, SightReadingPresetId.AMinor), (high.Staff, high.PresetId));
        Assert.Equal((Staff.Treble, SightReadingPresetId.LedgerLines), (higher.Staff, higher.PresetId));
    }

    [Fact]
    public void Drill_WeakNotesOnTheOtherStaffOnly_ChangesTheStaffAndKeepsTheRange()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetPresetId(SightReadingPresetId.OneOctave);

        Drill(coordinator, Weak(E3, Staff.Bass));

        Assert.Equal((Staff.Bass, SightReadingPresetId.OneOctave), (coordinator.Staff, coordinator.PresetId));
        Assert.InRange(CountOnStaff(coordinator, E3, Staff.Bass), 2, int.MaxValue);
    }

    [Fact]
    public void Drill_StaffWithWeakNotesInAnotherRange_KeepsTheStaffThoughAWeakerNoteIsOnTheOtherOne()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();

        Drill(coordinator, Weak(E3, Staff.Bass, 0.9), Weak(A5, Staff.Treble, 0.3));

        Assert.Equal((Staff.Treble, SightReadingPresetId.AMinor), (coordinator.Staff, coordinator.PresetId));
    }

    [Fact]
    public void Drill_SettingsThatWork_AreAllKept()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetStaff(Staff.Bass);
        coordinator.SetPresetId(SightReadingPresetId.OneOctave);
        coordinator.SetPromptCountOption(16);
        coordinator.SetMotion(SightReadingMotion.Random);
        coordinator.SetMode(NoteReadingMode.PitchAndRhythm);
        coordinator.SetPacing(ExercisePacing.PlayAlong);
        coordinator.SetRhythmPreset(SightReadingRhythmPreset.Basic);
        coordinator.SetTempoPulsesPerMinute(72);

        Drill(coordinator, Weak(C6, Staff.Treble, 0.9), Weak(A2, Staff.Bass, 0.8), Weak(E3, Staff.Bass, 0.3));

        Assert.Equal((Staff.Bass, SightReadingPresetId.OneOctave), (coordinator.Staff, coordinator.PresetId));
        Assert.Equal(16, coordinator.PromptCountOption);
        Assert.Equal(SightReadingMotion.Random, coordinator.Motion);
        Assert.Equal((NoteReadingMode.PitchAndRhythm, ExercisePacing.PlayAlong), (coordinator.RunMode, coordinator.RunPacing));
        Assert.Equal(SightReadingRhythmPreset.Basic, coordinator.RhythmPreset);
        Assert.Equal(72, coordinator.TempoPulsesPerMinute);
        Assert.InRange(CountOnStaff(coordinator, E3, Staff.Bass), 2, int.MaxValue);
    }

    /// <summary>A drill brings back the weakest three for certain, so a fourth one does not widen the range.</summary>
    [Fact]
    public void Drill_RangeThatMustChange_CoversTheWeakestThree()
    {
        SightReadingExerciseCoordinator narrow = CreateCoordinator();
        narrow.SetPresetId(SightReadingPresetId.Chords);
        SightReadingExerciseCoordinator wide = CreateCoordinator();
        wide.SetPresetId(SightReadingPresetId.Chords);
        SightReadingExerciseCoordinator apart = CreateCoordinator();
        apart.SetPresetId(SightReadingPresetId.Chords);

        Drill(narrow, Weak(C4, Staff.Treble, 0.9), Weak(E4, Staff.Treble, 0.8), Weak(G4, Staff.Treble, 0.7), Weak(C6, Staff.Treble, 0.3));
        Drill(wide, Weak(C4, Staff.Treble, 0.9), Weak(E4, Staff.Treble, 0.8), Weak(C6, Staff.Treble, 0.3));
        Drill(apart, Weak(FSharp4, Staff.Treble, 0.9), Weak(C6, Staff.Treble, 0.8), Weak(E4, Staff.Treble, 0.3));

        Assert.Equal(SightReadingPresetId.FiveNote, narrow.PresetId);
        Assert.Equal(SightReadingPresetId.LedgerLines, wide.PresetId);
        // No range has the weakest two, so the weakest decides.
        Assert.Equal(SightReadingPresetId.DMajor, apart.PresetId);
    }

    [Fact]
    public void Drill_GrandStaff_StaysAndUsesWeakNotesOnBothStaves()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetIsGrandStaff(true);
        coordinator.SetPresetId(SightReadingPresetId.Chords);

        Drill(coordinator, Weak(E3, Staff.Bass, 0.9), Weak(G4, Staff.Treble, 0.4));

        Assert.True(coordinator.IsGrandStaff);
        Assert.Equal(SightReadingPresetId.FiveNote, coordinator.PresetId);
        Assert.InRange(CountOnStaff(coordinator, E3, Staff.Bass), 2, int.MaxValue);
        Assert.InRange(CountOnStaff(coordinator, G4, Staff.Treble), 2, int.MaxValue);
    }

    /// <summary>
    /// Middle C is in both hands' ranges, and a drill asks for it often. Both hands cannot play one key at the same time.
    /// </summary>
    [Theory]
    [InlineData(SightReadingPresetId.OneOctave)]
    [InlineData(SightReadingPresetId.LedgerLines)]
    public void Drill_HandsTogetherAndAWeakNoteBothHandsHave_NeverAsksBothForOneKey(SightReadingPresetId presetId)
    {
        for (int seed = 0; seed < 20; seed++)
        {
            SightReadingExerciseCoordinator coordinator = CreateCoordinator();
            coordinator.SetIsGrandStaff(true);
            coordinator.SetHandsTogether(true);
            coordinator.SetPresetId(presetId);

            coordinator.GenerateWeaknessDrill(new Random(seed), Tolerance, [Weak(C4, Staff.Treble, 1), Weak(C4, Staff.Bass, 1)]);

            Assert.True(coordinator.HandsTogether);
            Assert.InRange(CountOnStaff(coordinator, C4, Staff.Treble), 2, int.MaxValue);
            Assert.InRange(CountOnStaff(coordinator, C4, Staff.Bass), 2, int.MaxValue);
            Assert.All(
                coordinator.Score!.Measures.SelectMany(measure => measure.Notes).GroupBy(note => (note.MeasureIndex, note.BeatOffset)),
                prompt => Assert.Equal(prompt.Count(), prompt.Select(note => note.Pitch).Distinct().Count()));
        }
    }

    /// <summary>Older runs did not record the staff.</summary>
    [Theory]
    [InlineData(Staff.Bass)]
    [InlineData(Staff.Treble)]
    public void Drill_WeakNoteWithoutAStaff_CountsOnEitherStaff(Staff chosen)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetStaff(chosen);

        Drill(coordinator, Weak(E3, staff: null));

        Assert.Equal((Staff.Bass, SightReadingPresetId.FiveNote), (coordinator.Staff, coordinator.PresetId));
        Assert.InRange(CountOnStaff(coordinator, E3, Staff.Bass), 2, int.MaxValue);
    }

    /// <summary>No key has C sharp 4 on the treble staff. The accidental exercises are the only ones that ask for it.</summary>
    [Fact]
    public void Drill_WeakNoteOnlyAccidentalExercisesHave_PlaysThoseAndLeavesThePattern()
    {
        int drilled = 0;
        int ordinary = 0;
        for (int seed = 0; seed < 20; seed++)
        {
            SightReadingExerciseCoordinator drill = CreateCoordinator();
            drill.GenerateWeaknessDrill(new Random(seed), Tolerance, [Weak(CSharp4, Staff.Treble, 0.8)]);
            Assert.Equal((Staff.Treble, SightReadingPresetId.Accidentals), (drill.Staff, drill.PresetId));
            Assert.Equal(SightReadingMotion.Melodic, drill.Motion);
            drilled += CountOnStaff(drill, CSharp4, Staff.Treble);

            SightReadingExerciseCoordinator plain = CreateCoordinator();
            plain.SetPresetId(SightReadingPresetId.Accidentals);
            plain.Generate(new Random(seed), Tolerance);
            ordinary += CountOnStaff(plain, CSharp4, Staff.Treble);
        }

        Assert.True(drilled > 1.5 * ordinary, $"C#4 came up {drilled} times in 20 drills and {ordinary} times in 20 ordinary exercises");
    }

    /// <summary>
    /// Whatever a note reading run can ask for can become a weak note. Each of those can be drilled from any range, but for the
    /// top note of one chord on the bass staff, and that one makes the drill unavailable instead of failing.
    /// </summary>
    [Theory]
    [InlineData(Staff.Treble, "")]
    [InlineData(Staff.Bass, "F4")]
    public void Drill_AnyNoteThatNoteReadingAsksFor_BringsItBack(Staff staff, string expectedUnavailable)
    {
        var unavailable = new List<Pitch>();
        SightReadingPresetId[] ranges = Enum.GetValues<SightReadingPresetId>();
        IEnumerable<Pitch> asked = ranges.SelectMany(range =>
        {
            SightReadingExerciseCoordinator reading = CreateCoordinator();
            reading.SetStaff(staff);
            reading.SetPresetId(range);
            reading.SetMotion(SightReadingMotion.Random);
            reading.Generate(new Random(1), Tolerance);
            return reading.Score!.Measures.SelectMany(measure => measure.Notes).Select(note => note.Pitch);
        });

        foreach (Pitch pitch in asked.Distinct())
        {
            if (!WeakNoteDrill.GetAvailability([Weak(pitch, staff)]).IsAvailable)
            {
                unavailable.Add(pitch);
                continue;
            }

            foreach (SightReadingPresetId chosen in ranges)
            {
                SightReadingExerciseCoordinator coordinator = CreateCoordinator();
                coordinator.SetStaff(staff);
                coordinator.SetPresetId(chosen);

                Drill(coordinator, Weak(pitch, staff));

                Assert.InRange(CountOnStaff(coordinator, pitch, staff), 2, int.MaxValue);
            }
        }

        Assert.Equal(expectedUnavailable, string.Join(' ', unavailable));
    }

    [Fact]
    public void Drill_NoteNoRangeHas_Throws()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();

        Assert.Throws<ArgumentException>(() => Drill(coordinator, Weak(new Pitch(NoteLetter.A, 0, 7), Staff.Treble)));
        Assert.Equal(SightReadingExercisePhase.Inactive, coordinator.Phase);
    }

    private static void Drill(SightReadingExerciseCoordinator coordinator, params NoteMastery[] weakestFirst) =>
        coordinator.GenerateWeaknessDrill(new Random(5), Tolerance, weakestFirst);

    private static SightReadingExerciseCoordinator CreateCoordinator() => new(new NoteReadingSession());

    private static NoteMastery Weak(Pitch pitch, Staff? staff, double weakness = 0.5) =>
        new(pitch, staff, AttemptCount: 10, CorrectFirstTryCount: 5, MedianResponseTime: null, WeaknessScore: weakness);

    private static int CountOnStaff(SightReadingExerciseCoordinator coordinator, Pitch pitch, Staff staff) =>
        coordinator.Score!.Measures.SelectMany(measure => measure.Notes).Count(note => note.Pitch == pitch && note.Staff == staff);
}
