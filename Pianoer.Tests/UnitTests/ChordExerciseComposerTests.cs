using Pianoer.Music;
using Pianoer.Rendering;

namespace Pianoer.Tests.UnitTests;

public sealed class ChordExerciseComposerTests
{
    [Theory]
    [InlineData(ChordExercisePattern.MajorTriad, "C", "C4 E4 G4")]
    [InlineData(ChordExercisePattern.MinorTriad, "C", "C4 Eb4 G4")]
    [InlineData(ChordExercisePattern.DiminishedTriad, "B", "B4 D5 F5")]
    [InlineData(ChordExercisePattern.AugmentedTriad, "F♯", "F#4 A#4 Cx5")]
    [InlineData(ChordExercisePattern.MajorCadence, "C", "C4 E4 G4|F4 A4 C5|G4 B4 D5|C4 E4 G4")]
    [InlineData(ChordExercisePattern.MinorCadence, "A", "A4 C5 E5|D4 F4 A4|E4 G#4 B4|A4 C5 E5")]
    [InlineData(ChordExercisePattern.PopProgression, "F", "F4 A4 C5|C4 E4 G4|D4 F4 A4|Bb4 D5 F5")]
    public void Compose_PatternAndKey_WritesTheSpelledTriadsInOrder(
        ChordExercisePattern pattern,
        string tonic,
        string expected)
    {
        Scale selectedKey = ChordExerciseComposer.GetKeys(pattern).Single(scale => scale.TonicName == tonic);
        var options = new ChordExerciseOptions(pattern, selectedKey, ChordExerciseHands.Right);

        Score score = ChordExerciseComposer.Compose(options, 84);

        Assert.Equal(84, score.Tempo.BeatsPerMinute);
        Assert.Equal(
            expected.Split('|'),
            score.Measures.Select(measure => string.Join(' ', measure.Notes.Select(note => note.Pitch))));
        Assert.Equal(new TimeSignature(4, new NoteValue(4)), score.TimeSignature);
        Assert.All(score.Measures, measure =>
        {
            Assert.Equal([false, true, true], measure.Notes.Select(note => note.IsChordContinuation));
            Assert.All(measure.Notes, note =>
            {
                Assert.Equal(0, note.BeatOffset);
                Assert.Equal(new NoteValue(1), note.NoteValue);
            });
        });
    }

    /// <summary>
    /// Written out by hand from the thirds of each quality (Hutchinson, p. 32-33). The roots are the tonics of the major keys
    /// for a major or augmented triad and of the minor keys for a minor or diminished one, so C♯ minor is not D♭ F♭ A♭: no
    /// key signature belongs to D♭ minor (p. 12).
    /// </summary>
    [Theory]
    [InlineData(
        ChordExercisePattern.MajorTriad,
        "C E G|G B D|D F# A|A C# E|E G# B|B D# F#|F# A# C#|Db F Ab|Ab C Eb|Eb G Bb|Bb D F|F A C")]
    [InlineData(
        ChordExercisePattern.AugmentedTriad,
        "C E G#|G B D#|D F# A#|A C# E#|E G# B#|B D# Fx|F# A# Cx|Db F A|Ab C E|Eb G B|Bb D F#|F A C#")]
    [InlineData(
        ChordExercisePattern.MinorTriad,
        "A C E|E G B|B D F#|F# A C#|C# E G#|G# B D#|Eb Gb Bb|Bb Db F|F Ab C|C Eb G|G Bb D|D F A")]
    [InlineData(
        ChordExercisePattern.DiminishedTriad,
        "A C Eb|E G Bb|B D F|F# A C|C# E G|G# B D|Eb Gb Bbb|Bb Db Fb|F Ab Cb|C Eb Gb|G Bb Db|D F Ab")]
    public void Compose_TriadOnEveryRoot_IsSpelledInThirds(ChordExercisePattern pattern, string expected) =>
        Assert.Equal(
            expected.Split('|'),
            ChordExerciseComposer.GetKeys(pattern).Select(key => string.Join(
                ' ',
                ChordExerciseComposer
                    .Compose(new ChordExerciseOptions(pattern, key, ChordExerciseHands.Right), 60)
                    .Measures.Single().Notes.Select(note => note.Pitch.ToString()[..^1]))));

