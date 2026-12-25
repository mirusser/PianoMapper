using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// The expected notes are written out here instead of being derived, so they check the catalog's key signatures and the
/// composer's raised seventh independently. The step patterns are those of Open Music Theory (2nd edition), chapters
/// 1.12 and 1.13; the fingerings quoted are those of the Utah Valley and Arkansas Tech University piano proficiency charts.
/// </summary>
public sealed class ScaleExerciseComposerTests
{
    private const int Tempo = 72;

    private static readonly (ScaleHands Hand, Staff Staff)[] OneHand =
        [(ScaleHands.Right, Staff.Treble), (ScaleHands.Left, Staff.Bass)];

    public static TheoryData<string, string> SpelledScales => new()
    {
        { "C major", "C D E F G A B C" },
        { "G major", "G A B C D E F# G" },
        { "D major", "D E F# G A B C# D" },
        { "A major", "A B C# D E F# G# A" },
        { "E major", "E F# G# A B C# D# E" },
        { "B major", "B C# D# E F# G# A# B" },
        { "F♯ major", "F# G# A# B C# D# E# F#" },
        { "D♭ major", "Db Eb F Gb Ab Bb C Db" },
        { "A♭ major", "Ab Bb C Db Eb F G Ab" },
        { "E♭ major", "Eb F G Ab Bb C D Eb" },
        { "B♭ major", "Bb C D Eb F G A Bb" },
        { "F major", "F G A Bb C D E F" },
        { "A natural minor", "A B C D E F G A" },
        { "E natural minor", "E F# G A B C D E" },
        { "B natural minor", "B C# D E F# G A B" },
        { "F♯ natural minor", "F# G# A B C# D E F#" },
        { "C♯ natural minor", "C# D# E F# G# A B C#" },
        { "G♯ natural minor", "G# A# B C# D# E F# G#" },
        { "E♭ natural minor", "Eb F Gb Ab Bb Cb Db Eb" },
        { "B♭ natural minor", "Bb C Db Eb F Gb Ab Bb" },
        { "F natural minor", "F G Ab Bb C Db Eb F" },
        { "C natural minor", "C D Eb F G Ab Bb C" },
        { "G natural minor", "G A Bb C D Eb F G" },
        { "D natural minor", "D E F G A Bb C D" },
        { "A harmonic minor", "A B C D E F G# A" },
        { "E harmonic minor", "E F# G A B C D# E" },
        { "B harmonic minor", "B C# D E F# G A# B" },
        { "F♯ harmonic minor", "F# G# A B C# D E# F#" },
        { "C♯ harmonic minor", "C# D# E F# G# A B# C#" },
        { "G♯ harmonic minor", "G# A# B C# D# E Fx G#" },
        { "E♭ harmonic minor", "Eb F Gb Ab Bb Cb D Eb" },
        { "B♭ harmonic minor", "Bb C Db Eb F Gb A Bb" },
        { "F harmonic minor", "F G Ab Bb C Db E F" },
        { "C harmonic minor", "C D Eb F G Ab B C" },
        { "G harmonic minor", "G A Bb C D Eb F# G" },
        { "D harmonic minor", "D E F G A Bb C# D" },
    };

    /// <summary>
    /// Up with the sixth and seventh raised, down as the natural minor (Hutchinson, p. 11 and 13). The notes down are the
    /// ones of <see cref="SpelledScales"/>.
    /// </summary>
    public static TheoryData<string, string> SpelledMelodicMinors => new()
    {
        { "A", "A B C D E F# G# A" },
        { "E", "E F# G A B C# D# E" },
        { "B", "B C# D E F# G# A# B" },
        { "F♯", "F# G# A B C# D# E# F#" },
        { "C♯", "C# D# E F# G# A# B# C#" },
        { "G♯", "G# A# B C# D# E# Fx G#" },
        { "E♭", "Eb F Gb Ab Bb C D Eb" },
        { "B♭", "Bb C Db Eb F G A Bb" },
        { "F", "F G Ab Bb C D E F" },
        { "C", "C D Eb F G A B C" },
        { "G", "G A Bb C D E F# G" },
        { "D", "D E F G A B C# D" },
    };

    [Theory]
    [MemberData(nameof(SpelledMelodicMinors))]
    public void Compose_MelodicMinor_ClimbsWithTheRaisedNotesAndFallsAsTheNaturalMinor(string tonic, string expectedUp)
    {
        string expectedNatural = (string)SpelledScales.Single(row => $"{tonic} natural minor".Equals(row[0]))[1];

        foreach (int octaves in new[] { 1, 2 })
        {
            string[] up = Repeat(expectedUp, octaves);
            string[] down = Repeat(expectedNatural, octaves).Reverse().ToArray();
            foreach ((ScaleHands hand, _) in OneHand)
            {
                Score score = ScaleExerciseComposer.Compose(GetScale($"{tonic} melodic minor"), hand, Tempo, octaves);

                Assert.Equal([.. up, .. down.Skip(1)], GetNotes(score).Select(note => note.Pitch.ToString()[..^1]));
                Assert.Equal($"{tonic} melodic minor scale", score.Title);
            }
        }

        static string[] Repeat(string octave, int octaves) =>
            [.. Enumerable.Repeat(octave.Split(' ').SkipLast(1), octaves).SelectMany(notes => notes), octave.Split(' ')[^1]];
    }

