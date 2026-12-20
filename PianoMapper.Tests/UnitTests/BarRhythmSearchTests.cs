using System.Xml.Linq;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class BarRhythmSearchTests
{
    private const int SlotWidth = 15;
    private const int QuarterTypeIndex = 2;
    private const int EighthTypeIndex = 3;
    private const int SixteenthTypeIndex = 4;
    private const int ThirtySecondTypeIndex = 5;
    private const int SixtyFourthTypeIndex = 6;

    // A 3/4 bar of 64th notes, some with twice the room after them because they are 32nds that lost a beam. With three of
    // those there are so many ways to choose three notes that the search gives up before it is through.
    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public void FindRepair_TooManyWaysToTry_GivesUp(int misreadNotes, bool isRepaired)
    {
        var bar = new BarRhythm(new RecognizedBar(new XElement("measure"), Divisions: 16, Beats: 3, BeatType: 4, Content: 0, IsPickup: false));
        int[] misread = [.. Enumerable.Range(1, misreadNotes).Select(index => index * 10)];
        int x = 0;
        var chords = new List<BarChord>();
        for (int index = 0; index < 48 - misreadNotes; index++)
        {
            chords.Add(new BarChord([], Staff: 1, Voice: "1", x, BeamGroup: null, new ChordRhythm(0, SixtyFourthTypeIndex, 0, 1, 1)));
            x += misread.Contains(index) ? 2 * SlotWidth : SlotWidth;
        }

        ChordRhythm[]? repair = BarRhythmSearch.FindRepair(chords, bar);

        Assert.Equal(isRepaired, repair is not null);
        if (isRepaired)
        {
            Assert.Equal(misread, repair!.Index().Where(item => item.Item.TypeIndex < SixtyFourthTypeIndex).Select(item => item.Index));
        }
    }

    // A 5/32 bar with a 32nd and an eighth in the bass. Over it stand two beamed eighths, the first of which misses two
    // beams. Letting the two overlap would change fewer symbols.
    [Fact]
    public void FindRepair_NotesUnderOneBeam_FollowEachOther()
    {
        var bar = new BarRhythm(new RecognizedBar(new XElement("measure"), Divisions: 8, Beats: 5, BeatType: 32, Content: 0, IsPickup: false));
        BarChord[] chords =
        [
            new([], Staff: 1, Voice: "1", X: 10, BeamGroup: 0, new ChordRhythm(0, EighthTypeIndex, 0, 1, 1)),
            new([], Staff: 1, Voice: "1", X: 30, BeamGroup: 0, new ChordRhythm(0, EighthTypeIndex, 0, 1, 1)),
            new([], Staff: 2, Voice: "5", X: 10, BeamGroup: null, new ChordRhythm(0, ThirtySecondTypeIndex, 0, 1, 1)),
            new([], Staff: 2, Voice: "5", X: 30, BeamGroup: null, new ChordRhythm(0, EighthTypeIndex, 0, 1, 1)),
        ];

        ChordRhythm[]? repair = BarRhythmSearch.FindRepair(chords, bar);

        Assert.Equal(
            [ThirtySecondTypeIndex, EighthTypeIndex, ThirtySecondTypeIndex, EighthTypeIndex],
            Assert.IsType<ChordRhythm[]>(repair).Select(chord => chord.TypeIndex));
    }

    // Two eighths that were read with a beam too many. In a crowded bar they stand exactly a staff space apart.
    [Fact]
    public void FindRepair_NotesAStaffSpaceApart_AreNotTakenForOneChord()
    {
        var bar = new BarRhythm(new RecognizedBar(new XElement("measure"), Divisions: 8, Beats: 2, BeatType: 8, Content: 0, IsPickup: false));
        BarChord[] chords =
        [
            new([], Staff: 1, Voice: "1", X: 10, BeamGroup: null, new ChordRhythm(0, QuarterTypeIndex, 0, 1, 1)),
            new([], Staff: 2, Voice: "5", X: 10, BeamGroup: 0, new ChordRhythm(0, SixteenthTypeIndex, 0, 1, 1)),
            new([], Staff: 2, Voice: "5", X: 20, BeamGroup: 0, new ChordRhythm(0, SixteenthTypeIndex, 0, 1, 1)),
        ];

        ChordRhythm[]? repair = BarRhythmSearch.FindRepair(chords, bar);

        Assert.Equal([QuarterTypeIndex, EighthTypeIndex, EighthTypeIndex], Assert.IsType<ChordRhythm[]>(repair).Select(chord => chord.TypeIndex));
    }
}