    [Fact]
    public void Compose_MinorDominant_PrintsTheRaisedLeadingToneAgainstTheKeySignature()
    {
        Scale eFlatMinor = ScaleCatalog.Scales.Single(scale => scale is
            { TonicLetter: NoteLetter.E, TonicAlter: -1, Type: ScaleType.HarmonicMinor });
        var options = new ChordExerciseOptions(
            ChordExercisePattern.MinorCadence, eFlatMinor, ChordExerciseHands.Left);

        Score score = ChordExerciseComposer.Compose(options, 60);

        Assert.Equal(-6, score.KeyFifths);
        ScoreNote leadingTone = score.Measures[2].Notes[1];
        Assert.Equal(new Pitch(NoteLetter.D, 0, 4), leadingTone.Pitch);
        Assert.Equal(ScoreAccidental.Natural, leadingTone.Accidental);
        Assert.True(score.KeepsWrittenStaves);
    }

    [Fact]
    public void Compose_BothHands_WritesEachRootBelowItsTrebleTriadAtTheSameOnset()
    {
        ChordExerciseOptions options = ChordExerciseOptions.Default with { Hands = ChordExerciseHands.Both };

        Score score = ChordExerciseComposer.Compose(options, 60);

        Assert.True(score.KeepsWrittenStaves);
        Assert.Equal([48, 53, 55, 48], score.Measures.Select(measure =>
            Assert.Single(measure.Notes, note => note.Staff == Staff.Bass).Pitch.MidiNumber));
        Assert.Equal(["C4 E4 G4", "F4 A4 C5", "G4 B4 D5", "C4 E4 G4"], score.Measures.Select(measure =>
            string.Join(' ', measure.Notes.Where(note => note.Staff == Staff.Treble).Select(note => note.Pitch))));
        Assert.All(score.Measures, measure => Assert.All(measure.Notes, note =>
        {
            Assert.Equal(0, note.BeatOffset);
            Assert.Equal(new NoteValue(1), note.NoteValue);
        }));
    }

    /// <summary>
    /// Root position, first inversion with the third at the bottom, second with the fifth (Hutchinson, p. 41), and back. The
    /// tonic of a sharp or flat key takes its notes from the key signature, so nothing has an accidental of its own.
    /// </summary>
    [Theory]
    [InlineData(
        ChordExercisePattern.MajorInversions, "C", ChordExerciseHands.Right, 0,
        "C4 E4 G4|E4 G4 C5|G4 C5 E5|E4 G4 C5|C4 E4 G4", "C → C/E → C/G → C/E → C")]
    [InlineData(
        ChordExercisePattern.MajorInversions, "D♭", ChordExerciseHands.Left, -5,
        "Db3 F3 Ab3|F3 Ab3 Db4|Ab3 Db4 F4|F3 Ab3 Db4|Db3 F3 Ab3", "D♭ → D♭/F → D♭/A♭ → D♭/F → D♭")]
    [InlineData(
        ChordExercisePattern.MinorInversions, "A", ChordExerciseHands.Left, 0,
        "A2 C3 E3|C3 E3 A3|E3 A3 C4|C3 E3 A3|A2 C3 E3", "Am → Am/C → Am/E → Am/C → Am")]
    [InlineData(
        ChordExercisePattern.MinorInversions, "F♯", ChordExerciseHands.Both, 3,
        "F#4 A4 C#5 F#3|A4 C#5 F#5 A3|C#5 F#5 A5 C#4|A4 C#5 F#5 A3|F#4 A4 C#5 F#3", "F♯m → F♯m/A → F♯m/C♯ → F♯m/A → F♯m")]
    public void Compose_Inversions_MovesTheLowestNoteUpAndBack(
        ChordExercisePattern pattern,
        string tonic,
        ChordExerciseHands hands,
        int expectedKeyFifths,
        string expected,
        string expectedDescription)
    {
        Scale key = ChordExerciseComposer.GetKeys(pattern).Single(scale => scale.TonicName == tonic);
        var options = new ChordExerciseOptions(pattern, key, hands);

        Score score = ChordExerciseComposer.Compose(options, 60);

        Assert.Equal(
            expected.Split('|'),
            score.Measures.Select(measure => string.Join(' ', measure.Notes.Select(note => note.Pitch))));
        Assert.Equal(expectedKeyFifths, score.KeyFifths);
        Assert.All(score.Measures.SelectMany(measure => measure.Notes), note => Assert.Null(note.Accidental));
        Assert.Equal(expectedDescription, ChordExerciseComposer.DescribeChords(options));
        Assert.Equal(
            $"{tonic} {(pattern == ChordExercisePattern.MajorInversions ? "major" : "minor")} · Inversions",
            ChordExerciseComposer.GetTitle(options));
    }

