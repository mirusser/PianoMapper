using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// The accidentals of notes that sound together on a staff, as Hutchinson's "Music Theory for the 21st-Century Classroom" prints
// them (p. 31, and measured on its other chords). Distances are staff spaces on the 916 x 240 canvas the scene's offsets were
// measured on: 440 px per scene-X unit and 7.5276 px per staff space.
public sealed class GrandStaffAccidentalPlacementTests
{
    private const double StaffSpacesPerSceneX = 440 / 7.5276;
    private const double HalfHead = 0.6;
    private const double HalfSharp = 0.476;

    /// <summary>
    /// The highest note's sign stands next to the heads, then the lowest one's, then the ones between them, each a third of a
    /// staff space clear of the one before it. Signs a seventh apart or more share a column.
    /// </summary>
    [Theory]
    [InlineData("E4# G4# B4#", "2.206 3.485 0.927")]
    [InlineData("E4b G4b B4b", "2.094 3.261 0.927")]
    [InlineData("G4# B4#", "2.206 0.927")]
    [InlineData("F4# B4b", "2.094 0.927")]
    [InlineData("F4b B4#", "2.206 0.927")]
    // A sixth is staggered and a seventh is not.
    [InlineData("E4# C5#", "2.206 0.927")]
    [InlineData("E4# D5#", "0.927 0.927")]
    // The outer notes of an octave share the first column, which leaves the second one for the note between them.
    [InlineData("D4b A4b D5b", "0.927 2.094 0.927")]
    // Four and five notes go on from the outside in.
    [InlineData("C4# E4# G4# B4#", "0.927 3.485 2.206 0.927")]
    [InlineData("C4# E4# G4# B4# D5#", "0.927 3.485 4.763 2.206 0.927")]
    // An unaltered note takes no column.
    [InlineData("F4 A4# C5#", "2.206 0.927")]
    public void BuildScore_ChordWithAccidentals_StaggersThem(string pitches, string expectedDistances)
    {
        var scene = BuildScore(Chord(pitches, beat: 1));

        Assert.Equal(expectedDistances, string.Join(' ', GetDistances(scene).Select(distance => distance.ToString("0.000"))));
    }

    /// <summary>
    /// The heads of a second stand on both sides of the stem, and every sign is left of both: the lower one of a stem that goes
    /// down is the one on the left.
    /// </summary>
    [Theory]
    [InlineData("E4# F4#")]
    [InlineData("C5# D5#")]
    [InlineData("G4# A4# E5#")]
    public void BuildScore_SecondWithAccidentals_PutsThemLeftOfBothHeads(string pitches)
    {
        var scene = BuildScore(Chord(pitches, beat: 1));

        double leftHead = scene.Notes.Min(note => note.X);
        Assert.True(scene.Notes.Max(note => note.X) > leftHead);
        GrandStaffGlyph[] signs = GetAccidentals(scene);
        Assert.Equal(pitches.Split(' ').Length, signs.Length);
        Assert.All(signs, sign => Assert.Equal(leftHead, sign.AnchorX));
        Assert.Equal(0.927, GetDistances(scene).Min(), 3);
        Assert.All(signs, sign => Assert.Single(scene.Notes, note => note.X == sign.NoteX && note.Y == sign.Y));
        AssertSignsAreClearOfEachOther(scene);
    }

    /// <summary>Two voices share their accidentals' columns as one chord does.</summary>
    [Fact]
    public void BuildScore_AccidentalsOfTwoVoices_AreStaggeredTogether()
    {
        var scene = BuildScore(
            Note("C5#", 1, new NoteValue(2)),
            Note("A4#", 1, new NoteValue(4)));

        Assert.Equal([0.927, 2.206], GetDistances(scene).Order().Select(distance => Math.Round(distance, 3)));
        AssertSignsAreClearOfEachOther(scene);
    }

    /// <summary>Two voices on one note print one sign, not two beside each other.</summary>
    [Fact]
    public void BuildScore_SameAccidentalOnAUnison_StandsInOnePlace()
    {
        var scene = BuildScore(
            Note("A4#", 1, new NoteValue(2)),
            Note("A4#", 1, new NoteValue(4)));

        Assert.Single(GetAccidentals(scene).Select(sign => sign.X).Distinct());
    }

    [Fact]
    public void BuildScore_AccidentalsOfBothStaves_DoNotPushEachOtherAside()
    {
        var scene = BuildScore([.. Chord("G4# B4#", beat: 1), .. Chord("G2# B2#", beat: 1, Staff.Bass)]);

        Assert.Equal([0.927, 0.927, 2.206, 2.206], GetDistances(scene).Order().Select(distance => Math.Round(distance, 3)));
    }