    /// <summary>
    /// The fourth finger on the key the University of Miami chart names for each direction, and the ascending patterns of
    /// Robert T. Kelley's chart. The top note takes the finger the hand leaves it with.
    /// </summary>
    [Theory]
    [InlineData("A", ScaleHands.Right, "1231234", "54321321")]
    [InlineData("A", ScaleHands.Left, "5432132", "12312345")]
    [InlineData("B", ScaleHands.Left, "4321432", "12341234")]
    [InlineData("F♯", ScaleHands.Right, "2312341", "32132143")]
    [InlineData("F♯", ScaleHands.Left, "4321321", "41231234")]
    [InlineData("C♯", ScaleHands.Right, "2312341", "32132143")]
    [InlineData("C♯", ScaleHands.Left, "3214321", "31234123")]
    [InlineData("G♯", ScaleHands.Right, "3412312", "32132143")]
    [InlineData("G♯", ScaleHands.Left, "3214321", "34123123")]
    [InlineData("E♭", ScaleHands.Right, "3123412", "32143213")]
    [InlineData("E♭", ScaleHands.Left, "2143213", "23123412")]
    [InlineData("B♭", ScaleHands.Right, "4123123", "43213214")]
    [InlineData("B♭", ScaleHands.Left, "2132143", "23412312")]
    [InlineData("F", ScaleHands.Right, "1234123", "43214321")]
    public void Compose_MelodicMinor_FingersEachDirectionOnItsOwn(
        string tonic, ScaleHands hand, string expectedUp, string expectedFromTheTop)
    {
        ScoreNote[] notes = GetNotes(ScaleExerciseComposer.Compose(GetScale($"{tonic} melodic minor"), hand, Tempo));

        Assert.Equal(expectedUp + expectedFromTheTop, string.Concat(notes.Select(note => note.Fingering!.Number)));
    }

    /// <summary>
    /// The raised notes have their accidentals, and the lowered ones that soon follow on the same line or space have one that
    /// cancels it. Over two octaves the first of them is in the same measure as the raised one, where it would otherwise be
    /// read as raised.
    /// </summary>
    [Theory]
    [InlineData("A", 1, "A4 B4 C5 D5 E5 F#5# G#5# A5 G5♮ F5♮ E5 D5 C5 B4 A4")]
    [InlineData("C", 1, "C4 D4 Eb4 F4 G4 A4♮ B4♮ C5 Bb4b Ab4b G4 F4 Eb4 D4 C4")]
    [InlineData("G♯", 1, "G#4 A#4 B4 C#5 D#5 E#5# Fx5x G#5 F#5# E5♮ D#5 C#5 B4 A#4 G#4")]
    [InlineData(
        "A", 2,
        "A3 B3 C4 D4 E4 F#4# G#4# A4 B4 C5 D5 E5 F#5# G#5# A5 G5♮ F5♮ E5 D5 C5 B4 A4 G4 F4 E4 D4 C4 B3 A3")]
    public void Compose_MelodicMinor_PrintsTheRaisedNotesAndCancelsThem(string tonic, int octaves, string expected)
    {
        Score score = ScaleExerciseComposer.Compose(GetScale($"{tonic} melodic minor"), ScaleHands.Right, Tempo, octaves);

        Assert.Equal(expected.Split(' '), GetNotes(score).Select(note => note.Pitch + note.Accidental switch
        {
            null => string.Empty,
            ScoreAccidental.Natural => "♮",
            ScoreAccidental.Sharp => "#",
            ScoreAccidental.Flat => "b",
            ScoreAccidental.DoubleSharp => "x",
            _ => "?",
        }));
    }