    /// <summary>
    /// The common tone stays and the other notes move by step between I and IV or V, and all three move to the nearest chord
    /// member between IV and V (Hutchinson, p. 379-380). The left hand plays the roots, so with both hands no chord is an
    /// inversion; one hand alone plays IV⁶₄ and V⁶.
    /// </summary>
    [Theory]
    [InlineData("C", ChordExerciseHands.Right, "C4 E4 G4|C4 F4 A4|B3 D4 G4|C4 E4 G4", "C → F/C → G/B → C")]
    [InlineData("C", ChordExerciseHands.Both, "C4 E4 G4 C3|C4 F4 A4 F3|B3 D4 G4 G3|C4 E4 G4 C3", "C major → F major → G major → C major")]
    [InlineData("G", ChordExerciseHands.Both, "G4 B4 D5 G3|G4 C5 E5 C3|F#4 A4 D5 D3|G4 B4 D5 G3", "G major → C major → D major → G major")]
    [InlineData("B♭", ChordExerciseHands.Left, "Bb2 D3 F3|Bb2 Eb3 G3|A2 C3 F3|Bb2 D3 F3", "B♭ → E♭/B♭ → F/A → B♭")]
    public void Compose_CadenceToTheNearestKeys_MovesEachVoiceAsLittleAsPossible(
        string tonic,
        ChordExerciseHands hands,
        string expected,
        string expectedDescription)
    {
        Scale key = ChordExerciseComposer.GetKeys(ChordExercisePattern.MajorCadenceNearestKeys).Single(scale => scale.TonicName == tonic);
        var options = new ChordExerciseOptions(ChordExercisePattern.MajorCadenceNearestKeys, key, hands);

        Score score = ChordExerciseComposer.Compose(options, 60);

        Assert.Equal(
            expected.Split('|'),
            score.Measures.Select(measure => string.Join(' ', measure.Notes.Select(note => note.Pitch))));
        Assert.Equal(key.KeyFifths, score.KeyFifths);
        Assert.Equal(expectedDescription, ChordExerciseComposer.DescribeChords(options));
        Assert.Equal($"{tonic} major · I–IV–V–I · Nearest keys", ChordExerciseComposer.GetTitle(options));
    }

    /// <summary>In every key no voice moves further than a third, and the notes stay within two ledger lines of the staff.</summary>
    [Theory]
    [InlineData(ChordExerciseHands.Right, "E4", "F5")]
    [InlineData(ChordExerciseHands.Left, "G2", "A3")]
    public void Compose_CadenceToTheNearestKeysInEveryKey_StaysInPlace(ChordExerciseHands hands, string bottomLine, string topLine)
    {
        const int twoLedgerLines = 5;
        int Position(string name) => new Pitch(Enum.Parse<NoteLetter>(name[..1]), 0, name[1] - '0').DiatonicIndex;

        Assert.All(ChordExerciseComposer.GetKeys(ChordExercisePattern.MajorCadenceNearestKeys), key =>
        {
            int[][] chords =
            [
                .. ChordExerciseComposer.Compose(new(ChordExercisePattern.MajorCadenceNearestKeys, key, hands), 60).Measures
                    .Select(measure => measure.Notes.Select(note => note.Pitch.DiatonicIndex).ToArray()),
            ];

            Assert.All(
                chords.Zip(chords.Skip(1)).SelectMany(pair => pair.First.Zip(pair.Second)),
                voice => Assert.InRange(Math.Abs(voice.First - voice.Second), 0, 2));
            Assert.All(
                chords.SelectMany(chord => chord),
                note => Assert.InRange(note, Position(bottomLine) - twoLedgerLines, Position(topLine) + twoLedgerLines));
        });
    }

