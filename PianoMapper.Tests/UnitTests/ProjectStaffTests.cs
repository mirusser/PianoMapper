using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class ProjectStaffTests
{
    // The lines rise by 10 pixels from left to right, as on a scan that is not straight.
    private static readonly ProjectStaff Staff = new("1", 1, [(0, 100), (100, 90)], [(0, 180), (100, 170)]);

    [Theory]
    [InlineData(0, 180, 0)]
    [InlineData(100, 170, 0)]
    [InlineData(50, 135, 4)]
    [InlineData(200, 90, 8)]
    [InlineData(0, 80, 10)]
    [InlineData(0, 200, -2)]
    public void GetPosition_SlantedStaff_CountsLinesAndSpacesFromTheBottomLine(double x, double y, double expected) =>
        Assert.Equal(expected, Staff.GetPosition(x, y), 6);

    [Fact]
    public void GetPosition_LedgerLinesStandFurtherApart_AreCountedWithTheirOwnDistance()
    {
        ProjectStaff staff = Staff with { StepAbove = 12, StepBelow = 15 };

        Assert.Equal(10, staff.GetPosition(0, 76), 6);
        Assert.Equal(-2, staff.GetPosition(0, 210), 6);
        Assert.Equal(4, staff.GetPosition(0, 140), 6);
    }
}