    /// <summary>In contrary motion one hand is on the way up while the other is on the way down, each with its own notes.</summary>
    [Fact]
    public void Compose_DivergentMelodicMinor_RaisesTheNotesOfTheClimbingHandOnly()
    {
        ScoreNote[] notes = GetNotes(ScaleExerciseComposer.Compose(GetScale("F♯ melodic minor"), ScaleHands.Divergent, Tempo));
        ScoreNote[] right = notes.Where(note => note.Staff == Staff.Treble).ToArray();
        ScoreNote[] left = notes.Where(note => note.Staff == Staff.Bass).ToArray();

        Assert.Equal(
            "F#4 G#4 A4 B4 C#5 D#5 E#5 F#5 E5 D5 C#5 B4 A4 G#4 F#4".Split(' '),
            right.Select(note => note.Pitch.ToString()));
        Assert.Equal(
            "F#4 E4 D4 C#4 B3 A3 G#3 F#3 G#3 A3 B3 C#4 D#4 E#4 F#4".Split(' '),
            left.Select(note => note.Pitch.ToString()));
        Assert.Equal("231234132132143", string.Concat(right.Select(note => note.Fingering!.Number)));
        Assert.Equal("412312343213214", string.Concat(left.Select(note => note.Fingering!.Number)));
    }

    [Theory]
    [MemberData(nameof(SpelledScales))]
    public void Compose_EveryScale_GoesUpAndBackDownInItsOwnSpelling(string name, string expectedUp)
    {
        Scale scale = GetScale(name);
        string[] up = expectedUp.Split(' ');
        string[] expected = [.. up, .. up.Reverse().Skip(1)];

        foreach ((ScaleHands hand, Staff staff) in OneHand)
        {
            Score score = ScaleExerciseComposer.Compose(scale, hand, Tempo);

            Assert.Equal(expected, GetNotes(score).Select(note => note.Pitch.ToString()[..^1]));
            Assert.All(GetNotes(score), note => Assert.Equal(staff, note.Staff));
        }
    }

    [Theory]
    [MemberData(nameof(SpelledScales))]
    public void Compose_TwoOctaves_GoesUpTwoOctavesAndBackDownInItsOwnSpelling(string name, string expectedOctaveUp)
    {
        string[] octave = expectedOctaveUp.Split(' ');
        string[] up = [.. octave.SkipLast(1), .. octave];
        string[] expected = [.. up, .. up.Reverse().Skip(1)];

        foreach ((ScaleHands hand, Staff staff) in OneHand)
        {
            Score score = ScaleExerciseComposer.Compose(GetScale(name), hand, Tempo, octaves: 2);

            Assert.Equal(expected, GetNotes(score).Select(note => note.Pitch.ToString()[..^1]));
            Assert.All(GetNotes(score), note => Assert.Equal(staff, note.Staff));
        }
    }

    /// <summary>Counting keys, not letters, catches a note written in the wrong octave, such as the C♭ of E♭ minor.</summary>
    [Theory]
    [InlineData(ScaleType.Major, 1, new[] { 2, 2, 1, 2, 2, 2, 1 })]
    [InlineData(ScaleType.NaturalMinor, 1, new[] { 2, 1, 2, 2, 1, 2, 2 })]
    [InlineData(ScaleType.HarmonicMinor, 1, new[] { 2, 1, 2, 2, 1, 3, 1 })]
    [InlineData(ScaleType.MelodicMinor, 1, new[] { 2, 1, 2, 2, 2, 2, 1 })]
    [InlineData(ScaleType.Major, 2, new[] { 2, 2, 1, 2, 2, 2, 1 })]
    [InlineData(ScaleType.NaturalMinor, 2, new[] { 2, 1, 2, 2, 1, 2, 2 })]
    [InlineData(ScaleType.HarmonicMinor, 2, new[] { 2, 1, 2, 2, 1, 3, 1 })]
    [InlineData(ScaleType.MelodicMinor, 2, new[] { 2, 1, 2, 2, 2, 2, 1 })]
    public void Compose_EveryKeyOfAType_ClimbsInTheTypesHalfSteps(ScaleType type, int octaves, int[] expectedOctaveHalfSteps)
    {
        Scale[] scales = ScaleCatalog.Scales.Where(scale => scale.Type == type).ToArray();
        int[] expectedHalfSteps = [.. Enumerable.Repeat(expectedOctaveHalfSteps, octaves).SelectMany(steps => steps)];
        int stepCount = expectedHalfSteps.Length;

        Assert.Equal(12, scales.Select(scale => GetKeys(scale)[0] % 12).Distinct().Count());
        Assert.All(scales, scale =>
        {
            int[] keys = GetKeys(scale);
            Assert.Equal(
                expectedHalfSteps,
                keys.Take(stepCount + 1).Zip(keys.Skip(1), (low, high) => high - low).Take(stepCount));
        });

        int[] GetKeys(Scale scale) => GetNotes(ScaleExerciseComposer.Compose(scale, ScaleHands.Right, Tempo, octaves))
            .Select(note => note.Pitch.MidiNumber)
            .ToArray();
    }