    /// <summary>
    /// The usual fingerings of closed triads. Hutchinson has none, so they are general knowledge, checked against
    /// https://www.pianote.com/blog/how-to-practice-chord-inversions/. The shape is read off the written notes: two thirds in
    /// root position, a third under a fourth in first inversion, a fourth under a third in second.
    /// </summary>
    [Theory]
    [MemberData(nameof(PatternsAndHands))]
    public void Compose_EveryKey_FingersEachTriadByItsShape(ChordExercisePattern pattern, ChordExerciseHands hands)
    {
        Assert.All(ChordExerciseComposer.GetKeys(pattern), key =>
        {
            var options = new ChordExerciseOptions(pattern, key, hands);
            Assert.All(ChordExerciseComposer.Compose(options, 60).Measures, measure =>
            {
                ScoreNote[] triad = [.. measure.Notes.Where(note => note.Staff == options.TriadStaff)];
                int lower = triad[1].Pitch.DiatonicIndex - triad[0].Pitch.DiatonicIndex;
                int upper = triad[2].Pitch.DiatonicIndex - triad[1].Pitch.DiatonicIndex;
                string expected = (lower, upper, hands == ChordExerciseHands.Left) switch
                {
                    (2, 2, false) => "135",
                    (2, 3, false) => "125",
                    (3, 2, false) => "135",
                    (2, 2, true) => "531",
                    (2, 3, true) => "531",
                    (3, 2, true) => "521",
                    _ => throw new InvalidOperationException($"Not a closed triad: {string.Join(' ', triad.Select(note => note.Pitch))}."),
                };
                Assert.Equal(expected, GetFingers(triad));
                Assert.All(measure.Notes, note => Assert.NotNull(note.Fingering));
            });
        });
    }

    /// <summary>
    /// With both hands the left hand plays one low note to a chord: the little finger on the lowest of them, and a finger of
    /// its own on each of the others. A root alone is the little finger's.
    /// </summary>
    [Theory]
    [InlineData(ChordExercisePattern.MajorTriad, "A♭", "5")]
    [InlineData(ChordExercisePattern.MajorCadence, "C", "5215")]
    [InlineData(ChordExercisePattern.MajorCadence, "G", "1541")]
    [InlineData(ChordExercisePattern.MajorCadenceNearestKeys, "C", "5215")]
    [InlineData(ChordExercisePattern.MinorCadence, "F", "2152")]
    [InlineData(ChordExercisePattern.PopProgression, "C", "5213")]
    [InlineData(ChordExercisePattern.PopProgression, "G", "1435")]
    [InlineData(ChordExercisePattern.PopProgression, "E", "3152")]
    [InlineData(ChordExercisePattern.MajorInversions, "D", "53135")]
    [InlineData(ChordExercisePattern.MinorInversions, "E♭", "53135")]
    public void Compose_BothHands_FingersTheBassNotesInOneHandPosition(
        ChordExercisePattern pattern,
        string tonic,
        string expected)
    {
        Scale key = ChordExerciseComposer.GetKeys(pattern).Single(scale => scale.TonicName == tonic);

        Score score = ChordExerciseComposer.Compose(new ChordExerciseOptions(pattern, key, ChordExerciseHands.Both), 60);

        Assert.Equal(expected, GetFingers(GetBassNotes(score)));
    }

    [Theory]
    [MemberData(nameof(Patterns))]
    public void Compose_BothHandsInEveryKey_GivesHigherBassNotesFingersNearerTheThumb(ChordExercisePattern pattern) =>
        Assert.All(ChordExerciseComposer.GetKeys(pattern), key =>
        {
            Score score = ChordExerciseComposer.Compose(new ChordExerciseOptions(pattern, key, ChordExerciseHands.Both), 60);
            ScoreNote[] bass = [.. GetBassNotes(score).DistinctBy(note => note.Pitch.MidiNumber).OrderBy(note => note.Pitch.MidiNumber)];

            Assert.Equal(5, bass[0].Fingering!.Number);
            Assert.All(bass.Zip(bass.Skip(1)), pair =>
                Assert.True(pair.Second.Fingering!.Number < pair.First.Fingering!.Number));
            Assert.All(
                GetBassNotes(score).GroupBy(note => note.Pitch),
                samePitch => Assert.Single(samePitch.Select(note => note.Fingering).Distinct()));
        });

