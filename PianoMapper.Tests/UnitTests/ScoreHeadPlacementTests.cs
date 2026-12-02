using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreHeadPlacementTests
{
    // A measure of four beats in a row of four or five: a beat is 0.1, an eighth 0.05.
    private const double StartX = 1;
    private const double EndX = 1.4;
    private const double Beats = 4;
    private const double Inset = 0.0146;

    private static readonly double[] eighths = [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5];
    private static readonly double[] sixteenths = [.. Enumerable.Range(0, 16).Select(index => index / 4.0)];

    private static ScoreHeadOnset[] Staff(params double[] beats) => [.. beats.Select(beat => new ScoreHeadOnset(beat))];

    private static ScoreHeadOnset[] StaffWithRoomBefore(double beat, double room, params double[] beats) =>
        [.. beats.Select(item => new ScoreHeadOnset(item, RoomBefore: item == beat ? room : 0))];

    private static double[] Place(params ScoreHeadOnset[][] staves) => PlaceIn(StartX + 0.0146, EndX - 0.0146, EndX, staves);

    private static double[] PlaceIn(double lowX, double highX, double endX, params ScoreHeadOnset[][] staves) =>
        [.. ScoreHeadPlacement.Place(StartX, endX, Beats, lowX, highX, staves).Select(head => head.X)];

    private static void AssertXs(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected[index], actual[index], precision: 9);
        }
    }

    [Fact]
    public void Place_EnoughRoom_PutsEveryHeadJustRightOfItsOwnMoment()
    {
        AssertXs([1.0146, 1.1146, 1.2146, 1.3146], Place(Staff(0, 1, 2, 3)));
    }

    [Fact]
    public void Place_OnsetsOfBothStaves_ReturnsEachMomentOnceInOrder()
    {
        var heads = ScoreHeadPlacement.Place(StartX, EndX, Beats, StartX + Inset, EndX - Inset, [Staff(0, 3), Staff(0, 1.5)]);

        Assert.Equal([0, 1.5, 3], heads.Select(head => head.Beat));
        AssertXs([1.0146, 1.1646, 1.3146], [.. heads.Select(head => head.X)]);
    }

    [Fact]
    public void Place_MeasureOfAnotherLength_SpreadsOverItsOwnBeats()
    {
        var heads = ScoreHeadPlacement.Place(StartX, EndX, lengthInBeats: 1, StartX + Inset, EndX - Inset, [Staff(0, 0.5)]);

        AssertXs([1.0146, 1.2146], [.. heads.Select(head => head.X)]);
    }

    [Fact]
    public void Place_NoOnsets_ReturnsNone()
    {
        Assert.Empty(Place(Staff(), Staff()));
    }

    [Theory]
    [InlineData(0, 1.0146)]
    [InlineData(2.5, 1.2646)]
    public void Place_OneOnset_StandsJustRightOfItsMoment(double beat, double expectedX)
    {
        AssertXs([expectedX], Place(Staff(beat)));
    }

    [Fact]
    public void Place_OneOnsetBetweenTighterLimits_StaysBetweenThem()
    {
        AssertXs([1.06], PlaceIn(1.06, 1.3, EndX, Staff(0)));
        AssertXs([1.3], PlaceIn(1.06, 1.3, EndX, Staff(3.5)));
    }

    [Fact]
    public void Place_GapTooSmall_SpreadsToBothSidesAndLeavesTheOthersAlone()
    {
        // 0.07 before the head of beat 2: 0.02 more than its even 0.05, half of it taken on each side.
        AssertXs(
            [1.0146, 1.0646, 1.1146, 1.1546, 1.2246, 1.2646, 1.3146, 1.3646],
            Place(StaffWithRoomBefore(2, 0.07, eighths)));
    }

    [Fact]
    public void Place_GapMuchTooSmall_PushesTheNextHeadsNoCloserThanThreeQuartersOfTheirEvenGap()
    {
        // 0.11 is 0.06 too much: 0.0125 from each of the two gaps beside it and the rest from the next ones.
        double[] xs = Place(StaffWithRoomBefore(2, 0.11, eighths));

        double[] gaps = [.. xs.Zip(xs.Skip(1), (left, right) => right - left)];
        Assert.Equal(0.11, gaps[3], precision: 9);
        Assert.Equal(0.0375, gaps[2], precision: 9);
        Assert.Equal(0.0375, gaps[4], precision: 9);
        Assert.All(gaps, gap => Assert.True(gap >= 0.0375 - 1e-9));
        Assert.Equal(1.0146, xs[0], precision: 9);
        // The tight spot is centred where its heads want to be: between beats 1.5 and 2, at 1.19.
        Assert.Equal(1.1896, (xs[3] + xs[4]) / 2, precision: 9);
    }

    [Fact]
    public void Place_LastHeadsPastTheirLimit_AreHeldBackAndTheOthersStay()
    {
        // The last sixteenth wants 1.3896 but may not pass 1.3854, and the one before it keeps 0.01875 from it.
        double[] xs = Place(Staff(sixteenths));

        Assert.Equal(1.3854, xs[15], precision: 9);
        Assert.Equal(1.3646, xs[14], precision: 9);
        AssertXs([.. sixteenths[..14].Select(beat => 1.0146 + (beat / 10))], xs[..14]);
    }

    [Fact]
    public void Place_FirstHeadKeptFromTheStart_PushesOnlyTheHeadsItWouldCrowd()
    {
        // The first eighth has to stand 0.0254 further right than it wants to; the next one keeps 0.0375 from it.
        AssertXs([1.04, 1.0775, 1.115, 1.1646], PlaceIn(1.04, EndX - Inset, EndX, Staff(0, 0.5, 1, 1.5)));
    }

    [Fact]
    public void Place_RoomBetweenNeighboursOfAnotherStaff_IsNotKept()
    {
        double[] xs = Place(StaffWithRoomBefore(3, 0.07, 0, 3), Staff(eighths));

        AssertXs([.. eighths.Select(beat => 1.0146 + (beat / 10))], xs);
    }

    [Fact]
    public void Place_RoomBetweenNeighboursOfOneStaff_IsSpreadOverTheOnsetsBetweenThem()
    {
        // Beat 2 to 2.5 is 0.05; kept at 0.07, and the sixteenth of the other staff stays in the middle of it.
        double[] xs = Place(StaffWithRoomBefore(2.5, 0.07, 2, 2.5), Staff(2.25));

        AssertXs([1.2046, 1.2396, 1.2746], xs);
    }

    [Fact]
    public void Place_RoomAfterAnOnset_IsKeptFromTheNextOfItsStaff()
    {
        ScoreHeadOnset[] treble = [new(1), new(1.5, RoomAfter: 0.07), new(2), new(2.5)];

        AssertXs([1.1146, 1.1546, 1.2246, 1.2646], Place(treble));
    }

    [Fact]
    public void Place_RoomsOfBothNeighbours_KeepsTheLargerOne()
    {
        ScoreHeadOnset[] treble = [new(1, RoomAfter: 0.06), new(1.5, RoomBefore: 0.07)];

        AssertXs([1.1046, 1.1746], Place(treble));
    }

    [Fact]
    public void Place_RoomManyTimesTheEvenGap_IsCappedAtTwoAndAHalfOfIt()
    {
        // A sixteenth is 0.025 here, so 0.2 becomes 0.0625.
        double[] xs = Place(StaffWithRoomBefore(1.25, 0.2, 1, 1.25));

        Assert.Equal(0.0625, xs[1] - xs[0], precision: 9);
    }

    [Fact]
    public void Place_MeasureCannotHoldItsGaps_ShrinksTheGapsWithoutARoomFirst()
    {
        // Sixteenths 0.01 apart: 2.5 of that before beat 2, and the fourteen other gaps get what is left of the area.
        double[] xs = PlaceIn(1.01, 1.145, 1.16, StaffWithRoomBefore(2, 0.2, sixteenths));
        double[] tight = PlaceIn(1.01, 1.11, 1.16, StaffWithRoomBefore(2, 0.2, sixteenths));

        double[] gaps = [.. tight.Zip(tight.Skip(1), (left, right) => right - left)];
        Assert.Equal(0.025, xs[8] - xs[7], precision: 9);
        Assert.Equal(0.025, gaps[7], precision: 9);
        Assert.All(gaps.Where((_, index) => index != 7), gap => Assert.Equal((0.1 - 0.025) / 14, gap, precision: 9));
    }

    [Fact]
    public void Place_MeasureCannotHoldItsRoomsEither_ShrinksThemNoFurtherThanTheOthers()
    {
        // Half an even gap each would take 0.075 of the 0.08 that there is, so the room gets only 0.005 more than that.
        double[] xs = PlaceIn(1.01, 1.09, 1.16, StaffWithRoomBefore(2, 0.2, sixteenths));

        double[] gaps = [.. xs.Zip(xs.Skip(1), (left, right) => right - left)];
        Assert.Equal(0.01, gaps[7], precision: 9);
        Assert.All(gaps.Where((_, index) => index != 7), gap => Assert.Equal(0.005, gap, precision: 9));
    }

    [Fact]
    public void Place_MeasureCannotHoldHalfOfItsEvenGaps_SharesTheAreaEvenly()
    {
        double[] xs = PlaceIn(1.01, 1.04, 1.16, StaffWithRoomBefore(2, 0.2, sixteenths));

        Assert.All(xs.Zip(xs.Skip(1), (left, right) => right - left), gap => Assert.Equal(0.002, gap, precision: 9));
    }

    public static TheoryData<double, double> Crowds()
    {
        var crowds = new TheoryData<double, double>();
        foreach (double width in new[] { 0.4, 0.2, 0.1, 0.05, 0.02 })
        {
            foreach (double room in new[] { 0, 0.02, 0.045, 0.2 })
            {
                crowds.Add(width, room);
            }
        }

        return crowds;
    }

    [Theory]
    [MemberData(nameof(Crowds))]
    public void Place_AnyCrowd_KeepsTheOrderBetweenTheLimitsAndNeverSharesAnX(double width, double room)
    {
        ScoreHeadOnset[] treble = [.. sixteenths.Select(beat => new ScoreHeadOnset(beat, RoomBefore: beat % 1 == 0 ? room : 0))];
        ScoreHeadOnset[] bass = [.. Enumerable.Range(0, 12).Select(index => new ScoreHeadOnset(index / 3.0, RoomAfter: room))];
        double lowX = StartX + (width / 4);
        double highX = StartX + (width * 2 / 3);

        double[] xs = PlaceIn(lowX, highX, StartX + width, treble, bass);

        Assert.Equal(24, xs.Length);
        Assert.Equal(xs.Order().Distinct(), xs);
        Assert.All(xs.Zip(xs.Skip(1)), pair => Assert.True(pair.Second - pair.First > 1e-6));
        Assert.True(xs[0] >= lowX - 1e-9 && xs[^1] <= highX + 1e-9);
    }

    [Fact]
    public void GetLimits_UsualMeasure_KeepsHalfAHeadAndAirFromBothEnds()
    {
        var (lowX, highX) = ScoreHeadPlacement.GetLimits(StartX, EndX, startRoom: 0, endRoom: 0);

        Assert.Equal(1.0146, lowX, precision: 9);
        Assert.Equal(1.3854, highX, precision: 9);
    }

    [Fact]
    public void GetLimits_RoomForWhatTheFirstAndLastHeadDraw_IsAddedToIt()
    {
        var (lowX, highX) = ScoreHeadPlacement.GetLimits(StartX, EndX, startRoom: 0.02, endRoom: 0.01);

        Assert.Equal(1.0346, lowX, precision: 9);
        Assert.Equal(1.3754, highX, precision: 9);
    }

    [Fact]
    public void GetLimits_ShortAxis_LeavesTheHeadsMostOfIt()
    {
        // Between two repeat signs in a row of twelve: the usual inset on both sides would be half of such a measure.
        var (lowX, highX) = ScoreHeadPlacement.GetLimits(StartX, StartX + 0.05, startRoom: 0, endRoom: 0);

        Assert.Equal(1.01, lowX, precision: 9);
        Assert.Equal(1.04, highX, precision: 9);
    }

    [Fact]
    public void GetLimits_RoomsLargerThanTheMeasure_LeaveTheHeadsSomeOfIt()
    {
        var (lowX, highX) = ScoreHeadPlacement.GetLimits(StartX, StartX + 0.06, startRoom: 0.07, endRoom: 0.04);

        Assert.Equal(1.03, lowX, precision: 9);
        Assert.Equal(1.04, highX, precision: 9);
    }
}