    [Fact]
    public void Compose_AnyScale_FillsFourMeasuresOfQuarterNotesAndHoldsTheLastNote()
    {
        Score score = ScaleExerciseComposer.Compose(GetScale("D major"), ScaleHands.Right, Tempo);

        Assert.Equal("D major scale", score.Title);
        Assert.Equal(new TimeSignature(4, new NoteValue(4)), score.TimeSignature);
        Assert.Equal(Tempo, score.Tempo.BeatsPerMinute);
        Assert.Equal(2, score.KeyFifths);
        Assert.Equal([4, 4, 4, 3], score.Measures.Select(measure => measure.Notes.Count));
        Assert.Equal(
            Enumerable.Range(0, 15).Select(index => (index / 4, (double)(index % 4))),
            GetNotes(score).Select(note => (note.MeasureIndex, note.BeatOffset)));
        Assert.All(GetNotes(score).SkipLast(1), note => Assert.Equal(new NoteValue(4), note.NoteValue));
        Assert.Equal(new NoteValue(2), GetNotes(score)[^1].NoteValue);
    }

    /// <summary>29 notes: the last one starts a measure of its own, so it is held for the whole measure.</summary>
    [Fact]
    public void Compose_TwoOctaves_FillsSevenMeasuresOfQuarterNotesAndHoldsTheLastNoteForAWholeOne()
    {
        Score score = ScaleExerciseComposer.Compose(GetScale("D major"), ScaleHands.Right, Tempo, octaves: 2);

        Assert.Equal("D major scale", score.Title);
        Assert.Equal([4, 4, 4, 4, 4, 4, 4, 1], score.Measures.Select(measure => measure.Notes.Count));
        Assert.Equal(
            Enumerable.Range(0, 29).Select(index => (index / 4, (double)(index % 4))),
            GetNotes(score).Select(note => (note.MeasureIndex, note.BeatOffset)));
        Assert.All(GetNotes(score).SkipLast(1), note => Assert.Equal(new NoteValue(4), note.NoteValue));
        Assert.Equal(new NoteValue(1), GetNotes(score)[^1].NoteValue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Compose_OctavesOtherThanOneOrTwo_Throws(int octaves)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ScaleExerciseComposer.Compose(GetScale("C major"), ScaleHands.Right, Tempo, octaves));
    }