    /// <summary>
    /// An arpeggio plays one chord note at a time and can go up and back down through the chord (Hutchinson, p. 171-173).
    /// </summary>
    [Theory]
    [InlineData(
        ChordExercisePattern.MajorCadence, "C", ChordExerciseHands.Right,
        "C4 E4 G4 E4|F4 A4 C5 A4|G4 B4 D5 B4|C4 E4 G4 E4", "1353|1353|1353|1353")]
    [InlineData(
        ChordExercisePattern.MinorInversions, "A", ChordExerciseHands.Left,
        "A2 C3 E3 C3|C3 E3 A3 E3|E3 A3 C4 A3|C3 E3 A3 E3|A2 C3 E3 C3", "5313|5313|5212|5313|5313")]
    public void Compose_Arpeggios_PlayEachTriadUpAndBackInQuarterNotes(
        ChordExercisePattern pattern,
        string tonic,
        ChordExerciseHands hands,
        string expected,
        string expectedFingers)
    {
        Scale key = ChordExerciseComposer.GetKeys(pattern).Single(scale => scale.TonicName == tonic);

        Score score = ChordExerciseComposer.Compose(new ChordExerciseOptions(pattern, key, hands, IsArpeggio: true), 60);

        Assert.Equal(
            expected.Split('|'),
            score.Measures.Select(measure => string.Join(' ', measure.Notes.Select(note => note.Pitch))));
        Assert.Equal(expectedFingers.Split('|'), score.Measures.Select(measure => GetFingers(measure.Notes)));
        Assert.All(score.Measures, measure =>
        {
            Assert.Equal([0, 1, 2, 3], measure.Notes.Select(note => note.BeatOffset));
            Assert.All(measure.Notes, note =>
            {
                Assert.Equal(new NoteValue(4), note.NoteValue);
                Assert.False(note.IsChordContinuation);
            });
        });
    }

    [Fact]
    public void Compose_ArpeggiosWithBothHands_HoldTheBassNoteUnderTheWholeMeasure()
    {
        ChordExerciseOptions options = ChordExerciseOptions.Default with { Hands = ChordExerciseHands.Both, IsArpeggio = true };

        Score score = ChordExerciseComposer.Compose(options, 60);

        Assert.Equal(["C3", "F3", "G3", "C3"], GetBassNotes(score).Select(note => note.Pitch.ToString()));
        Assert.Equal("5215", GetFingers(GetBassNotes(score)));
        Assert.All(GetBassNotes(score), note => Assert.Equal((0, new NoteValue(1)), (note.BeatOffset, note.NoteValue)));
        Assert.Equal(
            ["C4 E4 G4 E4", "F4 A4 C5 A4", "G4 B4 D5 B4", "C4 E4 G4 E4"],
            score.Measures.Select(measure => string.Join(
                ' ', measure.Notes.Where(note => note.Staff == Staff.Treble).Select(note => note.Pitch))));
    }

    /// <summary>History and the guided path know an exercise by its title, so arpeggios need their own.</summary>
    [Theory]
    [MemberData(nameof(Patterns))]
    public void GetTitle_Arpeggios_IsTheChordsTitleAndSaysSo(ChordExercisePattern pattern)
    {
        var chords = new ChordExerciseOptions(
            pattern, ChordExerciseComposer.GetKeys(pattern)[0], ChordExerciseHands.Right);

        string title = ChordExerciseComposer.GetTitle(chords with { IsArpeggio = true });

        Assert.Equal($"{ChordExerciseComposer.GetTitle(chords)} · Arpeggios", title);
    }

    public static TheoryData<ChordExercisePattern> Patterns => new(Enum.GetValues<ChordExercisePattern>());

    public static TheoryData<ChordExercisePattern, ChordExerciseHands> PatternsAndHands
    {
        get
        {
            var data = new TheoryData<ChordExercisePattern, ChordExerciseHands>();
            foreach (ChordExercisePattern pattern in Enum.GetValues<ChordExercisePattern>())
            {
                foreach (ChordExerciseHands hands in Enum.GetValues<ChordExerciseHands>())
                {
                    data.Add(pattern, hands);
                }
            }

            return data;
        }
    }

    private static string GetFingers(IEnumerable<ScoreNote> notes) =>
        string.Concat(notes.Select(note => note.Fingering?.Number.ToString() ?? "-"));

    private static ScoreNote[] GetBassNotes(Score score) =>
        [.. score.Measures.SelectMany(measure => measure.Notes).Where(note => note.Staff == Staff.Bass)];

    /// <summary>As the other chords: B3 to F♯4 in root position already goes just over the bass staff's second ledger line.</summary>
    [Fact]
    public void Compose_InversionsInEveryKey_NeedAtMostTwoLedgerLines()
    {
        ChordExercisePattern[] patterns = [ChordExercisePattern.MajorInversions, ChordExercisePattern.MinorInversions];
        Assert.All(
            from pattern in patterns
            from key in ChordExerciseComposer.GetKeys(pattern)
            from hands in Enum.GetValues<ChordExerciseHands>()
            from measure in ChordExerciseComposer.Compose(new ChordExerciseOptions(pattern, key, hands), 60).Measures
            from note in measure.Notes
            select note,
            note => Assert.InRange(GrandStaffLayout.GetStaffPosition(note.Pitch, note.Staff).LedgerLineOffsets.Count, 0, 2));
    }
}