    /// <summary>All of a chord's columns are clear of the barline before it, or of the note before it on its staff.</summary>
    [Theory]
    [InlineData("G4# B4#", 0)]
    [InlineData("E4# G4# B4#", 0)]
    [InlineData("C4# E4# G4# B4#", 0)]
    [InlineData("G4# B4#", 1)]
    [InlineData("E4# G4# B4#", 1)]
    [InlineData("E4# G4# B4#", 0.5)]
    [InlineData("C5# D5# F5#", 1)]
    public void BuildScore_ChordWithAccidentals_HasTheRoomItsColumnsNeed(string pitches, double beat)
    {
        ScoreNote[] before = beat > 0 ? [Note("G4", 0, new NoteValue(beat < 1 ? 8 : 4))] : [];
        var scene = BuildScore([.. before, .. Chord(pitches, beat)]);

        double signsLeft = GetSigns(scene).Min(sign => sign.Left);
        double obstacle = beat > 0
            ? (scene.Notes[0].X * StaffSpacesPerSceneX) + HalfHead
            : GetBarlineXBefore(scene.Notes[0], scene) * StaffSpacesPerSceneX;
        Assert.True(signsLeft - obstacle >= 0.1, $"{signsLeft - obstacle} staff spaces are left before the signs.");
    }

    /// <summary>
    /// A phone's 640 px canvas has 302 px per scene-X unit and 7.53 px per staff space. A sharp on a measure's first note is
    /// drawn there at nine tenths of its size at least, with a pixel of air on both sides.
    /// </summary>
    [Fact]
    public void BuildScore_FirstNoteWithAnAccidental_HasRoomForItOnAPhone()
    {
        const double barlineHalfWidth = 0.75;
        const double air = 1;
        const double smallestSharpWidth = 0.9 * 0.952 * 7.5276;
        var scene = BuildScore(Note("G4#", 0, new NoteValue(4)));

        double headLeft = ((scene.Notes[0].X - GetBarlineXBefore(scene.Notes[0], scene)) * 302) - (HalfHead * 7.5276);
        Assert.True(headLeft >= barlineHalfWidth + air + smallestSharpWidth + air, $"{headLeft} px are left.");
    }

    /// <summary>A room is capped, so a chord with many signs never pushes a neighbour past another note or the barline.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(12)]
    public void BuildScore_ManyAccidentalsInARowOfAnyLength_KeepTheNotesInOrder(int measuresPerRow)
    {
        ScoreNote[] notes = [.. Enumerable.Range(0, 8).SelectMany(index => Chord("C4# E4# G4# B4#", index / 2.0, value: new NoteValue(8)))];
        ScoreMeasure[] measures = [.. Enumerable.Range(0, 12).Select(measure =>
            new ScoreMeasure([.. notes.Select(note => note with { MeasureIndex = measure })], []))];
        var score = new Score("test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, measures);

        var parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0, visibleMeasureCount: measuresPerRow);

        Assert.All(parts.Notes.GroupBy(note => note.Address!.Value.MeasureIndex), measure =>
        {
            ScoreNotationMeasureLayout layout = parts.NotationMeasureLayouts[measure.Key];
            double[] xs = [.. measure.GroupBy(note => note.ScoreOnsetBeats).Select(moment => (double)moment.First().X)];
            Assert.Equal(8, xs.Length);
            Assert.All(xs.Zip(xs.Skip(1)), pair => Assert.True(pair.Second > pair.First));
            Assert.InRange(xs[0], layout.StartX, layout.EndX);
            Assert.InRange(xs[^1], layout.StartX, layout.EndX);
        });
    }

    /// <summary>A dot stops before the first sign at its height, not before the column next to the heads.</summary>
    [Fact]
    public void BuildScore_DottedNoteBeforeStaggeredAccidentals_StopsAtTheNearestSign()
    {
        var scene = BuildScore([
            Note("G4", 0, new NoteValue(4, 1)),
            .. Chord("E4# G4# B4#", 1.5, value: new NoteValue(8))]);

        double nearestSign = GetAccidentals(scene).Min(sign => sign.X);
        Assert.Equal(nearestSign, Assert.NotNull(scene.Notes[0].DotLimitX), 9);
    }