    /// <summary>Middle C up to B5 for the right hand and E2 up to D4 for the left: never past the first ledger line.</summary>
    [Fact]
    public void Compose_EveryScale_StaysWithinOneLedgerLineOfItsStaff()
    {
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            AssertWithin(scale, ScaleHands.Right, new Pitch(NoteLetter.C, 0, 4), new Pitch(NoteLetter.B, 0, 5));
            AssertWithin(scale, ScaleHands.Left, new Pitch(NoteLetter.E, 0, 2), new Pitch(NoteLetter.D, 0, 4));
        });

        static void AssertWithin(Scale scale, ScaleHands hand, Pitch lowest, Pitch highest) =>
            Assert.All(GetNotes(ScaleExerciseComposer.Compose(scale, hand, Tempo)), note =>
                Assert.InRange(note.Pitch.DiatonicIndex, lowest.DiatonicIndex, highest.DiatonicIndex));
    }

    [Theory]
    [InlineData("F♯ major", null)]
    [InlineData("A natural minor", null)]
    [InlineData("A harmonic minor", ScoreAccidental.Sharp)]
    [InlineData("C harmonic minor", ScoreAccidental.Natural)]
    [InlineData("G♯ harmonic minor", ScoreAccidental.DoubleSharp)]
    public void Compose_OnlyARaisedSeventh_PrintsAnAccidental(string name, ScoreAccidental? expectedOnTheSeventh)
    {
        ScoreNote[] notes = GetNotes(ScaleExerciseComposer.Compose(GetScale(name), ScaleHands.Right, Tempo));

        // The seventh note, on the way up and on the way down: they are in different measures, so both print it.
        int[] sevenths = [6, 8];
        Assert.All(sevenths, index => Assert.Equal(expectedOnTheSeventh, notes[index].Accidental));
        Assert.All(notes.Where((_, index) => !sevenths.Contains(index)), note => Assert.Null(note.Accidental));
    }

    [Theory]
    [InlineData("C major", ScaleHands.Right, "12312345")]
    [InlineData("C major", ScaleHands.Left, "54321321")]
    [InlineData("F major", ScaleHands.Right, "12341234")]
    [InlineData("B major", ScaleHands.Left, "43214321")]
    [InlineData("D♭ major", ScaleHands.Right, "23123412")]
    [InlineData("B♭ major", ScaleHands.Right, "41231234")]
    [InlineData("E♭ harmonic minor", ScaleHands.Left, "21432132")]
    [InlineData("B♭ harmonic minor", ScaleHands.Left, "21321432")]
    [InlineData("G♯ harmonic minor", ScaleHands.Left, "32143213")]
    [InlineData("G♯ natural minor", ScaleHands.Left, "32132143")]
    public void Compose_PublishedFingering_IsWrittenUpAndMirroredDown(string name, ScaleHands hand, string expectedUp)
    {
        ScoreNote[] notes = GetNotes(ScaleExerciseComposer.Compose(GetScale(name), hand, Tempo));

        string fingers = string.Concat(notes.Select(note => note.Fingering!.Number));
        Assert.Equal(expectedUp + string.Concat(expectedUp.Reverse().Skip(1)), fingers);
    }

    /// <summary>Copied from the two-octave chart of the Arkansas Tech University packet, its two columns run together.</summary>
    [Theory]
    [InlineData("C major", ScaleHands.Right, "123123412312345")]
    [InlineData("C major", ScaleHands.Left, "543213214321321")]
    [InlineData("F major", ScaleHands.Right, "123412312341234")]
    [InlineData("B major", ScaleHands.Left, "432143213214321")]
    [InlineData("F♯ major", ScaleHands.Right, "234123123412312")]
    [InlineData("F♯ major", ScaleHands.Left, "432132143213214")]
    [InlineData("D♭ major", ScaleHands.Right, "231234123123412")]
    [InlineData("B♭ major", ScaleHands.Right, "412312341231234")]
    [InlineData("B♭ major", ScaleHands.Left, "321432132143213")]
    [InlineData("E♭ harmonic minor", ScaleHands.Left, "214321321432132")]
    public void Compose_TwoOctaves_PlaysThePublishedTwoOctaveFingering(string name, ScaleHands hand, string expectedUp)
    {
        ScoreNote[] notes = GetNotes(ScaleExerciseComposer.Compose(GetScale(name), hand, Tempo, octaves: 2));

        string fingers = string.Concat(notes.Select(note => note.Fingering!.Number));
        Assert.Equal(expectedUp + string.Concat(expectedUp.Reverse().Skip(1)), fingers);
    }

    /// <summary>
    /// What every scale fingering has in common, checked on all of them so a mistyped digit cannot hide: the thumb stays
    /// off the black keys, and each step either moves to the next finger or passes the thumb by finger 3 or 4. Read from the
    /// bottom up in both directions; the top note belongs to the way down, whose finger it has.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Compose_EveryFingering_KeepsTheThumbOnWhiteKeysAndPassesItByTheThirdOrFourthFinger(int octaves)
    {
        foreach (Scale scale in ScaleCatalog.Scales)
        {
            foreach ((ScaleHands hand, Staff staff) in OneHand)
            {
                ScoreNote[] notes = GetNotes(ScaleExerciseComposer.Compose(scale, hand, Tempo, octaves));
                int topIndex = 7 * octaves;
                AssertClimbs(notes[..topIndex], staff, $"{scale.Name}, {hand}, {octaves} octaves up");
                AssertClimbs(notes[topIndex..].Reverse().ToArray(), staff, $"{scale.Name}, {hand}, {octaves} octaves down");
            }
        }

        static void AssertClimbs(ScoreNote[] notes, Staff staff, string name)
        {
            for (int index = 0; index < notes.Length; index++)
            {
                int finger = notes[index].Fingering!.Number;
                string description = $"{name}, note {index + 1} from the bottom";
                Assert.False(finger == 1 && IsBlackKey(notes[index].Pitch), $"Thumb on a black key: {description}.");
                if (index > 0)
                {
                    int previous = notes[index - 1].Fingering!.Number;
                    bool isLegal = staff == Staff.Treble
                        ? finger == previous + 1 || (finger == 1 && previous is 3 or 4)
                        : finger == previous - 1 || (previous == 1 && finger is 3 or 4);
                    Assert.True(isLegal, $"{previous} to {finger} is not a scale step: {description}.");
                }
            }
        }

        static bool IsBlackKey(Pitch pitch) => pitch.MidiNumber % 12 is 1 or 3 or 6 or 8 or 10;
    }

    /// <summary>ABRSM: hands-together scales are played one octave apart. Each hand keeps its own notes and fingering.</summary>
    [Fact]
    public void Compose_BothHands_PlaysEveryNoteTogetherAnOctaveApartWithEachHandsOwnFingering()
    {
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            Score score = ScaleExerciseComposer.Compose(scale, ScaleHands.Together, Tempo);
            ScoreNote[] right = GetNotes(score).Where(note => note.Staff == Staff.Treble).ToArray();
            ScoreNote[] left = GetNotes(score).Where(note => note.Staff == Staff.Bass).ToArray();

            Assert.Equal(right.Select(note => note.Pitch.MidiNumber - 12), left.Select(note => note.Pitch.MidiNumber));
            Assert.Equal(
                right.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue, note.Accidental)),
                left.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue, note.Accidental)));
            AssertPlaysLikeOneHand(scale, ScaleHands.Right, right);
            AssertPlaysLikeOneHand(scale, ScaleHands.Left, left);
        });

        static void AssertPlaysLikeOneHand(Scale scale, ScaleHands hand, ScoreNote[] actual)
        {
            ScoreNote[] alone = GetNotes(ScaleExerciseComposer.Compose(scale, hand, Tempo));
            Assert.Equal(
                alone.Select(note => (note.Pitch.Letter, note.Pitch.Alter, note.Fingering!.Number, note.NoteValue)),
                actual.Select(note => (note.Pitch.Letter, note.Pitch.Alter, note.Fingering!.Number, note.NoteValue)));
        }
    }

    /// <summary>G3 is the lowest right-hand note and F4 the highest left-hand one: two ledger lines each.</summary>
    [Fact]
    public void Compose_BothHands_NeedsAtMostTwoLedgerLines()
    {
        Assert.All(
            ScaleCatalog.Scales.SelectMany(scale => GetNotes(ScaleExerciseComposer.Compose(scale, ScaleHands.Together, Tempo))),
            note => Assert.InRange(
                GrandStaffLayout.GetStaffPosition(note.Pitch, note.Staff).LedgerLineOffsets.Count, 0, 2));
    }

    /// <summary>Two octaves apart over two octaves, each hand plays exactly what it plays alone.</summary>
    [Fact]
    public void Compose_BothHandsTwoOctavesTwoApart_PlaysEveryNoteTogetherTwoOctavesApartAsEachHandPlaysAlone()
    {
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            Score score = ScaleExerciseComposer.Compose(scale, ScaleHands.Together, Tempo, octaves: 2, octavesApart: 2);
            ScoreNote[] right = GetNotes(score).Where(note => note.Staff == Staff.Treble).ToArray();
            ScoreNote[] left = GetNotes(score).Where(note => note.Staff == Staff.Bass).ToArray();

            Assert.Equal(right.Select(note => note.Pitch.MidiNumber - 24), left.Select(note => note.Pitch.MidiNumber));
            Assert.Equal(GetNotes(ScaleExerciseComposer.Compose(scale, ScaleHands.Right, Tempo, octaves: 2)), right);
            Assert.Equal(GetNotes(ScaleExerciseComposer.Compose(scale, ScaleHands.Left, Tempo, octaves: 2)), left);
        });
    }

    /// <summary>
    /// ABRSM's one octave apart over two octaves takes the left hand up to four ledger lines into the treble staff, so its
    /// top octave, from the middle tonic up and back down to it (notes 8 to 22), is written an octave lower under an 8va
    /// line. The right hand plays what it plays alone, and the left hand keeps its own fingering.
    /// </summary>
    [Fact]
    public void Compose_BothHandsTwoOctavesOneApart_WritesTheLeftHandsTopOctaveUnderAnOctaveLine()
    {
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            Score score = ScaleExerciseComposer.Compose(scale, ScaleHands.Together, Tempo, octaves: 2, octavesApart: 1);
            ScoreNote[] right = GetNotes(score).Where(note => note.Staff == Staff.Treble).ToArray();
            ScoreNote[] left = GetNotes(score).Where(note => note.Staff == Staff.Bass).ToArray();
            ScoreNote[] leftAlone = GetNotes(ScaleExerciseComposer.Compose(scale, ScaleHands.Left, Tempo, octaves: 2));

            Assert.Equal(right.Select(note => note.Pitch.MidiNumber - 12), left.Select(note => note.Pitch.MidiNumber));
            Assert.Equal(GetNotes(ScaleExerciseComposer.Compose(scale, ScaleHands.Right, Tempo, octaves: 2)), right);
            Assert.Equal(
                right.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue, note.Accidental)),
                left.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue, note.Accidental)));
            Assert.Equal(leftAlone.Select(note => note.Fingering), left.Select(note => note.Fingering));
            Assert.Equal(
                left.Select((_, index) => index is >= 7 and <= 21 ? 1 : 0),
                left.Select(note => note.SoundingOctavesAboveNotated));
            Assert.All(right, note => Assert.Equal(0, note.SoundingOctavesAboveNotated));
        });
    }

    /// <summary>
    /// The default for both hands is ABRSM's one octave apart, over one octave as over two.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Compose_BothHandsWithoutASpacing_PlaysOneOctaveApart(int octaves)
    {
        Assert.Equal(
            ScaleExerciseComposer.Compose(GetScale("D major"), ScaleHands.Together, Tempo, octaves, octavesApart: 1).Measures
                .SelectMany(measure => measure.Notes),
            GetNotes(ScaleExerciseComposer.Compose(GetScale("D major"), ScaleHands.Together, Tempo, octaves)));
    }

    /// <summary>
    /// Two octaves apart over one octave: the right hand is where it is an octave apart, the left hand an octave lower,
    /// with its own fingering and no octave line.
    /// </summary>
    [Fact]
    public void Compose_BothHandsOneOctaveTwoApart_PlaysTheLeftHandTwoOctavesBelowTheRight()
    {
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            Score score = ScaleExerciseComposer.Compose(scale, ScaleHands.Together, Tempo, octaves: 1, octavesApart: 2);
            ScoreNote[] right = GetNotes(score).Where(note => note.Staff == Staff.Treble).ToArray();
            ScoreNote[] left = GetNotes(score).Where(note => note.Staff == Staff.Bass).ToArray();
            ScoreNote[] oneApart = GetNotes(ScaleExerciseComposer.Compose(scale, ScaleHands.Together, Tempo));

            Assert.Equal(oneApart.Where(note => note.Staff == Staff.Treble), right);
            Assert.Equal(right.Select(note => note.Pitch.MidiNumber - 24), left.Select(note => note.Pitch.MidiNumber));
            Assert.Equal(
                oneApart.Where(note => note.Staff == Staff.Bass).Select(note => note.Fingering),
                left.Select(note => note.Fingering));
            Assert.All(left, note => Assert.Equal(0, note.SoundingOctavesAboveNotated));
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Compose_OctavesApartOtherThanOneOrTwo_Throws(int octavesApart)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ScaleExerciseComposer.Compose(GetScale("C major"), ScaleHands.Together, Tempo, octaves: 2, octavesApart));
    }

    /// <summary>
    /// Fifteen notes always reach past a nine-note staff; three ledger lines are the fewest that hold E and F for the right
    /// hand (up to E6 or F6) and G and A for the left (down to G1 or A1). Counted where each note is written, so an octave
    /// line counts for what it saves.
    /// </summary>
    [Theory]
    [InlineData(ScaleHands.Right, 2, 1)]
    [InlineData(ScaleHands.Left, 2, 1)]
    [InlineData(ScaleHands.Together, 2, 1)]
    [InlineData(ScaleHands.Together, 2, 2)]
    [InlineData(ScaleHands.Together, 1, 2)]
    public void Compose_TwoOctavesOrTwoApart_NeedsAtMostThreeLedgerLines(ScaleHands hands, int octaves, int octavesApart)
    {
        Assert.All(
            ScaleCatalog.Scales.SelectMany(scale => GetNotes(
                ScaleExerciseComposer.Compose(scale, hands, Tempo, octaves, octavesApart))),
            note => Assert.InRange(
                GrandStaffLayout.GetStaffPosition(GrandStaffLayout.GetNotatedPitch(note), note.Staff).LedgerLineOffsets.Count,
                0,
                3));
    }

    /// <summary>
    /// ABRSM's contrary-motion scale: both hands start on the tonic in unison, here middle C, and move apart and back. In
    /// C major the two hands then play the same finger at every note.
    /// </summary>
    [Fact]
    public void Compose_DivergentCMajor_StartsBothHandsOnMiddleCAndMovesThemApartAndBack()
    {
        Score score = ScaleExerciseComposer.Compose(GetScale("C major"), ScaleHands.Divergent, Tempo);
        ScoreNote[] right = GetNotes(score).Where(note => note.Staff == Staff.Treble).ToArray();
        ScoreNote[] left = GetNotes(score).Where(note => note.Staff == Staff.Bass).ToArray();

        Assert.Equal(
            "C4 D4 E4 F4 G4 A4 B4 C5 B4 A4 G4 F4 E4 D4 C4".Split(' '),
            right.Select(note => note.Pitch.ToString()));
        Assert.Equal(
            "C4 B3 A3 G3 F3 E3 D3 C3 D3 E3 F3 G3 A3 B3 C4".Split(' '),
            left.Select(note => note.Pitch.ToString()));
        Assert.Equal("123123454321321", string.Concat(right.Select(note => note.Fingering!.Number)));
        Assert.Equal("123123454321321", string.Concat(left.Select(note => note.Fingering!.Number)));
        Assert.Equal(
            right.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue)),
            left.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue)));
    }

    /// <summary>The way back of the divergent scale first: the hands start an octave either side of middle C and meet on it.</summary>
    [Fact]
    public void Compose_ConvergentCMajor_BringsBothHandsTogetherOnMiddleCAndBackOut()
    {
        Score score = ScaleExerciseComposer.Compose(GetScale("C major"), ScaleHands.Convergent, Tempo);
        ScoreNote[] right = GetNotes(score).Where(note => note.Staff == Staff.Treble).ToArray();
        ScoreNote[] left = GetNotes(score).Where(note => note.Staff == Staff.Bass).ToArray();

        Assert.Equal(
            "C5 B4 A4 G4 F4 E4 D4 C4 D4 E4 F4 G4 A4 B4 C5".Split(' '),
            right.Select(note => note.Pitch.ToString()));
        Assert.Equal(
            "C3 D3 E3 F3 G3 A3 B3 C4 B3 A3 G3 F3 E3 D3 C3".Split(' '),
            left.Select(note => note.Pitch.ToString()));
        Assert.Equal("543213212312345", string.Concat(right.Select(note => note.Fingering!.Number)));
        Assert.Equal("543213212312345", string.Concat(left.Select(note => note.Fingering!.Number)));
        Assert.Equal(
            right.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue)),
            left.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue)));
    }

    /// <summary>
    /// In contrary motion each hand plays the notes and fingers it plays in similar motion with the hands as far apart as
    /// each one travels, one of them starting from its top note: the left hand out from the unison, the right hand in to it.
    /// </summary>
    [Theory]
    [InlineData(ScaleHands.Divergent, 1)]
    [InlineData(ScaleHands.Divergent, 2)]
    [InlineData(ScaleHands.Convergent, 1)]
    [InlineData(ScaleHands.Convergent, 2)]
    public void Compose_ContraryMotion_PlaysEachHandsOwnNotesTheOtherWayAndMeetsInUnison(ScaleHands hands, int octaves)
    {
        int topIndex = 7 * octaves;
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            Score score = ScaleExerciseComposer.Compose(scale, hands, Tempo, octaves);
            ScoreNote[] right = GetNotes(score).Where(note => note.Staff == Staff.Treble).ToArray();
            ScoreNote[] left = GetNotes(score).Where(note => note.Staff == Staff.Bass).ToArray();
            Score similar = ScaleExerciseComposer.Compose(scale, ScaleHands.Together, Tempo, octaves, octavesApart: octaves);
            ScoreNote[] similarRight = GetNotes(similar).Where(note => note.Staff == Staff.Treble).ToArray();
            ScoreNote[] similarLeft = GetNotes(similar).Where(note => note.Staff == Staff.Bass).ToArray();

            (ScoreNote[] climbing, ScoreNote[] similarClimbing, ScoreNote[] falling, ScoreNote[] similarFalling) =
                hands == ScaleHands.Divergent
                    ? (right, similarRight, left, similarLeft)
                    : (left, similarLeft, right, similarRight);
            Assert.Equal(similarClimbing, climbing);
            // Its way down first, then its way up.
            ScoreNote[] expectedFalling = [.. similarFalling[topIndex..], .. similarFalling[1..(topIndex + 1)]];
            Assert.Equal(expectedFalling.Select(note => note.Pitch), falling.Select(note => note.Pitch));
            if (scale.Type != ScaleType.MelodicMinor)
            {
                // A melodic minor turns round on another finger, and other notes have to cancel an accidental.
                Assert.Equal(expectedFalling.Select(Played), falling.Select(Played));
            }

            Assert.Equal(
                similarClimbing.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue)),
                falling.Select(note => (note.MeasureIndex, note.BeatOffset, note.NoteValue)));
            int unison = hands == ScaleHands.Divergent ? 0 : topIndex;
            Assert.Equal(right[unison].Pitch, left[unison].Pitch);
            Assert.All(GetNotes(score), note => Assert.Equal(0, note.SoundingOctavesAboveNotated));
        });

        static (ScoreFingering?, ScoreAccidental?) Played(ScoreNote note) => (note.Fingering, note.Accidental);
    }

    /// <summary>
    /// The hands meet on the tonic between G3 and F♯4, so each hand needs as many ledger lines as with the hands an octave
    /// apart: two over one octave, three over two. The spacing of similar motion does not apply.
    /// </summary>
    [Theory]
    [InlineData(ScaleHands.Divergent, 1, 2)]
    [InlineData(ScaleHands.Divergent, 2, 3)]
    [InlineData(ScaleHands.Convergent, 1, 2)]
    [InlineData(ScaleHands.Convergent, 2, 3)]
    public void Compose_ContraryMotion_NeedsNoMoreLedgerLinesAndIgnoresTheHandsApart(
        ScaleHands hands,
        int octaves,
        int maximumLedgerLines)
    {
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            ScoreNote[] notes = GetNotes(ScaleExerciseComposer.Compose(scale, hands, Tempo, octaves));

            Assert.All(notes, note => Assert.InRange(
                GrandStaffLayout.GetStaffPosition(note.Pitch, note.Staff).LedgerLineOffsets.Count,
                0,
                maximumLedgerLines));
            Assert.Equal(notes, GetNotes(ScaleExerciseComposer.Compose(scale, hands, Tempo, octaves, octavesApart: 2)));
        });
    }

    [Fact]
    public void Compose_NullScale_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ScaleExerciseComposer.Compose(null!, ScaleHands.Right, Tempo));
    }

    private static Scale GetScale(string name) => ScaleCatalog.Scales.Single(scale => scale.Name == name);

    private static ScoreNote[] GetNotes(Score score) => score.Measures.SelectMany(measure => measure.Notes).ToArray();
}
