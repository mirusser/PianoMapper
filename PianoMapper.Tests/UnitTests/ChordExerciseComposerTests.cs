using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Tests.UnitTests;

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