    /// <summary>A chord is never played at one instant, and can roll a little. Its signs are staggered from its leftmost head.</summary>
    [Fact]
    public void BuildLivePair_ChordWithAccidentals_StaggersThem()
    {
        PerformedNote[] notes =
        [
            .. new[] { ("F4#", 500), ("A4#", 535), ("C5#", 518) }.Select(key => new PerformedNote
            {
                Pitch = ParsePitch(key.Item1),
                StartTime = TimeSpan.FromMilliseconds(key.Item2),
                ReleaseTime = TimeSpan.FromMilliseconds(1000),
            }),
        ];

        var scene = GrandStaffSceneBuilder.BuildLivePair(notes, TimeSpan.FromSeconds(1.5)).Upper;

        double leftHead = scene.Notes.Min(note => note.X);
        Assert.All(GetAccidentals(scene), sign => Assert.Equal(leftHead, sign.AnchorX));
        Assert.Equal([2.206, 3.485, 0.927], GetDistances(scene).Select(distance => Math.Round(distance, 3)));
    }

    [Fact]
    public void BuildLivePair_NotesPlayedOneAfterAnother_KeepTheirOwnSigns()
    {
        PerformedNote[] notes =
        [
            .. new[] { ("F4#", 500), ("A4#", 750) }.Select(key => new PerformedNote
            {
                Pitch = ParsePitch(key.Item1),
                StartTime = TimeSpan.FromMilliseconds(key.Item2),
                ReleaseTime = TimeSpan.FromMilliseconds(key.Item2 + 200),
            }),
        ];

        var scene = GrandStaffSceneBuilder.BuildLivePair(notes, TimeSpan.FromSeconds(1.5)).Upper;

        Assert.Equal([0.927, 0.927], GetDistances(scene).Select(distance => Math.Round(distance, 3)));
        Assert.All(GetAccidentals(scene), sign => Assert.Equal(sign.NoteX, sign.AnchorX));
    }

    private readonly record struct SignInk(double Left, double Right, double Top, double Bottom);

    private static GrandStaffGlyph[] GetAccidentals(GrandStaffScene scene) =>
        [.. scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental)];

    /// <summary>How far each sign's right edge stands left of the middle of its chord's leftmost head: canvas.js ends it there.</summary>
    private static double[] GetDistances(GrandStaffScene scene) =>
    [
        .. GetAccidentals(scene).Select(sign => ((Assert.NotNull(sign.AnchorX) - sign.X) * StaffSpacesPerSceneX) - HalfSharp),
    ];

    private static double GetBarlineXBefore(GrandStaffNote note, GrandStaffScene scene) =>
        scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Barline && line.X0 < note.X).Max(line => line.X0);

    private static SignInk[] GetSigns(GrandStaffScene scene)
    {
        double staffSpace = scene.Lines[1].Y0 - scene.Lines[0].Y0;
        return
        [
            .. GetAccidentals(scene).Select(sign =>
            {
                var ink = GrandStaffSceneBuilder.GetAccidentalInk(sign.Text);
                double right = (sign.X * StaffSpacesPerSceneX) + HalfSharp;
                double y = sign.Y / staffSpace;
                return new SignInk(right - ink.Width, right, y + ink.Above, y - ink.Below);
            }),
        ];
    }

    private static void AssertSignsAreClearOfEachOther(GrandStaffScene scene)
    {
        SignInk[] signs = GetSigns(scene);
        foreach (var (first, index) in signs.Select((sign, index) => (sign, index)))
        {
            Assert.All(signs.Skip(index + 1), second => Assert.True(
                first.Right <= second.Left || second.Right <= first.Left || first.Bottom >= second.Top || second.Bottom >= first.Top));
        }
    }

    private static GrandStaffScene BuildScore(params ScoreNote[] notes) => GrandStaffSceneBuilder.BuildScore(
        new Score("test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, [new ScoreMeasure(notes, [])]),
        firstVisibleMeasure: 0);

    private static ScoreNote[] Chord(string pitches, double beat, Staff staff = Staff.Treble, NoteValue? value = null) =>
    [
        .. pitches.Split(' ').Select((pitch, index) =>
            Note(pitch, beat, value ?? new NoteValue(4), staff) with { IsChordContinuation = index > 0 }),
    ];

    private static ScoreNote Note(string pitch, double beat, NoteValue value, Staff staff = Staff.Treble) =>
        new(ParsePitch(pitch), value, 0, beat, staff);

    // "F4#": the letter, the octave and the sign, in that order so that a chord reads from the bottom up.
    private static Pitch ParsePitch(string pitch)
    {
        Assert.True(Pitch.TryParse(pitch.Length > 2 ? $"{pitch[0]}{pitch[2]}{pitch[1]}" : pitch, out Pitch parsed));
        return parsed;
    }
}
